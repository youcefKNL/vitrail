# Fabrique Vitrail-Windows.exe avec le compilateur fourni dans Windows. Rien à installer.
$ErrorActionPreference = 'Stop'
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$sortie = Join-Path (Split-Path $PSScriptRoot) 'sortie'
New-Item -ItemType Directory -Force $sortie | Out-Null

# Icône .ico : des PNG de plusieurs tailles à la suite
Add-Type -AssemblyName System.Drawing
$src = [Drawing.Image]::FromFile((Join-Path (Split-Path $PSScriptRoot) 'icone.png'))
$png = foreach ($t in 16, 24, 32, 48, 256) {
  $b = New-Object Drawing.Bitmap $t, $t; $g = [Drawing.Graphics]::FromImage($b)
  $g.InterpolationMode = 'HighQualityBicubic'; $g.DrawImage($src, 0, 0, $t, $t); $g.Dispose()
  $m = New-Object IO.MemoryStream; $b.Save($m, [Drawing.Imaging.ImageFormat]::Png)
  @{ t = $t; o = $m.ToArray() }
}
$ico = "$sortie\vitrail.ico"
$w = New-Object IO.BinaryWriter ([IO.File]::Create($ico))
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$png.Count); $pos = 6 + 16 * $png.Count
foreach ($p in $png) {
  $w.Write([byte]($p.t % 256)); $w.Write([byte]($p.t % 256)); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32)
  $w.Write([uint32]$p.o.Length); $w.Write([uint32]$pos); $pos += $p.o.Length
}
foreach ($p in $png) { $w.Write([byte[]]$p.o) }
$w.Close()

# Le lecteur de capteurs, compressé et rangé dans Vitrail avec ses bibliothèques, ses licences et le pilote
$l = "$PSScriptRoot\lecteur"
& "$net\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /warnaserror /platform:x64 "/out:$sortie\VitrailCapteurs.exe" "/win32icon:$ico" `
  "/r:$l\bibliotheques\LibreHardwareMonitorLib.dll" /r:System.Core.dll "$l\Lecteur.cs"
if ($LASTEXITCODE) { throw 'Compilation du lecteur échouée' }
$paquet = "$sortie\paquet"; New-Item -ItemType Directory -Force $paquet | Out-Null
$ressources = foreach ($f in Get-Item "$sortie\VitrailCapteurs.exe", "$l\bibliotheques\*.dll", "$l\licences\*.txt", "$l\PawnIO_setup.exe") {
  $de = [IO.File]::OpenRead($f.FullName); $vers = [IO.File]::Create("$paquet\$($f.Name).gz")
  $zip = New-Object IO.Compression.GZipStream $vers, ([IO.Compression.CompressionLevel]::Optimal)
  $de.CopyTo($zip); $zip.Dispose(); $de.Dispose()
  "/resource:$paquet\$($f.Name).gz,lecteur/$($f.Name)"
}

$exe = Join-Path (Split-Path $PSScriptRoot) 'Vitrail-Windows.exe'
& "$net\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /warnaserror "/out:$exe" "/win32icon:$ico" "/win32manifest:$PSScriptRoot\app.manifest" `
  $ressources ("Reglages", "Style", "Message" | ForEach-Object { "/resource:$PSScriptRoot\$_.xaml,$_.xaml" }) "/lib:$net\WPF" `
  /r:System.dll /r:System.Core.dll /r:Microsoft.CSharp.dll /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
  /r:System.Xaml.dll /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsFormsIntegration.dll `
  /r:System.Runtime.dll /r:System.Threading.Tasks.dll /r:System.Runtime.WindowsRuntime.dll /r:System.Runtime.InteropServices.WindowsRuntime.dll `
  ('Foundation', 'Storage', 'System', 'Media', 'Graphics' | ForEach-Object { "/r:$env:WINDIR\System32\WinMetadata\Windows.$_.winmd" }) `
  "$PSScriptRoot\*.cs"
if ($LASTEXITCODE) { throw 'Compilation échouée' }

