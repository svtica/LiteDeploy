# LiteDeploy-Module
# Label: Windows Update
# Processes:
# Timeout: 90
# Parameter: ExcludeKB default= KB numbers never installed, separated by ; e.g. KB5001234;KB5005678
# Parameter: Drivers default=no values=no|yes yes: also the driver and firmware updates
# Parameter: FeatureUpgrades default=no values=no|yes yes: also the upgrades to a new version of Windows
# Parameter: Optional default=no values=no|yes yes: also the optional updates and the previews
# Parameter: Definitions default=no values=no|yes yes: also the Microsoft Defender definitions (released several times a day: every computer is then often outdated)
# Parameter: MaxMinutes default=60 Minutes after which no new update is started, 5 to 60 (an update already started goes on)
<#
.SYNOPSIS
    LiteDeploy update module: finds and installs the updates that Windows
    Update offers to the computer. Never restarts it.

.DESCRIPTION
    Uses the Windows Update Agent of the computer (COM API,
    Microsoft.Update.Session) with its default server: the source and the rules
    set on the computer by group policy, Intune or WSUS decide what is offered
    (approvals, deferrals, target version). No policy, service or setting is
    changed.

    Check: searches the updates that are neither installed nor hidden; nothing
    is downloaded or installed. "installed" is the build of Windows,
    "available" the KB numbers waiting. outdated: at least one update to
    install; uptodate: none, or only updates that wait for a restart. The
    message names the updates, says how many were left out by the parameters
    and whether a restart is pending.

    Left out: the KB numbers of ExcludeKB, and unless their parameter says yes
    the drivers, the upgrades to a new version of Windows, the optional updates
    (previews included) and the Defender definitions. An update that may ask
    the user a question is always left out: nobody would see it.

    Update: searches again, then for each update, one at a time: accepts its
    licence, downloads it if needed and installs it silently. A failed update
    does not stop the next ones. It stops before the next update when MaxMinutes
    is over, or when Windows needs a restart before it installs anything else;
    the message says what remains. Exit code 3010: installed, restart needed
    (LiteDeploy shows it; the computer is never restarted by this module).

    Time limit of the module: 90 minutes (header line "# Timeout:").

.PARAMETER Action
    Check or Update.

.EXAMPLE
    powershell.exe -NoProfile -File WindowsUpdate.ps1 -Action Check
    Reports the updates that wait on this computer (run as SYSTEM by
    LiteDeploy.Worker.exe, with the LITEDEPLOY_PARAM_ variables set).
#>
param(
    [ValidateSet('Check', 'Update')]
    [string] $Action = 'Check'
)
$ErrorActionPreference = 'Stop'

# Identifiers of the update classifications (the names are translated, the identifiers are not)
$categoryUpgrades = '3689bdc8-b205-4af4-8d4a-a63924c5e9d5'
$categoryDefinitions = 'e0789628-ce08-4437-be74-2495b842f43b'

function Write-LiteDeployResult([string] $Status, [string] $Installed, [string] $Available, [string] $Message) {
    $fields = @('LDW1', 'type=module', "status=$([uri]::EscapeDataString($Status))")
    if ($Installed) { $fields += "installed=$([uri]::EscapeDataString($Installed))" }
    if ($Available) { $fields += "available=$([uri]::EscapeDataString($Available))" }
    if ($Message)   { $fields += "message=$([uri]::EscapeDataString($Message))" }
    Write-Output ($fields -join "`t")
}

function Get-Param([string] $Name) {
    $value = [Environment]::GetEnvironmentVariable("LITEDEPLOY_PARAM_$Name")
    if ($value) { return $value.Trim() }
    return ''
}

# yes/no parameter (yes, true, 1 / no, false, 0); throws for anything else
function Get-YesNo([string] $Name, [bool] $Default) {
    $value = (Get-Param $Name).ToLowerInvariant()
    if (-not $value) { return $Default }
    if (@('yes', 'true', '1') -contains $value) { return $true }
    if (@('no', 'false', '0') -contains $value) { return $false }
    throw "Parameter $Name must be yes or no: $value"
}

