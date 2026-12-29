// Dialogue avec « Vitrail Capteurs » (dossier lecteur), qui lit ce que Windows ne donne pas sans droits administrateur.
// Lancé seulement si une mesure affichée en a besoin ; fermer le tuyau suffit à l'arrêter.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Vitrail
{
    static class Lecteur
    {
        const string Tache = "Vitrail Capteurs";
        // Program Files : un programme lancé en administrateur ne doit pas pouvoir être remplacé sans droits.
        static readonly string Dossier = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Vitrail Capteurs");
        static readonly string Exe = Path.Combine(Dossier, "VitrailCapteurs.exe");
        static readonly object verrou = new object();
        static NamedPipeServerStream tuyau;
        static IAsyncResult attente;
        static StreamReader lire;
        static DateTime prochain, limite;

        public static bool Installe { get { return File.Exists(Exe); } }

        public static void Completer(Dictionary<string, double[]> r)
        {
            lock (verrou)
            {
                if (!Installe || !Config.Active.Mesures.Any(id => Mesure.Trouver(id).Lecteur)) { Fermer(); return; }
                try
                {
                    if (tuyau == null)
                    {
                        if (DateTime.UtcNow < prochain) return;
                        tuyau = new NamedPipeServerStream("Vitrail.Capteurs", PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                        attente = tuyau.BeginWaitForConnection(null, null);
                        limite = DateTime.UtcNow.AddSeconds(20);
                        Lancer("schtasks.exe", "/run /tn \"" + Tache + "\"");
                    }
                    if (lire == null)
                    {
                        if (!attente.IsCompleted) { if (DateTime.UtcNow > limite) Echec(); return; }
                        tuyau.EndWaitForConnection(attente);
                        lire = new StreamReader(tuyau);
                    }
                    tuyau.WriteByte(1);
                    var ligne = lire.ReadLineAsync();
                    if (!ligne.Wait(8000) || ligne.Result == null) { Echec(); return; }   // la première lecture ouvre les capteurs : quelques secondes
                    foreach (var c in ligne.Result.Split(';').Select(x => x.Split('=')).Where(x => x.Length == 2))
                    {
                        double v;
                        var m = Mesure.Toutes.FirstOrDefault(x => x.Id == c[0] && x.Lecteur);
                        if (m != null && double.TryParse(c[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) r[m.Id] = new[] { v, m.Max };
                    }
                }
                catch (Exception e)
                {
                    if (!(e is IOException || e is AggregateException || e is InvalidOperationException || e is UnauthorizedAccessException)) throw;
                    Echec();
                }
            }
        }

        static void Echec() { Fermer(); prochain = DateTime.UtcNow.AddSeconds(30); }

        public static void Fermer()
        {
            lock (verrou)
            {
                if (tuyau != null) tuyau.Dispose();
                tuyau = null; lire = null;
            }
        }

        static int Lancer(string exe, string args)
        {
            using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true })) { p.WaitForExit(120000); return p.HasExited ? p.ExitCode : -1; }
        }

        // Relance Vitrail en administrateur, le temps de l'opération. Faux si l'utilisateur refuse.
        public static bool Demander(string action)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(Application.ExecutablePath, action) { Verb = "runas" })) { p.WaitForExit(); return p.ExitCode == 0; }
            }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }

        // ---------- En administrateur ----------

        public static int Installer()
        {
            Arreter();
            Directory.CreateDirectory(Dossier);
            var moi = Assembly.GetExecutingAssembly();
            foreach (var nom in moi.GetManifestResourceNames().Where(n => n.StartsWith("lecteur/")))
                using (var de = new GZipStream(moi.GetManifestResourceStream(nom), CompressionMode.Decompress))
                using (var vers = File.Create(Path.Combine(Dossier, nom.Substring(8)))) de.CopyTo(vers);

            var pilote = Path.Combine(Dossier, "PawnIO_setup.exe");
            using (var k = Registry.LocalMachine.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                if (k == null) Lancer(pilote, "-install -silent");
            File.Delete(pilote);

            // Tâche planifiée sans déclencheur : seul moyen de lancer le lecteur sans question à chaque fois.
            var xml = Path.Combine(Dossier, "tache.xml");
            File.WriteAllText(xml, @"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <Principals><Principal id=""A""><UserId>" + WindowsIdentity.GetCurrent().User.Value + @"</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit></Settings>
  <Actions Context=""A""><Exec><Command>" + System.Security.SecurityElement.Escape(Exe) + @"</Command></Exec></Actions>
</Task>", Encoding.Unicode);
            int code = Lancer("schtasks.exe", "/create /f /tn \"" + Tache + "\" /xml \"" + xml + "\"");
            File.Delete(xml);
            return code;
        }

        // Le pilote PawnIO reste : d'autres applis peuvent s'en servir.
        public static int Desinstaller()
        {
            Arreter();
            Lancer("schtasks.exe", "/delete /f /tn \"" + Tache + "\"");
            if (Directory.Exists(Dossier)) Directory.Delete(Dossier, true);
            return 0;
        }

        static void Arreter()
        {
            foreach (var p in Process.GetProcessesByName("VitrailCapteurs")) { p.Kill(); p.WaitForExit(5000); }
        }
    }
}
