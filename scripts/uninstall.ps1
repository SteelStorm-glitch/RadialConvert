$ErrorActionPreference = "SilentlyContinue"

Write-Host "Stopping RadialConvert processes..." -ForegroundColor Cyan
Get-Process -Name "RadialConvert.Overlay", "RadialConvert.Settings" -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 300

$pkg = Get-AppxPackage -Name "RadialConvert.ShellMenu" -ErrorAction SilentlyContinue
if ($pkg) {
    Write-Host "Removing Windows 11 Context Menu package..." -ForegroundColor Cyan
    $pkg | Remove-AppxPackage
}

$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
if (Test-Path $runKey) {
    Remove-ItemProperty -Path $runKey -Name "RadialConvert" -ErrorAction SilentlyContinue
}

$shellKey = "HKCU:\Software\Classes\*\shell\RadialConvert"
if (Test-Path $shellKey) {
    Remove-Item -Path $shellKey -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "RadialConvert uninstalled." -ForegroundColor Green