# "KB5001234; 5005678" -> 5001234, 5005678 (numbers only); throws for anything that is not a KB number
function ConvertTo-KBList([string] $Text) {
    $list = @()
    foreach ($part in ([string]$Text) -split '[;,\s]+') {
        if (-not $part) { continue }
        if ($part -notmatch '^(?i:KB)?(\d{5,8})$') { throw "Parameter ExcludeKB: not a KB number: $part" }
        if ($list -notcontains $Matches[1]) { $list += $Matches[1] }
    }
    return $list
}

function ConvertTo-MaxMinutes([string] $Text) {
    if (-not $Text) { return 60 }
    $n = 0
    if (-not [int]::TryParse($Text, [ref]$n) -or $n -lt 5 -or $n -gt 60) { throw "Parameter MaxMinutes must be a number from 5 to 60: $Text" }
    return $n
}

function Get-Settings {
    return [pscustomobject]@{
        ExcludeKB       = @(ConvertTo-KBList (Get-Param 'ExcludeKB'))
        Drivers         = Get-YesNo 'Drivers' $false
        FeatureUpgrades = Get-YesNo 'FeatureUpgrades' $false
        Optional        = Get-YesNo 'Optional' $false
        Definitions     = Get-YesNo 'Definitions' $false
        MaxMinutes      = ConvertTo-MaxMinutes (Get-Param 'MaxMinutes')
    }
}

# The objects of the Windows Update Agent, created here only
function New-AgentObject([string] $Name) {
    return New-Object -ComObject "Microsoft.Update.$Name"
}

# HRESULT in hexadecimal, with the usual reasons in words
function Format-AgentError([int] $Code) {
    $hex = '0x{0:X8}' -f $Code
    $text = switch ($hex) {
        '0x80070422' { 'the Windows Update service is disabled' }
        '0x8024001E' { 'the Windows Update service was stopped' }
        '0x80240016' { 'another installation is in progress, or a restart is needed first' }
        '0x8024402C' { 'the update server name was not resolved (proxy or DNS)' }
        '0x80072EE2' { 'the update server did not answer in time' }
        '0x80072EE7' { 'the update server name was not resolved' }
        '0x80072EFD' { 'the update server cannot be reached' }
        '0x8024500C' { 'a policy of the computer forbids this update source' }
        default { '' }
    }
    if ($text) { return "$hex, $text" }
    return $hex
}

# Text of an exception, with the reason of its HRESULT when it comes from the agent
function Get-ErrorText($ErrorRecord) {
    $e = $ErrorRecord.Exception
    while ($e.InnerException) { $e = $e.InnerException }
    if ($e -is [Runtime.InteropServices.COMException]) { return (Format-AgentError $e.HResult) }
    return $e.Message.Trim()
}

function Get-UpdateKB($Update) {
    return @($Update.KBArticleIDs | ForEach-Object { ([string]$_) -replace '^(?i:KB)', '' } | Where-Object { $_ })
}

function Test-UpdateCategory($Update, [string] $Id) {
    foreach ($c in $Update.Categories) {
        if ([string]$c.CategoryID -eq $Id) { return $true }
    }
    return $false
}

# Why an update is left out: excluded, driver, upgrade, definitions, optional, interactive; '' when it is to install
function Get-SkipReason($Update, $Settings) {
    foreach ($kb in (Get-UpdateKB $Update)) {
        if ($Settings.ExcludeKB -contains $kb) { return 'excluded' }
    }
    # UpdateType 2: driver
    if (-not $Settings.Drivers -and [int]$Update.Type -eq 2) { return 'driver' }
    if (-not $Settings.FeatureUpgrades -and (Test-UpdateCategory $Update $categoryUpgrades)) { return 'upgrade' }
    if (-not $Settings.Definitions -and (Test-UpdateCategory $Update $categoryDefinitions)) { return 'definitions' }
    if (-not $Settings.Optional -and $Update.BrowseOnly) { return 'optional' }
    if ($Update.InstallationBehavior -and $Update.InstallationBehavior.CanRequestUserInput) { return 'interactive' }
    return ''
}

# "KB5001234 (2026-12 Cumulative Update...)": the KB first, a long title cut
function Format-Update($Update) {
    $title = ([string]$Update.Title).Trim()
    $kb = @(Get-UpdateKB $Update)
    foreach ($k in $kb) { $title = ($title -replace "\s*\(KB$k\)", '').Trim() }
    if ($title.Length -gt 70) { $title = $title.Substring(0, 67).TrimEnd() + '...' }
    if ($kb.Count -eq 0) { return $title }
    return "KB$($kb[0]) ($title)"
}

