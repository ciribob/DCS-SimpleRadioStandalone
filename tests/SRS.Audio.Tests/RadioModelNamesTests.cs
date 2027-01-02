using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Audio.RadioModels;

namespace SRS.Audio.Tests;

[TestClass]
public class RadioModelNamesTests
{
    /// <summary>A script and the file it names are often written by different people.</summary>
    [TestMethod]
    [DataRow("Test-Model")]
    [DataRow("test-model")]
    [DataRow("TEST-MODEL")]
    public void ARadioModelIsFoundWhateverItsCase(string name) // was known bug #268
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "RadioModelsCustom");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "Test-Model.json");
        File.WriteAllText(file, """
            { "version": 2, "rxSensitivityDbm": -70, "rxNoiseFloorDbm": -80,
              "txEffect": { "$type": "chain", "effects": [] }, "rxEffect": { "$type": "chain", "effects": [] } }
            """);
        try
        {
            var models = new RadioModelFactory();
            Assert.AreEqual(-70, models.GetRxSpec(name).SensitivityDbm);
            Assert.IsNotNull(models.LoadRxRadio(name));
            Assert.IsNotNull(models.LoadTxRadio(name));
            Assert.IsNull(models.LoadTxRadio("another"));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
