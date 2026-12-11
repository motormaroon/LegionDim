$ErrorActionPreference = 'Stop'
if (Get-Process LegionDim -ErrorAction SilentlyContinue) {
    throw 'Exit LegionDim from its tray menu before rebuilding.'
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ "/out:$PSScriptRoot\LegionDim.exe" "/win32icon:$PSScriptRoot\LegionDim.ico" "/resource:$PSScriptRoot\LegionDim.ico,LegionDim.ico" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll (Get-ChildItem "$PSScriptRoot\src\*.cs" | ForEach-Object FullName)
if ($LASTEXITCODE -ne 0) { throw "C# compiler failed with exit code $LASTEXITCODE" }
Write-Output "Built $PSScriptRoot\LegionDim.exe"
