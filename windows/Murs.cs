// Les fonds : une fenêtre par écran, ou une seule pour les écrans réunis, glissée entre le papier peint de Windows et les icônes.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Vitrail
{
    static class Bureau
    {
        public delegate bool Visite(IntPtr h, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] public struct Rect { public int G, H, D, B; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string classe, string titre);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr apres, string classe, string titre);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, int m, IntPtr w, IntPtr l, int o, int ms, out IntPtr r);
        [DllImport("user32.dll")] public static extern bool EnumWindows(Visite v, IntPtr l);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rect r);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr apres, int x, int y, int l, int ht, int o);
        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr h, int cle, byte alpha, int o);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int t);

        // À l'ouverture de session, Vitrail peut arriver avant les icônes et la barre des tâches.
        public static void Attendre()
        {
            for (int i = 0; i < 600; i++)
            {
                bool pret = false;
                EnumWindows((h, l) => { pret |= FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero; return true; }, IntPtr.Zero);
                if (pret && FindWindow("Shell_TrayWnd", null) != IntPtr.Zero) return;
                System.Threading.Thread.Sleep(100);
            }
        }

        // Donne la fenêtre parente et, sur Windows 11 récent, celle des icônes sous laquelle se placer.
        public static IntPtr Parent(out IntPtr icones)
        {
            IntPtr progman = FindWindow("Progman", null), r;
            icones = IntPtr.Zero;
            // Message non documenté : l'Explorateur sépare les icônes du papier peint.
            SendMessageTimeout(progman, 0x052C, (IntPtr)0xD, (IntPtr)1, 0, 1000, out r);
            if ((GetWindowLong(progman, -20) & 0x200000) != 0)
            {
                icones = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
                return progman;
            }
            IntPtr fond = IntPtr.Zero;
            EnumWindows((h, l) =>
            {
                if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                    fond = FindWindowEx(IntPtr.Zero, h, "WorkerW", null);
                return true;
            }, IntPtr.Zero);
            if (fond == IntPtr.Zero) fond = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
            return fond == IntPtr.Zero ? progman : fond;
        }

        // Rectangles des fenêtres opaques ouvertes, pour mettre en pause les écrans entièrement couverts.
        public static List<Rectangle> Fenetres()
        {
            var liste = new List<Rectangle>();
            EnumWindows((h, l) =>
            {
                Rect r; int cachee;
                // Ignore outils, calques transparents et fenêtres des autres bureaux virtuels.
                if (IsWindowVisible(h) && !IsIconic(h) && (GetWindowLong(h, -20) & 0x800A0) == 0
                    && (DwmGetWindowAttribute(h, 14, out cachee, 4) != 0 || cachee == 0) && GetWindowRect(h, out r))
                    liste.Add(Rectangle.FromLTRB(r.G, r.H, r.D, r.B));
                return true;
            }, IntPtr.Zero);
            return liste;
        }
    }

    public sealed class Mur : Control
    {
        public static readonly string[] Videos = { ".mp4", ".mov", ".m4v", ".wmv", ".webm", ".mkv", ".avi" };
        public static readonly string[] Images = { ".jpg", ".jpeg", ".png", ".bmp", ".gif" };
        public readonly Screen[] Couverts;
        readonly IntPtr parent, icones;
        readonly Action<string> signaler;
        Video video;
        Image image;
        bool joue;

        public Mur(Screen[] ecrans, string fichier, Action<string> signaler)
        {
            Couverts = ecrans; this.signaler = signaler;
            parent = Bureau.Parent(out icones);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Color.Black;
            Bureau.Rect p;
            Bureau.GetWindowRect(parent, out p);
            var tout = ecrans.Select(s => s.Bounds).Aggregate(Rectangle.Union);
            Bounds = new Rectangle(tout.X - p.G, tout.Y - p.H, tout.Width, tout.Height);
            if (Screen.AllScreens.Any(s => !ecrans.Contains(s) && s.Bounds.IntersectsWith(tout)))
            {
                // Un écran resté à part se trouve entre les autres : le fond ne déborde pas dessus.
                var zone = new Region(Rectangle.Empty);
                foreach (var s in ecrans) zone.Union(new Rectangle(s.Bounds.X - tout.X, s.Bounds.Y - tout.Y, s.Bounds.Width, s.Bounds.Height));
                Region = zone;
            }

            bool estImage = Images.Contains(Path.GetExtension(fichier).ToLowerInvariant());
            if (estImage) image = Charger(fichier, Size);
            CreateControl();
            Bureau.SetLayeredWindowAttributes(Handle, 0, 255, 2);
            Bureau.SetWindowPos(Handle, icones, 0, 0, 0, 0, 0x13);   // sous les icônes, sans bouger ni activer
            if (!estImage) video = new Video(Handle, fichier, VideoPrete, VideoRefusee);
            Jouer(true);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var c = base.CreateParams;
                c.Parent = parent;
                c.Style = 0x56000000;      // enfant, visible, découpe enfants et voisins
                c.ExStyle = 0x08080000;    // layered, jamais activée
                return c;
            }
        }

        // Plus petit rectangle au format de la source qui couvre tout l'écran, centré.
        public static Rectangle Couvrir(Size source, Size ecran)
        {
            double k = Math.Max((double)ecran.Width / source.Width, (double)ecran.Height / source.Height);
            int l = (int)Math.Ceiling(source.Width * k - 1e-6), h = (int)Math.Ceiling(source.Height * k - 1e-6);
            return new Rectangle((ecran.Width - l) / 2, (ecran.Height - h) / 2, l, h);
        }

        public static Image Ouvrir(string fichier)
        {
            // Copie en mémoire : le fichier reste libre d'être déplacé ou supprimé.
            var source = Image.FromStream(new MemoryStream(File.ReadAllBytes(fichier)));
            if (!ImageAnimator.CanAnimate(source) && source.PropertyIdList.Contains(0x112))   // photo de téléphone prise de travers
            {
                int o = source.GetPropertyItem(0x112).Value[0];
                var rot = new[] { 0, 0, 4, 2, 6, 5, 1, 7, 3 };
                if (o < rot.Length) source.RotateFlip((RotateFlipType)rot[o]);
            }
            return source;
        }

        static Image Charger(string fichier, Size ecran)
        {
            var source = Ouvrir(fichier);
            if (ImageAnimator.CanAnimate(source)) return source;
            using (source)
            {
                var b = new Bitmap(ecran.Width, ecran.Height, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(b)) Dessiner(g, source, ecran);
                return b;
            }
        }

        public static void Dessiner(Graphics g, Image i, Size ecran)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(i, Couvrir(i.Size, ecran));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (image == null) return;
            if (!ImageAnimator.CanAnimate(image)) { e.Graphics.DrawImageUnscaled(image, 0, 0); return; }
            ImageAnimator.UpdateFrames(image);
            Dessiner(e.Graphics, image, Size);
        }

        void ImageSuivante(object s, EventArgs e) { Invalidate(); }

        void VideoPrete() { Poster(() => video.Remplir(Size)); }

        void VideoRefusee()
        {
            Poster(() => signaler("Windows ne sait pas lire cette vidéo. Essaie un fichier MP4 (H.264)."));
        }

        void Poster(Action a)
        {
            try { BeginInvoke(a); } catch (InvalidOperationException) { }   // fond retiré entre-temps
        }

        public void Jouer(bool oui)
        {
            if (oui == joue) return;
            joue = oui;
            if (video != null) video.Jouer(oui);
            else if (oui) ImageAnimator.Animate(image, ImageSuivante);
            else ImageAnimator.StopAnimate(image, ImageSuivante);
        }

        protected override void Dispose(bool d)
        {
            if (d)
            {
                if (video != null) video.Dispose();
                if (image != null) { ImageAnimator.StopAnimate(image, ImageSuivante); image.Dispose(); }
            }
            base.Dispose(d);
        }
    }

    // Les fonds affichés, un par écran au plus ; les écrans réunis n'en ont qu'un, rangé sous le premier.
    static class Murs
    {
        public static readonly Dictionary<string, string> Problemes = new Dictionary<string, string>();
        static readonly Dictionary<string, Mur> affiches = new Dictionary<string, Mur>();
        static List<Rectangle> fenetres = new List<Rectangle>();
        public static event Action Change = delegate { };

        public static void Demarrer()
        {
            // Une fenêtre qui couvre tout l'écran = rien à voir dessous, donc rien à décoder.
            var t = new Timer { Interval = 1000, Enabled = true };
            t.Tick += delegate
            {
                if (affiches.Count + Config.Active.Widgets.Count == 0) return;
                fenetres = Bureau.Fenetres();
                foreach (var m in affiches.Values) m.Jouer(!m.Couverts.All(Couvert));
            };
        }

        public static bool Couvert(Screen e) { return fenetres.Any(r => r.Contains(e.WorkingArea)); }

        // Les écrans qui partagent le fond de celui-ci, lui compris, même débranchés.
        public static List<string> Groupe(string ecran)
        {
            var e = Config.Active.Etendus;
            return e.Contains(ecran) && e.Count > 1 ? e : new List<string> { ecran };
        }

        // La surface sur laquelle s'étale le fond de cet écran.
        public static Rectangle Zone(Screen ecran)
        {
            var g = Groupe(Ecrans.Cle(ecran));
            return Screen.AllScreens.Where(s => g.Contains(Ecrans.Cle(s))).Select(s => s.Bounds).Aggregate(ecran.Bounds, Rectangle.Union);
        }

        public static void Choisir(string ecran, string fichier)
        {
            var c = Config.Active;
            foreach (var e in Groupe(ecran)) if (fichier == null) c.Fonds.Remove(e); else c.Fonds[e] = fichier;
            if (fichier != null && !c.Bibliotheque.Contains(fichier, StringComparer.OrdinalIgnoreCase)) c.Bibliotheque.Insert(0, fichier);
            Config.Ecrire();
            Afficher(ecran);
            Widgets.RemettreDevant();
            Change();
        }

        // Le nouvel écran prend le fond du groupe ; celui qui en sort garde ce fond, pour lui seul.
        public static void Etendre(string ecran, bool oui)
        {
            var c = Config.Active;
            if (oui)
            {
                c.Etendus.Add(ecran);
                var modele = c.Etendus.FirstOrDefault(c.Fonds.ContainsKey);
                if (modele != null) foreach (var e in Groupe(ecran)) c.Fonds[e] = c.Fonds[modele];
            }
            else c.Etendus.Remove(ecran);
            Config.Ecrire();
            ToutAfficher();
        }

        public static void ToutAfficher()
        {
            ToutRetirer();
            Problemes.Clear();
            foreach (var e in Config.Active.Fonds.Keys.GroupBy(e => Groupe(e)[0]).Select(g => g.First()).ToList()) Afficher(e);
            Widgets.ToutAfficher();
            Change();
        }

        static void Afficher(string ecran)
        {
            var groupe = Groupe(ecran);
            var cle = groupe[0];
            Mur ancien;
            if (affiches.TryGetValue(cle, out ancien)) { ancien.Dispose(); affiches.Remove(cle); }
            Action<string> signaler = m => { foreach (var e in groupe) Problemes[e] = m; };
            foreach (var e in groupe) Problemes.Remove(e);
            string fichier;
            var ecrans = groupe.Select(Ecrans.Trouver).Where(s => s != null).ToArray();
            if (ecrans.Length == 0 || !Config.Active.Fonds.TryGetValue(ecran, out fichier)) return;
            if (!File.Exists(fichier)) { signaler("Fichier introuvable. Choisis-le à nouveau."); return; }
            try { affiches[cle] = new Mur(ecrans, fichier, m => { signaler(m); Change(); }); }
            catch (Exception e)
            {
                signaler(e is ArgumentException || e is OutOfMemoryException
                    ? "Cette image est illisible. Essaie un JPG ou un PNG." : "Affichage impossible : " + e.Message);
            }
        }

        public static void ToutRetirer()
        {
            foreach (var m in affiches.Values) m.Dispose();
            affiches.Clear();
        }
    }
}
