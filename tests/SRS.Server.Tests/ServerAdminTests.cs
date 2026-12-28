using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Protocol;
using SRS.Server.Core;
using SRS.Tests.Support;

namespace SRS.Server.Tests;

/// <summary>Running a server: the HTTP API, kicking and banning, the client list file, stopping and restarting.</summary>
[TestClass]
[DoNotParallelize]
[TestCategory("Integration")]
public class ServerAdminTests
{
    [TestMethod]
    public void TheApiListsClientsToWhoeverHasTheKey()
    {
        using var server = new OwnServer();
        using var viper = server.Connect();
        viper.Join("Viper");

        Assert.AreEqual(HttpStatusCode.Unauthorized, server.Http("GET", "/clients", "wrong").Status);
        Assert.AreEqual(HttpStatusCode.NotFound, server.Http("GET", "/nothing").Status);

        var (status, body) = server.Http("GET", "/clients");
        Assert.AreEqual(HttpStatusCode.OK, status);
        using var json = JsonDocument.Parse(body);
        Assert.AreEqual("Viper", json.RootElement.GetProperty("Clients")[0].GetProperty("Name").GetString());
    }

    [TestMethod]
    public void VoiceWorksWithoutAUsableApiAddress() // was known bug #129
    {
        using var server = new OwnServer(s => s with { HttpServerAddress = "" });
        Assert.IsTrue(server.Server.IsRunning);
        using var viper = server.Connect();
        viper.Join("Viper");
    }

