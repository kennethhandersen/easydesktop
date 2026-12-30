# Used by .github/workflows/store.yml: installs the package with a test signature and tries what differs from the ordinary edition.
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory result -Force | Out-Null
$work = (Resolve-Path result).Path
[xml]$manifest = Get-Content layout\AppxManifest.xml
$name = $manifest.Package.Identity.Name

# What the ordinary edition has saved must come along
$old = "$env:APPDATA\EasyDesktop"
New-Item -ItemType Directory "$old\Icons" -Force | Out-Null
[IO.File]::WriteAllText("$old\shortcuts.txt", "# EasyDesktop`r`nweb`tExample`thttps://example.com`r`n# end`r`n")
[IO.File]::WriteAllText("$old\settings.txt", "view.language=en`r`nodd line`r`n")

$cert = New-SelfSignedCertificate -Type Custom -Subject $manifest.Package.Identity.Publisher -KeyUsage DigitalSignature -CertStoreLocation Cert:\CurrentUser\My -TextExtension '2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}'
Export-Certificate -Cert $cert -FilePath "$env:TEMP\t.cer" | Out-Null
Import-Certificate -FilePath "$env:TEMP\t.cer" -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
Copy-Item package\EasyDesktop-Store.msix "$env:TEMP\signed.msix" -Force
& "$env:KIT\signtool.exe" sign /fd SHA256 /sha1 $cert.Thumbprint "$env:TEMP\signed.msix"
if ($LASTEXITCODE) { throw 'signtool' }
Add-AppxPackage "$env:TEMP\signed.msix"
$p = Get-AppxPackage $name
$data = "$env:LOCALAPPDATA\Packages\$($p.PackageFamilyName)\LocalState"

$failed = 0
function Check($what, $ok) { "$(if ($ok) { 'ok    ' } else { 'FAILED' })  $what"; if (-not $ok) { $script:failed++ } }
function Shot($file) {
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $i = New-Object Drawing.Bitmap $b.Width, $b.Height
    [Drawing.Graphics]::FromImage($i).CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size)
    $i.Save("$work\$file.png")
}

# From the start menu
Start-Process "shell:AppsFolder\$($p.PackageFamilyName)!EasyDesktop"
Start-Sleep 12
Shot daily
$run = Get-Process EasyDesktop -ErrorAction SilentlyContinue
Check 'starts from the start menu' ($run -and $run.Path -like "$($p.InstallLocation)*")
Check 'shortcuts come along' ((Test-Path "$data\shortcuts.txt") -and (Get-Content "$data\shortcuts.txt" -Raw) -match 'Example')
if ($run) {
    (New-Object -ComObject WScript.Shell).AppActivate($run.Id) | Out-Null
    [Windows.Forms.SendKeys]::SendWait('^+t')
    Start-Sleep 3
    Shot editing
    $run | Stop-Process -Force
}

# Inside the package, through the program's own code
dotnet build test\Test.csproj -c Release -o "$work\t" | Select-Object -Last 3
Invoke-CommandInDesktopPackage -PackageFamilyName $p.PackageFamilyName -AppId EasyDesktop -Command "$work\t\Test.exe" -Args "`"$($p.InstallLocation)\EasyDesktop.dll`" inside `"$work\inside.txt`"" -PreventBreakaway
for ($i = 0; $i -lt 40 -and -not ((Test-Path "$work\inside.txt") -and (Get-Content "$work\inside.txt") -contains 'done'); $i++) { Start-Sleep 1 }
$result = Get-Content "$work\inside.txt" -Raw
$result
Check 'knows it is from the Store' ($result -match 'is=True')
Check 'data in the folder of the package' ($result -match [regex]::Escape("local=$data"))
Check 'Start with Windows on' ($result -match 'on=True')
Check 'Start with Windows off' ($result -match 'off=False')

