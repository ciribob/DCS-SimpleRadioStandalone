using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.Avalonia;
using SRS.Input.DirectInput;
using SRS.Settings.Input;

namespace SRS.Programs.Tests.UI;

/// <summary>The keyboard of the Avalonia client on Linux. Its numbers must be those of Windows.</summary>
[TestClass]
[DoNotParallelize]
public class WindowKeysTests
{
    [TestMethod]
    [DataRow(PhysicalKey.V, "V")]
    [DataRow(PhysicalKey.Digit0, "D0")]
    [DataRow(PhysicalKey.F12, "F12")]
    [DataRow(PhysicalKey.NumPad5, "NumberPad5")]
    [DataRow(PhysicalKey.ControlRight, "RightControl")]
    [DataRow(PhysicalKey.Insert, "Insert")]
    public void KeysHaveTheNumbersOfWindows(PhysicalKey key, string name)
    {
        Assert.AreEqual(name, DirectInputKeys.NameOf(WindowKeys.NumberOf(key)!.Value));
    }

    [TestMethod]
    public void NoTwoKeysAreTheSame()
    {
        var numbers = Enum.GetValues<PhysicalKey>().Distinct().Select(WindowKeys.NumberOf).Where(n => n != null).ToList();
        Assert.IsGreaterThan(95, numbers.Count);
        CollectionAssert.AllItemsAreUnique(numbers);
    }

    [TestMethod]
    public void AKeyIsDownUntilItComesUp()
    {
        AvaloniaThread.Run(() =>
        {
            var keys = new WindowKeys();
            var window = new Window { Content = new TextBox() };
            window.Measure(new Avalonia.Size(100, 100)); // or the text box isn't in it yet
            Raise(window, InputElement.KeyDownEvent, PhysicalKey.V);
            Raise((Control)window.Content, InputElement.KeyDownEvent, PhysicalKey.B);

            var device = keys.Open().Single();
            Assert.IsTrue(DirectInputKeys.IsKeyboard(new InputDevice { InstanceGuid = device.Id }));
            CollectionAssert.AreEquivalent(
                new[] { WindowKeys.NumberOf(PhysicalKey.V), WindowKeys.NumberOf(PhysicalKey.B) },
                device.Read().Select(press => (int?)press.Button).ToArray());

            Raise(window, InputElement.KeyUpEvent, PhysicalKey.V);
            Assert.AreEqual(WindowKeys.NumberOf(PhysicalKey.B), device.Read().Single().Button);
        });
    }

    private static void Raise(Control target, Avalonia.Interactivity.RoutedEvent what, PhysicalKey key)
    {
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = what, PhysicalKey = key, Source = target });
    }
}
