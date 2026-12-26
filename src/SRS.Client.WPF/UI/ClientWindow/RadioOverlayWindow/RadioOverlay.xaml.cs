using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using SRS.Client.ViewModels.Overlays;
using SRS.Client.Core;
using SRS.Client.Desktop;
using SRS.Client.ViewModels;

namespace SRS.Client.WPF.UI.ClientWindow.RadioOverlayWindow;

/// <summary>
///     Interaction logic for RadioOverlayWindow.xaml
/// </summary>
public partial class RadioOverlayWindow : OverlayWindow
{
    /// <summary>With three radios, the fewest it shows.</summary>
    private readonly double _originalMinHeight;

    private readonly double _radioHeight;

    private readonly RadioOverlayViewModel _radios;

    private readonly ClientSession _session;

    private readonly GameFocus _focus = new();

    private RadioCapabilities _radioCapabilitiesWindow;

    public RadioOverlayWindow(ClientSession session, IDialogs dialogs)
    {
        Settings = AppSettings.In(session.Settings);
        _session = session;
        _radios = new RadioOverlayViewModel(session, TranslatedOverlayWords.Get(), dialogs);
        DataContext = _radios;
        InitializeComponent();

        AspectRatio = MinWidth / MinHeight;

        _originalMinHeight = MinHeight;
        _radioHeight = Radio1.Height;

        Opacity = Settings.Current.RadioOpacity;
        WindowOpacitySlider.Value = Opacity;

        Left = Settings.Current.RadioX;
        Top = Settings.Current.RadioY;

        // saved for three radios. Files of older versions may have it for five, but the width is right in both
        Width = Settings.Current.RadioWidth;
        Height = Width / AspectRatio;

        Start();
    }

    public override void Refresh()
    {
        _radios.Refresh();
        ShowRadios(_radios.RadioCount);
        if (Settings.Current.RefocusDCS) _focus.Return(new WindowInteropHelper(this).Handle, IsMouseOver);
    }

    private void ShowRadios(int count)
    {
        Radio4.Visibility = count >= 4 ? Visibility.Visible : Visibility.Collapsed;
        Radio5.Visibility = count >= 5 ? Visibility.Visible : Visibility.Collapsed;

        var height = _originalMinHeight + _radioHeight * (count - 3);
        if (MinHeight == height) return;

        // as wide as before, only higher or lower. The shape first: a new MinHeight can already change the height
        var width = Width;
        AspectRatio = MinWidth / height;
        MinHeight = height;
        Height = width / AspectRatio;
        Width = width;
        Content_SizeChanged(null, null);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        Settings.Update(s => s with
        {
            RadioWidth = Width, RadioHeight = Width * _originalMinHeight / MinWidth, RadioOpacity = Opacity, RadioX = Left, RadioY = Top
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

            _radioCapabilitiesWindow = new RadioCapabilities(_session);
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
        _focus.Used();
    }
}
