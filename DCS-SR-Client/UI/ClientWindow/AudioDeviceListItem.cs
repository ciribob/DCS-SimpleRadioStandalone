namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow;

public class AudioDeviceListItem
{
    public string Text { get; init; }

    /// <summary>Null for the first entry, which stands for no choice.</summary>
    public string Id { get; init; }

    public override string ToString()
    {
        return Text;
    }
}