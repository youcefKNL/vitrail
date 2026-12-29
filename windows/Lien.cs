// « Coller un lien » : télécharge la vidéo avec yt-dlp, un outil libre récupéré au premier lien sur sa page GitHub officielle.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Vitrail
{
    public static class Lien
    {
        static readonly string Outils = Path.Combine(Program.Essai ? Program.Donnees : Program.Dossier, "outils");
        static readonly string Videos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Vitrail");
        static Process enCours;
        static bool annule;
        public static bool Occupe { get; private set; }
        public static string Message { get; private set; }
        public static event Action<string> Change = delegate { };   // la vidéo quand elle est prête, sinon null

        // Adresse web complète, ou null. « youtube.com/… » sans https est accepté.
        public static string Nettoyer(string texte)
        {
            texte = (texte ?? "").Trim();
            if (!texte.Contains("://")) texte = "https://" + texte;
            Uri u;
            return Uri.TryCreate(texte, UriKind.Absolute, out u) && (u.Scheme == "https" || u.Scheme == "http") && u.Host.Contains(".") ? u.AbsoluteUri : null;
        }

        // Le site d'inspiration proposé dans la fenêtre : sa page ne montre qu'un aperçu, la vidéo 4K est à côté.
        public static string Pleine(string adresse)
        {
            return Regex.Replace(adresse, @"^https?://(www\.livelywallpaper\.app/live-wallpapers|livelywallpaper\.app/live-wallpapers|cdn\.livelywallpaper\.app/wallpapers)/([\w-]+)/?(preview\.mp4)?([?#].*)?$", "https://cdn.livelywallpaper.app/wallpapers/$2/download.mp4");
        }

        // Le début du nom de fichier. L'empreinte de l'adresse distingue deux vidéos de même titre.
        static string Nom(string adresse)
        {
            var m = Regex.Match(adresse, @"^https://cdn\.livelywallpaper\.app/wallpapers/([\w-]+)/");
            using (var h = System.Security.Cryptography.SHA256.Create())
                return (m.Success ? m.Groups[1].Value : "%(title).80B")
                    + " [" + BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(adresse)), 0, 4).Replace("-", "").ToLowerInvariant() + "]";
        }

        public static void Telecharger(string texte)
        {
            if (Occupe) return;
            var adresse = Nettoyer(texte);
            if (adresse == null) { Message = "Ce n'est pas une adresse web. Copie le lien de la vidéo dans ton navigateur."; Change(null); return; }
            var fil = SynchronizationContext.Current;
            Action<string> dire = m => fil.Post(x => { if (Occupe) { Message = m; Change(null); } }, null);
            adresse = Pleine(adresse);
            Occupe = true; annule = false;
            Message = "Recherche de la vidéo…";
            Change(null);
            Task.Run(() =>
            {
                string video = null, fin;
                try { video = Chercher(adresse, dire); fin = "Ajoutée à la bibliothèque : " + Path.GetFileName(video); }
                catch (Exception e) { fin = annule ? "Téléchargement annulé." : e is WebException ? "Pas de connexion, ou GitHub ne répond pas. Réessaie plus tard." : e.Message; }
                fil.Post(x =>
                {
                    var b = Config.Active.Bibliotheque;
                    if (video != null && !b.Contains(video, StringComparer.OrdinalIgnoreCase)) { b.Insert(0, video); Config.Ecrire(); }
                    Occupe = false; Message = fin;
                    Change(video);
                }, null);
            });
        }

        public static void Annuler()
        {
            if (!Occupe) return;
            annule = true;
            var p = enCours;
            // yt-dlp se dédouble : il faut arrêter toute sa famille.
            if (p != null) try { Process.Start(new ProcessStartInfo("taskkill.exe", "/F /T /PID " + p.Id) { CreateNoWindow = true, UseShellExecute = false }).WaitForExit(); }
                catch (InvalidOperationException) { }   // déjà fini
        }

        static string Chercher(string adresse, Action<string> dire)
        {
            Directory.CreateDirectory(Outils);
            Directory.CreateDirectory(Videos);
            var ytdlp = Outil("yt-dlp/yt-dlp", "yt-dlp.exe", dire);
            var js = Outil("quickjs-ng/quickjs", "qjs-windows-x86_64.exe", dire);
            if (annule) throw new OperationCanceledException();
            dire("Recherche de la vidéo…");
            // H.264 d'abord : tous les PC le lisent. Pas de piste son, un fond est muet.
            var args = "--ignore-config --no-playlist --windows-filenames --encoding utf-8 --newline --no-mtime --max-filesize 2G --match-filter !is_live"
                + " --js-runtimes \"quickjs:" + js + "\" -f \"bv*[vcodec^=avc1][ext=mp4]/b[ext=mp4]/bv*[ext=mp4]/b\" -P \"" + Videos + "\""
                + " -o \"" + Nom(adresse) + ".%(ext)s\" --no-simulate --progress --print after_move:filepath -- \"" + adresse + "\"";
            string dernier = null;
            var erreurs = new StringBuilder();
            using (var p = new Process { StartInfo = new ProcessStartInfo(ytdlp, args) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 } })
            {
                p.ErrorDataReceived += (o, e) => { if (e.Data != null) lock (erreurs) erreurs.AppendLine(e.Data); };
                p.Start();
                enCours = p;
                try
                {
                    if (annule) Annuler();
                    p.BeginErrorReadLine();
                    int avant = -1;
                    for (string l; (l = p.StandardOutput.ReadLine()) != null;)
                    {
                        var m = Regex.Match(l, @"^\[download\]\s+(\d+)[.\d]*%");
                        if (m.Success) { int n = int.Parse(m.Groups[1].Value); if (n != avant) dire("Téléchargement : " + (avant = n) + " %"); }
                        else if (l.Trim() != "" && !l.StartsWith("[")) dernier = l.Trim();
                    }
                    p.WaitForExit();
                }
                finally { enCours = null; }
            }
            if (annule)
            {
                foreach (var f in Directory.GetFiles(Videos, "*.part").Concat(Directory.GetFiles(Videos, "*.ytdl")))
                    try { File.Delete(f); } catch (IOException) { }   // encore tenu quelques instants
                throw new OperationCanceledException();
            }
            if (dernier != null && File.Exists(dernier))
            {
                var type = Path.GetExtension(dernier).ToLowerInvariant();
                if (type == ".mp4") Mp4.Assembler(dernier);
                if (Mur.Videos.Contains(type)) return dernier;
                throw new InvalidDataException("Ce lien mène à un fichier que Vitrail ne sait pas afficher.");
            }
            throw new InvalidDataException(Expliquer(erreurs.ToString()));
        }

        public static string Expliquer(string erreurs)
        {
            var e = erreurs.Split('\n').LastOrDefault(l => l.StartsWith("ERROR:")) ?? "";
            if (e == "") return "Vidéo en direct ou de plus de 2 Go : Vitrail ne la télécharge pas.";
            if (e.Contains("Unsupported URL") || e.Contains("HTTP Error 404")) return "Aucune vidéo trouvée à cette adresse.";
            if (Regex.IsMatch(e, "sign in|log ?in|private|cookies|members", RegexOptions.IgnoreCase)) return "Ce site demande un compte pour cette vidéo : Vitrail ne peut pas la récupérer.";
            e = Regex.Replace(e.Substring(6).Trim(), @"^\[[^\]]+\]\s*", "");
            return "Téléchargement impossible : " + (e.Length > 160 ? e.Substring(0, 160) + "…" : e);
        }

        // Le site des vidéos change souvent : l'outil est comparé à la dernière version tous les trois jours.
        static string Outil(string depot, string nom, Action<string> dire)
        {
            var f = Path.Combine(Outils, nom);
            if (File.Exists(f) && DateTime.UtcNow - File.GetLastWriteTimeUtc(f) < TimeSpan.FromDays(3)) return f;
            try
            {
                using (var c = MiseAJour.Client())
                {
                    var r = MiseAJour.Trouver(c.DownloadString("https://api.github.com/repos/" + depot + "/releases/latest"), depot, nom);
                    if (r == null) throw new InvalidDataException("L'outil de téléchargement est introuvable sur GitHub. Réessaie plus tard.");
                    if (!File.Exists(f) || !MiseAJour.Conforme(f, r[1]))
                    {
                        dire("Préparation de l'outil de téléchargement…");
                        c.DownloadFile(r[0], f + ".tmp");
                        if (!MiseAJour.Conforme(f + ".tmp", r[1])) { File.Delete(f + ".tmp"); throw new InvalidDataException("L'outil de téléchargement est arrivé abîmé. Réessaie."); }
                        File.Delete(f);
                        File.Move(f + ".tmp", f);
                    }
                }
                File.SetLastWriteTimeUtc(f, DateTime.UtcNow);
            }
            catch (Exception) { if (!File.Exists(f)) throw; }   // l'outil déjà là suffit souvent
            return f;
        }
    }
}
