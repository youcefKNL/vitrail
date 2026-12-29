// YouTube livre des MP4 en morceaux (« fragmentés »), que Media Foundation affiche en noir.
// Assembler écrit à la fin du fichier l'index unique d'un MP4 ordinaire ; les images ne bougent pas.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Vitrail
{
    public static class Mp4
    {
        struct Boite { public string Type; public long Debut, Contenu, Fin; }

        // Vrai si le fichier était en morceaux et vient d'être réparé.
        public static bool Assembler(string fichier)
        {
            using (var f = new FileStream(fichier, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
            {
                var boites = Boites(f, 0, f.Length);
                var morceaux = boites.Where(b => b.Type == "moof").ToList();
                if (morceaux.Count == 0) return false;
                var ancien = boites.First(b => b.Type == "moov");
                var moov = Lire(f, ancien.Contenu, ancien.Fin);
                if (Boites(moov).Count(b => b.Type == "trak") != 1) throw new InvalidDataException("Cette vidéo a plusieurs pistes en morceaux : Vitrail ne sait pas la lire.");

                var trex = Descendre(moov, "mvex", "trex");
                var i = new Index();
                foreach (var m in morceaux) i.Ajouter(Lire(f, m.Contenu, m.Fin), m.Debut, trex);
                if (i.Tailles.Count == 0 || i.Blocs.Any(b => b.Key < 0 || b.Key >= f.Length)) throw new InvalidDataException("Cette vidéo est abîmée.");

                f.Position = f.Length;
                var neuf = Boite1("moov", i.Refaire(moov, U32(Descendre(moov, "mvhd"), Descendre(moov, "mvhd")[0] == 1 ? 20 : 12),
                    U32(Descendre(moov, "trak", "mdia", "mdhd"), Descendre(moov, "trak", "mdia", "mdhd")[0] == 1 ? 20 : 12)));
                f.Write(neuf, 0, neuf.Length);
                f.Flush(true);
                // Une fois le nouvel index écrit, l'ancien et ceux des morceaux deviennent de l'espace libre.
                foreach (var b in boites.Where(b => new[] { "moov", "moof", "sidx", "styp", "mfra" }.Contains(b.Type)))
                {
                    f.Position = b.Debut + 4;
                    f.Write(Encoding.ASCII.GetBytes("free"), 0, 4);
                }
                return true;
            }
        }

        sealed class Index
        {
            public readonly List<uint> Tailles = new List<uint>();
            readonly List<uint> durees = new List<uint>();
            readonly List<int> decalages = new List<int>();
            readonly List<uint> cles = new List<uint>();                                   // images complètes, numérotées à partir de 1
            public readonly List<KeyValuePair<long, uint>> Blocs = new List<KeyValuePair<long, uint>>();   // position, nombre d'images

            public void Ajouter(byte[] moof, long debut, byte[] trex)
            {
                foreach (var t in Boites(moof).Where(b => b.Type == "traf"))
                {
                    var traf = Couper(moof, t);
                    var h = Descendre(traf, "tfhd");
                    uint o = U32(h, 0) & 0xFFFFFF, duree = U32(trex, 12), taille = U32(trex, 16), drapeaux = U32(trex, 20);
                    int p = 8;
                    long origine = debut;
                    if ((o & 1) != 0) { origine = (long)U64(h, p); p += 8; }
                    if ((o & 2) != 0) p += 4;
                    if ((o & 8) != 0) { duree = U32(h, p); p += 4; }
                    if ((o & 0x10) != 0) { taille = U32(h, p); p += 4; }
                    if ((o & 0x20) != 0) drapeaux = U32(h, p);
                    long ici = origine;
                    foreach (var r in Boites(traf).Where(b => b.Type == "trun"))
                    {
                        var x = Couper(traf, r);
                        uint q = U32(x, 0) & 0xFFFFFF, n = U32(x, 4);
                        p = 8;
                        if ((q & 1) != 0) { ici = origine + (int)U32(x, p); p += 4; }
                        uint premier = drapeaux;
                        if ((q & 4) != 0) { premier = U32(x, p); p += 4; }
                        Blocs.Add(new KeyValuePair<long, uint>(ici, n));
                        for (uint k = 0; k < n; k++)
                        {
                            uint d = duree, s = taille, g = k == 0 ? premier : drapeaux;
                            int c = 0;
                            if ((q & 0x100) != 0) { d = U32(x, p); p += 4; }
                            if ((q & 0x200) != 0) { s = U32(x, p); p += 4; }
                            if ((q & 0x400) != 0) { g = U32(x, p); p += 4; }
                            if ((q & 0x800) != 0) { c = (int)U32(x, p); p += 4; }
                            durees.Add(d); Tailles.Add(s); decalages.Add(c);
                            if ((g & 0x10000) == 0) cles.Add((uint)Tailles.Count);
                            ici += s;
                        }
                    }
                }
            }

            public byte[] Refaire(byte[] moov, uint echelleFilm, uint echellePiste)
            {
                ulong total = durees.Aggregate(0UL, (a, d) => a + d), film = total * echelleFilm / echellePiste;
                return Copier(moov, film, total);
            }

            byte[] Copier(byte[] dans, ulong film, ulong piste)
            {
                var vers = new MemoryStream();
                foreach (var b in Boites(dans))
                {
                    var c = Couper(dans, b);
                    switch (b.Type)
                    {
                        case "mvex": case "edts": continue;
                        case "trak": case "mdia": case "minf": c = Copier(c, film, piste); break;
                        case "stbl": c = Boite1("stsd", Descendre(c, "stsd")).Concat(Tables()).ToArray(); break;
                        case "mvhd": Duree(c, c[0] == 1 ? 24 : 16, film); break;
                        case "tkhd": Duree(c, c[0] == 1 ? 28 : 20, film); break;
                        case "mdhd": Duree(c, c[0] == 1 ? 24 : 16, piste); break;
                    }
                    var e = Boite1(b.Type, c);
                    vers.Write(e, 0, e.Length);
                }
                return vers.ToArray();
            }

            static void Duree(byte[] c, int ou, ulong v)
            {
                if (c[0] == 1) { P32(c, ou, (uint)(v >> 32)); P32(c, ou + 4, (uint)v); }
                else P32(c, ou, (uint)Math.Min(v, uint.MaxValue - 1));
            }

            IEnumerable<byte> Tables()
            {
                var stsc = new List<uint>();
                uint n = 0, avant = 0;
                for (int k = 0; k < Blocs.Count; k++)
                    if (k == 0 || Blocs[k].Value != avant) { stsc.AddRange(new[] { (uint)k + 1, avant = Blocs[k].Value, 1u }); n++; }
                var tables = Table("stts", 0, Suites(durees))
                    .Concat(Table("stsc", 0, new[] { n }.Concat(stsc)))
                    .Concat(Table("stsz", 0, new[] { 0u, (uint)Tailles.Count }.Concat(Tailles)))
                    .Concat(Table("co64", 0, new[] { (uint)Blocs.Count }.Concat(Blocs.SelectMany(b => new[] { (uint)(b.Key >> 32), (uint)b.Key }))));
                if (decalages.Any(d => d != 0)) tables = tables.Concat(Table("ctts", 1, Suites(decalages.Select(d => (uint)d).ToList())));
                if (cles.Count < Tailles.Count) tables = tables.Concat(Table("stss", 0, new[] { (uint)cles.Count }.Concat(cles)));
                return tables;
            }

            // Nombre de suites, puis longueur et valeur de chacune.
            static IEnumerable<uint> Suites(List<uint> valeurs)
            {
                var l = new List<uint> { 0 };
                for (int k = 0; k < valeurs.Count; k++)
                {
                    if (k > 0 && valeurs[k] == valeurs[k - 1]) { l[l.Count - 2]++; continue; }
                    l.Add(1); l.Add(valeurs[k]); l[0]++;
                }
                return l;
            }

            static IEnumerable<byte> Table(string type, byte version, IEnumerable<uint> nombres)
            {
                return Boite1(type, new[] { version, (byte)0, (byte)0, (byte)0 }.Concat(nombres.SelectMany(v => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v })).ToArray());
            }
        }

        static List<Boite> Boites(Stream s, long debut, long fin)
        {
            var l = new List<Boite>();
            var t = new byte[16];
            for (long p = debut; p + 8 <= fin;)
            {
                s.Position = p;
                int lus = s.Read(t, 0, 16);
                long taille = U32(t, 0);
                int entete = 8;
                if (taille == 1 && lus == 16) { taille = (long)U64(t, 8); entete = 16; }
                else if (taille == 0) taille = fin - p;
                if (taille < entete || p + taille > fin) throw new InvalidDataException("Cette vidéo est abîmée.");
                l.Add(new Boite { Type = Encoding.ASCII.GetString(t, 4, 4), Debut = p, Contenu = p + entete, Fin = p + taille });
                p += taille;
            }
            return l;
        }

        static List<Boite> Boites(byte[] c) { return Boites(new MemoryStream(c), 0, c.Length); }
        static byte[] Couper(byte[] c, Boite b) { return c.Skip((int)b.Contenu).Take((int)(b.Fin - b.Contenu)).ToArray(); }
        static byte[] Descendre(byte[] c, params string[] chemin)
        {
            foreach (var t in chemin) c = Couper(c, Boites(c).First(b => b.Type == t));
            return c;
        }

        static byte[] Lire(Stream f, long de, long a)
        {
            var c = new byte[a - de];
            f.Position = de;
            for (int n = 0, l; n < c.Length; n += l) if ((l = f.Read(c, n, c.Length - n)) == 0) throw new EndOfStreamException();
            return c;
        }

        static byte[] Boite1(string type, byte[] contenu)
        {
            var b = new byte[contenu.Length + 8];
            P32(b, 0, (uint)b.Length);
            Encoding.ASCII.GetBytes(type).CopyTo(b, 4);
            contenu.CopyTo(b, 8);
            return b;
        }

        static uint U32(byte[] c, int p) { return (uint)(c[p] << 24 | c[p + 1] << 16 | c[p + 2] << 8 | c[p + 3]); }
        static ulong U64(byte[] c, int p) { return (ulong)U32(c, p) << 32 | U32(c, p + 4); }
        static void P32(byte[] c, int p, uint v) { c[p] = (byte)(v >> 24); c[p + 1] = (byte)(v >> 16); c[p + 2] = (byte)(v >> 8); c[p + 3] = (byte)v; }
    }
}
