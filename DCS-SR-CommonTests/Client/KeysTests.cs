using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Input;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Client;

[TestClass]
public class KeysTests
{
    private const int Hat = 128;
    private static readonly Guid Stick = Guid.NewGuid();
    private static readonly Guid Keyboard = Guid.NewGuid();
    private readonly List<ClientSettingsStore> _stores = [];
    private string _folder;

    [TestInitialize]
    public void CreateFolder()
    {
        _folder = Directory.CreateTempSubdirectory("srs-keys").FullName + Path.DirectorySeparatorChar;
    }

    [TestCleanup]
    public void DeleteFolder()
    {
        _stores.ForEach(store => store.Dispose());
        Directory.Delete(_folder, true);
    }

    [TestMethod]
    public void TheSameBindingsAreActiveAsInTheRelease()
    {
        var bindings = Enum.GetValues<InputBinding>()
            .Where(b => b < InputBinding.ModifierIntercom && b != InputBinding.TransponderPowerToggle).ToArray();
        var several = 0;
        for (var seed = 0; seed < 20000; seed++)
        {
            var random = new Random(seed);
            var profile = new Dictionary<InputBinding, InputDevice>();
            for (var i = random.Next(1, 9); i > 0; i--)
            {
                var binding = bindings[random.Next(bindings.Length)];
                profile[binding] = Any(binding);
                if (random.Next(2) == 0) profile[binding + 100] = Any(binding + 100);
            }

            // few buttons, so that many of the bindings share some
            var stick = Enumerable.Range(0, 4).Where(_ => random.Next(2) == 0).Select(b => new Press(b)).ToList();
            if (random.Next(2) == 0) stick.Add(new Press(Hat, random.Next(2) * 9000));
            var keys = Enumerable.Range(0, 4).Where(_ => random.Next(2) == 0).Select(b => new Press(b)).ToList();
            var state = new InputState(
                new Dictionary<Guid, IReadOnlyList<Press>> { [Stick] = stick, [Keyboard] = keys });

            var released = ReleasedKeys.Pressed(profile, bound => (bound.InstanceGuid == Stick ? stick : keys)
                .Any(p => p.Button == bound.Button && (p.Button < Hat || p.Position == bound.ButtonValue)));
            CollectionAssert.AreEqual(released, state.Pressed(profile).ToList(), $"seed {seed}");
            if (released.Count > 1) several++;

            InputDevice Any(InputBinding binding)
            {
                var hat = random.Next(5) == 0;
                return Bind(binding, hat || random.Next(2) == 0 ? Stick : Keyboard, hat ? Hat : random.Next(4),
                    hat ? random.Next(2) * 9000 : 1);
            }
        }

        Assert.IsGreaterThan(1000, several, "the test should have interesting cases");
    }

    [TestMethod]
    public void EveryBindingCanBePressed() // was known bug #88
    {
        foreach (var binding in Enum.GetValues<InputBinding>().Where(b => b < InputBinding.ModifierIntercom))
        {
            var state = new InputState(new Dictionary<Guid, IReadOnlyList<Press>> { [Stick] = [new Press(3)] });
            var profile = new Dictionary<InputBinding, InputDevice> { [binding] = Bind(binding, Stick, 3) };
            CollectionAssert.AreEqual(new[] { binding }, state.Pressed(profile).ToList());
        }
    }

    [TestMethod]
    public void EachKeyActsOncePerPress() // was known bug #89
    {
        var session = Session();
        var keys = new ControlKeys(session);
        var pressed = new List<InputBinding>();
        keys.Pressed += pressed.Add;
        var radio = session.Player.Radios.radios[1];

        for (var i = 0; i < 5; i++) keys.Update([InputBinding.Up1, InputBinding.Up10, InputBinding.OverlayToggle]);
        Assert.AreEqual(251e6 + 11e6, radio.freq, 1);

        keys.Update([InputBinding.Up10]);
        keys.Update([InputBinding.Up1, InputBinding.Up10]);
        Assert.AreEqual(251e6 + 12e6, radio.freq, 1);
        CollectionAssert.AreEqual(
            new[] { InputBinding.Up1, InputBinding.Up10, InputBinding.OverlayToggle, InputBinding.Up1 }, pressed);
    }

