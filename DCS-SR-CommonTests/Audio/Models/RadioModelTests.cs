using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Dto = Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models.Dto;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio.Models;

[TestClass]
public class RadioModelTests
{
    private static readonly JsonSerializerOptions SerializationOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    [TestMethod]
    public void GetRxSpec_UnknownModel_UsesDefaultArc210Spec()
    {
        var spec = RadioModelFactory.Instance.GetRxSpec("does-not-exist");

        AssertRxSpecMatchesModel(spec, DefaultRadioModels.BuildArc210());
    }

    [TestMethod]
    public void GetRxSpec_BlankModel_UsesDefaultArc210Spec()
    {
        var spec = RadioModelFactory.Instance.GetRxSpec("");

        AssertRxSpecMatchesModel(spec, DefaultRadioModels.BuildArc210());
    }

    [TestMethod]
    public void GetRxSpec_Intercom_UsesDefaultIntercomSpec()
    {
        var spec = RadioModelFactory.Instance.GetRxSpec("intercom");

        AssertRxSpecMatchesModel(spec, DefaultRadioModels.BuildIntercom());
    }

    [TestMethod]
    public void IsIntercomLike_MatchesOnlyIntercomLikeModulations()
    {
        Assert.IsTrue(Modulation.INTERCOM.IsIntercomLike());
        Assert.IsTrue(Modulation.SATCOM.IsIntercomLike());
        Assert.IsTrue(Modulation.MIDS.IsIntercomLike());

        Assert.IsFalse(Modulation.AM.IsIntercomLike());
        Assert.IsFalse(Modulation.FM.IsIntercomLike());
        Assert.IsFalse(Modulation.HAVEQUICK.IsIntercomLike());
        Assert.IsFalse(Modulation.SINCGARS.IsIntercomLike());
        Assert.IsFalse(Modulation.DISABLED.IsIntercomLike());
    }

    [TestMethod]
    public void DefaultArc210_SerializesToArc210JsonReference()
    {
        AssertSerializesToReference(DefaultRadioModels.BuildArc210(), "arc210.json");
    }

    [TestMethod]
    public void DefaultIntercom_SerializesToIntercomJsonReference()
    {
        AssertSerializesToReference(DefaultRadioModels.BuildIntercom(), "intercom.json");
    }

    [TestMethod]
    public void Load_CustomV1_RemovesLegacyMicrophoneStageAndUsesDefaultRxSpec()
    {
        using var models = new TempDirectory();
        using var custom = new TempDirectory();
        File.WriteAllText(Path.Combine(custom.Path, "legacy.json"), """
        {
          "version": 1,
          "noiseGain": -11,
          "txEffect": {
            "$type": "chain",
            "effects": [
              {
                "$type": "filters",
                "filters": [
                  { "$type": "highpass", "frequency": 1700, "q": 0.53 },
                  { "$type": "peak", "frequency": 2801, "q": 0.5, "gain": 5 },
                  { "$type": "lowpass", "frequency": 5538 }
                ]
              },
              { "$type": "gain", "gain": 0 }
            ]
          },
          "rxEffect": { "$type": "filters", "filters": [] }
        }
        """);

        var factory = new RadioModelFactory(models.Path, custom.Path);
        var spec = factory.GetRxSpec("legacy");
        var tx = factory.LoadTxRadio("legacy");

        Assert.IsNotNull(tx);
        Assert.AreEqual(-105.7, spec.NoiseFloorDbm, 0.001);
        Assert.AreEqual(-95.7, spec.SensitivityDbm, 0.001);
        Assert.IsTrue(ProcessTxRms(tx) > 0.05f,
            $"Legacy microphone stage was still applied: {ProcessTxRms(tx)}");
    }

    [TestMethod]
    public void Load_CustomV1_LeavesNonMicrophoneFilterStage()
    {
        using var models = new TempDirectory();
        using var custom = new TempDirectory();
        File.WriteAllText(Path.Combine(custom.Path, "notmic.json"), """
        {
          "version": 1,
          "noiseGain": -33,
          "txEffect": {
            "$type": "chain",
            "effects": [
              {
                "$type": "filters",
                "filters": [
                  { "$type": "highpass", "frequency": 1700, "q": 0.53 }
                ]
              },
              { "$type": "gain", "gain": 0 }
            ]
          },
          "rxEffect": { "$type": "filters", "filters": [] }
        }
        """);

        var factory = new RadioModelFactory(models.Path, custom.Path);
        var tx = factory.LoadTxRadio("notmic");

        Assert.IsNotNull(tx);
        Assert.IsTrue(ProcessTxRms(tx) < 0.03f,
            $"Non-microphone filter stage was migrated away: {ProcessTxRms(tx)}");
    }

