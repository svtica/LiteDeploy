// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    NetworkShareTests.cs
// Author:  LiteDeploy contributors
// Date:    2026-12-01
// Purpose: Connection to ADMIN$ after a credential conflict (error 1219): the
//          other names of the computer to try, and the message when every
//          name fails. No network: pure functions only.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LiteDeploy.Tests
{
    [TestClass]
    public class NetworkShareTests
    {
        const int Conflict = NetworkShare.ERROR_SESSION_CREDENTIAL_CONFLICT;
        const int AccessDenied = 5;

        [TestInitialize]
        public void Init()
        {
            Localization.Initialize(Localization.English);
        }

        [TestCleanup]
        public void Cleanup()
        {
            Localization.Initialize(Localization.English);
        }

        static String Describe(int error)
        {
            return "error " + error;
        }

        [TestMethod]
        public void CandidateHosts_NameThenDnsNameThenIPv4()
        {
            List<String> hosts = NetworkShare.CandidateHosts("PC01", "pc01.example.com", new[] { IPAddress.Parse("192.0.2.10") });
            CollectionAssert.AreEqual(new[] { "PC01", "pc01.example.com", "192.0.2.10" }, hosts);
        }

        [TestMethod]
        public void CandidateHosts_FullNameGiven_NoDuplicate()
        {
            List<String> hosts = NetworkShare.CandidateHosts("pc01.example.com", "PC01.example.com.", new[] { IPAddress.Parse("192.0.2.10") });
            CollectionAssert.AreEqual(new[] { "pc01.example.com", "192.0.2.10" }, hosts, "same name (case, trailing dot)");
        }

        [TestMethod]
        public void CandidateHosts_AddressGiven_NoDuplicate()
        {
            List<String> hosts = NetworkShare.CandidateHosts("192.0.2.10", "pc01.example.com", new[] { IPAddress.Parse("192.0.2.10") });
            CollectionAssert.AreEqual(new[] { "192.0.2.10", "pc01.example.com" }, hosts);
        }

        [TestMethod]
        public void CandidateHosts_DnsFailure_OnlyTheNameGiven()
        {
            CollectionAssert.AreEqual(new[] { "PC01" }, NetworkShare.CandidateHosts("PC01", null, null));
            CollectionAssert.AreEqual(new[] { "PC01" }, NetworkShare.CandidateHosts(" PC01 ", "", new IPAddress[0]), "trimmed");
        }

        [TestMethod]
        public void CandidateHosts_IgnoresIPv6AndLoopback()
        {
            IPAddress[] addresses = { IPAddress.Parse("2001:db8::10"), IPAddress.Parse("127.0.0.1"), IPAddress.Parse("192.0.2.10"), IPAddress.Parse("192.0.2.11") };
            List<String> hosts = NetworkShare.CandidateHosts("PC01", "pc01.example.com", addresses);
            CollectionAssert.AreEqual(new[] { "PC01", "pc01.example.com", "192.0.2.10" }, hosts, "the first IPv4 address only");
            CollectionAssert.AreEqual(new[] { "PC01" }, NetworkShare.CandidateHosts("PC01", null, new[] { IPAddress.Parse("2001:db8::10") }));
        }

        [TestMethod]
        public void FailureMessage_EveryNameInConflict_SaysHowToCloseTheOtherConnection()
        {
            String message = NetworkShare.FailureMessage("PC01", new[] { "PC01", "pc01.example.com", "192.0.2.10" }, new[] { Conflict, Conflict, Conflict }, Describe);
            StringAssert.StartsWith(message, "PC01 already has a network connection from this Windows session with another account");
            StringAssert.Contains(message, @"net use \\PC01\IPC$ /delete");
            Assert.IsFalse(message.Contains("error "), "no other error to report");
        }

        [TestMethod]
        public void FailureMessage_OnlyTheNameGiven_StillTheConflictMessage()
        {
            String message = NetworkShare.FailureMessage("PC01", new[] { "PC01" }, new[] { Conflict }, Describe);
            StringAssert.Contains(message, @"net use \\PC01\IPC$ /delete");
        }

        [TestMethod]
        public void FailureMessage_AnotherNameFailedOtherwise_AddsThatError()
        {
            String message = NetworkShare.FailureMessage("PC01", new[] { "PC01", "pc01.example.com", "192.0.2.10" }, new[] { Conflict, Conflict, AccessDenied }, Describe);
            StringAssert.Contains(message, @"net use \\PC01\IPC$ /delete");
            StringAssert.Contains(message, "192.0.2.10");
            StringAssert.EndsWith(message, "error 5");
        }

        [TestMethod]
        public void FailureMessage_FirstNameFailedOtherwise_ThatError()
        {
            Assert.AreEqual("error 5", NetworkShare.FailureMessage("PC01", new[] { "PC01" }, new[] { AccessDenied }, Describe));
        }

        [TestMethod]
        public void FailureMessage_French()
        {
            Localization.Initialize(Localization.French);
            String message = NetworkShare.FailureMessage("PC01", new[] { "PC01", "192.0.2.10" }, new[] { Conflict, AccessDenied }, Describe);
            StringAssert.StartsWith(message, "PC01 a déjà une connexion réseau");
            StringAssert.Contains(message, @"net use \\PC01\IPC$ /delete");
            StringAssert.Contains(message, "\u00a0: error 5", "Quebec typography");
        }
    }
}
