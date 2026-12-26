using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Tests.Support;
using SRS.Client.Avalonia.Overlays;
using SRS.Client.ViewModels;
using SRS.Programs.Tests.State;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.State;

namespace SRS.Programs.Tests.UI;

/// <summary>What the recordings don't see: the size of the overlay and of what is in it, and its place on the screen.</summary>
[TestClass]
[DoNotParallelize]
public class AvaloniaOverlayTests
{
    private static AppSettings Saved => TestClient.App.Current;

    [TestMethod]
    public void EverythingGrowsWithTheWindow()
    {
        WithOverlay(1, (overlay, _) =>
        {
            var before = SizeOnScreen(overlay, "Radio1", "RadioFrequency");
            overlay.PullGrip(170, 0);

            Assert.AreEqual(2, overlay.Window.Scale, 0.05);
            Assert.AreEqual(overlay.Window.Width / 170 * 355, overlay.Window.Height, 1, "it lost its shape");
            var after = SizeOnScreen(overlay, "Radio1", "RadioFrequency");
            Assert.AreEqual(before.Width * overlay.Window.Scale, after.Width, 0.5);
            Assert.AreEqual(before.Height * overlay.Window.Scale, after.Height, 0.5);
        });
    }

    [TestMethod]
    public void ThePullThatGoesFurtherCounts()
    {
        WithOverlay(1, (overlay, _) =>
        {
            overlay.PullGrip(10, 355);
            Assert.AreEqual(2, overlay.Window.Scale, 0.05);
        });
    }

    [TestMethod]
    public void ItCannotGetSmallerThanDesigned()
    {
        WithOverlay(1.2, (overlay, _) =>
        {
            overlay.PullGrip(-500, -900);
            Assert.AreEqual(1, overlay.Window.Scale);
            Assert.AreEqual(170, overlay.Window.Width);
        });
    }

    [TestMethod]
    public void MoreRadiosMakeItHigherButNotWider()
    {
        WithOverlay(1.5, (overlay, player) =>
        {
            GiveRadios(player, 5);
            overlay.Refresh();
            Assert.AreEqual(170 * 1.5, overlay.Window.Width, 1);
            Assert.AreEqual((355 + 150) * 1.5, overlay.Window.Height, 1); // whole pixels

            GiveRadios(player, 3);
            overlay.Refresh();
            Assert.AreEqual(355 * 1.5, overlay.Window.Height, 1); // whole pixels
        });
    }

    [TestMethod]
    public void EverythingFitsInTheWindow()
    {
        WithOverlay(1, (overlay, player) =>
        {
            GiveRadios(player, 5);
            overlay.Refresh();
            var slider = overlay.Window.FindControl<Slider>("WindowOpacitySlider")!;
            var bottom = slider.TranslatePoint(new Point(0, slider.Bounds.Height), overlay.Window)!.Value.Y;
            Assert.IsTrue(bottom <= overlay.Window.Height, $"the last slider ends at {bottom}");
            foreach (var name in overlay.Groups)
                foreach (var part in overlay.Group(name).GetVisualDescendants())
                {
                    if (part is not Control { IsVisible: true } || part.Bounds.Width == 0) continue;
                    var right = part.TranslatePoint(new Point(part.Bounds.Width, 0), overlay.Window)!.Value.X;
                    Assert.IsTrue(right <= overlay.Window.Width + 0.5, $"{name}: {part} ends at {right}");
                }
        });
    }

    [TestMethod]
    public void ItIsBackWhereItWas()
    {
        WithOverlay(1, (overlay, _) =>
        {
            overlay.PullGrip(85, 0);
            overlay.Window.SeeThrough = 0.4;
        });
        var saved = Saved;
        Assert.AreEqual(255, saved.RadioWidth, 5);
        Assert.AreEqual(0.4, saved.RadioOpacity);

        WithOverlay(null, (overlay, _) =>
        {
            Assert.AreEqual(saved.RadioWidth, overlay.Window.Width, 1);
            Assert.AreEqual(0.4, overlay.Window.SeeThrough);
        });
        Assert.AreEqual(saved.RadioWidth, Saved.RadioWidth, 0.01, "it changes each time it is opened");
        Assert.AreEqual(saved.RadioHeight, Saved.RadioHeight, 0.01);
    }

