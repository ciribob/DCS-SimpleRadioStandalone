using System;

namespace SRS.Audio.Codecs;

// https://github.com/jgaeddert/liquid-dsp/blob/582f135d1381aacbc36769d779062f33aa697473/src/audio/src/cvsd.c#L124
internal class CVSD
{
    private static readonly int BitMask = 0b111;
    private static readonly float Zeta = 1.5f;

    private static readonly float DeltaMin = 0.01f;
    private static readonly float DeltaMax = 1f;

    private float _reference = 0f;
    private int _bitref = 0;
    private float _delta = 0f;
    
    public float Transform(float sample)
    {
        var bit = (_reference > sample) ? 0 : 1;
        _bitref <<= 1;
        _bitref |= bit;
        _bitref &= BitMask;

        if (_bitref == 0 || _bitref == BitMask)
        {
            _delta *= Zeta;
        }
        else
        {
            _delta /= Zeta;
        }

        _delta = Math.Max(Math.Min(_delta, DeltaMax), DeltaMin);
        _reference += (bit != 0 ? 1 : -1) * _delta;

        _reference = Math.Max(Math.Min(_reference, 1f), -1f);

        return _reference;
    }
}