    [TestMethod]
    public void KeysDoWhatTheyAreNamedAfter()
    {
        (InputBinding Key, double Change)[] steps =
        [
            (InputBinding.Up100, 100), (InputBinding.Up10, 10), (InputBinding.Up1, 1), (InputBinding.Up01, 0.1),
            (InputBinding.Up001, 0.01), (InputBinding.Up0001, 0.001), (InputBinding.Down100, -100),
            (InputBinding.Down10, -10), (InputBinding.Down1, -1), (InputBinding.Down01, -0.1),
            (InputBinding.Down001, -0.01), (InputBinding.Down0001, -0.001)
        ];
        foreach (var (key, change) in steps)
            Assert.AreEqual(251e6 + change * 1e6, After(key).Player.Radios.radios[1].freq, 1, key.ToString());

        Assert.AreEqual(2, After(InputBinding.NextRadio).Player.Radios.selected);
        Assert.AreEqual(2, After(InputBinding.NextRadio, InputBinding.NextRadio, InputBinding.PreviousRadio).Player
            .Radios
            .selected);
        Assert.AreEqual(0.9f, After(InputBinding.RadioVolumeDown).Player.Radios.radios[1].volume, 0.06f);
        Assert.AreEqual(1f,
            After(InputBinding.RadioVolumeDown, InputBinding.RadioVolumeUp).Player.Radios.radios[1].volume, 0.001f);

        ClientSession After(params InputBinding[] presses)
        {
            var session = Session();
            var keys = new ControlKeys(session);
            foreach (var press in presses)
            {
                keys.Update([press]);
                keys.Update([]);
            }

            return session;
        }
    }

    [TestMethod]
    public void WithoutCurrentRadiosNothingIsTuned()
    {
        var session = Session();
        session.Player.Radios.LastUpdate = 0;
        new ControlKeys(session).Update([InputBinding.Up1]);
        Assert.AreEqual(251e6, session.Player.Radios.radios[1].freq);
    }

    [TestMethod]
    public async Task ItBindsWhatIsPressedNext()
    {
        var stick = new FakeDevice(Stick) { Down = [new Press(5), new Press(Hat, 9000)] };
        using var devices = new InputDevices(new FakeBackend(stick));

        // 5 and the hat are down already. Letting go of them is not a press: was known bug #90
        var waiting = devices.WaitForPressAsync();
        await stick.ReadTwice();
        stick.Down = [];
        await stick.ReadTwice();
        Assert.IsFalse(waiting.IsCompleted);

        stick.Down = [new Press(FakeDevice.NotForBinding)];
        await stick.ReadTwice();
        Assert.IsFalse(waiting.IsCompleted);

        stick.Down = [new Press(Hat, 18000)];
        var bound = await waiting.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual((Stick, Hat, 18000, "Stick"),
            (bound.InstanceGuid, bound.Button, bound.ButtonValue, bound.DeviceName));
    }

    [TestMethod]
    public async Task ScanningWhileWaitingForAPressIsFine() // was known bug #91
    {
        var before = new FakeDevice(Stick);
        var backend = new FakeBackend(before);
        using var devices = new InputDevices(backend);
        var waiting = devices.WaitForPressAsync();
        await before.ReadTwice();

        var after = new FakeDevice(Stick);
        backend.Found = [after];
        devices.Rescan();
        Assert.IsTrue(before.Closed);
        await after.ReadTwice();
        after.Down = [new Press(2)];
        Assert.AreEqual(2, (await waiting.WaitAsync(TimeSpan.FromSeconds(10))).Button);
    }

    [TestMethod]
    public void ADeviceThatIsGoneDoesNotStopTheOthers()
    {
        var stick = new FakeDevice(Stick) { Gone = true };
        var keyboard = new FakeDevice(Keyboard) { Down = [new Press(1)] };
        using var devices = new InputDevices(new FakeBackend(stick, keyboard));
        var failed = new List<IInputDevice>();
        devices.Failed += failed.Add;

        for (var i = 0; i < 3; i++)
            Assert.IsTrue(devices.Read().IsPressed(Bind(InputBinding.Ptt, Keyboard, 1)));
        Assert.AreEqual(stick, failed.Single());
        Assert.IsTrue(stick.Closed);
    }