    [TestMethod]
    public void ARightClickOnTheFrequencySelectsAndTogglesGuard()
    {
        WithOverlay(1, (overlay, player) =>
        {
            GiveRadios(player, 3);
            player.Change(r => r.selected = 1);
            overlay.Refresh();

            overlay.Click(overlay.Group("Radio2").FindControl<Control>("RadioFrequency"), RawInputModifiers.RightMouseButton);
            Assert.AreEqual(2, player.Radios.selected);
            Assert.AreEqual(1, player.Radios.radios[2].secFreq);

            overlay.Click(overlay.Group("Radio3").FindControl<Control>("RadioFrequency"), RawInputModifiers.LeftMouseButton);
            Assert.AreEqual(3, player.Radios.selected);
            Assert.AreEqual(0, player.Radios.radios[3].secFreq);
        });
    }

    [TestMethod]
    public void TheAWACSOverlayGrowsToo()
    {
        WithAWACSOverlay((overlay, _) =>
        {
            var before = SizeOnScreen(overlay, "radio10", "RadioFrequency");
            overlay.PullGrip(161, 0); // Windows makes no window wider than the screens, which are 1024 pixels on GitHub
            Assert.AreEqual(1.2, overlay.Window.Scale, 0.02);
            Assert.AreEqual(overlay.Window.Width / 805 * 220, overlay.Window.Height, 1, "it lost its shape");
            Assert.AreEqual(before.Width * overlay.Window.Scale, SizeOnScreen(overlay, "radio10", "RadioFrequency").Width, 0.5);
            foreach (var name in overlay.Groups)
                foreach (var part in overlay.Group(name).GetVisualDescendants())
                {
                    if (part is not Control { IsEffectivelyVisible: true } || part.Bounds.Width == 0) continue;
                    var end = part.TranslatePoint(new Point(part.Bounds.Width, part.Bounds.Height), overlay.Window)!.Value;
                    Assert.IsTrue(end.X <= overlay.Window.Width + 0.5 && end.Y <= overlay.Window.Height + 0.5,
                        $"{name}: {part} ends at {end}");
                }
        });
    }

    /// <summary>Whether it is ON or OFF comes last, and Linux has wider fonts.</summary>
    [TestMethod]
    public void SimultaneousTransmissionFitsOnItsButton()
    {
        WithAWACSOverlay((overlay, _) =>
        {
            var button = overlay.Window.FindControl<Button>("ToggleGlobalSimultaneousTransmissionButton")!;
            button.FontSize = 18;
            AvaloniaThread.Pump();
            var text = button.GetVisualDescendants().OfType<TextBlock>().Single();
            Assert.EndsWith("OFF", text.Text!);
            Assert.IsGreaterThan(button.Bounds.Width, text.Bounds.Width, "the font is too small for this test");
            var right = text.TranslatePoint(new Point(text.Bounds.Width, 0), button)!.Value.X;
            Assert.IsLessThanOrEqualTo(button.Bounds.Width, right);
        });
    }

    [TestMethod]
    public void TheAWACSOverlayIsBackWhereItWas()
    {
        var place = default(PixelPoint);
        WithAWACSOverlay((overlay, _) => place = overlay.Window.Position = new PixelPoint(-4000, 120));
        WithAWACSOverlay((overlay, _) => Assert.AreEqual(place, overlay.SavedPosition));
    }

