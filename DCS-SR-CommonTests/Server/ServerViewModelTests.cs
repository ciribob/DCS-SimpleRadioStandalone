using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Ciribob.DCS.SimpleRadio.Standalone.Server.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Server;

/// <summary>The windows of the server without the windows, on a real server.</summary>
[TestClass]
[DoNotParallelize]
[TestCategory("Integration")]
public class ServerViewModelTests
{
    private readonly FakeAdmin _admin = new();

    [TestMethod]
    public async Task ItStopsAndStarts()
    {
        using var server = new OwnServer();
        var main = New(server);
        Assert.IsTrue(main.IsRunning);
        Assert.AreEqual(server.Endpoint.Port, main.Port);

        await main.StartStopCommand.ExecuteAsync(null);
        Assert.IsFalse(main.IsRunning || server.Server.IsRunning);

        var other = new TcpListener(IPAddress.Any, main.Port) { ExclusiveAddressUse = true };
        other.Start();
        await main.StartStopCommand.ExecuteAsync(null);
        other.Stop();
        Assert.IsFalse(main.IsRunning);
        Assert.AreEqual($"failed on {main.Port}", _admin.Log.Single());

        await main.StartStopCommand.ExecuteAsync(null);
        Assert.IsTrue(main.IsRunning);
    }

    [TestMethod]
    public async Task ItListsKicksAndMutesClients()
    {
        using var server = new OwnServer();
        var main = New(server);
        using var viper = server.Connect();
        using var hornet = server.Connect();
        viper.Join("Viper");
        main.Clients.Refresh();
        var row = main.Clients.Clients.Single();
        Assert.AreEqual("Viper 2 ---", $"{row.Name} {row.Coalition} {row.Transmitting}");

        hornet.Join("Hornet", 1);
        main.Refresh();
        main.Clients.Refresh();
        Assert.AreEqual(2, main.ClientCount);
        Assert.AreEqual("Viper, Hornet", string.Join(", ", main.Clients.Clients.Select(c => c.Name)));
        Assert.AreSame(row, main.Clients.Clients[0], "Rows stay, or a click could miss");

        var client = server.Server.Clients.Single(c => c.Name == "Viper");
        client.TransmittingFrequency = "251.000";
        client.LastTransmissionReceived = DateTime.Now;
        client.Name = "Viper 1-1";
        main.Clients.Refresh();
        Assert.AreEqual("Viper 1-1 251.000", $"{row.Name} {row.Transmitting}");
        client.LastTransmissionReceived = DateTime.Now.AddMilliseconds(-201);
        main.Clients.Refresh();
        Assert.AreEqual("---", row.Transmitting);

        row.ToggleMuteCommand.Execute(null);
        Assert.IsTrue(client.Muted && row.IsMuted);
        row.ToggleMuteCommand.Execute(null);
        Assert.IsFalse(client.Muted || row.IsMuted);

        await row.KickCommand.ExecuteAsync(null);
        await row.BanCommand.ExecuteAsync(null);
        Assert.AreEqual("kick Viper 1-1?, ban Viper 1-1?", string.Join(", ", _admin.Log));
        Assert.HasCount(2, server.Server.Clients, "The answer was no");
        Assert.IsEmpty(server.Bans());

        _admin.Answer = true;
        await row.KickCommand.ExecuteAsync(null);
        TestServer.WaitFor(() => viper.Closed, "the client to be kicked");
        TestServer.WaitFor(() => server.Server.Clients.Count == 1, "the client to leave");
        main.Clients.Refresh();
        Assert.AreEqual("Hornet", main.Clients.Clients.Single().Name);

        await main.Clients.Clients.Single().BanCommand.ExecuteAsync(null);
        TestServer.WaitFor(() => hornet.Closed, "the client to be banned");
        CollectionAssert.Contains(server.Bans(), "127.0.0.1");
    }

    [TestMethod]
    public void WhatIsTypedIsSavedLaterOrWhenTheWindowCloses()
    {
        using var server = new OwnServer();
        var main = New(server);
        var changes = 0;
        server.Settings.Changed += (_, _) => Interlocked.Increment(ref changes);

        foreach (var text in new[] { "2", "25", "251 " }) main.Settings.TestFrequencies.Text = text;
        main.Refresh();
        Assert.AreEqual(0, changes, "Still typing");
        Assert.AreEqual("251", main.Settings.TestFrequencies.Text);
        Thread.Sleep(550);
        main.Refresh();
        main.Refresh();
        Assert.AreEqual("251", server.Settings.Current.TestFrequencies);
        Assert.AreEqual(1, changes);

        main.Settings.ExternalAwacsBluePassword.Text = "secret";
        main.Close();
        Assert.AreEqual("secret", server.Settings.Current.ExternalAwacsBluePassword);
        Assert.IsFalse(server.Server.IsRunning);
    }

    [TestMethod]
    public async Task AnUpdateIsOffered()
    {
        using var server = new OwnServer();
        var main = New(server);
        await main.CheckForUpdateAsync();
        Assert.IsEmpty(_admin.Log);

        _admin.Update = new Update("stable", "page");
        await main.CheckForUpdateAsync();
        Assert.AreEqual("update to stable?, update failed, open page", string.Join(", ", _admin.Log));
    }

    private ServerViewModel New(OwnServer server)
    {
        return new ServerViewModel(server.Server, server.Settings, _admin, _admin);
    }

    private sealed class FakeAdmin : IServerDialogs, IUpdates
    {
        public List<string> Log { get; } = [];
        public bool Answer { get; set; }
        public Update Update { get; set; }

        public Task ShowStartFailedAsync(string reason, int port)
        {
            return Add($"failed on {port}");
        }

        public Task<bool> AskToKickAsync(string player)
        {
            Add($"kick {player}?");
            return Task.FromResult(Answer);
        }

        public Task<bool> AskToBanAsync(string player)
        {
            Add($"ban {player}?");
            return Task.FromResult(Answer);
        }

        public void Open(string page)
        {
            Add($"open {page}");
        }

        public Task<UpdateAnswer> AskToUpdateAsync(Update update)
        {
            Add($"update to {update.Branch}?");
            return Task.FromResult(UpdateAnswer.Install);
        }

        public Task ShowUpdateFailedAsync()
        {
            return Add("update failed");
        }

        public Task<Update> FindAsync(bool betaAllowed)
        {
            return Task.FromResult(Update);
        }

        public bool Install(Update update)
        {
            return false;
        }

        private Task Add(string entry)
        {
            Log.Add(entry);
            return Task.CompletedTask;
        }
    }
}