namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

public enum Modulation
{
    AM = 0,
    FM = 1,
    INTERCOM = 2,
    DISABLED = 3,
    HAVEQUICK = 4,
    SATCOM = 5,
    MIDS = 6,
    SINCGARS = 7
}

public static class ModulationExtensions
{
    // Values valid on the UDP voice wire. DISABLED and internal PASSTHROUGH are not.
    public static bool IsTransmittable(this Modulation modulation) => Modulation.AM <= modulation && modulation <= Modulation.SINCGARS && modulation != Modulation.DISABLED;
}