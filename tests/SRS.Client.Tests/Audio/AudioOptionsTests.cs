using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Audio;
using SRS.Client.Core;
using SRS.Settings;

namespace SRS.Client.Tests.Audio;

/// <summary>The audio library knows nothing about settings files, so every setting has to be passed on to it.</summary>
[TestClass]
public class AudioOptionsTests
{
    [TestMethod]
    public void EveryEffectSettingIsPassedOn()
    {
        AssertPassedOn(new ProfileSettings(), p => SessionAudioContext.EffectsOf(p, new ServerSettings()),
            nameof(RadioEffectOptions.Balances), nameof(RadioEffectOptions.RealisticRadioRxInterference));
    }

    [TestMethod]
    public void EveryVoiceAndRecordingSettingIsPassedOn()
    {
        AssertPassedOn(new ClientSettings(), SessionAudioContext.VoicesOf);
        AssertPassedOn(new ClientSettings(), SessionAudioContext.RecordingOf);
    }

    [TestMethod]
    public void BalancesAndTheServersRuleArePassedOn()
    {
        var options = SessionAudioContext.EffectsOf(new ProfileSettings().WithBalance(10, 0.5f).WithBalance(0, -1),
            new ServerSettings { RealisticRadioRxInterference = true });
        Assert.AreEqual((-1f, 0f, 0.5f, 0f), (options.Balance(0), options.Balance(1), options.Balance(10), options.Balance(11)));
        Assert.IsTrue(options.RealisticRadioRxInterference);
        Assert.IsFalse(SessionAudioContext.EffectsOf(new ProfileSettings(), new ServerSettings()).RealisticRadioRxInterference);
    }

    private static void AssertPassedOn<TSettings, TOptions>(TSettings defaults, Func<TSettings, TOptions> make,
        params string[] others) where TSettings : class where TOptions : new()
    {
        var unset = new TOptions();
        foreach (var option in typeof(TOptions).GetProperties().Where(p => p.CanWrite && !others.Contains(p.Name)))
        {
            Assert.AreEqual(option.GetValue(unset), option.GetValue(make(defaults)), $"The default of {option.Name}");

            var setting = typeof(TSettings).GetProperty(option.Name == "EffectsRatio" ? "RadioEffectsRatio" : option.Name);
            Assert.IsNotNull(setting, option.Name);
            var other = setting.GetValue(defaults) switch
            {
                bool on => (object)!on,
                int number => number + 1,
                float number => number / 2 + 0.25f,
                _ => "another"
            };
            var changed = Activator.CreateInstance<TSettings>();
            setting.SetValue(changed, other);
            Assert.AreEqual(other, option.GetValue(make(changed)), option.Name);
        }
    }
}