# Vérification : le cadrage couvre toujours l'écran, sans déformer
$mur = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe)).GetType('Vitrail.Mur')
foreach ($c in @(1920,1080,1920,1080), @(1920,1080,720,2560), @(1080,1920,1920,1080), @(3,7,2560,1440)) {
  $r = $mur::Couvrir((New-Object Drawing.Size $c[0], $c[1]), (New-Object Drawing.Size $c[2], $c[3]))
  if ($r.X -gt 0 -or $r.Y -gt 0 -or $r.Right -lt $c[2] -or $r.Bottom -lt $c[3] -or
      [Math]::Abs($r.Width * $c[1] - $r.Height * $c[0]) -gt [Math]::Max($c[0], $c[1])) { throw "Cadrage faux : $c -> $r" }
}
# Le curseur sort par le point autorisé le plus proche
$q = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe)).GetType('Vitrail.Curseur')::Sortie((New-Object Drawing.Point 2000, 1500), [Drawing.Rectangle[]]@((New-Object Drawing.Rectangle 0, 0, 1920, 1080)))
if ($q.X -ne 1919 -or $q.Y -ne 1079) { throw "Sortie du curseur fausse : $q" }
# Mise à jour : seulement plus récente, avec empreinte, et depuis notre dépôt
$maj = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe)).GetType('Vitrail.MiseAJour')
$json = '{"tag_name":"v1.10.0","assets":[{"name":"Vitrail-Windows.exe","browser_download_url":"https://github.com/youcefKNL/vitrail/releases/download/v1.10.0/Vitrail-Windows.exe","digest":"sha256:ab"}]}'
if ($maj::Lire($json, [Version]'1.9.0.0')[1] -ne 'ab') { throw 'Mise à jour non vue' }
foreach ($c in @($json, '1.10.0.0'), @($json, '2.0.0.0'), @($json.Replace('youcefKNL', 'autre'), '1.9.0.0'), @($json.Replace('sha256:', ''), '1.9.0.0')) {
  if ($maj::Lire($c[0], [Version]$c[1])) { throw "Mise à jour acceptée à tort : $($c[1])" }
}
# Fond étendu : une image 32:9 se partage en deux moitiés exactes
$rec = { param($x, $y, $l, $h) New-Object Drawing.Rectangle $x, $y, $l, $h }
$part = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe)).GetType('Vitrail.Reglages')::Part((New-Object Drawing.Size 3840, 1080), (& $rec 0 0 1920 1080), (& $rec -1920 0 3840 1080))
if ("$($part.X) $($part.Y) $($part.Width) $($part.Height)" -ne '0.5 0 0.5 1') { throw "Partage faux : $part" }
# Lien collé : seulement des adresses web, sans rien qui puisse s'échapper de la ligne de commande
$lien = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe)).GetType('Vitrail.Lien')
if ($lien::Nettoyer(' youtube.com/watch?v=a" --exec "calc') -match '["\s]') { throw 'Lien mal protégé' }
foreach ($c in 'file:///C:/x.mp4', 'bonjour', '', '--exec calc') { if ($lien::Nettoyer($c)) { throw "Lien accepté à tort : $c" } }
foreach ($c in 'https://livelywallpaper.app/live-wallpapers/a-b/', 'https://cdn.livelywallpaper.app/wallpapers/a-b/preview.mp4') {
  if ($lien::Pleine($c) -ne 'https://cdn.livelywallpaper.app/wallpapers/a-b/download.mp4') { throw "Adresse mal convertie : $c" }
}
if ($lien::Pleine('https://cdn.livelywallpaper.app/wallpapers/a-b/hd.mp4') -notmatch 'hd' -or
    $lien::Pleine('https://youtube.com/watch?v=a') -ne 'https://youtube.com/watch?v=a') { throw 'Adresse mal convertie' }
# MP4 en morceaux, comme ceux de YouTube : réassemblé une fois, puis laissé tranquille
$essai = "$sortie\assemble.mp4"; Copy-Item (Join-Path (Split-Path $PSScriptRoot) 'essais\morceaux.mp4') $essai -Force
$mp4 = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe)).GetType('Vitrail.Mp4')
if (-not $mp4::Assembler($essai) -or $mp4::Assembler($essai)) { throw 'MP4 en morceaux mal réassemblé' }
"OK  $exe  $([Math]::Round((Get-Item $exe).Length / 1KB)) Ko"