    [TestMethod]
    public void AFrequencyCanBeTypedInTheAWACSOverlay()
    {
        WithAWACSOverlay((overlay, player) =>
        {
            overlay.Window.Activate();
            GiveRadios(player, 5);
            player.Change(radios => (radios.radios[2].freqMin, radios.radios[2].freqMax) = (1, 400e6));
            overlay.Refresh();
            var frequency = overlay.Group("radio2").FindControl<TextBox>("RadioFrequency")!;
            Assert.IsTrue(frequency.Focus());
            frequency.Text = "252.5";
            overlay.Refresh();
            Assert.AreEqual("252.5", frequency.Text, "it was replaced while typing");
            Assert.AreEqual(251e6, player.Radios.radios[2].freq);

            frequency.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            AvaloniaThread.Pump();
            Assert.IsFalse(frequency.IsFocused);
            Assert.AreEqual(252.5e6, player.Radios.radios[2].freq);

            overlay.Click(frequency, RawInputModifiers.RightMouseButton);
            Assert.AreEqual(2, player.Radios.selected);
            Assert.AreEqual(1, player.Radios.radios[2].secFreq);
            Assert.IsFalse(frequency.IsFocused, "the right button is not for typing");

            // another program gets the keyboard
            Assert.IsTrue(frequency.Focus());
            frequency.Text = "253";
            var platform = typeof(TopLevel).GetProperty("PlatformImpl", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(overlay.Window)!;
            ((Action)platform.GetType().GetProperty("LostFocus")!.GetValue(platform)!)();
            AvaloniaThread.Pump();
            Assert.AreEqual(253e6, player.Radios.radios[2].freq);
        });
    }

    private static void WithAWACSOverlay(Action<AvaloniaOverlayDriver, PlayerDriver> test)
    {
        var folder = Directory.CreateTempSubdirectory("srs-presets-");
        try
        {
            using var player = new PlayerDriver(folder.FullName, 9);
            TestClient.Session.Player.IsConnected = true;
            AvaloniaThread.Run(() =>
            {
                using var overlay = new AvaloniaOverlayDriver(new AWACSOverlayWindow(TestClient.Session, new FakeDesktop()));
                overlay.Refresh();
                test(overlay, player);
            });
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <param name="scale">Null to leave what is saved.</param>
    private static void WithOverlay(double? scale, Action<AvaloniaOverlayDriver, PlayerDriver> test)
    {
        var folder = Directory.CreateTempSubdirectory("srs-presets-");
        try
        {
            using var player = new PlayerDriver(folder.FullName, 9);
            if (scale is { } value) TestClient.App.Update(s => s with { RadioWidth = 170 * value, RadioOpacity = 1 });
            AvaloniaThread.Run(() =>
            {
                using var overlay = new AvaloniaOverlayDriver(new RadioOverlayWindow(TestClient.Session, new FakeDesktop()));
                overlay.Refresh();
                test(overlay, player);
            });
        }
        finally
        {
            folder.Delete(true);
        }
    }

    private static void GiveRadios(PlayerDriver player, int count)
    {
        player.Change(radios =>
        {
            for (var id = 1; id <= 5; id++)
            {
                var radio = radios.radios[id];
                radio.name = $"R{id}";
                radio.modulation = id <= count ? Modulation.AM : Modulation.DISABLED;
                radio.freq = 251e6;
                radio.freqMode = radio.guardFreqMode = Radio.FreqMode.OVERLAY;
                radio.secFreq = 0;
            }

            radios.control = PlayerRadios.RadioSwitchControls.HOTAS;
            radios.LastUpdate = MonotonicClock.Ticks;
        });
    }

    private static Size SizeOnScreen(AvaloniaOverlayDriver overlay, string group, string part)
    {
        var control = overlay.Group(group).FindControl<Control>(part)!;
        var from = control.TranslatePoint(default, overlay.Window)!.Value;
        var to = control.TranslatePoint(new Point(control.Bounds.Width, control.Bounds.Height), overlay.Window)!.Value;
        return new Size(to.X - from.X, to.Y - from.Y);
    }
}
