param([string]$Compiler)
$ErrorActionPreference = 'Stop'
if (!$Compiler) {
    $candidates = @(
        (Join-Path $PSScriptRoot '.tools\InnoSetup\ISCC.exe'),
        'C:\Program Files (x86)\Inno Setup 6\ISCC.exe',
        'C:\Program Files\Inno Setup 6\ISCC.exe'
    )
    $Compiler = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (!$Compiler) { throw 'Install Inno Setup 6 or supply -Compiler with the full ISCC.exe path.' }
if (!(Test-Path -LiteralPath (Join-Path $PSScriptRoot 'LegionDim.exe'))) { throw 'Build LegionDim.exe first with build.ps1.' }
& $Compiler (Join-Path $PSScriptRoot 'installer\LegionDim.iss')
if ($LASTEXITCODE -ne 0) { throw "Installer compiler failed: $LASTEXITCODE" }
$version = (Get-Item -LiteralPath (Join-Path $PSScriptRoot 'LegionDim.exe')).VersionInfo.ProductVersion
Get-Item -LiteralPath (Join-Path $PSScriptRoot "dist\LegionDim-Setup-$version.exe") | Select-Object FullName, Length
