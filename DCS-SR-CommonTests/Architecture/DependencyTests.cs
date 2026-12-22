using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Architecture;

/// <summary>Keeps the libraries as independent as docs/architecture/modernisation-plan.md wants them.</summary>
[TestClass]
public class DependencyTests
{
    [TestMethod]
    public void TheProtocolDependsOnNothing()
    {
        var assembly = typeof(NetworkMessage).Assembly;
        Assert.AreEqual("SRS.Protocol", assembly.GetName().Name);

        var others = assembly.GetReferencedAssemblies().Select(reference => reference.Name)
            .Where(name => !name.StartsWith("System")).ToList();
        Assert.AreEqual(0, others.Count, "references " + string.Join(", ", others));
    }
}
