namespace SRS.Protocol.Player;

/// <summary>What a radio is tuned to: all that decides what it can hear.</summary>
public readonly record struct Tuning(
    double Frequency,
    double GuardFrequency,
    Modulation Modulation,
    byte EncryptionKey, // 0 without encryption
    uint IntercomUnitId);

/// <summary>A transmission on one frequency, as far as it decides who can hear it.</summary>
public readonly record struct Signal(double Frequency, Modulation Modulation, byte EncryptionKey, uint UnitId);

/// <summary>
///     Whether one radio receives a signal. The server uses it to choose whom to send voice to, the client to choose the
///     radio that plays it.
/// </summary>
/// <param name="OnGuard">It came in on the second frequency.</param>
/// <param name="Decryptable">Undecryptable signals are received, but only as noise.</param>
/// <param name="Usable">Decryptable, and the radio isn't blocked by our own transmission.</param>
public readonly record struct Reception(bool OnGuard, bool Decryptable, bool Usable)
{
    // no radio is tuned this low: the default of an unused one is 1 Hz
    private const double LowestFrequency = 10000;

    /// <returns>Null when the radio doesn't receive it.</returns>
    public static Reception? Of(in Signal signal, in Tuning radio, uint ownUnitId, bool blocked, bool strictEncryption)
    {
        if (signal.Modulation == Modulation.DISABLED) return null;

        // guard is a receiver of its own, and stays on AM while the radio hops
        var same = signal.Modulation == radio.Modulation;
        var onGuard = same || (radio.Modulation == Modulation.HAVEQUICK && signal.Modulation == Modulation.AM);
        if (!onGuard) return null;

        if (signal.Modulation == Modulation.INTERCOM)
        {
            var sameUnit = signal.UnitId > 0 && (signal.UnitId == ownUnitId || signal.UnitId == radio.IntercomUnitId);
            return sameUnit ? new Reception(false, true, true) : null;
        }

        var main = same && IsTunedTo(radio.Frequency, signal.Frequency);
        var guard = IsTunedTo(radio.GuardFrequency, signal.Frequency);
        if (!main && !guard) return null;

        var decryptable = radio.EncryptionKey == signal.EncryptionKey ||
                          (!strictEncryption && signal.EncryptionKey == 0);
        var usable = decryptable && !blocked;
        return new Reception(usable ? !main : guard, decryptable, usable);
    }

    private static bool IsTunedTo(double radio, double frequency)
    {
        return radio > LowestFrequency && RadioData.FreqCloseEnough(radio, frequency);
    }
}
