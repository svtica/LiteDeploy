// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    HotfixRunner.cs
// Author:  LiteDeploy contributors
// Date:    2026-12-29
// Purpose: The "hotfix" command of the worker: checks that the manifest received
//          in %windir%\LiteDeploy\work\Hotfix\<id> is the one the administrator
//          confirmed (its SHA256 is on the command line), applies the server
//          guard and runs HotfixEngine, one hotfix at a time on the computer.
//          Writes type=output lines, then one type=hotfix line.
// -----------------------------------------------------------------------------
using System;
using System.IO;
using System.Threading;
using LiteSuite;

namespace LiteDeploy.Worker
{
    internal static class HotfixRunner
    {
        const int ExitFailed = 1;
        const int ExitServerRefused = 102;

        /// <summary>Value on this computer of a variable of HotfixPolicy.Variables (the worker is a 64-bit program).</summary>
        static string Variable(string name)
        {
            switch (name.ToLowerInvariant())
            {
                case "%programfiles%": return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                case "%programfiles(x86)%": return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
                case "%programdata%": return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
                case "%windir%": return Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                default: return null;
            }
        }

        /// <summary>Why a received file is refused: a program file needs a valid signature of the publisher; any other file only when the manifest names one.</summary>
        internal static string SignatureProblem(string path, HotfixFile f)
        {
            if (string.IsNullOrEmpty(f.Publisher)) return IsProgram(path) ? "a program file without a publisher in the manifest" : null;
            AuthenticodeResult r = AuthenticodeVerifier.Verify(path);
            if (SiwPolicy.IsSignedBy(r.Status == AuthenticodeStatus.Valid, r.SignerSubject, f.Publisher)) return null;
            return "signature " + r.Status + ", signer " + (string.IsNullOrEmpty(r.SignerSubject) ? "-" : r.SignerSubject) + ", expected O=" + f.Publisher;
        }

        // "MZ": a program, whatever its extension
        static bool IsProgram(string path)
        {
            using (FileStream s = File.OpenRead(path)) return s.ReadByte() == 'M' && s.ReadByte() == 'Z';
        }

        /// <summary>Runs the request; <paramref name="emit"/> receives the worker lines. Returns the exit code.</summary>
        public static int Run(HotfixRequest request, Action<string> emit)
        {
            string os;
            int productType = ComputerInfo.ReadOperatingSystem(out os);
            Action<HotfixOutcome> result = o => emit(WorkerProtocol.Format("type", HotfixPolicy.TypeResult, "id", request.Id, "action", request.Action,
                "result", o.Ok ? "ok" : "failed", "state", o.State, "message", o.Message, "ostype", ServerPolicy.OsType(productType), "computer", Environment.MachineName));
            ServerDecision guard = ServerPolicy.Decide(HotfixPolicy.GuardCommand(request.Action), productType, request.AllowServers, request.AllowDomainControllers);
            if (guard != ServerDecision.Allowed)
            {
                result(new HotfixOutcome { State = HotfixPolicy.StateError, Message = ServerPolicy.RefusalMessage(guard, productType) });
                return ExitServerRefused;
            }

            string own = Path.Combine(Variable("%windir%"), "LiteDeploy");
            string work = Path.Combine(own, "work", HotfixPolicy.WorkFolderName, request.Id);
            HotfixOutcome outcome;
            try
            {
                using (Mutex one = new Mutex(false, @"Global\LiteDeploy.Hotfix"))
                {
                    bool mine;
                    try { mine = one.WaitOne(TimeSpan.FromSeconds(5)); }
                    catch (AbandonedMutexException) { mine = true; }
                    if (!mine) throw new InvalidOperationException("Another hotfix run is in progress on this computer.");
                    try
                    {
                        HotfixWindowsFiles files = new HotfixWindowsFiles();
                        HotfixManifest manifest = Confirmed(files.Read(Path.Combine(work, HotfixManifest.FileName)), request);
                        HotfixEngine engine = new HotfixEngine(manifest, work, Path.Combine(own, HotfixPolicy.BackupFolderName, request.Id), files,
                            new HotfixWindowsRegistry(), new HotfixWindowsServices(), Variable, SignatureProblem,
                            text => emit(WorkerProtocol.Format("type", QuickCommands.TypeOutput, "text", text)));
                        outcome = request.Action == HotfixPolicy.Apply ? engine.Apply() : request.Action == HotfixPolicy.Undo ? engine.Undo() : engine.Check();
                    }
                    finally { one.ReleaseMutex(); }
                }
            }
            catch (Exception ex) { outcome = new HotfixOutcome { State = HotfixPolicy.StateError, Message = ex.Message }; }
            result(outcome);
            return outcome.Ok ? 0 : ExitFailed;
        }

        /// <summary>The manifest, only when it is byte for byte the one the administrator confirmed. Unit-tested.</summary>
        internal static HotfixManifest Confirmed(byte[] bytes, HotfixRequest request)
        {
            if (bytes == null) throw new InvalidOperationException("The manifest was not received.");
            string hash;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
            if (!HotfixPolicy.Same(hash, request.ManifestSha256)) throw new InvalidOperationException("The manifest received is not the one confirmed (SHA256): refused.");
            HotfixManifest manifest = HotfixManifest.Parse(bytes);
            if (!string.Equals(manifest.Id, request.Id, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("The manifest is the one of another hotfix (" + manifest.Id + "): refused.");
            return manifest;
        }
    }
}
