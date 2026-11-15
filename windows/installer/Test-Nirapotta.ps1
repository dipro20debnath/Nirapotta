<#
.SYNOPSIS
    Checks an installed Nirapotta: the service is running, it answers on its
    named pipe, and its data folder is closed to normal users. Prints a short
    report and exits with 1 if any check fails. Safe to run at any time.

.NOTES
    Works in Windows PowerShell 5.1 and PowerShell 7. Part of Nirapotta, GPL-3.0.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$failed = 0

function Report([string]$Name, [bool]$Ok, [string]$Detail) {
    $mark = if ($Ok) { 'OK  ' } else { 'FAIL' }
    Write-Host ("[{0}] {1}: {2}" -f $mark, $Name, $Detail)
    if (-not $Ok) { $script:failed++ }
}

function Read-Exactly([System.IO.Stream]$Stream, [int]$Count) {
    $buffer = New-Object byte[] $Count
    $offset = 0
    while ($offset -lt $Count) {
        $read = $Stream.Read($buffer, $offset, $Count - $offset)
        if ($read -le 0) { throw 'The service closed the pipe early.' }
        $offset += $read
    }
    return ,$buffer
}

# 1. Service state
$service = Get-Service -Name 'NirapottaService' -ErrorAction SilentlyContinue
if ($service) {
    Report 'Service' ($service.Status -eq 'Running') ("status {0}, start type {1}" -f $service.Status, $service.StartType)
} else {
    Report 'Service' $false 'not installed'
}

# 2. Pipe round trip: 4-byte little-endian length + UTF-8 JSON (docs/ARCHITECTURE.md)
try {
    $pipe = New-Object System.IO.Pipes.NamedPipeClientStream('.', 'Nirapotta.Service.v1', [System.IO.Pipes.PipeDirection]::InOut)
    $pipe.Connect(5000)
    $request = [System.Text.Encoding]::UTF8.GetBytes('{"version":1,"command":"get-status"}')
    $pipe.Write([BitConverter]::GetBytes([int]$request.Length), 0, 4)
    $pipe.Write($request, 0, $request.Length)
    $pipe.Flush()
    $length = [BitConverter]::ToInt32((Read-Exactly $pipe 4), 0)
    $json = [System.Text.Encoding]::UTF8.GetString((Read-Exactly $pipe $length))
    $pipe.Dispose()
    $response = $json | ConvertFrom-Json
    $ok = [bool]$response.ok -and $null -ne $response.status -and [int64]$response.status.eventCount -ge 1
    Report 'Pipe' $ok ("version {0}, {1} events recorded" -f $response.status.serviceVersion, $response.status.eventCount)
} catch {
    Report 'Pipe' $false $_.Exception.Message
}

# 3. Data folder must not be readable by ordinary users (threat model T2)
$dataDir = Join-Path $env:ProgramData 'Nirapotta'
if (Test-Path $dataDir) {
    $acl = Get-Acl -Path $dataDir
    $sids = $acl.Access | ForEach-Object { $_.IdentityReference.Translate([System.Security.Principal.SecurityIdentifier]).Value }
    $allowed = @('S-1-5-18', 'S-1-5-32-544') # LocalSystem, Administrators
    $extra = @($sids | Where-Object { $allowed -notcontains $_ })
    Report 'Data folder ACL' ($extra.Count -eq 0 -and $acl.AreAccessRulesProtected) ("{0} rules, inheritance blocked: {1}, others: {2}" -f $sids.Count, $acl.AreAccessRulesProtected, ($extra -join ', '))
} else {
    Report 'Data folder ACL' $false "$dataDir not found"
}

if ($failed -gt 0) {
    Write-Host "$failed check(s) failed."
    exit 1
}
Write-Host 'All checks passed.'
