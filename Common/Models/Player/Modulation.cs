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
    public static bool IsTransmittable(this Modulation modulation) => modulation is not Modulation.DISABLED;
    public static bool IsAnalog(this Modulation modulation) => modulation.IsTransmittable() && modulation is Modulation.AM or Modulation.FM or Modulation.HAVEQUICK or Modulation.SINCGARS;
    public static bool IsDigital(this Modulation modulation) => modulation is Modulation.SATCOM or Modulation.MIDS;
    public static bool IsIntercomLike(this Modulation modulation) => modulation is Modulation.INTERCOM or Modulation.SATCOM or Modulation.MIDS;
    public static bool IsHalfDuplex(this Modulation modulation) => modulation is Modulation.AM or Modulation.FM or Modulation.HAVEQUICK or Modulation.MIDS or Modulation.SINCGARS;
}