    [TestMethod]
    public void Load_CustomV1_UsesSameNameBundledRxSpec()
    {
        using var models = new TempDirectory();
        using var custom = new TempDirectory();
        File.WriteAllText(Path.Combine(models.Path, "arc210.json"), """
        {
          "version": 2,
          "noiseGain": -33,
          "rxSensitivityDbm": -95.7,
          "rxNoiseFloorDbm": -105.7,
          "txEffect": { "$type": "chain", "effects": [] },
          "rxEffect": { "$type": "filters", "filters": [] }
        }
        """);
        File.WriteAllText(Path.Combine(custom.Path, "arc210.json"), """
        {
          "version": 1,
          "noiseGain": -20,
          "txEffect": { "$type": "chain", "effects": [] },
          "rxEffect": { "$type": "filters", "filters": [] }
        }
        """);

        var factory = new RadioModelFactory(models.Path, custom.Path);
        var spec = factory.GetRxSpec("arc210");

        Assert.AreEqual(-105.7, spec.NoiseFloorDbm, 0.001);
        Assert.AreEqual(-95.7, spec.SensitivityDbm, 0.001);
    }

    [TestMethod]
    public void Load_CustomV2_KeepsLeadingFilterStage()
    {
        using var models = new TempDirectory();
        using var custom = new TempDirectory();
        File.WriteAllText(Path.Combine(custom.Path, "modern.json"), """
        {
          "version": 2,
          "noiseGain": -33,
          "rxSensitivityDbm": -95.7,
          "rxNoiseFloorDbm": -105.7,
          "txEffect": {
            "$type": "chain",
            "effects": [
              {
                "$type": "filters",
                "filters": [
                  { "$type": "highpass", "frequency": 1700, "q": 0.53 },
                  { "$type": "peak", "frequency": 2801, "q": 0.5, "gain": 5 },
                  { "$type": "lowpass", "frequency": 5538 }
                ]
              },
              { "$type": "gain", "gain": 0 }
            ]
          },
          "rxEffect": { "$type": "filters", "filters": [] }
        }
        """);

        var factory = new RadioModelFactory(models.Path, custom.Path);
        var tx = factory.LoadTxRadio("modern");

        Assert.IsNotNull(tx);
        Assert.IsTrue(ProcessTxRms(tx) < 0.03f,
            $"Version 2 filter stage was unexpectedly removed: {ProcessTxRms(tx)}");
    }

    [TestMethod]
    public void Load_FutureVersion_IsSkipped()
    {
        using var models = new TempDirectory();
        using var custom = new TempDirectory();
        File.WriteAllText(Path.Combine(custom.Path, "future.json"), """
        {
          "version": 3,
          "rxSensitivityDbm": -80,
          "rxNoiseFloorDbm": -90,
          "txEffect": { "$type": "chain", "effects": [] },
          "rxEffect": { "$type": "filters", "filters": [] }
        }
        """);

        var factory = new RadioModelFactory(models.Path, custom.Path);

        Assert.IsNull(factory.LoadTxRadio("future"));
        Assert.AreEqual(DefaultRadioModels.DefaultSensitivityDbm, factory.GetRxSpec("future").SensitivityDbm, 0.001);
        Assert.AreEqual(DefaultRadioModels.DefaultNoiseFloorDbm, factory.GetRxSpec("future").NoiseFloorDbm, 0.001);
    }

    private static float ProcessTxRms(TxRadioModel model, float frequency = 400f)
    {
        const int sampleRate = Constants.OUTPUT_SAMPLE_RATE;
        const float amplitude = 0.1f;
        var samples = new float[sampleRate];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = amplitude * MathF.Sin(MathF.Tau * frequency * i / sampleRate);

        model.TxEffectProvider.Process(samples);

        var start = samples.Length / 2;
        var sum = 0d;
        for (var i = start; i < samples.Length; i++)
            sum += (double)samples[i] * samples[i];
        return (float)Math.Sqrt(sum / (samples.Length - start));
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("srs-radio-").FullName;

        public void Dispose()
        {
            Directory.Delete(Path, true);
        }
    }

    private static void AssertRxSpecMatchesModel(RxRadioSpec spec, Dto.RadioModel model)
    {
        Assert.IsNotNull(model.RxSensitivityDbm);
        Assert.IsNotNull(model.RxNoiseFloorDbm);
        Assert.AreEqual(model.RxSensitivityDbm.Value, spec.SensitivityDbm, 0.001);
        Assert.AreEqual(model.RxNoiseFloorDbm.Value, spec.NoiseFloorDbm, 0.001);
        Assert.AreEqual(spec.SensitivityDbm - spec.NoiseFloorDbm, spec.DetectionMarginDb, 0.001);
    }

    private static void AssertSerializesToReference(Dto.RadioModel model, string referenceFileName)
    {
        var referencePath = Path.Combine(AppContext.BaseDirectory, "RadioModelReferences", referenceFileName);
        var expected = JsonNode.Parse(File.ReadAllText(referencePath));
        var actual = JsonSerializer.SerializeToNode(model, SerializationOptions);

        Assert.IsTrue(JsonNode.DeepEquals(expected, actual),
            $"Default model JSON does not match {referenceFileName}.{Environment.NewLine}" +
            $"Actual:{Environment.NewLine}{actual?.ToJsonString(new JsonSerializerOptions { WriteIndented = true })}");
    }
}