# At most 8 items, then the number of the others
function Join-Items($Items) {
    $all = @($Items)
    $text = (@($all | Select-Object -First 8) -join '; ')
    if ($all.Count -gt 8) { $text += "; and $($all.Count - 8) more" }
    return $text
}

# "Available" column: the KB numbers, or a count: "KB5001234 KB5005678 +2"
function Format-Available($Updates) {
    $all = @($Updates)
    if ($all.Count -eq 0) { return '' }
    $names = @()
    foreach ($u in $all) {
        $kb = @(Get-UpdateKB $u)
        if ($kb.Count -gt 0 -and $names.Count -lt 3) { $names += "KB$($kb[0])" }
    }
    $rest = $all.Count - $names.Count
    if ($rest -gt 0) { $names += "+$rest" }
    return ($names -join ' ')
}

# "left out: 2 drivers, 1 optional"; '' when nothing was
function Format-Skipped($Skipped) {
    $labels = [ordered]@{ excluded = 'excluded by KB number'; driver = 'driver'; upgrade = 'new version of Windows'; definitions = 'Defender definitions'; optional = 'optional or preview'; interactive = 'needs a user' }
    $parts = @()
    foreach ($reason in $labels.Keys) {
        $n = @($Skipped | Where-Object { $_ -eq $reason }).Count
        if ($n -gt 0) { $parts += "$n $($labels[$reason])" }
    }
    if ($parts.Count -eq 0) { return '' }
    return 'Left out: ' + ($parts -join ', ') + '.'
}

# Build of Windows: 26100.4652
function Get-WindowsBuild {
    $v = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    return "$($v.CurrentBuild).$($v.UBR)"
}

function Test-RestartPending {
    return [bool](New-AgentObject 'SystemInfo').RebootRequired
}

# The updates offered to the computer: ToInstall, Waiting (installed, effective after a restart), Skipped (reasons)
function Search-Updates($Session, $Settings) {
    $searcher = $Session.CreateUpdateSearcher()
    try { $result = $searcher.Search('IsInstalled=0 and IsHidden=0') }
    catch { throw "Search failed: $(Get-ErrorText $_)" }
    # OperationResultCode: 2 succeeded, 3 succeeded with errors
    if (@(2, 3) -notcontains [int]$result.ResultCode) { throw "Search failed: result $([int]$result.ResultCode)" }
    $toInstall = @(); $waiting = @(); $skipped = @()
    foreach ($u in $result.Updates) {
        if ($u.RebootRequired) { $waiting += $u; continue }
        $reason = Get-SkipReason $u $Settings
        if ($reason) { $skipped += $reason } else { $toInstall += $u }
    }
    return [pscustomobject]@{ ToInstall = $toInstall; Waiting = $waiting; Skipped = $skipped; Incomplete = ([int]$result.ResultCode -eq 3) }
}

function New-AgentSession {
    $session = New-AgentObject 'Session'
    $session.ClientApplicationID = 'LiteDeploy'
    return $session
}

function Join-Sentences($Sentences) {
    return (@($Sentences | Where-Object { $_ }) -join ' ')
}

# Check: writes the result line, sets the exit code
function Invoke-Check($Settings) {
    $found = Search-Updates (New-AgentSession) $Settings
    $restart = Test-RestartPending
    $n = $found.ToInstall.Count
    $message = Join-Sentences @(
        $(if ($n -gt 0) { "$n update(s) to install: $(Join-Items ($found.ToInstall | ForEach-Object { Format-Update $_ }))." } else { 'No update to install.' })
        $(if ($found.Waiting.Count -gt 0) { "$($found.Waiting.Count) installed, effective after a restart." })
        $(if ($restart) { 'Restart pending.' })
        $(if ($found.Incomplete) { 'The search ended with errors: the list may be incomplete.' })
        (Format-Skipped $found.Skipped)
    )
    $status = if ($n -gt 0) { 'outdated' } else { 'uptodate' }
    Write-LiteDeployResult $status (Get-WindowsBuild) (Format-Available $found.ToInstall) $message
    $script:exitCode = 0
}

