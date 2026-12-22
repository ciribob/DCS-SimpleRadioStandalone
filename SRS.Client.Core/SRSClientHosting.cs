using System;
using System.Collections.Generic;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

public static class SRSClientHosting
{
    /// <summary>
    ///     Adds an <see cref="ISRSClient" /> that lives as long as the program. For voice activation, also add a
    ///     <c>Func&lt;IVoiceDetector&gt;</c>. A program with several clients makes each <see cref="SRSClient" /> itself.
    /// </summary>
    /// <param name="games">What supplies the radios, such as <see cref="OwnRadios" /> or the DCS adapter.</param>
    public static IServiceCollection AddSRSClient(this IServiceCollection services, ClientSettingsStore settings,
        params IReadOnlyList<Func<ClientSession, IGameAdapter>> games)
    {
        return services.AddSingleton(settings)
            .AddSingleton<ISRSClient>(provider => new SRSClient(new ClientSession(settings), games)
                { VoiceDetector = provider.GetService<Func<IVoiceDetector>>() });
    }
}