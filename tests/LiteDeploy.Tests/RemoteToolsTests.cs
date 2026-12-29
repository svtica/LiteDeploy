// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    RemoteToolsTests.cs
// Author:  LiteDeploy contributors
// Date:    2026-11-18
// Purpose: Remote tools of the computer actions: TeamViewer ID read by the
//          worker (registry value to text), quick commands (fixed table,
//          worker arguments, output), command prompt (PsExec and WinRM
//          arguments, password never in clear text), Royal TS export (CSV
//          quoting, RoyalJSON), targets of an action (checked, else
//          selected) and the TeamViewer ID kept in updates.xml.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Serialization;
using LiteDeploy.Worker;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LiteDeploy.Tests
{
    [TestClass]
    public class RemoteToolsTests
    {
        // ---- TeamViewer ID ---------------------------------------------------------------

        [TestMethod]
        public void TeamViewerId_FromDword()
        {
            Assert.AreEqual("123456789", ComputerInfo.FormatTeamViewerId(123456789));
            // A DWORD above Int32.MaxValue is read as a negative Int32: taken as unsigned
            Assert.AreEqual("3000000000", ComputerInfo.FormatTeamViewerId(unchecked((int)3000000000u)));
            Assert.AreEqual("1234567890", ComputerInfo.FormatTeamViewerId(1234567890L));
        }

        [TestMethod]
        public void TeamViewerId_FromStringAndInvalidValues()
        {
            Assert.AreEqual("987654321", ComputerInfo.FormatTeamViewerId("987 654 321"));
            Assert.IsNull(ComputerInfo.FormatTeamViewerId(0));
            Assert.IsNull(ComputerInfo.FormatTeamViewerId(null));
            Assert.IsNull(ComputerInfo.FormatTeamViewerId(""));
            Assert.IsNull(ComputerInfo.FormatTeamViewerId("abc"));
            Assert.IsNull(ComputerInfo.FormatTeamViewerId("-5"));
            Assert.IsNull(ComputerInfo.FormatTeamViewerId(new byte[] { 1, 2 }));
        }

        static Func<string, string, object> Registry(Dictionary<string, object> values)
        {
            return (key, name) => { object v; return values.TryGetValue(key + "|" + name, out v) ? v : null; };
        }

        [TestMethod]
        public void TeamViewerId_KeysInOrder()
        {
            Func<string, IEnumerable<string>> none = k => new string[0];
            // Not installed
            Assert.IsNull(ComputerInfo.FindTeamViewerId(Registry(new Dictionary<string, object>()), none));
            // 32-bit installation only
            Assert.AreEqual("111222333", ComputerInfo.FindTeamViewerId(Registry(new Dictionary<string, object>
            {
                { @"SOFTWARE\WOW6432Node\TeamViewer|ClientID", 111222333 }
            }), none));
            // The 64-bit key first; ClientIDOfTSUser when there is no ClientID
            Assert.AreEqual("444555666", ComputerInfo.FindTeamViewerId(Registry(new Dictionary<string, object>
            {
                { @"SOFTWARE\TeamViewer|ClientIDOfTSUser", 444555666 },
                { @"SOFTWARE\WOW6432Node\TeamViewer|ClientID", 111222333 }
            }), none));
            Assert.AreEqual("777888999", ComputerInfo.FindTeamViewerId(Registry(new Dictionary<string, object>
            {
                { @"SOFTWARE\TeamViewer|ClientID", 777888999 },
                { @"SOFTWARE\TeamViewer|ClientIDOfTSUser", 444555666 }
            }), none));
        }

        [TestMethod]
        public void TeamViewerId_OlderVersionSubkeys_NewestFirst()
        {
            Func<string, IEnumerable<string>> subKeys = k => k == @"SOFTWARE\TeamViewer" ? new[] { "Version9", "Version12", "Other" } : new string[0];
            Assert.AreEqual("120000000", ComputerInfo.FindTeamViewerId(Registry(new Dictionary<string, object>
            {
                { @"SOFTWARE\TeamViewer\Version9|ClientID", 90000000 },
                { @"SOFTWARE\TeamViewer\Version12|ClientID", 120000000 },
                { @"SOFTWARE\TeamViewer\Other|ClientID", 5 }
            }), subKeys));
        }

        // ---- updates.xml ---------------------------------------------------------------------

        static WorkerMessage Info(params string[] keyValues)
        {
            return WorkerProtocol.Parse(WorkerProtocol.Format(new[] { "type", "info" }.Concat(keyValues).ToArray()));
        }

        [TestMethod]
        public void State_TeamViewerId_FromInfo()
        {
            UpdateStateStore store = new UpdateStateStore();
            store.Apply("PC01", new List<WorkerMessage> { Info("teamviewer", "123456789") }, null, DateTime.Now);
            Assert.AreEqual("123456789", store.Find("PC01").TeamViewerId);
            // An older worker says nothing: kept
            store.Apply("PC01", new List<WorkerMessage> { Info("os", "Windows 11") }, null, DateTime.Now);
            Assert.AreEqual("123456789", store.Find("PC01").TeamViewerId);
            // Empty: TeamViewer removed
            store.Apply("PC01", new List<WorkerMessage> { Info("teamviewer", "") }, null, DateTime.Now);
            Assert.IsNull(store.Find("PC01").TeamViewerId);
        }

        [TestMethod]
        public void State_TeamViewerId_RoundTripAndBackwardCompatible()
        {
            UpdateStateStore store = new UpdateStateStore();
            store.GetOrAdd("PC01").TeamViewerId = "123456789";
            store.GetOrAdd("PC02");
            String xml = store.Serialize();
            StringAssert.Contains(xml, "TeamViewerId=\"123456789\"");
            UpdateStateStore read = (UpdateStateStore)new XmlSerializer(typeof(UpdateStateStore)).Deserialize(new StringReader(xml));
            Assert.AreEqual("123456789", read.Find("PC01").TeamViewerId);
            Assert.IsNull(read.Find("PC02").TeamViewerId);
            Assert.AreEqual(xml, read.Serialize());

            // A file written before the attribute existed
            UpdateStateStore old = (UpdateStateStore)new XmlSerializer(typeof(UpdateStateStore)).Deserialize(new StringReader(
                "<LiteDeployUpdates><Computer Name=\"PC03\" Paused=\"true\" /></LiteDeployUpdates>"));
            Assert.IsTrue(old.Find("PC03").Paused);
            Assert.IsNull(old.Find("PC03").TeamViewerId);
        }

        [TestMethod]
        public void Row_CarriesTheTeamViewerId()
        {
            ComputerRow row = ComputerRow.Build("PC01", null, new ComputerUpdateState { Name = "PC01", TeamViewerId = "123456789" }, null, null);
            Assert.AreEqual("123456789", row.TeamViewerId);
        }

        [TestMethod]
        public void TeamViewer_ConnectArguments()
        {
            Assert.AreEqual("-i 123456789", RemoteActions.TeamViewerArguments("123 456 789"));
            Assert.AreEqual("-i 42", RemoteActions.TeamViewerArguments("42\" --other"));
            try { RemoteActions.TeamViewerArguments(""); Assert.Fail("an empty ID must be refused"); }
            catch (ArgumentException) { }
        }

        // ---- Quick commands --------------------------------------------------------------------

        [TestMethod]
        public void QuickCommands_TableIsFixedAndValid()
        {
            List<QuickCommand> all = QuickCommands.All.Concat(QuickCommands.Repair).ToList();
            Assert.AreEqual(all.Count, all.Select(c => c.Id.ToLowerInvariant()).Distinct().Count(), "identifiers are unique");
            foreach (QuickCommand c in all)
            {
                Assert.IsTrue(c.Steps.Count > 0, c.Id);
                Assert.IsFalse(String.IsNullOrWhiteSpace(ComputerActions.QuickCommandText(c)), c.Id);
                Assert.AreNotEqual(c.Label, null, c.Id);
                foreach (QuickCommandStep s in c.Steps)
                {
                    // A program of System32: its file name, or a path relative to System32 (never rooted, never ..)
                    Assert.IsTrue(s.FileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase), c.Id);
                    Assert.IsFalse(Path.IsPathRooted(s.FileName), c.Id);
                    Assert.IsFalse(s.FileName.Contains(".."), c.Id);
                    Assert.IsTrue(s.FileName == Path.GetFileName(s.FileName) || s.FileName == @"WindowsPowerShell\v1.0\powershell.exe", c.Id);
                }
            }
            Assert.IsTrue(QuickCommands.Find(QuickCommands.Restart).Confirm);
            Assert.IsTrue(QuickCommands.Find(QuickCommands.RestartSpooler).Confirm);
            Assert.IsTrue(QuickCommands.Find(QuickCommands.ClearPrintQueue).Confirm, "it deletes the waiting print jobs");
            Assert.IsFalse(QuickCommands.Find(QuickCommands.FlushDns).Confirm);
            Assert.IsFalse(QuickCommands.Find(QuickCommands.GroupPolicyUsers).Confirm);
            Assert.IsTrue(QuickCommands.Find(QuickCommands.StartTeamViewer).Confirm, "it opens remote access to the computer");
            Assert.IsTrue(QuickCommands.Find(QuickCommands.EnableRemoteDesktop).Confirm, "it opens remote access to the computer");
            Assert.IsTrue(QuickCommands.Find(QuickCommands.DisableRemoteDesktop).Confirm, "it can cut an open session");
            Assert.IsFalse(QuickCommands.Find(QuickCommands.DisableSleep).Confirm);
        }

        [TestMethod]
        public void QuickCommands_Arguments()
        {
            Assert.AreEqual("quick gpupdate", QuickCommands.WorkerArguments("gpupdate"));
            Assert.AreEqual("quick flushdns", QuickCommands.WorkerArguments(QuickCommands.FlushDns));
            Assert.AreEqual("gpupdate.exe /force", QuickCommands.Find(QuickCommands.GroupPolicy).CommandText);
            Assert.AreEqual("ipconfig.exe /flushdns & ipconfig.exe /registerdns", QuickCommands.Find(QuickCommands.FlushDns).CommandText);
            Assert.IsFalse(QuickCommands.Find(QuickCommands.FlushDns).Steps.Any(s => s.Arguments.Contains("/release")), "it would cut the connection of the worker");
            Assert.AreEqual("net.exe stop spooler /y & net.exe start spooler", QuickCommands.Find(QuickCommands.RestartSpooler).CommandText);
            Assert.AreEqual(@"net.exe stop spooler /y & cmd.exe /c del /f /q ""%SystemRoot%\System32\spool\PRINTERS\*.*"" & net.exe start spooler",
                QuickCommands.Find(QuickCommands.ClearPrintQueue).CommandText);
            Assert.IsTrue(QuickCommands.Find(QuickCommands.ClearPrintQueue).Steps[1].IgnoreFailure, "the spooler starts again even if the deletion fails");
            Assert.AreEqual("quick gpupdate-users", QuickCommands.WorkerArguments(QuickCommands.GroupPolicyUsers));
            StringAssert.StartsWith(QuickCommands.Find(QuickCommands.Restart).Steps[0].Arguments, "/r /t 300 ");
            Assert.AreEqual("shutdown.exe /a", QuickCommands.Find(QuickCommands.CancelRestart).CommandText);
            Assert.AreEqual("quick start-teamviewer", QuickCommands.WorkerArguments(QuickCommands.StartTeamViewer));
            Assert.AreEqual("sc.exe config TeamViewer start= auto & sc.exe start TeamViewer", QuickCommands.Find(QuickCommands.StartTeamViewer).CommandText);
            Assert.AreEqual(@"reg.exe add ""HKLM\SYSTEM\CurrentControlSet\Control\Terminal Server"" /v fDenyTSConnections /t REG_DWORD /d 0 /f"
                + " & netsh.exe advfirewall firewall set rule group=\"@FirewallAPI.dll,-28752\" new enable=Yes",
                QuickCommands.Find(QuickCommands.EnableRemoteDesktop).CommandText);
            StringAssert.Contains(QuickCommands.Find(QuickCommands.DisableRemoteDesktop).Steps[0].Arguments, "/d 1 /f");
            Assert.AreEqual("powercfg.exe /change standby-timeout-ac 0 & powercfg.exe /change hibernate-timeout-ac 0 & powercfg.exe /hibernate off",
                QuickCommands.Find(QuickCommands.DisableSleep).CommandText);
        }

        [TestMethod]
        public void QuickCommands_UserPolicies()
        {
            QuickCommand c = QuickCommands.Find(QuickCommands.GroupPolicyUsers);
            Assert.AreEqual(1, c.Steps.Count);
            QuickCommandStep s = c.Steps[0];
            // The console and the confirmation show the readable text, not the encoded script
            Assert.AreEqual("gpupdate.exe /target:user /force (in the session of each logged-on user)", c.CommandText);
            Assert.AreEqual(c.CommandText, s.Text);
            StringAssert.StartsWith(s.Arguments, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand ");
            String script = Encoding.Unicode.GetString(Convert.FromBase64String(s.Arguments.Substring(s.Arguments.LastIndexOf(' ') + 1)));
            Assert.AreEqual(QuickCommands.UserPolicyScript, script);
            Assert.IsTrue(script.All(ch => ch < 128), "ASCII only");
            Assert.IsFalse(script.Contains("\""), "single quotes only");
            StringAssert.Contains(script, "gpupdate.exe /target:user /force");
            StringAssert.Contains(script, "-LogonType Interactive -RunLevel Limited");
            StringAssert.Contains(script, "Unregister-ScheduledTask");
            Assert.IsTrue(QuickCommands.UserPolicyTimeoutSeconds < QuickCommands.DefaultStepMinutes * 60, "below the timeout of a step in the worker");
        }

        [TestMethod]
        public void QuickCommands_UserPolicyScript_Parses()
        {
            AssertParses(QuickCommands.UserPolicyScript);
        }

        [TestMethod]
        public void MaintenanceScripts_Parse()
        {
            foreach (KeyValuePair<String, String> s in Scripts()) AssertParses(s.Value);
        }

        static Dictionary<String, String> Scripts()
        {
            return typeof(MaintenanceScripts).GetFields().Where(f => f.FieldType == typeof(String)).ToDictionary(f => f.Name, f => (String)f.GetValue(null));
        }

        static void AssertParses(String script)
        {
            String exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            if (!File.Exists(exe)) Assert.Inconclusive("Windows PowerShell not found");
            String check = "$e = $null; [void][System.Management.Automation.Language.Parser]::ParseInput([Text.Encoding]::Unicode.GetString([Convert]::FromBase64String('"
                + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) + "')), [ref]$null, [ref]$e); $e.Count";
            ProcessStartInfo psi = new ProcessStartInfo(exe, "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(check)))
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
            };
            using (Process p = Process.Start(psi))
            {
                String output = p.StandardOutput.ReadToEnd().Trim();
                p.WaitForExit();
                Assert.AreEqual("0", output, "parse errors in a script");
            }
        }

        [TestMethod]
        public void MaintenanceScripts_AsciiEncodedAndUsed()
        {
            Dictionary<String, String> scripts = Scripts();
            Assert.AreEqual(6, scripts.Count);
            foreach (KeyValuePair<String, String> s in scripts)
            {
                Assert.IsTrue(s.Value.All(c => c < 0x80), s.Key + ": ASCII only");
                StringAssert.Contains(s.Value, "exit ", s.Key);
                QuickCommandStep step = QuickCommands.All.SelectMany(c => c.Steps).Single(x => x.FileName.EndsWith("powershell.exe") && Decode(x) == s.Value);
                Assert.IsFalse(String.IsNullOrEmpty(step.Display), s.Key);
                Assert.IsTrue(step.Arguments.Length < 30000, s.Key + ": length of a command line");
            }
            // The services stopped by the reset are started again whatever happens; nothing while an installation runs
            StringAssert.Contains(MaintenanceScripts.WindowsUpdateReset, "finally {");
            StringAssert.Contains(MaintenanceScripts.WindowsUpdateReset, "IsBusy");
            Assert.IsFalse(MaintenanceScripts.FreeSpace.Contains("Recurse"), "never into the sub-folders of Temp (links made by a user)");
            Assert.IsFalse(MaintenanceScripts.DomainTrust.Contains("Repair"), "tested, never repaired");
        }

        static String Decode(QuickCommandStep s)
        {
            return Encoding.Unicode.GetString(Convert.FromBase64String(s.Arguments.Substring(s.Arguments.LastIndexOf(' ') + 1)));
        }

        [TestMethod]
        public void RepairCommands_ApartConfirmedAnnouncedAndLong()
        {
            Assert.AreEqual(3, QuickCommands.Repair.Count);
            foreach (QuickCommand c in QuickCommands.Repair)
            {
                Assert.IsFalse(QuickCommands.All.Contains(c), c.Id + ": not in the quick commands menu");
                Assert.IsTrue(c.Confirm && c.TellUsers, c.Id);
                Assert.AreSame(c, QuickCommands.Find(c.Id), "the worker knows it");
                Assert.IsTrue(c.Steps.All(s => s.ContinueOnFailure && s.TimeoutMinutes >= 60), c.Id);
                Assert.IsTrue(c.TimeoutMinutes + 5 < 4 * 60, c.Id + ": within the limit of the scheduled task");
            }
            Assert.AreEqual("Dism.exe /Online /Cleanup-Image /ScanHealth /NoRestart & sfc.exe /verifyonly", QuickCommands.Find("repair-check").CommandText);
            Assert.AreEqual("Dism.exe /Online /Cleanup-Image /RestoreHealth /NoRestart & sfc.exe /scannow", QuickCommands.Find("repair-windows").CommandText);
            Assert.IsTrue(QuickCommands.Find("repair-check").Steps[0].IsSuccess(3010));
            Assert.IsTrue(QuickCommands.Find("repair-check").Steps[1].UnicodeOutput, "sfc writes UTF-16");
            Assert.IsTrue(QuickCommands.All.All(c => !c.TellUsers && c.Steps.All(s => s.TimeoutMinutes == QuickCommands.DefaultStepMinutes)));
            foreach (bool french in new[] { true, false })
                Assert.AreNotEqual(QuickCommands.UserText(false, french), QuickCommands.UserText(true, french));
        }

        [TestMethod]
        public void RepairCommands_ProgressLinesLeftOut()
        {
            Assert.IsTrue(QuickCommands.IsProgressLine("[==========                 18.3%                          ] "));
            Assert.IsTrue(QuickCommands.IsProgressLine("La v\u00e9rification 12\u00a0% est termin\u00e9e."));
            Assert.IsFalse(QuickCommands.IsProgressLine("The restore operation completed successfully."));
            Assert.IsFalse(QuickCommands.IsProgressLine("Image Version: 10.0.26200.1"));
        }

        [TestMethod]
        public void QuickCommands_AcceptedExitCodes()
        {
            QuickCommand tv = QuickCommands.Find(QuickCommands.StartTeamViewer);
            // Already running: success; service missing (1060) or disabled (1058): failure
            Assert.IsTrue(tv.Steps[1].IsSuccess(0));
            Assert.IsTrue(tv.Steps[1].IsSuccess(1056));
            Assert.IsFalse(tv.Steps[1].IsSuccess(1058));
            Assert.IsFalse(tv.Steps[0].IsSuccess(1060), "configuring a missing service stops the command");
            Assert.IsFalse(QuickCommands.Find(QuickCommands.FlushDns).Steps[0].IsSuccess(1));
        }

        [TestMethod]
        public void QuickCommands_NoFreeText()
        {
            // A single group policy refresh: as SYSTEM, gpupdate /force already refreshes the computer policies
            Assert.AreEqual(1, QuickCommands.All.Count(c => c.Steps.Any(s => s.FileName == "gpupdate.exe")));
            Assert.IsNull(QuickCommands.Find("gpupdate-computer"), "removed: same effect as gpupdate");
            Assert.IsNull(QuickCommands.Find("cmd /c del"));
            Assert.IsNull(QuickCommands.Find(null));
            try { QuickCommands.WorkerArguments("gpupdate & calc"); Assert.Fail("unknown identifiers must be refused"); }
            catch (ArgumentException) { }
        }

        [TestMethod]
        public void QuickCommands_Output()
        {
            List<WorkerMessage> messages = WorkerProtocol.ParseAll(String.Join("\n",
                WorkerProtocol.Format("type", QuickCommands.TypeOutput, "text", "> ipconfig.exe /flushdns"),
                WorkerProtocol.Format("type", QuickCommands.TypeOutput, "text", "Successfully flushed the DNS Resolver Cache."),
                WorkerProtocol.Format("type", QuickCommands.TypeResult, "id", "flushdns", "code", "0")));
            String text = ComputerActions.FormatQuickOutput("PC01", messages, null);
            StringAssert.StartsWith(text, "== PC01 ==\n> ipconfig.exe /flushdns\nSuccessfully flushed");
            StringAssert.EndsWith(text, "Done.");

            messages = WorkerProtocol.ParseAll(WorkerProtocol.Format("type", QuickCommands.TypeResult, "id", "restart-spooler", "code", "2"));
            StringAssert.EndsWith(ComputerActions.FormatQuickOutput("PC01", messages, null), "Exit code 2.");
            StringAssert.Contains(ComputerActions.FormatQuickOutput("PC02", new List<WorkerMessage>(), "WinRM: access denied"), "WinRM: access denied");
        }

        // ---- Command prompt --------------------------------------------------------------------

        [TestMethod]
        public void CommandPrompt_PsExec_AsSystem()
        {
            String args = PsExecCommandBuilder.BuildArguments(RemoteConsole.PsExecOptions("PC01", null, null));
            StringAssert.StartsWith(args, "-accepteula -nobanner ");
            StringAssert.Contains(args, "PC01 -h");
            StringAssert.Contains(args, " -n 20");
            int system = args.IndexOf(" -s", StringComparison.Ordinal);
            Assert.IsTrue(system > 0 && args.IndexOf("cmd.exe", StringComparison.Ordinal) > system, args);
            Assert.IsFalse(args.Contains(" -u ") || args.Contains(" -p "), args);
            Assert.IsFalse(args.Contains(" -c") || args.Contains(" -d"), "no copy, waits for the console: " + args);
        }

        [TestMethod]
        public void CommandPrompt_PsExec_CredentialMaskedForDisplay()
        {
            PsExecOptions o = RemoteConsole.PsExecOptions("PC01", @"EXAMPLE\admin1", "Secret-1");
            String display = PsExecCommandBuilder.DisplayArguments(o);
            Assert.IsFalse(display.Contains("Secret-1"), display);
            StringAssert.Contains(display, PsExecCommandBuilder.MaskedPassword);
            String args = PsExecCommandBuilder.BuildArguments(o);
            StringAssert.Contains(args, " -u ");
            StringAssert.Contains(args, " -s");
        }

        [TestMethod]
        public void CommandPrompt_WinRm_Command()
        {
            String command = RemoteConsole.PowerShellCommand("PC01", null, null);
            StringAssert.Contains(command, "Enter-PSSession -ComputerName 'PC01'");
            Assert.IsFalse(command.Contains("-Credential"));
            // Values stay data
            StringAssert.Contains(RemoteConsole.PowerShellCommand("PC0'1", null, null), "-ComputerName 'PC0''1'");

            String withCredential = RemoteConsole.PowerShellCommand("PC01", @"EXAMPLE\admin1", "01000000d08c9ddf");
            StringAssert.Contains(withCredential, "ConvertTo-SecureString '01000000d08c9ddf'");
            StringAssert.Contains(withCredential, @"PSCredential('EXAMPLE\admin1'");
            StringAssert.Contains(withCredential, "-Credential $c");

            String arguments = RemoteConsole.PowerShellArguments(withCredential);
            StringAssert.Contains(arguments, "-NoExit");
            String encoded = arguments.Substring(arguments.IndexOf("-EncodedCommand ", StringComparison.Ordinal) + "-EncodedCommand ".Length);
            Assert.AreEqual(withCredential, Encoding.Unicode.GetString(Convert.FromBase64String(encoded)));
        }

        [TestMethod]
        public void CommandPrompt_WinRm_PasswordProtected()
        {
            String hex = RemoteConsole.ProtectForPowerShell("Secret-1");
            Assert.IsFalse(hex.Contains("Secret"));
            Assert.IsTrue(hex.All(Uri.IsHexDigit), hex);
            byte[] blob = Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
            byte[] clear = System.Security.Cryptography.ProtectedData.Unprotect(blob, null, System.Security.Cryptography.DataProtectionScope.CurrentUser);
            Assert.AreEqual("Secret-1", Encoding.Unicode.GetString(clear));
        }

        // ---- Royal TS ---------------------------------------------------------------------------

        [TestMethod]
        public void RoyalTs_CsvQuoting()
        {
            Assert.AreEqual("PC01", RoyalTsExport.CsvField("PC01"));
            Assert.AreEqual("", RoyalTsExport.CsvField(null));
            Assert.AreEqual("\"a,b\"", RoyalTsExport.CsvField("a,b"));
            Assert.AreEqual("\"a;b\"", RoyalTsExport.CsvField("a;b"));
            Assert.AreEqual("\"say \"\"hi\"\"\"", RoyalTsExport.CsvField("say \"hi\""));
            Assert.AreEqual("\"two\nlines\"", RoyalTsExport.CsvField("two\nlines"));
            Assert.AreEqual("\" padded\"", RoyalTsExport.CsvField(" padded"));
        }

        [TestMethod]
        public void RoyalTs_Csv()
        {
            String csv = RoyalTsExport.ToCsv(new[]
            {
                new RoyalTsConnection { Name = "PC01", ComputerName = "PC01", Description = "Windows 11 Pro, 24H2", Path = "Workstations/Laptops" },
                new RoyalTsConnection { Name = "SRV01", ComputerName = "SRV01", Description = "", Path = "" }
            });
            Assert.AreEqual("Name,ComputerName,Description,Path\r\n" +
                            "PC01,PC01,\"Windows 11 Pro, 24H2\",Workstations/Laptops\r\n" +
                            "SRV01,SRV01,,\r\n", csv);
        }

        [TestMethod]
        public void RoyalTs_FromRow_OsAndOu()
        {
            ComputerRow row = new ComputerRow { Name = "PC01", Os = "Windows 11 Pro", OsVersion = "10.0 (26100)", Ou = "OU=Laptops,OU=Workstations,DC=example,DC=com" };
            RoyalTsConnection c = RoyalTsExport.FromRow("PC01", row);
            Assert.AreEqual("PC01", c.Name);
            Assert.AreEqual("PC01", c.ComputerName);
            Assert.AreEqual("Windows 11 Pro (10.0 (26100))", c.Description);
            Assert.AreEqual("Workstations/Laptops", c.Path);
            RoyalTsConnection unknown = RoyalTsExport.FromRow("PC04", null);
            Assert.AreEqual("", unknown.Description);
            Assert.AreEqual("", unknown.Path);
        }

        [TestMethod]
        public void RoyalTs_Json()
        {
            String bs = new String((char)0x5C, 1);
            Assert.AreEqual("\"a" + bs + "\"b" + bs + bs + "c" + bs + "n" + bs + "u0001\"", RoyalTsExport.JsonString("a\"b" + bs + "c\n\u0001"));
            String json = RoyalTsExport.ToRoyalJson("Export", new[]
            {
                new RoyalTsConnection { Name = "PC01", ComputerName = "PC01", Description = "Windows 11", Path = "Workstations/Laptops" },
                new RoyalTsConnection { Name = "PC02", ComputerName = "PC02", Description = "", Path = "" }
            });
            StringAssert.Contains(json, "\"Name\": \"Export\"");
            StringAssert.Contains(json, "{ \"Type\": \"RemoteDesktopConnection\", \"Name\": \"PC01\", \"ComputerName\": \"PC01\", \"Description\": \"Windows 11\", \"Path\": \"Workstations/Laptops\" },");
            StringAssert.Contains(json, "{ \"Type\": \"RemoteDesktopConnection\", \"Name\": \"PC02\", \"ComputerName\": \"PC02\" }");
            Assert.AreEqual("{\r\n  \"Name\": \"Empty\",\r\n  \"Objects\": []\r\n}\r\n", RoyalTsExport.ToRoyalJson("Empty", new RoyalTsConnection[0]));
        }

        [TestMethod]
        public void RoyalTs_Save_EncodingByFormat()
        {
            String dir = Path.Combine(Path.GetTempPath(), "LiteDeployTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                RoyalTsConnection[] list = { new RoyalTsConnection { Name = "PÉ01", ComputerName = "PÉ01", Description = "", Path = "" } };
                String csv = Path.Combine(dir, "a.csv"), json = Path.Combine(dir, "a.rjson");
                RoyalTsExport.Save(csv, list);
                RoyalTsExport.Save(json, list);
                byte[] csvBytes = File.ReadAllBytes(csv), jsonBytes = File.ReadAllBytes(json);
                Assert.IsTrue(csvBytes[0] == 0xEF && csvBytes[1] == 0xBB && csvBytes[2] == 0xBF, "CSV: UTF-8 with BOM");
                Assert.AreEqual((byte)'{', jsonBytes[0], "RoyalJSON: no BOM");
                StringAssert.Contains(File.ReadAllText(csv, Encoding.UTF8), "PÉ01,PÉ01");
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        // ---- Targets ------------------------------------------------------------------------

        [TestMethod]
        public void Targets_CheckedElseSelected()
        {
            CollectionAssert.AreEqual(new[] { "PC01", "PC02" }, ComputerActions.Targets(new[] { "PC02", "PC01", "pc01", " " }, new[] { "PC04" }));
            CollectionAssert.AreEqual(new[] { "PC04" }, ComputerActions.Targets(new String[0], new[] { "PC04" }));
            CollectionAssert.AreEqual(new[] { "PC04" }, ComputerActions.Targets(null, new[] { " PC04 ", "" }));
            Assert.AreEqual(0, ComputerActions.Targets(null, null).Count);
        }

        [TestMethod]
        public void Windows_ConfirmationAboveFive()
        {
            Assert.IsFalse(ComputerActions.NeedsWindowConfirmation(1));
            Assert.IsFalse(ComputerActions.NeedsWindowConfirmation(ComputerActions.MaxWindowsWithoutQuestion));
            Assert.IsTrue(ComputerActions.NeedsWindowConfirmation(ComputerActions.MaxWindowsWithoutQuestion + 1));
        }

        // ---- Progress window ----------------------------------------------------------------

        [TestMethod]
        public void RemoteRun_ElapsedAndStatus()
        {
            Localization.Initialize(Localization.English);
            Assert.AreEqual("0:05", RemoteRunProgress.Elapsed(TimeSpan.FromSeconds(5)));
            Assert.AreEqual("2:03", RemoteRunProgress.Elapsed(TimeSpan.FromSeconds(123)));
            Assert.AreEqual("1:00:01", RemoteRunProgress.Elapsed(TimeSpan.FromSeconds(3601)));
            Assert.AreEqual("0:00", RemoteRunProgress.Elapsed(TimeSpan.FromSeconds(-3)));
            Assert.AreEqual("3 of 10 computer(s) done, 4 under way (0:42)...", RemoteRunProgress.StatusText(3, 4, 10, TimeSpan.FromSeconds(42), false, false));
            StringAssert.StartsWith(RemoteRunProgress.StatusText(3, 2, 10, TimeSpan.Zero, true, false), "Cancelling: waiting for 2 ");
            Assert.AreEqual("Cancelled: 3 of 10 computer(s) done (0:42).", RemoteRunProgress.StatusText(3, 0, 10, TimeSpan.FromSeconds(42), true, true));
            Assert.AreEqual("Done: 10 computer(s) (0:42).", RemoteRunProgress.StatusText(10, 0, 10, TimeSpan.FromSeconds(42), false, true));
        }

        [TestMethod]
        public void RemoteRun_CancelledComputersAreNamed()
        {
            Localization.Initialize(Localization.English);
            String[] all = RemoteRunProgress.Complete(new[] { "PC01", "PC02", "PC03" }, new[] { "== PC01 ==\nDone.", null, null });
            Assert.AreEqual(3, all.Length);
            Assert.AreEqual("== PC01 ==\nDone.", all[0]);
            Assert.AreEqual("== PC02 ==\nNot run (cancelled).", all[1]);
            StringAssert.StartsWith(all[2], "== PC03 ==");
        }
    }
}
