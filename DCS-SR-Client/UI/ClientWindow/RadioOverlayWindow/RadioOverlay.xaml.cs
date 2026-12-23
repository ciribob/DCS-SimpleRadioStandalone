using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.RadioOverlayWindow;

/// <summary>
///     Interaction logic for RadioOverlayWindow.xaml
/// </summary>
public partial class RadioOverlayWindow : OverlayWindow
{
    private readonly double _originalMinHeight;

    private readonly double _radioHeight;

    private readonly RadioOverlayViewModel _radios = new(CurrentClient.Session, TranslatedOverlayWords.Get());

    private long _lastFocus;

    private RadioCapabilities _radioCapabilitiesWindow;

    public RadioOverlayWindow()
    {
        DataContext = _radios;
        InitializeComponent();

        AspectRatio = MinWidth / MinHeight;

        _originalMinHeight = MinHeight;
        _radioHeight = Radio1.Height;

        Opacity = Settings.Current.RadioOpacity;
        WindowOpacitySlider.Value = Opacity;

        Left = Settings.Current.RadioX;
        Top = Settings.Current.RadioY;

        Width = Settings.Current.RadioWidth;
        Height = Settings.Current.RadioHeight;

        Start();
    }

    public override void Refresh()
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
        AspectRatio = MinWidth / MinHeight;
        Content_SizeChanged(null, null);
        Height = Height + 1;
    }

    private void FocusDCS()
    {
        if (Settings.Current.RefocusDCS)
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

    protected override void OnClosing(CancelEventArgs e)
    {
        Settings.Update(s => s with
        {
            RadioWidth = Width, RadioHeight = Height, RadioOpacity = Opacity, RadioX = Left, RadioY = Top
        });
        base.OnClosing(e);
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

    private void RadioOverlayWindow_OnLocationChanged(object sender, EventArgs e)
    {
        //reset last focus so we dont switch back to dcs while dragging
        _lastFocus = Common.MonotonicClock.Ticks;
    }
}
