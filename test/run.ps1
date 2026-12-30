# Used by .github/workflows/net10.yml: 1.22.0 and the new edition with the same data
$ErrorActionPreference = 'Continue'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
gh release download v1.22.0 -R kennethhandersen/easydesktop -p '*.zip' -D old
Expand-Archive old\*.zip old
Expand-Archive EasyDesktop-net10.zip new

$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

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
    "RESULT $d responding=$($p.Responding) memory=$([int]($p.WorkingSet64 / 1MB)) MB"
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

# A PIN from 1.22.0 must still be right
$all = [Reflection.BindingFlags]'Static,Public,NonPublic'
$store = [Reflection.Assembly]::LoadFrom((Resolve-Path old\EasyDesktop\EasyDesktop.exe).Path).GetType('EasyDesktop.Store')
$store.GetMethod('SetPin', $all).Invoke($null, @('1234'))
dotnet run --project test\Test.csproj -- (Resolve-Path plain\EasyDesktop.dll).Path pin $store.GetField('Pin', $all).GetValue($null)

# 1.22.0 updates itself to the new edition, and an earlier .NET 10 edition does the same. Only the addresses are changed.
New-Item -ItemType Directory feed | Out-Null
$v = [regex]::Match((Get-Content EasyDesktop.cs -Raw), 'const string Version = "([0-9.]+)"').Groups[1].Value
Copy-Item EasyDesktop.cs feed; Copy-Item EasyDesktop-net10.zip "feed\EasyDesktop-$v.zip"
$server = Start-Process python '-m http.server 8097 --bind 127.0.0.1 --directory feed' -PassThru -WindowStyle Hidden
function Local($text) {
    $text.Replace('https://raw.githubusercontent.com/kennethhandersen/easydesktop/main/', 'http://127.0.0.1:8097/').Replace('https://github.com/kennethhandersen/easydesktop/releases/download/v{0}/', 'http://127.0.0.1:8097/')
}
git clone -q --depth 1 --branch v1.22.0 https://github.com/kennethhandersen/easydesktop src122
[IO.File]::WriteAllText("$pwd\src122\EasyDesktop.cs", (Local ([IO.File]::ReadAllText("$pwd\src122\EasyDesktop.cs"))))
dotnet build src122\EasyDesktop.csproj -c Release -o up122 | Select-Object -Last 3
New-Item -ItemType Directory src19 | Out-Null
Copy-Item EasyDesktop.csproj, easydesktop.ico, examples src19 -Recurse
[IO.File]::WriteAllText("$pwd\src19\EasyDesktop.cs", (Local ([IO.File]::ReadAllText("$pwd\EasyDesktop.cs"))).Replace($v, '1.99.0'), [Text.Encoding]::UTF8)
dotnet publish src19\EasyDesktop.csproj -c Release -p:PublishSingleFile=true -o up199 | Select-Object -Last 3
foreach ($d in 'up122', 'up199') {
    $exe = (Resolve-Path "$d\EasyDesktop.exe").Path
    $before = (Get-Item $exe).VersionInfo.FileVersion
    # A program that is open while a script updates it must carry on
    $open = Start-Process $exe -PassThru
    Start-Sleep 15
    $open.Refresh(); "RESULT $d open, memory $([int]($open.WorkingSet64 / 1MB)) MB"
    $x = Start-Process $exe '--autoupdate' -Wait -PassThru
    (New-Object -ComObject WScript.Shell).AppActivate($open.Id) | Out-Null
    [Windows.Forms.SendKeys]::SendWait('^+t'); Start-Sleep 4
    Shot "$d-open-after-update"
    $open.Refresh(); "RESULT $d still open=$(-not $open.HasExited) responding=$($open.Responding)"
    if (-not $open.HasExited) { Stop-Process $open -Force; Start-Sleep 2 }
    "RESULT $d $before -> $((Get-Item $exe).VersionInfo.FileVersion) exit $($x.ExitCode): $(Get-Content $d\autoupdate-log.txt | Select-Object -Last 1)"
    $x = Start-Process $exe '/test' -Wait -PassThru
    "RESULT $d starts afterwards, exit $($x.ExitCode)"
}
Stop-Process $server

