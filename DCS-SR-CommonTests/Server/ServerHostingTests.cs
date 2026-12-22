using System.IO;
using System.Net;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Server;

[TestClass]
[DoNotParallelize]
[TestCategory("Integration")]
public class ServerHostingTests
{
    [TestMethod]
    public async Task AHostRunsTheServerAndStopsItWithItself()
    {
        var file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        using var settings = new ServerSettingsStore(file);
        var port = TestServer.FreePort();
        settings.Update(s => s with { Port = port, UpnpEnabled = false });

        var services = new ServiceCollection().AddSRSServer(settings).BuildServiceProvider();
        var server = services.GetRequiredService<SRSServer>();
        var host = services.GetRequiredService<IHostedService>();
        Assert.IsFalse(server.IsRunning);

        await host.StartAsync(default);
        Assert.IsTrue(server.IsRunning);
        using var viper = new RawSrsConnection(to: new IPEndPoint(IPAddress.Loopback, port));
        viper.Join("Viper");
        Assert.AreEqual(1, server.Clients.Count);

        await host.StopAsync(default);
        Assert.IsFalse(server.IsRunning);
        TestServer.WaitFor(() => viper.Closed, "the client to be disconnected");
    }
}
