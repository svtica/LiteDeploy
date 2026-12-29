# LiteDeploy-Module
# Label: Tidy11 - Windows 11 baseline (Copilot, Recall, agents, telemetry, ads)
# Processes:
# Parameter: Mode default=Apply values=Apply|Revert Apply: enforce the settings set to yes; Revert: remove what they set
# Parameter: Preset default=Safe values=Safe|Full|AIOnly Answer of every setting left at preset: Safe (yes to all but package removal), Full (yes to all) or AIOnly (yes to the Copilot and AI settings only)
# Parameter: RemoveCopilotApp default=preset values=preset|yes|no yes: set the Microsoft policy that uninstalls the Copilot app once (not undone by Revert)
# Parameter: PaintAI default=preset values=preset|yes|no yes: turn off AI in Paint (Cocreator, Image Creator, generative fill and erase, background removal)
# Parameter: NotepadAI default=preset values=preset|yes|no yes: turn off AI in Notepad (Copilot, rewrite, summarize)
# Parameter: EdgeAI default=preset values=preset|yes|no yes: turn off Copilot in Edge (sidebar, page context, Compose, AI history search and themes, agent browsing)
# Parameter: OfficeCopilot default=preset values=preset|yes|no yes: turn off Copilot in the Microsoft 365 apps
# Parameter: Telemetry default=preset values=preset|yes|no yes: lowest telemetry level, disable DiagTrack, dmwappushservice and the telemetry tasks
# Parameter: ErrorReporting default=preset values=preset|yes|no yes: turn off Windows Error Reporting
# Parameter: Ads default=preset values=preset|yes|no yes: turn off Spotlight, suggestions, consumer content, advertising ID and Start recommendations
# Parameter: ActivityHistory default=preset values=preset|yes|no yes: stop collecting and uploading the activity history
# Parameter: Location default=preset values=preset|yes|no yes: turn off location services (the automatic time zone stops working)
# Parameter: Widgets default=preset values=preset|yes|no yes: turn off Widgets (news and interests, board, lock screen)
# Parameter: WebSearch default=preset values=preset|yes|no yes: remove Bing web results and suggestions from the Start search
# Parameter: ContextMenu default=preset values=preset|yes|no yes: bring back the classic (full) right-click menu of File Explorer
# Parameter: EdgeTweaks default=preset values=preset|yes|no yes: Edge without first-run pages, startup boost and background mode
# Parameter: OfficeTelemetry default=preset values=preset|yes|no yes: turn off the telemetry of the Microsoft 365 apps (connected experiences kept)
# Parameter: Xbox default=preset values=preset|yes|no yes: disable the Xbox Live services (XboxGipSvc kept: other game controllers use it)
# Parameter: GameDVR default=preset values=preset|yes|no yes: turn off Game Bar recording (Game DVR)
# Parameter: StartupDelay default=preset values=preset|yes|no yes: open the startup apps right after sign-in (no delay, no wait for an idle computer)
# Parameter: RemoveAIPackages default=preset values=preset|yes|no yes: uninstall the Copilot and Microsoft 365 Copilot apps, remove the Recall optional feature (not undone by Revert)
# Parameter: RemoveConsumerApps default=preset values=preset|yes|no yes: uninstall consumer apps: Bing News and Weather, Solitaire, Clipchamp, personal Teams, Tips... (not undone by Revert)
# Parameter: ExtraPackages default= Other app packages to uninstall, names separated by ; (a * at the end matches the start of the name); system packages are refused
<#
.SYNOPSIS
    LiteDeploy update module: enforces the Tidy11 baseline on Windows 11
    workstations (Copilot, Recall, agentic features, AI in the inbox apps,
    telemetry, ads, web search and cleanup settings).

