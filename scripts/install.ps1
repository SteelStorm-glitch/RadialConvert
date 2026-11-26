param(
    [switch]$NoStart
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
$Dist = if (Test-Path (Join-Path $PSScriptRoot "AppxManifest.xml")) { $PSScriptRoot } else { Join-Path $Root "dist" }
$Manifest = Join-Path $Dist "AppxManifest.xml"
$OverlayExe = Join-Path $Dist "RadialConvert.Overlay.exe"

if (-not (Test-Path $Manifest)) {
    throw "AppxManifest.xml not found at $Manifest. Run scripts\build.ps1 first."
}

Write-Host "Stopping running RadialConvert instances..." -ForegroundColor Cyan
Get-Process -Name "RadialConvert.Overlay", "RadialConvert.Settings" -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 300

$existing = Get-AppxPackage -Name "RadialConvert.ShellMenu" -ErrorAction SilentlyContinue
if ($existing) {
    Write-Host "Removing previous RadialConvert.ShellMenu package..." -ForegroundColor Cyan
    $existing | Remove-AppxPackage
}

Write-Host "Ensuring ALL APPLICATION PACKAGES read/execute ACL on $Dist..." -ForegroundColor Cyan
try {
    & icacls "$Dist" /grant "*S-1-15-2-1:(OI)(CI)(RX)" /T /Q | Out-Null
} catch {
    Write-Warning "icacls warning: $($_.Exception.Message)"
}

Write-Host "Registering Windows 11 Context Menu (Sparse MSIX)..." -ForegroundColor Cyan
try {
    Add-AppxPackage -Register $Manifest -ExternalLocation $Dist
}
catch {
    Write-Warning "Loose -Register failed ($($_.Exception.Message)). Trying packed unsigned Sparse MSIX fallback..."
    $makeAppx = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin\*\x64\makeappx.exe" | Select-Object -Last 1 -ExpandProperty FullName
    if (-not $makeAppx) { throw }
    $msixPath = Join-Path $env:TEMP "RadialConvert.ShellMenu.msix"
    $stageDir = Join-Path $env:TEMP "RadialConvert_MsixStage"
    if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
    New-Item -ItemType Directory -Path (Join-Path $stageDir "Assets") -Force | Out-Null
    Copy-Item $Manifest $stageDir -Force
    Copy-Item (Join-Path $Dist "Assets\*") (Join-Path $stageDir "Assets") -Force
    & $makeAppx pack /d $stageDir /p $msixPath /nv /o | Out-Null
    Add-AppxPackage -Path $msixPath -ExternalLocation $Dist -AllowUnsigned
}

$pkg = Get-AppxPackage -Name "RadialConvert.ShellMenu"
if (-not $pkg -or $pkg.Status -ne "Ok") {
    throw "Package registration did not reach Status Ok."
}
Write-Host "Registered package: $($pkg.PackageFullName) (Status: $($pkg.Status), Location: $($pkg.InstallLocation))" -ForegroundColor Green

# Register classic context menu fallback (Shift+F10 / Show more options)
if (Test-Path $OverlayExe) {
    $shellKey = "HKCU:\Software\Classes\*\shell\RadialConvert"
    $cmdKey = Join-Path $shellKey "command"
    New-Item -Path $cmdKey -Force | Out-Null
    Set-ItemProperty -Path $shellKey -Name "(Default)" -Value "Конвертировать..."
    Set-ItemProperty -Path $shellKey -Name "Icon" -Value "`"$OverlayExe`",0"
    Set-ItemProperty -Path $cmdKey -Name "(Default)" -Value "`"$OverlayExe`" --files `"%1`""
}

# Notify Explorer shell to refresh context menu associations immediately
try {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class ShellRefresh {
    [DllImport("shell32.dll")]
    public static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
}
"@ -ErrorAction SilentlyContinue
    [ShellRefresh]::SHChangeNotify(0x08000000, 0x0000, [IntPtr]::Zero, [IntPtr]::Zero)
} catch {}

if (-not $NoStart -and (Test-Path $OverlayExe)) {
    $runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
    if (-not (Test-Path $runKey)) { New-Item -Path $runKey -Force | Out-Null }
    Set-ItemProperty -Path $runKey -Name "RadialConvert" -Value "`"$OverlayExe`" --tray"
    Write-Host "Starting RadialConvert.Overlay in tray..." -ForegroundColor Cyan
    Start-Process -FilePath $OverlayExe -ArgumentList "--tray" -WorkingDirectory $Dist
}

Write-Host "RadialConvert installed! Right-click any file in Windows 11 Explorer -> 'Конвертировать...'" -ForegroundColor Green
