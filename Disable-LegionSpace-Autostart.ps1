$ErrorActionPreference = 'Stop'
$resultPath = Join-Path $PSScriptRoot 'LegionSpace-autostart-result.json'
try {
    $service = Get-CimInstance Win32_Service -Filter "Name='DAService'"
    if ($null -eq $service -or $service.PathName -notmatch '\\Lenovo\\LegionSpace\\.*\\LSDaemon\.exe') {
        throw 'DAService does not point to the expected Lenovo Legion Space daemon. No change made.'
    }
    Set-Service -Name DAService -StartupType Manual
    $after = Get-CimInstance Win32_Service -Filter "Name='DAService'"
    if ($after.StartMode -ne 'Manual') { throw 'Service startup mode did not change to Manual.' }
    [pscustomobject]@{
        Success = $true
        Name = $after.Name
        StartMode = $after.StartMode
        State = $after.State
        PathName = $after.PathName
        CompletedAt = [DateTimeOffset]::Now.ToString('o')
    } | ConvertTo-Json | Set-Content -LiteralPath $resultPath
} catch {
    [pscustomobject]@{ Success = $false; Error = $_.Exception.Message } |
        ConvertTo-Json | Set-Content -LiteralPath $resultPath
    exit 1
}
