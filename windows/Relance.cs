// Vitrail revient seul après un plantage, ou quand Windows remplace le pilote graphique.
// Aucun programme de surveillance : c'est Windows qui le relance, par une tâche déclenchée par le journal d'erreurs.
// Une seconde tâche l'ouvre avec la session : la liste de démarrage habituelle lance les programmes un par un, Vitrail après Steam ou OneDrive.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace Vitrail
{
    static class Relance
    {
        const string Tache = "Vitrail Relance", Ouverture = "Vitrail Demarrage";
        delegate int Raison(IntPtr carte);
        static Timer minuteur;
        public static bool Demandee { get; private set; }

        // Pilote graphique remplacé ou réinitialisé : tout ce qui est affiché est perdu, Vitrail repart de zéro.
        public static void Surveiller()
        {
            minuteur = new Timer { Interval = 5000 };
            minuteur.Tick += delegate
            {
                if (Graphique.Carte == IntPtr.Zero) return;
                var m = Marshal.ReadIntPtr(Marshal.ReadIntPtr(Graphique.Carte), 39 * IntPtr.Size);   // GetDeviceRemovedReason
                if (((Raison)Marshal.GetDelegateForFunctionPointer(m, typeof(Raison)))(Graphique.Carte) >= 0) return;
                minuteur.Stop();
                Demandee = true;
                Application.Exit();
            };
            minuteur.Start();
        }

        // shortcut: un plantage à chaque lancement relancerait Vitrail toutes les dix secondes, compter les essais si ça arrive.
        public static void Installer(string exe)
        {
            var qui = "<UserId>" + WindowsIdentity.GetCurrent().User.Value + "</UserId>";
            Creer(Tache, exe, "--demarrage", qui, @"<EventTrigger><Subscription>&lt;QueryList&gt;&lt;Query Id=""0"" Path=""Application""&gt;&lt;Select Path=""Application""&gt;*[System[Provider[@Name='Application Error'] and EventID=1000]] and *[EventData[Data='Vitrail.exe']]&lt;/Select&gt;&lt;/Query&gt;&lt;/QueryList&gt;</Subscription><Delay>PT10S</Delay></EventTrigger>");
            Creer(Ouverture, exe, "--demarrage --session", qui, "<LogonTrigger>" + qui + "</LogonTrigger>");
        }

        // Priorité 4 : celle d'un programme ordinaire. Par défaut, une tâche passe après tout le reste.
        static void Creer(string nom, string exe, string args, string qui, string declencheur)
        {
            var xml = Path.GetTempFileName();
            try
            {
                File.WriteAllText(xml, @"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <Triggers>" + declencheur + @"</Triggers>
  <Principals><Principal id=""A"">" + qui + @"<LogonType>InteractiveToken</LogonType></Principal></Principals>
  <Settings><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority></Settings>
  <Actions Context=""A""><Exec><Command>" + SecurityElement.Escape(exe) + @"</Command><Arguments>" + args + @"</Arguments></Exec></Actions>
</Task>", Encoding.Unicode);
                Schtasks("/create /f /tn \"" + nom + "\" /xml \"" + xml + "\"");
            }
            finally { File.Delete(xml); }
        }

        public static void Desinstaller()
        {
            foreach (var t in new[] { Tache, Ouverture }) Schtasks("/delete /f /tn \"" + t + "\"");
        }

        static void Schtasks(string args)
        {
            using (var p = Process.Start(new ProcessStartInfo("schtasks.exe", args) { UseShellExecute = false, CreateNoWindow = true })) p.WaitForExit(15000);
        }
    }
}
