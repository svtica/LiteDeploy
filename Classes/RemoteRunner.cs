// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    RemoteRunner.cs
// Author:  LiteDeploy contributors
// Date:    2026-11-12
// Purpose: Starts LiteDeploy.Worker.exe as SYSTEM on a computer, by one of two
//          methods (App > Options):
//          - WinRM (default, the method of an earlier update script): the
//            worker is copied to %windir%\LiteDeploy (ADMIN$, administrators
//            only), a PowerShell session (WinRM) registers a one-time
//            scheduled task as SYSTEM in \LiteDeploy\, starts it, relays the
//            messages the worker writes to %windir%\LiteDeploy\work, then
//            deletes the task and the file. Leftover tasks of a stopped run are
//            deleted at the next run. No password is stored on the computer.
//          - PsExec (-s -c -f): the worker is copied and started by PsExec.
//          Either way the process returned writes the worker messages on its
//          standard output and ends with the worker's exit code.
//          The administrator's own computer (WinRM method): no WinRM session
//          to itself (loopback, refused or not configured on most
//          workstations). The worker is copied to %windir%\LiteDeploy and
//          the same scheduled task is registered by the local PowerShell,
//          which needs an administrator token. LiteDeploy not elevated: a
//          relay PowerShell starts that part elevated (one UAC prompt) and
//          relays its output; a scheduled run never prompts and fails, saying
//          so.
// -----------------------------------------------------------------------------
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using LiteSuite;

namespace LiteDeploy
{
    internal static class RemoteRunner
    {
        public const String WinRm = "WinRM";
        public const String PsExec = "PsExec";

        public static readonly String[] Methods = { WinRm, PsExec };

        /// <summary>Exit code of the relay when the UAC prompt was refused (this computer, LiteDeploy not elevated).</summary>
        public const int ElevationRefused = 1005;

        public static String Method
        {
            get { return UserSettings.Current.RemoteMethod == PsExec ? PsExec : WinRm; }
        }

        /// <summary>Checks what the method needs; null when everything is there.</summary>
        public static String Prerequisite()
        {
            if (!File.Exists(UpdateRunner.WorkerPath)) return UpdateRunner.WorkerFileName + " not found next to LiteDeploy.exe";
            if (Method == PsExec && PsExecLocator.Path == null) return "PsExec not found";
            return null;
        }

        /// <summary>Starts the worker; the caller reads stdout and stderr and disposes the process.</summary>
        public static Process Start(String computer, String workerArguments, StoredCredential credential, int timeoutMinutes, PsExecOptions psExecOptions)
        {
            if (Method == PsExec)
            {
                ProcessStartInfo psi = new ProcessStartInfo(PsExecLocator.Path, PsExecCommandBuilder.BuildArguments(psExecOptions));
                Redirect(psi, OemEncoding());
                return Process.Start(psi);
            }

            bool local = IsLocalComputer(computer);
            if (local && !IsElevated())
            {
                // Nobody to answer a UAC prompt during a scheduled run
                if (NoElevationPrompt)
                    throw new InvalidOperationException(Localization.F("RemoteRunner.LocalNotElevated",
                        "{0} is this computer: run LiteDeploy as administrator to check or update it (WinRM does not connect to its own computer).", computer.Trim()));
                return StartElevatedLocally(computer, workerArguments, timeoutMinutes);
            }
            if (local) CopyWorkerLocally(); else CopyWorker(computer, credential);
            ProcessStartInfo ps = new ProcessStartInfo(PowerShellPath(),
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " +
                Convert.ToBase64String(Encoding.Unicode.GetBytes(BuildScript(computer, workerArguments, credential != null && !local, timeoutMinutes, local))));
            Redirect(ps, Encoding.UTF8);
            ps.RedirectStandardInput = true;
            Process p = Process.Start(ps);
            // The credential goes through stdin, never on a command line (not used on this computer)
            if (credential != null && !local)
            {
                p.StandardInput.WriteLine(credential.UserName);
                p.StandardInput.WriteLine(credential.Password);
            }
            p.StandardInput.Close();
            return p;
        }

