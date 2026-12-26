using System;
using SRS.Protocol.Player;
using SRS.Radios.State;

namespace SRS.Radios;

/// <summary>What the user can do to the transponder, if the aircraft leaves it to SRS.</summary>
public sealed class TransponderControls(PlayerState player)
{
    /// <summary>Null if there is none.</summary>
    public Transponder? GetTransponder()
    {
        return Of(player.Radios);
    }

    private static Transponder? Of(PlayerRadios radios)
    {
        return radios.IsCurrent() && radios.iff is { control: not Transponder.IFFControlMode.DISABLED } transponder
            ? transponder
            : null;
    }

    public bool ToggleIdent()
    {
        return Change(transponder => transponder.status = transponder.status == Transponder.IFFStatus.NORMAL
            ? Transponder.IFFStatus.IDENT
            : Transponder.IFFStatus.NORMAL, true);
    }

    public bool SetIdent(bool on)
    {
        return Change(transponder => transponder.status = on ? Transponder.IFFStatus.IDENT : Transponder.IFFStatus.NORMAL,
            true);
    }

    public bool TogglePower()
    {
        return Change(transponder => transponder.status = transponder.status == Transponder.IFFStatus.OFF
            ? Transponder.IFFStatus.NORMAL
            : Transponder.IFFStatus.OFF);
    }

    public bool SetPower(bool on)
    {
        return Change(transponder => transponder.status = on ? Transponder.IFFStatus.NORMAL : Transponder.IFFStatus.OFF);
    }

    /// <summary>The first digit is 0 to 7, the second 0 to 3. Below 0 is off.</summary>
    public bool SetMode1(int code)
    {
        return Change(transponder => transponder.mode1 =
            code < 0 ? -1 : Math.Min(code / 10, 7) * 10 + Math.Min(code % 10, 3));
    }

    public bool SetMode2(int code)
    {
        return Change(transponder => transponder.mode2 = Octal(code));
    }

    public bool SetMode3(int code)
    {
        return Change(transponder => transponder.mode3 = Octal(code));
    }

    public bool ToggleMode4()
    {
        return Change(transponder => transponder.mode4 = !transponder.mode4);
    }

    public bool SetMode4(bool on)
    {
        return Change(transponder => transponder.mode4 = on);
    }

    /// <summary>Digits above 7 become 7. Below 0 is off.</summary>
    private static int Octal(int code)
    {
        if (code < 0) return -1;

        var result = 0;
        for (var place = 1; code > 0; place *= 10, code /= 10) result += Math.Min(code % 10, 7) * place;
        return result;
    }

    /// <returns>False if the transponder isn't controlled here.</returns>
    private bool Change(Action<Transponder> change, bool onlyWithPower = false)
    {
        using var _ = player.Changing();
        player.SendSoon();
        if (Of(player.Live) is not { control: Transponder.IFFControlMode.OVERLAY } transponder ||
            (onlyWithPower && transponder.status == Transponder.IFFStatus.OFF)) return false;

        change(transponder);
        return true;
    }
}