# Shared PCs: waiting screen, bringing a program forward, and a question before a tile opens
Add-Type @"
using System; using System.Runtime.InteropServices;
public class Mouse {
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(int f, int x, int y, int d, IntPtr e);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);
    public static void Click(int x, int y) { SetCursorPos(x, y); System.Threading.Thread.Sleep(200); mouse_event(2, 0, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(60); mouse_event(4, 0, 0, 0, IntPtr.Zero); }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct Box { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box b);
    // The line at the bottom right of the window in front, if it can be seen
    public static string Info() { string found = "nothing"; EnumChildWindows(GetForegroundWindow(), (h, l) => { var s = new System.Text.StringBuilder(300); GetWindowText(h, s, 300); Box b; GetWindowRect(h, out b); var t = s.ToString(); if (IsWindowVisible(h) && b.R - b.L > 60 && b.B - b.T > 10 && (t.EndsWith("(standalone)") || t.EndsWith("(server)") || t.EndsWith("(client)")) && t.Contains(Environment.MachineName)) found = t.Substring(t.LastIndexOf('(')); return true; }, IntPtr.Zero); return found; }
    public static string Front() { var s = new System.Text.StringBuilder(200); GetWindowText(GetForegroundWindow(), s, 200); return s.ToString(); }
}
"@
'using System.Windows.Forms; class P { static void Main() { Application.Run(new Form { Text = "Dummy window", Width = 300, Height = 200, StartPosition = FormStartPosition.Manual, Left = 700, Top = 500 }); } }' | Set-Content Dummy.cs
& $csc /nologo /target:winexe Dummy.cs
$dummy = (Resolve-Path Dummy.exe).Path
$sh = New-Object -ComObject WScript.Shell
$l = $sh.CreateShortcut("$pwd\Dummy.lnk"); $l.TargetPath = $dummy; $l.Save()
[IO.File]::WriteAllText("$data\own-account.ps1", 'param($target) [IO.File]::WriteAllText("$env:TEMP\asked.txt", "target=" + $target + " exe=" + [Diagnostics.Process]::GetCurrentProcess().ProcessName)')
Remove-Item "$env:TEMP\asked.txt" -ErrorAction SilentlyContinue
[IO.File]::WriteAllLines("$data\shortcuts.txt", @('# EasyDesktop', "file${t}Program${t}$dummy", "file${t}Shortcut${t}$pwd\Dummy.lnk", "file${t}My game${t}$dummy", '# end'))
$q = 'Which account? ' + [char]0xE6 + [char]0xF8 + [char]0xE5
[IO.File]::WriteAllLines("$data\settings.txt", @('view.language=da', 'ask=Mail', 'odd line', "ask.My game=$q|Shared account|My own account|own-account.ps1", 'ask.Gone=a|b|c|d.ps1', 'ask.other=own form'))
$status = "$env:TEMP\club-status.txt"
$exe = (Resolve-Path new\EasyDesktop\EasyDesktop.exe).Path
$ansi = [Text.Encoding]::GetEncoding(1252)
$word = 'Henter spil ' + [char]0xE6 + [char]0xF8 + [char]0xE5

[IO.File]::WriteAllText($status, 'done'); (Get-Item $status).LastWriteTime = (Get-Date).AddDays(-3)
$p = Start-Process $exe --wait -PassThru
Start-Sleep 9; Shot wait-1
[IO.File]::WriteAllText($status, "10|x`r`n40|$word`r`n", $ansi); Start-Sleep 2; Shot wait-ansi
[IO.File]::WriteAllText($status, "80|$word", (New-Object Text.UTF8Encoding $false)); Start-Sleep 2; Shot wait-utf8
"95|$word" > $status; Start-Sleep 2; Shot wait-utf16
[IO.File]::WriteAllText($status, "done`r`n"); Start-Sleep 2; Shot wait-done
$p.Refresh(); "RESULT wait: still running=$(-not $p.HasExited)"
Stop-Process $p -Force; Start-Sleep 1
[IO.File]::WriteAllText($status, '20|leave'); $p = Start-Process $exe --wait -PassThru; Start-Sleep 8
[Windows.Forms.SendKeys]::SendWait('^+q'); Start-Sleep 2; Shot wait-left
$p.Refresh(); "RESULT wait: Ctrl+Shift+Q, program still running=$(-not $p.HasExited)"

