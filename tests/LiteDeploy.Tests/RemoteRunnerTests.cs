// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    RemoteRunnerTests.cs
// Author:  LiteDeploy contributors
// Date:    2026-11-12
// Purpose: WinRM method: values passed to the script as data, script complete,
//          ASCII and parsed by Windows PowerShell; failure messages; the
//          worker's --output option.
// -----------------------------------------------------------------------------
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LiteDeploy.Tests
{
    [TestClass]
    public class RemoteRunnerTests
    {
        [TestMethod]
        public void Quote_KeepsValuesAsData()
        {
            Assert.AreEqual("'PC-01'", RemoteRunner.Quote("PC-01"));
            Assert.AreEqual("'a''b'", RemoteRunner.Quote("a'b"));
            Assert.AreEqual("'a''b'", RemoteRunner.Quote("a’b"));
            Assert.AreEqual("'$(calc)'", RemoteRunner.Quote("$(calc)"));
            Assert.AreEqual("''", RemoteRunner.Quote(null));
        }

        [TestMethod]
        public void Script_IsCompleteAndAscii()
        {
            String script = RemoteRunner.BuildScript("PC-01", "scan --package \"Mozilla.Firefox|firefox|Firefox\"", true, 20);
            Assert.IsFalse(script.Contains("%COMPUTER%") || script.Contains("%ARGS%") || script.Contains("%ID%") || script.Contains("%TIMEOUT%") || script.Contains("%CRED%"));
            StringAssert.Contains(script, "$computer = 'PC-01'");
            StringAssert.Contains(script, "$workerArgs = 'scan --package \"Mozilla.Firefox|firefox|Firefox\"'");
            StringAssert.Contains(script, "$timeout = 20");
            StringAssert.Contains(script, "if ($true)");
            StringAssert.Contains(script, "Unregister-ScheduledTask");
            Assert.IsTrue(script.All(c => c < 128), "ASCII only");
            Assert.IsTrue(RemoteRunner.BuildScript("PC-01", "info", false, 2).Contains("if ($false)"));
        }

        [TestMethod]
        public void Script_LocalComputerHasNoSession()
        {
            String remote = RemoteRunner.BuildScript("PC-01", "info", false, 2, false);
            String local = RemoteRunner.BuildScript("PC-01", "info", false, 2, true);
            Assert.IsFalse(local.Contains("%LOCAL%") || remote.Contains("%LOCAL%"));
            StringAssert.Contains(remote, "if (-not $false)", "another computer: a WinRM session");
            StringAssert.Contains(local, "if (-not $true)", "this computer: no session");
            StringAssert.Contains(local, "Invoke-Command @on");
            Assert.IsFalse(local.Contains("Invoke-Command -Session"), "every call goes through @on");
        }

        [TestMethod]
        public void IsLocalComputer_NamesOfThisComputer()
        {
            Assert.IsTrue(RemoteRunner.IsLocalComputer("PC-01", "PC-01", "pc-01"));
            Assert.IsTrue(RemoteRunner.IsLocalComputer("pc-01", "PC-01", "pc-01"), "case-insensitive");
            Assert.IsTrue(RemoteRunner.IsLocalComputer("PC-01.example.com", "PC-01", "pc-01"), "with a domain suffix");
            Assert.IsTrue(RemoteRunner.IsLocalComputer(new String('\\', 2) + "PC-01", "PC-01", "pc-01"), "leading backslashes");
            Assert.IsTrue(RemoteRunner.IsLocalComputer("localhost", "PC-01", "pc-01"));
            Assert.IsTrue(RemoteRunner.IsLocalComputer("127.0.0.1", "PC-01", "pc-01"));
            Assert.IsTrue(RemoteRunner.IsLocalComputer("::1", "PC-01", "pc-01"));
            Assert.IsTrue(RemoteRunner.IsLocalComputer(".", "PC-01", "pc-01"));
            Assert.IsFalse(RemoteRunner.IsLocalComputer("PC-02", "PC-01", "pc-01"));
            Assert.IsFalse(RemoteRunner.IsLocalComputer("PC-011", "PC-01", "pc-01"), "a longer name is another computer");
            Assert.IsFalse(RemoteRunner.IsLocalComputer("192.0.2.10", "PC-01", "pc-01"), "not a loopback address");
            Assert.IsFalse(RemoteRunner.IsLocalComputer("", "PC-01", "pc-01"));
            Assert.IsFalse(RemoteRunner.IsLocalComputer(null, "PC-01", "pc-01"));
        }

        [TestMethod]
        public void Script_ParsesInWindowsPowerShell()
        {
            String exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            if (!File.Exists(exe)) Assert.Inconclusive("Windows PowerShell not available");
            String file = Path.Combine(Path.GetTempPath(), "LiteDeploy-remote-" + Guid.NewGuid().ToString("N") + ".ps1");
            // The elevated part as the relay fills it, and the relay itself
            String elevated = AsRelayFillsIt(RemoteRunner.BuildElevatedScript("PC-01", "info", 2, @"C:\Tools\LiteDeploy\LiteDeploy.Worker.exe"));
            File.WriteAllText(file, RemoteRunner.BuildScript("PC-01", "info", true, 2) + "\n" + RemoteRunner.BuildScript("PC-01", "info", false, 2, true)
                + "\n" + elevated + "\n" + RemoteRunner.RelayScript, Encoding.ASCII);
            try
            {
                String command = "$e = $null; [void][System.Management.Automation.Language.Parser]::ParseFile('" + file + "', [ref]$null, [ref]$e); $e | ForEach-Object { $_.ToString() }; exit @($e).Count";
                ProcessStartInfo psi = new ProcessStartInfo(exe, "-NoProfile -NonInteractive -Command \"" + command.Replace("\"", "\\\"") + "\"")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi))
                {
                    String output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(60000);
                    Assert.AreEqual(0, p.ExitCode, output);
                }
            }
            finally { File.Delete(file); }
        }

        static String AsRelayFillsIt(String script)
        {
            return script.Replace("%OUTFILE%", @"'C:\Temp\a.out'").Replace("%ERRFILE%", @"'C:\Temp\a.err'").Replace("%PARENT%", "1234");
        }

        [TestMethod]
        public void ElevatedScript_CopiesTheWorkerAndLeavesTheRelayValues()
        {
            String script = RemoteRunner.BuildElevatedScript("PC-01", "scan --package \"A|b|C\"", 20, @"C:\Tools\Lite'Deploy\LiteDeploy.Worker.exe");
            StringAssert.Contains(script, @"$workerSource = 'C:\Tools\Lite''Deploy\LiteDeploy.Worker.exe'", "the source path is data");
            StringAssert.Contains(script, "Copy-Item -LiteralPath $workerSource");
            StringAssert.Contains(script, "if (-not $true)", "this computer: no WinRM session");
            StringAssert.Contains(script, "if ($false)", "no credential read");
            foreach (String token in new[] { "%OUTFILE%", "%ERRFILE%", "%PARENT%" })
                StringAssert.Contains(script, token, "filled by the relay");
            foreach (String token in new[] { "%PRELUDE%", "%WORKER%", "%COMPUTER%", "%ARGS%", "%ID%", "%TIMEOUT%", "%CRED%", "%LOCAL%" })
                Assert.IsFalse(script.Contains(token), token);
            Assert.IsTrue(script.All(c => c < 128), "ASCII only");
            Assert.IsTrue(RemoteRunner.RelayScript.All(c => c < 128), "ASCII only");
            StringAssert.Contains(RemoteRunner.RelayScript, "-Verb RunAs");
        }

        [TestMethod]
        public void Script_NotElevated_HasNoRelayValues()
        {
            foreach (String script in new[] { RemoteRunner.BuildScript("PC-01", "info", true, 2), RemoteRunner.BuildScript("PC-01", "info", false, 2, true) })
            {
                foreach (String token in new[] { "%PRELUDE%", "%PARENT%", "%OUTFILE%", "%ERRFILE%", "%WORKER%" })
                    Assert.IsFalse(script.Contains(token), token);
                Assert.IsFalse(script.Contains("SetOut"), "the output stays on the console");
            }
        }

        [TestMethod]
        public void Failure_ElevationRefused_SaysSo()
        {
            String text = RemoteRunner.DescribeFailure(RemoteRunner.WinRm, RemoteRunner.ElevationRefused, "UAC: The operation was canceled by the user.\n");
            StringAssert.Contains(text, "UAC: The operation was canceled by the user.");
            StringAssert.Contains(text, "run LiteDeploy as administrator");
        }

        [TestMethod]
        public void Relay_RunsTheScriptElevatedAndRelaysItsOutput()
        {
            String exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            if (!File.Exists(exe)) Assert.Inconclusive("Windows PowerShell not available");
            // Already elevated: "RunAs" shows no prompt. Never a UAC prompt on a developer's computer.
            if (!RemoteRunner.IsElevated()) Assert.Inconclusive("Needs an elevated test run");
            String inner = "$w = New-Object System.IO.StreamWriter((New-Object System.IO.FileStream(%OUTFILE%, 'Append', 'Write', 'ReadWrite, Delete')))\n"
                + "$w.WriteLine('type=test'); $w.WriteLine('value=' + (%PARENT% -gt 0)); $w.Close()\n"
                + "[System.IO.File]::AppendAllText(%ERRFILE%, 'on stderr')\n"
                + "exit 7\n";
            ProcessStartInfo psi = new ProcessStartInfo(exe, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand "
                + Convert.ToBase64String(Encoding.Unicode.GetBytes(RemoteRunner.RelayScript)))
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (Process p = Process.Start(psi))
            {
                p.StandardInput.WriteLine(Convert.ToBase64String(new UTF8Encoding(false).GetBytes(inner)));
                p.StandardInput.Close();
                var error = p.StandardError.ReadToEndAsync();
                String output = p.StandardOutput.ReadToEnd();
                Assert.IsTrue(p.WaitForExit(120000), "relay ended");
                Assert.AreEqual(7, p.ExitCode, output + error.Result);
                StringAssert.Contains(output, "type=test");
                StringAssert.Contains(output, "value=True", "the relay gives its process id");
                StringAssert.Contains(error.Result, "on stderr");
            }
        }

        [TestMethod]
        public void Failure_PsExecFileNotFound_SuggestsWinRm()
        {
            String text = RemoteRunner.DescribeFailure(RemoteRunner.PsExec, 2, "PsExec v2.43\nConnecting to PC-01...\nThe system cannot find the file specified.\n");
            StringAssert.Contains(text, "PsExec");
            StringAssert.Contains(text, "The system cannot find the file specified.");
            StringAssert.Contains(text, "WinRM");
            String winrm = RemoteRunner.DescribeFailure(RemoteRunner.WinRm, 1001, "WinRM: Connecting to remote server PC-01 failed\n");
            StringAssert.Contains(winrm, "WinRM: Connecting to remote server PC-01 failed");
            Assert.IsNotNull(RemoteRunner.OemEncoding());
        }

        [TestMethod]
        public void Worker_OutputOption_IsRemovedAndWritten()
        {
            String file = Path.Combine(Path.GetTempPath(), "LiteDeploy-out-" + Guid.NewGuid().ToString("N") + ".txt");
            String error;
            String[] rest = Worker.Program.TakeOutputOption(new[] { "scan", "--output", file, "--package", "A|b|C" }, out error);
            Assert.IsNull(error);
            CollectionAssert.AreEqual(new[] { "scan", "--package", "A|b|C" }, rest);
            Assert.IsTrue(File.Exists(file));
            Worker.Program.TakeOutputOption(new[] { "info", "--output" }, out error);
            Assert.IsNotNull(error);
        }
    }
}
