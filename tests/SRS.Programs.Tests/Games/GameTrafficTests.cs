using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Adapters.DCS;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.State;

namespace SRS.Programs.Tests.Games;

/// <summary>What DCS, LotATC, VAICOM and command programs send and get back, over real sockets.</summary>
[TestClass]
[DoNotParallelize]
public class GameTrafficTests
{
    private const string Hornet =
        """
        {"name":"Viper 1","unit":"FA-18C_hornet","unitId":42,"seat":1,"inAircraft":true,"selected":1,"control":0,
         "latLng":{"lat":42.5,"lng":41.5,"alt":3000},
         "radios":[{"name":"Intercom","freq":100,"modulation":2,"volume":1},
                   {"name":"ARC-210","freq":251000000,"modulation":0,"volume":0.5,"freqMin":118000000,"freqMax":399975000}]}
        """;

    private static readonly LatLngPosition Tbilisi = new() { lat = 41.7, lng = 44.8, alt = 500 };

    [TestMethod]
    public void TheDCSExportSetsTheRadiosAndIsAnswered()
    {
        using var game = new GameDriver();
        game.Export(Hornet, () => game.Sent.Count > 0);

        Assert.IsTrue(game.Player.RadioSource.IsConnected);
        Assert.AreEqual("Viper 1", game.Name);
        Assert.AreEqual(251000000, game.Player.Radios.radios[1].freq);

        var (sent, full) = game.Sent[0];
        Assert.IsTrue(full);
        Assert.AreEqual("Viper 1", sent.Name);
        Assert.AreEqual(game.Guid, sent.ClientGuid);
        Assert.AreEqual(251000000, sent.RadioInfo.radios[1].freq);
        Assert.AreEqual(42u, sent.RadioInfo.unitId);
        Assert.AreEqual(42.5, sent.LatLngPosition.lat);
        Assert.IsTrue(sent.AllowRecord);
        Assert.AreEqual((ushort)7, (ushort)sent.DISEntityId);

        foreach (var program in new[] { game.Info, game.Other })
        {
            var answer = GameDriver.Receive(program);
            Assert.EndsWith("\n", answer);
            using var json = JsonDocument.Parse(answer);
            Assert.AreEqual(251000000,
                json.RootElement.GetProperty("RadioInfo").GetProperty("radios")[1].GetProperty("freq").GetDouble());
            Assert.AreEqual(11, json.RootElement.GetProperty("TunedClients").GetArrayLength());
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void DCSIsToldWhoControlsTheTransponderButTheServerIsNot(int control) // was known bug #222
    {
        using var game = new GameDriver();
        game.Export(Hornet.Replace("\"seat\":1", $"\"seat\":1,\"iff\":{{\"control\":{control},\"status\":1,\"mode3\":1200}}"),
            () => game.Sent.Count > 0);

        using var json = JsonDocument.Parse(GameDriver.Receive(game.Info));
        var iff = json.RootElement.GetProperty("RadioInfo").GetProperty("iff");
        Assert.AreEqual(control, iff.GetProperty("control").GetInt32());
        Assert.AreEqual(1200, iff.GetProperty("mode3").GetInt32());
        Assert.AreEqual(Transponder.IFFControlMode.DISABLED, game.Sent[0].Client.RadioInfo.iff.control);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DCSIsToldWhoIsHeard(bool onGuard)
    {
        var anna = Guid.NewGuid();
        var radio = DCSRadio.From(new Radio());
        radio.Show(null, true);
        Assert.IsTrue(radio is { IsSending: true, IsReceiving: false, IsReceivingSecondary: false });

        radio.Show(new RadioReceivingState { LastReceivedAt = MonotonicClock.Ticks, IsSecondary = onGuard, Sender = anna }, false);
        Assert.AreEqual((!onGuard, onGuard, false), (radio.IsReceiving, radio.IsReceivingSecondary, radio.IsSending));
        Assert.AreEqual((onGuard ? Guid.Empty : anna, onGuard ? anna : Guid.Empty), (radio.ReceivedFrom, radio.ReceivedSecondaryFrom));

        var ended = DCSRadio.From(new Radio());
        ended.Show(new RadioReceivingState { LastReceivedAt = MonotonicClock.Ticks, HasEnded = true }, false);
        Assert.IsFalse(ended.IsReceiving);
    }

    [TestMethod]
    public void TheDCSExportIsIgnoredInExternalAWACSMode()
    {
        using var game = new GameDriver();
        game.Player.ExternalAWACSSelected = true;
        game.Export(Hornet, () => game.Player.RadioSource.IsConnected);

        Thread.Sleep(100);
        Assert.IsEmpty(game.Sent);
        Assert.AreEqual("Me", game.Name);
        Assert.AreNotEqual(251000000, game.Player.Radios.radios[1].freq);
    }

    [TestMethod]
    public void ExternalAWACSModeKeepsItsSideAndName() // was known bug #208
    {
        using var game = new GameDriver();
        game.Player.ExternalAWACSSelected = true;
        game.Player.Side.side = 2;
        game.GameGui("""{"name":"Spectator","side":0,"seat":0}""", () => game.Player.IdentitySource.IsConnected);
        Assert.AreEqual(2, game.Player.Side.side);
        Assert.AreEqual("Me", game.Name);

        game.Player.ExternalAWACSSelected = false;
        game.GameGui("""{"name":"Spectator","side":0,"seat":0}""", () => game.Name == "Spectator");
        Assert.AreEqual(0, game.Player.Side.side);
    }

    [TestMethod]
    [DataRow("Unknown")]
    [DataRow(" ")]
    public void APlaceholderNameIsNotTaken(string name)
    {
        using var game = new GameDriver();
        game.Export(Hornet.Replace("Viper 1", name), () => game.Sent.Count > 0);
        Assert.AreEqual("Me", game.Name);
        Assert.AreEqual("Me", game.Sent[0].Client.Name);
    }

    [TestMethod]
    public void RubbishDoesNotStopAnyListener()
    {
        using var game = new GameDriver();
        foreach (var port in GameDriver.IncomingPorts)
            using (var socket = new UdpClient())
                foreach (var rubbish in new[] { "", "rubbish", "null", "[]", "{\"radios\":null}" })
                    socket.Send(System.Text.Encoding.UTF8.GetBytes(rubbish), new IPEndPoint(IPAddress.Loopback, port));

        game.Export(Hornet, () => game.Player.Radios.unitId == 42);
        game.GameGui("""{"name":"Viper 1","side":1,"seat":0}""", () => game.Player.Side.side == 1);
        game.LotATC("""{"controller":{"altitude":1,"latitude":45,"longitude":39}}""",
            () => game.Player.PositionSource.IsConnected);
        game.Command("""{"Command":1,"RadioId":1}""", () => game.Player.Radios.selected == 1);
    }

    [TestMethod]
    public void TheGameWindowSetsSideSeatAndName()
    {
        using var game = new GameDriver();
        game.GameGui("""{"name":"Viper 1","side":2,"seat":1}""", () => game.Player.IdentitySource.IsConnected);

        Assert.AreEqual("Viper 1", game.Name);
        Assert.AreEqual(2, game.Player.Side.side);
        Assert.AreEqual(1, game.Player.Side.seat);

        var (sent, full) = game.Sent[0];
        Assert.IsFalse(full);
        Assert.IsNull(sent.RadioInfo);
        Assert.AreEqual("Viper 1", sent.Name);
        Assert.AreEqual(2, sent.Coalition);
        Assert.AreEqual(1, sent.Seat);
    }

    [TestMethod]
    public void DCSIsAskedAboutTerrainInGroupsOfTen()
    {
        using var game = new GameDriver();
        for (var i = 0; i < 12; i++) GameDriver.OtherClient($"client-{i:00}-------------", Tbilisi);
        GameDriver.OtherClient("nowhere", new LatLngPosition());
        GameDriver.OtherClient(game.Guid, Tbilisi);
        game.Player.Side.LngLngPosition = new LatLngPosition { lat = 42, lng = 42, alt = 100 };

        Assert.AreEqual(0, Waiting(game.DCSLineOfSight, 700), "the server doesn't limit line of sight");
        GameDriver.Server("LOS_ENABLED", "true");

        var asked = Enumerable.Range(0, 2).Select(_ => GameDriver.Receive(game.DCSLineOfSight)).ToList();
        Assert.IsTrue(asked.All(json => json.EndsWith("\n")));
        var requests = asked.Select(json => JsonDocument.Parse(json).RootElement.EnumerateArray().ToList()).ToList();
        CollectionAssert.AreEquivalent(new[] { 10, 2 }, requests.Select(r => r.Count).ToList());
        Assert.AreEqual("""{"id":"ID","seq":1,"unitId":0,"position":{"alt":500,"lat":41.7,"lng":44.8}}""",
            requests.SelectMany(r => r).Single(r => r.GetProperty("seq").GetInt64() == 1).GetRawText()
                .Replace(requests[0][0].GetProperty("id").GetString()!, "ID"));
        CollectionAssert.AreEquivalent(Enumerable.Range(0, 12).Select(i => $"client-{i:00}-------------").ToList(),
            requests.SelectMany(r => r).Select(r => r.GetProperty("id").GetString()).ToList());
    }

    [TestMethod]
    public void DCSSaysWhatIsInBetween()
    {
        using var game = new GameDriver();
        var client = GameDriver.OtherClient("Anna", Tbilisi);
        game.Player.Side.LngLngPosition = new LatLngPosition { lat = 42, lng = 42, alt = 100 };
        GameDriver.Server("LOS_ENABLED", "true");

        var first = Asked();
        game.LineOfSight($$$"""
            [{"id":"gone","seq":1,"clear":true},
             {"id":"{{{client.ClientGuid}}}","seq":{{{first}}},"clear":false,"edge":1.5,"myHeight":20,"otherHeight":30,"seaShare":0.25,
              "myPosition":{"lat":42,"lng":42,"alt":101},"theirPosition":{"lat":41.7,"lng":44.8,"alt":502}}]
            """, () => client.Terrain != null);
        Assert.AreEqual(new GroundPath(1.5, 20, 30, 0.25), client.Terrain!.Ground);
        Assert.AreEqual(101, client.Terrain.MyPosition!.alt);
        Assert.AreEqual(502, client.Terrain.TheirPosition!.alt);

        // it asks again at once. An answer to an older question doesn't count
        var second = Asked();
        Assert.IsGreaterThan(first, second);
        game.LineOfSight(Clear(second), () => client.Terrain.Ground == null);
        var third = Asked();
        client.Terrain = null;
        for (var i = 0; i < 3; i++) game.LineOfSight(Clear(second), () => true);
        Thread.Sleep(100);
        Assert.IsNull(client.Terrain);
        game.LineOfSight(Clear(third), () => client.Terrain != null);

        // nothing old is left when it no longer matters
        GameDriver.Server("LOS_ENABLED", "false");
        Assert.IsTrue(SpinWait.SpinUntil(() => client.Terrain == null, 5000));

        long Asked() => JsonDocument.Parse(GameDriver.Receive(game.DCSLineOfSight)).RootElement[0].GetProperty("seq").GetInt64();
        string Clear(long number) => $$"""[{"id":"{{client.ClientGuid}}","seq":{{number}},"clear":true,"seaShare":1} ]""";
    }

    [TestMethod]
    public void DCSIsNotAskedAboutThoseNobodyCouldHear()
    {
        using var game = new GameDriver();
        game.Player.Side.LngLngPosition = new LatLngPosition { lat = 42, lng = 42, alt = 100 };
        game.Player.Side.side = 2;
        GameDriver.OtherClient("red", Tbilisi).Coalition = 1;
        GameDriver.OtherClient("far", new LatLngPosition { lat = -40, lng = 10, alt = 100 }).Coalition = 2;
        GameDriver.OtherClient("blue", new LatLngPosition { lat = 42.1, lng = 42.2, alt = 100 }).Coalition = 2;
        GameDriver.Server("COALITION_AUDIO_SECURITY", "true");
        GameDriver.Server("DISTANCE_ENABLED", "true");
        GameDriver.Server("LOS_ENABLED", "true");

        var asked = JsonDocument.Parse(GameDriver.Receive(game.DCSLineOfSight)).RootElement.EnumerateArray()
            .Select(request => request.GetProperty("id").GetString()![..4]).ToList();
        CollectionAssert.AreEqual(new[] { "blue" }, asked);
    }

    [TestMethod]
    public void LotATCPlacesAControllerWithoutAnAircraft()
    {
        using var game = new GameDriver();
        game.LotATC(Controller(45, 39, 34, "DCS Airspace"), () => game.Player.PositionSource.IsConnected);
        Thread.Sleep(50);

        Assert.AreEqual("DCS Airspace", game.ToolName);
        Assert.AreEqual(45, game.Player.Side.LngLngPosition.lat);
        Assert.AreEqual(39, game.Player.Side.LngLngPosition.lng);
        Assert.AreEqual(84, game.Player.Side.LngLngPosition.alt);
        Assert.IsEmpty(game.Sent, "the server doesn't need positions");

        GameDriver.Server("DISTANCE_ENABLED", "true");
        game.LotATC(Controller(46, 39, 34, null), () => game.Sent.Count > 0);
        Assert.AreEqual(46, game.Sent[0].Client.LatLngPosition.lat);
        Assert.IsFalse(game.Sent[0].Full);
        Assert.AreEqual("DCS Airspace", game.ToolName);

        // at most every 5 seconds
        game.LotATC(Controller(47, 39, 34, null), () => game.Player.Side.LngLngPosition.lat == 47);
        Thread.Sleep(50);
        Assert.HasCount(1, game.Sent);
    }

    [TestMethod]
    public void LotATCDoesNotMoveAnAircraft()
    {
        using var game = new GameDriver();
        game.Export(Hornet, () => game.Sent.Count > 0);
        game.LotATC(Controller(45, 39, 34, null), () => game.Player.PositionSource.IsConnected);
        Thread.Sleep(50);
        Assert.AreEqual(42.5, game.Player.Side.LngLngPosition.lat);
    }

    [TestMethod]
    public void LotATCIsAskedAboutTerrain()
    {
        using var game = new GameDriver();
        GameDriver.Server("LOS_ENABLED", "true");
        var client = GameDriver.OtherClient("Anna", Tbilisi);
        GameDriver.OtherClient("nowhere", new LatLngPosition());
        game.LotATC(Controller(45, 39, 34, null), () => game.Player.PositionSource.IsConnected);

        Assert.AreEqual(
            """{"long1":39,"lat1":45,"alt1":84,"lat2":41.7,"long2":44.8,"alt2":500,"clientId":"Anna------------------"}""" + "\n",
            GameDriver.Receive(game.LotATCLineOfSight));

        game.LotATC("""{"los":{"clientId":"Anna------------------","see":false}}""", () => client.IsVisible == false);
        game.LotATC("""{"los":{"clientId":"Anna------------------","see":true}}""", () => client.IsVisible == true);
    }

    [TestMethod]
    public void VAICOMStopsTransmissionsIfAllowed()
    {
        using (var game = new GameDriver(settings => settings with { AllowTransmitInhibit = true }))
        {
            Assert.IsFalse(game.TransmitInhibited);
            game.VAICOM("""{"InhibitTX":true,"MessageType":1}""", () => game.TransmitInhibited);
            game.VAICOM("""{"inhibittx":false,"messagetype":1}""", () => !game.TransmitInhibited);
        }

        using (var game = new GameDriver(settings => settings with { AllowTransmitInhibit = false }))
        {
            var start = DateTime.UtcNow;
            game.VAICOM("""{"InhibitTX":true,"MessageType":1}""",
                () => DateTime.UtcNow - start > TimeSpan.FromMilliseconds(500));
            Assert.IsFalse(game.TransmitInhibited);
        }
    }

    [TestMethod]
    public void EveryCommandWorks()
    {
        using var game = new GameDriver();
        game.Player.Change(Aircraft);

        Command("""{"Command":12,"RadioId":1,"Frequency":252}""", () => game.Player.Radios.radios[1].freq == 252000000);
        Command("""{"command":0,"radioid":1,"frequency":1}""", () => game.Player.Radios.radios[1].freq > 252500000);
        Command("""{"Command":1,"RadioId":2}""", () => game.Player.Radios.selected == 2);
        Command("""{"Command":11,"RadioId":1,"Enabled":true}""", () => game.Player.Radios.radios[1].secFreq == 1);
        Command("""{"Command":11,"RadioId":1,"Enabled":false}""", () => game.Player.Radios.radios[1].secFreq == 0);
        Command("""{"Command":5,"RadioId":1,"Volume":0.3}""", () => Math.Abs(game.Player.Radios.radios[1].volume - 0.3f) < 0.001);
        Command("""{"Command":6,"Enabled":true}""", () => game.Player.Radios.iff.status == Transponder.IFFStatus.NORMAL);
        Command("""{"Command":7,"Code":31}""", () => game.Player.Radios.iff.mode1 == 31);
        Command("""{"Command":13,"Code":1234}""", () => game.Player.Radios.iff.mode2 == 1234);
        Command("""{"Command":8,"Code":4321}""", () => game.Player.Radios.iff.mode3 == 4321);
        Command("""{"Command":9,"Enabled":true}""", () => game.Player.Radios.iff.mode4);
        Command("""{"Command":10,"Enabled":true}""", () => game.Player.Radios.iff.status == Transponder.IFFStatus.IDENT);
        Command("""{"Command":15,"RadioId":1,"Enabled":true}""", () => game.Player.Radios.radios[1].retransmit);
        Command("""{"Command":17,"Enabled":true}""", () => game.Player.Radios.simultaneousTransmission);
        Command("""{"Command":19,"RadioId":1,"Enabled":true}""", () => game.Player.Radios.radios[1].simul);
        Command("""{"Command":20,"RadioId":3}""", () => game.Player.IntercomOffset == 3);

        void Command(string json, Func<bool> until) => game.Command(json, until);
    }

    [TestMethod]
    public void StoppingFreesThePortsAndDisconnects()
    {
        using var game = new GameDriver();
        game.Export(Hornet, () => game.Player.RadioSource.IsConnected);
        game.GameGui("""{"name":"Viper 1","side":2,"seat":1}""", () => game.Player.IdentitySource.IsConnected);

        game.Stop();
        Assert.IsFalse(game.Player.RadioSource.IsConnected);
        Assert.IsFalse(game.Player.IdentitySource.IsConnected);
        foreach (var port in GameDriver.IncomingPorts) new UdpClient(port).Dispose();
    }

    private static void Aircraft(PlayerRadios radios)
    {
        radios.control = PlayerRadios.RadioSwitchControls.HOTAS;
        radios.simultaneousTransmissionControl =
            PlayerRadios.SimultaneousTransmissionControl.ENABLED_INTERNAL_SRS_CONTROLS;
        radios.unitId = PlayerRadios.UnitIdOffset;
        radios.LastUpdate = MonotonicClock.Ticks;
        radios.iff = new Transponder { control = Transponder.IFFControlMode.OVERLAY };
        for (var i = 0; i < 3; i++)
        {
            var radio = radios.radios[i];
            radio.modulation = i == 0 ? Modulation.INTERCOM : Modulation.AM;
            radio.freq = 251000000;
            radio.freqMin = 118000000;
            radio.freqMax = 399975000;
            radio.freqMode = radio.guardFreqMode = Radio.FreqMode.OVERLAY;
            radio.volMode = Radio.VolumeMode.OVERLAY;
            radio.rtMode = Radio.RetransmitMode.OVERLAY;
        }
    }

    private static string Controller(double latitude, double longitude, double altitude, string name)
    {
        return JsonSerializer.Serialize(new Dictionary<string, object>
            { ["controller"] = new { altitude, latitude, longitude, isFlying = false, displayName = name } });
    }

    private static int Waiting(UdpClient socket, int milliseconds)
    {
        Thread.Sleep(milliseconds);
        return socket.Available;
    }
}
