<#
.SYNOPSIS
    Builds Barcraft and its installer.

.DESCRIPTION
    1. Publishes the app (self-contained: .NET and the Windows App SDK are included).
    2. Builds the MSI installer from it.

    Everything is written to %USERPROFILE%\barcraft-build (or $env:BARCRAFT_BUILD_DIR),
    never into the source folder. The finished installer is in <build folder>\installer.

.EXAMPLE
    .\build.ps1
    .\build.ps1 -Configuration Debug
#>
param(
    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release',
    [ValidateSet('x64')]
    [string]$Platform = 'x64'
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$buildRoot = if ($env:BARCRAFT_BUILD_DIR) { $env:BARCRAFT_BUILD_DIR } else { Join-Path $env:USERPROFILE 'barcraft-build' }
$rid = "win-$($Platform.ToLower())"
$publishDir = Join-Path $buildRoot "publish\$rid"
$installerDir = Join-Path $buildRoot 'installer'

Write-Host "Build folder: $buildRoot" -ForegroundColor Cyan

# 1. app
Write-Host "`n[1/2] Publishing Barcraft ($Configuration, $rid) ..." -ForegroundColor Cyan
if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
dotnet publish "$root\src\Barcraft\Barcraft.csproj" -c $Configuration -r $rid -o $publishDir -p:Platform=$Platform -nologo
if ($LASTEXITCODE -ne 0) { throw "Publishing the app failed." }

# 2. installer
Write-Host "`n[2/2] Building the installer ..." -ForegroundColor Cyan
dotnet build "$root\installer\Barcraft.Installer.wixproj" -c $Configuration -p:Platform=$Platform -p:PublishDir=$publishDir -nologo
if ($LASTEXITCODE -ne 0) { throw "Building the installer failed." }

New-Item -ItemType Directory -Force $installerDir | Out-Null
$msi = Get-ChildItem (Join-Path $buildRoot 'artifacts\bin\Barcraft.Installer') -Recurse -Filter *.msi |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
Copy-Item $msi.FullName $installerDir -Force
$out = Join-Path $installerDir $msi.Name

# checksum for the updater: attach <name>.msi and <name>.msi.sha256 to the GitHub release
$hash = (Get-FileHash $out -Algorithm SHA256).Hash.ToLower()
[IO.File]::WriteAllText("$out.sha256", "$hash  $($msi.Name)`n")
Write-Host "Checksum: $out.sha256"

Write-Host "`nDone: $out ($([math]::Round((Get-Item $out).Length / 1MB, 1)) MB)" -ForegroundColor Green