.DESCRIPTION
    Self-contained: the baseline is in this file, so the signed module is the
    only thing LiteDeploy copies to the computer. Same keys as the Tidy11
    project (GUI presets, Tidy11-Remediate.ps1, Tidy11-User.ps1), checked on Windows 11 24H2 (26100), 25H2 (26200),
    26H2 (26300) and 26H1 (28000).

    Always applied: Windows Copilot, in-app browsing and Cowork actions of the
    Copilot desktop app, Recall, Click to Do, the Settings agent,
    agent workspaces and agent connectors, generative AI access of the apps,
    Copilot taskbar button and Ask Copilot menu, typing and inking data.

    Every other setting is preset (the answer of Preset), yes (applied) or
    no (left alone); Preset gives the answer of the settings left at preset:
        Safe    every setting on (corporate workstations: gaming included),
                except RemoveAIPackages and RemoveConsumerApps
        Full    every setting on, package removal included
        AIOnly  RemoveCopilotApp, PaintAI, NotepadAI, EdgeAI and
                OfficeCopilot on, the others off
    ExtraPackages does not follow the preset: empty, nothing more is removed.

    Package removal (RemoveAIPackages, RemoveConsumerApps, ExtraPackages):
    the packages are removed for every user and from the provisioned
    packages (new profiles), and Check reports outdated while one is back
    (reinstalled from the Store, for example). Revert does not reinstall
    them. Framework and non-removable packages are never removed, and
    ExtraPackages refuses the names of protected packages (Store, App
    Installer, frameworks, Teams for work, system components). The Recall
    optional feature asks for a restart: exit code 3010.

    Machine part: HKLM policies, services, scheduled tasks.
    User part: written to every loaded user hive (users logged on during the
    run) and to the Default user profile (new profiles). Profiles that are not
    loaded get the user part on a later run, while their user is logged on.

    Check: every selected machine value, service state and the user values of
    the loaded hives match -> uptodate; else outdated, with the number of
    differences and the first ones. In Revert mode: uptodate when nothing of
    the selected settings is left.
    Update: applies (or reverts) the selected settings, then reports like
    Check. No process is closed. Some changes (Recall, agents, context menu)
    take effect after a restart or the next sign-in; the module does not
    restart the computer.

    A setting changed from yes to no is left as it is on the computers (the
    module never removes what it no longer manages: a GPO may set the same
    value): run Revert, then Apply with the new values. Revert does not
    reinstall the Copilot app removed by RemoveMicrosoftCopilotApp (reinstall
    it from the Microsoft Store).

.PARAMETER Action
    Check or Update.

.EXAMPLE
    powershell.exe -NoProfile -File Tidy11.ps1 -Action Check
    Reports whether the computer matches the baseline (run as SYSTEM by
    LiteDeploy.Worker.exe, with the LITEDEPLOY_PARAM_* values of the row).

