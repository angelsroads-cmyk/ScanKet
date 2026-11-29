# ScanKet build script. Uses only the C# compiler that ships with Windows (.NET Framework 4.x).
# Output: dist\ScanKet.exe, dist\ScanKet_Setup_<ver>.exe, dist\ScanKet_Portable_<ver>.zip, dist\SHA256SUMS.txt
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$ver  = '1.4.0'
$csc  = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "csc.exe not found: $csc" }

$obj  = Join-Path $root 'obj'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $obj, $dist | Out-Null
# start from an empty dist, so SHA256SUMS lists only this version's files
Get-ChildItem $dist -File | Remove-Item -Force

$fw = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319"
$refs = @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','Microsoft.VisualBasic.dll') | ForEach-Object { "/r:$fw\$_" }
$common = @('/nologo','/noconfig','/codepage:65001','/optimize+','/warn:4','/platform:anycpu','/langversion:5') + $refs

function Invoke-Csc([string[]]$csArgs) {
    & $csc @csArgs
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed ($LASTEXITCODE)" }
}

Write-Host '== Icon' -ForegroundColor Magenta
Invoke-Csc ($common + @('/target:exe', "/out:$obj\MakeIcon.exe", "$root\tools\MakeIcon.cs"))
& "$obj\MakeIcon.exe" "$obj\ScanKet.ico"
if ($LASTEXITCODE -ne 0) { throw 'MakeIcon failed' }

Write-Host '== ScanKet.exe' -ForegroundColor Magenta
$app = Get-ChildItem "$root\src\Common\*.cs", "$root\src\ScanKet\*.cs" | ForEach-Object { $_.FullName }
Invoke-Csc ($common + @('/target:winexe', "/out:$dist\ScanKet.exe", "/win32icon:$obj\ScanKet.ico", "/win32manifest:$root\src\app.manifest") + $app)

Write-Host '== Setup' -ForegroundColor Magenta
$setup = Get-ChildItem "$root\src\Common\*.cs", "$root\src\Setup\*.cs" | ForEach-Object { $_.FullName }
# Main installer: no third-party offers compiled in at all (/define:CLEAN).
$setupExe = "$dist\ScanKet_Setup_$ver.exe"
Invoke-Csc ($common + @('/target:winexe', '/define:CLEAN', "/out:$setupExe", "/win32icon:$obj\ScanKet.ico", "/win32manifest:$root\src\setup.manifest",
    "/resource:$dist\ScanKet.exe,ScanKet.exe") + $setup)

# Variant with the optional Yandex Browser offer. Its uninstaller is the clean installer above (embedded),
# so antivirus programs never remove Uninstall.exe from the install folder.
$yandexExe = "$dist\ScanKet_Setup_$ver-Yandex.exe"
Copy-Item $setupExe "$obj\Uninstall.exe" -Force
Invoke-Csc ($common + @('/target:winexe', "/out:$yandexExe", "/win32icon:$obj\ScanKet.ico", "/win32manifest:$root\src\setup.manifest",
    "/resource:$dist\ScanKet.exe,ScanKet.exe", "/resource:$obj\Uninstall.exe,Uninstall.exe") + $setup)

Write-Host '== Portable zip' -ForegroundColor Magenta
$pdir = Join-Path $obj 'portable\ScanKet'
Remove-Item -Recurse -Force (Join-Path $obj 'portable') -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $pdir | Out-Null
Copy-Item "$dist\ScanKet.exe" $pdir
Copy-Item "$root\LICENSE.txt" $pdir
Copy-Item "$root\LICENSE.txt" $dist
Set-Content -Path "$pdir\portable.ini" -Value '' -Encoding ascii
$zip = "$dist\ScanKet_Portable_$ver.zip"
Remove-Item $zip -ErrorAction SilentlyContinue
Compress-Archive -Path $pdir -DestinationPath $zip

Write-Host '== Checksums' -ForegroundColor Magenta
Start-Sleep -Seconds 5
if (-not (Test-Path $setupExe)) {
    Write-Warning "Installer was removed right after the build - most likely by antivirus (unsigned installer heuristics). See README: code signing / exclusions."
}
Get-ChildItem $dist -File | Where-Object { $_.Name -ne 'SHA256SUMS.txt' } | ForEach-Object {
    try { '{0}  {1}' -f (Get-FileHash $_.FullName -Algorithm SHA256 -ErrorAction Stop).Hash.ToLower(), $_.Name }
    catch { Write-Warning "Cannot hash $($_.Name) (locked by antivirus?)" }
} | Set-Content "$dist\SHA256SUMS.txt" -Encoding ascii

Write-Host "`nDone:" -ForegroundColor Green
Get-ChildItem $dist | Format-Table Name, @{n='KB';e={[math]::Round($_.Length/1KB)}} -AutoSize
