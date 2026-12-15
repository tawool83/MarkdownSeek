<#
.SYNOPSIS
  Builds the plugin and makes the release zip for Plugins Admin (nppPluginList).

.DESCRIPTION
  Builds the solution (Release) with the given version, zips dist\MarkdownSeek so that MarkdownSeek.dll sits at
  the root of the zip (Plugins Admin requires <folder-name>.dll at the root), and prints the SHA-256 of the zip
  and the JSON entry for nppPluginList (pl.x64.json).

  The version in Directory.Build.props is used unless -Version is given. Plugins Admin compares the list's
  "version" with the DLL's file version, so both come from the same value here.

  Output: release\MarkdownSeek_<version>_x64.zip and release\MarkdownSeek_<version>_x64.json (the list entry).

  Keep this file ASCII-only: Windows PowerShell 5.1 reads a BOM-less script as ANSI.

.EXAMPLE
  .\scripts\make-release.ps1

.EXAMPLE
  .\scripts\make-release.ps1 -Version 1.0.1 -DownloadUrl http://127.0.0.1:8765/MarkdownSeek_1.0.1_x64.zip
#>
param(
    # Version like 1.0.0. Defaults to <Version> in Directory.Build.props.
    [string] $Version,
    # Address Plugins Admin downloads the zip from. Defaults to the GitHub release asset for this version.
    [string] $DownloadUrl
)

$ErrorActionPreference = 'Stop'

$pluginName = 'MarkdownSeek'
$repoRoot = Split-Path $PSScriptRoot -Parent
$solution = Join-Path $repoRoot "$pluginName.sln"
$dist = Join-Path $repoRoot "dist\$pluginName"
$outDir = Join-Path $repoRoot 'release'

if (-not $Version) {
    [xml] $props = Get-Content (Join-Path $repoRoot 'Directory.Build.props')
    $Version = ($props.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version must look like 1.0.0 (got '$Version')." }
if (-not $DownloadUrl) {
    $DownloadUrl = "https://github.com/tawool83/MarkdownSeek/releases/download/v$Version/${pluginName}_${Version}_x64.zip"
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw "dotnet (the .NET SDK) was not found." }
Write-Host "Building $pluginName $Version (Release)..."
& dotnet build $solution -c Release -nologo -v quiet "-p:Version=$Version"
if ($LASTEXITCODE -ne 0) { throw "Build failed (exit code $LASTEXITCODE)." }

$dll = Join-Path $dist "$pluginName.dll"
if (-not (Test-Path $dll)) { throw "Build output not found: $dll" }
# Plugins Admin checks the DLL file version against the list ("1.0.0" -> "1.0.0.0").
$fileVersion = (Get-Item $dll).VersionInfo.FileVersion
if ($fileVersion -ne "$Version.0") { throw "DLL file version is $fileVersion, expected $Version.0." }

New-Item -ItemType Directory -Force $outDir | Out-Null
$zip = Join-Path $outDir "${pluginName}_${Version}_x64.zip"
if (Test-Path $zip) { Remove-Item $zip }
Add-Type -AssemblyName System.IO.Compression.FileSystem
# includeBaseDirectory = false: the files of dist\MarkdownSeek go to the root of the zip.
[System.IO.Compression.ZipFile]::CreateFromDirectory($dist, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

# Not Get-FileHash: it is missing when the module path points at PowerShell 7 modules.
$sha = [System.Security.Cryptography.SHA256]::Create()
$stream = [System.IO.File]::OpenRead($zip)
try { $hash = -join ($sha.ComputeHash($stream) | ForEach-Object { $_.ToString('X2') }) } finally { $stream.Dispose(); $sha.Dispose() }

$entry = [ordered]@{
    'folder-name'  = $pluginName
    'display-name' = $pluginName
    'version'      = $Version
    'id'           = $hash
    'repository'   = $DownloadUrl
    'description'  = 'Markdown preview (WebView2) and work-folder search by words and meaning (local embeddings via Ollama). Export to HTML/PDF, scroll sync, light/dark themes.'
    'author'       = 'tawool83'
    'homepage'     = 'https://github.com/tawool83/MarkdownSeek'
}
$json = $entry | ConvertTo-Json
$jsonPath = Join-Path $outDir "${pluginName}_${Version}_x64.json"
[System.IO.File]::WriteAllText($jsonPath, $json + "`r`n", (New-Object System.Text.UTF8Encoding $false))

Write-Host ""
Write-Host "Zip:     $zip ($((Get-Item $zip).Length) bytes)"
Write-Host "SHA-256: $hash"
Write-Host "Entry:   $jsonPath"
Write-Host $json
