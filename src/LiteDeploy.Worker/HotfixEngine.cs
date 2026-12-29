// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    HotfixEngine.cs
// Author:  LiteDeploy contributors
// Date:    2026-12-29
// Purpose: Checks, applies and undoes a hotfix on this computer (worker): state
//          of its files and registry values, backup of what it replaces, steps
//          back when one fails, replacement at the next restart of a file in
//          use, and undo from the backup. The disk, the registry and the
//          services are reached through interfaces (HotfixSystem.cs), so that
//          the whole logic runs in the tests on temporary folders.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace LiteDeploy.Worker
{
    /// <summary>The disk, for HotfixEngine. Paths are full Windows paths.</summary>
    internal interface IHotfixFiles
    {
        /// <summary>SHA256 of a file; null when it does not exist.</summary>
        string Hash(string path);
        /// <summary>File version "1.2.3.4"; null when the file has none.</summary>
        string Version(string path);
        /// <summary>Why this path must not be written (link on the way, not a fixed disk); null when it can be.</summary>
        string PathProblem(string path);
        /// <summary>Copies a file (its folder is created), with the permissions of <paramref name="like"/> when that file exists.</summary>
        void Copy(string source, string target, string like);
        /// <summary>Puts <paramref name="staged"/> in place of <paramref name="target"/> (same folder). False: the target is in use, nothing changed.</summary>
        bool Replace(string staged, string target);
        void ReplaceAtRestart(string staged, string target);
        /// <summary>Deletes a file if it exists. False: it is in use.</summary>
        bool Delete(string path);
        void DeleteAtRestart(string path);
        /// <summary>Content of a small file; null when it does not exist.</summary>
        byte[] Read(string path);
        /// <summary>Writes a small file whole (never half written).</summary>
        void Write(string path, byte[] content);
        /// <summary>Folder readable by SYSTEM and the administrators only.</summary>
        void CreateProtectedFolder(string path);
        void DeleteFolder(string path);
        /// <summary>Last start of Windows, UTC.</summary>
        DateTime LastBoot { get; }
    }

    /// <summary>HKEY_LOCAL_MACHINE, for HotfixEngine.</summary>
    internal interface IHotfixRegistry
    {
        /// <summary>The value; null when it does not exist. Throws for a type that cannot be put back.</summary>
        HotfixData Read(int view, string subKey, string name);
        void Write(int view, string subKey, string name, HotfixData data);
        void Delete(int view, string subKey, string name);
        /// <summary>The keys of this path that do not exist, the highest one first.</summary>
        List<string> MissingKeys(int view, string subKey);
        /// <summary>Deletes a key that has no value and no sub-key.</summary>
        void DeleteEmptyKey(int view, string subKey);
    }

    /// <summary>The Windows services, for HotfixEngine.</summary>
    internal interface IHotfixServices
    {
        /// <summary>Throws when there is no such service.</summary>
        bool IsRunning(string name);
        /// <summary>The running services that need this one, in the order they must be stopped.</summary>
        List<string> RunningDependents(string name);
        void Stop(string name);
        void Start(string name);
    }

    /// <summary>What LiteDeploy changed on this computer for one hotfix, to undo it (state.xml, next to the backups).</summary>
    internal sealed class HotfixRecord
    {
        public sealed class FileEntry
        {
            public string Path;
            /// <summary>SHA256 put, and SHA256 before (null: there was no file); the previous content is in "&lt;sha256&gt;.bak".</summary>
            public string Ours, Original;
            /// <summary>HotfixPolicy.Apply or Undo when the replacement waits for a restart since <see cref="Since"/>, else null.</summary>
            public string Pending;
            public DateTime Since;
        }

        public sealed class ValueEntry
        {
            public int View;
            public string SubKey, Name;
            /// <summary>null: no value.</summary>
            public HotfixData Ours, Original;
            /// <summary>Keys created for this value, the highest one first.</summary>
            public List<string> CreatedKeys = new List<string>();
        }

        public List<string> Services = new List<string>();
        public List<FileEntry> Files = new List<FileEntry>();
        public List<ValueEntry> Values = new List<ValueEntry>();

        public FileEntry File(string path) { return Files.FirstOrDefault(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase)); }

        public ValueEntry Value(int view, string subKey, string name)
        {
            return Values.FirstOrDefault(v => v.View == view && v.SubKey.Equals(subKey, StringComparison.OrdinalIgnoreCase) && v.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        public byte[] ToBytes()
        {
            XElement root = new XElement("hotfix", new XAttribute("version", 1),
                Services.Select(s => new XElement("service", new XAttribute("name", Encode(s)))),
                Files.Select(f => new XElement("file", new XAttribute("path", Encode(f.Path)), new XAttribute("ours", f.Ours),
                    f.Original == null ? null : new XAttribute("original", f.Original),
                    f.Pending == null ? null : new XAttribute("pending", f.Pending),
                    f.Pending == null ? null : new XAttribute("since", f.Since.ToString("o", CultureInfo.InvariantCulture)))),
                Values.Select(v => new XElement("value", new XAttribute("view", v.View), new XAttribute("key", Encode(v.SubKey)), new XAttribute("name", Encode(v.Name)),
                    Data("ours", v.Ours), Data("original", v.Original),
                    v.CreatedKeys.Select(k => new XElement("created", new XAttribute("key", Encode(k)))))));
            return new UTF8Encoding(false).GetBytes(new XDocument(root).ToString());
        }

        public static HotfixRecord Parse(byte[] bytes)
        {
            XElement root = XElement.Parse(Encoding.UTF8.GetString(bytes));
            if ((string)root.Attribute("version") != "1") throw new InvalidDataException("Unknown version of the hotfix state file");
            HotfixRecord r = new HotfixRecord { Services = root.Elements("service").Select(s => Decode((string)s.Attribute("name"))).ToList() };
            foreach (XElement f in root.Elements("file"))
                r.Files.Add(new FileEntry
                {
                    Path = Decode((string)f.Attribute("path")),
                    Ours = (string)f.Attribute("ours"),
                    Original = (string)f.Attribute("original"),
                    Pending = (string)f.Attribute("pending"),
                    Since = f.Attribute("since") == null ? DateTime.MinValue
                        : DateTime.Parse((string)f.Attribute("since"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
                });
            foreach (XElement v in root.Elements("value"))
                r.Values.Add(new ValueEntry
                {
                    View = (int)v.Attribute("view"),
                    SubKey = Decode((string)v.Attribute("key")),
                    Name = Decode((string)v.Attribute("name")),
                    Ours = Data(v.Element("ours")),
                    Original = Data(v.Element("original")),
                    CreatedKeys = v.Elements("created").Select(k => Decode((string)k.Attribute("key"))).ToList()
                });
            return r;
        }

        static XElement Data(string name, HotfixData d)
        {
            return d == null ? null : new XElement(name, new XAttribute("type", d.Type), d.Data.Select(t => new XElement("text", Encode(t))));
        }

        static HotfixData Data(XElement e)
        {
            return e == null ? null : new HotfixData { Type = (string)e.Attribute("type"), Data = e.Elements("text").Select(t => Decode(t.Value)).ToArray() };
        }

        // A registry text may hold characters XML refuses
        static string Encode(string s) { return Convert.ToBase64String(Encoding.Unicode.GetBytes(s)); }
        static string Decode(string s) { return Encoding.Unicode.GetString(Convert.FromBase64String(s)); }
    }

    internal sealed class HotfixOutcome
    {
        public bool Ok;
        /// <summary>HotfixPolicy.State*</summary>
        public string State;
        public string Message;
    }

    internal sealed class HotfixEngine
    {
        readonly HotfixManifest manifest;
        readonly string work, backup;
        readonly IHotfixFiles files;
        readonly IHotfixRegistry registry;
        readonly IHotfixServices services;
        readonly Func<string, string> variable;
        readonly Func<string, HotfixFile, string> signatureProblem;
        readonly Action<string> log;

        /// <param name="work">Folder of the received files.</param>
        /// <param name="backup">Folder of the state and the backups of this hotfix.</param>
        /// <param name="variable">Value of a variable of HotfixPolicy.Variables on this computer.</param>
        /// <param name="signatureProblem">Why the signature of a received file is refused; null when it is accepted.</param>
        public HotfixEngine(HotfixManifest manifest, string work, string backup, IHotfixFiles files, IHotfixRegistry registry, IHotfixServices services,
            Func<string, string> variable, Func<string, HotfixFile, string> signatureProblem, Action<string> log)
        {
            this.manifest = manifest;
            this.work = work;
            this.backup = backup;
            this.files = files;
            this.registry = registry;
            this.services = services;
            this.variable = variable;
            this.signatureProblem = signatureProblem;
            this.log = log;
        }

        sealed class Item
        {
            public HotfixFile File;
            public HotfixRegistryValue Value;
            /// <summary>Full path of the file, or key under HKLM.</summary>
            public string Target;
            /// <summary>SHA256 of the file now (null: none).</summary>
            public string Hash;
            public HotfixData Data;
            public HotfixItemState State;
            public string Text { get { return File != null ? Target : Value.Text; } }
        }

        string StatePath { get { return backup + "\\state.xml"; } }
        string BackupPath(string hash) { return backup + "\\" + hash.ToLowerInvariant() + ".bak"; }
        string Staged(string path) { return path + ".ld-" + manifest.Id + ".new"; }

        HotfixRecord LoadRecord()
        {
            byte[] bytes = files.Read(StatePath);
            return bytes == null ? null : HotfixRecord.Parse(bytes);
        }

        // A replacement waiting for a restart that took place since is not waiting any more
        string PendingNow(HotfixRecord.FileEntry r)
        {
            return r == null || r.Pending == null || files.LastBoot > r.Since ? null : r.Pending;
        }

        List<Item> Inspect(HotfixRecord record)
        {
            List<Item> items = new List<Item>();
            foreach (HotfixFile f in manifest.Files)
            {
                string problem;
                string path = HotfixPolicy.ResolveDestination(f.Destination, variable, out problem);
                if (path == null) throw new InvalidOperationException(problem);
                problem = files.PathProblem(path);
                if (problem != null) throw new InvalidOperationException(path + ": " + problem);
                HotfixRecord.FileEntry r = record == null ? null : record.File(path);
                Item item = new Item { File = f, Target = path, Hash = files.Hash(path) };
                string version = item.Hash == null ? null : files.Version(path);
                item.State = HotfixPolicy.FileState(f, item.Hash, version, r == null ? null : r.Ours, r == null ? null : r.Original, PendingNow(r));
                log(path + ": " + item.State + (item.Hash == null ? " (no file)" : version == null ? "" : " (version " + version + ")"));
                items.Add(item);
            }
            foreach (HotfixRegistryValue v in manifest.Registry)
            {
                string problem;
                string key = HotfixPolicy.SubKey(v.Key, out problem);
                if (key == null) throw new InvalidOperationException(problem);
                HotfixRecord.ValueEntry r = record == null ? null : record.Value(v.View, key, v.Name);
                Item item = new Item { Value = v, Target = key, Data = registry.Read(v.View, key, v.Name) };
                item.State = HotfixPolicy.RegistryState(v, item.Data, r != null, r == null ? null : r.Ours, r == null ? null : r.Original);
                log(v.Text + ": " + item.State);
                items.Add(item);
            }
            return items;
        }

        static HotfixOutcome Outcome(bool ok, string state, string message)
        {
            return new HotfixOutcome { Ok = ok, State = state, Message = message };
        }

        /// <summary>The state of the computer; changes nothing.</summary>
        public HotfixOutcome Check()
        {
            return Outcome(true, HotfixPolicy.Overall(Inspect(LoadRecord()).Select(i => i.State)), "OK");
        }

        string StateNow()
        {
            try { return HotfixPolicy.Overall(Inspect(LoadRecord()).Select(i => i.State)); }
            catch (Exception ex) { log(ex.Message); return HotfixPolicy.StateError; }
        }

        // ---- Apply ------------------------------------------------------------------------

        public HotfixOutcome Apply()
        {
            byte[] previousState = files.Read(StatePath);
            HotfixRecord record = previousState == null ? new HotfixRecord() : HotfixRecord.Parse(previousState);
            List<Item> items = Inspect(previousState == null ? null : record);
            string refusal = HotfixPolicy.ApplyRefusal(items.Select(i => i.State));
            string before = HotfixPolicy.Overall(items.Select(i => i.State));
            if (refusal != null) return Outcome(false, before, refusal);
            List<Item> todo = items.Where(i => i.State == HotfixItemState.NotApplied || i.State == HotfixItemState.ChangedReplaceable).ToList();
            if (todo.Count == 0)
                return Outcome(true, before, before == HotfixPolicy.StatePendingRestart ? "Already done: waiting for a restart." : "Already applied.");

            // Everything that can fail without a change comes first: files received, services, backup
            foreach (HotfixFile f in manifest.Files)
            {
                string received = work + "\\" + f.Source;
                if (!HotfixPolicy.Same(files.Hash(received), f.Sha256)) return Outcome(false, before, f.Source + ": missing, or not the file of the manifest (SHA256). Nothing was changed.");
                string bad = signatureProblem(received, f);
                if (bad != null) return Outcome(false, before, f.Source + " refused: " + bad + ". Nothing was changed.");
            }
            foreach (string s in manifest.Services) services.IsRunning(s);

            files.CreateProtectedFolder(backup);
            foreach (string s in manifest.Services)
                if (!record.Services.Contains(s, StringComparer.OrdinalIgnoreCase)) record.Services.Add(s);
            foreach (Item i in todo) Remember(record, i);
            // Written before the first change: an interrupted run (power cut) can still be undone
            files.Write(StatePath, record.ToBytes());

            List<string> stopped = new List<string>();
            int step = 0;
            bool started = false;
            string failure = null;
            try
            {
                StopServices(manifest.Services, stopped);
                started = true;
                for (; step < todo.Count; step++) Put(record, todo[step]);
                files.Write(StatePath, record.ToBytes());
                // A service that no longer starts with the new files: everything is put back
                StartServices(stopped);
            }
            catch (Exception ex) { failure = ex.Message; }

            if (failure == null)
            {
                string state = StateNow();
                return Outcome(state == HotfixPolicy.StateApplied || state == HotfixPolicy.StatePendingRestart, state,
                    state == HotfixPolicy.StatePendingRestart ? "Applied; a file in use is replaced at the next restart." : "Applied.");
            }

            log("Failed: " + failure);
            List<string> left = new List<string>();
            try
            {
                if (started) StopServices(manifest.Services, stopped);
            }
            catch (Exception ex) { log(ex.Message); }
            // A registry value may have been written before its step failed; a file was not replaced
            foreach (int done in HotfixPolicy.RollbackOrder(step < todo.Count && todo[step].File == null && started ? step + 1 : step))
            {
                try { if (!PutBack(record, todo[done])) left.Add(todo[done].Text + " (at the next restart)"); }
                catch (Exception ex) { left.Add(todo[done].Text + " (" + ex.Message + ")"); }
            }
            string services2 = TryStartServices(stopped);
            try
            {
                // Something could not be put back: the state and the backups stay, for Undo
                if (left.Count > 0) files.Write(StatePath, record.ToBytes());
                else if (previousState != null) files.Write(StatePath, previousState);
                else files.DeleteFolder(backup);
            }
            catch (Exception ex) { log(ex.Message); }
            return Outcome(false, left.Count > 0 && StateNow() != HotfixPolicy.StatePendingRestart ? HotfixPolicy.StateError : StateNow(),
                failure + " " + (left.Count == 0 ? "What was changed was put back." : "Not put back: " + string.Join("; ", left) + ".") + services2);
        }

        // The entry of the record for one step, and the backup of the present file
        void Remember(HotfixRecord record, Item i)
        {
            if (i.File != null)
            {
                if (i.Hash != null)
                {
                    string copy = BackupPath(i.Hash);
                    if (!HotfixPolicy.Same(files.Hash(copy), i.Hash))
                    {
                        files.Copy(i.Target, copy, null);
                        if (!HotfixPolicy.Same(files.Hash(copy), i.Hash)) throw new IOException("The backup of " + i.Target + " is not identical. Nothing was changed.");
                    }
                }
                HotfixRecord.FileEntry r = record.File(i.Target);
                if (r == null)
                {
                    r = new HotfixRecord.FileEntry { Path = i.Target, Original = i.Hash };
                    record.Files.Add(r);
                }
                // The file of an earlier version of this hotfix: what was there before it stays the one to put back
                else if (!HotfixPolicy.Same(i.Hash, r.Ours)) r.Original = i.Hash;
                r.Ours = i.File.Sha256;
                r.Pending = null;
                return;
            }
            HotfixRecord.ValueEntry v = record.Value(i.Value.View, i.Target, i.Value.Name);
            if (v == null)
            {
                v = new HotfixRecord.ValueEntry { View = i.Value.View, SubKey = i.Target, Name = i.Value.Name, Original = i.Data };
                record.Values.Add(v);
            }
            else if (!HotfixPolicy.Same(i.Data, v.Ours)) v.Original = i.Data;
            v.Ours = i.Value.Value;
            foreach (string k in i.Value.Value == null ? new List<string>() : registry.MissingKeys(i.Value.View, i.Target))
                if (!v.CreatedKeys.Contains(k, StringComparer.OrdinalIgnoreCase)) v.CreatedKeys.Add(k);
        }

        void Put(HotfixRecord record, Item i)
        {
            if (i.File != null)
            {
                bool now = PutFile(work + "\\" + i.File.Source, i.File.Sha256, i.Target);
                HotfixRecord.FileEntry r = record.File(i.Target);
                r.Pending = now ? null : HotfixPolicy.Apply;
                r.Since = DateTime.UtcNow;
                log(i.Target + (now ? ": replaced" : ": in use, replaced at the next restart"));
                return;
            }
            PutValue(i.Value.View, i.Target, i.Value.Name, i.Value.Value);
            log(i.Value.Text + (i.Value.Value == null ? ": deleted" : ": written"));
        }

        /// <summary>Puts a file in place through a checked copy in the same folder. False: in use, done at the next restart.</summary>
        bool PutFile(string source, string hash, string target)
        {
            string problem = files.PathProblem(target);
            if (problem != null) throw new InvalidOperationException(target + ": " + problem);
            string staged = Staged(target);
            bool keep = false;
            try
            {
                files.Copy(source, staged, target);
                if (!HotfixPolicy.Same(files.Hash(staged), hash)) throw new IOException(target + ": the copy is not identical.");
                if (files.Replace(staged, target)) return true;
                files.ReplaceAtRestart(staged, target);
                keep = true;
                return false;
            }
            finally
            {
                if (!keep)
                {
                    try { files.Delete(staged); }
                    catch (Exception ex) { log(ex.Message); }
                }
            }
        }

        void PutValue(int view, string key, string name, HotfixData data)
        {
            if (data != null) registry.Write(view, key, name, data);
            else registry.Delete(view, key, name);
            if (!HotfixPolicy.Same(registry.Read(view, key, name), data)) throw new IOException("HKLM\\" + key + "\\" + name + ": the value read back is not the one written.");
        }

        // After a failure: the state before the run (not before an earlier version). False: at the next restart
        bool PutBack(HotfixRecord record, Item i)
        {
            if (i.File == null)
            {
                PutValue(i.Value.View, i.Target, i.Value.Name, i.Data);
                HotfixRecord.ValueEntry v = record.Value(i.Value.View, i.Target, i.Value.Name);
                if (i.Data == null) DeleteKeys(v);
                return true;
            }
            return PutFileBack(record.File(i.Target), i.Hash);
        }

        void DeleteKeys(HotfixRecord.ValueEntry v)
        {
            foreach (string k in Enumerable.Reverse(v.CreatedKeys)) registry.DeleteEmptyKey(v.View, k);
        }

        /// <summary>Puts the content <paramref name="hash"/> back (null: no file). False: in use, done at the next restart.</summary>
        bool PutFileBack(HotfixRecord.FileEntry r, string hash)
        {
            if (PendingNow(r) == HotfixPolicy.Apply)
            {
                // Not replaced yet: without the waiting copy, the restart changes nothing
                if (!files.Delete(Staged(r.Path))) throw new IOException(Staged(r.Path) + " is in use.");
                r.Pending = null;
                if (HotfixPolicy.Same(files.Hash(r.Path), hash)) return true;
            }
            bool now;
            if (hash != null) now = PutFile(BackupPath(hash), hash, r.Path);
            else
            {
                string problem = files.PathProblem(r.Path);
                if (problem != null) throw new InvalidOperationException(r.Path + ": " + problem);
                now = files.Delete(r.Path);
                if (!now) files.DeleteAtRestart(r.Path);
            }
            r.Pending = now ? null : HotfixPolicy.Undo;
            r.Since = DateTime.UtcNow;
            log(r.Path + (now ? ": put back" : ": in use, put back at the next restart"));
            return now;
        }

        // ---- Undo -------------------------------------------------------------------------

        /// <summary>Puts back what Apply replaced, from the backup of this computer.</summary>
        public HotfixOutcome Undo()
        {
            HotfixRecord record = LoadRecord();
            if (record == null) return Outcome(false, StateNow(), "Not applied by LiteDeploy on this computer: nothing to put back.");

            List<HotfixRecord.FileEntry> undoFiles = new List<HotfixRecord.FileEntry>();
            List<HotfixRecord.ValueEntry> undoValues = new List<HotfixRecord.ValueEntry>();
            List<string> changed = new List<string>();
            bool waiting = false;
            foreach (HotfixRecord.FileEntry r in record.Files)
            {
                string problem = files.PathProblem(r.Path);
                if (problem != null) return Outcome(false, StateNow(), r.Path + ": " + problem + ". Nothing was changed.");
                string pending = PendingNow(r), current = files.Hash(r.Path);
                bool ours = HotfixPolicy.Same(current, r.Ours), original = HotfixPolicy.Same(current, r.Original);
                if (pending == HotfixPolicy.Undo && ours) { waiting = true; continue; }
                if (!HotfixPolicy.MayUndo(ours, original)) { changed.Add(r.Path); continue; }
                if (original && pending != HotfixPolicy.Apply) continue;
                if (!original && r.Original != null && !HotfixPolicy.Same(files.Hash(BackupPath(r.Original)), r.Original))
                    return Outcome(false, StateNow(), "The backup of " + r.Path + " is missing or damaged. Nothing was changed.");
                undoFiles.Add(r);
            }
            foreach (HotfixRecord.ValueEntry v in record.Values)
            {
                HotfixData current = registry.Read(v.View, v.SubKey, v.Name);
                bool ours = HotfixPolicy.Same(current, v.Ours), original = HotfixPolicy.Same(current, v.Original);
                if (!HotfixPolicy.MayUndo(ours, original)) changed.Add("HKLM\\" + v.SubKey + "\\" + v.Name);
                else if (!original) undoValues.Add(v);
            }
            if (changed.Count > 0)
                return Outcome(false, StateNow(), "Changed since the hotfix was applied, not put back: " + string.Join("; ", changed) + ". Nothing was changed.");

            List<string> stopped = new List<string>();
            string failure = null;
            try
            {
                if (undoFiles.Count + undoValues.Count > 0) StopServices(record.Services, stopped);
                foreach (HotfixRecord.ValueEntry v in Enumerable.Reverse(undoValues))
                {
                    PutValue(v.View, v.SubKey, v.Name, v.Original);
                    if (v.Original == null) DeleteKeys(v);
                    log("HKLM\\" + v.SubKey + "\\" + v.Name + ": put back");
                }
                foreach (HotfixRecord.FileEntry r in Enumerable.Reverse(undoFiles))
                    if (!PutFileBack(r, r.Original)) waiting = true;
            }
            catch (Exception ex) { failure = ex.Message; }
            string services2 = TryStartServices(stopped);
            if (failure != null || waiting) files.Write(StatePath, record.ToBytes());
            else files.DeleteFolder(backup);
            // What is already put back is seen as such by the next Undo
            if (failure != null) return Outcome(false, HotfixPolicy.StateError, failure + " Not everything was put back: run Undo again." + services2);
            return Outcome(services2.Length == 0, StateNow(), (waiting ? "Put back; a file in use is replaced at the next restart." : "Put back.") + services2);
        }

        // ---- Services ---------------------------------------------------------------------

        // Adds to "stopped", in order, every service really stopped (dependent services included)
        void StopServices(IEnumerable<string> names, List<string> stopped)
        {
            foreach (string name in names)
            {
                if (!services.IsRunning(name)) continue;
                foreach (string s in services.RunningDependents(name).Concat(new[] { name }))
                {
                    if (!stopped.Contains(s, StringComparer.OrdinalIgnoreCase)) stopped.Add(s);
                    services.Stop(s);
                    log("Service " + s + ": stopped");
                }
            }
        }

        // The last one stopped starts first
        void StartServices(List<string> stopped)
        {
            foreach (string s in Enumerable.Reverse(stopped))
            {
                if (services.IsRunning(s)) continue;
                services.Start(s);
                log("Service " + s + ": started");
            }
        }

        // Every service is tried; "" or what did not start
        string TryStartServices(List<string> stopped)
        {
            List<string> failed = new List<string>();
            foreach (string s in Enumerable.Reverse(stopped))
            {
                try { StartServices(new List<string> { s }); }
                catch (Exception ex) { failed.Add(s + " (" + ex.Message + ")"); }
            }
            return failed.Count == 0 ? "" : " Services not started: " + string.Join("; ", failed) + ".";
        }
    }
}