        /// <summary>
        /// Set by the threads of a scheduled run: this computer is then never run through a UAC prompt
        /// (nobody to answer it), the run fails and says to start LiteDeploy as administrator.
        /// </summary>
        [ThreadStatic] public static bool NoElevationPrompt;

        /// <summary>
        /// This computer, LiteDeploy not elevated: the relay PowerShell (not elevated, its output read as
        /// usual) receives the script of the elevated part on its standard input, starts it elevated (UAC
        /// prompt) and relays what it writes. The script copies the worker itself.
        /// </summary>
        static Process StartElevatedLocally(String computer, String workerArguments, int timeoutMinutes)
        {
            String inner = BuildElevatedScript(computer, workerArguments, timeoutMinutes, UpdateRunner.WorkerPath);
            ProcessStartInfo ps = new ProcessStartInfo(PowerShellPath(),
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " +
                Convert.ToBase64String(Encoding.Unicode.GetBytes(RelayScript)));
            Redirect(ps, Encoding.UTF8);
            ps.RedirectStandardInput = true;
            Process p = Process.Start(ps);
            // One line of base64 (UTF-8 inside): paths and arguments may hold any character
            p.StandardInput.WriteLine(Convert.ToBase64String(new UTF8Encoding(false).GetBytes(inner)));
            p.StandardInput.Close();
            return p;
        }

        static void Redirect(ProcessStartInfo psi, Encoding errorEncoding)
        {
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            // The worker writes UTF-8; PsExec writes its own messages in the OEM code page
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = errorEncoding;
        }

        /// <summary>Code page of console programs (850 in French): PsExec's messages.</summary>
        public static Encoding OemEncoding()
        {
            try { return Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage); }
            catch (Exception) { return Encoding.Default; }
        }

        static String PowerShellPath()
        {
            String path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            return File.Exists(path) ? path : "powershell.exe";
        }

        /// <summary>Copies the worker to \\computer\ADMIN$\LiteDeploy, unless the same file is already there.</summary>
        static void CopyWorker(String computer, StoredCredential credential)
        {
            String target = Path.Combine(NetworkShare.PathOf(computer, "ADMIN$"), "LiteDeploy", UpdateRunner.WorkerFileName);
            try
            {
                using (NetworkShare admin = NetworkShare.Admin(computer, credential))
                {
                    // The name actually connected (another name of the computer after a credential conflict)
                    target = Path.Combine(admin.Root, "LiteDeploy", UpdateRunner.WorkerFileName);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    if (File.Exists(target) && SameContent(UpdateRunner.WorkerPath, target)) return;
                    File.Copy(UpdateRunner.WorkerPath, target, true);
                }
            }
            catch (Exception ex)
            {
                throw new IOException(Localization.F("RemoteRunner.CopyFailed", "Could not copy the worker to {0}: {1}", target, ex.Message), ex);
            }
        }

        /// <summary>
        /// Whether <paramref name="computer"/> names this computer: its NetBIOS name, its name followed by a
        /// domain suffix, its DNS host name, localhost, "." or a loopback address. Unit-tested.
        /// </summary>
        public static bool IsLocalComputer(String computer)
        {
            return IsLocalComputer(computer, Environment.MachineName, SafeHostName());
        }

        internal static bool IsLocalComputer(String computer, String machineName, String dnsHostName)
        {
            String c = (computer ?? "").Trim().TrimStart('\\');
            if (c == ".") return true;
            c = c.TrimEnd('.');
            if (c.Length == 0) return false;
            if (c.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
            IPAddress ip;
            if (IPAddress.TryParse(c, out ip)) return IPAddress.IsLoopback(ip);
            if (!String.IsNullOrEmpty(machineName)
                && (c.Equals(machineName, StringComparison.OrdinalIgnoreCase) || c.StartsWith(machineName + ".", StringComparison.OrdinalIgnoreCase)))
                return true;
            return !String.IsNullOrEmpty(dnsHostName) && c.Equals(dnsHostName.TrimEnd('.'), StringComparison.OrdinalIgnoreCase);
        }

        static String SafeHostName()
        {
            try { return Dns.GetHostName(); } catch (Exception) { return null; }
        }

        /// <summary>LiteDeploy runs with the administrator token (needed to register the SYSTEM task on this computer).</summary>
        internal static bool IsElevated()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch (Exception) { return false; }
        }

