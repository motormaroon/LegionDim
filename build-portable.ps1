# Builds the portable zip: dist\LegionDim-<version>-portable.zip, with a LegionDim folder holding
# LegionDim.exe, LegionDim.ini (which turns on portable mode), README.md and LICENSE.
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'LegionDim.exe'
if (!(Test-Path -LiteralPath $exe)) { throw 'Build LegionDim.exe first with build.ps1.' }
$version = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
if (!$version) { throw 'LegionDim.exe has no product version.' }

$dist = Join-Path $PSScriptRoot 'dist'
$stage = Join-Path $dist 'portable-stage'
$folder = Join-Path $stage 'LegionDim'
$zip = Join-Path $dist "LegionDim-$version-portable.zip"
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $folder | Out-Null

Copy-Item -LiteralPath $exe, (Join-Path $PSScriptRoot 'README.md'), (Join-Path $PSScriptRoot 'LICENSE') -Destination $folder
Set-Content -LiteralPath (Join-Path $folder 'LegionDim.ini') -Encoding ASCII -Value @(
    '; LegionDim portable settings.'
    '; While this file sits next to LegionDim.exe, settings are kept here instead of the Windows registry.'
    '; Theme: Dark, Light or System (follows Windows).'
    'Theme=System'
    '; The rest are set from the tray menu''s Settings window and added here when you save.'
)

if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Compress-Archive -Path $folder -DestinationPath $zip
Remove-Item -LiteralPath $stage -Recurse -Force
Get-Item -LiteralPath $zip | Select-Object FullName, Length
