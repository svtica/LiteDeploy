// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    QuickCommands.cs
// Author:  LiteDeploy contributors
// Date:    2026-11-18
// Purpose: The quick commands of the computer actions: a fixed table of
//          non-interactive Windows commands (group policy refresh of the
//          computer and of the logged-on users, DNS cache, print spooler and
//          queue, TeamViewer service, remote desktop, sleep and hibernation,
//          Windows Update, Store, clock, domain trust, BitLocker, disk space,
//          restart) and the long commands of the separate Repair Windows menu
//          (DISM, sfc: Repair), run as SYSTEM by the worker
//          ("LiteDeploy.Worker.exe quick <id>"). Only the identifier travels to
//          the computer: no free text is ever run. Compiled into both programs
//          (and the tests).
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace LiteDeploy
{
    /// <summary>One program run by a quick command (in %windir%\System32).</summary>
    internal sealed class QuickCommandStep
    {
        /// <summary>A program of System32: its file name, or a path relative to System32 (WindowsPowerShell\v1.0\powershell.exe).</summary>
        public string FileName;
        public string Arguments;
        /// <summary>
        /// What the console and the confirmation show instead of the file name and arguments, when these are
        /// not readable (a fixed PowerShell script passed as -EncodedCommand). Null: the file name and arguments.
        /// </summary>
        public string Display;

        /// <summary>The step as typed in a console ("gpupdate.exe /force"), or its Display text when it has one.</summary>
        public string Text
        {
            get
            {
                if (!string.IsNullOrEmpty(Display)) return Display;
                return FileName + (string.IsNullOrEmpty(Arguments) ? "" : " " + Arguments);
            }
        }
        /// <summary>A failure of this step does not stop the next ones (net stop of a stopped service).</summary>
        public bool IgnoreFailure;
        /// <summary>A failure of this step does not stop the next ones, but the command fails (DISM, then sfc all the same).</summary>
        public bool ContinueOnFailure;
        /// <summary>Minutes before the step is stopped.</summary>
        public int TimeoutMinutes = QuickCommands.DefaultStepMinutes;
        /// <summary>The program writes UTF-16 when its output is redirected (sfc.exe).</summary>
        public bool UnicodeOutput;
        /// <summary>Exit codes other than 0 that mean success for this step (sc start of a running service: 1056).</summary>
        public int[] AcceptedCodes;

        /// <summary>Whether <paramref name="code"/> is a success for this step: 0 or one of AcceptedCodes.</summary>
        public bool IsSuccess(int code)
        {
            return code == 0 || (AcceptedCodes != null && Array.IndexOf(AcceptedCodes, code) >= 0);
        }
    }

    /// <summary>One quick command: identifier, English label (translated by LiteDeploy), steps.</summary>
    internal sealed class QuickCommand
    {
        public string Id;
        public string Label;
        /// <summary>Asks for a confirmation before it runs (it disturbs the users of the computer).</summary>
        public bool Confirm;
        /// <summary>First of a group in the menu (a separator before it).</summary>
        public bool StartsGroup;
        /// <summary>The logged-on users are told when the command starts and when it ends (long commands of the Repair menu).</summary>
        public bool TellUsers;
        public List<QuickCommandStep> Steps = new List<QuickCommandStep>();

        /// <summary>The longest the command can take on the computer, in minutes.</summary>
        public int TimeoutMinutes { get { return Steps.Sum(s => s.TimeoutMinutes); } }

        /// <summary>The steps as typed in a console ("gpupdate.exe /force"), for the output window.</summary>
        public string CommandText
        {
            get { return string.Join(" & ", Steps.Select(s => s.Text)); }
        }
    }

    internal static class QuickCommands
    {
        /// <summary>Worker command: "quick &lt;id&gt;".</summary>
        public const string WorkerCommand = "quick";

        /// <summary>Message of each line written by a step (type=output, text=...), then one type=quick line per command.</summary>
        public const string TypeOutput = "output";
        public const string TypeResult = "quick";

        /// <summary>Key of the remote desktop switch (fDenyTSConnections: 0 allows the connections, 1 denies them).</summary>
        const string TerminalServerKey = @"""HKLM\SYSTEM\CurrentControlSet\Control\Terminal Server""";

        /// <summary>Windows Firewall rule group "Remote Desktop", by its resource name (the same in every language).</summary>
        const string RemoteDesktopRuleGroup = "group=\"@FirewallAPI.dll,-28752\"";

        /// <summary>sc.exe start: the service is already running (ERROR_SERVICE_ALREADY_RUNNING).</summary>
        public const int ErrorServiceAlreadyRunning = 1056;

        /// <summary>Minutes per step (gpupdate can take a while), unless the step says otherwise.</summary>
        public const int DefaultStepMinutes = 4;

        /// <summary>Delay of the restart, in seconds: the logged-on users are warned and can save their work.</summary>
        public const int RestartDelaySeconds = 300;

        public const string GroupPolicy = "gpupdate";
        public const string GroupPolicyUsers = "gpupdate-users";
        public const string FlushDns = "flushdns";
        public const string RestartSpooler = "restart-spooler";
        public const string ClearPrintQueue = "clear-print-queue";

        /// <summary>Windows PowerShell, by its path relative to System32.</summary>
        const string PowerShell = @"WindowsPowerShell\v1.0\powershell.exe";

        /// <summary>Folder of the print jobs waiting in the spooler (the default spool folder).</summary>
        const string SpoolFolder = @"%SystemRoot%\System32\spool\PRINTERS";

        /// <summary>Seconds the user policy refresh waits for the sessions (below the 4 minutes of a step).</summary>
        public const int UserPolicyTimeoutSeconds = 180;

        /// <summary>
        /// The user policy refresh, run as SYSTEM: gpupdate /target:user /force run as each user that has a desktop
        /// session (owner of explorer.exe), in that session, by a one-time task with an interactive principal (no
        /// password, nothing elevated), as the OracleJava module relaunches programs. All the tasks start, then wait
        /// together; each one is removed. "echo n" answers no if gpupdate asks to log off. ASCII only, single quotes:
        /// passed as -EncodedCommand.
        /// </summary>
        public static readonly string UserPolicyScript = string.Join("\n", new[]
        {
            "$ErrorActionPreference = 'Stop'",
            "$failed = 0",
            "$users = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'explorer.exe' } | ForEach-Object {",
            "    $o = Invoke-CimMethod -InputObject $_ -MethodName GetOwner",
            "    if ($o.User) { if ($o.Domain) { $o.Domain + '\\' + $o.User } else { $o.User } }",
            "} | Sort-Object -Unique)",
            "if ($users.Count -eq 0) { 'No user logged on: no user policy to refresh.'; exit 0 }",
            "$tasks = @()",
            "$n = 0",
            "foreach ($u in $users) {",
            "    $n++",
            "    $name = 'LiteDeploy-UserPolicy-{0}-{1}' -f $PID, $n",
            "    try {",
            "        $action = New-ScheduledTaskAction -Execute (Join-Path $env:SystemRoot 'System32\\cmd.exe') -Argument '/c echo n| gpupdate.exe /target:user /force'",
            "        $principal = New-ScheduledTaskPrincipal -UserId $u -LogonType Interactive -RunLevel Limited",
            "        $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Seconds " + UserPolicyTimeoutSeconds + ")",
            "        Register-ScheduledTask -TaskName $name -Action $action -Principal $principal -Settings $settings -Force | Out-Null",
            "        Start-ScheduledTask -TaskName $name",
            "        $tasks += [pscustomobject]@{ User = $u; Name = $name }",
            "    }",
            "    catch {",
            "        '{0}: not started ({1})' -f $u, $_.Exception.Message",
            "        Unregister-ScheduledTask -TaskName $name -Confirm:$false -ErrorAction SilentlyContinue",
            "        $failed++",
            "    }",
            "}",
            "# 267009: still running; 267011: not started yet",
            "$deadline = (Get-Date).AddSeconds(" + UserPolicyTimeoutSeconds + ")",
            "$pending = @($tasks)",
            "while ($pending.Count -gt 0 -and (Get-Date) -lt $deadline) {",
            "    Start-Sleep -Seconds 2",
            "    $pending = @($pending | Where-Object { (Get-ScheduledTaskInfo -TaskName $_.Name).LastTaskResult -in 267009, 267011 })",
            "}",
            "foreach ($t in $tasks) {",
            "    $r = (Get-ScheduledTaskInfo -TaskName $t.Name -ErrorAction SilentlyContinue).LastTaskResult",
            "    if ($r -eq 0) { '{0}: user policies refreshed' -f $t.User }",
            "    elseif ($r -in 267009, 267011) { '{0}: no answer within {1} seconds' -f $t.User, " + UserPolicyTimeoutSeconds + "; $failed++; Stop-ScheduledTask -TaskName $t.Name -ErrorAction SilentlyContinue }",
            "    else { '{0}: gpupdate exit code {1}' -f $t.User, $r; $failed++ }",
            "    Unregister-ScheduledTask -TaskName $t.Name -Confirm:$false -ErrorAction SilentlyContinue",
            "}",
            "if ($failed -gt 0) { exit 1 }",
            "exit 0"
        });
        public const string StartTeamViewer = "start-teamviewer";
        public const string EnableRemoteDesktop = "enable-rdp";
        public const string DisableRemoteDesktop = "disable-rdp";
        public const string DisableSleep = "disable-sleep";
        public const string Restart = "restart";
        public const string CancelRestart = "cancel-restart";
        public const string WindowsUpdateSearch = "windows-update-search";
        public const string WindowsUpdateReset = "windows-update-reset";
        public const string StoreUpdate = "store-update";
        public const string DefenderSignatures = "defender-signatures";
        public const string SyncTime = "sync-time";
        public const string DomainTrust = "domain-trust";
        public const string BitLockerStatus = "bitlocker-status";
        public const string FreeSpace = "free-space";

        // Repair Windows (separate menu)
        public const string RepairCheck = "repair-check";
        public const string RepairWindows = "repair-windows";
        public const string ComponentCleanup = "component-cleanup";

        /// <summary>DISM: done, a restart is needed.</summary>
        public const int RestartRequired = 3010;
        /// <summary>Seconds the messages of a repair stay on the screen (the users can close them).</summary>
        public const int RepairMessageSeconds = 900;

        /// <summary>The table, in the order of the menu.</summary>
        public static readonly IList<QuickCommand> All = new List<QuickCommand>
        {
            // As SYSTEM, gpupdate /force refreshes the computer policies only: the user policies (mapped drives and
            // printers, for example) of the logged-on users are refreshed by the next command, in their sessions.
            Make(GroupPolicy, "Refresh the computer group policies (gpupdate /force)", false, Step("gpupdate.exe", "/force")),
            Make(GroupPolicyUsers, "Refresh the group policies of the logged-on users (gpupdate /target:user)", false,
                new QuickCommandStep
                {
                    FileName = PowerShell,
                    Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(UserPolicyScript)),
                    Display = "gpupdate.exe /target:user /force (in the session of each logged-on user)"
                }),
            // registerdns: the computer registers its addresses in DNS again (dynamic update). No release / renew:
            // it would cut the connection of the worker.
            Make(FlushDns, "Flush the DNS cache and register the computer in DNS (ipconfig /flushdns, /registerdns)", false,
                Step("ipconfig.exe", "/flushdns"),
                Step("ipconfig.exe", "/registerdns")),
            Group(Make(WindowsUpdateSearch, "Windows Update: search for updates now", false,
                Script(MaintenanceScripts.WindowsUpdateSearch, "Windows Update: search now (Microsoft.Update.AutoUpdate, DetectNow)"))),
            Make(StoreUpdate, "Update the Microsoft Store applications", true,
                Script(MaintenanceScripts.StoreUpdate, "Microsoft Store: update the applications (MDM bridge, UpdateScanMethod)")),
            Make(DefenderSignatures, "Update the Microsoft Defender signatures", false,
                Script(MaintenanceScripts.DefenderSignatures, "Update-MpSignature (only when Defender is the active antivirus)")),
            Make(WindowsUpdateReset, "Reset Windows Update (empty its download folder)", true,
                Script(MaintenanceScripts.WindowsUpdateReset, "Reset SoftwareDistribution (UsoSvc, wuauserv and BITS stopped, then started again)")),
            // w32time does not run all the time on a computer without a domain: started first, and waited for (already
            // running: error, ignored)
            Group(Make(SyncTime, "Synchronize the clock (w32tm /resync)", false,
                new QuickCommandStep { FileName = "net.exe", Arguments = "start w32time", IgnoreFailure = true },
                Step("w32tm.exe", "/resync /rediscover"),
                new QuickCommandStep { FileName = "w32tm.exe", Arguments = "/query /status", IgnoreFailure = true })),
            Make(DomainTrust, "Test the trust relationship with the domain", false,
                Script(MaintenanceScripts.DomainTrust, "Test-ComputerSecureChannel")),
            // -status: state and types of the protectors, never a recovery key
            Make(BitLockerStatus, "BitLocker state of the drives (manage-bde -status)", false, Step("manage-bde.exe", "-status")),
            Make(FreeSpace, "Free disk space (old Windows temporary files, Delivery Optimization cache)", true,
                Script(MaintenanceScripts.FreeSpace, "Delete the files of %windir%\\Temp older than 7 days, empty the Delivery Optimization cache")),
            Group(Make(RestartSpooler, "Restart the print spooler", true,
                new QuickCommandStep { FileName = "net.exe", Arguments = "stop spooler /y", IgnoreFailure = true },
                Step("net.exe", "start spooler"))),
            // A damaged print job can block the queue again after a simple restart: the waiting jobs are deleted
            // while the spooler is stopped. The spooler is started again even if the deletion fails.
            Make(ClearPrintQueue, "Clear the print queue (stop the spooler, delete the waiting jobs, start it)", true,
                new QuickCommandStep { FileName = "net.exe", Arguments = "stop spooler /y", IgnoreFailure = true },
                new QuickCommandStep { FileName = "cmd.exe", Arguments = "/c del /f /q \"" + SpoolFolder + "\\*.*\"", IgnoreFailure = true },
                Step("net.exe", "start spooler")),
            // Name of the service installed by TeamViewer (full client and Host). The startup type is set to
            // automatic first: a disabled service cannot start. 1060: not installed (the step fails and says so);
            // 1056: already running (success).
            Group(Make(StartTeamViewer, "Start the TeamViewer service (automatic startup)", true,
                Step("sc.exe", "config TeamViewer start= auto"),
                new QuickCommandStep { FileName = "sc.exe", Arguments = "start TeamViewer", AcceptedCodes = new[] { ErrorServiceAlreadyRunning } })),
            // Remote desktop: the switch of the Terminal Server key, then the rules of the firewall group (a firewall
            // managed by group policy may keep them closed: the step then fails and says so). Network Level
            // Authentication is left as it is.
            Make(EnableRemoteDesktop, "Allow remote desktop connections (and its firewall rules)", true,
                Step("reg.exe", "add " + TerminalServerKey + " /v fDenyTSConnections /t REG_DWORD /d 0 /f"),
                Step("netsh.exe", "advfirewall firewall set rule " + RemoteDesktopRuleGroup + " new enable=Yes")),
            Make(DisableRemoteDesktop, "Deny remote desktop connections", true,
                Step("reg.exe", "add " + TerminalServerKey + " /v fDenyTSConnections /t REG_DWORD /d 1 /f"),
                new QuickCommandStep { FileName = "netsh.exe", Arguments = "advfirewall firewall set rule " + RemoteDesktopRuleGroup + " new enable=No", IgnoreFailure = true }),
            // Power: no sleep and no hibernation on AC power (the battery settings of laptops are left alone), then
            // hibernation off (no hiberfil.sys, no fast startup). Applied to the active power plan of the computer.
            Group(Make(DisableSleep, "Disable sleep and hibernation (on AC power)", false,
                Step("powercfg.exe", "/change standby-timeout-ac 0"),
                Step("powercfg.exe", "/change hibernate-timeout-ac 0"),
                Step("powercfg.exe", "/hibernate off"))),
            Make(Restart, "Restart the computer in 5 minutes (users are warned)", true,
                Step("shutdown.exe", "/r /t " + RestartDelaySeconds + " /d p:0:0 /c \"" + RestartComment(false) + "\"")),
            Make(CancelRestart, "Cancel a planned restart (shutdown /a)", false, Step("shutdown.exe", "/a"))
        }.AsReadOnly();

        /// <summary>
        /// The separate Repair Windows menu: long commands, never started without a confirmation, announced to the
        /// logged-on users. DISM first (the component store is the source of sfc), then sfc even when DISM failed.
        /// </summary>
        public static readonly IList<QuickCommand> Repair = new List<QuickCommand>
        {
            Tell(Make(RepairCheck, "Check only (DISM /ScanHealth, sfc /verifyonly)", true,
                Dism("/ScanHealth", 60), Sfc("/verifyonly"))),
            Tell(Make(RepairWindows, "Check and repair (DISM /RestoreHealth, sfc /scannow)", true,
                Dism("/RestoreHealth", 90), Sfc("/scannow"))),
            Tell(Make(ComponentCleanup, "Clean up the component store (DISM /StartComponentCleanup)", true,
                Dism("/StartComponentCleanup", 90)))
        }.AsReadOnly();

        static QuickCommandStep Dism(string action, int minutes)
        {
            return new QuickCommandStep { FileName = "Dism.exe", Arguments = "/Online /Cleanup-Image " + action + " /NoRestart",
                TimeoutMinutes = minutes, ContinueOnFailure = true, AcceptedCodes = new[] { RestartRequired } };
        }

        static QuickCommandStep Sfc(string action)
        {
            return new QuickCommandStep { FileName = "sfc.exe", Arguments = action, TimeoutMinutes = 60, ContinueOnFailure = true, UnicodeOutput = true };
        }

        static QuickCommandStep Script(string script, string display)
        {
            return new QuickCommandStep
            {
                FileName = PowerShell,
                Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)),
                Display = display
            };
        }

        static QuickCommand Group(QuickCommand c) { c.StartsGroup = true; return c; }

        static QuickCommand Tell(QuickCommand c) { c.TellUsers = true; return c; }

        public static string UserTitle(bool french) { return french ? "Vérification de Windows" : "Check of Windows"; }

        /// <summary>What the logged-on users read when a repair starts, then when it ends (<paramref name="done"/>).</summary>
        public static string UserText(bool done, bool french)
        {
            if (done)
                return french ? "La vérification de Windows est terminée. Merci de votre patience !"
                    : "The check of Windows is finished. Thank you for your patience!";
            return french ? "Une vérification de Windows est en cours sur votre ordinateur. Vous pouvez continuer à travailler ; il peut être plus lent. Merci de ne pas l'éteindre ni le redémarrer : un message vous dira quand ce sera terminé."
                : "A check of Windows is running on your computer. You can keep working; it may be slower. Please do not turn it off or restart it: a message will tell you when it is finished.";
        }

        /// <summary>
        /// A progress line of DISM or sfc ("[====  12.0%  ]", "Verification 12% complete."): hundreds of them, left out
        /// of the output. The final line of a step has no percentage alone, so it is kept.
        /// </summary>
        public static bool IsProgressLine(string line)
        {
            return line != null && System.Text.RegularExpressions.Regex.IsMatch(line, @"\d\s*%");
        }

        static QuickCommand Make(string id, string label, bool confirm, params QuickCommandStep[] steps)
        {
            return new QuickCommand { Id = id, Label = label, Confirm = confirm, Steps = steps.ToList() };
        }

        static QuickCommandStep Step(string file, string arguments)
        {
            return new QuickCommandStep { FileName = file, Arguments = arguments };
        }

        /// <summary>Comment of the restart, shown to the users by Windows (in the language of the messages).</summary>
        public static string RestartComment(bool french)
        {
            return french ? "Redémarrage demandé par l'administrateur (LiteDeploy)." : "Restart requested by the administrator (LiteDeploy).";
        }

        /// <summary>
        /// The arguments of a step in the language of the messages to the users: the restart gets its comment in French
        /// when <paramref name="french"/>; any other step is unchanged.
        /// </summary>
        public static string LocalizedArguments(QuickCommand command, QuickCommandStep step, bool french)
        {
            if (french && command != null && command.Id == Restart && step.FileName == "shutdown.exe")
                return step.Arguments.Replace("\"" + RestartComment(false) + "\"", "\"" + RestartComment(true) + "\"");
            return step.Arguments;
        }

        /// <summary>Worker arguments with the language of the messages: "quick &lt;id&gt; --message-language fr".</summary>
        public static string WorkerArguments(string id, string messageLanguage)
        {
            string args = WorkerArguments(id);
            return CloseWarning.IsValidLanguage(messageLanguage) ? args + " " + CloseWarning.LanguageOption + " " + messageLanguage : args;
        }

        /// <summary>The command of that identifier (case-insensitive); null when there is none.</summary>
        public static QuickCommand Find(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            return All.Concat(Repair).FirstOrDefault(c => string.Equals(c.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Worker arguments of a quick command: "quick &lt;id&gt;". Unknown identifier: ArgumentException.</summary>
        public static string WorkerArguments(string id)
        {
            QuickCommand c = Find(id);
            if (c == null) throw new ArgumentException("Unknown quick command: " + id, "id");
            return WorkerCommand + " " + c.Id;
        }
    }
}
