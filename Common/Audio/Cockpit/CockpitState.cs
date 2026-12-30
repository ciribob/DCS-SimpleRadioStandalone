using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Cockpit;

/// <param name="Rpm">In percent.</param>
/// <param name="Speed">Indicated airspeed in knots.</param>
/// <param name="Open">How far the canopy or door is open, from 0 to 1.</param>
public readonly record struct CockpitState(float Rpm, float Speed, float Open)
{
    /// <summary>The values come from another player's program, so they can be anything.</summary>
    public static CockpitState Of(Ambient ambient) => new(
        Math.Clamp(ambient.rpm ?? 0f, 0f, 120f),
        Math.Clamp(ambient.speed ?? 0f, 0f, 1000f),
        ambient.open == true ? 1f : 0f);

    public CockpitState GlideTo(CockpitState target, float amount) => new(
        float.Lerp(Rpm, target.Rpm, amount),
        float.Lerp(Speed, target.Speed, amount),
        float.Lerp(Open, target.Open, amount));
}