        /// <summary>Copies the worker to %windir%\LiteDeploy of this computer (no ADMIN$ loopback), unless the same file is already there.</summary>
        static void CopyWorkerLocally()
        {
            String target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "LiteDeploy", UpdateRunner.WorkerFileName);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                if (File.Exists(target) && SameContent(UpdateRunner.WorkerPath, target)) return;
                File.Copy(UpdateRunner.WorkerPath, target, true);
            }
            catch (Exception ex)
            {
                throw new IOException(Localization.F("RemoteRunner.CopyFailed", "Could not copy the worker to {0}: {1}", target, ex.Message), ex);
            }
        }

        static bool SameContent(String a, String b)
        {
            if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
            using (SHA256 sha = SHA256.Create())
            using (FileStream fa = File.OpenRead(a))
            using (FileStream fb = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return sha.ComputeHash(fa).SequenceEqual(sha.ComputeHash(fb));
        }

        /// <summary>A PowerShell single-quoted literal: the value is data, never code.</summary>
        public static String Quote(String value)
        {
            return "'" + (value ?? "").Replace("'", "''").Replace("\u2018", "''").Replace("\u2019", "''") + "'";
        }

        /// <summary>The script run by the local PowerShell (Windows PowerShell 5.1).</summary>
        public static String BuildScript(String computer, String workerArguments, bool readCredential, int timeoutMinutes)
        {
            return BuildScript(computer, workerArguments, readCredential, timeoutMinutes, false);
        }

        /// <summary>The script; <paramref name="local"/>: this computer, the same steps without a WinRM session.</summary>
        public static String BuildScript(String computer, String workerArguments, bool readCredential, int timeoutMinutes, bool local)
        {
            return Fill(Script.Replace("%PRELUDE%", "").Replace("%PARENT%", "0"), computer, workerArguments, readCredential, timeoutMinutes, local);
        }

        /// <summary>
        /// The script of the elevated part (this computer, LiteDeploy not elevated): the local script, which
        /// first copies <paramref name="workerSource"/> and writes its output to files. %OUTFILE%, %ERRFILE%
        /// and %PARENT% are left for the relay script, which knows them.
        /// </summary>
        public static String BuildElevatedScript(String computer, String workerArguments, int timeoutMinutes, String workerSource)
        {
            return Fill(Script.Replace("%PRELUDE%", ElevatedPrelude.Replace("%WORKER%", Quote(workerSource))), computer, workerArguments, false, timeoutMinutes, true);
        }

        static String Fill(String script, String computer, String workerArguments, bool readCredential, int timeoutMinutes, bool local)
        {
            String id = Guid.NewGuid().ToString("N").Substring(0, 12);
            return script
                .Replace("%COMPUTER%", Quote(computer.Trim()))
                .Replace("%ARGS%", Quote(workerArguments))
                .Replace("%ID%", Quote(id))
                .Replace("%TIMEOUT%", Math.Max(1, timeoutMinutes).ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Replace("%CRED%", readCredential ? "$true" : "$false")
                .Replace("%LOCAL%", local ? "$true" : "$false");
        }

        // ASCII only. Exit codes: the worker's, or 1001 connection, 1002 start, 1003 timeout.
        const String Script = @"
$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)
[Console]::OutputEncoding = $utf8
$computer = %COMPUTER%; $workerArgs = %ARGS%; $id = %ID%; $timeout = %TIMEOUT%
function Fail($code, $text) { [Console]::Error.WriteLine($text); exit $code }
%PRELUDE%
$cred = $null
if (%CRED%) {
    $u = [Console]::In.ReadLine(); $p = [Console]::In.ReadLine()
    $cred = New-Object System.Management.Automation.PSCredential($u, (ConvertTo-SecureString $p -AsPlainText -Force))
    $p = $null
}
# This computer: the same steps, run by this PowerShell (no WinRM session to itself)
$s = $null; $on = @{}
if (-not %LOCAL%) {
    $opt = New-PSSessionOption -OpenTimeout 15000 -OperationTimeout 120000
    try {
        if ($cred) { $s = New-PSSession -ComputerName $computer -Credential $cred -SessionOption $opt }
        else { $s = New-PSSession -ComputerName $computer -SessionOption $opt }
    } catch { Fail 1001 ('WinRM: ' + $_.Exception.Message) }
    $on = @{ Session = $s }
}
try {
    try {
        Invoke-Command @on -ArgumentList $id, $workerArgs -ScriptBlock {
            param($id, $a)
            $ErrorActionPreference = 'Stop'
            $dir = Join-Path $env:windir 'LiteDeploy'
            $exe = Join-Path $dir 'LiteDeploy.Worker.exe'
            $work = Join-Path $dir 'work'
            # Tasks left by a stopped run
            Get-ScheduledTask -TaskPath '\LiteDeploy\' -ErrorAction SilentlyContinue |
                Where-Object { $_.TaskName -like 'Worker-*' -and $_.State -ne 'Running' } |
                ForEach-Object {
                    Unregister-ScheduledTask -TaskName $_.TaskName -TaskPath '\LiteDeploy\' -Confirm:$false -ErrorAction SilentlyContinue
                    Remove-Item -LiteralPath (Join-Path $work ('run-' + $_.TaskName.Substring(7) + '.out')) -Force -ErrorAction SilentlyContinue
                }
            if (-not (Test-Path -LiteralPath $exe)) { throw ""$exe is missing right after the copy: an antivirus probably removed it."" }
            New-Item -ItemType Directory -Force -Path $work | Out-Null
            $out = Join-Path $work ""run-$id.out""
            $action = New-ScheduledTaskAction -Execute $exe -Argument ($a + ' --output ""' + $out + '""') -WorkingDirectory $dir
            $principal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
            $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Hours 4)
            Register-ScheduledTask -TaskName ""Worker-$id"" -TaskPath '\LiteDeploy\' -Action $action -Principal $principal -Settings $settings -Force | Out-Null
            Start-ScheduledTask -TaskName ""Worker-$id"" -TaskPath '\LiteDeploy\'
        }
    } catch { Fail 1002 ($computer + ': ' + $_.Exception.Message) }

    $offset = 0; $deadline = (Get-Date).AddMinutes($timeout); $started = Get-Date
    while ($true) {
        Start-Sleep -Seconds 2
        $r = Invoke-Command @on -ArgumentList $id, $offset -ScriptBlock {
            param($id, $offset)
            $out = Join-Path $env:windir ""LiteDeploy\work\run-$id.out""
            $bytes = New-Object byte[] 0
            if (Test-Path -LiteralPath $out) {
                $fs = [System.IO.File]::Open($out, 'Open', 'Read', 'ReadWrite, Delete')
                try {
                    if ($fs.Length -gt $offset) {
                        [void]$fs.Seek($offset, 'Begin')
                        $bytes = New-Object byte[] ($fs.Length - $offset)
                        $n = $fs.Read($bytes, 0, $bytes.Length)
                        if ($n -lt $bytes.Length) { [Array]::Resize([ref]$bytes, $n) }
                    }
                } finally { $fs.Dispose() }
            }
            # Whole lines only: a line being written is read at the next pass
            $last = [Array]::LastIndexOf($bytes, [byte]10)
            $text = ''
            if ($last -ge 0) { $text = [System.Text.Encoding]::UTF8.GetString($bytes, 0, $last + 1); $offset += $last + 1 }
            $info = Get-ScheduledTaskInfo -TaskName ""Worker-$id"" -TaskPath '\LiteDeploy\'
            $task = Get-ScheduledTask -TaskName ""Worker-$id"" -TaskPath '\LiteDeploy\'
            $done = ($task.State -ne 'Running' -and $task.State -ne 'Queued' -and $info.LastRunTime.Year -gt 2000)
            New-Object psobject -Property @{ Text = $text; Offset = $offset; Done = $done; Result = $info.LastTaskResult }
        }
        if ($r.Text) { [Console]::Out.Write($r.Text); [Console]::Out.Flush() }
        $offset = $r.Offset
        if ($r.Done) { $code = [int]$r.Result; break }
        if ((Get-Date) -gt $deadline) { $code = 1003; break }
        # Elevated part: LiteDeploy stopped the relay (Esc), the task is stopped below
        if (%PARENT% -gt 0 -and -not (Get-Process -Id %PARENT% -ErrorAction SilentlyContinue)) { $code = 1004; break }
        # Never started (task refused by a policy, for example)
        if (((Get-Date) - $started).TotalMinutes -gt 2 -and $offset -eq 0 -and $r.Result -eq 267011) { $code = 1002; [Console]::Error.WriteLine('The scheduled task did not start.'); break }
    }
} finally {
    if ($s -or %LOCAL%) {
        Invoke-Command @on -ArgumentList $id -ErrorAction SilentlyContinue -ScriptBlock {
            param($id)
            Stop-ScheduledTask -TaskName ""Worker-$id"" -TaskPath '\LiteDeploy\' -ErrorAction SilentlyContinue
            Unregister-ScheduledTask -TaskName ""Worker-$id"" -TaskPath '\LiteDeploy\' -Confirm:$false -ErrorAction SilentlyContinue
            Remove-Item -LiteralPath (Join-Path $env:windir ""LiteDeploy\work\run-$id.out"") -Force -ErrorAction SilentlyContinue
        }
        if ($s) { Remove-PSSession $s -ErrorAction SilentlyContinue }
    }
}
if ($code -eq 1003) { [Console]::Error.WriteLine('Timed out') }
exit $code
";

        // ASCII only. Start of the elevated part: its output goes to the files the relay reads (no console
        // can be redirected across a UAC prompt), then the worker is copied (needs the administrator token).
        const String ElevatedPrelude = @"
