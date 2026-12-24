using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>What waits to be sent to clients that do not read has a limit, each and all together.</summary>
[TestClass]
public class SendQueueLimitTests
{
    private const int Max = SRSClientSession.MaxQueuedBytes;

    private string _dir;
    private string _previousCfg;
    private ServerSync _server;

    [TestInitialize]
    public void Setup()
    {
        _previousCfg = ServerSettingsStore.CFG_FILE_NAME;
        _dir = Path.Combine(Path.GetTempPath(), "srs-queue-limit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        ServerSettingsStore.CFG_FILE_NAME = Path.Combine(_dir, "server.cfg");
        ServerSettingsStore.Instance.SetServerSetting(ServerSettingsKeys.UPNP_ENABLED, false);

        _server = new ServerSync(new ConcurrentDictionary<string, SRClientBase>(), new HashSet<IPAddress>(),
            new EventAggregator());
    }

    [TestCleanup]
    public void Cleanup()
    {
        ServerSettingsStore.CFG_FILE_NAME = _previousCfg;
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // temp folder, the OS cleans it
        }
    }

    /// <summary>A client that reads nothing: everything queued stays queued.</summary>
    private sealed class DeafSession : SRSClientSession
    {
        private long _queued;
        public int Disconnections;

        public DeafSession(ServerSync server, long queued = 0) : base(server, new HashSet<IPAddress>())
        {
            _queued = queued;
        }

        internal override long QueuedBytes => Interlocked.Read(ref _queued);

        protected override bool Enqueue(byte[] buffer, long offset, long size)
        {
            Interlocked.Add(ref _queued, size);
            return true;
        }

        public override bool Disconnect()
        {
            Interlocked.Increment(ref Disconnections);
            return true;
        }

        public void WaitForDisconnect()
        {
            Assert.IsTrue(SpinWait.SpinUntil(() => Disconnections > 0, 5000), "the session was not closed");
        }
    }

    [TestMethod]
    public void TheQueueNeverPassesTheLimit()
    {
        var session = new DeafSession(_server);
        var block = new byte[100_000];

        var taken = 0;
        while (session.SendAsync(block) && taken < 1000) taken++;

        Assert.AreEqual(Max / block.Length, taken);
        Assert.IsTrue(session.QueuedBytes <= Max, $"{session.QueuedBytes} queued");
        session.WaitForDisconnect();
    }

    [TestMethod]
    public void NothingMoreIsQueuedOnceAClientIsCutOff()
    {
        var session = new DeafSession(_server, Max);
        Assert.IsFalse(session.SendAsync(new byte[10]));
        Assert.IsFalse(session.SendAsync(new byte[10]));
        session.WaitForDisconnect();

        Assert.AreEqual(Max, session.QueuedBytes);
        Assert.AreEqual(1, session.Disconnections);
    }

    [TestMethod]
    public void ASingleMessageLargerThanTheLimitStillGoesOut()
    {
        var session = new DeafSession(_server);

        Assert.IsTrue(session.SendAsync(new byte[Max + 1]));
        Assert.AreEqual(0, session.Disconnections);
    }

    [TestMethod]
    public void PastTheTotalTheOnesWithTheMostWaitingAreCutOff()
    {
        var sessions = new List<DeafSession>
        {
            new(_server, 100), new(_server, 4000), new(_server, 0), new(_server, 3000), new(_server, 200)
        };

        ServerSync.CutSlowestClients(sessions, 7300);
        Assert.IsTrue(sessions.All(s => s.Disconnections == 0));

        ServerSync.CutSlowestClients(sessions, 1000);
        sessions[1].WaitForDisconnect();
        sessions[3].WaitForDisconnect();
        Assert.AreEqual(0, sessions[0].Disconnections + sessions[2].Disconnections + sessions[4].Disconnections);
    }
}
