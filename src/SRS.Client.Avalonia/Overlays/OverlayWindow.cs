using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using SRS.Client.ViewModels;
using SRS.Settings;

namespace SRS.Client.Avalonia.Overlays;

/// <summary>
///     What the radio overlays have in common: they float, keep their shape, and scale everything in them with their size.
///     The window takes its size from the scale, never the other way round, so the two can't drift apart.
/// </summary>
public abstract class OverlayWindow : Window
{
    /// <summary>How much bigger everything is than it was designed.</summary>
    public static readonly StyledProperty<double> ScaleProperty = AvaloniaProperty.Register<OverlayWindow, double>(
        nameof(Scale), 1, coerce: (_, scale) => double.IsFinite(scale) ? Math.Max(1, scale) : 1);

    /// <summary>How well the overlay can be seen, from 0.05 to 1.</summary>
    public static readonly StyledProperty<double> SeeThroughProperty = AvaloniaProperty.Register<OverlayWindow, double>(
        nameof(SeeThrough), 1, coerce: (_, value) => Math.Clamp(value, 0.05, 1));

    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private Size _design;
    private (PixelPoint Pointer, double Width)? _resizing;

    protected OverlayWindow(ISettingsStore<AppSettings> settings)
    {
        Settings = settings;
        Classes.Add("overlay"); // for the styles
        SystemDecorations = SystemDecorations.None;
        CanResize = false; // only the grip does, which keeps the shape
        Topmost = true;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        WindowStartupLocation = WindowStartupLocation.Manual;
        _refresh.Tick += (_, _) => Refresh();
    }

    public double Scale
    {
        get => GetValue(ScaleProperty);
        set => SetValue(ScaleProperty, value);
    }

    public double SeeThrough
    {
        get => GetValue(SeeThroughProperty);
        set => SetValue(SeeThroughProperty, value);
    }

    /// <summary>The size at scale 1.</summary>
    public Size Design
    {
        get => _design;
        protected set
        {
            if (_design == value) return;

            _design = value;
            Resize();
        }
    }

    protected ISettingsStore<AppSettings> Settings { get; }
    protected override Type StyleKeyOverride => typeof(Window);

    /// <summary>
    ///     Positions are saved as WPF has them: in units of the main screen's scale. Avalonia counts real pixels.
    /// </summary>
    protected double PositionUnit => Screens.Primary?.Scaling ?? 1;

    /// <summary>Shows how the radios are now.</summary>
    public abstract void Refresh();

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _refresh.Start();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        _refresh.Stop();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ScaleProperty) Resize();
    }

    protected void MoveTo(double x, double y)
    {
        Position = new PixelPoint((int)Math.Round(x * PositionUnit), (int)Math.Round(y * PositionUnit));
    }

    /// <summary>Anywhere that isn't a button or the like.</summary>
    protected void Content_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
    }

    protected void Grip_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _resizing = (this.PointToScreen(e.GetPosition(this)), Width);
        e.Pointer.Capture((IInputElement?)sender);
        e.Handled = true;
    }

    protected void Grip_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_resizing is not { } start) return;

        var moved = this.PointToScreen(e.GetPosition(this)) - start.Pointer;
        Scale = ScaleFor(start.Width, moved.X / RenderScaling, moved.Y / RenderScaling);
    }

    protected void Grip_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _resizing = null;
        e.Pointer.Capture(null);
    }

    protected void Minimise_Click(object? sender, RoutedEventArgs e)
    {
        // without a taskbar icon there would be no way back
        if (Settings.Current.RadioOverlayTaskbarHide) Close();
        else WindowState = WindowState.Minimized;
    }

    protected void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    /// <summary>The corner follows the pointer in the direction it was pulled further.</summary>
    private double ScaleFor(double startWidth, double right, double down)
    {
        return (startWidth + Math.Max(right, down * Design.Width / Design.Height)) / Design.Width;
    }

    private void Resize()
    {
        Width = Design.Width * Scale;
        Height = Design.Height * Scale;
    }
}
