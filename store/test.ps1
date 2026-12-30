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

Check 'the ordinary data is not changed' ((Get-Content "$old\settings.txt" -Raw) -match 'odd line')
if ($failed) { throw "$failed failed" }
