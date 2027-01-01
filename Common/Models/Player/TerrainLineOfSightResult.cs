using Ciribob.DCS.SimpleRadio.Standalone.Common.Itu;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

public sealed record TerrainLineOfSightResult(
    bool IsClear, GroundPath? GroundPath, double SeaShare, LatLngPosition MyPosition, LatLngPosition TheirPosition);
