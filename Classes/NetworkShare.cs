// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    NetworkShare.cs
// Author:  LiteDeploy contributors
// Date:    2026-11-12
// Purpose: Connection to a share of a computer (\\computer\ADMIN$) with a
//          stored credential, for the copies LiteDeploy makes there (worker,
//          update modules, logs, reports). Without credential, the current
//          user is used. When this Windows session already has a connection
//          to the computer with another account, another name of the same
//          computer is used (Root says which), never that other account.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using LiteSuite;

namespace LiteDeploy
{
    internal sealed class NetworkShare : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        class NETRESOURCE
        {
            public int Scope;
            public int Type = 1;            // RESOURCETYPE_DISK
            public int DisplayType;
            public int Usage;
            public string LocalName;
            public string RemoteName;
            public string Comment;
            public string Provider;
        }

        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        static extern int WNetAddConnection2(NETRESOURCE resource, string password, string userName, int flags);

        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        static extern int WNetCancelConnection2(string name, int flags, bool force);

        internal const int ERROR_SESSION_CREDENTIAL_CONFLICT = 1219;

        readonly bool connected;

        /// <summary>
        /// The share as it is reached: \\computer\share, or \\other-name-of-the-computer\share after a
        /// credential conflict. Every path on the computer is built from it.
        /// </summary>
        public string Root { get; private set; }

        /// <summary>The ADMIN$ share (%windir%) of <paramref name="computer"/>.</summary>
        public static NetworkShare Admin(string computer, StoredCredential credential)
        {
            return new NetworkShare(computer, "ADMIN$", credential);
        }

        /// <summary>\\computer\share, without connecting (messages, before the connection).</summary>
        public static string PathOf(string computer, string share)
        {
            return @"\\" + (computer ?? "").Trim() + @"\" + share;
        }

        /// <summary>
        /// Connects to \\computer\share with the credential (null: current user, nothing to do).
        /// Throws a Win32Exception when no name of the computer can be connected, an
        /// InvalidOperationException when it is this computer and LiteDeploy is not elevated.
        /// </summary>
        public NetworkShare(string computer, string share, StoredCredential credential)
        {
            computer = (computer ?? "").Trim();
            Root = PathOf(computer, share);
            // This computer, LiteDeploy not elevated: its own ADMIN$ refuses the copy ("Access is denied")
            String notElevated = RemoteRunner.LocalNeedsElevation(computer);
            if (notElevated != null) throw new InvalidOperationException(notElevated);
            if (credential == null) return;

            int error = Connect(Root, credential);
            if (error == 0) { connected = true; return; }
            if (error != ERROR_SESSION_CREDENTIAL_CONFLICT) throw new Win32Exception(error);

            // This Windows session already has a connection to the computer with another account (an
            // Explorer window, a mapped drive, an IPC$ connection left open). Windows keeps one SMB
            // session per server name, so another name of the same computer gets a new session with
            // the stored credential. Never fall back on the existing connection: the copy would run
            // with the account of the current Windows user, and fail with "Access is denied" where
            // that account is not an administrator.
            List<string> hosts = ResolveCandidates(computer);
            List<int> errors = new List<int> { error };
            foreach (string host in hosts.Skip(1))
            {
                string root = PathOf(host, share);
                error = Connect(root, credential);
                if (error == 0)
                {
                    Root = root;
                    connected = true;
                    return;
                }
                errors.Add(error);
            }
            throw new Win32Exception(ERROR_SESSION_CREDENTIAL_CONFLICT, FailureMessage(computer, hosts, errors, e => new Win32Exception(e).Message));
        }

        static int Connect(string root, StoredCredential credential)
        {
            return WNetAddConnection2(new NETRESOURCE { RemoteName = root }, credential.Password, credential.UserName, 0);
        }

        static List<string> ResolveCandidates(string computer)
        {
            string dnsName = null;
            IEnumerable<IPAddress> addresses = null;
            try
            {
                IPHostEntry entry = Dns.GetHostEntry(computer);
                dnsName = entry.HostName;
                addresses = entry.AddressList;
            }
            catch (Exception) { }
            return CandidateHosts(computer, dnsName, addresses);
        }

        /// <summary>
        /// Names to try, in order, for <paramref name="computer"/>: the name given, its full DNS name
        /// when it differs, then an IPv4 address as a last resort (an address makes Windows use NTLM
        /// instead of Kerberos, which fails where NTLM is restricted). No duplicates, no IPv6 (an IPv6
        /// literal needs the ipv6-literal.net form in a UNC path). Pure, unit-tested.
        /// </summary>
        internal static List<string> CandidateHosts(string computer, string dnsName, IEnumerable<IPAddress> addresses)
        {
            List<string> hosts = new List<string>();
            Action<string> add = h =>
            {
                h = (h ?? "").Trim().TrimEnd('.');
                if (h.Length > 0 && !hosts.Contains(h, StringComparer.OrdinalIgnoreCase)) hosts.Add(h);
            };
            add(computer);
            add(dnsName);
            IPAddress ipv4 = (addresses ?? Enumerable.Empty<IPAddress>())
                .FirstOrDefault(a => a != null && a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a));
            if (ipv4 != null) add(ipv4.ToString());
            return hosts;
        }

        /// <summary>
        /// Why the connection failed. <paramref name="errors"/>: the error of each name tried, in the
        /// order of <paramref name="hosts"/>. The first name failed with another error than a credential
        /// conflict: that error. Every name had a conflict: how to close the other connection. Another
        /// name failed otherwise: the same, with that error. Pure, unit-tested.
        /// </summary>
        internal static string FailureMessage(string computer, IList<string> hosts, IList<int> errors, Func<int, string> describe)
        {
            if (errors == null || errors.Count == 0) return null;
            if (errors[0] != ERROR_SESSION_CREDENTIAL_CONFLICT) return describe(errors[0]);
            for (int i = 1; i < errors.Count; i++)
            {
                if (errors[i] == ERROR_SESSION_CREDENTIAL_CONFLICT) continue;
                string host = hosts != null && i < hosts.Count ? hosts[i] : "?";
                return Localization.F("NetworkShare.CredentialConflictOther",
                    "{0} already has a network connection from this Windows session with another account (Explorer window, mapped drive). Close it (net use \\\\{0}\\IPC$ /delete) or close the Explorer windows, then try again. Connecting as {1} failed too: {2}",
                    computer, host, describe(errors[i]));
            }
            return Localization.F("NetworkShare.CredentialConflict",
                "{0} already has a network connection from this Windows session with another account (Explorer window, mapped drive). Close it (net use \\\\{0}\\IPC$ /delete) or close the Explorer windows, then try again.",
                computer);
        }

        /// <summary>Disconnects only what this instance connected.</summary>
        public void Dispose()
        {
            if (connected) WNetCancelConnection2(Root, 0, true);
        }
    }
}
