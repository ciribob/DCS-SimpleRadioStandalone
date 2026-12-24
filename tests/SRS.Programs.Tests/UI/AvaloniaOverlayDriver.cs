using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using SRS.Client.Avalonia.Overlays;
using SRS.Client.ViewModels.Overlays;

namespace SRS.Programs.Tests.UI;

/// <summary>To be used on the <see cref="AvaloniaThread" />.</summary>
internal sealed class AvaloniaOverlayDriver : OverlayDriver
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    public AvaloniaOverlayDriver(OverlayWindow window)
    {
        Window = window;
        Window.ShowInTaskbar = Window.ShowActivated = false;
        Groups = window is RadioOverlayWindow ? SmallOverlay : AWACSOverlay;
        SavedPosition = Window.Position;
        Window.Position = new PixelPoint(-5000, 0);
        foreach (var name in Groups)
            Group(name).PointerPressed += (_, e) => e.Handled = true; // or the window wants to be dragged
        Window.Show();
        ((DispatcherTimer)typeof(OverlayWindow).GetField("_refresh", Private)!.GetValue(Window)!).Stop();
    }

    public OverlayWindow Window { get; }

    /// <summary>Where it would have opened.</summary>
    public PixelPoint SavedPosition { get; }
    public override IReadOnlyList<string> Groups { get; }
    public override double Height => Window.Design.Height;
    public override string Text => Window.FindControl<TextBlock>("ControlText")!.Text;

    public override string Simultaneous =>
        Window.FindControl<Button>("ToggleGlobalSimultaneousTransmissionButton") is { } button ? Describe(button) : null;

    public override void Dispose()
    {
        Window.Close();
    }

    public override void Refresh()
    {
        Window.Refresh();
        AvaloniaThread.Pump();
    }

    public override bool IsShown(string group)
    {
        return Group(group).IsVisible;
    }

    public override int? Tab(string group)
    {
        return Group(group).FindControl<TabControl>("TabControl")?.SelectedIndex;
    }

    public override OverlayPart Find(string group, string name)
    {
        if (Group(group).FindControl<Control>(name) is not { } part) return null;

        return new OverlayPart
        {
            IsShown = IsShown(Group(group), part),
            IsEnabled = part.IsEffectivelyEnabled,
            Description = Describe(part),
            Press = part is Button ? () => typeof(Button).GetMethod("OnClick", Private)!.Invoke(part, null) : null,
            Drag = part is Slider slider ? value => slider.Value = value : null,
            SetNumber = part is NumericUpDown number ? value => number.Value = value : null,
            Type = part is TextBox text ? value => Type(text, value) : null,
            Click = part is Ellipse or TextBlock ? () => Click(part, RawInputModifiers.LeftMouseButton) : null,
            RightClick = part is TextBlock ? () => RightClick(part) : null
        };
    }

    public UserControl Group(string name)
    {
        return Window.FindControl<UserControl>(char.ToUpperInvariant(name[0]) + name[1..]);
    }

    public void Click(Control part, RawInputModifiers button)
    {
        var kind = button == RawInputModifiers.LeftMouseButton
            ? PointerUpdateKind.LeftButtonPressed
            : PointerUpdateKind.RightButtonPressed;
        part.RaiseEvent(new PointerPressedEventArgs(part, NewPointer(), Window, default, 0,
            new PointerPointProperties(button, kind), KeyModifiers.None));
    }

    /// <summary>Pulls the corner of the window, in units of the design.</summary>
    public void PullGrip(double right, double down)
    {
        var grip = Window.FindControl<Control>("Grip")!;
        var pointer = NewPointer();
        var left = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
        var from = new Point(Window.Width, Window.Height);
        grip.RaiseEvent(new PointerPressedEventArgs(grip, pointer, Window, from, 0, left, KeyModifiers.None));
        grip.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, grip, pointer, Window,
            from + new Point(right, down), 0, left, KeyModifiers.None));
        grip.RaiseEvent(new PointerReleasedEventArgs(grip, pointer, Window, from + new Point(right, down), 0,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None,
            MouseButton.Left));
        AvaloniaThread.Pump();
    }

    private static global::Avalonia.Input.Pointer NewPointer()
    {
        return new global::Avalonia.Input.Pointer(global::Avalonia.Input.Pointer.GetNextFreeId(), PointerType.Mouse, true);
    }

    /// <summary>
    ///     Only the guard half: a real one also selects the radio, which WPF raises as an event of its own.
    /// </summary>
    private static void RightClick(Control part)
    {
        if (part.Name is "RadioFrequency" or "RadioMetaData") (part.DataContext as RadioViewModel)?.ToggleGuardCommand.Execute(null);
    }

    private static void Type(TextBox box, string text)
    {
        box.RaiseEvent(new GotFocusEventArgs { RoutedEvent = InputElement.GotFocusEvent });
        box.Text = text;
        box.RaiseEvent(new RoutedEventArgs(InputElement.LostFocusEvent));
    }

    private static bool IsShown(Control group, Control part)
    {
        if (part is { Opacity: 0, IsHitTestVisible: false }) return false;
        if (!part.IsVisible || part.GetLogicalAncestors().TakeWhile(a => a is not TabItem).Any(a => a is Border { IsVisible: false }))
            return false;
        return part.Name?.StartsWith("Encryption") != true || part.Name == "EncryptionTab" ||
               group.FindControl<TabItem>("EncryptionTab")!.IsVisible;
    }

    private static string Describe(Control part)
    {
        var able = part.IsEffectivelyEnabled ? "" : " disabled";
        return part switch
        {
            Ellipse light => Colour(light.Fill),
            TextBlock { Name: "TunedClients" } text => $"'👤{text.Text}' {Colour(text.Foreground)}", // the person is drawn
            TextBlock { Name: "RadioMetaData" } text =>
                $"'{text.Text}{ListenersBeside(text)}' {Colour(text.Foreground)}",
            TextBlock text => $"'{text.Text}' {Colour(text.Foreground)}",
            TextBox text => $"'{text.Text}' {Colour(text.Foreground)}{able}",
            Slider slider => $"{slider.Value.ToString("0.##", CultureInfo.InvariantCulture)}{able}",
            NumericUpDown number => $"{number.Value}{able}",
            Button { Name: "EncryptionButton" } button => $"'{button.Content}'{able}",
            Button { Name: ['U', 'p', ..] or ['D', 'o', 'w', 'n', ..] } => $"shown{able}",
            Button button => $"'{button.Content}' {Colour(button.Foreground)}{able}",
            _ => "shown"
        };
    }

    /// <summary>As the WPF overlay writes it: there it is part of the text.</summary>
    private static string ListenersBeside(Control details)
    {
        var listeners = ((Panel)details.Parent)!.Children.OfType<TextBlock>().Single(t => t.Name == "Listeners");
        return listeners.IsVisible ? " 👤" + listeners.Text : "";
    }

    private static string Colour(IBrush brush)
    {
        var colour = ((ISolidColorBrush)brush).Color;
        return $"#{colour.A:X2}{colour.R:X2}{colour.G:X2}{colour.B:X2}";
    }
}
