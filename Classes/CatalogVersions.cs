// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    CatalogVersions.cs
// Author:  LiteDeploy contributors
// Date:    2026-12-28
// Purpose: Latest version of each software of the catalog, for the software
//          catalog window: the winget packages are asked to winget on the
//          administrator's computer ("winget show", a few at a time, results in
//          %LOCALAPPDATA%\LiteDeploy\catalog-versions.xml); the module instances
//          come from the web check of the shared cache (WebVersionChecker).
//          For information only: a computer asks winget itself at each check.
//          Targets, merge and texts are pure logic, unit-tested.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using LiteDeploy.Worker;

namespace LiteDeploy
{
    internal static class CatalogVersions
    {
        static public String DefaultPath
        {
            get { return Path.Combine(Path.GetDirectoryName(WebVersionResults.DefaultPath), "catalog-versions.xml"); }
        }

        /// <summary>The winget packages of a catalog, as items of a check (key: the package Id). Pure logic, unit-tested.</summary>
        static public List<WebVersionTarget> Targets(IEnumerable<UpdatePackage> packages)
        {
            return packages.Where(p => !p.IsModule && WebVersionChecker.IsValidWingetId(p.Id))
                .Select(p => new WebVersionTarget { Module = "winget", Instance = p.Id, Product = p.DisplayName, WingetId = p.Id }).ToList();
        }

        /// <summary>
        /// Refreshes the winget packages, then (when a shared cache and an instance with a WingetId are set) the web check
        /// of the cache, as one run for <paramref name="progress"/>. To call between WebVersionChecker.TryBegin and End.
        /// Returns the results of the cache, null when it is not concerned; <paramref name="read"/>: winget packages whose version is known.
        /// </summary>
        static public WebVersionResults RefreshAll(IEnumerable<UpdatePackage> packages, IProgress<WebVersionProgress> progress, CancellationToken token, out int read)
        {
            List<WebVersionTarget> targets = Targets(packages);
            int cached = CachedCount();
            int total = targets.Count + cached;
            read = targets.Count == 0 ? 0 : Refresh(targets, new Part(progress, 0, total), token);
            return cached == 0 ? null : WebVersionChecker.CheckAll(new Part(progress, targets.Count, total), token);
        }

        /// <summary>Instances the web check of the cache goes through; 0 when there is no cache or nothing to compare with winget.</summary>
        static public int CachedCount()
        {
            if (UserSettings.Current.CacheFolder.Length == 0) return 0;
            List<WebVersionTarget> targets = WebVersionChecker.Targets(ModuleSettings.Load());
            return targets.Any(t => !String.IsNullOrEmpty(t.WingetId)) ? targets.Count : 0;
        }

        static int Refresh(List<WebVersionTarget> targets, IProgress<WebVersionProgress> progress, CancellationToken token)
        {
            String winget = WingetClient.Locate();
            WebVersionChecker.Log("Catalog versions: " + targets.Count + " winget package(s), winget " + (winget ?? "not found"));
            WebVersionResults results = WebVersionResults.Load(DefaultPath);
            bool completed;
            Dictionary<String, WebVersionEntry> found = WebVersionChecker.RunChecks(targets, (t, step) =>
            {
                step(WebVersionStep.Winget);
                WebVersionEntry e = WebVersionChecker.CheckLatest(t, winget);
                if (e.Status != WebVersionStatus.UpToDate) WebVersionChecker.Log("  " + t.WingetId + ": " + e.Status + " (" + e.Message + ")");
                return e;
            }, winget == null ? 1 : WebVersionChecker.MaxParallelWinget, progress, token, out completed);
            results.Entries = WebVersionChecker.Merge(results.Entries, targets, KeepKnown(results.Entries, found));
            results.LastCheck = DateTime.Now;
            try { results.Save(DefaultPath); }
            catch (Exception ex) { WebVersionChecker.Log("  catalog versions file: " + ex.Message); }
            return found.Values.Count(e => e.Status == WebVersionStatus.UpToDate);
        }

        /// <summary>The new results, except the errors of packages whose version was known (kept, with its date). Pure logic, unit-tested.</summary>
        static public Dictionary<String, WebVersionEntry> KeepKnown(IEnumerable<WebVersionEntry> previous, IDictionary<String, WebVersionEntry> found)
        {
            Dictionary<String, WebVersionEntry> kept = new Dictionary<String, WebVersionEntry>(found, StringComparer.OrdinalIgnoreCase);
            foreach (WebVersionEntry old in previous.Where(e => e.Key != null && !String.IsNullOrEmpty(e.WebVersion)))
            {
                WebVersionEntry now;
                if (kept.TryGetValue(old.Key, out now) && now.Status == WebVersionStatus.Error) kept[old.Key] = old;
            }
            return kept;
        }

        /// <summary>The known versions, by Id of the catalog ("Contoso.App", "module:CachedInstaller/App").</summary>
        static public Dictionary<String, WebVersionEntry> Known()
        {
            return ById(WebVersionResults.Load(DefaultPath).Entries, WebVersionResults.Load(WebVersionResults.DefaultPath).Entries);
        }

        static public Dictionary<String, WebVersionEntry> ById(IEnumerable<WebVersionEntry> winget, IEnumerable<WebVersionEntry> cache)
        {
            Dictionary<String, WebVersionEntry> known = new Dictionary<String, WebVersionEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (WebVersionEntry e in winget.Where(e => e.WingetId != null)) known[e.WingetId] = e;
            foreach (WebVersionEntry e in cache.Where(e => e.Key != null)) known[UpdatePackage.ModulePrefix + e.Key] = e;
            return known;
        }

        /// <summary>Text of the version column: the latest version, with the one of the cache when it is older; "" when unknown.</summary>
        static public String Text(WebVersionEntry e)
        {
            if (e == null) return "";
            if (e.Status == WebVersionStatus.NotFound) return Localization.T("CatalogVersions.NotFound", "not in winget");
            if (String.IsNullOrEmpty(e.WebVersion)) return "";
            return e.Status == WebVersionStatus.NewerOnWeb
                ? Localization.F("CatalogVersions.Newer", "{0} (cache: {1})", e.WebVersion, e.CacheVersion)
                : e.WebVersion;
        }

        /// <summary>One part of a run in several parts: its items are counted after those of the parts before it.</summary>
        internal sealed class Part : IProgress<WebVersionProgress>
        {
            readonly IProgress<WebVersionProgress> inner;
            readonly int before, total;

            public Part(IProgress<WebVersionProgress> inner, int before, int total)
            {
                this.inner = inner;
                this.before = before;
                this.total = total;
            }

            public void Report(WebVersionProgress p)
            {
                p.Index += before;
                p.Done += before;
                p.Total = total;
                WebVersionProgressText.Report(inner, p);
            }
        }
    }
}
