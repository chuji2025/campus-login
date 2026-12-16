$ErrorActionPreference = 'Stop'
$scriptPath = Join-Path $PSScriptRoot '..\src\Hotspot.ps1'
$parseErrors = $null
$tokens = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($scriptPath,[ref]$tokens,[ref]$parseErrors)
if ($parseErrors.Count -gt 0) { throw 'Hotspot helper did not parse.' }
# Load only pure functions. Never execute the top-level WinRT code or toggle a real hotspot.
foreach ($name in @('Get-CampusHotspotContext','Complete-Hotspot')) {
    $functionAst = $ast.FindAll({param($node) $node -is [System.Management.Automation.Language.FunctionDefinitionAst]},$true) | Where-Object Name -eq $name
    if ($null -eq $functionAst) { throw ('Missing production function: ' + $name) }
    . ([scriptblock]::Create($functionAst.Extent.Text))
}
function New-Profile([Guid]$AdapterId,[string]$Level) {
    $profile = [pscustomobject]@{NetworkAdapter=[pscustomobject]@{NetworkAdapterId=$AdapterId};Level=$Level}
    $profile | Add-Member -MemberType ScriptMethod -Name GetNetworkConnectivityLevel -Value {return $this.Level}
    return $profile
}
$campusId = [Guid]'11111111-2222-3333-4444-555555555555'
$foreignId = [Guid]'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee'
$foreignProfile = New-Profile $foreignId 'InternetAccess'
$passed = 0
foreach ($level in @('None','LocalAccess','ConstrainedInternetAccess')) {
    $selectedProfile = New-Profile $campusId $level
    $context = Get-CampusHotspotContext @($foreignProfile,$selectedProfile) $campusId
    if ($context.state -ne 'ready' -or -not [object]::ReferenceEquals($selectedProfile,$context.profile)) { throw ('Selected campus profile must be tried immediately at ' + $level + ' without waiting for the Windows connectivity label.') }
    $passed++
}
$selectedProfile = New-Profile $campusId 'InternetAccess'
$context = Get-CampusHotspotContext @($foreignProfile,$selectedProfile) $campusId
if ($context.state -ne 'ready' -or -not [object]::ReferenceEquals($selectedProfile,$context.profile)) { throw 'Ready campus profile must be retained as the hotspot uplink.' }
$passed++
$preferredProfile = New-Profile $campusId 'LocalAccess'
$context = Get-CampusHotspotContext @($selectedProfile) $campusId $preferredProfile
if (-not [object]::ReferenceEquals($preferredProfile,$context.profile)) { throw 'Prefer the Windows preferred connection when it belongs to the verified campus adapter.' }
$passed++
$context = Get-CampusHotspotContext @($selectedProfile) $campusId $foreignProfile
if (-not [object]::ReferenceEquals($selectedProfile,$context.profile)) { throw 'A preferred VPN or other adapter must not replace the campus uplink.' }
$passed++
$context = Get-CampusHotspotContext @($foreignProfile) $campusId
if ($context.state -ne 'not_ready' -or $context.reason -ne 'ProfileMissing') { throw 'Missing campus profile must not fall back to a different interface.' }
$passed++
$reply = Complete-Hotspot 'failed' 'Exception' -2147024891 | ConvertFrom-Json
if ($reply.state -ne 'failed' -or $reply.reason -ne 'Exception' -or $reply.hresult -ne -2147024891) { throw 'Helper must preserve reason and numeric HRESULT.' }
$passed++
Write-Output ('Hotspot script tests: ' + $passed + ' passed; no Windows hotspot operation executed.')
