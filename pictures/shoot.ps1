# Used by .github/workflows/pictures.yml. Everything on the pictures is made up.
$ErrorActionPreference = 'Continue'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices;
public class Mouse {
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(int f, int x, int y, int d, IntPtr e);
    public static void Move(int x, int y) { SetCursorPos(x, y); }
    public static void Click(int x, int y) { SetCursorPos(x, y); System.Threading.Thread.Sleep(200); mouse_event(2, 0, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(60); mouse_event(4, 0, 0, 0, IntPtr.Zero); }
}
"@
Set-DisplayResolution -Width 1920 -Height 1080 -Force; Start-Sleep 3
$b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; "SCREEN $($b.Width) x $($b.Height)"
$exe = (Resolve-Path out\EasyDesktop.exe).Path
$here = (Resolve-Path pictures).Path
$data = "$env:APPDATA\EasyDesktop"; $club = 'C:\club'; $t = "`t"
$server = Start-Process python -ArgumentList '-m', 'http.server', '8123', '--directory', $here -PassThru -WindowStyle Hidden

function Shot($name) {
    [Mouse]::Move(960, 2); Start-Sleep -Milliseconds 700
    $i = New-Object Drawing.Bitmap $b.Width, $b.Height
    [Drawing.Graphics]::FromImage($i).CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size)
    $m = New-Object IO.MemoryStream; $i.Save($m, [Drawing.Imaging.ImageFormat]::Png)
    # As text in the log, in pieces, so the picture can be read there too
    $s = [Convert]::ToBase64String($m.ToArray()); $n = 0
    for ($k = 0; $k -lt $s.Length; $k += 60000) { "PART $name $n " + $s.Substring($k, [Math]::Min(60000, $s.Length - $k)); $n++ }
}
function Keys($k, $wait = 2) { [Windows.Forms.SendKeys]::SendWait($k); Start-Sleep $wait }
function Clean { Get-Process EasyDesktop -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1; Remove-Item $data, $club -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory $data, $club | Out-Null }
function Fill($dir, $rows, $settings, $back) {
    New-Item -ItemType Directory "$dir\Icons", "$dir\Backgrounds" -Force | Out-Null
    Copy-Item "$here\icons\*" "$dir\Icons"; Copy-Item $back "$dir\Backgrounds"
    if ($rows) { [IO.File]::WriteAllLines("$dir\shortcuts.txt", @('# EasyDesktop') + $rows + '# end') }
    [IO.File]::WriteAllLines("$dir\settings.txt", $settings)
}
function Open { Start-Process $exe; Start-Sleep 9 }

$home1 = "web${t}Internet${t}https://example.com", "web${t}Mail${t}https://example.org", "web${t}Photos${t}https://example.com/p",
    "group${t}Entertainment${t}", "web${t}Films${t}https://example.com/f${t}1", "web${t}Music${t}https://example.com/m${t}1", "web${t}Radio${t}https://example.com/r${t}1", "web${t}Calendar${t}https://example.com/c${t}1",
    "group${t}Favourites${t}", "web${t}News site${t}https://example.com/n${t}1", "web${t}My town${t}https://example.com/t${t}1", "web${t}Sport${t}https://example.com/s${t}1", "web${t}Weather${t}https://example.com/w${t}1", "web${t}Bank${t}https://example.com/b${t}1",
    "news${t}Town news${t}http://localhost:8123/feed.xml"
$light = 'tile.size=1', 'view.full=1', 'view.language=en'
foreach ($c in 'Black', 'White') {
    $i = New-Object Drawing.Bitmap 1920, 1080; [Drawing.Graphics]::FromImage($i).Clear([Drawing.Color]::$c); $i.Save("$env:TEMP\$c.png")
    Clean; Fill $data $home1 $light "$env:TEMP\$c.png"; Open
    Shot "daily-$c"
    # On black, the tiles are the only white fields near the bottom, so the fifth is easy to find
    if ($c -eq 'Black') {
        $i = New-Object Drawing.Bitmap 1920, 1080; [Drawing.Graphics]::FromImage($i).CopyFromScreen(0, 0, 0, 0, $b.Size)
        $starts = @(); $ends = @(); $was = $false
        for ($x = 0; $x -lt 1700; $x++) { $on = $i.GetPixel($x, 1045).R -gt 200; if ($on -and -not $was) { $starts += $x }; if (-not $on -and $was) { $ends += $x }; $was = $on }
        $wide = @(for ($k = 0; $k -lt $ends.Count; $k++) { if ($ends[$k] - $starts[$k] -gt 100) { ($ends[$k] + $starts[$k]) / 2 } }); "TILES $wide"
        $five = [int]$wide[4]
    }
    [Mouse]::Click($five, 980); Start-Sleep 2; Shot "favourites-$c"; Keys '{ESC}'
    Keys '^+t' 3; Shot "editing-$c"
    Clean; Fill $data $null $light "$env:TEMP\$c.png"; Open
    Shot "welcome-$c"
    Keys '{TAB}{TAB}{ENTER}'; Keys '\\server\share\easydesktop'; Shot "server-$c"
}

$games = 'Star Drift', 'Neon City', 'Night Rally', 'Deep Blue', 'Mist Keep', 'Goal Rush'
$rows = @($games | ForEach-Object { "web${t}$_${t}https://example.com/" + $_.Replace(' ', '') }) + @('Internet', 'Mail', 'Music', 'Radio' | ForEach-Object { "web${t}$_${t}https://example.org/$_" })
$look = @('tile.size=2', 'view.dark=1', 'view.full=1', 'view.language=en', 'covers=1', 'accent=#38C6FF', 'topbar=0', 'layout.screen=1920x1080', 'place.tiles=0.36 0.27', 'place.list=0.052 0.5', 'place.clock=0.052 0.27', 'columns.tiles=3') +
    @($games | ForEach-Object { "tile.picture=$_" }) + @('Internet', 'Mail', 'Music', 'Radio' | ForEach-Object { "tile.small=$_" }) + 'ask.Neon City=Which account would you like to use?|The club account|My own account|own-account.ps1'
Clean; Fill $club $rows $look "$here\club.jpg"; [IO.File]::WriteAllText("$data\shared-folder.txt", "$club`r`nserver"); Open
Shot club
[Mouse]::Click(1250, 430); Start-Sleep 2; Shot ask
Get-Process EasyDesktop -ErrorAction SilentlyContinue | Stop-Process -Force; $server | Stop-Process -Force
