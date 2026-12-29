// Les widgets : de petites fenêtres transparentes, entre le fond et les icônes du bureau.
// Pendant le placement, elles passent au premier plan pour être déplacées à la souris ou au doigt.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Vitrail
{
    sealed class Widget : Control
    {
        const int Poignee = 44;      // coin à tirer pour changer la taille, assez grand pour un doigt
        public readonly Pose Pose;
        public readonly Screen Ecran;
        readonly bool placement;
        readonly IntPtr parent, icones;
        Point prise;                 // écart entre le pointeur et le coin du widget
        bool bouge, etire;
        Calque calque;

        public Widget(Pose pose, Screen ecran, bool placement)
        {
            Pose = pose; Ecran = ecran; this.placement = placement;
            if (placement) { SetTopLevel(true); Cursor = Cursors.SizeAll; }
            else parent = Bureau.Parent(out icones);
            CreateControl();
            if (!placement) Bureau.SetLayeredWindowAttributes(Handle, 0, 255, 2);
            calque = new Calque(Handle);
            Dessiner();
            Borner();
            Situer();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var c = base.CreateParams;
                c.Parent = parent;
                c.Style = placement ? unchecked((int)0x90000000) : 0x54000000;   // fenêtre libre, ou enfant du bureau
                // Sans surface propre (tout vient du calque) ; au premier plan pendant le placement, sinon jamais activée.
                c.ExStyle = placement ? 0x200088 : 0x08280000;
                return c;
            }
        }

        // Remet le widget à sa place, au-dessus du fond.
        public void Situer()
        {
            int x = Ecran.Bounds.X + Pose.X, y = Ecran.Bounds.Y + Pose.Y;
            if (!placement)
            {
                Bureau.Rect p;
                Bureau.GetWindowRect(parent, out p);
                x -= p.G; y -= p.H;
            }
            Bureau.SetWindowPos(Handle, placement ? (IntPtr)(-1) : icones, x, y, 0, 0, 0x51);   // sans activer ni changer la taille
        }

        void Borner()
        {
            Pose.X = Math.Max(0, Math.Min(Ecran.Bounds.Width - Width, Pose.X));
            Pose.Y = Math.Max(0, Math.Min(Ecran.Bounds.Height - Height, Pose.Y));
        }

        public void Dessiner()
        {
            using (var b = Dessin.Rendre(Pose.Type, Pose.Taille))
            {
                if (placement) using (var g = Graphics.FromImage(b)) Reperes(g, b.Size);
                Size = b.Size;
                calque.Montrer(b);
            }
        }

        protected override void Dispose(bool d) { if (d && calque != null) calque.Dispose(); base.Dispose(d); }

        void Reperes(Graphics g, Size t)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(Color.FromArgb(0, 113, 227), 4))
            using (var f = Dessin.Rond(new RectangleF(2, 2, t.Width - 4, t.Height - 4), (float)(28 * Pose.Taille))) g.DrawPath(p, f);
            var c = new Rectangle(t.Width - 34, t.Height - 34, 28, 28);
            g.FillEllipse(Brushes.White, c);
            c.Inflate(-4, -4);
            using (var b = new SolidBrush(Color.FromArgb(0, 113, 227))) g.FillEllipse(b, c);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (!placement || e.Button != MouseButtons.Left) return;
            Focus();
            prise = e.Location; bouge = true;
            etire = e.X > Width - Poignee && e.Y > Height - Poignee;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!placement) return;
            if (!bouge) { Cursor = e.X > Width - Poignee && e.Y > Height - Poignee ? Cursors.SizeNWSE : Cursors.SizeAll; return; }
            if (etire) { Tailler(Pose.Taille * Math.Max(40, e.X) / Width); return; }
            Pose.X += e.X - prise.X; Pose.Y += e.Y - prise.Y;
            Borner(); Situer();
        }

        protected override void OnMouseUp(MouseEventArgs e) { if (bouge) { bouge = false; Config.Ecrire(); } }
        protected override void OnMouseWheel(MouseEventArgs e) { if (placement) { Tailler(Pose.Taille + Math.Sign(e.Delta) * 0.05); Config.Ecrire(); } }

        void Tailler(double t)
        {
            // Jamais plus grand que l'écran
            double max = Math.Min(2.5, Pose.Taille * Math.Min((double)Ecran.Bounds.Width / Width, (double)Ecran.Bounds.Height / Height));
            t = Math.Round(Math.Max(0.4, Math.Min(max, t)), 3);
            if (t == Pose.Taille) return;
            Pose.Taille = t;
            Dessiner(); Borner(); Situer();
        }

        protected override bool IsInputKey(Keys k) { return true; }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter) { BeginInvoke(new Action(() => Widgets.Placer(null))); return; }
            int pas = e.Shift ? 10 : 1;
            Pose.X += e.KeyCode == Keys.Left ? -pas : e.KeyCode == Keys.Right ? pas : 0;
            Pose.Y += e.KeyCode == Keys.Up ? -pas : e.KeyCode == Keys.Down ? pas : 0;
            Borner(); Situer(); Config.Ecrire();
        }
    }

    static class Widgets
    {
        public const string Capteurs = "capteurs", Prieres = "prieres";
        static readonly List<Widget> affiches = new List<Widget>();
        public static volatile Dictionary<string, double[]> Mesures = new Dictionary<string, double[]>();
        public static string EnPlacement { get; private set; }
        public static event Action Change = delegate { };
        static int lecture;
        static Video adhan;
        static string sonnee = "";
        static int tour;

        public static void Demarrer()
        {
            var t = new System.Windows.Forms.Timer { Interval = 1000, Enabled = true };
            t.Tick += delegate { Battement(); };
        }

        static void Battement()
        {
            Sonner(DateTime.Now);
            if (affiches.Count == 0) return;
            if (tour++ % 2 == 0 && affiches.Any(w => w.Pose.Type == Capteurs && Visible(w))) LireMesures(null);
            foreach (var w in affiches)
                if (w.Pose.Type == Prieres && Visible(w)) w.Dessiner();
        }

        static bool Visible(Widget w) { return EnPlacement != null || !Murs.Couvert(w.Ecran); }

        // Hors du fil principal : la lecture des compteurs peut prendre quelques dizaines de millisecondes.
        public static void LireMesures(Action fini)
        {
            if (Interlocked.Exchange(ref lecture, 1) == 1) return;
            var contexte = SynchronizationContext.Current;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Mesures = Vitrail.Capteurs.Lire(); }
                finally { Interlocked.Exchange(ref lecture, 0); }
                contexte.Post(delegate
                {
                    foreach (var w in affiches) if (w.Pose.Type == Capteurs && Visible(w)) w.Dessiner();
                    if (fini != null) fini();
                }, null);
            });
        }

        public static void ToutAfficher()
        {
            foreach (var w in affiches) w.Dispose();
            affiches.Clear();
            foreach (var p in Config.Active.Widgets)
            {
                var e = Ecrans.Trouver(p.Ecran);
                if (e != null) affiches.Add(new Widget(p, e, p.Ecran == EnPlacement));
            }
            Curseur.Actualiser();
            // Plus aucun widget capteurs : le lecteur n'a plus de raison de tourner.
            if (affiches.All(w => w.Pose.Type != Capteurs)) ThreadPool.QueueUserWorkItem(delegate { Lecteur.Fermer(); });
            Change();
        }

        // Un fond recréé se place juste sous les icônes : les widgets doivent repasser devant.
        public static void RemettreDevant() { foreach (var w in affiches) w.Situer(); }

        public static void Placer(string ecran)
        {
            EnPlacement = ecran;
            Config.Ecrire();
            ToutAfficher();
        }

        public static void Montrer(string ecran, string type, bool oui)
        {
            var c = Config.Active.Widgets;
            c.RemoveAll(p => p.Ecran == ecran && p.Type == type);
            if (oui)
            {
                var b = Ecrans.Trouver(ecran).Bounds;
                var t = Dessin.Taille(type);
                double k = Math.Min(1, Math.Min(b.Width * 0.9 / t.Width, b.Height * 0.9 / t.Height));
                c.Add(new Pose { Ecran = ecran, Type = type, Taille = k, X = (int)(b.Width - t.Width * k) / 2,
                    Y = type == Capteurs ? 40 : (int)(b.Height - t.Height * k) - 70 });
            }
            if (c.All(p => p.Ecran != EnPlacement)) EnPlacement = null;
            Config.Ecrire();
            ToutAfficher();
        }

        public static void Redessiner() { foreach (var w in affiches) w.Dessiner(); }

        // L'adhan sonne une fois, dans la minute qui suit l'heure, même si une fenêtre couvre l'écran.
        static void Sonner(DateTime d)
        {
            var r = Config.Active.Priere;
            if (string.IsNullOrEmpty(r.Adhan) || Config.Active.Widgets.All(p => p.Type != Prieres)) return;
            var h = Priere.Heures(d, r);
            for (int i = 0; i < 6; i++)
            {
                var cle = d.ToString("yyyyMMdd") + i;
                if (i == 1 || d < h[i] || d >= h[i].AddMinutes(1) || sonnee == cle || !r.Sonner.Contains(Priere.Noms[i])) continue;
                sonnee = cle;
                JouerAdhan(null);
            }
        }

        public static bool AdhanEnCours { get { return adhan != null; } }

        public static void JouerAdhan(Action erreur)
        {
            ArreterAdhan();
            var r = Config.Active.Priere;
            if (!File.Exists(r.Adhan)) { if (erreur != null) erreur(); return; }
            var contexte = SynchronizationContext.Current;
            Video v = null;
            Action finir = () => contexte.Post(delegate { if (adhan == v) ArreterAdhan(); }, null);
            v = new Video(r.Adhan, r.Volume, finir, () => { finir(); if (erreur != null) contexte.Post(delegate { erreur(); }, null); });
            adhan = v;
            v.Jouer(true);
            Change();
        }

        public static void ArreterAdhan()
        {
            if (adhan == null) return;
            adhan.Dispose();
            adhan = null;
            Change();
        }
    }

    // Les dessins, repris des widgets d'origine et mis à l'échelle.
    public static class Dessin
    {
        static readonly Color Or = Color.FromArgb(232, 176, 74), Vert = Color.FromArgb(79, 209, 139),
            Orange = Color.FromArgb(255, 179, 71), Rouge = Color.FromArgb(255, 90, 90);
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static GraphicsPath Rond(RectangleF r, float rayon)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rayon * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static Color Voile(double a) { return Voile(Color.White, a); }
        static Color Voile(Color c, double a) { return Color.FromArgb((int)(a * 255), c); }

        static void Boite(Graphics g, RectangleF r, float rayon, Color fond, Color bord)
        {
            using (var p = Rond(r, rayon))
            using (var b = new SolidBrush(fond))
            using (var t = new Pen(bord, 1)) { g.FillPath(b, p); if (bord.A > 0) g.DrawPath(t, p); }
        }

        // cote : -1 aligne à gauche de x, 0 centre, 1 termine en x. Renvoie la largeur.
        static float Texte(Graphics g, string s, float x, float y, float taille, Color c, int cote = -1, bool gras = false, string police = "Segoe UI", float espace = 0)
        {
            using (var f = new Font(gras ? "Segoe UI Semibold" : police, taille, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(c))
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoClip })
            {
                float l = espace == 0 ? g.MeasureString(s, f, 9999, sf).Width : s.Sum(k => g.MeasureString(k.ToString(), f, 9999, sf).Width + espace) - espace;
                if (cote == 0) x -= l / 2; else if (cote == 1) x -= l;
                if (espace == 0) g.DrawString(s, f, b, x, y, sf);
                else foreach (var k in s) { g.DrawString(k.ToString(), f, b, x, y, sf); x += g.MeasureString(k.ToString(), f, 9999, sf).Width + espace; }
                return l;
            }
        }

        static void Barre(Graphics g, float x, float y, float l, double part, Color c)
        {
            Boite(g, new RectangleF(x, y, l, 6), 3, Voile(.12), Color.Transparent);
            if (part > 0) Boite(g, new RectangleF(x, y, Math.Max(6, (float)(l * Math.Min(1, part))), 6), 3, c, Color.Transparent);
        }

        static void Mesurees(out List<Mesure> jauges, out List<Mesure> barres)
        {
            var toutes = Mesure.Toutes.Where(m => Config.Active.Mesures.Contains(m.Id) && Widgets.Mesures.ContainsKey(m.Id)).ToList();
            jauges = toutes.Where(m => m.Jauge).ToList();
            barres = toutes.Where(m => !m.Jauge).ToList();
        }

        public static SizeF Taille(string type)
        {
            if (type == Widgets.Prieres) return new SizeF(600, 880);
            List<Mesure> j, b;
            Mesurees(out j, out b);
            int lignes = (b.Count + 1) / 2;
            return new SizeF(640, 36 + (j.Count > 0 ? 172 : 0) + (lignes > 0 ? lignes * 54 - 14 + (j.Count > 0 ? 34 : 0) : 0) + (j.Count + b.Count == 0 ? 40 : 0));
        }

        public static Bitmap Rendre(string type, double k)
        {
            var t = Taille(type);
            var image = new Bitmap((int)Math.Ceiling(t.Width * k), (int)Math.Ceiling(t.Height * k), PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(image))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.ScaleTransform((float)k, (float)k);
                var r = new RectangleF(.5f, .5f, t.Width - 1.5f, t.Height - 1.5f);
                using (var p = Rond(r, type == Widgets.Prieres ? 34 : 28))
                using (var f = new LinearGradientBrush(new PointF(0, -1), new PointF(0, t.Height + 1), Color.FromArgb(178, 20, 22, 30), Color.FromArgb(158, 8, 9, 14)))
                using (var c = new Pen(Voile(.14))) { g.FillPath(f, p); g.DrawPath(c, p); }
                if (type == Widgets.Prieres) Prieres(g, DateTime.Now); else Capteurs(g);
            }
            return image;
        }

        static Color Etat(Mesure m, double v, double max)
        {
            bool part = m.Unite == "Go";      // pour la mémoire, les seuils sont une part du total
            if (v >= (part ? m.Critique * max : m.Critique)) return Rouge;
            if (v >= (part ? m.Chaud * max : m.Chaud)) return Orange;
            return m.Jauge && v >= 60 ? Or : Vert;
        }

        static void Capteurs(Graphics g)
        {
            List<Mesure> jauges, barres;
            Mesurees(out jauges, out barres);
            if (jauges.Count + barres.Count == 0) { Texte(g, "Aucune mesure choisie", 320, 26, 18, Voile(.7), 0); return; }
            float part = (604 + 22f) / Math.Max(1, jauges.Count), x = 18 + (part - 22) / 2;   // parts égales, alignées sur les colonnes de barres
            foreach (var m in jauges)
            {
                var v = Widgets.Mesures[m.Id];
                var c = Etat(m, v[0], v[1]);
                float cx = x, cy = 18 + 95;
                using (var p = new Pen(Voile(.22), 2))
                    for (int i = 0; i < 11; i++)
                    {
                        double a = (135 + i * 27) * Math.PI / 180, r = i % 5 == 0 ? 95 : 92;
                        g.DrawLine(p, cx + (float)(88 * Math.Cos(a)), cy + (float)(88 * Math.Sin(a)), cx + (float)(r * Math.Cos(a)), cy + (float)(r * Math.Sin(a)));
                    }
                var cercle = new RectangleF(cx - 74, cy - 74, 148, 148);
                float angle = (float)(270 * Math.Max(0.002, Math.Min(1, v[0] / v[1])));
                foreach (var t in new[] { Tuple.Create(Voile(.10), 11f, 270f), Tuple.Create(Voile(c, .18), 19f, angle), Tuple.Create(c, 11f, angle) })
                    using (var p = new Pen(t.Item1, t.Item2) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, cercle, 135, t.Item3);
                float l = Texte(g, Math.Round(v[0]).ToString(), cx, cy - 34, 46, c == Vert || c == Or ? Color.White : c, 0, true);
                Texte(g, m.Unite, cx + l / 2 + 2, cy - 30, 20, Voile(.6));
                Texte(g, m.Nom.ToUpper(), cx, cy + 51, 13, Voile(.75), 0, false, "Segoe UI", 2);
                x += part;
            }
            float y = 18;
            if (jauges.Count > 0)
            {
                y += 172 + 17;
                if (barres.Count > 0) using (var p = new Pen(Voile(.09))) g.DrawLine(p, 18, y, 622, y);
                y += 17;
            }
            for (int i = 0; i < barres.Count; i++)
            {
                var m = barres[i];
                var v = Widgets.Mesures[m.Id];
                bool large = i == barres.Count - 1 && i % 2 == 0;
                float bx = i % 2 == 0 ? 18 : 331, by = y + i / 2 * 54, l = large ? 604 : 291;
                Texte(g, m.Nom.ToUpper(), bx, by + 8, 12, Voile(.65), -1, false, "Segoe UI", 1.6f);
                bool go = m.Unite == "Go";
                float u = Texte(g, go ? "/ " + v[1] + " Go" : m.Unite, bx + l, by + 8, 13, Voile(.6), 1);
                Texte(g, go ? v[0].ToString("0.0", Fr) : Math.Round(v[0]).ToString(), bx + l - u - 3, by, 20, Color.White, 1, true);
                Barre(g, bx, by + 33, l, v[0] / v[1], Etat(m, v[0], v[1]));
            }
        }

        static void Prieres(Graphics g, DateTime d)
        {
            var r = Config.Active.Priere;
            var h = Priere.Heures(d, r);
            var source = Priere.Source;
            int suivante = Enumerable.Range(0, 6).Where(i => i != 1 && h[i] > d).DefaultIfEmpty(-1).First();
            int actuelle = Enumerable.Range(0, 6).Where(i => i != 1 && h[i] <= d).DefaultIfEmpty(-1).Last();
            int s = suivante < 0 ? 0 : suivante;
            var heure = suivante < 0 ? Priere.Heures(d.AddDays(1), r)[0] : h[s];
            var avant = actuelle < 0 ? Priere.Heures(d.AddDays(-1), r)[5] : h[actuelle];

            float l = Texte(g, d.ToString("HH:mm"), 272, 14, 112, Color.White, 0, true);
            Texte(g, d.ToString("ss"), 272 + l / 2 + 10, 88, 38, Voile(.6));
            Texte(g, Fr.TextInfo.ToTitleCase(d.ToString("dddd d MMMM yyyy", Fr)), 300, 158, 23, Voile(.94), 0, true);
            Texte(g, Priere.Hegire(d), 300, 190, 19, Or, 0);

            var boite = new RectangleF(36, 242, 528, 168);
            bool maintenant = actuelle >= 0 && (d - h[actuelle]).TotalMinutes < 10;
            Boite(g, boite, 24, Voile(Or, maintenant ? .34 : .18), Voile(Or, maintenant ? .9 : .5));
            if (maintenant)
            {
                int minutes = (int)(d - h[actuelle]).TotalMinutes;
                Texte(g, "C'EST L'HEURE DE LA PRIÈRE", 300, 262, 15, Voile(.9), 0, false, "Segoe UI", 2.5f);
                Texte(g, Priere.Noms[actuelle] + "  " + Priere.Arabe[actuelle], 300, 284, 46, Color.White, 0, true);
                Texte(g, (minutes < 1 ? "à l'instant" : "depuis " + minutes + " min") + " · " + h[actuelle].ToString("HH:mm"), 300, 362, 18, Voile(.85), 0);
            }
            else
            {
                Texte(g, "PROCHAINE PRIÈRE", 60, 260, 15, Voile(.75), -1, false, "Segoe UI", 2.5f);
                l = Texte(g, Priere.Noms[s], 60, 280, 36, Color.White, -1, true);
                Texte(g, Priere.Arabe[s], 60 + l + 14, 286, 28, Voile(.8));
                Texte(g, heure.ToString("HH:mm"), 540, 268, 44, Or, 1, true);
                var reste = heure - d;
                Texte(g, reste.TotalHours >= 1 ? string.Format("dans {0} h {1:00} min", (int)reste.TotalHours, reste.Minutes)
                    : reste.TotalMinutes >= 1 ? string.Format("dans {0} min {1:00} s", reste.Minutes, reste.Seconds) : "dans " + reste.Seconds + " s", 60, 341, 20, Voile(.92));
                Barre(g, 60, 382, 480, (d - avant).TotalSeconds / (heure - avant).TotalSeconds, Or);
            }

            for (int i = 0; i < 6; i++)
            {
                float y = 432 + i * 63;
                bool passee = h[i] <= d && i != actuelle;
                double a = passee ? .5 : i == 1 ? .8 : 1;
                if (i == suivante) Boite(g, new RectangleF(36, y, 528, 59), 16, Voile(Or, .24), Color.Transparent);
                else if (i == actuelle) Boite(g, new RectangleF(36, y, 528, 59), 16, Voile(.09), Color.Transparent);
                Texte(g, Priere.Noms[i], 54, y + 12, 25, Voile(a), -1, i != 1);
                Texte(g, Priere.Arabe[i], 400, y + 14, 22, Voile(a * .7), 1);
                Texte(g, h[i].ToString("HH:mm"), 502, y + 12, 25, i == suivante ? Or : Voile(a), 1, i != 1);
                if (i == 1 || string.IsNullOrEmpty(r.Adhan)) continue;
                bool sonne = r.Sonner.Contains(Priere.Noms[i]);
                Texte(g, sonne ? "\uEA8F" : "\uE7ED", 546, y + 19, 22, sonne ? Voile(Or, a) : Voile(a * .5), 1, false, "Segoe MDL2 Assets");
            }
            Texte(g, source.ToUpper(Fr), 300, 828, 14, Voile(.6), 0, false, "Segoe UI", 1);
        }
    }
}
