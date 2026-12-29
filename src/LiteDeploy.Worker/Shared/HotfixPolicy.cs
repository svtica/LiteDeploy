// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    HotfixPolicy.cs
// Author:  LiteDeploy contributors
// Date:    2026-12-29
// Purpose: Rules of the hotfixes: where a file may go, which registry values
//          may be written, what a manifest must say, the command line of the
//          worker ("hotfix check|apply|undo ..."), and the decisions (state of a
//          computer, whether to apply or undo, order of the steps back after a
//          failure). Everything here runs as SYSTEM in the end: what is not
//          known to be safe is refused. Compiled into LiteDeploy and the worker.
//          Pure logic, unit-tested.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LiteDeploy
{
    /// <summary>What LiteDeploy asks the worker for one hotfix.</summary>
    internal sealed class HotfixRequest
    {
        public string Action;
        public string Id;
        public string ManifestSha256;
        public bool AllowServers;
        public bool AllowDomainControllers;
    }

    /// <summary>State of one file or value, compared with the manifest and with what LiteDeploy saved when it applied the hotfix.</summary>
    internal enum HotfixItemState
    {
        /// <summary>The file or value of the hotfix is there.</summary>
        Applied,
        /// <summary>Not there, and it can be put.</summary>
        NotApplied,
        /// <summary>The file does not exist (product absent) or its version is not an expected one.</summary>
        NotApplicable,
        /// <summary>Replaced at the next restart (file in use).</summary>
        PendingApply,
        /// <summary>Put back at the next restart.</summary>
        PendingUndo,
        /// <summary>Applied by LiteDeploy, then changed by something else.</summary>
        Changed,
        /// <summary>Changed since, but it can be replaced again (expected version, or registry value).</summary>
        ChangedReplaceable
    }

    internal static class HotfixPolicy
    {
        public const string Command = "hotfix";
        public const string TypeResult = "hotfix";
        public const string Check = "check";
        public const string Apply = "apply";
        public const string Undo = "undo";

        // States of a computer (worker messages, hotfixes.xml)
        public const string StateApplied = "applied";
        public const string StateNotApplied = "notapplied";
        public const string StateNotApplicable = "notapplicable";
        public const string StatePendingRestart = "pendingrestart";
        public const string StateChanged = "changed";
        public const string StateError = "error";

        /// <summary>Folder of the received files, under %windir%\LiteDeploy\work.</summary>
        public const string WorkFolderName = "Hotfix";
        /// <summary>Folder of the backups, under %windir%\LiteDeploy.</summary>
        public const string BackupFolderName = "hotfixes";

        public const string StringType = "string";
        public const string ExpandString = "expandString";
        public const string DWord = "dword";
        public const string QWord = "qword";
        public const string MultiString = "multiString";
        /// <summary>Only in a backup: a manifest cannot write it.</summary>
        public const string Binary = "binary";
        public static readonly string[] Types = { StringType, ExpandString, DWord, QWord, MultiString };

        /// <summary>The variables a destination may start with.</summary>
        public static readonly string[] Variables = { "%ProgramFiles%", "%ProgramFiles(x86)%", "%ProgramData%", "%windir%" };

        static readonly string[] ProgramExtensions = { ".exe", ".dll", ".sys", ".ocx" };

        // Stopping one of them would cut the connection of the worker, or Windows itself
        static readonly string[] ProtectedServices =
        {
            "Schedule", "WinRM", "LanmanServer", "LanmanWorkstation", "RpcSs", "RpcEptMapper", "DcomLaunch", "EventLog", "SamSs", "Netlogon", "Winmgmt",
            "CryptSvc", "Dnscache", "ProfSvc", "gpsvc", "PlugPlay", "Power", "BFE", "mpssvc", "NTDS", "Kdc", "DNS"
        };

        // ---- Names ------------------------------------------------------------------------

        static readonly Regex IdPattern = new Regex(@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,63}\z");
        static readonly Regex HashPattern = new Regex(@"\A[0-9A-Fa-f]{64}\z");
        static readonly Regex DevicePattern = new Regex(@"\A(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(COM|LPT)[0-9\u00B9\u00B2\u00B3])\s*(\.|\z)", RegexOptions.IgnoreCase);
        // A short name (LITEDE~1) could hide a refused folder
        static readonly Regex ShortNamePattern = new Regex(@"~\d");
        static readonly Regex SecretPattern = new Regex(@"passw|passphrase|\bpwd|pwd\b|secret|api[-_ ]?key|private[-_ ]?key|token|credential|mot[-_ ]?de[-_ ]?passe|\bmdp\b", RegexOptions.IgnoreCase);

        public static bool IsValidId(string id)
        {
            return id != null && IdPattern.IsMatch(id) && NameProblem(id) == null;
        }

        public static bool IsValidHash(string hash)
        {
            return hash != null && HashPattern.IsMatch(hash);
        }

        /// <summary>An identifier made of a title ("Fix of Example App" -> "fix-of-example-app"); "" when nothing is left.</summary>
        public static string IdFrom(string title)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in (title ?? "").Normalize(NormalizationForm.FormD))
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) sb.Append(c);
                else if (c >= 'A' && c <= 'Z') sb.Append(char.ToLowerInvariant(c));
                else if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                else if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
            }
            string id = sb.ToString().Trim('-');
            if (id.Length > 64) id = id.Substring(0, 64).Trim('-');
            return IsValidId(id) ? id : "";
        }

        /// <summary>Why one name of a path is refused; null when it is a plain name.</summary>
        static string NameProblem(string name)
        {
            if (string.IsNullOrEmpty(name)) return "empty name in the path";
            if (name == "." || name == "..") return "\"" + name + "\" is refused in a path";
            if (name.Any(c => c < ' ' || "<>:\"/\\|?*%".IndexOf(c) >= 0)) return "character refused in \"" + name + "\"";
            if (name.EndsWith(".", StringComparison.Ordinal) || name.EndsWith(" ", StringComparison.Ordinal) || name.StartsWith(" ", StringComparison.Ordinal)) return "\"" + name + "\" begins or ends with a space or a dot";
            if (DevicePattern.IsMatch(name)) return "\"" + name + "\" is a device name";
            if (ShortNamePattern.IsMatch(name)) return "short name refused: \"" + name + "\"";
            return null;
        }

        /// <summary>A file the system can run: it needs a publisher and a valid signature.</summary>
        public static bool IsProgramFile(string name)
        {
            return ProgramExtensions.Any(x => (name ?? "").EndsWith(x, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>The organization (O=) of a certificate subject; "" when there is none that a manifest can name.</summary>
        public static string PublisherOf(string subject)
        {
            Match m = Regex.Match(subject ?? "", "(?:^|,\\s*)O=(?:\"(?<o>[^\"]*)\"|(?<o>[^,]*))");
            string o = m.Groups["o"].Value.Trim();
            return SiwPolicy.IsValidPublisher(o) ? o : "";
        }

        // ---- Destination ------------------------------------------------------------------

        /// <summary>
        /// The full path of a destination on this computer, or null with the <paramref name="problem"/>: a local path
        /// ("C:\..." or one of Variables first), without "..", stream, device, wildcard nor short name, and not in the
        /// folder of LiteDeploy. <paramref name="variable"/>: value of a variable of the list. The links on the way
        /// are checked by the worker, on the disk.
        /// </summary>
        public static string ResolveDestination(string destination, Func<string, string> variable, out string problem)
        {
            problem = null;
            string path = destination ?? "";
            if (path.StartsWith("%", StringComparison.Ordinal))
            {
                string name = Variables.FirstOrDefault(v => path.StartsWith(v + "\\", StringComparison.OrdinalIgnoreCase));
                if (name == null) { problem = "Destination " + path + ": only " + string.Join(", ", Variables) + " are accepted"; return null; }
                string value = (variable(name) ?? "").TrimEnd('\\');
                if (value.Length == 0) { problem = "Destination " + path + ": " + name + " is not set"; return null; }
                path = value + path.Substring(name.Length);
            }
            if (path.Length < 4 || !IsDriveLetter(path[0]) || path[1] != ':' || path[2] != '\\')
            {
                problem = "Destination " + destination + ": a full local path is expected (no network path)";
                return null;
            }
            if (path.Length > 230) { problem = "Destination " + destination + ": path too long"; return null; }
            foreach (string part in path.Substring(3).Split('\\'))
            {
                string bad = NameProblem(part);
                if (bad != null) { problem = "Destination " + destination + ": " + bad; return null; }
            }
            string own = (variable("%windir%") ?? "").TrimEnd('\\') + "\\LiteDeploy";
            if (path.Equals(own, StringComparison.OrdinalIgnoreCase) || path.StartsWith(own + "\\", StringComparison.OrdinalIgnoreCase))
            {
                problem = "Destination " + destination + ": the folder of LiteDeploy is refused";
                return null;
            }
            return path;
        }

        static bool IsDriveLetter(char c) { return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'); }

        /// <summary>Usual values of the variables, to check a manifest away from the computer.</summary>
        public static string UsualVariable(string name)
        {
            switch (name.ToLowerInvariant())
            {
                case "%programfiles%": return @"C:\Program Files";
                case "%programfiles(x86)%": return @"C:\Program Files (x86)";
                case "%programdata%": return @"C:\ProgramData";
                case "%windir%": return @"C:\Windows";
                default: return null;
            }
        }

        // ---- Registry ---------------------------------------------------------------------

        /// <summary>The key under HKEY_LOCAL_MACHINE of "HKLM\..." (or HKEY_LOCAL_MACHINE\...); null with the reason when refused.</summary>
        public static string SubKey(string key, out string problem)
        {
            problem = null;
            string rest = null;
            foreach (string hive in new[] { "HKLM\\", "HKEY_LOCAL_MACHINE\\" })
                if ((key ?? "").StartsWith(hive, StringComparison.OrdinalIgnoreCase)) rest = key.Substring(hive.Length);
            if (rest == null) { problem = "Registry key " + key + ": HKLM only"; return null; }
            string[] parts = rest.Split('\\');
            if (parts.Any(p => p.Trim().Length == 0 || p.Length > 255 || p.Any(c => c < ' '))) { problem = "Registry key " + key + ": invalid name"; return null; }
            if (parts.Length < 2) { problem = "Registry key " + key + ": a key directly under HKLM is refused"; return null; }
            string first = parts[0].Trim();
            if (first.Equals("SAM", StringComparison.OrdinalIgnoreCase) || first.Equals("SECURITY", StringComparison.OrdinalIgnoreCase)
                || first.StartsWith("BCD", StringComparison.OrdinalIgnoreCase))
            {
                problem = "Registry key " + key + ": " + first + " is refused";
                return null;
            }
            return rest;
        }

        /// <summary>
        /// A value whose name says it holds a password, a key or a token: a manifest must hold no secret (it is read by
        /// everyone who can read the shared folder). A number cannot hold one (DisablePasswordReveal = 1 is accepted).
        /// </summary>
        public static bool LooksSecret(HotfixRegistryValue v)
        {
            if (v.Value != null && (v.Value.Type == DWord || v.Value.Type == QWord)) return false;
            return SecretPattern.IsMatch(v.Name ?? "");
        }

        /// <summary>The value of a type and its texts, in one form (numbers: decimal); null with the reason when refused.</summary>
        public static HotfixData MakeData(string type, IList<string> texts, out string problem)
        {
            problem = null;
            if (!Types.Contains(type)) { problem = "unknown type \"" + type + "\" (" + string.Join(", ", Types) + ")"; return null; }
            if (type != MultiString && texts.Count != 1) { problem = "one data is expected"; return null; }
            if (texts.Any(t => t.IndexOf('\0') >= 0)) { problem = "character refused in the data"; return null; }
            if (type == MultiString && texts.Any(t => t.Length == 0)) { problem = "an empty line is refused in multiString"; return null; }
            if (type == DWord || type == QWord)
            {
                ulong number;
                if (!TryNumber(texts[0], out number) || (type == DWord && number > uint.MaxValue)) { problem = "invalid number \"" + texts[0] + "\" for " + type; return null; }
                return new HotfixData { Type = type, Data = new[] { number.ToString(CultureInfo.InvariantCulture) } };
            }
            return new HotfixData { Type = type, Data = texts.ToArray() };
        }

        static bool TryNumber(string text, out ulong number)
        {
            string t = (text ?? "").Trim();
            if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return ulong.TryParse(t.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out number);
            return ulong.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out number);
        }

        // ---- Manifest ---------------------------------------------------------------------

        /// <summary>Why a manifest is refused, one text per problem; empty when it can be used.</summary>
        public static List<string> Problems(HotfixManifest m)
        {
            List<string> problems = new List<string>();
            string problem;
            if (!IsValidId(m.Id)) problems.Add("Invalid id \"" + m.Id + "\": letters, digits and . - _ only, 64 at most.");
            if (string.IsNullOrWhiteSpace(m.Title) || m.Title.Length > 200) problems.Add("A title is required (200 characters at most).");
            if (m.Files.Count == 0 && m.Registry.Count == 0) problems.Add("Nothing to do: no file and no registry value.");
            if (m.Files.Count > 100 || m.Registry.Count > 200) problems.Add("Too many files (100) or registry values (200).");
            foreach (string s in m.Services)
            {
                if (!Regex.IsMatch(s, @"\A[^\\/\x00-\x1F""]{1,256}\z") || s.Trim() != s) problems.Add("Invalid service name \"" + s + "\".");
                else if (ProtectedServices.Contains(s, StringComparer.OrdinalIgnoreCase)) problems.Add("The service " + s + " cannot be stopped by a hotfix.");
            }
            if (m.Services.Distinct(StringComparer.OrdinalIgnoreCase).Count() != m.Services.Count) problems.Add("A service is given twice.");

            HashSet<string> sources = new HashSet<string>(StringComparer.OrdinalIgnoreCase), targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (HotfixFile f in m.Files)
            {
                problem = NameProblem(f.Source);
                if (problem != null || f.Source.Equals(HotfixManifest.FileName, StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add("Source \"" + f.Source + "\": the name of a file next to " + HotfixManifest.FileName + " is expected.");
                    continue;
                }
                sources.Add(f.Source);
                string path = ResolveDestination(f.Destination, UsualVariable, out problem);
                if (path == null) problems.Add(problem + ".");
                else if (!targets.Add(path)) problems.Add("Destination " + f.Destination + " given twice.");
                if (!IsValidHash(f.Sha256)) problems.Add(f.Source + ": sha256 must be 64 hexadecimal digits.");
                if (!string.IsNullOrEmpty(f.Publisher) && !SiwPolicy.IsValidPublisher(f.Publisher)) problems.Add(f.Source + ": invalid publisher.");
                if ((IsProgramFile(f.Source) || IsProgramFile(f.Destination)) && string.IsNullOrEmpty(f.Publisher))
                    problems.Add(f.Source + ": a program file needs its publisher (O= of its signature).");
                foreach (string v in f.ExpectedVersions)
                    if (NormalizeVersion(v) == null) problems.Add(f.Source + ": invalid expected version \"" + v + "\".");
            }

            HashSet<string> values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (HotfixRegistryValue r in m.Registry)
            {
                if (SubKey(r.Key, out problem) == null) problems.Add(problem + ".");
                if (r.View != 64 && r.View != 32) problems.Add(r.Key + ": view must be 64 or 32.");
                if (r.Name == null || r.Name.Length > 1000 || r.Name.Any(c => c < ' ')) problems.Add(r.Key + ": invalid value name.");
                else if (LooksSecret(r)) problems.Add(r.Text + ": the name looks like a password or a key; a manifest must hold no secret.");
                if (!values.Add(r.View + "|" + r.Key + "|" + r.Name)) problems.Add(r.Text + " given twice.");
            }
            return problems;
        }

        /// <summary>"1.2" -> "1.2.0.0"; null when it is not a version of 2 to 4 numbers.</summary>
        public static string NormalizeVersion(string text)
        {
            Version v;
            if (!Version.TryParse((text ?? "").Trim(), out v)) return null;
            return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build) + "." + Math.Max(0, v.Revision);
        }

        // ---- Decisions --------------------------------------------------------------------

        /// <param name="current">SHA256 of the file on the computer; null: no file.</param>
        /// <param name="version">Its version (null: none).</param>
        /// <param name="ours">SHA256 put by LiteDeploy on this computer before; null: nothing recorded.</param>
        /// <param name="original">SHA256 before that; null: there was no file.</param>
        /// <param name="pending">Replacement waiting for a restart ("apply", "undo"), else null.</param>
        public static HotfixItemState FileState(HotfixFile f, string current, string version, string ours, string original, string pending)
        {
            bool recorded = ours != null;
            if (pending == Undo && Same(current, ours)) return HotfixItemState.PendingUndo;
            if (pending == Apply && Same(current, original) && Same(ours, f.Sha256)) return HotfixItemState.PendingApply;
            if (Same(current, f.Sha256)) return HotfixItemState.Applied;
            if (current == null && !f.CreateIfMissing) return recorded && original != null ? HotfixItemState.Changed : HotfixItemState.NotApplicable;
            // An earlier version of the same hotfix is replaced as the file it replaced
            if (recorded && Same(current, ours)) return HotfixItemState.NotApplied;
            bool known = f.ExpectedVersions.Any(v => NormalizeVersion(v) == NormalizeVersion(version) && NormalizeVersion(version) != null);
            if (recorded && !Same(current, original)) return known ? HotfixItemState.ChangedReplaceable : HotfixItemState.Changed;
            return current == null || f.ExpectedVersions.Count == 0 || known ? HotfixItemState.NotApplied : HotfixItemState.NotApplicable;
        }

        /// <param name="recorded">LiteDeploy wrote this value on this computer before: <paramref name="ours"/>, in place of <paramref name="original"/> (null: no value).</param>
        public static HotfixItemState RegistryState(HotfixRegistryValue r, HotfixData current, bool recorded, HotfixData ours, HotfixData original)
        {
            if (Same(current, r.Value)) return HotfixItemState.Applied;
            if (recorded && !Same(current, ours) && !Same(current, original)) return HotfixItemState.ChangedReplaceable;
            return HotfixItemState.NotApplied;
        }

        public static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        public static bool Same(HotfixData a, HotfixData b)
        {
            return a == null ? b == null : a.SameAs(b);
        }

        /// <summary>The state of the computer from the states of its files and values.</summary>
        public static string Overall(IEnumerable<HotfixItemState> items)
        {
            List<HotfixItemState> all = items.ToList();
            if (all.Contains(HotfixItemState.PendingApply) || all.Contains(HotfixItemState.PendingUndo)) return StatePendingRestart;
            if (all.Contains(HotfixItemState.Changed) || all.Contains(HotfixItemState.ChangedReplaceable)) return StateChanged;
            if (all.Contains(HotfixItemState.NotApplicable)) return StateNotApplicable;
            return all.All(s => s == HotfixItemState.Applied) ? StateApplied : StateNotApplied;
        }

        /// <summary>Why the hotfix cannot be applied now; null when it can (also when there is nothing left to do).</summary>
        public static string ApplyRefusal(IEnumerable<HotfixItemState> items)
        {
            List<HotfixItemState> all = items.ToList();
            if (all.Contains(HotfixItemState.PendingUndo)) return "The previous files come back at the next restart: restart the computer first.";
            if (all.Contains(HotfixItemState.NotApplicable)) return "Not applicable: the product is absent, or its file is not of an expected version. Nothing was changed.";
            if (all.Contains(HotfixItemState.Changed)) return "A file changed since the hotfix was applied (product updated?), and its version is not an expected one. Nothing was changed.";
            return null;
        }

        /// <summary>Whether a file or value put by LiteDeploy may be put back: it is still the one of the hotfix (or already the previous one).</summary>
        public static bool MayUndo(bool currentIsOurs, bool currentIsOriginal)
        {
            return currentIsOurs || currentIsOriginal;
        }

        /// <summary>After a failure at a step: the steps already done, the last one first.</summary>
        public static List<int> RollbackOrder(int failedStep)
        {
            return Enumerable.Range(0, Math.Max(0, failedStep)).Reverse().ToList();
        }

        // ---- Worker command line ------------------------------------------------------------

        /// <summary>"hotfix-apply", "hotfix-undo" (server guard) or "hotfix-check" (changes nothing).</summary>
        public static string GuardCommand(string action) { return Command + "-" + action; }

        /// <summary>The commands of the server guard (ServerPolicy).</summary>
        public static bool ChangesComputer(string command)
        {
            return string.Equals(command, GuardCommand(Apply), StringComparison.OrdinalIgnoreCase) || string.Equals(command, GuardCommand(Undo), StringComparison.OrdinalIgnoreCase);
        }

        public static string WorkerArguments(HotfixRequest r)
        {
            string problem = RequestProblem(r);
            if (problem != null) throw new ArgumentException(problem, "r");
            StringBuilder sb = new StringBuilder(Command);
            sb.Append(' ').Append(r.Action).Append(" --id ").Append(r.Id).Append(" --manifest-sha256 ").Append(r.ManifestSha256);
            if (r.AllowServers)
            {
                sb.Append(' ').Append(ServerPolicy.AllowServersOption);
                if (r.AllowDomainControllers) sb.Append(' ').Append(ServerPolicy.AllowDomainControllersOption);
            }
            return sb.ToString();
        }

        static string RequestProblem(HotfixRequest r)
        {
            if (r.Action != Check && r.Action != Apply && r.Action != Undo) return "Unknown hotfix action: " + r.Action;
            if (!IsValidId(r.Id)) return "Invalid hotfix id";
            if (!IsValidHash(r.ManifestSha256)) return "Invalid --manifest-sha256";
            return null;
        }

        /// <summary>Parses "hotfix &lt;action&gt; --id X --manifest-sha256 H [--allow-servers [--allow-domain-controllers]]". Returns null, or why it is refused.</summary>
        public static string ParseArguments(string[] args, out HotfixRequest request)
        {
            request = new HotfixRequest();
            if (args == null || args.Length < 2 || !string.Equals(args[0], Command, StringComparison.OrdinalIgnoreCase))
                return "Usage: hotfix check|apply|undo --id X --manifest-sha256 H";
            request.Action = args[1];
            for (int i = 2; i < args.Length; i++)
            {
                if (args[i] == "--id" && i + 1 < args.Length) request.Id = args[++i];
                else if (args[i] == "--manifest-sha256" && i + 1 < args.Length) request.ManifestSha256 = args[++i];
                else if (args[i] == ServerPolicy.AllowServersOption) request.AllowServers = true;
                else if (args[i] == ServerPolicy.AllowDomainControllersOption) request.AllowDomainControllers = true;
                else return "Unknown argument: " + args[i];
            }
            return RequestProblem(request);
        }
    }
}
