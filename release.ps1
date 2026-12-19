<#
.SYNOPSIS
    Builds the installer and publishes it as a GitHub release.

.DESCRIPTION
    1. Reads the version from Directory.Build.props (BarcraftVersion).
    2. Checks that everything is committed and pushed, and that the release does not exist yet.
    3. Builds the installer with build.ps1 (Release).
    4. Creates the GitHub release v<version> with Barcraft-<version>-x64.msi and its .sha256 file.

    Needs the GitHub CLI (gh), signed in with "gh auth login".
    Running Barcraft installations find the new release within 6 hours.

.EXAMPLE
    .\release.ps1
    .\release.ps1 -Draft      # create it as a draft, publish it on GitHub later
#>
param(
    [switch]$Draft
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$buildRoot = if ($env:BARCRAFT_BUILD_DIR) { $env:BARCRAFT_BUILD_DIR } else { Join-Path $env:USERPROFILE 'barcraft-build' }

# version
[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = ($props.Project.PropertyGroup | ForEach-Object { $_.BarcraftVersion } | Where-Object { $_ } | Select-Object -First 1)
if (-not $version) { throw "BarcraftVersion was not found in Directory.Build.props." }
$tag = "v$version"
Write-Host "Release $tag" -ForegroundColor Cyan

# preconditions
if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { throw "The GitHub CLI (gh) is not installed: https://cli.github.com" }
gh auth status *> $null
if ($LASTEXITCODE -ne 0) { throw "Not signed in to GitHub. Run: gh auth login" }
if (git -C $root status --porcelain) { throw "There are uncommitted changes. Commit them first, so the release matches the code." }
git -C $root fetch --quiet origin
$ahead = git -C $root rev-list --count '@{u}..HEAD'
if ([int]$ahead -gt 0) { throw "$ahead commit(s) are not pushed yet. Push first: git push" }
gh release view $tag *> $null
if ($LASTEXITCODE -eq 0) { throw "The release $tag exists already. Raise BarcraftVersion in Directory.Build.props first." }

# build
& (Join-Path $root 'build.ps1') -Configuration Release
$msi = Join-Path $buildRoot "installer\Barcraft-$version-x64.msi"
$sha = "$msi.sha256"
if (-not (Test-Path $msi) -or -not (Test-Path $sha)) { throw "The installer or its checksum is missing: $msi" }

# publish
Write-Host "`nCreating the GitHub release $tag ..." -ForegroundColor Cyan
$arguments = @('release', 'create', $tag, $msi, $sha, '--title', "Barcraft $version", '--generate-notes', '--target', (git -C $root rev-parse HEAD))
if ($Draft) { $arguments += '--draft' }
gh @arguments
if ($LASTEXITCODE -ne 0) { throw "Creating the release failed." }

Write-Host "`nDone: Barcraft $version is released$(if ($Draft) { ' as a draft' })." -ForegroundColor Green
