using System;
using System.Numerics.Tensors;

namespace SRS.Audio.Mixing;

/// <summary>Between a voice as it is and with an effect.</summary>
internal static class WetDryBlend
{
    public static void Blend(ReadOnlySpan<float> dry, ReadOnlySpan<float> wet, float mix, Span<float> destination)
    {
        if (dry.Length != wet.Length || dry.Length != destination.Length)
            throw new ArgumentException("Dry, wet, and destination buffers must have the same length.");

        if (!float.IsFinite(mix) || mix <= 0f)
        {
            dry.CopyTo(destination);
            return;
        }

        if (mix >= 1f)
        {
            wet.CopyTo(destination);
            return;
        }

        TensorPrimitives.Subtract(wet, dry, destination);
        TensorPrimitives.FusedMultiplyAdd(destination, mix, dry, destination);
    }
}
