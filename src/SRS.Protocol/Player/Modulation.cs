namespace SRS.Protocol.Player;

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
    /// <summary>Sounds like the intercom: a data link or a satellite, without the noise of a radio.</summary>
    public static bool IsIntercomLike(this Modulation modulation)
    {
        return modulation is Modulation.INTERCOM or Modulation.SATCOM or Modulation.MIDS;
    }
}