// Vitrail Capteurs : le seul programme de Vitrail qui a les droits administrateur.
// Il ne lit que des mesures, à la demande de Vitrail, et s'arrête dès que Vitrail n'en a plus besoin.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using LibreHardwareMonitor.Hardware;

[assembly: AssemblyTitle("Vitrail Capteurs")]
[assembly: AssemblyVersion("1.2.0")]

static class Lecteur
{
    static void Main()
    {
        using (var tuyau = new NamedPipeClientStream(".", "Vitrail.Capteurs", PipeDirection.InOut))
        {
            try { tuyau.Connect(5000); } catch (Exception) { return; }   // Vitrail n'attend rien
            var pc = new Computer { IsCpuEnabled = true, IsGpuEnabled = true };
            try
            {
                pc.Open();
                var ecrire = new StreamWriter(tuyau) { AutoFlush = true };
                while (tuyau.ReadByte() >= 0) ecrire.WriteLine(Lire(pc));   // un octet reçu = une lecture
            }
            catch (IOException) { }   // Vitrail s'est fermé
            finally { pc.Close(); }
        }
    }

    static string Lire(Computer pc)
    {
        foreach (var h in pc.Hardware)
            try { h.Update(); } catch (Exception) { }   // un composant muet ne prive pas des autres
        var cpu = pc.Hardware.Where(h => h.HardwareType == HardwareType.Cpu).ToList();
        // La carte dédiée, qui a le plus de mémoire, plutôt que la puce intégrée au processeur.
        var gpu = pc.Hardware.Where(h => h.HardwareType == HardwareType.GpuAmd || h.HardwareType == HardwareType.GpuNvidia || h.HardwareType == HardwareType.GpuIntel)
            .OrderByDescending(h => Valeur(new[] { h }, SensorType.SmallData, "^GPU Memory Total$")).Take(1).ToList();
        return Texte("cpuTemp", Valeur(cpu, SensorType.Temperature, "Tctl|Tdie|^CPU Package$|^Core Max$"))
            + Texte("gpuHot", Valeur(gpu, SensorType.Temperature, "Hot Spot"))
            + Texte("gpuPow", Valeur(gpu, SensorType.Power, "^GPU (Package|Power|Total Board|Core)"));
    }

    static float Valeur(IEnumerable<IHardware> de, SensorType type, string nom)
    {
        return de.SelectMany(h => h.Sensors).Where(s => s.SensorType == type && s.Value > 0 && Regex.IsMatch(s.Name, nom))
            .Select(s => s.Value.Value).FirstOrDefault();
    }

    // Sans pilote, la température vaut 0 : mieux vaut ne rien dire.
    static string Texte(string id, float v) { return v > 0 ? id + "=" + v.ToString("0.#", CultureInfo.InvariantCulture) + ";" : ""; }
}
