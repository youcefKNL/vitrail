// Lecture vidéo par Media Foundation, déjà présent dans Windows (décodage par la carte graphique).
using System;
using System.Runtime.InteropServices;

namespace Vitrail
{
    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFAttributes
    {
        void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8(); void _9(); void _10();
        void _11(); void _12(); void _13(); void _14(); void _15(); void _16(); void _17(); void _18(); void _19();
        void SetUINT64([In] ref Guid cle, long valeur);
        void _21(); void _22(); void _23(); void _24();
        void SetUnknown([In] ref Guid cle, [MarshalAs(UnmanagedType.IUnknown)] object valeur);
    }

    [StructLayout(LayoutKind.Sequential)] struct RectVideo { public float G, H, D, B; }

    // IMFMediaEngineEx, précédée des méthodes de IMFMediaEngine (l'ordre est imposé par Windows).
    [ComImport, Guid("83015ead-b1e6-40d0-a98a-37145ffe1ad1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaEngine
    {
        void _1(); void _2(); void _3();
        void SetSource([MarshalAs(UnmanagedType.BStr)] string url);
        void _5(); void _6(); void _7(); void _8(); void _9(); void _10(); void _11(); void _12(); void _13(); void _14();
        void _15(); void _16(); void _17(); void _18(); void _19(); void _20(); void _21(); void _22(); void _23(); void _24();
        void _25(); void _26(); void _27(); void _28();
        void SetLoop([MarshalAs(UnmanagedType.Bool)] bool oui);
        void Play();
        void Pause();
        void _32();
        void SetMuted([MarshalAs(UnmanagedType.Bool)] bool oui);
        void _34();
        void SetVolume(double v);
        void _36(); void _37(); void _38();
        void GetVideoAspectRatio(out int x, out int y);
        void Shutdown();
        void _41(); void _42(); void _43(); void _44();
        void UpdateVideoStream([In] ref RectVideo source, [In] ref Bureau.Rect cible, IntPtr bordure);
    }

    [ComImport, Guid("4D645ACE-26AA-4688-9BE1-DF3516990B93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaEngineClassFactory { IMFMediaEngine CreateInstance(int options, IMFAttributes attributs); }

    [ComImport, Guid("fee7c112-e776-42b5-9bbf-0048524e2bd5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaEngineNotify { void EventNotify(int evenement, IntPtr p1, int p2); }

    [ComImport, Guid("eb533d5d-2db6-40f8-97a9-494692014f07"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFDXGIDeviceManager
    {
        void _1(); void _2(); void _3(); void _4();
        void ResetDevice([MarshalAs(UnmanagedType.IUnknown)] object carte, int jeton);
    }

    [ComImport, Guid("9B7E4E00-342C-4106-A19F-4F2704F689F0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ID3D10Multithread
    {
        [PreserveSig] void Enter();
        [PreserveSig] void Leave();
        [PreserveSig] int SetMultithreadProtected(int oui);
    }

    sealed class Video : IMFMediaEngineNotify, IDisposable
    {
        const int Erreur = 5, InfosLues = 10, Fini = 19;
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFStartup(int version, int options);
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateAttributes(out IMFAttributes a, int taille);
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateDXGIDeviceManager(out int jeton, out IMFDXGIDeviceManager g);

        static IMFDXGIDeviceManager carteGraphique;   // partagée par tous les écrans
        static bool demarre;

        IMFMediaEngine moteur;
        readonly Action pret, fini, erreur;

        // Attention : « pret », « fini » et « erreur » sont appelés depuis un fil de Media Foundation.
        public Video(IntPtr fenetre, string fichier, Action pret, Action erreur)
        {
            this.pret = pret; this.erreur = erreur; fini = delegate { };
            var a = Attributs();
            if (carteGraphique == null) Demarrer();
            var hwnd = new Guid("d988879b-67c9-4d92-baa7-6eadd446039d");
            var dxgi = new Guid("065702da-1094-486d-8617-ee7cc4ee4648");
            a.SetUINT64(ref hwnd, fenetre.ToInt64());
            if (carteGraphique != null) a.SetUnknown(ref dxgi, carteGraphique);
            Creer(a, 4 /* toujours muet */);
            moteur.SetMuted(true);
            moteur.SetLoop(true);
            moteur.SetSource(fichier);   // chemin brut : une URL encodée échoue sur les accents
        }

        // Un son, joué une fois.
        public Video(string fichier, double volume, Action fini, Action erreur)
        {
            pret = delegate { }; this.fini = fini; this.erreur = erreur;
            Creer(Attributs(), 1 /* son seul */);
            moteur.SetVolume(volume);
            moteur.SetSource(fichier);
        }

        IMFAttributes Attributs()
        {
            if (!demarre) { MFStartup(0x20070, 0); demarre = true; }
            IMFAttributes a;
            MFCreateAttributes(out a, 3);
            var rappel = new Guid("c60381b8-83a4-41f8-a3d0-de05076849a9");
            a.SetUnknown(ref rappel, this);
            return a;
        }

        void Creer(IMFAttributes a, int options)
        {
            var usine = (IMFMediaEngineClassFactory)Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("B44392DA-499B-446b-A4CB-005FEAD0E6D5")));
            moteur = usine.CreateInstance(options, a);
        }

        static void Demarrer()
        {
            Graphique.Ouvrir();
            if (!Graphique.Materiel) return;   // Media Foundation décode alors avec le processeur
            int jeton;
            MFCreateDXGIDeviceManager(out jeton, out carteGraphique);
            carteGraphique.ResetDevice(Marshal.GetObjectForIUnknown(Graphique.Carte), jeton);
        }

        public void Jouer(bool oui) { if (moteur != null) { if (oui) moteur.Play(); else moteur.Pause(); } }

        public void EventNotify(int evenement, IntPtr p1, int p2)
        {
            if (evenement == Erreur) erreur();
            if (evenement == InfosLues) pret();
            if (evenement == Fini) fini();
        }

        // Recadre pour remplir l'écran. À appeler depuis le fil qui a créé la vidéo.
        public void Remplir(System.Drawing.Size ecran)
        {
            int x, y;
            moteur.GetVideoAspectRatio(out x, out y);
            if (x <= 0 || y <= 0) return;
            var r = Mur.Couvrir(new System.Drawing.Size(x, y), ecran);
            var source = new RectVideo {
                G = -(float)r.X / r.Width, H = -(float)r.Y / r.Height,
                D = (float)(ecran.Width - r.X) / r.Width, B = (float)(ecran.Height - r.Y) / r.Height };
            var cible = new Bureau.Rect { D = ecran.Width, B = ecran.Height };
            moteur.UpdateVideoStream(ref source, ref cible, IntPtr.Zero);
        }

        public void Dispose()
        {
            var m = moteur; moteur = null;
            if (m != null) { m.Shutdown(); Marshal.ReleaseComObject(m); }
        }
    }
}
