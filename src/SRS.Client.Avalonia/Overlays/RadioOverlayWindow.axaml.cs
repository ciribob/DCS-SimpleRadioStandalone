using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SRS.Client.Core;
using SRS.Client.Desktop;
using SRS.Client.ViewModels;
using SRS.Client.ViewModels.Overlays;

namespace SRS.Client.Avalonia.Overlays;

/// <summary>The small overlay: the radios of an aircraft, its intercom and its transponder.</summary>
public partial class RadioOverlayWindow : OverlayWindow
{
    private const double RadioHeight = 75;
    private static readonly Size ThreeRadios = new(170, 355);
    private readonly RadioOverlayViewModel _radios;
    private readonly ClientSession _session;
    private RadioCapabilitiesWindow? _capabilities;
    private readonly GameFocus _focus = new();

    public RadioOverlayWindow(ClientSession session, IDialogs dialogs) : base(AppSettings.In(session.Settings))
    {
        _session = session;
        _radios = new RadioOverlayViewModel(session, TranslatedOverlayWords.Get(), dialogs);
        DataContext = _radios;
        InitializeComponent();

        var saved = Settings.Current;
        Design = ThreeRadios;
        Scale = saved.RadioWidth / ThreeRadios.Width;
        SeeThrough = saved.RadioOpacity;
        MoveTo(saved.RadioX, saved.RadioY);
        PositionChanged += (_, _) => _focus.Used(); // or DCS would come to the front during a drag
        Refresh();
    }

    public override void Refresh()
    {
        _radios.Refresh();
        Radio4.IsVisible = _radios.RadioCount >= 4;
        Radio5.IsVisible = _radios.RadioCount >= 5;
        Design = ThreeRadios.WithHeight(ThreeRadios.Height + RadioHeight * (_radios.RadioCount - 3));
        if (Settings.Current.RefocusDCS) _focus.Return(TryGetPlatformHandle()?.Handle ?? 0, IsPointerOver);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        var unit = PositionUnit;
        Settings.Update(s => s with
        {
            RadioWidth = Design.Width * Scale, RadioHeight = Design.Height * Scale, RadioOpacity = SeeThrough,
            RadioX = Position.X / unit, RadioY = Position.Y / unit
        });
    }

    private void About_Click(object? sender, RoutedEventArgs e)
    {
        _capabilities?.Close();
        _capabilities = new RadioCapabilitiesWindow(_session);
        _ = _capabilities.ShowDialog(this);
    }
}
