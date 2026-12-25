namespace SRS.Radios.Presets;

public class PresetChannel
{
    public required string Text { get; set; }
    /// <summary>The frequency in Hz.</summary>
    public required double Value { get; set; }
    public int Channel { get; set; }

    public int MidsChannel { get; set; }

    public override string ToString()
    {
        return Text;
    }
}