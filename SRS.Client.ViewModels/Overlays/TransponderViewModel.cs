using System;
using System.Globalization;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>The transponder of the small overlay. Refresh it all the time, like a radio.</summary>
public sealed partial class TransponderViewModel : ObservableObject
{
    private readonly ClientSession _session;

    /// <summary>It is on, and the user sets it here instead of in the cockpit.</summary>
    [ObservableProperty] private bool _canChange;

    [ObservableProperty] private bool _hasMode2;
    [ObservableProperty] private bool _isIdentifying;
    [ObservableProperty] private bool _isMode4On;
    [ObservableProperty] private bool _isOn;

    public TransponderViewModel(ClientSession session)
    {
        _session = session;
        Mode1 = new TransponderCode("D2", code => EnterCode(() => session.Transponder.SetMode1(code)));
        Mode3 = new TransponderCode("D4", code => EnterCode(() => session.Transponder.SetMode3(code)));
        Refresh();
    }

    public TransponderCode Mode1 { get; }
    public TransponderCode Mode3 { get; }

    private bool IsControlledHere =>
        _session.Transponder.GetTransponder()?.control == Transponder.IFFControlMode.OVERLAY;

    public void Refresh()
    {
        var transponder = _session.Transponder.GetTransponder();
        IsOn = transponder != null && transponder.status != Transponder.IFFStatus.OFF;
        CanChange = IsOn && IsControlledHere;
        Mode1.Show(IsOn ? transponder.mode1 : -1, CanChange);
        Mode3.Show(IsOn ? transponder.mode3 : -1, CanChange);
        HasMode2 = IsOn && transponder.mode2 > -1;
        IsMode4On = IsOn && transponder.mode4;
        IsIdentifying = IsOn && transponder.status == Transponder.IFFStatus.IDENT;
    }

    private void EnterCode(Action set)
    {
        if (IsControlledHere) set();
        Refresh();
    }

    [RelayCommand]
    private void TogglePower()
    {
        if (IsControlledHere) _session.Transponder.TogglePower();
        Refresh();
    }

    [RelayCommand]
    private void ToggleMode4()
    {
        _session.Transponder.Mode4Toggle();
        Refresh();
    }

    [RelayCommand]
    private void ToggleIdent()
    {
        _session.Transponder.ToggleIdent();
        Refresh();
    }
}

/// <summary>A code that can be typed in.</summary>
public sealed partial class TransponderCode : ObservableObject
{
    private const string None = "--";
    private readonly Action<int> _enter;
    private readonly string _format;
    private bool _canChange;
    private bool _isEditing;
    [ObservableProperty] private string _text = None;

    internal TransponderCode(string format, Action<int> enter)
    {
        _format = format;
        _enter = enter;
    }

    /// <summary>The user starts typing, and the text is left alone until <see cref="EndEdit" />.</summary>
    /// <returns>Whether the user may.</returns>
    public bool BeginEdit()
    {
        return _isEditing = _canChange;
    }

    /// <summary>Sets what was typed. Anything but a number turns the mode off.</summary>
    public void EndEdit()
    {
        if (!_isEditing) return;

        _isEditing = false;
        _enter(int.TryParse(Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var code) ? code : -1);
    }

    internal void Show(int code, bool canChange)
    {
        _canChange = canChange;
        if (!_isEditing || !canChange) Text = code == -1 ? None : code.ToString(_format);
    }
}