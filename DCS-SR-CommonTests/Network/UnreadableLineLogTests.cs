using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

[TestClass]
public class UnreadableLineLogTests : ServerTestBase
{
    [TestMethod]
    public void TheLineIsNotWrittenEvenWithTraceOn()
    {
        var target = new NLog.Targets.MemoryTarget { Layout = "${message} ${exception:format=toString}" };
        var config = new NLog.Config.LoggingConfiguration();
        config.AddRule(NLog.LogLevel.Trace, NLog.LogLevel.Fatal, target);
        var previous = NLog.LogManager.Configuration;
        NLog.LogManager.Configuration = config;
        try
        {
            var session = new FakeSession(Server, Here);

            // a password message cut short, so that it cannot be read
            session.ReceiveLine("{\"MsgType\":7,\"ExternalAWACSModePassword\":\"made-up-secret\",");

            var log = string.Join("\n", target.Logs);
            StringAssert.Contains(log, "Unable to process JSON");
            Assert.IsFalse(log.Contains("made-up-secret"), log);
        }
        finally
        {
            NLog.LogManager.Configuration = previous;
        }
    }
}
