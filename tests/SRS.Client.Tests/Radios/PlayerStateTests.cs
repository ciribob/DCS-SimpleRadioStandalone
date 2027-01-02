using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Protocol.Player;
using SRS.Radios.State;
using SRS.Settings;

namespace SRS.Client.Tests.Radios;

[TestClass]
public class PlayerStateTests
{
    private readonly PlayerState _player = new(() => new ServerRules());

    [TestMethod]
    public void WhatSomebodyLooksAtStaysAsItIs()
    {
        var before = _player.Radios;
        _player.Change(radios =>
        {
            radios.selected = 2;
            radios.radios[2].freq = 251e6;
            Assert.AreEqual(0, _player.Radios.selected, "Seen before the change was complete");
        });

        Assert.AreEqual((0, 1.0), (before.selected, before.radios[2].freq));
        Assert.AreEqual((2, 251e6), (_player.Radios.selected, _player.Radios.radios[2].freq));
        Assert.AreSame(_player.Radios, _player.Radios, "Looking costs nothing");
    }

    /// <summary>The voice, the game, the keys and the windows all have a thread of their own.</summary>
    [TestMethod]
    public void NobodySeesHalfAChange()
    {
        var modes = new[] { (Modulation.AM, 251e6), (Modulation.FM, 40e6) };
        void Tune(int mode) => _player.Change(radios =>
        {
            foreach (var radio in radios.radios) (radio.modulation, radio.freq) = modes[mode];
        });
        Tune(0);

        var writers = Enumerable.Range(0, 2).Select(writer => Task.Run(() =>
        {
            for (var i = 0; i < 20_000; i++) Tune((i + writer) % 2);
        })).ToArray();
        var looks = 0;
        do
        {
            var seen = _player.Radios.radios.Select(radio => (radio.modulation, radio.freq)).Distinct().ToList();
            Assert.HasCount(1, seen);
            CollectionAssert.Contains(modes, seen[0]);
            looks++;
        } while (!Task.WaitAll(writers, 0));

        Assert.IsGreaterThan(10, looks);
    }

    [TestMethod]
    public void AChangeThatFailsLetsTheNextOneIn()
    {
        Assert.ThrowsExactly<System.InvalidOperationException>(() =>
            _player.Change(_ => throw new System.InvalidOperationException()));
        Assert.IsTrue(Task.Run(() => _player.Change(radios => radios.selected = 3)).Wait(5000));
        Assert.AreEqual(3, _player.Radios.selected);
    }
}
