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

$exe = "$sortie\Vitrail-Windows.exe"
& "$net\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /warnaserror "/out:$exe" "/win32icon:$ico" "/win32manifest:$PSScriptRoot\app.manifest" `
  "/resource:$PSScriptRoot\Reglages.xaml,Reglages.xaml" "/lib:$net\WPF" `
  /r:System.dll /r:System.Core.dll /r:Microsoft.CSharp.dll /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
  /r:System.Xaml.dll /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsFormsIntegration.dll `
  "$PSScriptRoot\*.cs"
if ($LASTEXITCODE) { throw 'Compilation échouée' }

# Vérification : le cadrage couvre toujours l'écran, sans déformer
$mur = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe)).GetType('Vitrail.Mur')
foreach ($c in @(1920,1080,1920,1080), @(1920,1080,720,2560), @(1080,1920,1920,1080), @(3,7,2560,1440)) {
  $r = $mur::Couvrir((New-Object Drawing.Size $c[0], $c[1]), (New-Object Drawing.Size $c[2], $c[3]))
  if ($r.X -gt 0 -or $r.Y -gt 0 -or $r.Right -lt $c[2] -or $r.Bottom -lt $c[3] -or
      [Math]::Abs($r.Width * $c[1] - $r.Height * $c[0]) -gt [Math]::Max($c[0], $c[1])) { throw "Cadrage faux : $c -> $r" }
}
"OK  $exe  $([Math]::Round((Get-Item $exe).Length / 1KB)) Ko"
