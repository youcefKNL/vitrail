// La fenêtre de réglages. Créée à l'ouverture seulement, pour rester léger en arrière-plan.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Screen = System.Windows.Forms.Screen;

namespace Vitrail
{
    sealed class Reglages
    {
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(long taille, int options, out IntPtr bitmap); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string chemin, IntPtr b, [In] ref Guid iid, out IShellItemImageFactory i);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int t);

        const string Filtre = "Vidéos et images|*.mp4;*.mov;*.m4v;*.wmv;*.webm;*.mkv;*.avi;*.gif;*.jpg;*.jpeg;*.png;*.bmp|Tous les fichiers|*.*";
        public readonly Window Fenetre;
        readonly Canvas scene;
        readonly TextBlock nom, etat;
        readonly Button retirer;
        string choisi = Screen.PrimaryScreen.DeviceName;

        public Reglages()
        {
            using (var x = Assembly.GetExecutingAssembly().GetManifestResourceStream("Reglages.xaml"))
                Fenetre = (Window)XamlReader.Load(x);
            bool sombre = 0.Equals(Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1));
            Couleur("Fond", sombre ? "#1E1E1E" : "#F5F5F7");
            Couleur("Carte", sombre ? "#2C2C2E" : "#FFFFFF");
            Couleur("Discret", sombre ? "#48484A" : "#E3E3E8");
            Couleur("Rail", sombre ? "#7C7C80" : "#8E8E93");
            Couleur("Texte", sombre ? "#F5F5F7" : "#1D1D1F");
            Couleur("Second", sombre ? "#AEAEB2" : "#636366");
            Couleur("Accent", "#0071E3");
            Fenetre.Icon = Imaging.CreateBitmapSourceFromHIcon(
                System.Drawing.Icon.ExtractAssociatedIcon(System.Windows.Forms.Application.ExecutablePath).Handle,
                Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            Fenetre.SourceInitialized += delegate
            {
                int v = sombre ? 1 : 0;
                DwmSetWindowAttribute(new WindowInteropHelper(Fenetre).Handle, 20, ref v, 4);
            };

            scene = (Canvas)Fenetre.FindName("Scene");
            nom = (TextBlock)Fenetre.FindName("Nom");
            etat = (TextBlock)Fenetre.FindName("Etat");
            retirer = (Button)Fenetre.FindName("Retirer");
            retirer.Click += delegate { Murs.Choisir(choisi, null); };
            ((Button)Fenetre.FindName("Choisir")).Click += delegate
            {
                var d = new OpenFileDialog { Filter = Filtre, Title = "Choisir un fond" };
                if (d.ShowDialog(Fenetre) == true) Murs.Choisir(choisi, d.FileName);
            };
            var demarrage = (CheckBox)Fenetre.FindName("Demarrage");
            demarrage.IsChecked = Program.AuDemarrage;
            demarrage.Click += delegate { Program.AuDemarrage = demarrage.IsChecked == true; };

            Murs.Change += Dessiner;
            Fenetre.Closed += delegate { Murs.Change -= Dessiner; };
            Dessiner();
            System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(Fenetre);
        }

        void Couleur(string cle, string valeur)
        {
            Fenetre.Resources[cle] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(valeur));
        }

        public void Montrer()
        {
            Fenetre.Show();
            if (Fenetre.WindowState == WindowState.Minimized) Fenetre.WindowState = WindowState.Normal;
            Fenetre.Activate();
        }

        static string Titre(Screen s) { return "Écran " + s.DeviceName.Replace(@"\\.\DISPLAY", ""); }

        // Maquette des écrans, disposés comme sur le bureau.
        void Dessiner()
        {
            var ecrans = Screen.AllScreens;
            if (ecrans.All(s => s.DeviceName != choisi)) choisi = Screen.PrimaryScreen.DeviceName;
            bool avaitFocus = scene.IsKeyboardFocusWithin;
            scene.Children.Clear();
            var tout = ecrans.Select(s => s.Bounds).Aggregate(System.Drawing.Rectangle.Union);
            double k = Math.Min(scene.Width / tout.Width, scene.Height / tout.Height);
            foreach (var s in ecrans)
            {
                var ecran = s.DeviceName;
                var t = new RadioButton {
                    Style = (Style)Fenetre.FindResource("Ecran"), Content = Titre(s), IsChecked = ecran == choisi,
                    Width = s.Bounds.Width * k, Height = s.Bounds.Height * k,
                    Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3C)) };
                Canvas.SetLeft(t, (s.Bounds.X - tout.X) * k + (scene.Width - tout.Width * k) / 2);
                Canvas.SetTop(t, (s.Bounds.Y - tout.Y) * k + (scene.Height - tout.Height * k) / 2);
                t.Checked += delegate { choisi = ecran; Decrire(); };
                t.Drop += (o, e) =>
                {
                    var f = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (f == null || !File.Exists(f[0])) return;
                    choisi = ecran;
                    Murs.Choisir(ecran, f[0]);
                };
                scene.Children.Add(t);
                if (avaitFocus && ecran == choisi) t.Focus();
                string fichier;
                if (Murs.Choix.TryGetValue(ecran, out fichier)) Vignette(fichier, t);
            }
            Decrire();
        }

        void Decrire()
        {
            var s = Screen.AllScreens.FirstOrDefault(x => x.DeviceName == choisi) ?? Screen.PrimaryScreen;
            nom.Text = Titre(s) + (s.Primary ? " (principal)" : "");
            string fichier, probleme;
            bool a = Murs.Choix.TryGetValue(choisi, out fichier);
            etat.Text = Murs.Problemes.TryGetValue(choisi, out probleme) ? probleme
                : a ? Path.GetFileName(fichier) : "Dépose une vidéo ou une image sur l'écran.";
            retirer.Visibility = a ? Visibility.Visible : Visibility.Collapsed;
        }

        // La vignette que l'Explorateur affiche déjà ; hors du fil principal car elle peut être lente.
        void Vignette(string fichier, RadioButton cible)
        {
            var fil = new Thread(() =>
            {
                IntPtr h = IntPtr.Zero;
                try
                {
                    var iid = typeof(IShellItemImageFactory).GUID;
                    IShellItemImageFactory f;
                    SHCreateItemFromParsingName(fichier, IntPtr.Zero, ref iid, out f);
                    if (f.GetImage(((long)600 << 32) | 600, 0x9 /* vraie vignette, pas l'icône */, out h) != 0) return;
                    var i = Imaging.CreateBitmapSourceFromHBitmap(h, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    i.Freeze();
                    Fenetre.Dispatcher.BeginInvoke(new Action(() =>
                        cible.Background = new ImageBrush(i) { Stretch = Stretch.UniformToFill }));
                }
                catch (Exception) { }   // pas de vignette : le cadre gris suffit
                finally { if (h != IntPtr.Zero) DeleteObject(h); }
            });
            fil.SetApartmentState(ApartmentState.STA);
            fil.IsBackground = true;
            fil.Start();
        }
    }
}
