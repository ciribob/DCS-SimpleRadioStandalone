namespace SRS.Radios.Presets;

public class PresetChannel
{
    public string Text { get; set; }
    public object Value { get; set; }
    public int Channel { get; set; }

    public int MidsChannel { get; set; }

    public override string ToString()
    {
        return Text;
    }
}