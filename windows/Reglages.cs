// La fenêtre de réglages. Créée à l'ouverture seulement, pour rester léger en arrière-plan.
using System;
using System.Collections.Generic;
using System.Globalization;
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

        static readonly string[] Formats = Mur.Videos.Concat(Mur.Images).ToArray();
        public readonly Window Fenetre;
        readonly Canvas scene;
        readonly TextBlock nom, etat;
        readonly Button retirer;
        readonly Dictionary<string, BitmapSource> vignettes = new Dictionary<string, BitmapSource>();
        string choisi = Ecrans.Cle(Screen.PrimaryScreen);
        bool remplit;   // vrai pendant que le code, et non l'utilisateur, change les contrôles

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
            Couleur("Leve", sombre ? "#6C6C70" : "#FFFFFF");
            Couleur("Accent", "#0071E3");
            Couleur("LienTexte", sombre ? "#4DA3FF" : "#0066CC");
            Fenetre.Icon = Imaging.CreateBitmapSourceFromHIcon(
                System.Drawing.Icon.ExtractAssociatedIcon(System.Windows.Forms.Application.ExecutablePath).Handle,
                Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            Fenetre.SourceInitialized += delegate
            {
                int v = sombre ? 1 : 0;
                DwmSetWindowAttribute(new WindowInteropHelper(Fenetre).Handle, 20, ref v, 4);
            };

            scene = Trouver<Canvas>("Scene");
            nom = Trouver<TextBlock>("Nom");
            etat = Trouver<TextBlock>("Etat");
            retirer = Trouver<Button>("Retirer");
            retirer.Click += delegate { Murs.Choisir(choisi, null); };
            Basculer(Trouver<CheckBox>("Verrou"), () => Config.Active.Verrouilles.Contains(choisi), oui =>
            {
                if (oui) Config.Active.Verrouilles.Add(choisi); else Config.Active.Verrouilles.Remove(choisi);
                Config.Ecrire();
                Curseur.Actualiser();
            });
            RoutedEventHandler onglet = delegate
            {
                bool w = Trouver<RadioButton>("OngletWidgets").IsChecked == true;
                Trouver<UIElement>("PageWidgets").Visibility = w ? Visibility.Visible : Visibility.Collapsed;
                Trouver<UIElement>("PageFonds").Visibility = w ? Visibility.Collapsed : Visibility.Visible;
                if (!w && Widgets.EnPlacement != null) Widgets.Placer(null);
                if (w) Widgets.LireMesures(RemplirWidgets);
            };
            Trouver<RadioButton>("OngletWidgets").Checked += onglet;
            Trouver<RadioButton>("OngletFonds").Checked += onglet;
            Fenetre.AllowDrop = true;
            Fenetre.Drop += (o, e) => { Ajouter(e.Data.GetData(DataFormats.FileDrop) as string[]); };
            Trouver<Button>("QuestionNon").Click += delegate { Repondre(false); };
            Trouver<Button>("QuestionOui").Click += delegate { Repondre(true); };
            BrancherWidgets();
            var demarrage = Trouver<CheckBox>("Demarrage");
            demarrage.IsChecked = Program.AuDemarrage;
            Basculer(demarrage, () => Program.AuDemarrage, oui => Program.AuDemarrage = oui);

            var verrouillage = Trouver<CheckBox>("Verrouillage");
            verrouillage.IsChecked = Config.Active.Verrouillage;
            Basculer(verrouillage, () => Config.Active.Verrouillage, oui => { Verrouillage.Regler(oui); DireVerrouillage(); });
            DireVerrouillage();
            Verrouillage.Change += DireVerrouillage;

            var lien = Trouver<TextBox>("Lien");
            Action ajouterLien = () => { if (Lien.Occupe) Lien.Annuler(); else Lien.Telecharger(lien.Text); };
            Trouver<Button>("AjouterLien").Click += delegate { ajouterLien(); };
            lien.KeyDown += (o, e) => { if (e.Key == System.Windows.Input.Key.Enter && !Lien.Occupe) ajouterLien(); };
            Trouver<System.Windows.Documents.Hyperlink>("Inspiration").RequestNavigate += (o, e) => System.Diagnostics.Process.Start(e.Uri.AbsoluteUri);
            Lien.Change += DireLien;
            DireLien(null);

            Murs.Change += Dessiner;
            Widgets.Change += RemplirWidgets;
            Fenetre.Closed += delegate
            {
                Verrouillage.Change -= DireVerrouillage;
                Lien.Change -= DireLien;
                Murs.Change -= Dessiner;
                Widgets.Change -= RemplirWidgets;
                if (Widgets.EnPlacement != null) Widgets.Placer(null);
            };
            Dessiner();
            System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(Fenetre);
        }

        void DireVerrouillage()
        {
            Trouver<TextBlock>("EtatVerrouillage").Text = Verrouillage.Probleme
                ?? "Une image fixe du fond de l'écran principal : Windows n'y accepte pas de vidéo. Si tu utilisais « Windows à la une », tu devras le remettre toi-même dans les Paramètres.";
        }

        void DireLien(string video)
        {
            if (video != null) { Trouver<TextBox>("Lien").Clear(); Lister(); }
            Trouver<TextBlock>("EtatLien").Text = Lien.Message ?? "YouTube et la plupart des sites. Seulement pour des vidéos que tu as le droit de télécharger.";
            Trouver<Button>("AjouterLien").Content = Lien.Occupe ? "Annuler" : "Ajouter";
        }

        T Trouver<T>(string n) { return (T)Fenetre.FindName(n); }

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

        // Maquette des écrans, disposés comme sur le bureau.
        void Dessiner()
        {
            var ecrans = Ecrans.Tous();
            var cles = ecrans.Select(Ecrans.Cle).ToArray();
            if (!cles.Contains(choisi)) choisi = Ecrans.Cle(Screen.PrimaryScreen);
            bool avaitFocus = scene.IsKeyboardFocusWithin;
            scene.Children.Clear();
            var etendre = Trouver<WrapPanel>("Etendre");
            int focus = etendre.Children.Cast<UIElement>().ToList().FindIndex(x => x.IsKeyboardFocused);
            etendre.Children.Clear();
            Trouver<UIElement>("BlocEtendre").Visibility = ecrans.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            var tout = ecrans.Select(s => s.Bounds).Aggregate(System.Drawing.Rectangle.Union);
            double k = Math.Min(scene.Width / tout.Width, scene.Height / tout.Height);
            for (int i = 0; i < ecrans.Length; i++)
            {
                var s = ecrans[i];
                var ecran = cles[i];
                var t = new RadioButton {
                    Style = (Style)Fenetre.FindResource("Ecran"), Content = (s.Bounds.Width * k < 56 ? "" : "Écran ") + (i + 1), IsChecked = ecran == choisi,
                    Width = s.Bounds.Width * k, Height = s.Bounds.Height * k, Background = Gris };
                AutomationProperties.SetName(t, "Écran " + (i + 1));
                Canvas.SetLeft(t, (s.Bounds.X - tout.X) * k + (scene.Width - tout.Width * k) / 2);
                Canvas.SetTop(t, (s.Bounds.Y - tout.Y) * k + (scene.Height - tout.Height * k) / 2);
                t.Checked += delegate
                {
                    choisi = ecran;
                    if (Widgets.EnPlacement != null) Widgets.Placer(null);
                    Decrire(); Lister(); RemplirWidgets();
                };
                t.Drop += (o, e) =>
                {
                    e.Handled = true;
                    var f = Lisibles(e.Data.GetData(DataFormats.FileDrop) as string[]);
                    if (f.Count == 0) return;
                    choisi = ecran;
                    Ajouter(f.ToArray());
                    Murs.Choisir(ecran, f[0]);
                };
                scene.Children.Add(t);
                if (avaitFocus && ecran == choisi) t.Focus();
                string fichier;
                if (Config.Active.Fonds.TryGetValue(ecran, out fichier))
                {
                    var groupe = Murs.Groupe(ecran);
                    Vignette(fichier, t, s.Bounds, ecrans.Where((x, n) => groupe.Contains(cles[n])).Select(x => x.Bounds).Aggregate(System.Drawing.Rectangle.Union));
                }
                var p = new CheckBox { Content = "Écran " + (i + 1), IsChecked = Config.Active.Etendus.Contains(ecran), Style = (Style)Fenetre.FindResource("Pastille") };
                AutomationProperties.SetName(p, "Étendre le fond sur l'écran " + (i + 1));
                // Après le clic : le dessin remplace cette case.
                Basculer(p, () => Config.Active.Etendus.Contains(ecran), oui => Fenetre.Dispatcher.BeginInvoke(new Action(() => Murs.Etendre(ecran, oui))));
                etendre.Children.Add(p);
                if (focus == i) p.Focus();
            }
            Decrire();
            Lister();
            RemplirWidgets();
        }

        static readonly Brush Gris = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3C));

        void Decrire()
        {
            var cles = Ecrans.Tous().Select(Ecrans.Cle).ToList();
            nom.Text = "Écran " + (cles.IndexOf(choisi) + 1) + (choisi == Ecrans.Cle(Screen.PrimaryScreen) ? " (principal)" : "");
            string fichier, probleme;
            bool a = Config.Active.Fonds.TryGetValue(choisi, out fichier);
            etat.Text = Murs.Problemes.TryGetValue(choisi, out probleme) ? probleme
                : Config.Active.Etendus.Count == 1 && Config.Active.Etendus[0] == choisi ? "Coche au moins un autre écran pour étendre le fond."
                : a ? Path.GetFileName(fichier) + (Murs.Groupe(choisi).Count > 1 ? ", étendu" : "") : "Choisis un fond ci-dessous, ou dépose un fichier sur l'écran.";
            retirer.Visibility = a ? Visibility.Visible : Visibility.Collapsed;
            Trouver<CheckBox>("Verrou").IsChecked = Config.Active.Verrouilles.Contains(choisi);
            Trouver<UIElement>("BlocVerrou").Visibility = choisi == Ecrans.Cle(Screen.PrimaryScreen) ? Visibility.Collapsed : Visibility.Visible;
        }

        // ---------- Bibliothèque ----------

        // Garde les images et les vidéos ; un dossier déposé apporte tout son contenu.
        static List<string> Lisibles(string[] chemins)
        {
            return (chemins ?? new string[0])
                .SelectMany(c => Directory.Exists(c) ? Directory.GetFiles(c) : new[] { c })
                .Where(f => File.Exists(f) && Formats.Contains(Path.GetExtension(f).ToLowerInvariant())).ToList();
        }

        void Ajouter(string[] chemins)
        {
            var b = Config.Active.Bibliotheque;
            var neufs = Lisibles(chemins).Where(f => !b.Contains(f, StringComparer.OrdinalIgnoreCase)).ToList();
            if (neufs.Count == 0) return;
            b.InsertRange(0, neufs);
            Config.Ecrire();
            Lister();
        }

        void Lister()
        {
            var panneau = Trouver<WrapPanel>("Bibliotheque");
            var focus = panneau.Children.OfType<Button>().Where(b => b.IsKeyboardFocused).Select(b => (string)b.Tag).FirstOrDefault();
            panneau.Children.Clear();
            var plus = new Button { Style = (Style)Fenetre.FindResource("Vignette"), ToolTip = "Ajouter des vidéos ou des images", BorderBrush = Brushes.Transparent,
                Content = new TextBlock { Text = "+", FontSize = 30, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) } };
            plus.SetResourceReference(Control.BackgroundProperty, "Discret");
            plus.SetResourceReference(Control.ForegroundProperty, "Texte");
            AutomationProperties.SetName(plus, "Ajouter des vidéos ou des images");
            plus.Click += delegate
            {
                var d = new OpenFileDialog { Multiselect = true, Title = "Ajouter à la bibliothèque",
                    Filter = "Vidéos et images|*" + string.Join(";*", Formats) };
                if (d.ShowDialog(Fenetre) == true) Ajouter(d.FileNames);
            };
            panneau.Children.Add(plus);

            string actuel;
            Config.Active.Fonds.TryGetValue(choisi, out actuel);
            foreach (var fichier in Config.Active.Bibliotheque)
            {
                var f = fichier;
                bool ici = f.Equals(actuel, StringComparison.OrdinalIgnoreCase), video = Mur.Videos.Contains(Path.GetExtension(f).ToLowerInvariant());
                var b = new Button { Style = (Style)Fenetre.FindResource("Vignette"), Tag = f, ToolTip = Path.GetFileName(f), Background = Gris, BorderBrush = Brushes.Transparent };
                if (ici) b.SetResourceReference(Control.BorderBrushProperty, "Accent");
                var dessus = new Grid();
                b.Content = dessus;
                if (video)
                    dessus.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0xB3, 0, 0, 0)), CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 1, 7, 2),
                        Margin = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                        Child = new TextBlock { Text = "Vidéo", FontSize = 11, Foreground = Brushes.White } });
                AutomationProperties.SetName(b, Path.GetFileName(f) + (video ? ", vidéo" : ", image") + (ici ? ", fond actuel" : ""));
                b.Click += delegate { Murs.Choisir(choisi, f); };
                Action oter = () => Demander("Retirer ce fond de la bibliothèque ?",
                    "« " + Path.GetFileNameWithoutExtension(f) + " »\nLe fichier reste sur ton ordinateur.", "Retirer",
                    () => { Config.Active.Bibliotheque.Remove(f); Config.Ecrire(); Lister(); });
                var croix = new Button { Style = (Style)Fenetre.FindResource("Croix"), IsTabStop = false };   // au clavier : touche Suppr
                AutomationProperties.SetName(croix, "Retirer " + Path.GetFileName(f));
                croix.Click += (o, e) => { e.Handled = true; oter(); };
                dessus.Children.Add(croix);
                b.KeyDown += (o, e) => { if (e.Key == System.Windows.Input.Key.Delete) oter(); };
                panneau.Children.Add(b);
                Vignette(f, b);
                if (f == focus) b.Focus();
            }
        }

        // Confirmation dans la fenêtre. Échap et « Annuler », choisi d'avance, ne font rien.
        void Demander(string titre, string texte, string action, Action faire)
        {
            Trouver<TextBlock>("QuestionTitre").Text = titre;
            Trouver<TextBlock>("QuestionTexte").Text = texte;
            Trouver<Button>("QuestionOui").Content = action;
            accepter = faire;
            avantQuestion = System.Windows.Input.Keyboard.FocusedElement;
            Trouver<UIElement>("Question").Visibility = Visibility.Visible;
            Trouver<Button>("QuestionNon").Focus();
        }

        void Repondre(bool oui)
        {
            var faire = accepter;
            Trouver<UIElement>("Question").Visibility = Visibility.Collapsed;
            if (avantQuestion != null) avantQuestion.Focus();
            accepter = null;
            if (oui && faire != null) faire();
        }

        Action accepter;
        IInputElement avantQuestion;

        // ---------- Widgets ----------

        void BrancherWidgets()
        {
            var p = Config.Active.Priere;
            Action appliquer = () => { Config.Ecrire(); Widgets.Redessiner(); };
            Trouver<Button>("Placer").Click += delegate { Widgets.Placer(Widgets.EnPlacement == null ? choisi : null); };
            foreach (var type in new[] { Widgets.Capteurs, Widgets.Prieres })
            {
                var t = type;
                Basculer(Trouver<CheckBox>(t == Widgets.Capteurs ? "Capteurs" : "Prieres"),
                    () => Config.Active.Widgets.Any(w => w.Ecran == choisi && w.Type == t), oui => Widgets.Montrer(choisi, t, oui));
            }
            Trouver<Button>("ActiverLecteur").Click += delegate
            {
                if (Lecteur.Demander("--installer-capteurs")) RemplirWidgets();
                else Trouver<TextBlock>("AideMesures").Text = "Le lecteur n'a pas été installé. Clique sur Activer et accepte la demande de Windows.";
            };
            foreach (var m in Mesure.Toutes)
                Pastille("Mesures", m.Titre, m.Id, Config.Active.Mesures, Widgets.ToutAfficher);
            for (int i = 0; i < 6; i++)
                if (i != 1) Pastille("Sonner", Priere.Noms[i], Priere.Noms[i], p.Sonner, Widgets.Redessiner);

            Trouver<TextBox>("Ville").TextChanged += delegate { if (!remplit) { p.Ville = Trouver<TextBox>("Ville").Text.Trim(); appliquer(); } };
            Nombre("Latitude", -65, 65, v => p.Latitude = v, appliquer);
            Nombre("Longitude", -180, 180, v => p.Longitude = v, appliquer);
            Nombre("Angle", 10, 20, v => p.Angle = v, appliquer);
            Trouver<Button>("Calendrier").Click += delegate
            {
                var d = new OpenFileDialog { Title = "Calendrier de la mosquée", Filter = "Calendrier|*.txt;*.csv" };
                if (d.ShowDialog(Fenetre) != true) return;
                try { Priere.LireCalendrier(d.FileName); }
                catch (Exception e) { Trouver<TextBlock>("NomCalendrier").Text = e.Message; return; }
                p.Calendrier = d.FileName; appliquer(); RemplirWidgets();
            };
            Trouver<Button>("OterCalendrier").Click += delegate { p.Calendrier = null; appliquer(); RemplirWidgets(); };
            Trouver<Button>("Adhan").Click += delegate
            {
                var d = new OpenFileDialog { Title = "Son de l'adhan", Filter = "Sons|*.mp3;*.m4a;*.wav;*.wma;*.flac" };
                if (d.ShowDialog(Fenetre) == true) { p.Adhan = d.FileName; appliquer(); RemplirWidgets(); }
            };
            Trouver<Button>("Ecouter").Click += delegate
            {
                if (Widgets.AdhanEnCours) Widgets.ArreterAdhan();
                else Widgets.JouerAdhan(() => Trouver<TextBlock>("NomAdhan").Text = "Son illisible ou introuvable. Essaie un MP3.");
            };
            Trouver<Slider>("Volume").ValueChanged += (o, e) => { if (!remplit) { p.Volume = e.NewValue; Config.Ecrire(); } };
        }

        // Pas « Click » : les lecteurs d'écran ne le déclenchent pas. Sans effet quand l'affichage ne fait que suivre le réglage.
        static void Basculer(CheckBox c, Func<bool> actuel, Action<bool> faire)
        {
            RoutedEventHandler h = delegate { bool oui = c.IsChecked == true; if (oui != actuel()) faire(oui); };
            c.Checked += h;
            c.Unchecked += h;
        }

        void Pastille(string panneau, string texte, string id, List<string> liste, Action apres)
        {
            var c = new CheckBox { Content = texte, Tag = id, IsChecked = liste.Contains(id), Style = (Style)Fenetre.FindResource("Pastille") };
            Basculer(c, () => liste.Contains(id), oui =>
            {
                if (oui) liste.Add(id); else liste.Remove(id);
                Config.Ecrire();
                apres();
            });
            Trouver<WrapPanel>(panneau).Children.Add(c);
        }

        void Nombre(string champ, double min, double max, Action<double> ecrire, Action apres)
        {
            var t = Trouver<TextBox>(champ);
            t.TextChanged += delegate
            {
                if (remplit) return;
                double v;
                bool ok = double.TryParse(t.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= min && v <= max;
                if (ok) t.SetResourceReference(Control.BorderBrushProperty, "Rail"); else t.BorderBrush = Brushes.Red;
                t.ToolTip = ok ? null : "Un nombre entre " + min + " et " + max;
                if (ok) { ecrire(v); apres(); }
            };
        }

        void RemplirWidgets()
        {
            remplit = true;
            var p = Config.Active.Priere;
            Func<string, bool> montre = t => Config.Active.Widgets.Any(w => w.Ecran == choisi && w.Type == t);
            bool capteurs = montre(Widgets.Capteurs), prieres = montre(Widgets.Prieres), pose = Widgets.EnPlacement != null;
            Trouver<CheckBox>("Capteurs").IsChecked = capteurs;
            Trouver<CheckBox>("Prieres").IsChecked = prieres;
            var placer = Trouver<Button>("Placer");
            placer.Content = pose ? "Terminer" : "Placer sur l'écran";
            placer.IsEnabled = capteurs || prieres;
            placer.Opacity = placer.IsEnabled ? 1 : .45;
            Trouver<TextBlock>("AidePlacer").Text = pose
                ? "Sur l'écran, fais glisser les widgets. Coin bleu ou molette : taille. Flèches : au pixel près."
                : placer.IsEnabled ? "Déplace les widgets directement sur l'écran." : "Active un widget pour l'afficher sur cet écran.";

            bool lecteur = Lecteur.Installe;
            var absentes = new List<string>();
            foreach (CheckBox c in Trouver<WrapPanel>("Mesures").Children)
            {
                var m = Mesure.Trouver((string)c.Tag);
                bool la = Widgets.Mesures.Count == 0 || Widgets.Mesures.ContainsKey(m.Id) || m.Lecteur && lecteur;
                c.Opacity = la ? 1 : .55;
                if (!la && !m.Lecteur) absentes.Add(m.Titre);
            }
            Trouver<UIElement>("ActiverLecteur").Visibility = lecteur ? Visibility.Collapsed : Visibility.Visible;
            Trouver<TextBlock>("AideMesures").Text = !lecteur
                ? "La température CPU, le point chaud et la puissance GPU demandent un petit lecteur avec droits administrateur. Il ne tourne que si l'une de ces mesures est affichée."
                : absentes.Count > 0 ? "Pas de valeur sur ce PC : " + string.Join(", ", absentes) + "." : "";

            Action<string, string> ecrire = (n, v) => { var t = Trouver<TextBox>(n); if (!t.IsKeyboardFocused) t.Text = v; };
            ecrire("Ville", p.Ville);
            ecrire("Latitude", p.Latitude.ToString(CultureInfo.InvariantCulture));
            ecrire("Longitude", p.Longitude.ToString(CultureInfo.InvariantCulture));
            ecrire("Angle", p.Angle.ToString(CultureInfo.InvariantCulture));
            Trouver<TextBlock>("NomCalendrier").Text = p.Calendrier == null ? "Mosquée : aucun calendrier, horaires calculés" : "Mosquée : " + Path.GetFileName(p.Calendrier);
            Trouver<Button>("OterCalendrier").Visibility = p.Calendrier == null ? Visibility.Collapsed : Visibility.Visible;
            bool son = !string.IsNullOrEmpty(p.Adhan);
            Trouver<TextBlock>("NomAdhan").Text = son ? "Adhan : " + Path.GetFileName(p.Adhan) : "Adhan : aucun son";
            Trouver<Button>("Ecouter").Visibility = Trouver<UIElement>("BlocSonner").Visibility = son ? Visibility.Visible : Visibility.Collapsed;
            Trouver<Button>("Ecouter").Content = Widgets.AdhanEnCours ? "Arrêter" : "Écouter";
            Trouver<Slider>("Volume").Value = p.Volume;
            remplit = false;
        }

        // La vignette que l'Explorateur affiche déjà ; hors du fil principal car elle peut être lente.
        // La part de l'image visible sur un écran, quand elle s'étale sur la zone entière.
        public static Rect Part(System.Drawing.Size image, System.Drawing.Rectangle ecran, System.Drawing.Rectangle zone)
        {
            var r = Mur.Couvrir(image, zone.Size);
            return new Rect((double)(ecran.X - zone.X - r.X) / r.Width, (double)(ecran.Y - zone.Y - r.Y) / r.Height,
                (double)ecran.Width / r.Width, (double)ecran.Height / r.Height);
        }

        void Vignette(string fichier, Control cible, System.Drawing.Rectangle ecran = default(System.Drawing.Rectangle), System.Drawing.Rectangle zone = default(System.Drawing.Rectangle))
        {
            BitmapSource deja;
            Action<BitmapSource> poser = i => cible.Background = zone.IsEmpty ? new ImageBrush(i) { Stretch = Stretch.UniformToFill }
                : new ImageBrush(i) { Stretch = Stretch.Fill, Viewbox = Part(new System.Drawing.Size(i.PixelWidth, i.PixelHeight), ecran, zone) };
            if (vignettes.TryGetValue(fichier, out deja)) { poser(deja); return; }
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
                    Fenetre.Dispatcher.BeginInvoke(new Action(() => { vignettes[fichier] = i; poser(i); }));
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
