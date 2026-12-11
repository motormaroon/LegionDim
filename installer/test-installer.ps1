$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$work = Join-Path $root '.installer-validation'
$install = Join-Path $work 'Installed App'
if (![IO.Path]::GetFullPath($install).StartsWith([IO.Path]::GetFullPath($root) + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Unexpected validation path' }
New-Item -ItemType Directory -Path $work -Force | Out-Null
$compiler = Join-Path $root '.tools\InnoSetup\ISCC.exe'
& $compiler /Qp /DInstallerTest (Join-Path $PSScriptRoot 'LegionDim.iss')
if ($LASTEXITCODE -ne 0) { throw 'Test installer compilation failed' }
$setup = Join-Path $root 'dist\LegionDim-Setup-Test.exe'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$key = Get-Item $runKey
$original = $key.GetValue('LegionDim', $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
$originalKind = if ($null -ne $original) { $key.GetValueKind('LegionDim') } else { $null }
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\LegionDim-Installer-Validation_is1'
$group = Join-Path ([Environment]::GetFolderPath('Programs')) 'LegionDim Installer Validation'
$desktop = Join-Path ([Environment]::GetFolderPath('Desktop')) 'LegionDim Installer Validation.lnk'
$expectedCommand = '"' + (Join-Path $install 'LegionDim.exe') + '"'
function Install-Test([string]$TaskArgument, [string]$LogName) {
    $arguments = @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',('/DIR="' + $install + '"'),('/LOG="' + (Join-Path $work $LogName) + '"'))
    if ($null -ne $TaskArgument -and $TaskArgument -ne 'inherit') { $arguments += $TaskArgument }
    $process = Start-Process $setup -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw "Install failed: $($process.ExitCode)" }
}
function Uninstall-Test {
    $uninstaller = Join-Path $install 'unins000.exe'
    if (Test-Path -LiteralPath $uninstaller) {
        $process = Start-Process $uninstaller -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',('/LOG="' + (Join-Path $work 'uninstall.log') + '"')) -WindowStyle Hidden -PassThru -Wait
        if ($process.ExitCode -ne 0) { throw "Uninstall failed: $($process.ExitCode)" }
    }
}
try {
    Install-Test '/TASKS=autostart,desktopicon' 'install.log'
    if ((Get-FileHash (Join-Path $install 'LegionDim.exe')).Hash -ne (Get-FileHash (Join-Path $root 'LegionDim.exe')).Hash) { throw 'Installed payload differs' }
    if ((Get-Item $runKey).GetValue('LegionDim') -ne $expectedCommand) { throw 'Autostart path is not correctly quoted' }
    if (!(Test-Path $uninstallKey) -or (Get-ItemProperty $uninstallKey).DisplayVersion -ne (Get-Item (Join-Path $root 'LegionDim.exe')).VersionInfo.ProductVersion) { throw 'Uninstall registration is missing' }
    if (!(Test-Path -LiteralPath (Join-Path $group 'LegionDim.lnk')) -or !(Test-Path -LiteralPath $desktop)) { throw 'Shortcuts are missing' }
    $shell = New-Object -ComObject WScript.Shell
    if ($shell.CreateShortcut((Join-Path $group 'LegionDim.lnk')).TargetPath -ne (Join-Path $install 'LegionDim.exe')) { throw 'Start menu target is incorrect' }
    Install-Test 'inherit' 'upgrade.log'
    if ((Get-Item $runKey).GetValue('LegionDim') -ne $expectedCommand) { throw 'Upgrade lost autostart' }
    Install-Test '/TASKS=' 'autostart-off.log'
    if ($null -ne (Get-Item $runKey).GetValue('LegionDim')) { throw 'Autostart off did not remove entry' }
    Install-Test '/TASKS=autostart' 'autostart-on.log'
    Uninstall-Test
    if ((Test-Path $uninstallKey) -or (Test-Path -LiteralPath (Join-Path $install 'LegionDim.exe')) -or (Test-Path -LiteralPath $desktop) -or (Test-Path -LiteralPath (Join-Path $group 'LegionDim.lnk'))) { throw 'Uninstall left registered application files or shortcuts' }
    if ($null -ne (Get-Item $runKey).GetValue('LegionDim')) { throw 'Uninstall left its autostart entry' }
    Install-Test '/TASKS=autostart' 'reinstall.log'
    $foreignCommand = '"D:\Apps\KBBackLight\LegionDim.exe"'
    Set-ItemProperty $runKey -Name LegionDim -Value $foreignCommand
    Uninstall-Test
    if ((Get-Item $runKey).GetValue('LegionDim') -ne $foreignCommand) { throw 'Uninstall removed a different installation startup entry' }
    'PASS: per-user install, spaced path, exact payload, shortcuts, uninstall registration, upgrade, autostart on/off, uninstall cleanup, and preservation of another installation startup entry.' | Set-Content -LiteralPath (Join-Path $work 'result.txt')
    Get-Content -LiteralPath (Join-Path $work 'result.txt')
} finally {
    try { Uninstall-Test } finally {
        $restore = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Microsoft\Windows\CurrentVersion\Run', $true)
        try {
            if ($null -eq $original) { $restore.DeleteValue('LegionDim', $false) }
            else { $restore.SetValue('LegionDim', $original, $originalKind) }
        } finally { $restore.Dispose() }
    }
}