    [TestMethod]
    public void ReadingAndScanningAtTheSameTimeIsFine() // was known bug #91
    {
        var backend = new FakeBackend(new FakeDevice(Stick), new FakeDevice(Keyboard));
        using var devices = new InputDevices(backend);
        var failed = 0;
        devices.Failed += _ => failed++;
        var stop = false;
        var reads = 0;
        var reader = Task.Run(() =>
        {
            for (; !Volatile.Read(ref stop); Interlocked.Increment(ref reads)) devices.Read();
        });
        for (var i = 0; i < 1000 || Volatile.Read(ref reads) < 1000; i++)
        {
            backend.Found = [new FakeDevice(Stick), new FakeDevice(Keyboard)];
            devices.Rescan();
        }

        Volatile.Write(ref stop, true);
        reader.Wait();
        Assert.AreEqual(0, failed, "no device may be read after it was closed");
    }

    [TestMethod]
    public void OnlyTheLastVoiceGetsTheKeys() // was known bug #92
    {
        var stick = new FakeDevice(Stick);
        using var devices = new InputDevices(new FakeBackend(stick));
        var session = Session();
        session.Settings.Profiles.SetBinding(Bind(InputBinding.Ptt, Stick, 1));
        session.Settings.Profiles.SetBinding(Bind(InputBinding.Up1, Stick, 2));
        using var first = new VoiceClient(session, new IPEndPoint(IPAddress.Loopback, 1));
        using var second = new VoiceClient(session, new IPEndPoint(IPAddress.Loopback, 1));
        using var keys = new KeyListener(session, devices);

        // like a player who reconnects at once
        keys.Start(first);
        keys.Stop();
        keys.Start(second);
        stick.Down = [new Press(1), new Press(2)];
        TestServer.WaitFor(() => second.PushToTalk.Radio, "push-to-talk");
        Thread.Sleep(150);
        Assert.IsFalse(first.PushToTalk.Radio);
        Assert.AreEqual(252e6, session.Player.Radios.radios[1].freq, 1);

        keys.Stop();
        Thread.Sleep(100);
        stick.Down = [];
        Thread.Sleep(100);
        stick.Down = [new Press(2)];
        Thread.Sleep(100);
        Assert.AreEqual(252e6, session.Player.Radios.radios[1].freq, 1);
    }

    private ClientSession Session()
    {
        var folder = Path.Combine(_folder, Guid.NewGuid().ToString()) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(folder);
        var store = new ClientSettingsStore(folder);
        _stores.Add(store);
        var session = new ClientSession(store);
        var radios = session.Player.Radios;
        for (var i = 1; i <= 2; i++) radios.radios[i] = OwnRadios.Tunable(251e6);
        radios.selected = 1;
        radios.control = PlayerRadioInfo.RadioSwitchControls.HOTAS;
        radios.LastUpdate = MonotonicClock.Ticks;
        return session;
    }

    private static InputDevice Bind(InputBinding binding, Guid device, int button, int value = 1)
    {
        return new InputDevice
            { InputBind = binding, InstanceGuid = device, Button = button, ButtonValue = value, DeviceName = "" };
    }

    private sealed class FakeBackend(params IReadOnlyList<IInputDevice> found) : IInputBackend
    {
        public IReadOnlyList<IInputDevice> Found { get; set; } = found;

        public IReadOnlyList<IInputDevice> Open()
        {
            return Found;
        }
    }

    private sealed class FakeDevice(Guid id) : IInputDevice
    {
        public const int NotForBinding = 77;
        private int _reads;

        public volatile IReadOnlyList<Press> Down = [];
        public volatile bool Closed;
        public bool Gone { get; init; }
        public Guid Id => id;
        public string Name => "Stick";

        public IReadOnlyList<Press> Read()
        {
            if (Gone || Closed) throw new IOException("gone");
            Interlocked.Increment(ref _reads);
            return Down;
        }

        public bool MayBind(int button)
        {
            return button != NotForBinding;
        }

        public void Dispose()
        {
            Closed = true;
        }

        public async Task ReadTwice()
        {
            var until = Volatile.Read(ref _reads) + 2;
            while (Volatile.Read(ref _reads) < until) await Task.Delay(5);
        }
    }
}