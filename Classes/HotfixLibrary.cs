// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    HotfixLibrary.cs
// Author:  LiteDeploy contributors
// Date:    2026-12-29
// Purpose: The hotfixes of the team (LiteDeploy\hotfixes in the shared folder,
//          docs/hotfixes.md), one folder each: list, description in words of what
//          a manifest does, creation from the New hotfix window; and the run of
//          one of them on one computer (copy through ADMIN$ of the manifest as
//          it was read and of its files, worker "hotfix" command as SYSTEM).
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LiteSuite;

namespace LiteDeploy
{
    /// <summary>One folder of the hotfixes. The manifest is read once: what is shown is what is sent.</summary>
    internal sealed class Hotfix
    {
        public String Id;
        public String Folder;
        /// <summary>null: refused, for the reason in Error.</summary>
        public HotfixManifest Manifest;
        public byte[] Bytes;
        public String Sha256;
        public String Error;
    }

    internal static class HotfixLibrary
    {
        public static String Hash(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        static String HashFile(String path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream s = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>The hotfixes of a folder, by name; empty when the folder does not exist yet. Unit-tested.</summary>
        public static List<Hotfix> List(String root)
        {
            if (String.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return new List<Hotfix>();
            return Directory.GetDirectories(root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase).Select(Read).ToList();
        }

        static Hotfix Read(String folder)
        {
            Hotfix h = new Hotfix { Folder = folder, Id = Path.GetFileName(folder) };
            try
            {
                h.Bytes = File.ReadAllBytes(Path.Combine(folder, HotfixManifest.FileName));
                h.Sha256 = Hash(h.Bytes);
                HotfixManifest m = HotfixManifest.Parse(h.Bytes);
                if (!String.Equals(m.Id, h.Id, StringComparison.OrdinalIgnoreCase))
                    throw new FormatException(Localization.F("HotfixLibrary.OtherId", "The id of the manifest ({0}) is not the name of its folder.", m.Id));
                String missing = m.Files.Select(f => f.Source).FirstOrDefault(f => !File.Exists(Path.Combine(folder, f)));
                if (missing != null) throw new FileNotFoundException(Localization.F("HotfixLibrary.MissingFile", "The file {0} is not in the folder of the hotfix.", missing));
                h.Manifest = m;
            }
            catch (Exception ex) { h.Error = ex.Message; }
            return h;
        }

        /// <summary>What a hotfix does, one line per change, in order.</summary>
        public static List<String> Describe(HotfixManifest m)
        {
            List<String> lines = new List<String>();
            if (m.Services.Count > 0) lines.Add(Localization.F("HotfixLibrary.Services", "Services stopped, then restarted: {0}", String.Join(", ", m.Services)));
            foreach (HotfixFile f in m.Files)
            {
                String line = f.CreateIfMissing
                    ? Localization.F("HotfixLibrary.FileCreate", "File put (also when there is none): {0}", f.Destination)
                    : Localization.F("HotfixLibrary.File", "File replaced: {0}", f.Destination);
                if (f.ExpectedVersions.Count > 0) line += " " + Localization.F("HotfixLibrary.Versions", "(only version {0})", String.Join(", ", f.ExpectedVersions));
                if (!String.IsNullOrEmpty(f.Publisher)) line += " " + Localization.F("HotfixLibrary.Publisher", "[signed by {0}]", f.Publisher);
                lines.Add(line);
            }
            foreach (HotfixRegistryValue r in m.Registry)
                lines.Add(r.Value == null
                    ? Localization.F("HotfixLibrary.RegistryDelete", "Registry value deleted: {0}", r.Text)
                    : Localization.F("HotfixLibrary.Registry", "Registry value written: {0} = {1}", r.Text, r.Value));
            return lines;
        }

        /// <summary>
        /// Writes a new hotfix: its folder must not exist. <paramref name="file"/>: the source of its only file (null: registry only);
        /// its SHA256 is set here. The manifest comes last (an unfinished folder is never a hotfix). Unit-tested.
        /// </summary>
        public static void Create(String root, HotfixManifest m, String file)
        {
            if (file != null) m.Files[0].Sha256 = HashFile(file);
            byte[] bytes = m.ToBytes();
            HotfixManifest.Parse(bytes);
            String folder = Path.Combine(root, m.Id);
            if (Directory.Exists(folder)) throw new IOException(Localization.F("HotfixLibrary.Exists", "There is already a hotfix {0}.", m.Id));
            Directory.CreateDirectory(folder);
            try
            {
                if (file != null)
                {
                    String copy = Path.Combine(folder, m.Files[0].Source);
                    File.Copy(file, copy);
                    if (!HotfixPolicy.Same(HashFile(copy), m.Files[0].Sha256)) throw new IOException(Localization.F("HotfixLibrary.BadCopy", "The copy of {0} is not identical.", m.Files[0].Source));
                }
                File.WriteAllBytes(Path.Combine(folder, HotfixManifest.FileName), bytes);
            }
            catch
            {
                try { Directory.Delete(folder, true); } catch (Exception) { }
                throw;
            }
        }

        /// <summary>
        /// Runs one action (HotfixPolicy.Check, Apply, Undo) on one computer (on a worker thread). Never throws.
        /// State null: the computer was not reached, nothing is known of it.
        /// </summary>
        public static HotfixState Run(String computer, Hotfix h, String action)
        {
            HotfixState result = new HotfixState { Hotfix = h.Id, Manifest = h.Sha256, Computer = computer, Action = action, Date = DateTime.Now };
            String relative = Path.Combine("LiteDeploy", "work", HotfixPolicy.WorkFolderName, h.Id);
            StoredCredential credential;
            try { credential = UpdateRunner.UpdateCredential(); }
            catch (Exception ex) { result.Message = ex.Message; return result; }
            try
            {
                using (NetworkShare share = NetworkShare.Admin(computer, credential))
                {
                    if (!Directory.Exists(share.Root)) throw new IOException(Localization.F("RemoteLogs.NoAccess", "{0} cannot be reached.", share.Root));
                    String remote = Path.Combine(share.Root, relative);
                    if (Directory.Exists(remote)) Directory.Delete(remote, true);
                    Directory.CreateDirectory(remote);
                    if (action == HotfixPolicy.Apply)
                        foreach (String source in h.Manifest.Files.Select(f => f.Source).Distinct(StringComparer.OrdinalIgnoreCase))
                            File.Copy(Path.Combine(h.Folder, source), Path.Combine(remote, source), true);
                    File.WriteAllBytes(Path.Combine(remote, HotfixManifest.FileName), h.Bytes);
                }
                UserSettings s = UserSettings.Current;
                UpdateRunResult run = UpdateRunner.Hotfix(computer, HotfixPolicy.WorkerArguments(new HotfixRequest
                {
                    Action = action,
                    Id = h.Id,
                    ManifestSha256 = h.Sha256,
                    AllowServers = s.IncludeServers,
                    AllowDomainControllers = s.IncludeServers && s.AllowDomainControllers
                }));
                WorkerMessage line = run.Messages.FirstOrDefault(x => x.Type == HotfixPolicy.TypeResult);
                if (line == null)
                {
                    WorkerMessage error = run.Messages.FirstOrDefault(x => x.Type == WorkerProtocol.TypeError);
                    result.Message = error != null ? error["message"] : run.Failure ?? "?";
                    // It may have been started: the state is not known any more
                    if (action != HotfixPolicy.Check) result.State = HotfixPolicy.StateError;
                    return result;
                }
                result.Ok = line["result"] == "ok";
                result.State = line["state"] ?? HotfixPolicy.StateError;
                result.Message = line["message"] ?? "";
                result.Details = String.Join(Environment.NewLine, run.Messages.Where(x => x.Type == QuickCommands.TypeOutput).Select(x => x["text"]));
                return result;
            }
            catch (Exception ex)
            {
                result.Message = ex.Message;
                return result;
            }
            finally { SiwReports.RemoveRemote(computer, relative, credential); }
        }
    }
}
