using Avalonia;
using Avalonia.Controls;
using SRS.Client.Core;
using SRS.Client.ViewModels;
using SRS.Client.ViewModels.Overlays;
using SRS.Client.Desktop;

namespace SRS.Client.Avalonia.Overlays;

/// <summary>The big overlay: ten radios and the intercom. Only its place is saved, as in the WPF client.</summary>
public partial class AWACSOverlayWindow : OverlayWindow
{
    private readonly AWACSOverlayViewModel _radios;

    public AWACSOverlayWindow(ClientSession session, IDialogs dialogs) : base(AppSettings.In(session.Settings))
    {
        _radios = new AWACSOverlayViewModel(session, TranslatedOverlayWords.Get(), dialogs);
        DataContext = _radios;
        InitializeComponent();
        Design = new Size(805, 220);
        MoveTo(Settings.Current.AWACSX, Settings.Current.AWACSY);
    }

    public override void Refresh()
    {
        _radios.Refresh();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        var unit = PositionUnit;
        Settings.Update(s => s with { AWACSX = Position.X / unit, AWACSY = Position.Y / unit });
        _radios.Close();
    }
}
