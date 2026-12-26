using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SRS.Programs.Tests.Games;

/// <summary>Web pages that work the radios.</summary>
[TestClass]
[DoNotParallelize]
public class WebSocketTests
{
    private const string Page = "https://panel.example";

    private const string Hornet =
        """
        {"name":"Viper 1","unit":"FA-18C_hornet","unitId":42,"inAircraft":true,"selected":1,"control":0,
         "radios":[{"name":"Intercom","freq":100,"modulation":2,"volume":1},
                   {"name":"ARC-210","freq":251000000,"modulation":0,"volume":0.5,"freqMin":118000000,"freqMax":399975000},
                   {"name":"ARC-210","freq":252000000,"modulation":0,"volume":0.5,"freqMin":118000000,"freqMax":399975000}]}
        """;

    private readonly int _port = FreePort();

    [TestMethod]
    public async Task APageWorksTheRadiosAndSeesThem()
    {
        using var game = New("https://other.example, " + Page);
        using var page = await ConnectAsync(Page);
        // DCS sends all the time. A page misses what comes before the client has noticed it
        var receiving = ReceiveAsync(page);
        for (var i = 0; i < 40 && !receiving.IsCompleted; i++)
        {
            game.Export(Hornet, () => game.Sent.Count > 0);
            await Task.WhenAny(receiving, Task.Delay(100));
        }

        using var state = JsonDocument.Parse(await receiving);
        Assert.AreEqual(251000000,
            state.RootElement.GetProperty("RadioInfo").GetProperty("radios")[1].GetProperty("freq").GetDouble());

        await SendAsync(page, "this is not JSON"); // must not end the connection
        await SendAsync(page, """{"Command":1,"RadioId":2}""");
        Assert.IsTrue(SpinWait.SpinUntil(() => game.Player.Radios.selected == 2, 5000));

        await SendAsync(page,
            """{"controller":{"displayName":"Web ATC","latitude":41.7,"longitude":44.8,"altitude":10}}""");
        Assert.IsTrue(SpinWait.SpinUntil(() => game.ToolName == "Web ATC", 5000));

        await page.CloseAsync(WebSocketCloseStatus.NormalClosure, null, Soon());
        Assert.AreEqual(WebSocketState.Closed, page.State);
    }

    [TestMethod]
    public async Task OtherPagesAreRefused()
    {
        using var game = New(Page);
        foreach (var origin in new[] { "https://evil.example", Page + ".evil.example", null })
        {
            var refused = await Assert.ThrowsExactlyAsync<WebSocketException>(() => ConnectAsync(origin));
            StringAssert.Contains(refused.Message, "403");
        }
    }

    [TestMethod]
    public async Task WithoutOriginsItIsOff()
    {
        using var game = New("");
        using var tcp = new TcpClient();
        await Assert.ThrowsExactlyAsync<SocketException>(() => tcp.ConnectAsync("127.0.0.1", _port));
    }

    [TestMethod]
    public async Task APageThatStopsReadingHoldsNobodyUp()
    {
        using var game = New(Page);
        using var stuck = await ConnectAsync(Page);
        using var page = await ConnectAsync(Page);
        SpinWait.SpinUntil(() => false, 200);

        var session = TestClient.Session;
        var started = Environment.TickCount64;
        for (var i = 0; i < 100; i++) session.PassToPrograms(new byte[1_000_000]);
        Assert.IsLessThan(400, Environment.TickCount64 - started);

        Assert.IsNotEmpty(await ReceiveAsync(page));
    }

    [TestMethod]
    public async Task ItEndsWithTheConnectionAndCanStartAgain()
    {
        using (New(Page))
        {
            using var page = await ConnectAsync(Page);
        }

        using var again = New(Page);
        using var second = await ConnectAsync(Page);
        Assert.AreEqual(WebSocketState.Open, second.State);
    }

    private GameDriver New(string origins)
    {
        return new GameDriver(s => s with
        {
            CommandListenerWebSocketPort = _port, CommandListenerWebSocketOrigins = origins
        });
    }

    private async Task<ClientWebSocket> ConnectAsync(string origin)
    {
        var socket = new ClientWebSocket();
        if (origin != null) socket.Options.SetRequestHeader("Origin", origin);
        await socket.ConnectAsync(new Uri($"ws://localhost:{_port}/"), Soon());
        return socket;
    }

    private static async Task SendAsync(ClientWebSocket socket, string text)
    {
        await socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, Soon());
    }

    private static async Task<string> ReceiveAsync(ClientWebSocket socket)
    {
        var bytes = new List<byte>();
        var buffer = new byte[65536];
        WebSocketReceiveResult part;
        do
        {
            part = await socket.ReceiveAsync(buffer, Soon());
            bytes.AddRange(buffer.AsSpan(0, part.Count));
        } while (!part.EndOfMessage);

        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    private static CancellationToken Soon()
    {
        return new CancellationTokenSource(5000).Token;
    }

    private static int FreePort()
    {
        using var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        return ((IPEndPoint)socket.LocalEndpoint).Port;
    }
}