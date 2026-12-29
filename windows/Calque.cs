// Affiche une image transparente dans une fenêtre par DirectComposition.
// UpdateLayeredWindow serait plus court, mais Windows 11 l'ignore pour les fenêtres placées sous les icônes.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Vitrail
{
    // La carte graphique, partagée par les vidéos et les widgets.
    static class Graphique
    {
        [DllImport("d3d11.dll")]
        static extern int D3D11CreateDevice(IntPtr adaptateur, int type, IntPtr logiciel, int options, IntPtr niveaux, int nb,
            int sdk, out IntPtr carte, IntPtr niveau, out IntPtr contexte);
        public static IntPtr Carte, Contexte;
        public static bool Materiel;

        public static void Ouvrir()
        {
            if (Carte != IntPtr.Zero) return;
            Materiel = D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x820, IntPtr.Zero, 0, 7, out Carte, IntPtr.Zero, out Contexte) >= 0;
            // Sans carte compatible : rendu par le processeur.
            if (!Materiel) Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out Carte, IntPtr.Zero, out Contexte));
            ((ID3D10Multithread)Marshal.GetObjectForIUnknown(Carte)).SetMultithreadProtected(1);
        }
    }

    sealed class Calque : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct Point2 { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct Boite { public int G, H, Avant, D, B, Arriere; }
        [DllImport("dcomp.dll")] static extern int DCompositionCreateDevice(IntPtr dxgi, [In] ref Guid iid, out IntPtr r);

        delegate int Simple(IntPtr o);
        delegate int CreerCible(IntPtr o, IntPtr fenetre, int devant, out IntPtr r);
        delegate int Creer(IntPtr o, out IntPtr r);
        delegate int CreerSurface(IntPtr o, int l, int h, int format, int alpha, out IntPtr r);
        delegate int Donner(IntPtr o, IntPtr x);
        delegate int Commencer(IntPtr o, IntPtr zone, [In] ref Guid iid, out IntPtr texture, out Point2 decalage);
        delegate void Copier(IntPtr o, IntPtr ressource, int sous, [In] ref Boite b, IntPtr donnees, int ligne, int profondeur);

        // Méthode n° i d'un objet COM : évite de déclarer des dizaines de méthodes inutilisées.
        static T M<T>(IntPtr o, int i) where T : class
        {
            return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), i * IntPtr.Size), typeof(T)) as T;
        }
        static void Ok(int hr) { Marshal.ThrowExceptionForHR(hr); }

        static IntPtr compositeur;
        IntPtr cible, visuel, surface;
        Size taille;

        public Calque(IntPtr fenetre)
        {
            Graphique.Ouvrir();
            if (compositeur == IntPtr.Zero)
            {
                IntPtr dxgi;
                Guid iidDxgi = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"), iid = new Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3");
                Ok(Marshal.QueryInterface(Graphique.Carte, ref iidDxgi, out dxgi));
                try { Ok(DCompositionCreateDevice(dxgi, ref iid, out compositeur)); } finally { Marshal.Release(dxgi); }
            }
            Ok(M<CreerCible>(compositeur, 6)(compositeur, fenetre, 1, out cible));
            Ok(M<Creer>(compositeur, 7)(compositeur, out visuel));
            Ok(M<Donner>(cible, 3)(cible, visuel));
        }

        public void Montrer(Bitmap image)
        {
            if (image.Size != taille)
            {
                Liberer(ref surface);
                Ok(M<CreerSurface>(compositeur, 8)(compositeur, image.Width, image.Height, 87 /* BGRA */, 1 /* alpha prémultiplié */, out surface));
                Ok(M<Donner>(visuel, 15)(visuel, surface));
                taille = image.Size;
            }
            IntPtr texture;
            Point2 d;
            var iid = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
            Ok(M<Commencer>(surface, 3)(surface, IntPtr.Zero, ref iid, out texture, out d));
            var bits = image.LockBits(new Rectangle(Point.Empty, taille), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                var b = new Boite { G = d.X, H = d.Y, D = d.X + taille.Width, B = d.Y + taille.Height, Arriere = 1 };
                M<Copier>(Graphique.Contexte, 48)(Graphique.Contexte, texture, 0, ref b, bits.Scan0, bits.Stride, 0);
            }
            finally
            {
                image.UnlockBits(bits);
                Marshal.Release(texture);
                M<Simple>(surface, 4)(surface);
            }
            Ok(M<Simple>(compositeur, 3)(compositeur));
        }

        static void Liberer(ref IntPtr p) { if (p != IntPtr.Zero) Marshal.Release(p); p = IntPtr.Zero; }
        public void Dispose() { Liberer(ref surface); Liberer(ref visuel); Liberer(ref cible); }
    }
}