function Dummies { @(Get-Process Dummy -ErrorAction SilentlyContinue).Count }
[Mouse]::Click(275, 243); Start-Sleep 4; "RESULT first click: $(Dummies) running, in front: $([Mouse]::Front())"
[Mouse]::Click(275, 190); Start-Sleep 4; "RESULT clicked again: $(Dummies) running, in front: $([Mouse]::Front())"
[Mouse]::Click(515, 190); Start-Sleep 4; "RESULT through a .lnk: $(Dummies) running, in front: $([Mouse]::Front())"
[Mouse]::Click(757, 190); Start-Sleep 2; Shot ask
[Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 1; "RESULT ask, cancelled: script ran=$(Test-Path $env:TEMP\asked.txt)"
[Mouse]::Click(757, 190); Start-Sleep 2; [Windows.Forms.SendKeys]::SendWait('{TAB}{ENTER}'); Start-Sleep 6
"RESULT ask, button 2: $(Get-Content $env:TEMP\asked.txt -ErrorAction SilentlyContinue) (dummies $(Dummies))"
Get-Process Dummy -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1
Start-Sleep 20
[Mouse]::Click(757, 190); Start-Sleep 2; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 5
"RESULT ask, button 1: $(Dummies) running"
Get-Process Dummy -ErrorAction SilentlyContinue | Stop-Process -Force

# Editing: the question is in the dialog, and saving keeps the lines
$sh.AppActivate($p.Id) | Out-Null
[Windows.Forms.SendKeys]::SendWait('^+t'); Start-Sleep 3; [Mouse]::Click(579, 500); Start-Sleep 2; Shot edit
[Mouse]::Click(302, 491); Start-Sleep 2; Shot question; [Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 1
[Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 1; [Mouse]::Click(947, 52); Start-Sleep 3; Shot saved
Get-Content "$data\settings.txt" -Encoding UTF8 | Where-Object { $_ -match 'ask|odd' } | ForEach-Object { "RESULT saved: $_" }
$p.Refresh(); "RESULT still running=$(-not $p.HasExited)"
Stop-Process $p -Force -ErrorAction SilentlyContinue

# A new PC: the keys are shown the first time the screen is locked, and never again
foreach ($l in 'da', 'de', 'en') {
    Start-Sleep 2; Remove-Item $data -Recurse -Force; New-Item -ItemType Directory $data | Out-Null
    [IO.File]::WriteAllText("$data\settings.txt", "view.language=$l`r`n")
    $p = Start-Process $exe -PassThru; Start-Sleep 9
    Shot "welcome-$l"; "RESULT welcome ${l}: in front: $([Mouse]::Front())"; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 2
    [Mouse]::Click(947, 52); Start-Sleep 3; Shot "first-$l"; "RESULT first lock ${l}: in front: $([Mouse]::Front())"
    [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 1; [Windows.Forms.SendKeys]::SendWait('^+t'); Start-Sleep 3
    [Mouse]::Click(947, 52); Start-Sleep 3; "RESULT second lock ${l}: in front: $([Mouse]::Front())"
    [Windows.Forms.SendKeys]::SendWait('^+q'); Start-Sleep 3; $p.Refresh(); "RESULT ${l}: Ctrl+Shift+Q closed it=$($p.HasExited)"
    Stop-Process $p -Force -ErrorAction SilentlyContinue
}
# Several PCs: the first one makes the setup in a folder on a server, and another one connects to it
function Keys($k, $wait = 2) { [Windows.Forms.SendKeys]::SendWait($k); Start-Sleep $wait }
function Fresh { Get-Process EasyDesktop -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 2; Remove-Item $data -Recurse -Force; New-Item -ItemType Directory $data | Out-Null }
$folder = 'C:\club'; $unc = '\\localhost\C$\club'
Fresh; [IO.File]::WriteAllText("$data\settings.txt", "view.language=da`r`n")
Start-Process $exe; Start-Sleep 9
Keys '{TAB}{TAB}{ENTER}'; Keys $unc; Shot server-folder; "RESULT server: in front: $([Mouse]::Front())"
Keys '{ENTER}' 14; Shot server-step1; "RESULT server, started again: in front: $([Mouse]::Front())"
Keys '{ENTER}'; "RESULT server, look: in front: $([Mouse]::Front())"; Keys '{ESC}'
Keys '{TAB}{ENTER}'; "RESULT server, step 3: in front: $([Mouse]::Front())"; Keys '{TAB}{ENTER}'; Shot server-step4; Keys '{ENTER}'
Shot server-editing; [Mouse]::Click(947, 52); Start-Sleep 3; Shot server-saved; Keys '{ENTER}'
Shot server-daily; "RESULT info on the server: $([Mouse]::Info())"; "RESULT server: remembered: $((Get-Content $data\shared-folder.txt) -join '+')"
"RESULT server: files: $((Get-ChildItem $folder).Name -join ', '), own files: $((Get-ChildItem $data).Name -join ', ')"
"RESULT start with Windows: $((Get-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Run -ErrorAction SilentlyContinue).EasyDesktop)"
Add-Content "$folder\settings.txt" 'view.language=da'

Fresh
Start-Process $exe; Start-Sleep 9
Keys '{TAB}{ENTER}'; Keys 'C:\nothing'; Keys '{ENTER}' 3; Shot client-wrong; Keys '^a'; Keys $unc; Keys '{ENTER}' 14
"RESULT client: in front: $([Mouse]::Front()), folder: $((Get-Content $data\shared-folder.txt) -join '+'), copy: $((Get-ChildItem "$data\Shared copy" -File).Name -join ', ')"; "RESULT info on the client: $([Mouse]::Info())"; Shot client
[IO.File]::WriteAllLines("$folder\shortcuts.txt", @('# EasyDesktop', "web${t}Changed on the server${t}https://example.com", '# end'))
Start-Sleep 55; Shot client-changed; "RESULT client shows a change by itself: $((Get-Content "$data\Shared copy\shortcuts.txt" -Raw) -match 'Changed on the server')"
Get-Process EasyDesktop | Stop-Process -Force; Start-Sleep 2; Rename-Item $folder away
Start-Process $exe; Start-Sleep 18; Shot client-offline; Keys '^+t'; "RESULT client without the server: in front: $([Mouse]::Front())"; Shot client-offline-menu; Keys '{ESC}'
Rename-Item C:\away club; Start-Sleep 55; Keys '^+t' 3; Shot client-back; "RESULT client, the server is back: in front: $([Mouse]::Front())"
Get-Process EasyDesktop | Stop-Process -Force; Start-Sleep 2; Rename-Item $folder away
Start-Process $exe; Start-Sleep 18; Keys '^+t'; Keys '{TAB}{TAB}{ENTER}'; Keys '{ENTER}' 12
"RESULT client, stopped: shared-folder.txt=$(Test-Path $data\shared-folder.txt), running=$(@(Get-Process EasyDesktop -ErrorAction SilentlyContinue).Count), in front: $([Mouse]::Front())"
Get-Process EasyDesktop -ErrorAction SilentlyContinue | Stop-Process -Force
# A program with its own updater, like Discord: Update.exe starts app-1.0\Talk.exe, which shows a small window before the real one
$talk = "$pwd\Talk App"; New-Item -ItemType Directory "$talk\app-1.0" -Force | Out-Null
'using System.Diagnostics; using System.IO; using System.Reflection; class U { static void Main(string[] a) { Process.Start(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "app-1.0", a[1])); } }' | Set-Content U.cs
'using System; using System.Threading; using System.Windows.Forms; class T { static void Main() { bool first; var m = new Mutex(true, "talk-test", out first); if (!first) return; var s = new Form { Text = "Talk starting", Width = 200, Height = 200 }; var t = new System.Windows.Forms.Timer { Interval = 3000 }; t.Tick += (x, y) => s.Close(); t.Start(); Application.Run(s); Thread.Sleep(1500); Application.Run(new Form { Text = "Talk window", Width = 400, Height = 300 }); GC.KeepAlive(m); } }' | Set-Content T.cs
& $csc /nologo /target:winexe "/out:$talk\Update.exe" U.cs; & $csc /nologo /target:winexe "/out:$talk\app-1.0\Talk.exe" T.cs
$l = (New-Object -ComObject WScript.Shell).CreateShortcut("$talk\Talk.lnk"); $l.TargetPath = "$talk\Update.exe"; $l.Arguments = '--processStart Talk.exe'; $l.Save()
Fresh
[IO.File]::WriteAllLines("$data\shortcuts.txt", @('# EasyDesktop', "file${t}Talk${t}$talk\Talk.lnk", '# end')); [IO.File]::WriteAllText("$data\settings.txt", "view.language=da`r`nview.full=1`r`ntopbar=0`r`n")
$p = Start-Process $exe -PassThru; Start-Sleep 9; Shot standalone-own; "RESULT info alone, own layout: $([Mouse]::Info())"
Keys '^+t' 3; "RESULT info alone, editing: $([Mouse]::Info())"; Shot standalone-editing
Stop-Process $p -Force; Start-Sleep 2; [IO.File]::WriteAllText("$data\settings.txt", "view.language=da`r`nview.full=1`r`n")
$p = Start-Process $exe -PassThru; Start-Sleep 9; Shot standalone; "RESULT info alone: $([Mouse]::Info())"
[Mouse]::Click(512, 243); Start-Sleep 14; "RESULT updater: started, in front: $([Mouse]::Front())"
(New-Object -ComObject WScript.Shell).AppActivate($p.Id) | Out-Null; Start-Sleep 2; "RESULT updater: behind, in front: $([Mouse]::Front())"
[Mouse]::Click(512, 190); Start-Sleep 5; "RESULT updater: clicked again, in front: $([Mouse]::Front())"
Get-Process Talk -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 2
$b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; [Mouse]::Click($b.Width - 25, $b.Height - 25); Start-Sleep 2; Shot gear-question
Keys '{TAB}{ENTER}' 3; Shot gear-editing
Stop-Process $p -Force -ErrorAction SilentlyContinue
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = '.NET Runtime', 'Application Error' } -MaxEvents 5 -ErrorAction SilentlyContinue | ForEach-Object { "EVENT " + $_.Message }

# A program that stops with an error must never look like a test that went well
$crash = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = '.NET Runtime'; Level = 2 } -ErrorAction SilentlyContinue | Where-Object { $_.Message -match 'EasyDesktop\.exe' })
if ($crash.Count) { throw "EasyDesktop stopped with an error $($crash.Count) times" }
exit 0
