using System.Text.Json.Serialization;

namespace SRS.Audio.Dsp;

internal interface IFilter
{
    float Transform(float input);
}
