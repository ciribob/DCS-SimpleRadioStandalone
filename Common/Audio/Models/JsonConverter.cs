using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models
{
    namespace Dto
    {
        internal class JsonIFilterConverter : JsonConverter<IFilter>
        {
            private static readonly IReadOnlySet<string> ValidTypes = new HashSet<string>(["lowpass", "highpass", "peak"]).ToFrozenSet();
            public override IFilter Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                if (reader.TokenType != JsonTokenType.StartObject)
                {
                    throw new JsonException();
                }

                string type = null;
                int? frequency = null;

                float? q = null;
                float? gain = null;
                int? order = null;

                while (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.EndObject)
                    {
                        if (!frequency.HasValue)
                        {
                            throw new JsonException($"Filter must have a frequency set.");
                        }

                        if (type == null)
                        {
                            throw new JsonException($"Filter must have a type property defined.");
                        }

                        if (q.HasValue && order.HasValue)
                        {
                            throw new JsonException("Can only have one of Q or Order specified.");
                        }

                        if (gain.HasValue)
                        {
                            switch (type)
                            {
                                case "lowpass":
                                    throw new JsonException("gain not supported for lowpass.");
                                case "highpass":
                                    throw new JsonException("gain not supported for highpass.");
                            }
                        }


                        // BiQuads.
                        if (q.HasValue)
                        {
                            return BuildBiQuadFilter(type, frequency.Value, q.Value, gain);
                        }
                        else if (order.HasValue)
                        {
                            return BuildNOrderFilter(type, frequency.Value, order.Value);
                        }
                        else
                        {
                            // First order.
                            return BuildFirstOrderFilter(type, frequency.Value);
                           
                        }
                        throw new JsonException();
                    }

                    // Get the key.
                    if (reader.TokenType != JsonTokenType.PropertyName)
                    {
                        throw new JsonException();
                    }

                    string propertyName = reader.GetString().ToLowerInvariant();
                    switch (propertyName)
                    {
                        case "q":
                            reader.Read();
                            q = reader.GetSingle();
                            if (q <= 0)
                            {
                                throw new JsonException($"Q factor must be positive.");
                            }
                            break;
                        case "frequency":
                            reader.Read();
                            frequency = reader.GetInt32();
                            if (frequency <= 0)
                            {
                                throw new JsonException($"frequency must be positive.");
                            }
                            break;
                        case "$type":
                            reader.Read();
                            type = reader.GetString().ToLowerInvariant();
                            if (!ValidTypes.Contains(type))
                            {
                                throw new JsonException($"Unexpected type \"{type}\"");
                            }
                            break;
                        case "gain":
                            reader.Read();
                            gain = reader.GetSingle();
                            break;
                        case "order":
                            reader.Read();
                            order = reader.GetInt32();
                            if (order <= 0)
                            {
                                throw new JsonException($"Order must be positive.");
                            }
                            break;
                        default:
                            throw new JsonException($"Unexpected property \"{propertyName}\"");
                    }
                }

                throw new JsonException();
            }

            public override void Write(Utf8JsonWriter writer, IFilter value, JsonSerializerOptions options)
            {
                writer.WriteStartObject();

                switch (value)
                {
                    case FirstOrderLowPassFilter filter:
                        writer.WriteString("$type", "lowpass");
                        writer.WriteNumber("frequency", filter.Frequency);
                        break;
                    case FirstOrderHighPassFilter filter:
                        writer.WriteString("$type", "highpass");
                        writer.WriteNumber("frequency", filter.Frequency);
                        break;
                    case BiQuadLowPassFilter filter:
                        writer.WriteString("$type", "lowpass");
                        writer.WriteNumber("frequency", filter.Frequency);
                        writer.WriteNumber("q", filter.Q);
                        break;
                    case BiQuadHighPassFilter filter:
                        writer.WriteString("$type", "highpass");
                        writer.WriteNumber("frequency", filter.Frequency);
                        writer.WriteNumber("q", filter.Q);
                        break;
                    case BiQuadPeakingEQFilter filter:
                        writer.WriteString("$type", "peak");
                        writer.WriteNumber("frequency", filter.Frequency);
                        writer.WriteNumber("q", filter.Q);
                        writer.WriteNumber("gain", filter.Gain);
                        break;
                    case BiQuadNOrderLowPassFilter filter:
                        writer.WriteString("$type", "lowpass");
                        writer.WriteNumber("frequency", filter.Frequency);
                        writer.WriteNumber("order", filter.Order);
                        break;
                    case BiQuadNOrderHighPassFilter filter:
                        writer.WriteString("$type", "highpass");
                        writer.WriteNumber("frequency", filter.Frequency);
                        writer.WriteNumber("order", filter.Order);
                        break;
                    default:
                        throw new JsonException($"Unsupported filter type {value.GetType().Name}");
                }

                writer.WriteEndObject();
            }

            private static IFilter BuildFirstOrderFilter(string type, int frequency)
            {
                switch (type)
                {
                    case "lowpass":
                        return new FirstOrderLowPassFilter
                        {
                            Frequency = frequency
                        };
                    case "highpass":
                        return new FirstOrderHighPassFilter
                        {
                            Frequency = frequency,
                        };
                }

                throw new JsonException($"Unsupported first order type {type}");
            }

            private static IFilter BuildNOrderFilter(string type, int frequency, int order)
            {
                switch (type)
                {
                    case "lowpass":
                        return new BiQuadNOrderLowPassFilter
                        {
                            Frequency = frequency,
                            Order = order
                        };
                    case "highpass":
                        return new BiQuadNOrderHighPassFilter
                        {
                            Frequency = frequency,
                            Order = order
                        };
                }

                throw new JsonException($"Unsupported n-order type {type}");
            }

            private static IFilter BuildBiQuadFilter(string type, int frequency, float q, float? gain)
            {
                switch (type)
                {
                    case "lowpass":
                        return new BiQuadLowPassFilter
                        {
                            Frequency = frequency,
                            Q = q
                        };
                    case "highpass":
                        return new BiQuadHighPassFilter
                        {
                            Frequency = frequency,
                            Q = q
                        };
                    case "peak":
                        if (!gain.HasValue)
                        {
                            throw new JsonException("peak must have a gain property set.");
                        }

                        return new BiQuadPeakingEQFilter
                        {
                            Frequency = frequency,
                            Q = q,
                            Gain = gain.Value
                        };
                }

                throw new JsonException($"Unsupported biquad type {type}");
            }
        }
    }
}
