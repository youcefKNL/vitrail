// Empêche le curseur d'entrer sur les écrans verrouillés. Le tactile, lui, continue d'y marcher.
using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Vitrail
{
    public static class Curseur
    {
        [StructLayout(LayoutKind.Sequential)] struct Souris { public int X, Y, Donnee, Options, Heure; public IntPtr Origine; }
        delegate IntPtr Crochet(int code, IntPtr message, ref Souris s);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int type, Crochet c, IntPtr module, int fil);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr message, ref Souris s);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string nom);

        static volatile Rectangle[] interdits = new Rectangle[0], libres = new Rectangle[0];
        static ApplicationContext fil;
        static readonly Crochet crochet = Filtrer;   // gardé ici : Windows l'appelle, le ramasse-miettes ne doit pas le prendre

        // L'écran principal reste toujours libre : on ne peut pas s'enfermer dehors.
        public static void Actualiser()
        {
            var verrous = Screen.AllScreens.Where(s => !s.Primary)
                .Where(s => { var c = Ecrans.Cle(s); return Config.Active.Verrouilles.Contains(c) && c != Widgets.EnPlacement; })
                .Select(s => s.Bounds).ToArray();
            libres = Screen.AllScreens.Select(s => s.Bounds).Except(verrous).ToArray();
            interdits = verrous;
            if (verrous.Length > 0 && fil == null)
            {
                // Un fil à part : le curseur ne doit jamais attendre un dessin ou une lecture de Vitrail.
                var contexte = fil = new ApplicationContext();
                new Thread(() =>
                {
                    IntPtr h = SetWindowsHookEx(14, crochet, GetModuleHandle(null), 0);
                    Application.Run(contexte);
                    UnhookWindowsHookEx(h);
                }) { IsBackground = true, Priority = ThreadPriority.Highest }.Start();
            }
            else if (verrous.Length == 0 && fil != null) { fil.ExitThread(); fil = null; }
        }

        static IntPtr Filtrer(int code, IntPtr message, ref Souris s)
        {
            var p = new Point(s.X, s.Y);
            bool tactile = ((long)s.Origine & 0xFFFFFF00) == 0xFF515700;
            if (code < 0 || (int)message != 0x200 || tactile || !interdits.Any(r => r.Contains(p)))
                return CallNextHookEx(IntPtr.Zero, code, message, ref s);
            var q = Sortie(p, libres);
            SetCursorPos(q.X, q.Y);   // glisse le long du bord au lieu de rester collé
            return (IntPtr)1;
        }

        // Le point autorisé le plus proche.
        public static Point Sortie(Point p, Rectangle[] permis)
        {
            return permis.Select(r => new Point(Math.Max(r.Left, Math.Min(r.Right - 1, p.X)), Math.Max(r.Top, Math.Min(r.Bottom - 1, p.Y))))
                .OrderBy(q => (long)(q.X - p.X) * (q.X - p.X) + (long)(q.Y - p.Y) * (q.Y - p.Y)).First();
        }
    }
}
