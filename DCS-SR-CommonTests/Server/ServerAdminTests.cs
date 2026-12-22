using System;
using System.IO;
using System.Net;
using System.Text.Json;
using System.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Server;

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
        CollectionAssert.Contains(OwnServer.Bans(), "127.0.0.3");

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

        // stopping must end it, also when the server starts again right away
        server.Stop();
        server.Restart();
        server.Stop();
        Thread.Sleep(500);
        File.Delete(server.ExportFile);
        Thread.Sleep(6000); // it is written every 5 s
        Assert.IsFalse(File.Exists(server.ExportFile), "still written after stopping");
    }
}
