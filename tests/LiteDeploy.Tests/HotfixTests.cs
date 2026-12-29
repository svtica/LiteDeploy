// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    HotfixTests.cs
// Author:  LiteDeploy contributors
// Date:    2026-12-29
// Purpose: Hotfixes: rules of the manifest (paths, registry, secrets), worker
//          command line, and the real apply, rollback and undo of HotfixEngine on
//          a temporary folder that stands for the disk of the computer, with a
//          registry and services in memory.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LiteDeploy.Worker;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LiteDeploy.Tests
{
    [TestClass]
    public class HotfixTests
    {
        const String Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        static readonly String Unc = new String((char)0x5C, 2) + "SRV01" + (char)0x5C + "share" + (char)0x5C + "a.txt";

        static HotfixManifest Valid()
        {
            HotfixManifest m = new HotfixManifest { Id = "example-fix", Title = "Example" };
            m.Files.Add(new HotfixFile { Source = "example.dll", Destination = @"%ProgramFiles%\Contoso\example.dll", Sha256 = Hash, Publisher = "Contoso Ltd." });
            return m;
        }

        static HotfixManifest Parse(String json) { return HotfixManifest.Parse(Encoding.UTF8.GetBytes(json)); }

        // ---- Manifest ------------------------------------------------------------------------

        [TestMethod]
        public void Manifest_WrittenThenRead_Same()
        {
            HotfixManifest m = Valid();
            m.Description = "Line 1\nLine 2";
            m.Services.Add("ExampleService");
            m.Files[0].ExpectedVersions.Add("1.2.3");
            m.Files[0].CreateIfMissing = true;
            String problem;
            m.Registry.Add(new HotfixRegistryValue { Key = @"HKLM\SOFTWARE\Contoso", Name = "Level", Value = HotfixPolicy.MakeData("dword", new[] { "0x10" }, out problem) });
            m.Registry.Add(new HotfixRegistryValue { Key = @"HKLM\SOFTWARE\Contoso", View = 32, Name = "List", Value = HotfixPolicy.MakeData("multiString", new[] { "a", "b" }, out problem) });
            m.Registry.Add(new HotfixRegistryValue { Key = @"HKLM\SOFTWARE\Contoso", Name = "Old" });

            HotfixManifest r = HotfixManifest.Parse(m.ToBytes());
            Assert.AreEqual(m.Description, r.Description);
            Assert.AreEqual("ExampleService", r.Services.Single());
            Assert.AreEqual("1.2.3", r.Files[0].ExpectedVersions.Single());
            Assert.IsTrue(r.Files[0].CreateIfMissing);
            Assert.AreEqual("dword 16", r.Registry[0].Value.ToString());
            Assert.AreEqual(32, r.Registry[1].View);
            CollectionAssert.AreEqual(new[] { "a", "b" }, r.Registry[1].Value.Data);
            Assert.IsNull(r.Registry[2].Value);
        }

        [TestMethod]
        public void Manifest_NumberAndViewAsNumbers_Accepted()
        {
            HotfixManifest m = Parse(@"{ ""id"": ""a"", ""title"": ""A"", ""registry"": [ { ""key"": ""HKLM\\SOFTWARE\\Contoso"", ""view"": 32, ""name"": ""N"", ""type"": ""dword"", ""data"": 1 } ] }");
            Assert.AreEqual("1", m.Registry[0].Value.Data[0]);
        }

        [TestMethod]
        public void Manifest_UnknownRepeatedOrWrongMember_Refused()
        {
            foreach (String json in new[]
            {
                "", "x", "[]",
                @"{ ""id"": ""a"", ""title"": ""A"" }",
                @"{ ""id"": ""a"", ""title"": ""A"", ""file"": [] }",
                @"{ ""id"": ""a"", ""id"": ""b"", ""title"": ""A"", ""registry"": [ { ""key"": ""HKLM\\SOFTWARE\\C"", ""name"": ""N"", ""delete"": true } ] }",
                @"{ ""id"": ""a"", ""title"": ""A"", ""registry"": [ { ""key"": ""HKLM\\SOFTWARE\\C"", ""name"": ""N"" } ] }",
                @"{ ""id"": ""a"", ""title"": ""A"", ""registry"": [ { ""key"": ""HKLM\\SOFTWARE\\C"", ""name"": ""N"", ""delete"": true, ""data"": 1, ""type"": ""dword"" } ] }",
                @"{ ""id"": ""a"", ""title"": ""A"", ""registry"": [ { ""key"": ""HKLM\\SOFTWARE\\C"", ""name"": ""N"", ""delete"": ""true"" } ] }",
                @"{ ""id"": ""a"", ""title"": ""A"", ""registry"": [ { ""key"": ""HKLM\\SOFTWARE\\C"", ""name"": ""N"", ""type"": ""binary"", ""data"": ""00"" } ] }",
                @"{ ""id"": ""a"", ""title"": ""A"", ""registry"": [ { ""key"": ""HKLM\\SOFTWARE\\C"", ""name"": ""N"", ""type"": ""dword"", ""data"": 4294967296 } ] }",
                @"{ ""id"": ""a"", ""title"": ""A"", ""registry"": [ { ""key"": ""HKLM\\SOFTWARE\\C"", ""name"": ""N"", ""type"": ""string"", ""data"": [""x""] } ] }"
            })
                Assert.ThrowsException<FormatException>(() => Parse(json), json);
        }

        [TestMethod]
        public void Problems_EachRule()
        {
            Assert.AreEqual(0, HotfixPolicy.Problems(Valid()).Count);
            Action<Action<HotfixManifest>, String> refused = (change, why) =>
            {
                HotfixManifest m = Valid();
                change(m);
                Assert.AreEqual(1, HotfixPolicy.Problems(m).Count, why);
            };
            foreach (String id in new[] { "", "..", "a/b", "a b", "-a", "CON", "a.", new String('a', 65) }) refused(m => m.Id = id, id);
            refused(m => m.Title = " ", "title");
            refused(m => m.Files.Clear(), "nothing to do");
            refused(m => m.Services.Add("RpcSs"), "service of Windows");
            refused(m => m.Services.Add("a\"b"), "service name");
            refused(m => { m.Services.Add("a"); m.Services.Add("A"); }, "service twice");
            refused(m => m.Files[0].Source = "sub\\example.dll", "source in a folder");
            refused(m => m.Files[0].Source = "hotfix.json", "the manifest itself");
            refused(m => m.Files[0].Sha256 = "12", "hash");
            refused(m => m.Files[0].Publisher = "", "program without publisher");
            refused(m => { m.Files[0].Source = "a.txt"; m.Files[0].Publisher = ""; }, "program by its destination");
            refused(m => m.Files[0].ExpectedVersions.Add("1.x"), "version");
            refused(m => m.Files.Add(new HotfixFile { Source = "b.dll", Destination = @"C:\Program Files\contoso\EXAMPLE.dll", Sha256 = Hash, Publisher = "Contoso Ltd." }), "same destination");
            refused(m => m.Registry.Add(new HotfixRegistryValue { Key = @"HKCU\Software\Contoso", Name = "a" }), "HKCU");
            refused(m => m.Registry.Add(new HotfixRegistryValue { Key = @"HKLM\SOFTWARE\Contoso", Name = "a", View = 16 }), "view");
        }

        [TestMethod]
        public void ResolveDestination_OnlyPlainLocalPaths()
        {
            String problem;
            Assert.AreEqual(@"C:\Program Files (x86)\Contoso\a.dll", HotfixPolicy.ResolveDestination(@"%programfiles(X86)%\Contoso\a.dll", HotfixPolicy.UsualVariable, out problem));
            Assert.AreEqual(@"D:\Apps\a.b\c", HotfixPolicy.ResolveDestination(@"D:\Apps\a.b\c", HotfixPolicy.UsualVariable, out problem));
            foreach (String bad in new[]
            {
                null, "", "a.txt", @"C:a.txt", @"C:\", Unc, new String((char)0x5C, 2) + @"?\C:\a.txt", @"%TEMP%\a.txt", @"%windir%", @"%windir%a\b", @"C:\%TEMP%\a.txt",
                @"C:\a\..\b.txt", @"C:\a\.\b", @"C:\a\\b", @"C:\a\b\", @"C:\a\b.txt:stream", @"C:\a/b", @"C:\a\NUL", @"C:\com1.txt\b", @"C:\a\b.", @"C:\a \b", @"C:\a\*", "C:\\a\\b\n",
                @"C:\PROGRA~1\a.txt", @"%windir%\LiteDeploy\a.txt", @"c:\WINDOWS\litedeploy\hotfixes\a", @"C:\Windows\LiteDeploy"
            })
            {
                Assert.IsNull(HotfixPolicy.ResolveDestination(bad, HotfixPolicy.UsualVariable, out problem), bad);
                Assert.IsNotNull(problem, bad);
            }
            Assert.IsNotNull(HotfixPolicy.ResolveDestination(@"%windir%\LiteDeployOther\a", HotfixPolicy.UsualVariable, out problem));
        }

        [TestMethod]
        public void Registry_KeysAndSecretNames()
        {
            String problem;
            Assert.AreEqual(@"SOFTWARE\Contoso", HotfixPolicy.SubKey(@"HKEY_LOCAL_MACHINE\SOFTWARE\Contoso", out problem));
            foreach (String bad in new[] { null, @"SOFTWARE\Contoso", @"HKCU\Software\a", @"HKLM\SAM\SAM", @"hklm\security\Policy", @"HKLM\SOFTWARE", @"HKLM\SOFTWARE\\a", @"HKLM\SOFTWARE\a\", @"HKLM\BCD00000000\a" })
                Assert.IsNull(HotfixPolicy.SubKey(bad, out problem), bad);

            foreach (String name in new[] { "Password", "UninstallPwd", "ClientSecret", "API_Key", "AuthToken", "MotDePasse", "Passphrase" })
            {
                Assert.IsTrue(HotfixPolicy.LooksSecret(new HotfixRegistryValue { Name = name, Value = HotfixPolicy.MakeData("string", new[] { "x" }, out problem) }), name);
                Assert.IsTrue(HotfixPolicy.LooksSecret(new HotfixRegistryValue { Name = name }), name);
            }
            Assert.IsFalse(HotfixPolicy.LooksSecret(new HotfixRegistryValue { Name = "DisablePasswordReveal", Value = HotfixPolicy.MakeData("dword", new[] { "1" }, out problem) }));
            Assert.IsFalse(HotfixPolicy.LooksSecret(new HotfixRegistryValue { Name = "KeyboardLayout", Value = HotfixPolicy.MakeData("string", new[] { "x" }, out problem) }));
        }

        [TestMethod]
        public void IdFrom_PublisherOf()
        {
            Assert.AreEqual("mise-a-jour-du-client-2", HotfixPolicy.IdFrom(" Mise \u00E0 jour du client (2) "));
            Assert.AreEqual("", HotfixPolicy.IdFrom("???"));
            Assert.AreEqual("Contoso, Ltd.", HotfixPolicy.PublisherOf("CN=Contoso, O=\"Contoso, Ltd.\", L=Paris, C=FR"));
            Assert.AreEqual("Contoso", HotfixPolicy.PublisherOf("CN=\"a\", O=Contoso, C=FR"));
            Assert.AreEqual("", HotfixPolicy.PublisherOf("CN=Contoso"));
        }

        // ---- Worker command line ---------------------------------------------------------------

        [TestMethod]
        public void Arguments_WrittenThenRead_AndRefused()
        {
            HotfixRequest r;
            String line = HotfixPolicy.WorkerArguments(new HotfixRequest { Action = "apply", Id = "example-fix", ManifestSha256 = Hash, AllowServers = true });
            Assert.IsNull(HotfixPolicy.ParseArguments(line.Split(' '), out r));
            Assert.AreEqual("example-fix", r.Id);
            Assert.IsTrue(r.AllowServers);
            Assert.IsFalse(r.AllowDomainControllers);
            foreach (String bad in new[] { "hotfix", "hotfix run --id a --manifest-sha256 " + Hash, "hotfix apply --id a", "hotfix apply --id .. --manifest-sha256 " + Hash,
                "hotfix apply --id a --manifest-sha256 12", "hotfix apply --id a --manifest-sha256 " + Hash + " --force" })
                Assert.IsNotNull(HotfixPolicy.ParseArguments(bad.Split(' '), out r), bad);
            Assert.ThrowsException<ArgumentException>(() => HotfixPolicy.WorkerArguments(new HotfixRequest { Action = "apply", Id = "a b", ManifestSha256 = Hash }));
        }

        [TestMethod]
        public void ServerGuard_ApplyAndUndo_NotCheck()
        {
            Assert.AreEqual(ServerDecision.RefusedServer, ServerPolicy.Decide(HotfixPolicy.GuardCommand("apply"), ServerPolicy.ProductServer, false, false));
            Assert.AreEqual(ServerDecision.RefusedServer, ServerPolicy.Decide(HotfixPolicy.GuardCommand("undo"), ServerPolicy.ProductServer, false, false));
            Assert.AreEqual(ServerDecision.RefusedDomainController, ServerPolicy.Decide(HotfixPolicy.GuardCommand("apply"), ServerPolicy.ProductDomainController, true, false));
            Assert.AreEqual(ServerDecision.Allowed, ServerPolicy.Decide(HotfixPolicy.GuardCommand("check"), ServerPolicy.ProductServer, false, false));
        }

        [TestMethod]
        public void Confirmed_OnlyTheSameBytesAndId()
        {
            byte[] bytes = Valid().ToBytes();
            HotfixRequest r = new HotfixRequest { Id = "example-fix", ManifestSha256 = HotfixLibrary.Hash(bytes) };
            Assert.AreEqual("Example", HotfixRunner.Confirmed(bytes, r).Title);
            Assert.ThrowsException<InvalidOperationException>(() => HotfixRunner.Confirmed(bytes.Concat(new byte[] { 32 }).ToArray(), r));
            Assert.ThrowsException<InvalidOperationException>(() => HotfixRunner.Confirmed(null, r));
            Assert.ThrowsException<InvalidOperationException>(() => HotfixRunner.Confirmed(bytes, new HotfixRequest { Id = "other", ManifestSha256 = r.ManifestSha256 }));
        }

        // ---- Engine ------------------------------------------------------------------------------

        /// <summary>A disk in a temporary folder: C:\x\y is &lt;folder&gt;/C/x/y.</summary>
        sealed class Disk : IHotfixFiles, IDisposable
        {
            readonly String folder = Path.Combine(Path.GetTempPath(), "LiteDeploy.Hotfix." + Guid.NewGuid().ToString("N"));
            public readonly HashSet<String> InUse = new HashSet<String>(), Links = new HashSet<String>(), Protected = new HashSet<String>();
            public readonly Dictionary<String, String> Versions = new Dictionary<String, String>();
            /// <summary>Target, then source (null: deletion), in order.</summary>
            public readonly List<KeyValuePair<String, String>> AtRestart = new List<KeyValuePair<String, String>>();
            public DateTime LastBoot { get; set; }

            public Disk() { LastBoot = DateTime.UtcNow.AddHours(-1); }
            public void Dispose() { Directory.Delete(folder, true); }
            String Real(String path) { return Path.Combine(folder, path.Replace(":", "").Replace('\\', Path.DirectorySeparatorChar)); }

            public String Text(String path) { return File.Exists(Real(path)) ? File.ReadAllText(Real(path)) : null; }
            public void Text(String path, String text) { Directory.CreateDirectory(Path.GetDirectoryName(Real(path))); File.WriteAllText(Real(path), text); }
            public bool Exists(String path) { return Directory.Exists(Real(path)); }
            public List<String> Leftovers() { return Directory.GetFiles(folder, "*.new", SearchOption.AllDirectories).ToList(); }

            public void Restart()
            {
                InUse.Clear();
                foreach (KeyValuePair<String, String> p in AtRestart)
                {
                    if (p.Value != null && !File.Exists(Real(p.Value))) continue;
                    File.Delete(Real(p.Key));
                    if (p.Value != null) File.Move(Real(p.Value), Real(p.Key));
                }
                AtRestart.Clear();
                // Later than what came before, earlier than what follows
                System.Threading.Thread.Sleep(20);
                LastBoot = DateTime.UtcNow;
                System.Threading.Thread.Sleep(20);
            }

            public String Hash(String path) { return File.Exists(Real(path)) ? HotfixLibrary.Hash(File.ReadAllBytes(Real(path))) : null; }
            public String Version(String path) { String v; return Versions.TryGetValue(Text(path), out v) ? v : null; }
            public String PathProblem(String path) { return Links.Contains(path) ? "link refused" : null; }
            public void Copy(String source, String target, String like) { Text(target, Text(source)); }

            public bool Replace(String staged, String target)
            {
                if (InUse.Contains(target)) return false;
                if (Protected.Contains(target)) throw new IOException("Access denied");
                File.Delete(Real(target));
                File.Move(Real(staged), Real(target));
                return true;
            }

            public void ReplaceAtRestart(String staged, String target) { AtRestart.Add(new KeyValuePair<String, String>(target, staged)); }
            public bool Delete(String path) { if (InUse.Contains(path)) return false; if (File.Exists(Real(path))) File.Delete(Real(path)); return true; }
            public void DeleteAtRestart(String path) { AtRestart.Add(new KeyValuePair<String, String>(path, null)); }
            public byte[] Read(String path) { return File.Exists(Real(path)) ? File.ReadAllBytes(Real(path)) : null; }
            public void Write(String path, byte[] content) { File.WriteAllBytes(Real(path), content); }
            public void CreateProtectedFolder(String path) { Directory.CreateDirectory(Real(path)); }
            public void DeleteFolder(String path) { if (Directory.Exists(Real(path))) Directory.Delete(Real(path), true); }
        }

        sealed class Registry : IHotfixRegistry
        {
            public readonly Dictionary<String, HotfixData> Values = new Dictionary<String, HotfixData>();
            public readonly HashSet<String> Keys = new HashSet<String> { "SOFTWARE" };
            public String Refused;

            public HotfixData Read(int view, String subKey, String name) { HotfixData d; return Values.TryGetValue(subKey + "|" + name, out d) ? d : null; }

            public void Write(int view, String subKey, String name, HotfixData data)
            {
                if (name == Refused) throw new UnauthorizedAccessException("Access denied");
                foreach (String k in MissingKeys(view, subKey)) Keys.Add(k);
                Values[subKey + "|" + name] = data;
            }

            public void Delete(int view, String subKey, String name) { Values.Remove(subKey + "|" + name); }

            public List<String> MissingKeys(int view, String subKey)
            {
                String[] parts = subKey.Split('\\');
                return Enumerable.Range(1, parts.Length).Select(n => String.Join("\\", parts.Take(n))).Where(k => !Keys.Contains(k)).ToList();
            }

            public void DeleteEmptyKey(int view, String subKey)
            {
                if (!Values.Keys.Any(k => k.StartsWith(subKey + "|")) && !Keys.Any(k => k.StartsWith(subKey + "\\"))) Keys.Remove(subKey);
            }
        }

        sealed class Services : IHotfixServices
        {
            public readonly Dictionary<String, bool> Running = new Dictionary<String, bool> { { "Main", true }, { "Child", true }, { "Idle", false } };
            public readonly List<String> Log = new List<String>();
            /// <summary>Number of the next starts of Main that fail.</summary>
            public int FailStarts;

            public bool IsRunning(String name) { if (!Running.ContainsKey(name)) throw new InvalidOperationException("No service " + name); return Running[name]; }
            public List<String> RunningDependents(String name) { return name == "Main" && Running["Child"] ? new List<String> { "Child" } : new List<String>(); }
            public void Stop(String name) { Running[name] = false; Log.Add("-" + name); }

            public void Start(String name)
            {
                if (name == "Main" && FailStarts > 0) { FailStarts--; throw new InvalidOperationException("Main does not start"); }
                Running[name] = true;
                Log.Add("+" + name);
            }
        }

        const String Work = @"C:\Windows\LiteDeploy\work\Hotfix\fix", Backup = @"C:\Windows\LiteDeploy\hotfixes\fix";
        const String A = @"C:\Program Files\Contoso\a.txt", B = @"C:\Program Files\Contoso\b.txt", Key = @"SOFTWARE\Contoso\New";

        sealed class Computer : IDisposable
        {
            public readonly Disk Disk = new Disk();
            public readonly Registry Registry = new Registry();
            public readonly Services Services = new Services();
            public readonly HotfixManifest Manifest = new HotfixManifest { Id = "fix", Title = "Fix" };
            public String BadSignature;

            /// <summary>a.txt and b.txt "old", replaced by "new"; one registry value in a key that does not exist.</summary>
            public Computer()
            {
                foreach (String name in new[] { "a.txt", "b.txt" })
                {
                    Disk.Text(@"C:\Program Files\Contoso\" + name, "old " + name);
                    Received(name, "new " + name);
                }
                String problem;
                Manifest.Registry.Add(new HotfixRegistryValue { Key = @"HKLM\" + Key, Name = "Level", Value = HotfixPolicy.MakeData("dword", new[] { "1" }, out problem) });
                Manifest.Services.Add("Main");
                Manifest.Services.Add("Idle");
            }

            public void Received(String name, String text)
            {
                Disk.Text(Work + "\\" + name, text);
                Manifest.Files.RemoveAll(f => f.Source == name);
                Manifest.Files.Insert(name == "a.txt" ? 0 : Manifest.Files.Count, new HotfixFile { Source = name, Destination = @"%ProgramFiles%\Contoso\" + name, Sha256 = Disk.Hash(Work + "\\" + name) });
            }

            public HotfixOutcome Run(String action)
            {
                Assert.AreEqual(0, HotfixPolicy.Problems(Manifest).Count, String.Join(" ", HotfixPolicy.Problems(Manifest)));
                HotfixEngine e = new HotfixEngine(Manifest, Work, Backup, Disk, Registry, Services, HotfixPolicy.UsualVariable, (p, f) => BadSignature, t => { });
                return action == "apply" ? e.Apply() : action == "undo" ? e.Undo() : e.Check();
            }

            public void Is(HotfixOutcome o, bool ok, String state)
            {
                Assert.AreEqual(ok, o.Ok, o.Message);
                Assert.AreEqual(state, o.State, o.Message);
                Assert.AreEqual(state, Run("check").State);
            }

            public void IsUntouched()
            {
                Assert.AreEqual("old a.txt", Disk.Text(A));
                Assert.AreEqual("old b.txt", Disk.Text(B));
                Assert.AreEqual(0, Registry.Values.Count);
                Assert.AreEqual(1, Registry.Keys.Count, "created keys removed");
                Assert.AreEqual(0, Disk.Leftovers().Count);
                Assert.IsTrue(Services.Running["Main"] && Services.Running["Child"] && !Services.Running["Idle"], "services as before");
            }

            public void Dispose() { Disk.Dispose(); }
        }

        [TestMethod]
        public void Engine_ApplyThenUndo_BackAsBefore()
        {
            using (Computer c = new Computer())
            {
                c.Is(c.Run("check"), true, HotfixPolicy.StateNotApplied);
                c.Is(c.Run("apply"), true, HotfixPolicy.StateApplied);
                Assert.AreEqual("new a.txt", c.Disk.Text(A));
                Assert.AreEqual("new b.txt", c.Disk.Text(B));
                Assert.AreEqual("dword 1", c.Registry.Values[Key + "|Level"].ToString());
                Assert.AreEqual("-Child,-Main,+Main,+Child", String.Join(",", c.Services.Log), "stopped in order, started in the reverse order, the idle one left alone");
                Assert.AreEqual(0, c.Disk.Leftovers().Count);

                c.Services.Log.Clear();
                c.Is(c.Run("apply"), true, HotfixPolicy.StateApplied);
                Assert.AreEqual(0, c.Services.Log.Count, "already applied: nothing is stopped");

                c.Is(c.Run("undo"), true, HotfixPolicy.StateNotApplied);
                c.IsUntouched();
                Assert.IsFalse(c.Disk.Exists(Backup));
                Assert.IsFalse(c.Run("undo").Ok, "nothing recorded any more");
            }
        }

        [TestMethod]
        public void Engine_FailurePartWay_PutBack()
        {
            using (Computer c = new Computer())
            {
                c.Disk.Protected.Add(B);
                c.Is(c.Run("apply"), false, HotfixPolicy.StateNotApplied);
                c.IsUntouched();
                Assert.IsFalse(c.Disk.Exists(Backup), "nothing left to undo");

                c.Disk.Protected.Clear();
                c.Registry.Refused = "Level";
                c.Is(c.Run("apply"), false, HotfixPolicy.StateNotApplied);
                c.IsUntouched();

                c.Registry.Refused = null;
                c.Services.FailStarts = 1;
                HotfixOutcome o = c.Run("apply");
                c.Is(o, false, HotfixPolicy.StateNotApplied);
                StringAssert.Contains(o.Message, "Main does not start");
                c.IsUntouched();
            }
        }

        [TestMethod]
        public void Engine_BadFileSignatureServiceOrLink_NothingChanged()
        {
            using (Computer c = new Computer())
            {
                c.BadSignature = "signature Invalid";
                c.Is(c.Run("apply"), false, HotfixPolicy.StateNotApplied);
                c.BadSignature = null;
                c.Disk.Text(Work + @"\b.txt", "other");
                c.Is(c.Run("apply"), false, HotfixPolicy.StateNotApplied);
                c.Received("b.txt", "new b.txt");
                c.Disk.Links.Add(B);
                Assert.ThrowsException<InvalidOperationException>(() => c.Run("apply"));
                c.Disk.Links.Clear();
                c.Manifest.Services.Add("Absent");
                Assert.ThrowsException<InvalidOperationException>(() => c.Run("apply"));
                c.IsUntouched();
                Assert.AreEqual(0, c.Services.Log.Count);
                Assert.IsFalse(c.Disk.Exists(Backup));
            }
        }

        [TestMethod]
        public void Engine_FileInUse_PendingUntilTheRestart()
        {
            using (Computer c = new Computer())
            {
                c.Disk.InUse.Add(A);
                c.Is(c.Run("apply"), true, HotfixPolicy.StatePendingRestart);
                Assert.AreEqual("old a.txt", c.Disk.Text(A));
                Assert.AreEqual("new b.txt", c.Disk.Text(B));
                c.Is(c.Run("apply"), true, HotfixPolicy.StatePendingRestart);
                Assert.AreEqual(1, c.Disk.AtRestart.Count, "not asked twice");
                c.Disk.Restart();
                Assert.AreEqual("new a.txt", c.Disk.Text(A));
                c.Is(c.Run("check"), true, HotfixPolicy.StateApplied);

                // The file of the hotfix is now in use: put back at the next restart, and no apply before it
                c.Disk.InUse.Add(A);
                c.Is(c.Run("undo"), true, HotfixPolicy.StatePendingRestart);
                c.Is(c.Run("apply"), false, HotfixPolicy.StatePendingRestart);
                c.Disk.Restart();
                c.Is(c.Run("check"), true, HotfixPolicy.StateNotApplied);
                c.IsUntouched();
                Assert.IsTrue(c.Run("undo").Ok);
                Assert.IsFalse(c.Disk.Exists(Backup));
            }
        }

        [TestMethod]
        public void Engine_UndoOrFailureBeforeTheRestart_NothingReplacedAfterIt()
        {
            using (Computer c = new Computer())
            {
                c.Disk.InUse.Add(A);
                Assert.IsTrue(c.Run("apply").Ok);
                c.Is(c.Run("undo"), true, HotfixPolicy.StateNotApplied);
                c.Disk.Restart();
                c.IsUntouched();
            }
            using (Computer c = new Computer())
            {
                c.Disk.InUse.Add(A);
                c.Disk.Protected.Add(B);
                c.Is(c.Run("apply"), false, HotfixPolicy.StateNotApplied);
                c.Disk.Restart();
                c.IsUntouched();
            }
        }

        [TestMethod]
        public void Engine_PendingThatTheRestartDidNotDo_NotAppliedAgain()
        {
            using (Computer c = new Computer())
            {
                c.Disk.InUse.Add(A);
                Assert.IsTrue(c.Run("apply").Ok);
                c.Disk.AtRestart.Clear();
                c.Disk.Restart();
                c.Is(c.Run("check"), true, HotfixPolicy.StateNotApplied);
                c.Is(c.Run("apply"), true, HotfixPolicy.StateApplied);
                c.Is(c.Run("undo"), true, HotfixPolicy.StateNotApplied);
                c.IsUntouched();
            }
        }

        [TestMethod]
        public void Engine_ProductAbsentOrOtherVersion_NotApplicable()
        {
            using (Computer c = new Computer())
            {
                c.Manifest.Files[0].ExpectedVersions.Add("1.2");
                c.Disk.Versions["old a.txt"] = "1.3.0.0";
                c.Is(c.Run("apply"), false, HotfixPolicy.StateNotApplicable);
                c.IsUntouched();
                c.Disk.Versions["old a.txt"] = "1.2.0.0";
                c.Is(c.Run("check"), true, HotfixPolicy.StateNotApplied);
                c.Disk.Delete(A);
                c.Is(c.Run("apply"), false, HotfixPolicy.StateNotApplicable);

                // Created when missing, and deleted by the undo
                c.Manifest.Files[0].CreateIfMissing = true;
                c.Is(c.Run("apply"), true, HotfixPolicy.StateApplied);
                Assert.AreEqual("new a.txt", c.Disk.Text(A));
                c.Is(c.Run("undo"), true, HotfixPolicy.StateNotApplied);
                Assert.IsNull(c.Disk.Text(A));
            }
        }

        [TestMethod]
        public void Engine_ChangedSince_UndoAndApplyRefused()
        {
            using (Computer c = new Computer())
            {
                Assert.IsTrue(c.Run("apply").Ok);
                c.Disk.Text(A, "product updated");
                c.Is(c.Run("undo"), false, HotfixPolicy.StateChanged);
                Assert.AreEqual("new b.txt", c.Disk.Text(B), "all or nothing");
                c.Is(c.Run("apply"), false, HotfixPolicy.StateChanged);
                Assert.AreEqual("product updated", c.Disk.Text(A));

                // Its version is an expected one: replaced, and the undo gives this version back
                c.Disk.Versions["product updated"] = "2.0.0.0";
                c.Manifest.Files[0].ExpectedVersions.Add("2.0");
                c.Is(c.Run("apply"), true, HotfixPolicy.StateApplied);
                Assert.IsTrue(c.Run("undo").Ok);
                Assert.AreEqual("product updated", c.Disk.Text(A));
                Assert.AreEqual("old b.txt", c.Disk.Text(B));
            }
        }

        [TestMethod]
        public void Engine_NewerVersionOfTheHotfix_UndoGivesTheFirstFileBack()
        {
            using (Computer c = new Computer())
            {
                Assert.IsTrue(c.Run("apply").Ok);
                c.Received("a.txt", "newer a.txt");
                c.Is(c.Run("check"), true, HotfixPolicy.StateNotApplied);

                // A failure goes back to the version just before, still undoable
                c.Services.FailStarts = 1;
                Assert.IsFalse(c.Run("apply").Ok);
                Assert.AreEqual("new a.txt", c.Disk.Text(A));

                c.Is(c.Run("apply"), true, HotfixPolicy.StateApplied);
                Assert.AreEqual("newer a.txt", c.Disk.Text(A));
                c.Is(c.Run("undo"), true, HotfixPolicy.StateNotApplied);
                c.IsUntouched();
            }
        }

        [TestMethod]
        public void Engine_RegistryValueReplacedAndDeleted_Undone()
        {
            using (Computer c = new Computer())
            {
                String problem;
                c.Manifest.Files.Clear();
                c.Manifest.Registry.Add(new HotfixRegistryValue { Key = @"HKLM\SOFTWARE\Contoso", Name = "Old" });
                HotfixData level = HotfixPolicy.MakeData("string", new[] { "a\u0001b" }, out problem), old = new HotfixData { Type = HotfixPolicy.Binary, Data = new[] { "00FF" } };
                c.Registry.Write(64, Key, "Level", level);
                c.Registry.Write(64, @"SOFTWARE\Contoso", "Old", old);
                c.Is(c.Run("apply"), true, HotfixPolicy.StateApplied);
                Assert.AreEqual(1, c.Registry.Values.Count);
                c.Is(c.Run("undo"), true, HotfixPolicy.StateNotApplied);
                Assert.IsTrue(level.SameAs(c.Registry.Values[Key + "|Level"]));
                Assert.IsTrue(old.SameAs(c.Registry.Values[@"SOFTWARE\Contoso|Old"]));
                Assert.AreEqual(3, c.Registry.Keys.Count);
            }
        }

        // ---- LiteDeploy side ------------------------------------------------------------------------

        [TestMethod]
        public void Library_CreateThenList()
        {
            String root = Path.Combine(Path.GetTempPath(), "LiteDeploy.Hotfix." + Guid.NewGuid().ToString("N"));
            try
            {
                Assert.AreEqual(0, HotfixLibrary.List(root).Count);
                Directory.CreateDirectory(root);
                String file = Path.Combine(root, "example.cfg");
                File.WriteAllText(file, "x");
                Func<HotfixManifest> make = () =>
                {
                    HotfixManifest m = new HotfixManifest { Id = "example", Title = "Example" };
                    m.Files.Add(new HotfixFile { Source = "example.cfg", Destination = @"%ProgramData%\Contoso\example.cfg" });
                    return m;
                };
                HotfixLibrary.Create(root, make(), file);
                Hotfix h = HotfixLibrary.List(root).Single();
                Assert.IsNull(h.Error);
                Assert.AreEqual(1, HotfixLibrary.Describe(h.Manifest).Count);
                Assert.ThrowsException<IOException>(() => HotfixLibrary.Create(root, make(), file), "exists");
                HotfixManifest refused = make();
                refused.Id = "refused";
                refused.Files[0].Destination = Unc;
                Assert.ThrowsException<FormatException>(() => HotfixLibrary.Create(root, refused, file));
                Assert.IsFalse(Directory.Exists(Path.Combine(root, "refused")));

                File.Delete(Path.Combine(h.Folder, "example.cfg"));
                Assert.IsNull(HotfixLibrary.List(root).Single().Manifest, "a file is missing");
                Directory.Move(h.Folder, Path.Combine(root, "renamed"));
                Assert.IsNotNull(HotfixLibrary.List(root).Single().Error);
            }
            finally { Directory.Delete(root, true); }
        }

        [TestMethod]
        public void StateStore_KeepsTheKnownState_AndWaves()
        {
            String path = Path.Combine(Path.GetTempPath(), "LiteDeploy.Hotfix." + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                HotfixStateStore store = new HotfixStateStore(path);
                Assert.AreEqual(0, store.Of("a").Count);
                store.Set(new HotfixState { Hotfix = "a", Manifest = Hash, Computer = "PC01", State = HotfixPolicy.StateApplied, Ok = true, Date = new DateTime(2026, 1, 2, 3, 4, 5), Message = "a\u0001b" });
                store.Set(new HotfixState { Hotfix = "A", Manifest = "other", Computer = "pc01", Message = "cannot be reached", Date = DateTime.Now });
                HotfixState s = new HotfixStateStore(path).Of("a").Single();
                Assert.AreEqual(HotfixPolicy.StateApplied, s.State, "not reached: the known state stays");
                Assert.AreEqual("cannot be reached", s.Message);
                Assert.IsTrue(HotfixStateStore.IsTested(store.Of("a"), Hash));
                Assert.IsFalse(HotfixStateStore.IsTested(store.Of("a"), "other"), "the manifest changed");
                Assert.IsFalse(HotfixStateStore.NeedsTestFirst(5, false));
                Assert.IsTrue(HotfixStateStore.NeedsTestFirst(6, false));
                Assert.IsFalse(HotfixStateStore.NeedsTestFirst(6, true));
            }
            finally { File.Delete(path); }
        }
    }
}
