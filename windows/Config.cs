// Tous les choix de l'utilisateur, dans un seul fichier : %APPDATA%\Vitrail\reglages.json
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Vitrail
{
    public sealed class Pose
    {
        public string Ecran, Type;
        public int X, Y;             // coin haut gauche, en pixels de l'écran
        public double Taille = 1;
    }

    public sealed class ReglagesPriere
    {
        public string Ville = "Paris";
        public double Latitude = 48.8566, Longitude = 2.3522, Angle = 12;
        public string Calendrier, Adhan;     // fichiers facultatifs
        public List<string> Sonner = new List<string> { "Fajr", "Dhuhr", "Asr", "Maghrib", "Isha" };
        public double Volume = 0.8;
    }

    public sealed class Config
    {
        public Dictionary<string, string> Fonds = new Dictionary<string, string>();
        public List<string> Etendus = new List<string>();       // écrans qui se partagent un seul fond
        public List<string> Bibliotheque = new List<string>();
        public List<string> Verrouilles = new List<string>();   // écrans interdits au curseur
        public bool Verrouillage;                              // le fond aussi sur l'écran verrouillé
        public string ImageVerrou;                             // ce que montre l'écran verrouillé, null si ce n'est pas nous
        public List<Pose> Widgets = new List<Pose>();
        public List<string> Mesures = new List<string> { "gpuTemp", "cpuTemp", "gpuHot", "gpuUse", "cpuUse", "vram", "ram", "gpuPow" };
        public ReglagesPriere Priere = new ReglagesPriere();

        static readonly string Fichier = Path.Combine(Program.Donnees, "reglages.json");
        public static Config Active = new Config();

        public static void Lire()
        {
            if (!File.Exists(Fichier)) return;
            try { Active = new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(Fichier)) ?? new Config(); Active.Mesures.RemoveAll(id => Mesure.Toutes.All(m => m.Id != id)); }
            catch (Exception e)
            {
                if (!(e is ArgumentException || e is InvalidOperationException)) throw;
                File.Copy(Fichier, Fichier + ".illisible", true);   // rien n'est perdu sans trace
            }
        }

        public static void Ecrire()
        {
            Directory.CreateDirectory(Program.Donnees);
            var tmp = Fichier + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(Active));
            if (File.Exists(Fichier)) File.Replace(tmp, Fichier, null); else File.Move(tmp, Fichier);
        }
    }

    static class Ecrans
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Moniteur
        {
            public int Taille;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Nom;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Texte;
            public int Etat;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Cle;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplayDevices(string carte, int n, ref Moniteur m, int options);

        // Windows renumérote DISPLAY1, DISPLAY2… au fil des démarrages : seul l'identifiant matériel est fiable.
        public static string Cle(Screen s)
        {
            var m = new Moniteur { Taille = Marshal.SizeOf(typeof(Moniteur)) };
            return EnumDisplayDevices(s.DeviceName, 0, ref m, 1) && m.Id != "" ? m.Id : s.DeviceName;
        }

        public static Screen Trouver(string cle) { return Screen.AllScreens.FirstOrDefault(s => Cle(s) == cle); }

        // De gauche à droite, comme sur le bureau.
        public static Screen[] Tous() { return Screen.AllScreens.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToArray(); }
    }
}
