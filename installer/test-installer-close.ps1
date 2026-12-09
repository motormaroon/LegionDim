$ErrorActionPreference = 'Stop'
# Checks that setup and uninstall close a running LegionDim with --exit. Unlike test-installer.ps1
# this runs the app (it opens the keyboard controller; LegionDim does not change brightness at
# startup), so it first closes any running LegionDim the same way and restarts it afterwards.
# Works in a validation install (its own name, folder and uninstall entry) that watches the app's
# real instance lock; restores the Start with Windows value.
$root = Split-Path $PSScriptRoot -Parent
$work = Join-Path $root '.installer-validation'
$install = Join-Path $work 'Close Test App'
if (![IO.Path]::GetFullPath($install).StartsWith([IO.Path]::GetFullPath($root) + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Unexpected validation path' }
New-Item -ItemType Directory -Path $work -Force | Out-Null
& (Join-Path $root '.tools\InnoSetup\ISCC.exe') /Qp /DInstallerTest /DCloseTest (Join-Path $PSScriptRoot 'LegionDim.iss')
if ($LASTEXITCODE -ne 0) { throw 'Close-test installer compilation failed' }
$setup = Join-Path $root 'dist\LegionDim-Setup-CloseTest.exe'
$exe = Join-Path $install 'LegionDim.exe'
$lock = 'Local\LegionDim-048D-C197'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$original = (Get-Item $runKey).GetValue('LegionDim', $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
$results = New-Object Collections.Generic.List[string]
function Check([bool]$ok, [string]$what) { if (!$ok) { throw "FAILED: $what" }; $results.Add("  - $what") }
# Not Start-Process -Wait: in PowerShell 7 it also waits for the LegionDim that setup starts.
function Run([string]$file, [string[]]$arguments) { $p = Start-Process $file -ArgumentList $arguments -PassThru; $p.WaitForExit(); $p.ExitCode }
function Copies { @(Get-Process LegionDim -ErrorAction SilentlyContinue) }
function Wait-Running([string]$path) {
    for ($i = 0; $i -lt 50; $i++) {
        $p = Copies | Where-Object { $_.Path -eq $path }
        $held = $false; $m = $null
        if ([Threading.Mutex]::TryOpenExisting($lock, [ref]$m)) { $held = $true; $m.Dispose() }
        if ($p -and $held) { return $p }
        Start-Sleep -Milliseconds 200
    }
    throw "LegionDim did not start from $path"
}

$userCopy = Copies | Select-Object -First 1 -ExpandProperty Path
$silent = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/TASKS=', ('/DIR="' + $install + '"'))
try {
    # Inside try: whatever happens, finally starts the user's copy again.
    if ($userCopy) {
        $code = Run $userCopy @('--exit')
        if ($code -ne 0 -or (Copies).Count) { throw "Could not close the running LegionDim with --exit (exit code $code, copies left $((Copies).Count))" }
    }
    Check ((Run $setup ($silent + ('/LOG="' + (Join-Path $work 'close-install.log') + '"'))) -eq 0) 'installs while nothing runs'
    $first = Start-Process $exe -PassThru
    Wait-Running $exe | Out-Null
    $code = Run $setup ($silent + ('/LOG="' + (Join-Path $work 'close-upgrade.log') + '"'))
    Check ($code -eq 0) 'upgrade over a running copy succeeds'
    Check $first.HasExited 'upgrade closes the running copy'
    Check ($first.ExitCode -eq 0) 'the closed copy exited normally (as through its menu)'
    $second = Wait-Running $exe
    Check ($second.Id -ne $first.Id) 'silent upgrade starts the new copy in its place'
    Check ((Copies).Count -eq 1) 'exactly one copy runs afterwards'

    $code = Run (Join-Path $install 'unins000.exe') @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', ('/LOG="' + (Join-Path $work 'close-uninstall.log') + '"'))
    Check ($code -eq 0) 'uninstall over a running copy succeeds'
    Check ((Copies).Count -eq 0) 'uninstall closes the running copy'
    for ($i = 0; $i -lt 25 -and (Test-Path -LiteralPath $exe); $i++) { Start-Sleep -Milliseconds 200 } # the uninstaller finishes in the background
    Check (!(Test-Path -LiteralPath $exe)) 'uninstall removes the exe it closed'

    # A copy from before --exit ignores the request: simulated by holding its lock here.
    $old = New-Object Threading.Mutex($true, $lock)
    try {
        $code = Run $setup ($silent + ('/LOG="' + (Join-Path $work 'close-refuse.log') + '"'))
        Check ($code -ne 0) "setup refuses when the running copy will not exit (exit code $code)"
        Check (!(Test-Path -LiteralPath $exe)) 'and installs nothing'
        Check ([bool](Select-String -LiteralPath (Join-Path $work 'close-refuse.log') -Pattern 'still running' -Quiet)) 'and says LegionDim is still running'
    } finally { $old.ReleaseMutex(); $old.Dispose() }

    'PASS (' + $results.Count + ' checks):' | Set-Content -LiteralPath (Join-Path $work 'close-result.txt')
    $results | Add-Content -LiteralPath (Join-Path $work 'close-result.txt')
    Get-Content -LiteralPath (Join-Path $work 'close-result.txt')
} finally {
    foreach ($p in Copies | Where-Object { $_.Path -like "$install\*" }) { Run $p.Path @('--exit') | Out-Null }
    $uninstaller = Join-Path $install 'unins000.exe'
    if (Test-Path -LiteralPath $uninstaller) { Run $uninstaller @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') | Out-Null }
    $restore = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Microsoft\Windows\CurrentVersion\Run', $true)
    try { if ($null -eq $original) { $restore.DeleteValue('LegionDim', $false) } else { $restore.SetValue('LegionDim', $original) } } finally { $restore.Dispose() }
    if ($userCopy -and (Test-Path -LiteralPath $userCopy)) { Start-Process $userCopy | Out-Null }
}
