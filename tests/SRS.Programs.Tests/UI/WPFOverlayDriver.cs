using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using SRS.Client.WPF.UI.ClientWindow;
using SRS.Client.WPF.UI.ClientWindow.RadioOverlayWindow;
using Xceed.Wpf.Toolkit;

namespace SRS.Programs.Tests.UI;

/// <summary>To be used on the <see cref="WPFThread" />.</summary>
internal sealed class WPFOverlayDriver : OverlayDriver
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly OverlayWindow _window;

    public WPFOverlayDriver(OverlayWindow window)
    {
        _window = window;
        Groups = window is RadioOverlayWindow
            ? SmallOverlay
            : Enumerable.Range(1, 10).Select(i => $"radio{i}").Append("intercom").ToList();
        ((DispatcherTimer)typeof(OverlayWindow).GetField("_updateTimer", Private)!.GetValue(window)!).Stop();
        window.ShowInTaskbar = false;
        window.ShowActivated = false;
        window.Left = -5000;
        foreach (var name in Groups)
            Group(name).MouseDown += (_, e) => e.Handled = true; // or the window wants to be dragged
        window.Show();
    }

    public override IReadOnlyList<string> Groups { get; }
    public override double Height => _window.MinHeight;
    public override string Text => ((TextBlock)_window.FindName("ControlText")).Text;

    public override string Simultaneous =>
        _window.FindName("ToggleGlobalSimultaneousTransmissionButton") is Button button ? Describe(button) : null;

    public override void Dispose()
    {
        _window.Close();
    }

    public override void Refresh()
    {
        _window.Refresh();
        WPFThread.Pump();
    }

    public override bool IsShown(string group)
    {
        return Group(group).Visibility == Visibility.Visible;
    }

    public override int? Tab(string group)
    {
        return (Group(group).FindName("TabControl") as TabControl)?.SelectedIndex;
    }

    public override OverlayPart Find(string group, string name)
    {
        if (Group(group).FindName(name) is not FrameworkElement part) return null;

        return new OverlayPart
        {
            IsShown = IsShown(Group(group), part),
            IsEnabled = part.IsEnabled,
            Description = Describe(part),
            Press = part is ButtonBase
                ? () => typeof(ButtonBase).GetMethod("OnClick", Private)!.Invoke(part, null)
                : null,
            Drag = part is Slider slider ? value => Drag(slider, value) : null,
            SetNumber = part is IntegerUpDown number ? value => number.Value = value : null,
            Type = part is TextBox { Focusable: true } text ? value => Type(text, value) : null,
            Click = part is Ellipse or TextBlock ? () => Click(part, MouseButton.Left, UIElement.MouseDownEvent) : null,
            RightClick = part is TextBlock
                ? () => Click(part, MouseButton.Right, UIElement.MouseRightButtonDownEvent)
                : null
        };
    }

    private FrameworkElement Group(string name)
    {
        return (FrameworkElement)_window.FindName(name);
    }

    private static void Drag(Slider slider, double value)
    {
        slider.RaiseEvent(new DragStartedEventArgs(0, 0));
        slider.Value = value;
        slider.RaiseEvent(new DragCompletedEventArgs(0, 0, false));
    }

    private static void Type(TextBox box, string text)
    {
        box.RaiseEvent(new RoutedEventArgs(UIElement.GotFocusEvent));
        box.Text = text;
        box.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
    }

    private static void Click(UIElement part, MouseButton button, RoutedEvent routed)
    {
        part.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, button) { RoutedEvent = routed });
    }

    private static bool IsShown(FrameworkElement group, FrameworkElement part)
    {
        if (part.Visibility != Visibility.Visible) return false;
        return !part.Name.StartsWith("Encryption") || part.Name == "EncryptionTab" ||
               ((FrameworkElement)group.FindName("EncryptionTab")).Visibility == Visibility.Visible;
    }

    private static string Describe(FrameworkElement part)
    {
        var able = part.IsEnabled ? "" : " disabled";
        return part switch
        {
            Ellipse light => Colour(light.Fill),
            TextBlock text => $"'{text.Text}' {Colour(text.Foreground)}",
            TextBox text => $"'{text.Text}' {Colour(text.Foreground)}{able}",
            Slider slider => $"{slider.Value.ToString("0.##", CultureInfo.InvariantCulture)}{able}",
            IntegerUpDown number => $"{number.Value}{able}",
            Button { Name: "EncryptionButton" } button => $"'{button.Content}'{able}",
            Button { Name: ['U', 'p', ..] or ['D', 'o', 'w', 'n', ..] } => $"shown{able}",
            Button button => $"'{button.Content}' {Colour(button.Foreground)}{able}",
            _ => "shown"
        };
    }

    private static string Colour(Brush brush)
    {
        return ((SolidColorBrush)brush).Color.ToString();
    }
}