$outWriter = New-Object System.IO.StreamWriter((New-Object System.IO.FileStream(%OUTFILE%, 'Append', 'Write', 'ReadWrite, Delete')), $utf8)
$outWriter.AutoFlush = $true; [Console]::SetOut($outWriter)
$errWriter = New-Object System.IO.StreamWriter((New-Object System.IO.FileStream(%ERRFILE%, 'Append', 'Write', 'ReadWrite, Delete')), $utf8)
$errWriter.AutoFlush = $true; [Console]::SetError($errWriter)
trap { [Console]::Error.WriteLine($_.Exception.Message); exit 1002 }
$workerSource = %WORKER%
$workerTarget = Join-Path $env:windir 'LiteDeploy\LiteDeploy.Worker.exe'
try {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $workerTarget) | Out-Null
    if (-not (Test-Path -LiteralPath $workerTarget) -or (Get-FileHash -LiteralPath $workerSource).Hash -ne (Get-FileHash -LiteralPath $workerTarget).Hash) {
        Copy-Item -LiteralPath $workerSource -Destination $workerTarget -Force
    }
} catch { Fail 1002 ('Could not copy the worker to ' + $workerTarget + ': ' + $_.Exception.Message) }
";

        // ASCII only. Relay (not elevated): reads the script of the elevated part (base64 of UTF-8, one line
        // on stdin), writes it to a temporary file and starts an elevated PowerShell that runs it only if its
        // SHA256 is the one on its command line (the file is in a folder the user can write: a change
        // between the write and the start is refused). Relays the output, ends with the same exit code.
        // 1005: the UAC prompt was refused, or the elevated PowerShell could not start.
        // 1006: the script file was changed before the elevated PowerShell read it.
        internal const String RelayScript = @"