    [TestMethod]
    [DataRow("0.0.0.0", "http://*:8080/")]
    [DataRow("*", "http://*:8080/")]
    [DataRow("localhost", "http://localhost:8080/")]
    [DataRow("192.168.1.10", "http://192.168.1.10:8080/")]
    public void TheApiListensOnTheChosenAddress(string address, string prefix) // was known bug #264
    {
        Assert.AreEqual(prefix, HttpServer.Prefix(address, 8080));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)] // there it needs an administrator
    public void TheApiAnswersOnEveryAddress()
    {
        using var server = new OwnServer(s => s with { HttpServerAddress = "0.0.0.0" });
        Assert.AreEqual(HttpStatusCode.OK, server.Http("GET", "/clients").Status);
    }

    [TestMethod]
    [DataRow("/client/kick/guid{0}", DisplayName = "GUID straight after the path, as 2.4.1.0 wanted it")]
    [DataRow("/client/kick/guid/{0}", DisplayName = "GUID after a slash")]
    [DataRow("/client/kick/name{1}", DisplayName = "name straight after the path, as 2.4.1.0 wanted it")]
    [DataRow("/client/kick/name/{1}", DisplayName = "name after a slash")]
    public void TheApiKicks(string path)
    {
        using var server = new OwnServer();
        using var viper = server.Connect();
        var client = viper.Join("Viper 1-1 Zoë");

        var url = string.Format(path, client.ClientGuid, Uri.EscapeDataString(client.Name.ToUpperInvariant()));
        Assert.AreEqual(HttpStatusCode.OK, server.Http("POST", url).Status);
        TestServer.WaitFor(() => viper.Closed, "the client to be kicked");
        Assert.AreEqual(HttpStatusCode.NotFound, server.Http("POST", url).Status, "already gone");
    }

    [TestMethod]
    public void ABannedPlayerCannotComeBackEvenAfterARestart()
    {
        using var server = new OwnServer();
        using var viper = server.Connect("127.0.0.3");
        var client = viper.Join("Viper");

        Assert.AreEqual(HttpStatusCode.OK, server.Http("POST", "/client/ban/guid" + client.ClientGuid).Status);
        TestServer.WaitFor(() => viper.Closed, "the client to be banned");
        CollectionAssert.Contains(server.Bans(), "127.0.0.3");

        using (var again = server.Connect("127.0.0.3"))
        {
            TestServer.WaitFor(() => again.Closed, "the banned address to be refused");
        }

        server.Stop();
        server.Restart();
        using var afterRestart = server.Connect("127.0.0.3");
        TestServer.WaitFor(() => afterRestart.Closed, "the banned address to be refused after a restart");
        using var other = server.Connect();
        other.Join("Someone else");
    }

    [TestMethod]
    public void StoppingDisconnectsEveryoneAndTheServerCanStartAgain()
    {
        using var server = new OwnServer();
        using var viper = server.Connect();
        viper.Join("Viper");

        server.Stop();
        TestServer.WaitFor(() => viper.Closed, "the client to be disconnected");

        for (var i = 0; i < 3; i++)
        {
            server.Restart();
            using var again = server.Connect();
            again.Join("Viper");
            Assert.AreEqual(HttpStatusCode.OK, server.Http("GET", "/clients").Status);
            server.Stop();
        }
    }

    [TestMethod]
    public void TheClientListIsWrittenToAFileWhileTheServerRuns()
    {
        using var server = new OwnServer(s => s with { ClientExportEnabled = true });
        TestServer.WaitFor(() => File.Exists(server.ExportFile), "the client list file");

        server.Stop();
        Thread.Sleep(500);
        File.Delete(server.ExportFile);
        Thread.Sleep(6000); // it is written every 5 s
        Assert.IsFalse(File.Exists(server.ExportFile), "still written after stopping");
    }

    [TestMethod]
    public void VoiceWorksAfterQuickRestartsAndStoppingFreesItsPort() // was known bug #51
    {
        using var server = new OwnServer();
        for (var i = 0; i < 10; i++)
        {
            server.Stop();
            server.Restart();
            Assert.IsTrue(AnswersPings(server.Endpoint), $"voice after restart {i + 1}");
        }

        for (var i = 0; i < 10; i++)
        {
            server.Stop();
            using var port = new UdpClient(server.Endpoint);
            port.Close();
            server.Restart();
        }
    }

    private static bool AnswersPings(IPEndPoint server)
    {
        using var voice = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        voice.Client.ReceiveTimeout = 500;
        for (var attempt = 0; attempt < 4; attempt++)
            try
            {
                voice.Send(Encoding.ASCII.GetBytes(ShortGuid.NewGuid().ToString()), 22, server);
                IPEndPoint from = null;
                return voice.Receive(ref from).Length == 22;
            }
            catch (SocketException)
            {
                // no answer, or nobody there
            }

        return false;
    }

    [TestMethod]
    [DataRow(true, DisplayName = "TCP")]
    [DataRow(false, DisplayName = "UDP")]
    public void APortInUseIsReportedAndTheServerCanStartLater(bool tcp) // was known bug #51
    {
        using var server = new OwnServer();
        server.Stop();

        using (var other = new Socket(AddressFamily.InterNetwork, tcp ? SocketType.Stream : SocketType.Dgram, tcp ? ProtocolType.Tcp : ProtocolType.Udp))
        {
            other.ExclusiveAddressUse = true;
            other.Bind(new IPEndPoint(IPAddress.Any, server.Endpoint.Port));
            if (tcp) other.Listen();
            Assert.ThrowsExactly<SocketException>(server.Restart);
        }

        server.Restart();
        Assert.IsTrue(AnswersPings(server.Endpoint));
        using var viper = server.Connect();
        viper.Join("Viper");
    }

    [TestMethod]
    public void TwoServersInOneProgramKeepTheirClientsApart()
    {
        using var first = new OwnServer();
        using var second = new OwnServer(s => s with { CoalitionAudioSecurity = true });
        using var viper = first.Connect();
        using var hornet = second.Connect();
        viper.Join("Viper");
        hornet.Join("Hornet");

        StringAssert.Contains(first.Http("GET", "/clients").Body, "Viper");
        Assert.IsFalse(first.Http("GET", "/clients").Body.Contains("Hornet"));
        StringAssert.Contains(second.Http("GET", "/clients").Body, "Hornet");
    }

    [TestMethod]
    public void TheClientListFileCanBeARelativePath() // was known bug #52
    {
        using var server = new OwnServer(s => s with { ClientExportEnabled = true, ClientExportFilePath = "lists/players.json" });
        var file = Path.Combine(Path.GetDirectoryName(server.ExportFile)!, "lists", "players.json");
        TestServer.WaitFor(() => File.Exists(file), "the client list file");
    }

    [TestMethod]
    public void QuickRestartsDoNotAddUpExports() // was known bug #48
    {
        using var lotAtc = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var server = new OwnServer(s => s with
        {
            LotATCExportEnabled = true, LotATCExportAddress = "127.0.0.1",
            LotATCExportPort = ((IPEndPoint)lotAtc.Client.LocalEndPoint).Port
        });
        for (var i = 0; i < 4; i++)
        {
            server.Stop();
            server.Restart();
        }

        Thread.Sleep(1000); // each start exports once at once
        IPEndPoint from = null;
        while (lotAtc.Available > 0) lotAtc.Receive(ref from);
        Thread.Sleep(4500); // sent every 2 s
        var sent = 0;
        for (; lotAtc.Available > 0; sent++) lotAtc.Receive(ref from);
        Assert.IsTrue(sent is >= 1 and <= 3, $"{sent} exports in 4.5 s");
    }

    [TestMethod]
    public void ClientsConnectingWhileTheServerStopsDoNotCrashIt() // was known bug #50
    {
        using var server = new OwnServer();
        using var done = new ManualResetEventSlim();
        var clients = Enumerable.Range(0, 4).Select(_ => new Thread(() =>
        {
            while (!done.IsSet)
                try
                {
                    using var c = new TcpClient();
                    c.Connect(server.Endpoint);
                    c.Client.LingerState = new LingerOption(true, 0); // reset, not a polite goodbye
                }
                catch (SocketException)
                {
                    Thread.Sleep(1);
                }
        })).ToList();
        clients.ForEach(c => c.Start());
        for (var i = 0; i < 150; i++)
        {
            server.Stop();
            server.Restart();
        }

        done.Set();
        clients.ForEach(c => c.Join());
        using var viper = server.Connect();
        viper.Join("Viper");
    }
}
