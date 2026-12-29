// Écran verrouillé : Windows n'y accepte pas de vidéo, alors Vitrail y met une image fixe du fond de l'écran principal.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Windows.Foundation;
using Windows.Media.Editing;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.System.UserProfile;

namespace Vitrail
{
    static class Verrouillage
    {
        static readonly string Origine = Path.Combine(Program.Donnees, "verrou-origine");
        static readonly string Copie = Path.Combine(Program.Donnees, "verrou.png");
        static Task file = Task.FromResult(0);   // une opération à la fois
        public static string Probleme;
        public static event Action Change = delegate { };

        public static void Regler(bool oui)
        {
            Config.Active.Verrouillage = oui;
            Config.Ecrire();
            Actualiser();
        }

        // Appelé à chaque changement de fond ; ne fait rien si l'image est déjà la bonne.
        public static void Actualiser()
        {
            var c = Config.Active;
            var ecran = Screen.PrimaryScreen;
            string fichier;
            bool poser = c.Fonds.TryGetValue(Ecrans.Cle(ecran), out fichier) && File.Exists(fichier) && c.Verrouillage;
            var zone = Murs.Zone(ecran);
            var voulue = poser ? fichier + "|" + File.GetLastWriteTimeUtc(fichier).Ticks + "|" + ecran.Bounds + "|" + zone : null;
            if (voulue == c.ImageVerrou) return;
            bool premiere = c.ImageVerrou == null;
            c.ImageVerrou = voulue;
            Config.Ecrire();
            Probleme = null;
            var retour = SynchronizationContext.Current;
            file = file.ContinueWith(_ =>
            {
                try
                {
                    if (!poser) { Rendre(); return; }
                    if (premiere) Garder();
                    using (var i = Extraire(fichier)) Dessiner(i, ecran.Bounds, zone).Save(Copie, ImageFormat.Png);
                    if (!Program.Essai) Poser(Copie);   // les essais ne touchent pas au vrai écran verrouillé
                }
                catch (Exception e)
                {
                    retour.Post(x =>
                    {
                        if (c.ImageVerrou == voulue) { c.ImageVerrou = null; Config.Ecrire(); }
                        Probleme = "L'écran verrouillé n'a pas pu changer : " + e.GetBaseException().Message.Trim();
                        Change();
                    }, null);
                }
            }, TaskScheduler.Default);
        }

        public static void Poser(string image)
        {
            var action = LockScreen.SetImageFileAsync(Attendre(StorageFile.GetFileFromPathAsync(image)));
            Finir(action);
            action.GetResults();
        }

        // Le compilateur fourni dans Windows ne sait pas utiliser « await » ici, faute du kit de développement.
        static void Finir(IAsyncInfo action)
        {
            for (int i = 0; action.Status == AsyncStatus.Started; i++)
            {
                if (i == 1500) { action.Cancel(); throw new TimeoutException("Windows ne répond pas."); }
                Thread.Sleep(20);
            }
        }

        static T Attendre<T>(IAsyncOperation<T> action) { Finir(action); return action.GetResults(); }

        static byte[] Lire(IRandomAccessStream de)
        {
            var lecteur = new DataReader(de.GetInputStreamAt(0));
            var charge = lecteur.LoadAsync((uint)de.Size);
            Finir(charge);
            var octets = new byte[charge.GetResults()];
            lecteur.ReadBytes(octets);
            return octets;
        }

        static void Garder()
        {
            if (Program.Essai) return;
            Directory.CreateDirectory(Program.Donnees);
            File.Delete(Origine);
            // « Windows à la une » n'est pas une image : rien à garder, l'utilisateur le remettra dans les Paramètres.
            if (1.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager",
                "RotatingLockScreenEnabled", 0))) return;
            using (var de = LockScreen.GetImageStream())
                if (de != null) File.WriteAllBytes(Origine, Lire(de));
        }

        // Remet l'image d'avant, ou ouvre la page des Paramètres quand Windows ne permet pas de le faire.
        public static void Rendre()
        {
            if (Program.Essai) return;
            if (File.Exists(Origine)) { Poser(Origine); File.Delete(Origine); }
            else Process.Start("ms-settings:lockscreen");
        }

        static Image Extraire(string fichier)
        {
            if (Mur.Images.Contains(Path.GetExtension(fichier).ToLowerInvariant())) return Mur.Ouvrir(fichier);
            var clip = Attendre(MediaClip.CreateFromFileAsync(Attendre(StorageFile.GetFileFromPathAsync(Path.GetFullPath(fichier)))));
            var film = new MediaComposition();
            film.Clips.Add(clip);
            var p = clip.GetVideoEncodingProperties();
            // Au tiers de la vidéo : le début est souvent noir.
            using (var i = Attendre(film.GetThumbnailAsync(TimeSpan.FromTicks(clip.OriginalDuration.Ticks / 3), (int)p.Width, (int)p.Height, VideoFramePrecision.NearestFrame)))
                return Image.FromStream(new MemoryStream(Lire(i)));
        }

        // La part du fond visible sur cet écran.
        static Bitmap Dessiner(Image i, Rectangle ecran, Rectangle zone)
        {
            var b = new Bitmap(ecran.Width, ecran.Height, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(b))
            {
                g.TranslateTransform(zone.X - ecran.X, zone.Y - ecran.Y);
                Mur.Dessiner(g, i, zone.Size);
            }
            return b;
        }
    }
}
