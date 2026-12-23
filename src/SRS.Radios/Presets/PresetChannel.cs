namespace SRS.Radios.Presets;

public class PresetChannel
{
    public required string Text { get; set; }
    public required object Value { get; set; }
    public int Channel { get; set; }

    public int MidsChannel { get; set; }

    public override string ToString()
    {
        return Text;
    }
}