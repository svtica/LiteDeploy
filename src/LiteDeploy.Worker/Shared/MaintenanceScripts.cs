// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    MaintenanceScripts.cs
// Author:  LiteDeploy contributors
// Date:    2026-12-29
// Purpose: The fixed Windows PowerShell scripts of the quick commands that no
//          program of System32 does alone: Windows Update (search, reset),
//          Microsoft Store applications, domain trust, Defender signatures,
//          disk space. Constant texts, ASCII only, passed as -EncodedCommand:
//          nothing in them comes from LiteDeploy or from the user. Each one
//          writes what it did and exits 0, or 1 on a failure.
// -----------------------------------------------------------------------------

namespace LiteDeploy
{
    internal static class MaintenanceScripts
    {
        static string Lines(params string[] lines) { return "$ErrorActionPreference = 'Stop'\n$ProgressPreference = 'SilentlyContinue'\n" + string.Join("\n", lines); }

        /// <summary>
        /// The documented automatic update object: a search now, from the source set by policy on the computer (WSUS,
        /// Windows Update for Business, Windows Update). Windows then downloads and installs as its policies say.
        /// </summary>
        public static readonly string WindowsUpdateSearch = Lines(
            "$au = New-Object -ComObject Microsoft.Update.AutoUpdate",
            "$au.DetectNow()",
            "'Search requested. Windows downloads and installs what it finds as its policies say.'",
            "$last = $au.Results",
            "if ($last.LastSearchSuccessDate) { 'Last successful search before this one (UTC): {0:yyyy-MM-dd HH:mm}' -f $last.LastSearchSuccessDate }",
            "if ($last.LastInstallationSuccessDate) { 'Last successful installation (UTC): {0:yyyy-MM-dd HH:mm}' -f $last.LastInstallationSuccessDate }",
            "if ((New-Object -ComObject Microsoft.Update.SystemInfo).RebootRequired) { 'A restart is pending for updates already installed.' }",
            "exit 0");

        /// <summary>
        /// A new, empty Windows Update store (SoftwareDistribution): the downloads and the search data are made again by
        /// Windows; the history shown by Settings restarts from nothing, the installed updates stay. Refused while an
        /// installation runs or a restart is pending. The services that ran are started again whatever happens.
        /// </summary>
        public static readonly string WindowsUpdateReset = Lines(
            "if ((New-Object -ComObject Microsoft.Update.Session).CreateUpdateInstaller().IsBusy) { 'An installation is running: nothing changed.'; exit 1 }",
            "if ((New-Object -ComObject Microsoft.Update.SystemInfo).RebootRequired) { 'A restart is pending for updates already installed: restart the computer first. Nothing changed.'; exit 1 }",
            "$store = Join-Path $env:SystemRoot 'SoftwareDistribution'",
            "$old = $store + '.litedeploy-old'",
            "$running = @(Get-Service -Name UsoSvc, wuauserv, BITS -ErrorAction SilentlyContinue | Where-Object { $_.Status -eq 'Running' } | ForEach-Object { $_.Name })",
            "$code = 0",
            "try {",
            "    if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force }",
            "    foreach ($n in 'UsoSvc', 'wuauserv', 'BITS') { Stop-Service -Name $n -Force -ErrorAction SilentlyContinue }",
            "    $done = $false",
            "    for ($i = 0; $i -lt 10 -and -not $done; $i++) {",
            "        # A trigger can start the service again, or a file stay open a moment",
            "        Stop-Service -Name wuauserv -Force -ErrorAction SilentlyContinue",
            "        try { if (Test-Path -LiteralPath $store) { Rename-Item -LiteralPath $store -NewName (Split-Path $old -Leaf) }; $done = $true }",
            "        catch { $why = $_.Exception.Message; Start-Sleep -Seconds 3 }",
            "    }",
            "    if ($done) { 'Windows Update store reset.' } else { 'Not reset: ' + $why; $code = 1 }",
            "}",
            "catch { 'Not reset: ' + $_.Exception.Message; $code = 1 }",
            "finally {",
            "    foreach ($n in $running) {",
            "        try { Start-Service -Name $n; $n + ': started' } catch { $n + ': not started (' + $_.Exception.Message + ')'; $code = 1 }",
            "    }",
            "}",
            "Remove-Item -LiteralPath $old -Recurse -Force -ErrorAction SilentlyContinue",
            "exit $code");

