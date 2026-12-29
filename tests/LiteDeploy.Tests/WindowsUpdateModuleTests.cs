// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    WindowsUpdateModuleTests.cs
// Author:  LiteDeploy contributors
// Date:    2026-12-29
// Purpose: Tests of the WindowsUpdate module: its header, the longer time limit
//          a header can declare ("# Timeout:"), and its functions, dot-sourced
//          in Windows PowerShell with a fake Windows Update Agent (nothing is
//          searched, downloaded or installed). Fictitious KB numbers only.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LiteDeploy.Tests
{
    [TestClass]
    public class WindowsUpdateModuleTests
    {
        static string ModulePath()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "LiteDeploy.sln"))) dir = Path.GetDirectoryName(dir);
            Assert.IsNotNull(dir, "repository root not found");
            return Path.Combine(dir, "modules", "WindowsUpdate.ps1");
        }

        // A fake agent: the updates of $offer, a log of the calls in $log
        const string Fake = @"
$log = New-Object System.Collections.ArrayList
$state = @{ Busy = $false; NeedsRestart = $false; Pending = $false; SearchCode = 2; RestartAfter = '' }
function Get-WindowsBuild { '26100.1' }
function New-Fake([string] $KB, [string] $Title, [hashtable] $More) {
    $u = [pscustomobject]@{ KBArticleIDs = @($KB | Where-Object { $_ }); Title = $Title; Type = 1; Categories = @(); BrowseOnly = $false; RebootRequired = $false
        InstallationBehavior = [pscustomobject]@{ CanRequestUserInput = $false }; EulaAccepted = $false; IsDownloaded = $false; Download = 2; Install = 2; Restart = $false }
    if ($More) { foreach ($k in $More.Keys) { $u.$k = $More[$k] } }
    $u | Add-Member ScriptMethod AcceptEula { $this.EulaAccepted = $true }
    return $u
}
function New-AgentObject([string] $Name) {
    if ($Name -eq 'SystemInfo') { return [pscustomobject]@{ RebootRequired = $state.Pending } }
    if ($Name -eq 'UpdateColl') { return ,(New-Object System.Collections.ArrayList) }
    $s = [pscustomobject]@{ ClientApplicationID = '' }
    $s | Add-Member ScriptMethod CreateUpdateSearcher {
        $x = [pscustomobject]@{}
        $x | Add-Member ScriptMethod Search { param($c) [void]$log.Add(""search $c""); [pscustomobject]@{ ResultCode = $state.SearchCode; Updates = $offer } }
        $x }
    $s | Add-Member ScriptMethod CreateUpdateDownloader {
        $x = [pscustomobject]@{ Updates = $null }
        $x | Add-Member ScriptMethod Download { $u = $this.Updates[0]; [void]$log.Add('download ' + $u.KBArticleIDs[0]); $u.IsDownloaded = ($u.Download -eq 2); [pscustomobject]@{ ResultCode = $u.Download; HResult = -2145107924 } }
        $x }
    $s | Add-Member ScriptMethod CreateUpdateInstaller {
        $x = [pscustomobject]@{ Updates = $null; AllowSourcePrompts = $true; ForceQuiet = $false; IsBusy = $state.Busy; RebootRequiredBeforeInstallation = $state.NeedsRestart }
        $x | Add-Member ScriptMethod Install {
            $u = $this.Updates[0]
            [void]$log.Add('install ' + $u.KBArticleIDs[0] + $(if (-not $u.EulaAccepted) { ' NO LICENCE' }) + $(if (-not $this.ForceQuiet) { ' NOT QUIET' }))
            if ($state.RestartAfter -eq $u.KBArticleIDs[0]) { $state.NeedsRestart = $true }
            $r = [pscustomobject]@{ ResultCode = $u.Install; RebootRequired = $u.Restart }
            $r | Add-Member ScriptMethod GetUpdateResult { param($i) [pscustomobject]@{ HResult = -2145124330 } }
            $r }
        $x }
    return $s
}
$settings = Get-Settings
function Show($Lines) { ([uri]::UnescapeDataString(($Lines -join ' ')) -replace ""`t"", ' ') + "" exit=$exitCode"" }
";

        // Dot-sources the module in Windows PowerShell and runs the commands; their output, trimmed
        static string Run(string commands)
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
            if (!File.Exists(exe)) Assert.Inconclusive("Windows PowerShell not available");
            // A file: with the fake agent, the script is too long for a command line
            string file = Path.Combine(Path.GetTempPath(), "LiteDeploy-wu-" + Guid.NewGuid().ToString("N") + ".ps1");
            File.WriteAllText(file, "$ProgressPreference = 'SilentlyContinue'\n. '" + ModulePath().Replace("'", "''") + "'\n" + commands, new UTF8Encoding(true));
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + file + "\"")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi))
                {
                    var errors = p.StandardError.ReadToEndAsync();
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit();
                    string text = errors.Result.Trim();
                    if (text.Length > 0 && !text.StartsWith("#< CLIXML", StringComparison.Ordinal)) Assert.Fail("PowerShell errors: " + text);
                    return output.Replace("\r\n", "\n").Trim();
                }
            }
            finally { File.Delete(file); }
        }

        [TestMethod]
        public void WindowsUpdate_Header()
        {
            UpdateModule m = UpdateModules.Read(ModulePath());
            Assert.IsNotNull(m);
            Assert.AreEqual("Windows Update", m.Label);
            Assert.AreEqual(0, m.Processes.Length);
            Assert.IsFalse(m.Install || m.Uninstall || m.Instances);
            Assert.AreEqual(90, m.TimeoutMinutes);
            CollectionAssert.AreEqual(new[] { "ExcludeKB", "Drivers", "FeatureUpgrades", "Optional", "Definitions", "MaxMinutes" }, m.Parameters.Select(p => p.Name).ToArray());
            Assert.IsFalse(m.Parameters.Any(p => p.Required || p.Secret));
            foreach (string name in new[] { "Drivers", "FeatureUpgrades", "Optional", "Definitions" })
                Assert.AreEqual("no", m.Parameters.Single(p => p.Name == name).Default, name + ": only when asked");

            string text = File.ReadAllText(ModulePath());
            Assert.IsTrue(text.All(c => c < 128), "ASCII only");
            StringAssert.Contains(text, "[ValidateSet('Check', 'Update')]");
            foreach (string forbidden in new[] { "Invoke-Expression", "Restart-Computer", "shutdown", "Set-ItemProperty", "Set-Service", "Stop-Service", "'notinstalled'", ".ServerSelection" })
                Assert.IsFalse(text.Contains(forbidden), "WindowsUpdate must not use " + forbidden);
        }

        [TestMethod]
        public void TimeoutHeader_LongerLimitForUpdateAndInstallOnly()
        {
            string[] header = { "# LiteDeploy-Module", "# Timeout: 90" };
            Assert.AreEqual(90, ModuleParameters.TimeoutMinutes(header, "Update", 15));
            Assert.AreEqual(90, ModuleParameters.TimeoutMinutes(header, "Install", 15));
            Assert.AreEqual(15, ModuleParameters.TimeoutMinutes(header, "Check", 15));
            Assert.AreEqual(15, ModuleParameters.TimeoutMinutes(header, "Uninstall", 15));
            foreach (string bad in new[] { "# Timeout: 5", "# Timeout: 999", "# Timeout: -90", "# Timeout: x", "# Timeout:" })
                Assert.AreEqual(15, ModuleParameters.TimeoutMinutes(new[] { bad }, "Update", 15), bad);
            Assert.AreEqual(15, ModuleParameters.TimeoutMinutes(null, "Update", 15));

            List<UpdateModule> modules = new List<UpdateModule> { UpdateModules.Parse("Long", header, "x.ps1"), UpdateModules.Parse("Usual", new[] { "# LiteDeploy-Module" }, "y.ps1") };
            UpdatePackage[] packages = { UpdatePackage.Parse("module:Long"), UpdatePackage.Parse("module:Usual"), UpdatePackage.Parse("Contoso.App") };
            Assert.AreEqual(5 + 3 * 15, UpdateRunner.RunMinutes("scan", packages, modules));
            Assert.AreEqual(5 + (30 + 90) + 45 + 45, UpdateRunner.RunMinutes("upgrade", packages, modules));
            Assert.AreEqual(5 + 3 * 45, UpdateRunner.RunMinutes("upgrade", packages, null), "module not found: the usual limit");
        }

        [TestMethod]
        public void WindowsUpdate_Parameters()
        {
            const string commands = @"
function Try([scriptblock] $b) { try { (& $b) -join ',' } catch { 'refused' } }
$r = @((Try { ConvertTo-KBList 'KB5001234; 5005678,kb5001234' }), (Try { ConvertTo-KBList '' }), (Try { ConvertTo-KBList 'KB50x' }))
$r += (Try { ConvertTo-MaxMinutes '' }), (Try { ConvertTo-MaxMinutes '30' }), (Try { ConvertTo-MaxMinutes '61' }), (Try { ConvertTo-MaxMinutes 'x' })
$r += (Format-AgentError -2145107924), (Format-AgentError -2145124318)
$r -join '|'";
            Assert.AreEqual("5001234,5005678||refused|60|30|refused|refused|0x8024402C, the update server name was not resolved (proxy or DNS)|0x80240022", Run(commands));
        }

        [TestMethod]
        public void WindowsUpdate_Check_LeavesOutWhatWasNotAsked()
        {
            string output = Run(Fake + @"
$cat = { param($id) @([pscustomobject]@{ CategoryID = $id }) }
$offer = @((New-Fake '5001234' '2026-12 Cumulative Update (KB5001234)'), (New-Fake '' 'Tool without KB'), (New-Fake '5005678' 'Excluded'),
    (New-Fake '' 'Driver' @{ Type = 2 }), (New-Fake '5000001' 'New Windows' @{ Categories = (& $cat $categoryUpgrades) }),
    (New-Fake '2267602' 'Definitions' @{ Categories = (& $cat $categoryDefinitions) }), (New-Fake '5000002' 'Preview' @{ BrowseOnly = $true }),
    (New-Fake '5000003' 'Asks' @{ InstallationBehavior = [pscustomobject]@{ CanRequestUserInput = $true } }), (New-Fake '5000004' 'Done' @{ RebootRequired = $true }))
$settings.ExcludeKB = @('5005678'); $state.Pending = $true
Show (Invoke-Check $settings)
$log -join ','
$settings.Drivers = $settings.FeatureUpgrades = $settings.Optional = $settings.Definitions = $true
(Search-Updates (New-AgentSession) $settings).ToInstall.Count
$offer = @(); $state.Pending = $false
Show (Invoke-Check $settings)
$state.SearchCode = 4
try { Invoke-Check $settings } catch { $_.Exception.Message }");
            Assert.AreEqual(
                "LDW1 type=module status=outdated installed=26100.1 available=KB5001234 +1 message=2 update(s) to install: KB5001234 (2026-12 Cumulative Update); Tool without KB. "
                + "1 installed, effective after a restart. Restart pending. Left out: 1 excluded by KB number, 1 driver, 1 new version of Windows, 1 Defender definitions, 1 optional or preview, 1 needs a user. exit=0\n"
                + "search IsInstalled=0 and IsHidden=0\n6\n"
                + "LDW1 type=module status=uptodate installed=26100.1 message=No update to install. exit=0\n"
                + "Search failed: result 4", output);
        }

        [TestMethod]
        public void WindowsUpdate_Update_OneAtATime()
        {
            string output = Run(Fake + @"
$offer = @((New-Fake '1000001' 'A' @{ Restart = $true }), (New-Fake '1000002' 'B' @{ IsDownloaded = $true }))
Show (Invoke-Update $settings); $log -join ','; $log.Clear()
$offer = @((New-Fake '1000001' 'A' @{ Download = 4 }), (New-Fake '1000002' 'B' @{ Install = 4 }), (New-Fake '1000003' 'C'))
Show (Invoke-Update $settings); $log -join ','; $log.Clear()
$offer = @((New-Fake '1000001' 'A'), (New-Fake '1000002' 'B')); $state.RestartAfter = '1000001'
Show (Invoke-Update $settings); $log -join ','; $log.Clear()
try { Invoke-Update $settings } catch { $_.Exception.Message }
$state.NeedsRestart = $false; $settings.MaxMinutes = 0
Show (Invoke-Update $settings); $log -join ','; $log.Clear()
$state.Busy = $true
try { Invoke-Update $settings } catch { $_.Exception.Message }
$log.Count");
            string search = "search IsInstalled=0 and IsHidden=0";
            Assert.AreEqual(
                "LDW1 type=module status=uptodate installed=26100.1 message=2 installed: KB1000001 (A); KB1000002 (B). exit=3010\n"
                + search + ",download 1000001,install 1000001,install 1000002\n"
                + "LDW1 type=module status=error installed=26100.1 message=2 failed: KB1000001 (A): download failed, 0x8024402C, the update server name was not resolved (proxy or DNS); "
                + "KB1000002 (B): install failed, 0x80240016, another installation is in progress, or a restart is needed first. 1 installed: KB1000003 (C). exit=1\n"
                + search + ",download 1000001,download 1000002,install 1000002,download 1000003,install 1000003\n"
                + "LDW1 type=module status=outdated installed=26100.1 message=1 installed: KB1000001 (A). 1 not started (a restart is needed first): KB1000002 (B). exit=3010\n"
                + search + ",download 1000001,install 1000001\n"
                + "Windows needs a restart before it can install other updates.\n"
                + "LDW1 type=module status=outdated installed=26100.1 message=2 not started (the 0 minutes of MaxMinutes are over): KB1000001 (A); KB1000002 (B). exit=0\n"
                + search + "\n"
                + "Windows Update is already installing on this computer: try again later.\n0", output);
        }
    }
}
