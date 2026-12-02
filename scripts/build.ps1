param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
$Dist = Join-Path $Root "dist"
$Apps = Join-Path $Root "Apps"
$SetupDir = Join-Path $Root "src\RadialConvert.Setup"
$PayloadZip = Join-Path $SetupDir "payload.zip"

Write-Host "=== 1. Generating Assets ===" -ForegroundColor Cyan
& (Join-Path $PSScriptRoot "generate-assets.ps1")

Get-Process -Name "RadialConvert.Overlay", "RadialConvert.Settings", "RadialConvert.Setup" -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 1

if (Test-Path $Dist) {
    # Windows Explorer / dllhost may hold RadialConvert.ShellExtension.dll open; move locked files to TEMP instead of failing.
    Get-ChildItem -Path $Dist -Force | ForEach-Object {
        $item = $_
        try {
            Remove-Item -Path $item.FullName -Recurse -Force -ErrorAction Stop
        } catch {
            if (-not $item.PSIsContainer) {
                $stalePath = Join-Path $env:TEMP ($item.Name + ".stale_" + [guid]::NewGuid().ToString("N"))
                Move-Item -Path $item.FullName -Destination $stalePath -Force -ErrorAction SilentlyContinue
            }
        }
    }
}
if (Test-Path $Apps) { Remove-Item -Path $Apps -Recurse -Force }
if (Test-Path $PayloadZip) { Remove-Item -Path $PayloadZip -Force }

# Clear WPF obj folders to prevent stale BAML / connectionId mismatch on XAML edits
Get-ChildItem (Join-Path $Root "src") -Directory | ForEach-Object {
    $obj = Join-Path $_.FullName "obj"
    if (Test-Path $obj) { Remove-Item -Path $obj -Recurse -Force -ErrorAction SilentlyContinue }
}

New-Item -ItemType Directory -Path $Dist -Force | Out-Null
New-Item -ItemType Directory -Path $Apps -Force | Out-Null

Write-Host "=== 2. Building Single-File .NET Apps ($Configuration) ===" -ForegroundColor Cyan
dotnet publish (Join-Path $Root "src\RadialConvert.Overlay\RadialConvert.Overlay.csproj") `
    -c $Configuration -r win-x64 --no-self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false `
    -o $Dist
if ($LASTEXITCODE -ne 0) { throw "Overlay publish failed" }

dotnet publish (Join-Path $Root "src\RadialConvert.Settings\RadialConvert.Settings.csproj") `
    -c $Configuration -r win-x64 --no-self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false `
    -o $Dist
if ($LASTEXITCODE -ne 0) { throw "Settings publish failed" }

Write-Host "=== 3. Compiling Native x64 C++ ShellExtension DLL ===" -ForegroundColor Cyan
$vsWhere = "C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe"
$vsPath = & $vsWhere -latest -products * -property installationPath
if (-not $vsPath) { throw "Visual Studio not found via vswhere" }
$vsDevCmd = Join-Path $vsPath "Common7\Tools\VsDevCmd.bat"
if (-not (Test-Path $vsDevCmd)) { throw "VsDevCmd.bat not found at $vsDevCmd" }

$cppSrc = Join-Path $Root "src\RadialConvert.ShellExtension\RadialConvertShell.cpp"
$defFile = Join-Path $Root "src\RadialConvert.ShellExtension\exports.def"
$dllOut = Join-Path $Dist "RadialConvert.ShellExtension.dll"
$objDir = Join-Path $Root "src\RadialConvert.ShellExtension\obj"
New-Item -ItemType Directory -Path $objDir -Force | Out-Null

$cmd = "`"$vsDevCmd`" -arch=x64 -host_arch=x64 && cl.exe /nologo /O2 /MT /EHsc /std:c++17 /utf-8 /DUNICODE /D_UNICODE /LD `"$cppSrc`" /Fo`"$objDir\\`" /Fe`"$dllOut`" /link /DEF:`"$defFile`" shlwapi.lib ole32.lib user32.lib"
cmd.exe /c $cmd
if ($LASTEXITCODE -ne 0) { throw "ShellExtension C++ compile failed" }

Write-Host "=== 4. Staging Package Manifest, Assets & Scripts ===" -ForegroundColor Cyan
Copy-Item (Join-Path $Root "src\RadialConvert.Package\AppxManifest.xml") $Dist -Force
$distAssets = Join-Path $Dist "Assets"
New-Item -ItemType Directory -Path $distAssets -Force | Out-Null
Copy-Item (Join-Path $Root "src\RadialConvert.Package\Assets\*") $distAssets -Force
Copy-Item (Join-Path $PSScriptRoot "install.ps1") $Dist -Force
Copy-Item (Join-Path $PSScriptRoot "uninstall.ps1") $Dist -Force
Remove-Item (Join-Path $Dist "RadialConvert.ShellExtension.exp"), (Join-Path $Dist "RadialConvert.ShellExtension.lib"), (Join-Path $Dist "*.pdb") -ErrorAction SilentlyContinue

Write-Host "=== 5. Building Standalone Installer (RadialConvert.Setup.exe) ===" -ForegroundColor Cyan
Compress-Archive -Path (Join-Path $Dist "*") -DestinationPath $PayloadZip -Force

dotnet publish (Join-Path $SetupDir "RadialConvert.Setup.csproj") `
    -c $Configuration -r win-x64 --no-self-contained `
    -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false `
    -o $Dist
if ($LASTEXITCODE -ne 0) { throw "Setup publish failed" }
Remove-Item (Join-Path $Dist "*.pdb") -ErrorAction SilentlyContinue

Write-Host "=== 6. Collecting All Working EXEs into Apps\ ===" -ForegroundColor Cyan
Copy-Item (Join-Path $Dist "RadialConvert.Overlay.exe") $Apps -Force
Copy-Item (Join-Path $Dist "RadialConvert.Settings.exe") $Apps -Force
Copy-Item (Join-Path $Dist "RadialConvert.Setup.exe") $Apps -Force

Write-Host "Build completed successfully -> $Dist (All EXEs in $Apps)" -ForegroundColor Green
