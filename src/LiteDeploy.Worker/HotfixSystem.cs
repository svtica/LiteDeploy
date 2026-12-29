// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    HotfixSystem.cs
// Author:  LiteDeploy contributors
// Date:    2026-12-29
// Purpose: The disk, the registry (HKEY_LOCAL_MACHINE) and the services of this
//          computer, for HotfixEngine: replacement of a file with its
//          permissions, at the next restart when it is in use
//          (MoveFileEx, MOVEFILE_DELAY_UNTIL_REBOOT), refusal of the links
//          (reparse points) on the way of a file.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace LiteDeploy.Worker
{
    internal sealed class HotfixWindowsFiles : IHotfixFiles
    {
        const int MoveReplaceExisting = 1, MoveDelayUntilReboot = 4, MoveWriteThrough = 8;
        const int ErrorAccessDenied = 5, ErrorSharingViolation = 32, ErrorLockViolation = 33, ErrorUserMappedFile = 1224;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool MoveFileEx(string existing, string target, int flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool DeleteFile(string path);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll")]
        static extern ulong GetTickCount64();

        public DateTime LastBoot { get { return DateTime.UtcNow - TimeSpan.FromMilliseconds(GetTickCount64()); } }

        public string Hash(string path)
        {
            if (!File.Exists(path)) return null;
            using (SHA256 sha = SHA256.Create())
            using (FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        public string Version(string path)
        {
            FileVersionInfo v = FileVersionInfo.GetVersionInfo(path);
            if (string.IsNullOrEmpty(v.FileVersion) && v.FileMajorPart == 0 && v.FileMinorPart == 0 && v.FileBuildPart == 0 && v.FilePrivatePart == 0) return null;
            return v.FileMajorPart + "." + v.FileMinorPart + "." + v.FileBuildPart + "." + v.FilePrivatePart;
        }

        public string PathProblem(string path)
        {
            string root = Path.GetPathRoot(path);
            if (new DriveInfo(root).DriveType != DriveType.Fixed) return root + " is not a fixed disk";
            for (string p = path; !string.IsNullOrEmpty(p) && p.Length > root.Length; p = Path.GetDirectoryName(p))
            {
                FileAttributes a;
                try { a = File.GetAttributes(p); }
                catch (FileNotFoundException) { continue; }
                catch (DirectoryNotFoundException) { continue; }
                if ((a & FileAttributes.ReparsePoint) != 0) return "link refused (" + p + ")";
                if (p == path && (a & FileAttributes.Directory) != 0) return "it is a folder";
            }
            return null;
        }

        public void Copy(string source, string target, string like)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            Delete(target);
            File.Copy(source, target, false);
            File.SetAttributes(target, FileAttributes.Normal);
            if (like == null || !File.Exists(like)) return;
            FileSecurity permissions = File.GetAccessControl(like, AccessControlSections.Access);
            // Same rules, explicit ones included; what is inherited comes from the same folder
            FileSecurity copy = new FileSecurity();
            copy.SetSecurityDescriptorSddlForm(permissions.GetSecurityDescriptorSddlForm(AccessControlSections.Access), AccessControlSections.Access);
            File.SetAccessControl(target, copy);
        }

        public bool Replace(string staged, string target)
        {
            FileAttributes? attributes = File.Exists(target) ? File.GetAttributes(target) : (FileAttributes?)null;
            if (attributes.HasValue && (attributes.Value & FileAttributes.ReadOnly) != 0) File.SetAttributes(target, attributes.Value & ~FileAttributes.ReadOnly);
            if (MoveFileEx(staged, target, MoveReplaceExisting | MoveWriteThrough))
            {
                if (attributes.HasValue) File.SetAttributes(target, attributes.Value);
                return true;
            }
            int error = Marshal.GetLastWin32Error();
            if (attributes.HasValue && (attributes.Value & FileAttributes.ReadOnly) != 0)
            {
                try { File.SetAttributes(target, attributes.Value); } catch (Exception) { }
            }
            if (InUse(target, error)) return false;
            throw Failure(target, error);
        }

        // A program file loaded by a process answers "access denied", like a file protected by its permissions or by
        // the product: only the first one still lets itself be opened for deletion
        static bool InUse(string path, int error)
        {
            if (error == ErrorSharingViolation || error == ErrorLockViolation || error == ErrorUserMappedFile) return true;
            if (error != ErrorAccessDenied || !File.Exists(path)) return false;
            const uint delete = 0x00010000, shareAll = 7, openExisting = 3;
            using (SafeFileHandle h = CreateFile(path, delete, shareAll, IntPtr.Zero, openExisting, 0, IntPtr.Zero))
            {
                if (!h.IsInvalid) return true;
                int e = Marshal.GetLastWin32Error();
                return e == ErrorSharingViolation;
            }
        }

        static Exception Failure(string path, int error)
        {
            return new IOException(path + ": " + new Win32Exception(error).Message.TrimEnd('.', ' ')
                + (error == ErrorAccessDenied ? " (protected by its permissions or by the product)." : "."));
        }

        public void ReplaceAtRestart(string staged, string target)
        {
            if (!MoveFileEx(staged, target, MoveReplaceExisting | MoveDelayUntilReboot)) throw Failure(target, Marshal.GetLastWin32Error());
        }

        public bool Delete(string path)
        {
            if (!File.Exists(path)) return true;
            if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, FileAttributes.Normal);
            if (DeleteFile(path)) return true;
            int error = Marshal.GetLastWin32Error();
            if (InUse(path, error)) return false;
            throw Failure(path, error);
        }

        public void DeleteAtRestart(string path)
        {
            if (!MoveFileEx(path, null, MoveDelayUntilReboot)) throw Failure(path, Marshal.GetLastWin32Error());
        }

        public byte[] Read(string path) { return File.Exists(path) ? File.ReadAllBytes(path) : null; }

        public void Write(string path, byte[] content)
        {
            string temporary = path + ".new";
            using (FileStream s = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                s.Write(content, 0, content.Length);
                s.Flush(true);
            }
            if (!MoveFileEx(temporary, path, MoveReplaceExisting | MoveWriteThrough)) throw Failure(path, Marshal.GetLastWin32Error());
        }

        public void CreateProtectedFolder(string path)
        {
            // A backup may hold data that the users of the computer cannot read where it was
            DirectorySecurity security = new DirectorySecurity();
            security.SetAccessRuleProtection(true, false);
            foreach (WellKnownSidType who in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
                security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(who, null), FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            if (Directory.Exists(path)) Directory.SetAccessControl(path, security);
            else Directory.CreateDirectory(path, security);
        }

        public void DeleteFolder(string path)
        {
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
    }

    internal sealed class HotfixWindowsRegistry : IHotfixRegistry
    {
        static RegistryKey Hive(int view)
        {
            return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view == 32 ? RegistryView.Registry32 : RegistryView.Registry64);
        }

        public HotfixData Read(int view, string subKey, string name)
        {
            using (RegistryKey hive = Hive(view))
            using (RegistryKey key = hive.OpenSubKey(subKey, false))
            {
                object value = key == null ? null : key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (value == null) return null;
                RegistryValueKind kind = key.GetValueKind(name);
                switch (kind)
                {
                    case RegistryValueKind.String: return Data(HotfixPolicy.StringType, (string)value);
                    case RegistryValueKind.ExpandString: return Data(HotfixPolicy.ExpandString, (string)value);
                    case RegistryValueKind.DWord: return Data(HotfixPolicy.DWord, unchecked((uint)(int)value).ToString(CultureInfo.InvariantCulture));
                    case RegistryValueKind.QWord: return Data(HotfixPolicy.QWord, unchecked((ulong)(long)value).ToString(CultureInfo.InvariantCulture));
                    case RegistryValueKind.MultiString: return Data(HotfixPolicy.MultiString, (string[])value);
                    case RegistryValueKind.Binary: return Data(HotfixPolicy.Binary, BitConverter.ToString((byte[])value).Replace("-", ""));
                    default: throw new InvalidOperationException("HKLM\\" + subKey + "\\" + name + ": its type (" + kind + ") could not be put back.");
                }
            }
        }

        static HotfixData Data(string type, params string[] data) { return new HotfixData { Type = type, Data = data }; }

        public void Write(int view, string subKey, string name, HotfixData data)
        {
            using (RegistryKey hive = Hive(view))
            using (RegistryKey key = hive.CreateSubKey(subKey))
            {
                switch (data.Type)
                {
                    case HotfixPolicy.StringType: key.SetValue(name, data.Data[0], RegistryValueKind.String); break;
                    case HotfixPolicy.ExpandString: key.SetValue(name, data.Data[0], RegistryValueKind.ExpandString); break;
                    case HotfixPolicy.DWord: key.SetValue(name, unchecked((int)uint.Parse(data.Data[0], CultureInfo.InvariantCulture)), RegistryValueKind.DWord); break;
                    case HotfixPolicy.QWord: key.SetValue(name, unchecked((long)ulong.Parse(data.Data[0], CultureInfo.InvariantCulture)), RegistryValueKind.QWord); break;
                    case HotfixPolicy.MultiString: key.SetValue(name, data.Data, RegistryValueKind.MultiString); break;
                    case HotfixPolicy.Binary:
                        string hex = data.Data[0];
                        key.SetValue(name, Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray(), RegistryValueKind.Binary);
                        break;
                    default: throw new InvalidOperationException("Unknown registry type " + data.Type);
                }
            }
        }

        public void Delete(int view, string subKey, string name)
        {
            using (RegistryKey hive = Hive(view))
            using (RegistryKey key = hive.OpenSubKey(subKey, true))
                if (key != null) key.DeleteValue(name, false);
        }

        public List<string> MissingKeys(int view, string subKey)
        {
            List<string> missing = new List<string>();
            using (RegistryKey hive = Hive(view))
            {
                string path = "";
                foreach (string part in subKey.Split('\\'))
                {
                    path = path.Length == 0 ? part : path + "\\" + part;
                    using (RegistryKey key = hive.OpenSubKey(path, false))
                        if (key == null) missing.Add(path);
                }
            }
            return missing;
        }

        public void DeleteEmptyKey(int view, string subKey)
        {
            using (RegistryKey hive = Hive(view))
            {
                using (RegistryKey key = hive.OpenSubKey(subKey, false))
                    if (key == null || key.ValueCount > 0 || key.SubKeyCount > 0) return;
                hive.DeleteSubKey(subKey, false);
            }
        }
    }

    internal sealed class HotfixWindowsServices : IHotfixServices
    {
        static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

        static T With<T>(string name, Func<ServiceController, T> action)
        {
            using (ServiceController s = new ServiceController(name))
            {
                try { return action(s); }
                catch (Exception ex) when (ex is InvalidOperationException || ex is Win32Exception || ex is System.ServiceProcess.TimeoutException)
                {
                    throw new InvalidOperationException("Service " + name + ": " + (ex.InnerException ?? ex).Message, ex);
                }
            }
        }

        public bool IsRunning(string name)
        {
            return With(name, s => s.Status != ServiceControllerStatus.Stopped && s.Status != ServiceControllerStatus.StopPending);
        }

        public List<string> RunningDependents(string name)
        {
            // Windows gives them in the reverse order of the start: each one can be stopped in turn
            return With(name, s => s.DependentServices.Where(d => d.Status != ServiceControllerStatus.Stopped).Select(d => d.ServiceName).ToList());
        }

        public void Stop(string name)
        {
            With(name, s =>
            {
                if (s.Status == ServiceControllerStatus.Stopped) return true;
                if (s.Status != ServiceControllerStatus.StopPending) s.Stop();
                s.WaitForStatus(ServiceControllerStatus.Stopped, Timeout);
                return true;
            });
        }

        public void Start(string name)
        {
            With(name, s =>
            {
                if (s.Status != ServiceControllerStatus.StartPending) s.Start();
                s.WaitForStatus(ServiceControllerStatus.Running, Timeout);
                return true;
            });
        }
    }
}
