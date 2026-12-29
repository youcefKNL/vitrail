// Horaires de prière : calendrier d'une mosquée si un fichier est fourni, sinon calcul astronomique.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Vitrail
{
    public static class Priere
    {
        public static readonly string[] Noms = { "Fajr", "Chourouk", "Dhuhr", "Asr", "Maghrib", "Isha" };
        public static readonly string[] Arabe = { "الفجر", "الشروق", "الظهر", "العصر", "المغرب", "العشاء" };

        static string charge;                        // calendrier en mémoire
        static string nomCalendrier;
        static Dictionary<string, int[]> calendrier;
        public static string Source { get; private set; }

        // Fichier texte : une ligne « # Nom » puis « JJ/MM;06:49;08:42;12:55;14:47;17:08;19:20 », en heure d'hiver.
        public static void LireCalendrier(string fichier)
        {
            var jours = new Dictionary<string, int[]>();
            string nom = Path.GetFileNameWithoutExtension(fichier);
            foreach (var l in File.ReadAllLines(fichier).Select(x => x.Trim()).Where(x => x != ""))
            {
                if (l[0] == '#') { nom = l.Substring(1).Trim(); continue; }
                var c = l.Split(';');
                TimeSpan h;
                if (c.Length != 7 || c.Skip(1).Any(x => !TimeSpan.TryParseExact(x, @"hh\:mm", CultureInfo.InvariantCulture, out h)))
                    throw new FormatException("Ligne non comprise dans le calendrier : " + l);
                jours[c[0]] = c.Skip(1).Select(x => (int)TimeSpan.ParseExact(x, @"hh\:mm", CultureInfo.InvariantCulture).TotalMinutes).ToArray();
            }
            if (jours.Count == 0) throw new FormatException("Ce calendrier est vide.");
            calendrier = jours; nomCalendrier = nom; charge = fichier;
        }

        // Les six heures du jour, en heure locale.
        public static DateTime[] Heures(DateTime jour, ReglagesPriere r)
        {
            if (r.Calendrier != null)
            {
                if (charge != r.Calendrier)
                    try { LireCalendrier(r.Calendrier); }
                    catch (Exception) { calendrier = null; charge = r.Calendrier; }   // retombe sur le calcul, annoncé au bas de la carte
                int[] m;
                if (calendrier != null && calendrier.TryGetValue(jour.ToString("dd/MM", CultureInfo.InvariantCulture), out m))
                {
                    Source = nomCalendrier;
                    var minuit = DateTime.SpecifyKind(jour.Date, DateTimeKind.Utc) - TimeZoneInfo.Local.BaseUtcOffset;
                    return m.Select(x => minuit.AddMinutes(x).ToLocalTime()).ToArray();
                }
            }
            Source = r.Ville + " · " + r.Angle.ToString("0.#") + "°";
            return Calculer(jour, r.Latitude, r.Longitude, r.Angle).Select(x => x.ToLocalTime()).ToArray();
        }

        static double Fix(double a, double b) { a -= b * Math.Floor(a / b); return a < 0 ? a + b : a; }
        static double Sin(double d) { return Math.Sin(d * Math.PI / 180); }
        static double Cos(double d) { return Math.Cos(d * Math.PI / 180); }
        static double Deg(double r) { return r * 180 / Math.PI; }

        // Position du soleil : déclinaison et équation du temps (algorithme de PrayTimes).
        static void Soleil(double jd, out double decl, out double eqt)
        {
            double d = jd - 2451545.0, g = Fix(357.529 + 0.98560028 * d, 360), q = Fix(280.459 + 0.98564736 * d, 360);
            double l = Fix(q + 1.915 * Sin(g) + 0.020 * Sin(2 * g), 360), e = 23.439 - 0.00000036 * d;
            decl = Deg(Math.Asin(Sin(e) * Sin(l)));
            eqt = q / 15 - Fix(Deg(Math.Atan2(Cos(e) * Sin(l), Cos(l))) / 15, 24);
        }

        // Heures UTC, arrondies à la minute supérieure.
        public static DateTime[] Calculer(DateTime jour, double lat, double lon, double angle)
        {
            double jd = jour.Date.ToOADate() + 2415018.5 - lon / 360;
            Func<double, double, bool, double> a = (ang, t, matin) =>
            {
                double decl, eqt;
                Soleil(jd + t / 24, out decl, out eqt);
                double h = Deg(Math.Acos((-Sin(ang) - Sin(decl) * Sin(lat)) / (Cos(decl) * Cos(lat)))) / 15;
                return Fix(12 - eqt, 24) + (matin ? -h : h);
            };
            double fajr = 5, lever = 6, midi = 12, asr = 13, coucher = 18, isha = 18;
            for (int i = 0; i < 2; i++)
            {
                double decl, eqt;
                Soleil(jd + asr / 24, out decl, out eqt);
                asr = a(-Deg(Math.Atan(1 / (1 + Math.Tan(Math.Abs(lat - decl) * Math.PI / 180)))), asr, false);
                Soleil(jd + midi / 24, out decl, out eqt);
                midi = Fix(12 - eqt, 24);
                fajr = a(angle, fajr, true);
                lever = a(0.833, lever, true);
                coucher = a(0.833, coucher, false);
                isha = a(angle, isha, false);
            }
            // Hautes latitudes l'été : le soleil ne descend pas assez bas, on prend une part de la nuit.
            double nuit = Fix(lever - coucher, 24);
            if (double.IsNaN(fajr)) fajr = lever - nuit * angle / 60;
            if (double.IsNaN(isha)) isha = coucher + nuit * angle / 60;
            var minuit = DateTime.SpecifyKind(jour.Date, DateTimeKind.Utc);
            return new[] { fajr, lever, midi, asr, coucher, isha }
                .Select(h => minuit.AddMinutes(Math.Ceiling((h - lon / 15) * 60 - 1e-6))).ToArray();
        }

        static readonly string[] MoisHegire = { "mouharram", "safar", "rabia al awal", "rabia ath-thani", "joumada al oula", "joumada ath-thania",
            "rajab", "chaabane", "ramadan", "chawwal", "dhou al-qi'da", "dhou al-hijja" };
        public static string Hegire(DateTime d)
        {
            var c = new UmAlQuraCalendar();
            return c.GetDayOfMonth(d) + " " + MoisHegire[c.GetMonth(d) - 1] + " " + c.GetYear(d) + " H";
        }
    }
}