        /// <summary>
        /// Update of the Microsoft Store applications, by the management interface of Windows (MDM bridge, usable by SYSTEM
        /// only). Windows does the work afterwards, without a result per application.
        /// </summary>
        public static readonly string StoreUpdate = Lines(
            "$policy = Get-ItemProperty -LiteralPath 'HKLM:\\SOFTWARE\\Policies\\Microsoft\\WindowsStore' -ErrorAction SilentlyContinue",
            "if ($policy.AutoDownload -eq 2) { 'Note: a policy turns off the automatic update of the Store applications; it may hold these updates back.' }",
            "try { $m = Get-CimInstance -Namespace 'root\\cimv2\\mdm\\dmmap' -ClassName 'MDM_EnterpriseModernAppManagement_AppManagement01' }",
            "catch { 'Not available on this edition of Windows: ' + $_.Exception.Message; exit 1 }",
            "if (-not $m) { 'Not available on this edition of Windows.'; exit 1 }",
            "$r = Invoke-CimMethod -InputObject $m -MethodName UpdateScanMethod",
            "if ($r.ReturnValue -ne 0) { 'Refused by Windows: ' + $r.ReturnValue; exit 1 }",
            "'Update of the Microsoft Store applications requested. Windows does it in the background; no result per application.'",
            "exit 0");

        /// <summary>The secure channel with the domain: tested, never repaired (a repair needs a domain account).</summary>
        public static readonly string DomainTrust = Lines(
            "$c = Get-CimInstance Win32_ComputerSystem",
            "if (-not $c.PartOfDomain) { 'Not a member of an Active Directory domain: nothing to test.'; exit 0 }",
            "if (Test-ComputerSecureChannel) { 'Trust relationship with the domain: OK.'; exit 0 }",
            "'Trust relationship with the domain: BROKEN, or no domain controller answers.'",
            "exit 1");

        /// <summary>Defender signatures, only where Defender is the active antivirus.</summary>
        public static readonly string DefenderSignatures = Lines(
            "try { $s = Get-MpComputerStatus } catch { 'Microsoft Defender is not available: nothing done.'; exit 0 }",
            "if (-not $s.AntivirusEnabled -or $s.AMRunningMode -ne 'Normal') { 'Microsoft Defender is not the active antivirus ({0}): nothing done.' -f $s.AMRunningMode; exit 0 }",
            "$before = $s.AntivirusSignatureVersion",
            "Update-MpSignature",
            "$after = (Get-MpComputerStatus).AntivirusSignatureVersion",
            "if ($after -eq $before) { 'Signatures already current: ' + $after } else { 'Signatures: {0} -> {1}' -f $before, $after }",
            "exit 0");

        /// <summary>Age, in days, of the temporary files deleted by <see cref="FreeSpace"/>.</summary>
        public const int TemporaryFileDays = 7;

        /// <summary>
        /// Old files directly in %windir%\Temp, and the Delivery Optimization cache. The sub-folders are left alone on
        /// purpose: a user can create one there and turn it into a link while SYSTEM deletes its content.
        /// </summary>
        public static readonly string FreeSpace = Lines(
            "$limit = (Get-Date).AddDays(-" + TemporaryFileDays + ")",
            "$count = 0; $size = 0; $kept = 0",
            "foreach ($f in [System.IO.Directory]::GetFiles((Join-Path $env:SystemRoot 'Temp'))) {",
            "    try {",
            "        $i = New-Object System.IO.FileInfo $f",
            "        if ($i.LastWriteTime -gt $limit -or $i.CreationTime -gt $limit) { continue }",
            "        $n = $i.Length; [System.IO.File]::Delete($f); $count++; $size += $n",
            "    }",
            "    catch { $kept++ }",
            "}",
            "'Windows temporary files deleted: {0} ({1:N0} MB); in use, kept: {2}' -f $count, ($size / 1MB), $kept",
            "if (Get-Command Delete-DeliveryOptimizationCache -ErrorAction SilentlyContinue) {",
            "    try { Delete-DeliveryOptimizationCache -Force; 'Delivery Optimization cache emptied.' }",
            "    catch { 'Delivery Optimization cache not emptied: ' + $_.Exception.Message }",
            "}",
            "$d = New-Object System.IO.DriveInfo $env:SystemDrive",
            "'Free space on {0} {1:N1} GB' -f $env:SystemDrive, ($d.AvailableFreeSpace / 1GB)",
            "exit 0");
    }
}
