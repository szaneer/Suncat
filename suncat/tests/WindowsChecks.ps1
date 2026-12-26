# @file WindowsChecks.ps1
# @brief Check syntax and mock the generated firewall rule set. No real system rule is touched.
param(
    [string]$Fixture = (Join-Path $PSScriptRoot '../../cmake-build-suncat/fixture-rules.ps1')
)
$ErrorActionPreference = 'Stop'

# @brief Refuse syntax errors before interpreting any test input.
function Read-SuncatSyntax {
    param([string]$Source)
    $tokens = $null
    $errorsFound = $null
    $parsed = [System.Management.Automation.Language.Parser]::ParseInput($Source,[ref]$tokens,[ref]$errorsFound)
    if ($errorsFound.Count) { throw $errorsFound[0] }
    return $parsed
}

$check = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../windows/Suncat-Check.cmd') -Raw
if ($check -notmatch '(?m)^"%PS%" -NoLogo -NoProfile -NonInteractive -Command "([^"]+)"\r?$') {
    throw 'Missing local diagnostic command.'
}
$diagnostic = Read-SuncatSyntax $Matches[1]
$writes = $diagnostic.FindAll({
    param($Node)
    $Node -is [System.Management.Automation.Language.CommandAst] -and
    $Node.GetCommandName() -match '^(Set|New|Enable|Disable|Remove|Install|Invoke|Start|Export|Out)-'
},$true)
if ($writes.Count) { throw 'The read-only check should not include changes.' }

$rules = Read-SuncatSyntax (Get-Content -LiteralPath $Fixture -Raw)
$allowed = @('Import-Module','Get-NetIPInterface','Get-NetAdapter','Get-NetIPAddress','Remove-SuncatStreamingRules',
             'Get-NetFirewallRule','Remove-NetFirewallRule','New-NetFirewallRule','Out-Null')
$commands = $rules.FindAll({param($Node) $Node -is [System.Management.Automation.Language.CommandAst]},$true)
foreach ($call in $commands) {
    if ($call.GetCommandName() -notin $allowed) { throw 'Unexpected command in firewall fixture.' }
}
Write-Output 'PowerShell syntax and command checks passed.'
if ([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT) {
    Write-Output 'Rule execution tests are restricted to the Linux lab.'
    exit 0
}

# @brief Stub native cmdlets in a local scope on a platform with no Windows firewall providers.
function Test-SuncatRules {
    param([bool]$HasAdapter, [int]$FailAt, [string]$Wire = 'active')
    $test = @{ records = @{'Suncat-S-1-5-21-1278-1248-LAN-TCP' = 'old'; 'other app' = 'untouched'}
               attempts = 0; removed = 0; failed = $false }
    function Import-Module { param($Name,[switch]$Force) }
    function Get-NetIPInterface {
        param($InterfaceAlias,$AddressFamily)
        if ($InterfaceAlias -ne 'Tailscale' -or $AddressFamily -ne 'IPv4') { throw 'Unexpected adapter' }
        return $HasAdapter
    }
    function Get-NetAdapter {
        param($Name)
        if ($Name -ne 'deck-us' -or $Wire -eq 'missing') { return $null }
        return [PSCustomObject]@{
            Status = $(if ($Wire -eq 'inactive') {'Down'} else {'Up'})
            InterfaceDescription = $(if ($Wire -eq 'other') {'Generic Ethernet'} else {'WireGuard Tunnel #2'})
        }
    }
    function Get-NetIPAddress {
        param($InterfaceAlias,$AddressFamily,$IPAddress)
        if ($InterfaceAlias -ne 'deck-us' -or $AddressFamily -ne 'IPv4' -or $IPAddress -ne '10.47.0.1') { throw 'Unexpected IP scope' }
        return $Wire -ne 'changed'
    }
    function Get-NetFirewallRule {
        param($Name,$ErrorAction)
        if ($test.records.ContainsKey($Name)) { return $Name }
    }
    function Remove-NetFirewallRule {
        process {
            if ($null -ne $_) { $test.records.Remove($_); $test.removed++ }
        }
    }
    function New-NetFirewallRule {
        param($Name,$DisplayName,$Group,$Direction,$Action,$Program,$Enabled,$Profile,$InterfaceType,
              $RemoteAddress,$Protocol,$LocalPort,$InterfaceAlias,$LocalAddress)
        if ($Group -ne 'Suncat' -or $Direction -ne 'Inbound' -or $Action -ne 'Allow' -or $Enabled -ne 'True' -or
            $Program -ne "C:\Users\O'Brian & Co\AppData\Local\Suncat\sunshine.exe") { throw 'Scope mismatch' }
        if ($Protocol -eq 'TCP') {
            if (($LocalPort -join ',') -ne '48184,48189,48210') { throw 'Wrong TCP ports' }
        } elseif ($Protocol -ne 'UDP' -or ($LocalPort -join ',') -ne '48198,48199,48200') { throw 'Wrong UDP ports' }
        if ($Name -like '*-LAN-*') {
            if ($InterfaceType -ne 'Wired' -or $RemoteAddress -ne 'LocalSubnet' -or $Profile -ne 'Private') {
                throw 'Unexpected LAN scope'
            }
        } elseif ($Name -like '*-Wire-*') {
            if ($InterfaceAlias -ne 'deck-us' -or $LocalAddress -ne '10.47.0.1' -or $RemoteAddress -ne '10.47.0.2' -or $Profile -ne 'Any') {
                throw 'Unexpected WireGuard rule'
            }
        } elseif ($InterfaceAlias -ne 'Tailscale' -or ($RemoteAddress -join ',') -ne '100.99.1.15,100.87.23.6') { throw 'Unexpected peer' }
        $test.attempts++
        if ($test.attempts -eq $FailAt) { throw 'Fixture failure' }
        $test.records.Add($Name,$Protocol)
    }
    try { & $rules.GetScriptBlock() }
    catch { $test.failed = $true }
    if ($test.records['other app'] -ne 'untouched') { throw 'Unexpected unrelated change' }
    if (!$HasAdapter -or $Wire -ne 'active') {
        if (!$test.failed -or $test.removed -ne 0 -or $test.records.Count -ne 2) { throw 'Missing adapter check' }
    } elseif ($FailAt) {
        if (!$test.failed -or $test.attempts -ne $FailAt -or $test.records.Count -ne 1) { throw 'Rollback check failed' }
    } elseif ($test.failed -or $test.attempts -ne 6 -or $test.records.Count -ne 7) { throw 'Incorrect final rule set' }
}

Test-SuncatRules $false 0
foreach ($bad in 'missing','inactive','other','changed') { Test-SuncatRules $true 0 $bad }
foreach ($index in 0..6) { Test-SuncatRules $true $index }
Write-Output 'Mock firewall checks passed for missing and changed adapters, success and all six failure positions.'
