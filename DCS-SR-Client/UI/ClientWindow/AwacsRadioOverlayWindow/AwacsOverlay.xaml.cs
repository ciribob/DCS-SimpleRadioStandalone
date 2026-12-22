using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.AwacsRadioOverlayWindow;

/// <summary>
///     Interaction logic for RadioOverlayWindow.xaml
/// </summary>
public partial class AwaRadioOverlayWindow : Window
{
    private readonly double _aspectRatio;

    private readonly ClientSettingsStore _globalSettings = ClientSettingsStore.Instance;

    private readonly DispatcherTimer _updateTimer;
    private readonly AwacsOverlayViewModel _radios = new(CurrentClient.Session, TranslatedOverlayWords.Get());

    public AwaRadioOverlayWindow()
    {
        DataContext = _radios;
        InitializeComponent();

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = _globalSettings.Current.AwacsX;
        Top = _globalSettings.Current.AwacsY;

        _aspectRatio = MinWidth / MinHeight;

        AllowsTransparency = true;
        windowOpacitySlider.Value = Opacity;

        //allows click and drag anywhere on the window
        containerPanel.MouseLeftButtonDown += WrapPanel_MouseLeftButtonDown;

        CalculateScale();

        RadioRefresh(null, null);

        //init radio refresh
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        _updateTimer.Tick += RadioRefresh;
        _updateTimer.Start();
    }

    private void RadioRefresh(object sender, EventArgs eventArgs)
    {
        _radios.Refresh();
    }

    private void WrapPanel_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        DragMove();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _globalSettings.Update(s => s with { AwacsX = Left, AwacsY = Top });

        base.OnClosing(e);

        _updateTimer.Stop();
        _radios.Close();
    }

    private void Button_Minimise(object sender, RoutedEventArgs e)
    {
        // Minimising a window without a taskbar icon leads to the window's menu bar still showing up in the bottom of screen
        // Since controls are unusable, but a very small portion of the always-on-top window still showing, we're closing it instead, similar to toggling the overlay
        if (_globalSettings.Current.RadioOverlayTaskbarHide)
            Close();
        else
            WindowState = WindowState.Minimized;
    }


    private void Button_Close(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void windowOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        Opacity = e.NewValue;
    }

    private void containerPanel_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        //force aspect ratio
        CalculateScale();

        WindowState = WindowState.Normal;
    }

    private void CalculateScale()
    {
        var yScale = ActualHeight / RadioOverlayWin.MinWidth;
        var xScale = ActualWidth / RadioOverlayWin.MinWidth;
        var value = Math.Max(xScale, yScale);
        ScaleValue = (double)OnCoerceScaleValue(RadioOverlayWin, value);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        if (sizeInfo.WidthChanged)
            Width = sizeInfo.NewSize.Height * _aspectRatio;
        else
            Height = sizeInfo.NewSize.Width / _aspectRatio;
    }

    #region ScaleValue Depdency Property //StackOverflow: http://stackoverflow.com/questions/3193339/tips-on-developing-resolution-independent-application/5000120#5000120

    public static readonly DependencyProperty ScaleValueProperty = DependencyProperty.Register("ScaleValue",
        typeof(double), typeof(AwaRadioOverlayWindow),
        new UIPropertyMetadata(1.0, OnScaleValueChanged,
            OnCoerceScaleValue));


    private static object OnCoerceScaleValue(DependencyObject o, object value)
    {
        var mainWindow = o as AwaRadioOverlayWindow;
        if (mainWindow != null)
            return mainWindow.OnCoerceScaleValue((double)value);
        return value;
    }

    private static void OnScaleValueChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        var mainWindow = o as AwaRadioOverlayWindow;
        if (mainWindow != null)
            mainWindow.OnScaleValueChanged((double)e.OldValue, (double)e.NewValue);
    }

    protected virtual double OnCoerceScaleValue(double value)
    {
        if (double.IsNaN(value))
            return 1.0f;

        value = Math.Max(0.1, value);
        return value;
    }

    protected virtual void OnScaleValueChanged(double oldValue, double newValue)
    {
    }

    public double ScaleValue
    {
        get => (double)GetValue(ScaleValueProperty);
        set => SetValue(ScaleValueProperty, value);
    }

    #endregion
}