using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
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
