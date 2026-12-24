using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.NetCoreServer;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>The socket layer under the server, with real connections on this machine.</summary>
[TestClass]
public class TcpReceiveTests
{
    private sealed class Session : TcpSession
    {
        private readonly Recorder _server;

        public Session(Recorder server) : base(server)
        {
            _server = server;
        }

        protected override void OnReceived(byte[] buffer, long offset, long size)
        {
            _server.Largest = Math.Max(_server.Largest, size);
            _server.Received.AddOrUpdate(Id, size, (_, total) => total + size);

            // slower than what arrives, so that there is always more waiting
            Thread.Sleep(2);
        }
    }

    private sealed class Recorder : TcpServer
    {
        public readonly ConcurrentDictionary<Guid, long> Received = new();
        public long Largest;

        public Recorder() : base(IPAddress.Loopback, 0)
        {
        }

        protected override TcpSession CreateSession()
        {
            return new Session(this);
        }
    }

    /// <summary>A connection that never stops sending, which starts before the server has got to it.</summary>
    private static (System.Net.Sockets.TcpClient, Task) Flood(IPEndPoint server, CancellationToken stop)
    {
        var client = new System.Net.Sockets.TcpClient();
        client.Connect(server);
        var stream = client.GetStream();
        var block = new byte[256 * 1024];
        var task = Task.Factory.StartNew(() =>
        {
            try
            {
                while (!stop.IsCancellationRequested) stream.Write(block);
            }
            catch (Exception)
            {
                // closed
            }
        }, TaskCreationOptions.LongRunning);
        return (client, task);
    }

    [TestMethod]
    public void AClientThatNeverStopsSendingDoesNotKeepOthersOutNorGrowTheReceiveBuffer()
    {
        var server = new Recorder { OptionReceiveBufferSize = 8192 };
        Assert.IsTrue(server.Start());
        using var stop = new CancellationTokenSource();
        try
        {
            var (flooder, sending) = Flood((IPEndPoint)server.Endpoint, stop.Token);
            using (flooder)
            {
                Thread.Sleep(500);
                using var other = new System.Net.Sockets.TcpClient();
                other.Connect((IPEndPoint)server.Endpoint);
                other.GetStream().Write(new byte[1]);

                Assert.IsTrue(SpinWait.SpinUntil(() => server.Received.Count == 2, 5000),
                    "the second connection was never read");
                Assert.IsTrue(server.Largest <= 64 * 1024, $"{server.Largest} bytes in one read");

                stop.Cancel();
                flooder.Close();
                sending.Wait(5000);
            }
        }
        finally
        {
            stop.Cancel();
            server.Stop();
        }
    }
}
