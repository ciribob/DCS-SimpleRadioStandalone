using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Input;
using SRS.Input.DirectInput;
using SRS.Input.Linux;

namespace SRS.Client.Tests.Input;

[TestClass]
public class LinuxInputTests
{
    private const byte Button = 1;
    private const byte Axis = 2;
    private const byte Start = 0x80;
    private string _folder;

    [TestInitialize]
    public void CreateFolder()
    {
        _folder = Directory.CreateTempSubdirectory("srs-linux").FullName;
    }

    [TestCleanup]
    public void DeleteFolder()
    {
        Directory.Delete(_folder, true);
    }

    [TestMethod]
    [DataRow(1, "Escape")]
    [DataRow(30, "A")]
    [DataRow(57, "Space")]
    [DataRow(59, "F1")]
    [DataRow(87, "F11")]
    [DataRow(88, "F12")]
    [DataRow(97, "RightControl")]
    [DataRow(103, "Up")]
    [DataRow(110, "Insert")]
    [DataRow(183, "F13")]
    public void KeysHaveTheNumbersOfWindows(int code, string name)
    {
        var number = X11Keyboard.NumberOf(code);
        Assert.IsNotNull(number);
        Assert.AreEqual(name, DirectInputKeys.NameOf(number.Value));
    }

    [TestMethod]
    public void NoTwoKeysHaveTheSameNumber()
    {
        var numbers = Enumerable.Range(0, 248).Select(X11Keyboard.NumberOf).OfType<int>().ToList();
        Assert.IsGreaterThan(100, numbers.Count);
        CollectionAssert.AllItemsAreUnique(numbers);
    }

    [TestMethod]
    public void HeldKeysAreFound()
    {
        var keys = new byte[32];
        keys[(87 + 8) / 8] |= 1 << ((87 + 8) % 8);
        CollectionAssert.AreEqual(new[] { new Press(85) }, X11Keyboard.Down(keys).ToList()); // F11 in profiles
        Assert.IsEmpty(X11Keyboard.Down(new byte[32]));
    }

    [TestMethod]
    public void MouseButtonsHaveTheNumbersOfWindows()
    {
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4 },
            X11Mouse.Down(1 << 1 | 1 << 2 | 1 << 3 | 1 << 8 | 1 << 9).Select(p => p.Button).ToList());
        CollectionAssert.AreEqual(new[] { 1 }, X11Mouse.Down(1 << 3).Select(p => p.Button).ToList(), "right");
        Assert.IsEmpty(X11Mouse.Down(1 << 4 | 1 << 5 | 1 << 6 | 1 << 7), "the wheel");
    }

    [TestMethod]
    public void JoystickButtonsGoDownAndUp()
    {
        var stick = new JoystickState([0, 1]);
        stick.Apply(Event(1, Button | Start, 3)); // held when it was opened
        stick.Apply(Event(1, Button, 0));
        stick.Apply(Event(32767, Axis, 0));
        CollectionAssert.AreEqual(new[] { new Press(0), new Press(3) }, stick.Presses().ToList());
        stick.Apply(Event(0, Button, 3));
        CollectionAssert.AreEqual(new[] { new Press(0) }, stick.Presses().ToList());
    }

    [TestMethod]
    [DataRow(0, -1, 0)]
    [DataRow(1, -1, 4500)]
    [DataRow(1, 0, 9000)]
    [DataRow(0, 1, 18000)]
    [DataRow(-1, 0, 27000)]
    [DataRow(-1, -1, 31500)]
    public void HatsHaveThePositionsOfWindows(int x, int y, int position)
    {
        var stick = new JoystickState([0, 1, 0x10, 0x11, 0x12, 0x13]);
        stick.Apply(Event(x * 32767, Axis, 4));
        stick.Apply(Event(y * 32767, Axis, 5));
        CollectionAssert.AreEqual(new[] { new Press(129, position) }, stick.Presses().ToList(), "the second hat");
        stick.Apply(Event(0, Axis, 4));
        stick.Apply(Event(0, Axis, 5));
        Assert.IsEmpty(stick.Presses());
    }

    [TestMethod]
    public void JoysticksAreFoundAndKeepTheirId()
    {
        Assert.IsEmpty(JoystickInfo.Find(Path.Combine(_folder, "missing")));
        AddStick("js0", "Warthog Stick", "044f", "0402", "usb-1/input0", "30003");
        AddStick("js1", "Twin", "231d", "0200", "usb-2/input0", "3");
        AddStick("js2", "Twin", "231d", "0200", "usb-1/input0", "3");
        var before = JoystickInfo.Find(_folder);

        CollectionAssert.AreEqual(new[] { "Warthog Stick", "Twin", "Twin" }, before.Select(js => js.Name).ToList());
        CollectionAssert.AreEqual(new[] { 0, 1, 16, 17 }, before[0].Axes.ToList());
        CollectionAssert.AllItemsAreUnique(before.Select(js => js.Id).ToList());

        // plugged in in another order
        Directory.Delete(_folder, true);
        AddStick("js0", "Twin", "231d", "0200", "usb-1/input0", "3");
        AddStick("js1", "Twin", "231d", "0200", "usb-2/input0", "3");
        AddStick("js2", "Warthog Stick", "044f", "0402", "usb-7/input0", "30003");
        var after = JoystickInfo.Find(_folder);
        CollectionAssert.AreEqual(new[] { before[2].Id, before[1].Id, before[0].Id }, after.Select(js => js.Id).ToList());
    }

    /// <summary>With a file in place of the device.</summary>
    [TestMethod]
    public void AJoystickIsReadUntilNothingIsNew()
    {
        if (!OperatingSystem.IsLinux()) Assert.Inconclusive("Only for Linux");

        var path = Path.Combine(_folder, "js0");
        File.WriteAllBytes(path, Enumerable.Range(0, 100).SelectMany(i => Event(i < 99 ? 1 : 0, Button, i % 50)).ToArray());
        using var stick = new Joystick(new JoystickInfo("js0", Guid.NewGuid(), "Stick", []), path);
        CollectionAssert.AreEqual(Enumerable.Range(0, 49).ToList(), stick.Read().Select(press => press.Button).ToList());
        Assert.ThrowsExactly<IOException>(() =>
            new Joystick(new JoystickInfo("js1", Guid.NewGuid(), "Stick", []), Path.Combine(_folder, "js1")));
    }

    private void AddStick(string file, string name, string vendor, string product, string port, string axes)
    {
        var device = Path.Combine(_folder, file, "device");
        foreach (var (part, text) in new[]
                 {
                     ("name", name), ("phys", port), ("uniq", ""), ("id/vendor", vendor), ("id/product", product),
                     ("capabilities/abs", axes)
                 })
        {
            var path = Path.Combine(device, part);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text + "\n");
        }
    }

    private static byte[] Event(int value, int type, int number)
    {
        return [0, 0, 0, 0, (byte)value, (byte)(value >> 8), (byte)type, (byte)number];
    }
}