.NOTES
    Baseline of the Tidy11 project (https://github.com/svtica/Tidy11). Keep this
    file ASCII only. See docs/modules.md, Tidy11.
#>
param(
    [ValidateSet('Check', 'Update')]
    [string] $Action = 'Check'
)
$ErrorActionPreference = 'Stop'

$BaselineVersion = '2026.12.1'

function Write-LiteDeployResult([string] $Status, [string] $Installed, [string] $Available, [string] $Message) {
    $fields = @('LDW1', 'type=module', "status=$([uri]::EscapeDataString($Status))")
    if ($Installed) { $fields += "installed=$([uri]::EscapeDataString($Installed))" }
    if ($Available) { $fields += "available=$([uri]::EscapeDataString($Available))" }
    if ($Message)   { $fields += "message=$([uri]::EscapeDataString($Message))" }
    Write-Output ($fields -join "`t")
}

# ---------------------------------------------------------------------------
#  Parameters
# ---------------------------------------------------------------------------
$mode = $env:LITEDEPLOY_PARAM_Mode
if (-not $mode) { $mode = 'Apply' }
if ($mode -notmatch '^(?i)(Apply|Revert)$') { throw "Parameter Mode: '$mode' is not Apply or Revert" }
$revert = $mode -match '^(?i)Revert$'

$preset = $env:LITEDEPLOY_PARAM_Preset
if (-not $preset) { $preset = 'Safe' }
if ($preset -notmatch '^(?i)(Safe|Full|AIOnly)$') { throw "Parameter Preset: '$preset' is not Safe, Full or AIOnly" }

$allSettings = @('RemoveCopilotApp', 'PaintAI', 'NotepadAI', 'EdgeAI', 'OfficeCopilot', 'Telemetry', 'ErrorReporting', 'Ads',
                 'ActivityHistory', 'Location', 'Widgets', 'WebSearch', 'ContextMenu', 'EdgeTweaks', 'OfficeTelemetry',
                 'Xbox', 'GameDVR', 'StartupDelay', 'RemoveAIPackages', 'RemoveConsumerApps')
$packageSettings = @('RemoveAIPackages', 'RemoveConsumerApps')
# Settings of each preset (the others are off)
$presetSettings = @{
    'Safe'   = @($allSettings | Where-Object { $packageSettings -notcontains $_ })
    'Full'   = $allSettings
    'AIOnly' = @('RemoveCopilotApp', 'PaintAI', 'NotepadAI', 'EdgeAI', 'OfficeCopilot')
}
$presetKey = @($presetSettings.Keys | Where-Object { $_ -eq $preset })[0]   # case of the table

# yes / no / default (empty or "default": the value of the preset)
function Get-Setting([string] $Name) {
    $v = [Environment]::GetEnvironmentVariable("LITEDEPLOY_PARAM_$Name")
    if ($v) { $v = $v.Trim() }
    # preset (or empty): the answer of the preset; "default" is still read (module 1.0.48)
    if (-not $v -or $v -match '^(?i)(preset|default)$') { return ($presetSettings[$presetKey] -contains $Name) }
    if ($v -match '^(?i)(yes|y|true|1|oui|o)$') { return $true }
    if ($v -match '^(?i)(no|n|false|0|non)$') { return $false }
    throw "Parameter ${Name}: '$v' is not preset, yes or no"
}

$on = @{}
foreach ($n in $allSettings) { $on[$n] = Get-Setting $n }

# Telemetry level: the lowest one the edition honors
$editionId = [string](Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' -ErrorAction SilentlyContinue).EditionID
$telemetryLevel = if ($editionId -like '*Home*') { 2 } elseif ($editionId -match 'Enterprise|Education|IoT') { 0 } else { 1 }

# ---------------------------------------------------------------------------
#  Baseline: machine values (HKLM), user values, services, tasks
# ---------------------------------------------------------------------------
$pol  = 'SOFTWARE\Policies\Microsoft\Windows'
$ai   = "$pol\WindowsAI"
$edge = 'SOFTWARE\Policies\Microsoft\Edge'
$adv  = 'Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
$cdm  = 'Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager'

$machine = [System.Collections.Generic.List[object]]::new()
$user = [System.Collections.Generic.List[object]]::new()
# RemoveKey: key deleted by Revert (instead of the value), for values that only work through their key
function New-Entry([string] $Path, [string] $Name, $Value, [string] $Type, [string] $RemoveKey) {
    [pscustomobject]@{ Path = $Path; Name = $Name; Type = $Type; Value = $Value; RemoveKey = $RemoveKey }
}
function M([string] $Path, [string] $Name, $Value, [string] $Type = 'DWord') { $machine.Add((New-Entry $Path $Name $Value $Type $null)) }
function U([string] $Path, [string] $Name, $Value, [string] $Type = 'DWord', [string] $RemoveKey = $null) {
    $user.Add((New-Entry $Path $Name $Value $Type $RemoveKey))
}

# --- Windows AI (always) ---
M "$pol\WindowsCopilot" 'TurnOffWindowsCopilot' 1
M $ai 'DisableAIDataAnalysis' 1
M $ai 'AllowRecallEnablement' 0
M $ai 'AllowRecallExport' 0
M $ai 'TurnOffSavingSnapshots' 1
M $ai 'DisableClickToDo' 1
M $ai 'DisableSettingsAgent' 1
# Agentic features: enums, 2 = force disable (1 would force them on)
M $ai 'DisableAgentWorkspaces' 2
M $ai 'DisableAgentConnectors' 2
M $ai 'ConfigureAgentConnectors' 2   # name used by the 26H2 administrative template
M $ai 'DisableRemoteAgentConnectors' 2
# Copilot desktop app (version 152+): in-app browsing is on by default for work accounts from January 2027
M 'SOFTWARE\Policies\Microsoft\Copilot' 'BrowsingEnabled' 0
M 'SOFTWARE\Policies\Microsoft\Copilot' 'CopilotCoworkToolActionsEnabled' 0
M "$pol\AppPrivacy" 'LetAppsAccessGenerativeAI' 2
M "$pol\AppPrivacy" 'LetAppsAccessSystemAIModels' 2
M "$pol\CloudContent" 'DisableCopilotPinScreen' 1   # Microsoft 365 Copilot setup screen at sign-in (26H2)
U 'Software\Policies\Microsoft\Windows\WindowsCopilot' 'TurnOffWindowsCopilot' 1
U 'Software\Policies\Microsoft\Windows\WindowsAI' 'DisableAIDataAnalysis' 1
U 'Software\Policies\Microsoft\Windows\WindowsAI' 'DisableClickToDo' 1
U 'Software\Policies\Microsoft\Windows\WindowsAI' 'DisableRecallDataProviders' 1
U 'Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked' '{CB3B0003-8088-4EDE-8769-8B354AB2FF8C}' 'Ask Copilot' 'String'
U $adv 'ShowCopilotButton' 0
U 'Software\Microsoft\input\Settings' 'InsightsEnabled' 0
U 'Software\Microsoft\InputPersonalization' 'RestrictImplicitInkCollection' 1
U 'Software\Microsoft\InputPersonalization' 'RestrictImplicitTextCollection' 1

if ($on.RemoveCopilotApp) {
    M $ai 'RemoveMicrosoftCopilotApp' 1
    U 'Software\Policies\Microsoft\Windows\WindowsAI' 'RemoveMicrosoftCopilotApp' 1
}
if ($on.PaintAI) {
    foreach ($n in 'DisableImageCreator', 'DisableCocreator', 'DisableGenerativeFill', 'DisableGenerativeErase', 'DisableRemoveBackground') {
        M 'SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint' $n 1
    }
}
if ($on.NotepadAI) { M 'SOFTWARE\Policies\WindowsNotepad' 'DisableAIFeatures' 1 }
if ($on.EdgeAI) {
    foreach ($n in 'EdgeCopilotEnabled', 'HubsSidebarEnabled', 'CopilotPageContext', 'EdgeEntraCopilotPageContext',
                   'EdgeHistoryAISearchEnabled', 'ComposeInlineEnabled', 'BuiltInAIAPIsEnabled', 'AIGenThemesEnabled',
                   'ShareBrowsingHistoryWithCopilotSearchAllowed', 'Microsoft365CopilotChatIconEnabled',
                   'AllowBrowsingWithCopilot', 'CopilotCoworkToolActionsEnabled') {
        M $edge $n 0
    }
}
if ($on.OfficeCopilot) {
    M 'SOFTWARE\Policies\Microsoft\office\16.0\common\copilot' 'disablecopilot' 1
    foreach ($app in 'Word', 'Excel', 'PowerPoint', 'OneNote', 'Outlook') { U "Software\Microsoft\Office\16.0\$app\Copilot" 'Enabled' 0 }
}
if ($on.Telemetry) {
    M "$pol\DataCollection" 'AllowTelemetry' $telemetryLevel
    M "$pol\DataCollection" 'AllowDeviceNameInTelemetry' 0
    M "$pol\AppCompat" 'DisableApplicationInboxDependencyData' 1   # 26H2
    U $adv 'Start_TrackProgs' 0
    U 'Software\Microsoft\Siuf\Rules' 'NumberOfSIUFInPeriod' 0
}
if ($on.ErrorReporting) { M "$pol\Windows Error Reporting" 'Disabled' 1 }
if ($on.Ads) {
    M "$pol\AdvertisingInfo" 'DisabledByGroupPolicy' 1
    foreach ($n in 'DisableWindowsSpotlightFeatures', 'DisableWindowsSpotlightOnSettings', 'DisableConsumerFeatures',
                   'DisableWindowsConsumerFeatures', 'DisableSoftLanding', 'DisableAccountNotifications',
                   'DisableConsumerAccountStateContent', 'DisableGetStarted') {
        M "$pol\CloudContent" $n 1
    }
    U 'Software\Policies\Microsoft\Windows\CloudContent' 'DisableTailoredExperiencesWithDiagnosticData' 1
    U $adv 'Start_IrisRecommendations' 0
    foreach ($n in 'SilentInstalledAppsEnabled', 'SystemPaneSuggestionsEnabled', 'SoftLandingEnabled',
                   'SubscribedContent-338388Enabled', 'SubscribedContent-338389Enabled',
                   'SubscribedContent-353694Enabled', 'SubscribedContent-353696Enabled') {
        U $cdm $n 0
    }
}
if ($on.ActivityHistory) {
    foreach ($n in 'EnableActivityFeed', 'PublishUserActivities', 'UploadUserActivities') { M "$pol\System" $n 0 }
}
if ($on.Location) { M "$pol\LocationAndSensors" 'DisableLocation' 1 }
if ($on.Widgets) {
    M 'SOFTWARE\Policies\Microsoft\Dsh' 'AllowNewsAndInterests' 0
    M 'SOFTWARE\Policies\Microsoft\Dsh' 'DisableWidgetsBoard' 1
    M 'SOFTWARE\Policies\Microsoft\Dsh' 'DisableWidgetsOnLockScreen' 1
}
if ($on.WebSearch) {
    M "$pol\Explorer" 'DisableSearchBoxSuggestions' 1
    M "$pol\Windows Search" 'DisableWebSearch' 1
    M "$pol\Windows Search" 'ConnectedSearchUseWeb' 0
    U 'Software\Policies\Microsoft\Windows\Explorer' 'DisableSearchBoxSuggestions' 1
    U 'Software\Microsoft\Windows\CurrentVersion\Search' 'BingSearchEnabled' 0
    U 'Software\Microsoft\Windows\CurrentVersion\Search' 'CortanaConsent' 0
}
if ($on.ContextMenu) {
    # An empty InprocServer32 of this class brings back the full menu; Revert deletes the class key
    $clsid = 'Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}'
    U "$clsid\InprocServer32" '(default)' '' 'String' $clsid
}
if ($on.EdgeTweaks) {
    M $edge 'HideFirstRunExperience' 1
    M $edge 'StartupBoostEnabled' 0
    M $edge 'BackgroundModeEnabled' 0
}
if ($on.OfficeTelemetry) {
    U 'Software\Policies\Microsoft\Office\Common\ClientTelemetry' 'DisableTelemetry' 1
}
if ($on.GameDVR) {
    M "$pol\GameDVR" 'AllowGameDVR' 0
    U 'Software\Microsoft\Windows\CurrentVersion\GameDVR' 'AppCaptureEnabled' 0
    U 'System\GameConfigStore' 'GameDVR_Enabled' 0
}
if ($on.StartupDelay) {
    # Windows 11 holds the startup apps until the computer is idle (not documented by Microsoft)
    U 'Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize' 'StartupDelayInMSec' 0
    U 'Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize' 'WaitForIdleState' 0
}

# Values written by Tidy11 1.0 where no policy exists: removed in both modes
$staleUser = @(
    @{ Path = $ai; Name = 'DisableAgentConnectors' }, @{ Path = $ai; Name = 'DisableAgentWorkspaces' },
    @{ Path = $ai; Name = 'DisableRemoteAgentConnectors' }, @{ Path = $ai; Name = 'DisableSettingsAgent' }
)

# Services: start type restored by Revert. XboxGipSvc is left alone: it also serves other game controllers
$services = @()
if ($on.Telemetry) { $services += @{ Name = 'DiagTrack'; Revert = 'Automatic' }, @{ Name = 'dmwappushservice'; Revert = 'Manual' } }
if ($on.Location)  { $services += @{ Name = 'lfsvc'; Revert = 'Manual' } }
if ($on.Xbox) {
    foreach ($n in 'XblAuthManager', 'XblGameSave', 'XboxNetApiSvc') { $services += @{ Name = $n; Revert = 'Manual' } }
}
$taskPaths = @()
if ($on.Telemetry) {
    $taskPaths += '\Microsoft\Windows\Application Experience\', '\Microsoft\Windows\Autochk\',
                  '\Microsoft\Windows\Customer Experience Improvement Program\', '\Microsoft\Windows\DiskDiagnostic\',
                  '\Microsoft\Windows\Feedback\Siuf\'
}
if ($on.ErrorReporting) { $taskPaths += '\Microsoft\Windows\Windows Error Reporting\' }

# App packages to remove (Name of Get-AppxPackage; a * at the end matches the start of the name)
$aiPackages = @('Microsoft.Copilot', 'Microsoft.Windows.Ai.Copilot.Provider', 'Microsoft.MicrosoftOfficeHub')
$consumerPackages = @(
    'Microsoft.BingNews', 'Microsoft.BingWeather', 'Microsoft.BingSearch', 'Microsoft.MicrosoftSolitaireCollection',
    'Clipchamp.Clipchamp', 'MicrosoftTeams', 'Microsoft.GetHelp', 'Microsoft.Getstarted', 'Microsoft.WindowsFeedbackHub',
    'Microsoft.GamingApp', 'Microsoft.XboxApp', 'Microsoft.ZuneVideo', 'Microsoft.MixedReality.Portal', 'Microsoft.SkypeApp',
    'Microsoft.549981C3F5F10'
)
# Never removed through ExtraPackages (Store, winget, frameworks, Teams for work, sign-in and system parts)
$protectedPackages = @(
    'Microsoft.WindowsStore', 'Microsoft.StorePurchaseApp', 'Microsoft.DesktopAppInstaller', 'Microsoft.SecHealthUI',
    'Microsoft.VCLibs*', 'Microsoft.UI.Xaml*', 'Microsoft.NET.*', 'Microsoft.WindowsAppRuntime*', 'Microsoft.Services.Store*',
    'MSTeams', 'Microsoft.AAD.BrokerPlugin', 'Microsoft.AccountsControl', 'Microsoft.Windows.*', 'MicrosoftWindows.*',
    'Microsoft.LanguageExperiencePack*', 'Microsoft.WebExperience*', 'Microsoft.MicrosoftEdge*', 'windows.*',
    'Microsoft.Win32WebViewHost', 'Microsoft.ECApp', 'Microsoft.LockApp', 'Microsoft.CredDialogHost', 'NcsiUwpApp'
)

# True when one pattern can match a name the other matches (prefixes when they end with *)
function Test-PatternOverlap([string] $A, [string] $B) {
    $pa = $A.TrimEnd('*'); $pb = $B.TrimEnd('*')
    if ($A.EndsWith('*') -and $B.EndsWith('*')) { return $pa.StartsWith($pb, 'OrdinalIgnoreCase') -or $pb.StartsWith($pa, 'OrdinalIgnoreCase') }
    if ($A.EndsWith('*')) { return $pb.StartsWith($pa, 'OrdinalIgnoreCase') }
    if ($B.EndsWith('*')) { return $pa.StartsWith($pb, 'OrdinalIgnoreCase') }
    return [string]::Equals($pa, $pb, 'OrdinalIgnoreCase')
}

$removePackages = @()
if ($on.RemoveAIPackages) { $removePackages += $aiPackages }
if ($on.RemoveConsumerApps) { $removePackages += $consumerPackages }
$extra = [string]$env:LITEDEPLOY_PARAM_ExtraPackages
foreach ($name in @($extra -split ';' | ForEach-Object { $_.Trim() } | Where-Object { $_ })) {
    if ($name -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]{3,}\*?$') {
        throw "Parameter ExtraPackages: '$name' is not a package name (letters, digits, . - _, at least 4 characters, a * at the end only)"
    }
    $hit = @($protectedPackages | Where-Object { Test-PatternOverlap $name $_ })
    if ($hit.Count -gt 0) { throw "Parameter ExtraPackages: '$name' is refused, it can match protected packages ($($hit -join ', '))" }
    $removePackages += $name
}
$removePackages = @($removePackages | Select-Object -Unique)
$removeRecall = [bool]$on.RemoveAIPackages

# ---------------------------------------------------------------------------
#  Registry helpers (Registry:: paths work as SYSTEM for any hive)
# ---------------------------------------------------------------------------
function Get-Value([string] $Key, [string] $Name) {
    $item = Get-ItemProperty -LiteralPath $Key -Name $Name -ErrorAction SilentlyContinue
    if ($null -eq $item) { return $null }
    return $item.$Name
}

function Test-Entry([string] $Root, $Entry) {
    if ($revert -and $Entry.RemoveKey) { return -not (Test-Path -LiteralPath "$Root\$($Entry.RemoveKey)") }
    $v = Get-Value "$Root\$($Entry.Path)" $Entry.Name
    if ($revert) { return ($null -eq $v) }
    return ($null -ne $v -and [string]$v -eq [string]$Entry.Value)
}

function Set-Entry([string] $Root, $Entry) {
    $key = "$Root\$($Entry.Path)"
    if ($revert -and $Entry.RemoveKey) {
        $whole = "$Root\$($Entry.RemoveKey)"
        if (Test-Path -LiteralPath $whole) { Remove-Item -LiteralPath $whole -Recurse -Force }
        return
    }
    if ($revert) {
        if ($null -ne (Get-Value $key $Entry.Name)) { Remove-ItemProperty -LiteralPath $key -Name $Entry.Name -Force }
        return
    }
    if (-not (Test-Path -LiteralPath $key)) { New-Item -Path $key -Force | Out-Null }
    New-ItemProperty -LiteralPath $key -Name $Entry.Name -PropertyType $Entry.Type -Value $Entry.Value -Force | Out-Null
}

function Remove-Stale([string] $Root) {
    foreach ($s in $staleUser) {
        $key = "$Root\$($s.Path)"
        if ($null -ne (Get-Value $key $s.Name)) { Remove-ItemProperty -LiteralPath $key -Name $s.Name -Force }
    }
}

# Hives of the users logged on during the run (local and domain accounts, Entra ID accounts)
function Get-LoadedUserHive {
    Get-ChildItem -LiteralPath 'Registry::HKEY_USERS' |
        Where-Object { $_.PSChildName -match '^S-1-(5-21|12-1)-[\d-]+$' } |
        ForEach-Object { "Registry::HKEY_USERS\$($_.PSChildName)" }
}

# ---------------------------------------------------------------------------
#  App packages and the Recall feature
# ---------------------------------------------------------------------------
function Test-PackageName([string] $Name) {
    foreach ($p in $removePackages) { if ($Name -like $p) { return $true } }
    return $false
}

# Installed (any user) and provisioned packages to remove; frameworks and non-removable packages left out
function Get-PackageToRemove {
    if ($removePackages.Count -eq 0) { return [pscustomobject]@{ Installed = @(); Provisioned = @() } }
    $installed = @(Get-AppxPackage -AllUsers -ErrorAction SilentlyContinue |
        Where-Object { (Test-PackageName $_.Name) -and -not $_.IsFramework -and -not $_.NonRemovable })
    $provisioned = @(Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Where-Object { Test-PackageName $_.DisplayName })
    return [pscustomobject]@{ Installed = $installed; Provisioned = $provisioned }
}

# State of the Recall optional feature; $null when Windows does not have it
function Get-RecallState {
    $f = Get-WindowsOptionalFeature -Online -FeatureName 'Recall' -ErrorAction SilentlyContinue
    if ($null -eq $f) { return $null }
    return [string]$f.State
}

# ---------------------------------------------------------------------------
#  Check
# ---------------------------------------------------------------------------
function Get-Difference {
    $diff = [System.Collections.Generic.List[string]]::new()
    $total = 0
    foreach ($e in $machine) {
        $total++
        if (-not (Test-Entry 'Registry::HKEY_LOCAL_MACHINE' $e)) { $diff.Add("$($e.Name)") }
    }
    foreach ($hive in @(Get-LoadedUserHive)) {
        foreach ($e in $user) {
            $total++
            if (-not (Test-Entry $hive $e)) { $diff.Add("user:$($e.Name)") }
        }
        if (-not $revert) {
            foreach ($s in $staleUser) {
                if ($null -ne (Get-Value "$hive\$($s.Path)" $s.Name)) { $total++; $diff.Add("user:stale $($s.Name)") }
            }
        }
    }
    foreach ($s in $services) {
        $svc = Get-Service -Name $s.Name -ErrorAction SilentlyContinue
        if (-not $svc) { continue }
        $total++
        $ok = if ($revert) { $svc.StartType -ne 'Disabled' } else { $svc.StartType -eq 'Disabled' }
        if (-not $ok) { $diff.Add("service:$($s.Name)") }
    }
    # Packages: Apply only (Revert never reinstalls them)
    if (-not $revert) {
        $pk = Get-PackageToRemove
        $names = @(@($pk.Installed | ForEach-Object { $_.Name }) + @($pk.Provisioned | ForEach-Object { $_.DisplayName }) | Select-Object -Unique)
        # A pattern ending with * can match several packages: the total never goes below the differences
        $total += [Math]::Max($removePackages.Count, $names.Count)
        foreach ($n in $names) { $diff.Add("package:$n") }
        if ($removeRecall) {
            $state = Get-RecallState
            if ($null -ne $state) {
                $total++
                if ($state -notmatch '^Disable') { $diff.Add('feature:Recall') }
            }
        }
    }
    return [pscustomobject]@{ Total = $total; Diff = $diff }
}

function Write-Status($Result, [string] $Done) {
    $label = if ($revert) { 'Tidy11 removed' } else { "Tidy11 $BaselineVersion ($presetKey)" }
    $ok = $Result.Total - $Result.Diff.Count
    $build = [string](Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' -ErrorAction SilentlyContinue).CurrentBuild
    if ($Result.Diff.Count -eq 0) {
        $msg = "${label}: $($Result.Total) settings OK (build $build, $editionId)"
        if ($Done) { $msg = "$Done. $msg" }
        Write-LiteDeployResult 'uptodate' $label $null $msg
        return
    }
    $first = ($Result.Diff | Select-Object -Unique -First 6) -join ', '
    if ($Result.Diff.Count -gt 6) { $first += ', ...' }
    $msg = "$($Result.Diff.Count) of $($Result.Total) settings differ: $first"
    if ($Done) { $msg = "$Done, but $msg" }
    Write-LiteDeployResult 'outdated' "$ok/$($Result.Total)" $label $msg
}

# ---------------------------------------------------------------------------
#  Update
# ---------------------------------------------------------------------------
function Invoke-UserPart([string] $Root) {
    Remove-Stale $Root
    foreach ($e in $user) { Set-Entry $Root $e }
}

function Invoke-DefaultProfile {
    $dat = Join-Path $env:SystemDrive 'Users\Default\NTUSER.DAT'
    if (-not (Test-Path -LiteralPath $dat)) { return 'Default profile not found' }
    $mount = 'HKU\LiteDeployTidy11Default'
    $ErrorActionPreference = 'Continue'
    & reg.exe load $mount $dat 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { return "Default profile not loaded (reg load exit code $LASTEXITCODE)" }
    $ErrorActionPreference = 'Stop'
    $err = $null
    try {
        Invoke-UserPart 'Registry::HKEY_USERS\LiteDeployTidy11Default'
    } catch {
        $err = "Default profile: $($_.Exception.Message)"
    } finally {
        [GC]::Collect()
        [GC]::WaitForPendingFinalizers()
        $ErrorActionPreference = 'Continue'
        for ($i = 0; $i -lt 5; $i++) {
            & reg.exe unload $mount 2>&1 | Out-Null
            if ($LASTEXITCODE -eq 0) { break }
            Start-Sleep -Seconds 1
        }
        if ($LASTEXITCODE -ne 0 -and -not $err) { $err = 'Default profile could not be unloaded' }
        $ErrorActionPreference = 'Stop'
    }
    return $err
}

function Invoke-Baseline {
    $warnings = [System.Collections.Generic.List[string]]::new()
    foreach ($e in $machine) {
        try { Set-Entry 'Registry::HKEY_LOCAL_MACHINE' $e } catch { $warnings.Add("$($e.Name): $($_.Exception.Message)") }
    }
    foreach ($hive in @(Get-LoadedUserHive)) {
        try { Invoke-UserPart $hive } catch { $warnings.Add("user hive: $($_.Exception.Message)") }
    }
    $d = Invoke-DefaultProfile
    if ($d) { $warnings.Add($d) }

    foreach ($s in $services) {
        $svc = Get-Service -Name $s.Name -ErrorAction SilentlyContinue
        if (-not $svc) { continue }
        try {
            if ($revert) {
                if ($svc.StartType -eq 'Disabled') { Set-Service -Name $s.Name -StartupType $s.Revert }
            } else {
                if ($svc.Status -eq 'Running') { Stop-Service -Name $s.Name -Force -ErrorAction SilentlyContinue }
                Set-Service -Name $s.Name -StartupType Disabled
            }
        } catch { $warnings.Add("service $($s.Name): $($_.Exception.Message)") }
    }
    foreach ($p in $taskPaths) {
        foreach ($t in @(Get-ScheduledTask -TaskPath $p -ErrorAction SilentlyContinue)) {
            try {
                if ($revert) { Enable-ScheduledTask -TaskName $t.TaskName -TaskPath $t.TaskPath | Out-Null } else { Disable-ScheduledTask -TaskName $t.TaskName -TaskPath $t.TaskPath | Out-Null }
            } catch { $warnings.Add("task $($t.TaskName): $($_.Exception.Message)") }
        }
    }
    if (-not $revert) {
        $pk = Get-PackageToRemove
        foreach ($p in $pk.Provisioned) {
            try { Remove-AppxProvisionedPackage -Online -PackageName $p.PackageName -ErrorAction Stop | Out-Null }
            catch { $warnings.Add("provisioned $($p.DisplayName): $($_.Exception.Message)") }
        }
        foreach ($p in $pk.Installed) {
            try { Remove-AppxPackage -Package $p.PackageFullName -AllUsers -ErrorAction Stop }
            catch { $warnings.Add("package $($p.Name): $($_.Exception.Message)") }
        }
        if ($removeRecall -and (Get-RecallState) -match '^Enable') {
            try {
                $r = Disable-WindowsOptionalFeature -Online -FeatureName 'Recall' -NoRestart -ErrorAction Stop
                if ($r.RestartNeeded) { $script:restartNeeded = $true }
            } catch { $warnings.Add("Recall feature: $($_.Exception.Message)") }
        }
    }
    return $warnings
}

$script:restartNeeded = $false
try {
    $before = Get-Difference
    if ($Action -eq 'Check' -or $before.Diff.Count -eq 0) {
        Write-Status $before $null
        exit 0
    }

    $warnings = @(Invoke-Baseline)
    $after = Get-Difference
    $done = if ($revert) { 'Baseline removed' } else { 'Baseline applied' }
    if ($warnings.Count -gt 0) { $done += " ($($warnings.Count) warning(s): $(($warnings | Select-Object -First 3) -join '; '))" }
    if ($after.Diff.Count -gt 0) {
        $first = ($after.Diff | Select-Object -Unique -First 6) -join ', '
        Write-LiteDeployResult 'error' "$($after.Total - $after.Diff.Count)/$($after.Total)" $null "$done, but $($after.Diff.Count) setting(s) still differ: $first"
        exit 1
    }
    if ($script:restartNeeded) { $done += '; restart needed' }
    Write-Status $after $done
    if ($script:restartNeeded) { exit 3010 }
    exit 0
} catch {
    Write-LiteDeployResult 'error' $null $null $_.Exception.Message
    exit 1
}
