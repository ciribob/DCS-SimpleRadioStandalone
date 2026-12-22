using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.RadioOverlayWindow;

/// <summary>
///     Interaction logic for RadioOverlayWindow.xaml
/// </summary>
public partial class RadioOverlayWindow : Window
{
    private readonly ClientSettingsStore _globalSettings = ClientSettingsStore.Instance;

    private readonly double _originalMinHeight;

    private readonly double _radioHeight;

    private readonly DispatcherTimer _updateTimer;
    private readonly RadioOverlayViewModel _radios = new(CurrentClient.Session, TranslatedOverlayWords.Get());

    private double _aspectRatio;

    private long _lastFocus;

    private RadioCapabilities _radioCapabilitiesWindow;


    public RadioOverlayWindow()
    {
        DataContext = _radios;
        InitializeComponent();

        WindowStartupLocation = WindowStartupLocation.Manual;

        _aspectRatio = MinWidth / MinHeight;


        _originalMinHeight = MinHeight;
        _radioHeight = Radio1.Height;

        AllowsTransparency = true;
        Opacity = _globalSettings.Current.RadioOpacity;
        WindowOpacitySlider.Value = Opacity;

        //allows click and drag anywhere on the window
        ContainerPanel.MouseLeftButtonDown += WrapPanel_MouseLeftButtonDown;

        Left = _globalSettings.Current.RadioX;
        Top = _globalSettings.Current.RadioY;

        Width = _globalSettings.Current.RadioWidth;
        Height = _globalSettings.Current.RadioHeight;

        //  Window_Loaded(null, null);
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
        ShowRadios(_radios.RadioCount);
        FocusDCS();
    }

    private void ShowRadios(int count)
    {
        Radio4.Visibility = count >= 4 ? Visibility.Visible : Visibility.Collapsed;
        Radio5.Visibility = count >= 5 ? Visibility.Visible : Visibility.Collapsed;

        var height = _originalMinHeight + _radioHeight * (count - 3);
        if (MinHeight == height) return;

        MinHeight = height;
        Recalculate();
    }

    private void Recalculate()
    {
        _aspectRatio = MinWidth / MinHeight;
        containerPanel_SizeChanged(null, null);
        Height = Height + 1;
    }

    private void FocusDCS()
    {
        if (_globalSettings.Current.RefocusDCS)
        {
            var overlayWindow = new WindowInteropHelper(this).Handle;

            //focus DCS if needed
            var foreGround = WindowHelper.GetForegroundWindow();

            var localByName = Process.GetProcessesByName("dcs");

            if (localByName != null && localByName.Length > 0)
            {
                //either DCS is in focus OR Overlay window is not in focus
                if (foreGround == localByName[0].MainWindowHandle || overlayWindow != foreGround ||
                    IsMouseOver)
                    _lastFocus = Common.MonotonicClock.Ticks;
                else if (Common.MonotonicClock.Ticks > _lastFocus + 20000000 && overlayWindow == foreGround)
                    WindowHelper.BringProcessToFront(localByName[0]);
            }
        }
    }

    private void WrapPanel_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        DragMove();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _globalSettings.Update(s => s with
        {
            RadioWidth = Width, RadioHeight = Height, RadioOpacity = Opacity, RadioX = Left, RadioY = Top
        });
        base.OnClosing(e);

        _updateTimer.Stop();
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

    private void Button_About(object sender, RoutedEventArgs e)
    {
        //Show Radio Capabilities
        if (_radioCapabilitiesWindow == null || !_radioCapabilitiesWindow.IsVisible ||
            _radioCapabilitiesWindow.WindowState == WindowState.Minimized)
        {
            _radioCapabilitiesWindow?.Close();

            _radioCapabilitiesWindow = new RadioCapabilities();
            _radioCapabilitiesWindow.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            _radioCapabilitiesWindow.Owner = this;
            _radioCapabilitiesWindow.ShowDialog();
        }
        else
        {
            _radioCapabilitiesWindow?.Close();
            _radioCapabilitiesWindow = null;
        }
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
        var value = Math.Min(xScale, yScale);
        ScaleValue = (double)OnCoerceScaleValue(RadioOverlayWin, value);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        if (sizeInfo.WidthChanged)
            Width = sizeInfo.NewSize.Height * _aspectRatio;
        else
            Height = sizeInfo.NewSize.Width / _aspectRatio;


        // Console.WriteLine(this.Height +" width:"+ this.Width);
    }

    private void RadioOverlayWindow_OnLocationChanged(object sender, EventArgs e)
    {
        //reset last focus so we dont switch back to dcs while dragging
        _lastFocus = Common.MonotonicClock.Ticks;
    }

    #region ScaleValue Depdency Property //StackOverflow: http://stackoverflow.com/questions/3193339/tips-on-developing-resolution-independent-application/5000120#5000120

    public static readonly DependencyProperty ScaleValueProperty = DependencyProperty.Register("ScaleValue",
        typeof(double), typeof(RadioOverlayWindow),
        new UIPropertyMetadata(1.0, OnScaleValueChanged,
            OnCoerceScaleValue));

    private static object OnCoerceScaleValue(DependencyObject o, object value)
    {
        var mainWindow = o as RadioOverlayWindow;
        if (mainWindow != null)
            return mainWindow.OnCoerceScaleValue((double)value);
        return value;
    }

    private static void OnScaleValueChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        var mainWindow = o as RadioOverlayWindow;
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