# A shared folder is remembered from the command line to the next ordinary start
$shared = "$work\shared"
New-Item -ItemType Directory $shared -Force | Out-Null
[IO.File]::WriteAllText("$shared\shortcuts.txt", "# EasyDesktop`r`nweb`tFrom the server`thttps://example.com`r`n# end`r`n")
[IO.File]::WriteAllText("$shared\settings.txt", "view.language=en`r`n")
Start-Process "$env:LOCALAPPDATA\Microsoft\WindowsApps\EasyDesktop.exe" -ArgumentList "--folder `"$shared`""
Start-Sleep 8
Get-Process EasyDesktop -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 2
Check 'the shared folder is remembered' ((Test-Path "$data\shared-folder.txt") -and (Get-Content "$data\shared-folder.txt" -Raw).Trim() -eq $shared)
Start-Process "shell:AppsFolder\$($p.PackageFamilyName)!EasyDesktop"
Start-Sleep 10
Shot shared
Get-Process EasyDesktop -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-Item $shared -Recurse -Force

# The command behind a tile that asks first must run outside the package, so it can change the real registry and AppData
Add-Type @"
using System; using System.Runtime.InteropServices;
public class Mouse {
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(int f, int x, int y, int d, IntPtr e);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);
    public static void Click(int x, int y) { SetCursorPos(x, y); System.Threading.Thread.Sleep(200); mouse_event(2, 0, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(60); mouse_event(4, 0, 0, 0, IntPtr.Zero); }
    public static string Front() { var s = new System.Text.StringBuilder(200); GetWindowText(GetForegroundWindow(), s, 200); return s.ToString(); }
}
"@
# Without the server, the shared folder can be given up in the program, which then starts again by itself inside the package
[IO.File]::WriteAllText("$data\shared-folder.txt", 'C:\nothing')
Start-Process "shell:AppsFolder\$($p.PackageFamilyName)!EasyDesktop"
Start-Sleep 18
$before = (Get-Process EasyDesktop -ErrorAction SilentlyContinue).Id
foreach ($k in '^+t', '{TAB}{TAB}{ENTER}', '{ENTER}') { [Windows.Forms.SendKeys]::SendWait($k); Start-Sleep 3 }
Start-Sleep 9
Shot stopped
$run = Get-Process EasyDesktop -ErrorAction SilentlyContinue
Check 'the shared folder is given up' (-not (Test-Path "$data\shared-folder.txt"))
Check 'starts again by itself' ($run -and $run.Id -ne $before -and $run.Path -like "$($p.InstallLocation)*")
$run | Stop-Process -Force
Start-Sleep 2
Remove-Item "$data\shared-folder.txt" -ErrorAction SilentlyContinue
Remove-Item HKCU:\Software\EasyDesktopTest -ErrorAction SilentlyContinue
$tab = "`t"
[IO.File]::WriteAllLines("$data\shortcuts.txt", @('# EasyDesktop', "web${tab}A${tab}https://example.com", "web${tab}B${tab}https://example.org", "web${tab}Game${tab}https://example.net", '# end'))
[IO.File]::WriteAllLines("$data\settings.txt", @('view.language=en', 'ask.Game=Which?|One|Two|own.ps1'))
[IO.File]::WriteAllText("$data\own.ps1", 'param($target) New-Item HKCU:\Software\EasyDesktopTest -Force | Out-Null; Set-ItemProperty HKCU:\Software\EasyDesktopTest target $target; [IO.File]::WriteAllText("$env:APPDATA\easydesktop-test.txt", $target)')
Start-Process "shell:AppsFolder\$($p.PackageFamilyName)!EasyDesktop"
Start-Sleep 10
[Mouse]::Click(757, 190); Start-Sleep 2; [Windows.Forms.SendKeys]::SendWait('{TAB}{ENTER}'); Start-Sleep 8
Get-Process EasyDesktop -ErrorAction SilentlyContinue | Stop-Process -Force
Check 'the command changes the real registry' ((Get-ItemProperty HKCU:\Software\EasyDesktopTest -ErrorAction SilentlyContinue).target -eq 'https://example.net')
Check 'the command changes the real AppData' ((Test-Path "$env:APPDATA\easydesktop-test.txt") -and -not (Test-Path "$env:LOCALAPPDATA\Packages\$($p.PackageFamilyName)\LocalCache\Roaming\easydesktop-test.txt"))

Check 'the ordinary data is not changed' ((Get-Content "$old\settings.txt" -Raw) -match 'odd line')
if ($failed) { throw "$failed failed" }
