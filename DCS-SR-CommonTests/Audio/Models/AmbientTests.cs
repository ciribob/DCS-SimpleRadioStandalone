using System.Text.Json;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio.Models;

[TestClass]
public class AmbientTests
{
    [TestMethod]
    public void LegacyVolume_DeserializesRelativeToBaseline()
    {
        var baseline = JsonSerializer.Deserialize<Ambient>("{\"abType\":\"f16\",\"vol\":0.15}");
        var high = JsonSerializer.Deserialize<Ambient>("{\"abType\":\"f16\",\"vol\":0.3}");
        var open = JsonSerializer.Deserialize<Ambient>("{\"abType\":\"f16\",\"vol\":0.4}");

        Assert.AreEqual(0f, baseline.GainOffsetDB.Value, 0.001f);
        Assert.AreEqual(6.0206f, high.GainOffsetDB.Value, 0.01f);
        Assert.AreEqual(8.5194f, open.GainOffsetDB.Value, 0.01f);
    }

    [TestMethod]
    public void GainOffset_TakesPrecedenceOverLegacyVolume_RegardlessOfOrder()
    {
        var gainFirst = JsonSerializer.Deserialize<Ambient>(
            "{\"abType\":\"f16\",\"gainOffsetdB\":-12,\"vol\":0.3}");
        var volumeFirst = JsonSerializer.Deserialize<Ambient>(
            "{\"abType\":\"f16\",\"vol\":0.3,\"gainOffsetdB\":-12}");

        Assert.AreEqual(-12f, gainFirst.GainOffsetDB.Value, 0.001f);
        Assert.AreEqual(-12f, volumeFirst.GainOffsetDB.Value, 0.001f);
    }

    [TestMethod]
    public void MissingOrZeroAmbient_IsAbsent()
    {
        var zeroVolume = JsonSerializer.Deserialize<Ambient>("{\"abType\":\"f16\",\"vol\":0}");
        var noLevel = JsonSerializer.Deserialize<Ambient>("{\"abType\":\"f16\"}");

        Assert.IsNull(zeroVolume.GainOffsetDB);
        Assert.IsNull(noLevel.GainOffsetDB);
        Assert.IsNull(Ambient.FromLegacyVolume(0f));
        Assert.IsNull(Ambient.FromLegacyVolume(float.NaN));
    }

    [TestMethod]
    public void TargetGain_IsClampedToVoiceLevel()
    {
        var ambient = new Ambient { GainOffsetDB = 30f };

        Assert.IsTrue(ambient.TryGetTargetGainDb(-8f, 0f, out var target));
        Assert.AreEqual(0f, target, 0.001f);
    }

    [TestMethod]
    public void TargetGain_ClampsLowerOffset()
    {
        var ambient = new Ambient { GainOffsetDB = -100f };

        Assert.AreEqual(Ambient.MinGainOffsetDb, ambient.GainOffsetDB.Value, 0.001f);

        Assert.IsTrue(ambient.TryGetTargetGainDb(-8f, 0f, out var target));
        Assert.AreEqual(-68f, target, 0.001f);
    }

    [TestMethod]
    public void Serialization_WritesSyncedLegacyVolumeAndGainOffset()
    {
        var ambient = new Ambient { abType = "f16", GainOffsetDB = -4f };
        var json = JsonSerializer.Serialize(ambient);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.AreEqual(-4f, root.GetProperty("gainOffsetdB").GetSingle(), 0.001f);
        Assert.AreEqual(0.0944f, root.GetProperty("vol").GetSingle(), 0.001f);

        var decoded = JsonSerializer.Deserialize<Ambient>(json);
        Assert.AreEqual(ambient, decoded);
    }

    [TestMethod]
    public void LegacyAmbientVolumeMigration_ConvertsLinearVolumeToGainDb()
    {
        Assert.AreEqual(0f, ProfileSettingsStore.LegacyAmbientVolumeToGainDb(1f), 0.001f);
        Assert.AreEqual(6.0206f, ProfileSettingsStore.LegacyAmbientVolumeToGainDb(2f), 0.01f);
        Assert.AreEqual(-60f, ProfileSettingsStore.LegacyAmbientVolumeToGainDb(0f), 0.001f);
        Assert.AreEqual(-60f, ProfileSettingsStore.LegacyAmbientVolumeToGainDb(0.0001f), 0.001f);
        Assert.AreEqual(20f, ProfileSettingsStore.LegacyAmbientVolumeToGainDb(1000f), 0.001f);
        Assert.AreEqual(0f, ProfileSettingsStore.LegacyAmbientVolumeToGainDb(float.NaN), 0.001f);
    }

    [TestMethod]
    public void Serialization_AbsentWritesZeroLegacyVolumeAndOmitsGainOffset()
    {
        var ambient = new Ambient { abType = "" };
        var json = JsonSerializer.Serialize(ambient);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.AreEqual(0f, root.GetProperty("vol").GetSingle(), 0.001f);
        Assert.IsFalse(root.TryGetProperty("gainOffsetdB", out _));
    }
}