$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)
[Console]::OutputEncoding = $utf8
$bytes = [Convert]::FromBase64String([Console]::In.ReadLine())
$base = Join-Path ([System.IO.Path]::GetTempPath()) ('LiteDeploy-' + [Guid]::NewGuid().ToString('N'))
$outFile = $base + '.out'; $errFile = $base + '.err'; $scriptFile = $base + '.txt'
function Q($v) { ""'"" + $v.Replace(""'"", ""''"") + ""'"" }
$inner = $utf8.GetString($bytes).Replace('%OUTFILE%', (Q $outFile)).Replace('%ERRFILE%', (Q $errFile)).Replace('%PARENT%', [string]$PID)
$bytes = $utf8.GetBytes($inner)
$sha = [System.Security.Cryptography.SHA256]::Create()
$hash = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '')
[System.IO.File]::WriteAllBytes($scriptFile, $bytes)
[System.IO.File]::WriteAllBytes($outFile, (New-Object byte[] 0))
[System.IO.File]::WriteAllBytes($errFile, (New-Object byte[] 0))
$boot = ""`$b = [System.IO.File]::ReadAllBytes($(Q $scriptFile)); `$h = [BitConverter]::ToString([System.Security.Cryptography.SHA256]::Create().ComputeHash(`$b)).Replace('-', ''); if (`$h -ne '$hash') { exit 1006 }; Invoke-Expression ([System.Text.Encoding]::UTF8.GetString(`$b))""
$encoded = [Convert]::ToBase64String([System.Text.Encoding]::Unicode.GetBytes($boot))
$exe = Join-Path $env:windir 'System32\WindowsPowerShell\v1.0\powershell.exe'
$state = @{ Offset = 0 }
function Relay($all) {
    $fs = [System.IO.File]::Open($outFile, 'Open', 'Read', 'ReadWrite, Delete')
    try {
        if ($fs.Length -le $state.Offset) { return }
        [void]$fs.Seek($state.Offset, 'Begin')
        $chunk = New-Object byte[] ($fs.Length - $state.Offset)
        $n = $fs.Read($chunk, 0, $chunk.Length)
    } finally { $fs.Dispose() }
    # Whole lines only, until the end
    $last = $n - 1
    if (-not $all) { $last = [Array]::LastIndexOf($chunk, [byte]10, $n - 1) }
    if ($last -lt 0) { return }
    [Console]::Out.Write($utf8.GetString($chunk, 0, $last + 1)); [Console]::Out.Flush()
    $state.Offset += $last + 1
}
try {
    try {
        $p = Start-Process -FilePath $exe -ArgumentList ('-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand ' + $encoded) -Verb RunAs -WindowStyle Hidden -PassThru
    } catch { [Console]::Error.WriteLine('UAC: ' + $_.Exception.Message); exit 1005 }
    # The handle is kept now: without it the exit code is lost once the process has ended
    $null = $p.Handle
    while (-not $p.HasExited) { Start-Sleep -Milliseconds 500; Relay $false }
    $p.WaitForExit()
    Relay $true
    $err = [System.IO.File]::ReadAllText($errFile, $utf8)
    if ($err) { [Console]::Error.Write($err) }
    $code = $p.ExitCode
} finally {
    Remove-Item -LiteralPath $scriptFile, $outFile, $errFile -Force -ErrorAction SilentlyContinue
}
exit $code
";

        /// <summary>Readable failure when the worker sent no message.</summary>
        public static String DescribeFailure(String method, int exitCode, String text)
        {
            String last = (text ?? "").Split('\n')
                .Select(l => l.Trim())
                .Where(l => l.Length > 0 && !PsExecCommandLine.IsStatusLine(l) && !l.StartsWith("PsExec v", StringComparison.OrdinalIgnoreCase)
                            && l.IndexOf("Sysinternals", StringComparison.OrdinalIgnoreCase) < 0 && !l.StartsWith("Copyright", StringComparison.OrdinalIgnoreCase)
                            && !l.StartsWith("+ ", StringComparison.Ordinal) && !l.StartsWith("At line:", StringComparison.OrdinalIgnoreCase))
                .LastOrDefault();
            String hint = null;
            if (method == WinRm && exitCode == ElevationRefused)
                hint = Localization.T("RemoteRunner.ElevationRefused", "This computer needs the administrator prompt (UAC) to be accepted; or run LiteDeploy as administrator.");
            else if (method == PsExec && exitCode == 2)
                hint = Localization.T("RemoteRunner.PsExecFileNotFound", "PsExec copied the worker but Windows could not start it (an antivirus often removes an executable dropped in ADMIN$). Try the WinRM method (App > Options).");
            return method + " " + Localization.T("RemoteRunner.ExitCode", "exit code") + " " + exitCode + (last != null ? ": " + last : "") + (hint != null ? " " + hint : "");
        }
    }
}
