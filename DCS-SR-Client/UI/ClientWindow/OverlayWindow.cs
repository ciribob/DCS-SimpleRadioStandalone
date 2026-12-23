using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using SRS.Client.ViewModels;
using SRS.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow;

/// <summary>
///     What the two radio overlays have in common: they float, keep their shape, and scale what is in them.
///     Not abstract, because XAML can't name such a window.
/// </summary>
public class OverlayWindow : Window
{
    // from http://stackoverflow.com/questions/3193339/tips-on-developing-resolution-independent-application/5000120#5000120
    public static readonly DependencyProperty ScaleValueProperty = DependencyProperty.Register(nameof(ScaleValue),
        typeof(double), typeof(OverlayWindow),
        new UIPropertyMetadata(1.0, null, (_, value) => double.IsNaN((double)value) ? 1.0 : Math.Max(0.1, (double)value)));

    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromMilliseconds(80) };

    public OverlayWindow()
    {
        WindowStartupLocation = WindowStartupLocation.Manual;
        AllowsTransparency = true;
        _updateTimer.Tick += (_, _) => Refresh();
    }

    protected static ISettingsStore<AppSettings> Settings => CurrentSettings.App;

    /// <summary>Width divided by height.</summary>
    protected double AspectRatio { get; set; }

    public double ScaleValue
    {
        get => (double)GetValue(ScaleValueProperty);
        set => SetValue(ScaleValueProperty, value);
    }

    /// <summary>Shows how the radios are now.</summary>
    public virtual void Refresh()
    {
    }

    /// <summary>The scale for a window that is this much wider and higher than its smallest width.</summary>
    protected virtual double Scale(double width, double height)
    {
        return Math.Min(width, height);
    }

    /// <summary>To be called at the end of the constructor.</summary>
    protected void Start()
    {
        CalculateScale();
        Refresh();
        _updateTimer.Start();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        _updateTimer.Stop();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        if (sizeInfo.WidthChanged)
            Width = sizeInfo.NewSize.Height * AspectRatio;
        else
            Height = sizeInfo.NewSize.Width / AspectRatio;
    }

    protected void Content_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        CalculateScale();
        WindowState = WindowState.Normal;
    }

    protected void Content_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        DragMove();
    }

    protected void Opacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        Opacity = e.NewValue;
    }

    protected void Button_Minimise(object sender, RoutedEventArgs e)
    {
        // A minimised window without a taskbar icon still shows its menu bar at the bottom of the screen, always on top
        // and of no use. So it's closed instead, as when the overlay is toggled
        if (Settings.Current.RadioOverlayTaskbarHide)
            Close();
        else
            WindowState = WindowState.Minimized;
    }

    protected void Button_Close(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void CalculateScale()
    {
        ScaleValue = Scale(ActualWidth / MinWidth, ActualHeight / MinWidth);
    }
}
