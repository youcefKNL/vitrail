// Installe seul les nouvelles versions publiées sur GitHub. Aucune donnée n'est envoyée.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Vitrail
{
    public static class MiseAJour
    {
        const string Depot = "youcefKNL/vitrail", Nom = "Vitrail-Windows.exe";
        static readonly string Fichier = Path.Combine(Path.GetTempPath(), "Vitrail-maj.exe");
        static Timer minuteur;

        // occupe : vrai quand un redémarrage de Vitrail gênerait.
        public static void Demarrer(Func<bool> occupe)
        {
            bool prete = false;
            minuteur = new Timer { Interval = 30000 };
            minuteur.Tick += async delegate
            {
                minuteur.Stop();
                if (!prete)
                    try
                    {
                        prete = await Task.Run(() => Telecharger());
                        minuteur.Interval = prete ? 1000 : 6 * 3600 * 1000;
                    }
                    catch (Exception) { minuteur.Interval = 10 * 60 * 1000; }   // pas d'internet, GitHub occupé : nouvel essai plus tard
                if (prete && !occupe())
                    try
                    {
                        Process.Start(Fichier, "--maj");
                        Application.Exit();
                        return;
                    }
                    catch (Exception) { prete = false; minuteur.Interval = 6 * 3600 * 1000; }   // bloqué par l'antivirus
                else if (prete) minuteur.Interval = 60000;
                minuteur.Start();
            };
            minuteur.Start();
        }

        static bool Telecharger()
        {
            File.Delete(Fichier);   // celui de la mise à jour précédente
            using (var c = Client())
            {
                var trouvee = Lire(c.DownloadString("https://api.github.com/repos/" + Depot + "/releases/latest"), Assembly.GetExecutingAssembly().GetName().Version);
                if (trouvee == null) return false;
                c.DownloadFile(trouvee[0], Fichier);
                if (Conforme(Fichier, trouvee[1])) return true;
            }
            File.Delete(Fichier);
            throw new InvalidDataException("Fichier incomplet ou modifié");
        }

        public static WebClient Client()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            return new Navigateur { Encoding = System.Text.Encoding.UTF8 };
        }

        // WebClient oublie son nom après chaque requête, et GitHub refuse les anonymes.
        sealed class Navigateur : WebClient
        {
            protected override WebRequest GetWebRequest(Uri u)
            {
                var r = base.GetWebRequest(u);
                var h = r as HttpWebRequest;
                if (h != null) h.UserAgent = "Vitrail";
                return r;
            }
        }

        public static bool Conforme(string fichier, string empreinte)
        {
            using (var f = File.OpenRead(fichier))
            using (var h = SHA256.Create())
                return string.Equals(BitConverter.ToString(h.ComputeHash(f)).Replace("-", ""), empreinte, StringComparison.OrdinalIgnoreCase);
        }

        // Lien et empreinte SHA-256 de la nouvelle version, ou null si Vitrail est à jour.
        public static string[] Lire(string json, Version actuelle)
        {
            var r = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            Version v;
            if (!Version.TryParse(((string)r["tag_name"]).TrimStart('v') + ".0", out v) || v <= actuelle) return null;
            return Trouver(json, Depot, Nom);
        }

        // Lien et empreinte d'un fichier de la dernière version publiée par un dépôt.
        public static string[] Trouver(string json, string depot, string nom)
        {
            var r = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(json);
            foreach (Dictionary<string, object> a in (IEnumerable)r["assets"])
            {
                string lien = a["browser_download_url"] as string, empreinte = a.ContainsKey("digest") ? a["digest"] as string : null;
                if (a["name"] as string == nom && lien != null && lien.StartsWith("https://github.com/" + depot + "/releases/download/", StringComparison.OrdinalIgnoreCase)
                    && empreinte != null && empreinte.StartsWith("sha256:"))
                    return new[] { lien, empreinte.Substring(7) };
            }
            return null;
        }
    }
}
