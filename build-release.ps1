# Builds everything a GitHub release needs, in dist\:
#   LegionDim-Setup-<version>.exe, LegionDim-<version>-portable.zip and SHA256SUMS.txt
# The version is LegionDim.Version in src\Program.cs. With -Publish it also creates the GitHub
# release v<version> with those three files (needs the GitHub CLI, gh, signed in). Its notes are
# that version's section of CHANGELOG.md, or GitHub's generated notes if there is none.
# The app's "Check for updates" reads the latest release and checks the installer against
# SHA256SUMS.txt, so publish all three files together.
param([switch]$Publish, [string]$Compiler)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

& .\build.ps1
if ($Compiler) { & .\build-installer.ps1 -Compiler $Compiler } else { & .\build-installer.ps1 }
& .\build-portable.ps1

$version = (Get-Item -LiteralPath .\LegionDim.exe).VersionInfo.ProductVersion
$files = @("dist\LegionDim-Setup-$version.exe", "dist\LegionDim-$version-portable.zip")
$sums = foreach ($file in $files) {
    $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $(Split-Path $file -Leaf)"
}
Set-Content -LiteralPath dist\SHA256SUMS.txt -Encoding ASCII -Value $sums
$files += 'dist\SHA256SUMS.txt'
Get-Item -LiteralPath $files | Select-Object Name, Length

if ($Publish) {
    # The "## <version>" section of CHANGELOG.md, up to the next "## " heading.
    $notes = $null
    if (Test-Path -LiteralPath CHANGELOG.md) {
        $section = $false
        $notes = foreach ($line in Get-Content -LiteralPath CHANGELOG.md -Encoding UTF8) {
            if ($line -match '^## ') {
                if ($section) { break }
                $section = $line -match "^## \[?$([regex]::Escape($version))\]?(\s|$)"
                continue
            }
            if ($section) { $line }
        }
        $notes = ($notes -join "`n").Trim()
    }
    if ($notes) {
        $notesFile = Join-Path dist "notes-$version.md"
        Set-Content -LiteralPath $notesFile -Encoding UTF8 -Value $notes
        gh release create "v$version" @files --title "LegionDim $version" --notes-file $notesFile
    } else {
        gh release create "v$version" @files --title "LegionDim $version" --generate-notes
    }
    if ($LASTEXITCODE -ne 0) { throw "gh release create failed: $LASTEXITCODE" }
}
