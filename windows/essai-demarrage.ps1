# Pour les machines d'essai de GitHub seulement : ferme le bureau de Windows, lance Vitrail par sa tâche, puis rouvre le bureau.
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Cet essai ferme le bureau : réservé à GitHub.' }
Add-Type @'
using System; using System.Runtime.InteropServices; using System.Collections.Generic;
public static class Fen {
  delegate bool V(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(V v, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, V v, IntPtr l);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int p);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
  static string C(IntPtr h) { var s = new System.Text.StringBuilder(200); GetClassName(h, s, 200); return s.ToString(); }
  // Fenêtres visibles du programme : posées sur le bureau, ou libres.
  public static int[] Compter(int pid) {
    int murs = 0, libres = 0;
    EnumWindows((h, l) => { int p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) libres++;
      var c = C(h); if (c == "Progman" || c == "WorkerW") EnumChildWindows(h, (e, m) => { GetWindowThreadProcessId(e, out p); if (p == pid) murs++; return true; }, IntPtr.Zero);
      return true; }, IntPtr.Zero);
    return new[] { murs, libres };
  }
}
'@
function Vitrail { Get-Process Vitrail -ErrorAction SilentlyContinue }
function Compte { $c = [Fen]::Compter((Vitrail).Id); "fonds $($c[0]), fenêtres libres $($c[1])" }
function Verifier($quoi, $vrai) { "$(if ($vrai) { 'OK ' } else { 'RATE' })  $quoi"; if (-not $vrai) { $script:rate = $true } }

$exe = "$PWD\Vitrail-Windows.exe"
$a = [Reflection.Assembly]::LoadFrom($exe); $c = $a.GetType('Vitrail.Config')::Active
Add-Type -AssemblyName System.Windows.Forms
$c.Fonds[$a.GetType('Vitrail.Ecrans')::Cle([Windows.Forms.Screen]::PrimaryScreen)] = "$PWD\icone.png"
$a.GetType('Vitrail.Config')::Ecrire()
Start-Process $exe; Start-Sleep 15   # l'installateur puis Vitrail, qui reste ouvert
Verifier "installé : $(Compte)" ((Compte) -match 'fonds [1-9]')
Stop-Process -Name Vitrail; Start-Sleep 1

$tache = Get-ScheduledTask 'Vitrail Demarrage'
Verifier "tâche à l'ouverture de session, priorité $($tache.Settings.Priority)" ($tache.Triggers[0].CimClass.CimClassName -eq 'MSFT_TaskLogonTrigger' -and $tache.Settings.Priority -eq 4)

$w = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon'
Set-ItemProperty $w AutoRestartShell 0
Stop-Process -Name explorer -Force; Start-Sleep 2
Start-ScheduledTask 'Vitrail Demarrage'; Start-Sleep 5
Verifier "sans bureau, il attend : $(Compte)" ((Vitrail) -and (Compte) -eq 'fonds 0, fenêtres libres 0')
Start-Process explorer.exe; $t = Get-Date
while ((Compte) -notmatch 'fonds [1-9]' -and ((Get-Date) - $t).TotalSeconds -lt 30) { Start-Sleep -Milliseconds 200 }
Verifier "fond posé $([int]((Get-Date) - $t).TotalMilliseconds) ms après l'ouverture du bureau" ((Compte) -match 'fonds [1-9]')

$id = (Vitrail).Id
Start-Process "$env:LOCALAPPDATA\Programs\Vitrail\Vitrail.exe" --demarrage; Start-Sleep 3
Verifier "second lancement sans effet : $(Compte)" ((Vitrail).Id -eq $id -and (Compte) -match 'libres 0')

Stop-Process -Name Vitrail; Start-Sleep 1
$p = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
if (-not (Test-Path $p)) { New-Item $p -Force | Out-Null }
Set-ItemProperty $p Vitrail ([byte[]](3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)) -Type Binary
Start-ScheduledTask 'Vitrail Demarrage'; Start-Sleep 4
Verifier 'désactivé dans le Gestionnaire des tâches : ne démarre pas' (-not (Vitrail))
Remove-ItemProperty $p Vitrail
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' Vitrail
Start-ScheduledTask 'Vitrail Demarrage'; Start-Sleep 4
Verifier 'réglage « Ouvrir au démarrage » coupé : ne démarre pas' (-not (Vitrail))
if ($rate) { exit 1 }
