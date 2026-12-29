// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    HotfixStateStore.cs
// Author:  LiteDeploy contributors
// Date:    2026-12-29
// Purpose: Last known state of the hotfixes on the computers, in
//          %LOCALAPPDATA%\LiteDeploy\hotfixes.xml (site data: it stays in the
//          profile of the administrator), and the rule of the waves: a hotfix
//          goes to a test computer before many computers.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace LiteDeploy
{
    /// <summary>Result of the last action of one hotfix on one computer.</summary>
    internal sealed class HotfixState
    {
        public String Hotfix;
        /// <summary>SHA256 of the manifest used.</summary>
        public String Manifest;
        public String Computer;
        /// <summary>HotfixPolicy.State*; null: never known.</summary>
        public String State;
        public String Action;
        public bool Ok;
        public DateTime Date;
        public String Message = "";
        /// <summary>What the worker said of each file and value (not saved).</summary>
        public String Details = "";
    }

    /// <summary>Thread-safe. The file is read again before each change: two windows of LiteDeploy do not lose the states of each other.</summary>
    internal sealed class HotfixStateStore
    {
        /// <summary>More computers than this in one run, without any success yet: one more question.</summary>
        public const int WaveThreshold = 5;

        readonly String path;
        readonly object sync = new object();

        public HotfixStateStore(String path) { this.path = path; }

        public static String DefaultPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LiteDeploy", "hotfixes.xml"); }
        }

        /// <summary>The states of one hotfix, by computer. An unreadable file: none.</summary>
        public List<HotfixState> Of(String hotfix)
        {
            lock (sync) return Load().Where(s => HotfixPolicy.Same(s.Hotfix, hotfix)).OrderBy(s => s.Computer, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Saves a result; a computer that was not reached (State null) keeps the state known before.</summary>
        public void Set(HotfixState state)
        {
            lock (sync)
            {
                List<HotfixState> all = Load();
                HotfixState old = all.FirstOrDefault(s => HotfixPolicy.Same(s.Hotfix, state.Hotfix) && HotfixPolicy.Same(s.Computer, state.Computer));
                if (old != null) all.Remove(old);
                if (state.State == null && old != null)
                {
                    state.State = old.State;
                    state.Manifest = old.Manifest;
                }
                all.Add(state);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                String temporary = path + ".new";
                new XDocument(new XElement("Hotfixes", all.Select(s => new XElement("State",
                    new XAttribute("Hotfix", s.Hotfix), new XAttribute("Computer", s.Computer), new XAttribute("Manifest", s.Manifest ?? ""),
                    s.State == null ? null : new XAttribute("State", s.State), new XAttribute("Action", s.Action ?? ""), new XAttribute("Ok", s.Ok),
                    new XAttribute("Date", s.Date.ToString("s", CultureInfo.InvariantCulture)), Clean(s.Message))))).Save(temporary);
                if (File.Exists(path)) File.Delete(path);
                File.Move(temporary, path);
            }
        }

        static String Clean(String text) { return new String((text ?? "").Where(XmlConvert.IsXmlChar).ToArray()); }

        List<HotfixState> Load()
        {
            try
            {
                if (!File.Exists(path)) return new List<HotfixState>();
                return XDocument.Load(path).Root.Elements("State").Select(e => new HotfixState
                {
                    Hotfix = (String)e.Attribute("Hotfix"),
                    Computer = (String)e.Attribute("Computer"),
                    Manifest = (String)e.Attribute("Manifest"),
                    State = (String)e.Attribute("State"),
                    Action = (String)e.Attribute("Action"),
                    Ok = (bool?)e.Attribute("Ok") ?? false,
                    Date = (DateTime?)e.Attribute("Date") ?? DateTime.MinValue,
                    Message = e.Value
                }).Where(s => !String.IsNullOrEmpty(s.Hotfix) && !String.IsNullOrEmpty(s.Computer)).ToList();
            }
            catch (Exception ex) when (ex is XmlException || ex is FormatException) { return new List<HotfixState>(); }
        }

        /// <summary>This manifest is applied on a computer at least (a manifest changed since then is not tested).</summary>
        public static bool IsTested(IEnumerable<HotfixState> states, String manifest)
        {
            return states.Any(s => s.State == HotfixPolicy.StateApplied && HotfixPolicy.Same(s.Manifest, manifest));
        }

        /// <summary>One more question before the run: many computers, and none has the hotfix yet.</summary>
        public static bool NeedsTestFirst(int computers, bool tested) { return computers > WaveThreshold && !tested; }
    }
}
