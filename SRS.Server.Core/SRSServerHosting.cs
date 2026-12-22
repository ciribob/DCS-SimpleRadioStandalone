using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;

/// <summary>Runs an SRS server for as long as the program's host runs.</summary>
public static class SRSServerHosting
{
    public static IServiceCollection AddSRSServer(this IServiceCollection services, ServerSettingsStore settings)
    {
        return services.AddSingleton(settings).AddSingleton(new SRSServer(settings)).AddHostedService<Service>();
    }

    private sealed class Service(SRSServer server) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            server.Start();
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.Run(server.Stop, cancellationToken);
        }
    }
}
