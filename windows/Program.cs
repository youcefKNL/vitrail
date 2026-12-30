using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Vitrail")]
[assembly: AssemblyProduct("Vitrail")]
[assembly: AssemblyDescription("Fonds d'écran animés et widgets")]
[assembly: AssemblyVersion("1.6.2")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace Vitrail
{
    static class Program
    {
        const string CleDemarrage = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string CleAutorise = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";   // Gestionnaire des tâches
        const string CleDesinstaller = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Vitrail";
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string nom);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);

        // Développement : tourne sans s'installer, avec ses propres réglages, à côté de la version installée.
        public static readonly bool Essai = Environment.GetCommandLineArgs().Contains("--essai");
        public static readonly string Donnees = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Essai ? "Vitrail-essai" : "Vitrail");
        public static readonly string Dossier = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Vitrail");
        static readonly string Installe = Path.Combine(Dossier, "Vitrail.exe");
        static readonly string Raccourci = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Vitrail.lnk");
        static readonly string Bureau = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Vitrail.lnk");
        static readonly int MsgOuvrir = RegisterWindowMessage("VitrailOuvrir");
        static readonly int MsgExplorateur = RegisterWindowMessage("TaskbarCreated");
        static Reglages reglages;

        // Fenêtre invisible : reçoit « ouvre-toi » et le redémarrage de l'Explorateur.
        sealed class Ecoute : NativeWindow
        {
            public Ecoute() { CreateHandle(new CreateParams { Caption = "Vitrail" }); }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == MsgOuvrir) Ouvrir();
                if (m.Msg == MsgExplorateur) Murs.ToutAfficher();
                base.WndProc(ref m);
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Contains("--installer-capteurs")) return Lecteur.Installer();
            if (args.Contains("--desinstaller-capteurs")) return Lecteur.Desinstaller();
            if (args.Contains("--session") && !AuDemarrage) return 0;
            if (args.Contains("--desinstaller")) { Desinstaller(); return 0; }
            if (!Essai && !Application.ExecutablePath.Equals(Installe, StringComparison.OrdinalIgnoreCase))
            {
                try { Installer(args.Contains("--maj")); }
                catch (Exception e)
                {
                    // Mise à jour ratée : l'ancienne version reprend, elle réessaiera.
                    if (args.Contains("--maj") && File.Exists(Installe)) Process.Start(Installe, "--demarrage");
                    else Apparence.Demander("L'installation n'a pas pu se terminer", e.Message, "OK", false);
                }
                return 0;
            }
            bool premier;
            using (new Mutex(true, Essai ? "VitrailEssai" : "Vitrail", out premier))
            {
                if (!premier && args.Contains("--demarrage")) return 0;   // la liste de démarrage arrive après la tâche
                if (!premier) { PostMessage((IntPtr)0xFFFF, MsgOuvrir, IntPtr.Zero, IntPtr.Zero); return 0; }
                if (args.Contains("--demarrage")) Vitrail.Bureau.Attendre();
                Application.EnableVisualStyles();
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);   // pas de boîte d'erreur : Windows relance Vitrail
                var ecoute = new Ecoute();
                var menu = new MenuIcone();
                menu.Ajouter("Ouvrir Vitrail", Ouvrir);
                var adhan = menu.Ajouter("Arrêter l'adhan", Widgets.ArreterAdhan);
                menu.Ajouter("Quitter", Application.Exit);
                // Retiré et non caché : une ligne cachée empêche les lecteurs d'écran de lire tout le menu.
                Action actualiser = () =>
                {
                    if (!Widgets.AdhanEnCours) menu.Items.Remove(adhan);
                    else if (!menu.Items.Contains(adhan)) menu.Items.Insert(1, adhan);
                };
                actualiser();
                Widgets.Change += actualiser;
                using (var icone = new NotifyIcon {
                    Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath), Text = "Vitrail", ContextMenuStrip = menu, Visible = true })
                {
                    icone.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Ouvrir(); };
                    Config.Lire();
                    Murs.Demarrer();
                    Murs.Change += Verrouillage.Actualiser;
                    Widgets.Demarrer();
                    Murs.ToutAfficher();
                    SystemEvents.DisplaySettingsChanged += delegate { Murs.ToutAfficher(); };
                    if (!args.Contains("--demarrage")) Ouvrir();
                    Relance.Surveiller();
                    if (!Essai) MiseAJour.Demarrer(() => reglages != null || Lien.Occupe || Widgets.AdhanEnCours || Widgets.EnPlacement != null);
                    Application.Run();
                    Lien.Annuler();
                    Murs.ToutRetirer();
                }
                GC.KeepAlive(ecoute);
            }
            if (Relance.Demandee)
            {
                Thread.Sleep(10000);   // le temps que le nouveau pilote soit en place
                Process.Start(Application.ExecutablePath, "--demarrage" + (Essai ? " --essai" : ""));
            }
            return 0;
        }

        static void Ouvrir()
        {
            if (reglages == null)
            {
                reglages = new Reglages();
                reglages.Fenetre.Closed += delegate { reglages = null; };
            }
            reglages.Montrer();
        }

        public static bool AuDemarrage
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(CleAutorise))
                {
                    var etat = k == null ? null : k.GetValue("Vitrail") as byte[];
                    if (etat != null && etat.Length > 0 && etat[0] % 2 == 1) return false;   // impair : désactivé
                }
                using (var k = Registry.CurrentUser.OpenSubKey(CleDemarrage)) return k != null && k.GetValue("Vitrail") != null;
            }
            set
            {
                using (var k = Registry.CurrentUser.OpenSubKey(CleAutorise, true)) if (k != null) k.DeleteValue("Vitrail", false);
                using (var k = Registry.CurrentUser.CreateSubKey(CleDemarrage))
                    if (value) k.SetValue("Vitrail", "\"" + Application.ExecutablePath + "\" --demarrage");
                    else k.DeleteValue("Vitrail", false);
            }
        }

        static void FermerInstallee(bool maj = false)
        {
            int moi = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcessesByName("Vitrail").Where(p => p.Id != moi))
            {
                try { if (!p.MainModule.FileName.Equals(Installe, StringComparison.OrdinalIgnoreCase)) continue; }
                catch (Exception) { continue; }   // processus d'un autre compte, ou déjà fini
                if (maj && p.WaitForExit(5000)) continue;   // elle vient de nous lancer et se ferme seule
                p.Kill();
                p.WaitForExit(5000);
            }
        }

        // Sans droits administrateur : tout reste dans le compte de l'utilisateur.
        static void Installer(bool maj)
        {
            Directory.CreateDirectory(Dossier);
            for (int essai = 1; ; essai++)
            {
                FermerInstallee(maj);
                try { File.Copy(Application.ExecutablePath, Installe, true); break; }
                // L'antivirus garde parfois le fichier ouvert quelques secondes.
                catch (IOException) { if (essai == 20) throw; Thread.Sleep(500); }
            }
            bool nouvelle, bureau;
            using (var k = Registry.CurrentUser.OpenSubKey(CleDesinstaller)) nouvelle = k == null;
            using (var k = Registry.CurrentUser.CreateSubKey(CleDesinstaller))
            {
                k.SetValue("DisplayName", "Vitrail");
                k.SetValue("DisplayVersion", Application.ProductVersion);
                k.SetValue("DisplayIcon", Installe);
                k.SetValue("Publisher", "youcefKNL");
                k.SetValue("UninstallString", "\"" + Installe + "\" --desinstaller");
                k.SetValue("NoModify", 1);
                k.SetValue("NoRepair", 1);
                bureau = k.GetValue("RaccourciBureau") == null;   // une seule fois : supprimé, il ne revient pas aux mises à jour
                k.SetValue("RaccourciBureau", 1);
            }
            // Mise à jour : respecte le choix déjà fait dans les réglages.
            if (nouvelle)
                using (var k = Registry.CurrentUser.CreateSubKey(CleDemarrage))
                    k.SetValue("Vitrail", "\"" + Installe + "\" --demarrage");
            Raccourcir(Raccourci);
            if (bureau) Raccourcir(Bureau);
            Relance.Installer(Installe);
            Process.Start(Installe, maj ? "--demarrage" : "");   // une mise à jour n'ouvre pas la fenêtre
        }

        static void Raccourcir(string fichier)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic lien = shell.CreateShortcut(fichier);
            lien.TargetPath = Installe;
            lien.Save();
        }

        static void Desinstaller()
        {
            if (!Apparence.Demander("Désinstaller Vitrail ?", "Tes images et vidéos ne sont pas touchées.", "Désinstaller", true)) return;
            FermerInstallee();
            Config.Lire();
            try { if (Config.Active.ImageVerrou != null) Verrouillage.Rendre(); }
            catch (Exception) { }   // l'écran verrouillé garde son image, la désinstallation continue
            AuDemarrage = false;
            if (Lecteur.Installe) Lecteur.Demander("--desinstaller-capteurs");
            Registry.CurrentUser.DeleteSubKey(CleDesinstaller, false);
            File.Delete(Raccourci);
            File.Delete(Bureau);
            Relance.Desinstaller();
            var outils = Path.Combine(Dossier, "outils");
            if (Directory.Exists(outils)) Directory.Delete(outils, true);
            if (Directory.Exists(Donnees)) Directory.Delete(Donnees, true);
            // Un programme ne peut pas s'effacer lui-même : cmd le fait trois secondes plus tard.
            Process.Start(new ProcessStartInfo("cmd.exe",
                "/c ping -n 4 127.0.0.1 >nul & del \"" + Installe + "\" & rmdir \"" + Dossier + "\"")
                { WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetTempPath() });
        }
    }
}
