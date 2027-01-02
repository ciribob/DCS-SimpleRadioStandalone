namespace SRS.Protocol.Player;

/// <summary>What a game says about the ground between us and somebody else.</summary>
/// <param name="Ground">Null if they see each other.</param>
/// <param name="SeaShare">How much of the way is sea, from 0 to 1.</param>
/// <param name="MyPosition">Where we were when the game looked.</param>
/// <param name="TheirPosition">And they.</param>
public sealed record TerrainLineOfSight(
    GroundPath? Ground,
    double SeaShare,
    LatLngPosition? MyPosition,
    LatLngPosition? TheirPosition);

/// <summary>The hills in between.</summary>
/// <param name="Edge">ITU's v times the square root of the wavelength. Below 0 for a clear path.</param>
/// <param name="MyHeight">My antenna above the average ground, in metres.</param>
/// <param name="OtherHeight">Their antenna above the average ground, in metres.</param>
/// <param name="SeaShare">How much of the way is sea, from 0 to 1.</param>
public readonly record struct GroundPath(double Edge, double MyHeight, double OtherHeight, double SeaShare);
