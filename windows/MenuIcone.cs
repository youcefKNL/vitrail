// Le menu du clic droit sur l'icône. Celui de Windows, qui gère clavier, premier plan et fermeture, redessiné comme le reste de Vitrail.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Vitrail
{
    sealed class MenuIcone : ContextMenuStrip
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int t);

        public MenuIcone()
        {
            ShowImageMargin = false;
            Renderer = new Dessin();
        }

        public ToolStripMenuItem Ajouter(string nom, Action faire)
        {
            var c = new Choix { Text = nom };
            c.Click += delegate { faire(); };
            Items.Add(c);
            return c;
        }

        protected override Padding DefaultPadding { get { return new Padding(0, 5 * DeviceDpi / 96, 0, 5 * DeviceDpi / 96); } }

        sealed class Choix : ToolStripMenuItem
        {
            public override Size GetPreferredSize(Size place) { return new Size(180 * Owner.DeviceDpi / 96, 30 * Owner.DeviceDpi / 96); }
        }

        // À chaque ouverture : suit le thème et l'échelle de l'écran.
        protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
        {
            BackColor = Apparence.Teinte("Carte");
            ForeColor = Apparence.Teinte("Texte");
            Font = new Font("Segoe UI", 14 * DeviceDpi / 96f, GraphicsUnit.Pixel);
            MinimumSize = new Size(180 * DeviceDpi / 96, 0);
            base.OnOpening(e);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int rond = 2;
            DwmSetWindowAttribute(Handle, 33, ref rond, 4);   // coins arrondis et ombre ; sans effet avant Windows 11
        }

        sealed class Dessin : ToolStripRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(e.ToolStrip.BackColor); }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected) return;
                int d = e.Item.Height * 14 / 30, x = e.Item.Height * 5 / 30, l = e.ToolStrip.Width - x - 1, h = e.Item.Height - 1;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var p = new GraphicsPath())
                using (var b = new SolidBrush(Apparence.Teinte("Accent")))
                {
                    p.AddArc(x, 0, d, d, 180, 90); p.AddArc(l - d, 0, d, d, 270, 90);
                    p.AddArc(l - d, h - d, d, d, 0, 90); p.AddArc(x, h - d, d, d, 90, 90);
                    p.CloseFigure();
                    e.Graphics.FillPath(b, p);
                }
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                int m = e.Item.Height * 17 / 30;
                TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, new Rectangle(m, 0, e.Item.Width - m, e.Item.Height),
                    e.Item.Selected ? Color.White : e.ToolStrip.ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
            }
        }
    }
}
