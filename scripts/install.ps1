<#
.SYNOPSIS
  Installs (or removes) the built plugin in a Notepad++ installation.

.DESCRIPTION
  Builds the solution (Release) and copies dist\MarkdownSeek to <NppDir>\plugins\MarkdownSeek,
  replacing an older copy. -NoBuild skips the build and installs the dist folder as it is (for example on a
  PC without the .NET SDK, where only the dist folder was copied).

  Notepad++ must be closed: it keeps the plugin DLLs locked while it runs.
  Installing under "C:\Program Files" needs an elevated (administrator) PowerShell.

  The plugin was called AIMarkdownPlusPlus before; an installed copy under that name is removed, and its settings
  are moved to the new config folder the first time the plugin starts.

  Settings, the log and the WebView2 profile live in the Notepad++ plugin config folder
  (%APPDATA%\Notepad++\plugins\config\MarkdownSeek for an installed Notepad++).
  This script leaves them alone, also with -Uninstall.

  Keep this file ASCII-only: Windows PowerShell 5.1 reads a BOM-less script as ANSI.

.EXAMPLE
  .\scripts\install.ps1

.EXAMPLE
  .\scripts\install.ps1 -NppDir C:\tools\npp.8.5.7.portable.x64

.EXAMPLE
  .\scripts\install.ps1 -NoBuild

.EXAMPLE
  .\scripts\install.ps1 -Uninstall
#>
param(
    # Folder that contains notepad++.exe.
    [string] $NppDir = (Join-Path $env:ProgramFiles 'Notepad++'),
    # Remove the plugin instead of installing it.
    [switch] $Uninstall,
    # Install the existing dist folder without building first.
    [switch] $NoBuild
)

$ErrorActionPreference = 'Stop'

$pluginName = 'MarkdownSeek'
$repoRoot = Split-Path $PSScriptRoot -Parent
$dist = Join-Path $repoRoot "dist\$pluginName"
$exe = Join-Path $NppDir 'notepad++.exe'
$target = Join-Path $NppDir "plugins\$pluginName"
# The plugin was called AIMarkdownPlusPlus before. Both would load side by side, so the old one is removed.
$legacyTarget = Join-Path $NppDir 'plugins\AIMarkdownPlusPlus'

if (-not (Test-Path $exe)) { throw "notepad++.exe not found in $NppDir. Pass the folder with -NppDir." }

# A running Notepad++ from this folder has the DLLs locked. Check before the (slow) build.
$exePath = (Resolve-Path $exe).Path
$running = Get-Process -Name 'notepad++' -ErrorAction SilentlyContinue |
    Where-Object { try { $_.Path -eq $exePath } catch { $false } }
if ($running) { throw "Notepad++ ($exePath) is running. Close it and run this script again." }

if (-not $Uninstall) {
    $solution = Join-Path $repoRoot "$pluginName.sln"
    if (-not $NoBuild -and (Test-Path $solution)) {
        if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
            throw "dotnet (the .NET SDK) was not found. Install it, or pass -NoBuild to install the existing dist folder."
        }
        Write-Host "Building $solution (Release)..."
        & dotnet build $solution -c Release -nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw "The build failed (exit code $LASTEXITCODE). Nothing was installed." }
    }
    if (-not (Test-Path (Join-Path $dist "$pluginName.dll"))) {
        throw "Build output not found: $dist. Run 'dotnet build MarkdownSeek.sln -c Release' first."
    }
}

try {
    if (Test-Path $target) { Remove-Item $target -Recurse -Force }
    if (Test-Path $legacyTarget) {
        Remove-Item $legacyTarget -Recurse -Force
        Write-Host "Removed the previous version (AIMarkdownPlusPlus) from $legacyTarget"
    }

    if ($Uninstall) {
        Write-Host "Removed $target"
        Write-Host 'Settings and logs were kept. Delete the plugin config folder by hand if you do not need them.'
        exit 0
    }

    Copy-Item $dist $target -Recurse
}
catch [System.UnauthorizedAccessException] {
    throw "No permission to write to $target. Run this script from an elevated (administrator) PowerShell."
}

# ProductVersion looks like "1.0.0+<commit>"; show the version part only.
$version = ((Get-Item (Join-Path $target "$pluginName.dll")).VersionInfo.ProductVersion -split '\+')[0]
Write-Host "Installed $pluginName $version to $target"
Write-Host 'Start Notepad++ and open Plugins > MarkdownSeek.'