# Downloads (if needed) and installs one update; returns Ok, Restart, Error
function Install-OneUpdate($Session, $Update) {
    $r = [pscustomobject]@{ Ok = $false; Restart = $false; Error = '' }
    try {
        if (-not $Update.EulaAccepted) { $Update.AcceptEula() | Out-Null }
        $one = New-AgentObject 'UpdateColl'
        $one.Add($Update) | Out-Null
        if (-not $Update.IsDownloaded) {
            $downloader = $Session.CreateUpdateDownloader()
            $downloader.Updates = $one
            $d = $downloader.Download()
            if (@(2, 3) -notcontains [int]$d.ResultCode -or -not $Update.IsDownloaded) {
                $r.Error = "download failed, $(Format-AgentError $d.HResult)"
                return $r
            }
        }
        $installer = $Session.CreateUpdateInstaller()
        $installer.AllowSourcePrompts = $false
        # Best effort: the updates that may ask a question are already left out
        try { $installer.ForceQuiet = $true } catch { }
        $installer.Updates = $one
        $i = $installer.Install()
        $r.Restart = [bool]$i.RebootRequired
        $r.Ok = (@(2, 3) -contains [int]$i.ResultCode)
        if (-not $r.Ok) { $r.Error = "install failed, $(Format-AgentError $i.GetUpdateResult(0).HResult)" }
    }
    catch { $r.Error = Get-ErrorText $_ }
    return $r
}

# Update: one update at a time; writes the result line, sets the exit code
function Invoke-Update($Settings) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $session = New-AgentSession
    $probe = $session.CreateUpdateInstaller()
    if ($probe.IsBusy) { throw 'Windows Update is already installing on this computer: try again later.' }
    if ($probe.RebootRequiredBeforeInstallation) { throw 'Windows needs a restart before it can install other updates.' }
    $found = Search-Updates $session $Settings

    $installed = @(); $failed = @(); $remaining = @(); $restart = $false; $stop = ''
    foreach ($u in $found.ToInstall) {
        if (-not $stop -and $watch.Elapsed.TotalMinutes -ge $Settings.MaxMinutes) { $stop = "the $($Settings.MaxMinutes) minutes of MaxMinutes are over" }
        if (-not $stop -and ($installed.Count + $failed.Count) -gt 0 -and $session.CreateUpdateInstaller().RebootRequiredBeforeInstallation) { $stop = 'a restart is needed first'; $restart = $true }
        if ($stop) { $remaining += (Format-Update $u); continue }
        $r = Install-OneUpdate $session $u
        if ($r.Restart) { $restart = $true }
        if ($r.Ok) { $installed += (Format-Update $u) } else { $failed += "$(Format-Update $u): $($r.Error)" }
    }
    if (-not $restart) { $restart = Test-RestartPending }

    $message = Join-Sentences @(
        $(if ($failed.Count -gt 0) { "$($failed.Count) failed: $(Join-Items $failed)." })
        $(if ($installed.Count -gt 0) { "$($installed.Count) installed: $(Join-Items $installed)." })
        $(if ($remaining.Count -gt 0) { "$($remaining.Count) not started ($stop): $(Join-Items $remaining)." })
        $(if ($found.ToInstall.Count -eq 0) { 'No update to install.' })
        # Exit code 3010: the worker adds the sentence itself
        $(if ($restart -and $failed.Count -gt 0) { 'Restart required.' })
    )
    $status = if ($failed.Count -gt 0) { 'error' } elseif ($remaining.Count -gt 0) { 'outdated' } else { 'uptodate' }
    Write-LiteDeployResult $status (Get-WindowsBuild) '' $message
    $script:exitCode = if ($failed.Count -gt 0) { 1 } elseif ($restart) { 3010 } else { 0 }
}

# Dot-sourced (tests): the functions only
if ($MyInvocation.InvocationName -eq '.') { return }

$exitCode = 1
try {
    $settings = Get-Settings
    if ($Action -eq 'Check') { Invoke-Check $settings } else { Invoke-Update $settings }
}
catch {
    Write-LiteDeployResult 'error' $null $null (Get-ErrorText $_)
    exit 1
}
exit $exitCode
