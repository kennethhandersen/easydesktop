# Used by .github/workflows/net10.yml: 1.22.0 and the new edition with the same data and an add-on built for 1.22.0
$ErrorActionPreference = 'Continue'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
gh release download v1.22.0 -R kennethhandersen/easydesktop -p '*.zip' -D old
Expand-Archive old\*.zip old
Expand-Archive EasyDesktop-net10.zip new

@'
using EasyDesktop;
public class Probe : Addon
{
    public override void Start() { System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "probe.txt"), "started, ask=" + Host.Setting("ask")); }
    public override bool Open(AddonTile tile) { return false; }
}
'@ | Set-Content Probe.cs
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:library /reference:old\EasyDesktop\EasyDesktop.exe Probe.cs
Copy-Item old\EasyDesktop\EasyDesktop.exe .
& $csc /nologo /target:library /reference:EasyDesktop.exe examples\HelloAddon.cs
foreach ($d in 'old', 'new') { New-Item -ItemType Directory $d\EasyDesktop\addons -Force | Out-Null; Copy-Item Probe.dll, HelloAddon.dll $d\EasyDesktop\addons }

$data = "$env:APPDATA\EasyDesktop"
New-Item -ItemType Directory $data -Force | Out-Null
$t = "`t"
$rows = "# EasyDesktop", "web${t}Internet${t}https://example.com", "web${t}Mail${t}https://example.org", "file${t}Notepad${t}C:\Windows\System32\notepad.exe", "news${t}News${t}https://feeds.bbci.co.uk/news/rss.xml", "# end"

function Shot($file) {
    $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $i = New-Object Drawing.Bitmap $b.Width, $b.Height
    [Drawing.Graphics]::FromImage($i).CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size)
    $s = New-Object Drawing.Bitmap $i, 800, ([int](800 * $b.Height / $b.Width))
    $codec = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
    $q = New-Object Drawing.Imaging.EncoderParameters 1
    $q.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), 45L
    $m = New-Object IO.MemoryStream
    $s.Save($m, $codec, $q)
    # As text in the log, so the picture can be read there too
    "PICTURE $file " + [Convert]::ToBase64String($m.ToArray())
}

foreach ($d in 'old', 'new') {
    Remove-Item "$env:TEMP\probe.txt" -ErrorAction SilentlyContinue
    [IO.File]::WriteAllLines("$data\shortcuts.txt", $rows)
    [IO.File]::WriteAllLines("$data\settings.txt", @('view.language=da', 'ask=Mail', 'odd line'))
    $exe = (Resolve-Path $d\EasyDesktop\EasyDesktop.exe).Path
    $w = [Diagnostics.Stopwatch]::StartNew()
    if ($d -eq 'new') { $x = Start-Process $exe /test -Wait -PassThru; "RESULT $d /test exit $($x.ExitCode) after $($w.ElapsedMilliseconds) ms" }
    $w.Restart()
    $p = Start-Process $exe -PassThru
    while (-not $p.HasExited -and $p.MainWindowHandle -eq 0 -and $w.Elapsed.TotalSeconds -lt 40) { Start-Sleep -Milliseconds 100; $p.Refresh() }
    "RESULT $d window after $($w.ElapsedMilliseconds) ms, exited=$($p.HasExited)"
    Start-Sleep 12
    $p.Refresh()
    "RESULT $d responding=$($p.Responding) memory=$([int]($p.WorkingSet64 / 1MB)) MB, add-on: $(Get-Content $env:TEMP\probe.txt -ErrorAction SilentlyContinue)"
    Shot "$d-daily"
    (New-Object -ComObject WScript.Shell).AppActivate($p.Id) | Out-Null
    [Windows.Forms.SendKeys]::SendWait('^+t'); Start-Sleep 4
    Shot "$d-editing"
    if (-not $p.HasExited) { Stop-Process $p -Force }
    Start-Sleep 2
}
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = '.NET Runtime', 'Application Error' } -MaxEvents 5 -ErrorAction SilentlyContinue | ForEach-Object { "EVENT " + $_.Message }

# The program's own code, with the real services
dotnet build EasyDesktop.csproj -c Release -o plain | Select-Object -Last 3
dotnet run --project test\Test.csproj -- (Resolve-Path plain\EasyDesktop.dll).Path
exit 0
