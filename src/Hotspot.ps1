$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
function Complete-Hotspot([string]$State,[string]$Reason='Unknown',[Nullable[int]]$ErrorCode=$null) {
    $result = @{state=$State;reason=$Reason}
    if ($null -ne $ErrorCode) { $result.hresult=$ErrorCode }
    $result | ConvertTo-Json -Compress
}
function Get-CampusHotspotContext([object[]]$Profiles,[Guid]$AdapterId,[object]$PreferredProfile=$null) {
    $profile = $null
    if ($null -ne $PreferredProfile -and $null -ne $PreferredProfile.NetworkAdapter -and $PreferredProfile.NetworkAdapter.NetworkAdapterId -eq $AdapterId) { $profile=$PreferredProfile }
    if ($null -eq $profile) { $profile = $Profiles | Where-Object { $null -ne $_.NetworkAdapter -and $_.NetworkAdapter.NetworkAdapterId -eq $AdapterId } | Select-Object -First 1 }
    if ($null -eq $profile) { return @{state='not_ready';reason='ProfileMissing'} }
    return @{state='ready';profile=$profile}
}
try {
    Add-Type -AssemblyName System.Runtime.WindowsRuntime
    $null = [Windows.Networking.Connectivity.NetworkInformation,Windows.Networking.Connectivity,ContentType=WindowsRuntime]
    $null = [Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime]
    $null = [Windows.Networking.NetworkOperators.NetworkOperatorTetheringOperationResult,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime]
    $preferred = [Windows.Networking.Connectivity.NetworkInformation]::GetInternetConnectionProfile()
    $context = Get-CampusHotspotContext ([Windows.Networking.Connectivity.NetworkInformation]::GetConnectionProfiles()) ([Guid]$CampusAdapterId) $preferred
    if ($context.state -ne 'ready') { Complete-Hotspot $context.state $context.reason; exit }
    $profile = $context.profile
    # Attempt the same start API used by the BAT; connectivity labels are not a precondition.
    $manager = [Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager]::CreateFromConnectionProfile($profile)
    if ($manager.TetheringOperationalState.ToString() -eq 'On') { Complete-Hotspot 'already_on' 'AlreadyOn'; exit }
    if ($manager.TetheringOperationalState.ToString() -eq 'InTransition') { Complete-Hotspot 'not_ready' 'InTransition'; exit }
    $operation = $manager.StartTetheringAsync()
    $method = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
        $_.Name -eq 'AsTask' -and $_.IsGenericMethodDefinition -and
        $_.GetGenericArguments().Count -eq 1 -and $_.GetParameters().Count -eq 1 -and
        $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'
    } | Select-Object -First 1
    $task = $method.MakeGenericMethod([Windows.Networking.NetworkOperators.NetworkOperatorTetheringOperationResult]).Invoke($null, @($operation))
    if (-not $task.Wait(12000)) { Complete-Hotspot 'timeout' 'Timeout'; exit }
    $status = $task.Result.Status.ToString()
    if ($status -eq 'Success') { Complete-Hotspot 'started' $status }
    elseif ($status -eq 'AlreadyOn') { Complete-Hotspot 'already_on' $status }
    elseif ($status -in @('NetworkLimitedConnectivity','OperationInProgress')) { Complete-Hotspot 'not_ready' $status }
    else { Complete-Hotspot 'failed' $status }
} catch {
    $errorCode = $_.Exception.GetBaseException().HResult
    $reason = 'Exception'
    if ($null -ne $profile) {
        try {
            $capability = [Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager]::GetTetheringCapabilityFromConnectionProfile($profile)
            if ($capability.ToString() -ne 'Enabled') { $reason=$capability.ToString() }
        } catch { }
    }
    Complete-Hotspot 'failed' $reason $errorCode
}
