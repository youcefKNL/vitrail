// Mesures du PC, lues directement dans Windows : ni pilote, ni droits administrateur, ni réseau.
// Trois mesures viennent de HWiNFO s'il est ouvert (valeurs « Gadget »), car Windows ne les donne pas.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Vitrail
{
    public sealed class Mesure
    {
        public string Id, Nom, Unite, HWiNFO;
        public bool Jauge;
        public double Max, Chaud = double.MaxValue, Critique = double.MaxValue;

        public static readonly Mesure[] Toutes =
        {
            new Mesure { Id = "gpuTemp", Nom = "GPU", Unite = "°", Jauge = true, Max = 100, Chaud = 75, Critique = 85, HWiNFO = "^Température GPU$|^GPU Temperature$" },
            new Mesure { Id = "cpuTemp", Nom = "CPU", Unite = "°", Jauge = true, Max = 100, Chaud = 80, Critique = 90, HWiNFO = "Tctl|Tdie|^CPU Package$" },
            new Mesure { Id = "gpuHot", Nom = "Point chaud", Unite = "°", Jauge = true, Max = 110, Chaud = 85, Critique = 95, HWiNFO = "point chaud du GPU|hot ?spot" },
            new Mesure { Id = "gpuUse", Nom = "GPU charge", Unite = "%", Max = 100 },
            new Mesure { Id = "cpuUse", Nom = "CPU charge", Unite = "%", Max = 100 },
            new Mesure { Id = "vram", Nom = "VRAM", Unite = "Go", Max = 16, Chaud = .90, Critique = .97 },
            new Mesure { Id = "ram", Nom = "RAM", Unite = "Go", Max = 32, Chaud = .85, Critique = .95 },
            new Mesure { Id = "gpuPow", Nom = "GPU puissance", Unite = "W", Max = 340, Chaud = 320, Critique = 400, HWiNFO = "Total Board Power|GPU PPT|ASIC Power" },
            new Mesure { Id = "gpuFan", Nom = "Ventilateur GPU", Unite = "tr/min", Max = 3500 },
            new Mesure { Id = "disque", Nom = "Disque C:", Unite = "%", Max = 100, Chaud = 85, Critique = 95 },
        };

        // Nom complet, pour le choix dans les réglages.
        public string Titre { get { return Jauge ? (Id == "gpuHot" ? "Point chaud GPU" : "Température " + Nom) : Nom; } }
    }

    static class Capteurs
    {
        [StructLayout(LayoutKind.Sequential)] struct Memoire { public int Taille, Charge; public ulong Total, Libre, a, b, c, d, e; }
        [StructLayout(LayoutKind.Sequential)] struct Element { public IntPtr Nom; public int Etat; public double Valeur; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memoire m);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQuery(string source, IntPtr u, out IntPtr requete);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounter(IntPtr requete, string chemin, IntPtr u, out IntPtr compteur);
        [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr requete);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhGetFormattedCounterArray(IntPtr compteur, int format, ref int taille, out int nb, IntPtr tampon);
        [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(byte[] p);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(byte[] p);

        static IntPtr requete, cpu, moteurs, vram;
        static double vramTotale;
        static Dictionary<string, int> cartes;   // identifiant de carte graphique -> poignée

        static void Ouvrir()
        {
            PdhOpenQuery(null, IntPtr.Zero, out requete);
            PdhAddEnglishCounter(requete, @"\Processor Information(_Total)\% Processor Utility", IntPtr.Zero, out cpu);
            PdhAddEnglishCounter(requete, @"\GPU Engine(*engtype_3D)\Utilization Percentage", IntPtr.Zero, out moteurs);
            PdhAddEnglishCounter(requete, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out vram);
            using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                foreach (var n in k == null ? new string[0] : k.GetSubKeyNames().Where(n => n.All(char.IsDigit)))
                    using (var c = k.OpenSubKey(n))
                    {
                        object v = c.GetValue("HardwareInformation.qwMemorySize");
                        if (v is long) vramTotale = Math.Max(vramTotale, (long)v / 1073741824.0);
                    }
            cartes = Cartes();
        }

        static Dictionary<string, int> Cartes()
        {
            var r = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var e = new byte[16];
            D3DKMTEnumAdapters2(e);
            int n = BitConverter.ToInt32(e, 0);
            if (n <= 0) return r;
            IntPtr t = Marshal.AllocHGlobal(20 * n);
            try
            {
                BitConverter.GetBytes(t.ToInt64()).CopyTo(e, 8);
                if (D3DKMTEnumAdapters2(e) != 0) return r;
                n = BitConverter.ToInt32(e, 0);
                for (int i = 0; i < n; i++)
                    r[string.Format("luid_0x{0:X8}_0x{1:X8}", Marshal.ReadInt32(t, i * 20 + 8), Marshal.ReadInt32(t, i * 20 + 4))] = Marshal.ReadInt32(t, i * 20);
            }
            finally { Marshal.FreeHGlobal(t); }
            return r;
        }

        static List<KeyValuePair<string, double>> Valeurs(IntPtr compteur)
        {
            var r = new List<KeyValuePair<string, double>>();
            int taille = 0, nb;
            PdhGetFormattedCounterArray(compteur, 0x200, ref taille, out nb, IntPtr.Zero);
            if (taille == 0) return r;
            IntPtr t = Marshal.AllocHGlobal(taille);
            try
            {
                if (PdhGetFormattedCounterArray(compteur, 0x200, ref taille, out nb, t) != 0) return r;
                for (int i = 0; i < nb; i++)
                {
                    var e = (Element)Marshal.PtrToStructure(IntPtr.Add(t, i * 24), typeof(Element));
                    if (e.Etat <= 1) r.Add(new KeyValuePair<string, double>(Marshal.PtrToStringUni(e.Nom), e.Valeur));
                }
            }
            finally { Marshal.FreeHGlobal(t); }
            return r;
        }

        // Valeur et maximum de chaque mesure disponible. À appeler toujours depuis un seul fil à la fois.
        public static Dictionary<string, double[]> Lire()
        {
            var r = new Dictionary<string, double[]>();
            if (requete == IntPtr.Zero) Ouvrir();
            PdhCollectQueryData(requete);

            var c = Valeurs(cpu);
            if (c.Count > 0) r["cpuUse"] = new[] { Math.Min(100, c[0].Value), 100 };
            var m = new Memoire { Taille = Marshal.SizeOf(typeof(Memoire)) };
            if (GlobalMemoryStatusEx(ref m)) r["ram"] = new[] { (m.Total - m.Libre) / 1073741824.0, Math.Ceiling(m.Total / 1073741824.0) };

            // La carte qui utilise le plus de mémoire dédiée, plutôt que la puce intégrée au processeur.
            var carte = Valeurs(vram).OrderByDescending(v => v.Value).FirstOrDefault();
            if (carte.Key != null)
            {
                string id = Regex.Replace(carte.Key, @"_phys_\d+$", "", RegexOptions.IgnoreCase);
                r["vram"] = new[] { carte.Value / 1073741824.0, Math.Ceiling(Math.Max(vramTotale, 1)) };
                r["gpuUse"] = new[] { Math.Min(100, Valeurs(moteurs).Where(v => v.Key.IndexOf(id, StringComparison.OrdinalIgnoreCase) >= 0).Sum(v => v.Value)), 100 };
                Carte(id, r);
            }
            try
            {
                var d = new DriveInfo("C");
                r["disque"] = new[] { 100.0 * (d.TotalSize - d.TotalFreeSpace) / d.TotalSize, 100 };
            }
            catch (IOException) { }
            HWiNFO(r);
            return r;
        }

        // Température et ventilateur, à la même source que le Gestionnaire des tâches.
        static void Carte(string id, Dictionary<string, double[]> r)
        {
            int poignee;
            if (!cartes.TryGetValue(id, out poignee)) return;
            IntPtr t = Marshal.AllocHGlobal(64);
            try
            {
                for (int i = 0; i < 64; i += 8) Marshal.WriteInt64(t, i, 0);
                var q = new byte[24];
                BitConverter.GetBytes(poignee).CopyTo(q, 0);
                BitConverter.GetBytes(62).CopyTo(q, 4);      // KMTQAITYPE_ADAPTERPERFDATA
                BitConverter.GetBytes(t.ToInt64()).CopyTo(q, 8);
                BitConverter.GetBytes(64).CopyTo(q, 16);
                if (D3DKMTQueryAdapterInfo(q) != 0) return;
                double temp = Marshal.ReadInt32(t, 56) / 10.0;
                if (temp > 0) r["gpuTemp"] = new[] { temp, 100 };
                r["gpuFan"] = new double[] { Marshal.ReadInt32(t, 48), 3500 };
            }
            finally { Marshal.FreeHGlobal(t); }
        }

        static void HWiNFO(Dictionary<string, double[]> r)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\HWiNFO64\VSB"))
            {
                if (k == null) return;
                for (int i = 0; ; i++)
                {
                    var nom = k.GetValue("Label" + i) as string;
                    if (string.IsNullOrEmpty(nom)) return;
                    var m = Mesure.Toutes.FirstOrDefault(x => x.HWiNFO != null && Regex.IsMatch(nom, x.HWiNFO, RegexOptions.IgnoreCase));
                    double v;
                    if (m != null && double.TryParse(Convert.ToString(k.GetValue("ValueRaw" + i)).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                        r[m.Id] = new[] { v, m.Max };
                }
            }
        }
    }
}
