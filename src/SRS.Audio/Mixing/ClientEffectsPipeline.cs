using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Numerics.Tensors;
using NAudio.Effects;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NLog;
using SRS.Audio.Dsp;
using SRS.Audio.Effects;
using SRS.Audio.Noise;
using SRS.Audio.RadioModels;
using SRS.Audio.Receiving;
using SRS.Protocol;
using SRS.Protocol.Player;

namespace SRS.Audio.Mixing;

/// <summary>What the player's own radio does with everything it receives at the same time: interference, noise, volume, effects.</summary>
internal sealed class ClientEffectsPipeline
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private readonly IClientAudioContext _context;

    private readonly DcBlockerEffect _amDcBlocker = new()
    {
        CutoffFrequency = 10f, // Low enough to preserve slow beat tones.
    };

    private readonly GainEffect _gainEffect = new();

    private readonly AudioLevelTracker _voiceLevel = new(
        Constants.OUTPUT_SAMPLE_RATE,
        useVoiceActivity: false,
        rmsWindowMs: 50f,
        attackMs: 20f,
        releaseMs: 5000f,
        minLevelDb: -60f);

    private double _lastReceivedPowerDbm = Constants.DEFAULT_RECEIVED_POWER_DBM;

    public ClientEffectsPipeline(IClientAudioContext context)
    {
        _context = context;
        _amDcBlocker.Configure(AudioTime.OutputFormat);
        // the carrier is a constant 1: from 0 that is a click at full volume, so settle on it first
        var carrier = new float[AudioTime.OutputFormat.SampleRate / 4];
        Array.Fill(carrier, 1f);
        _amDcBlocker.Process(carrier);
        _gainEffect.Configure(AudioTime.OutputFormat);
    }

    private IDictionary<string, RxRadioModel> RxRadioModels { get; } = new Dictionary<string, RxRadioModel>();

    private RxRadioModel ResolveEffectModel(string modelName, bool isIntercomLike, bool perRadioModel)
    {
        var key = isIntercomLike ? RadioModelFactory.Intercom
            : perRadioModel ? RadioModelFactory.NormalizeName(modelName)
            : string.Empty;
        if (!RxRadioModels.TryGetValue(key, out var radioModel))
        {
            radioModel = key == RadioModelFactory.Intercom
                ? _context.Sounds.Models.LoadRxOrDefaultIntercom(key)
                : _context.Sounds.Models.LoadRxOrDefaultRadio(key);
            RxRadioModels.Add(key, radioModel);
        }

        return radioModel;
    }

    public int ProcessSegments(Span<float> audioOut, IReadOnlyList<TransmissionFrame> segments, ReadOnlySpan<float> ambientNoise, ReadOnlySpan<float> selfNoise, string modelName = null)
    {
        // one snapshot for the whole buffer
        var settings = _context.Effects;
        var ratio = Math.Clamp(settings.EffectsRatio, 0f, 1f);

        using var drySourceBuffer = new PooledArray<float>(audioOut.Length);
        var drySpan = drySourceBuffer.Span;
        drySpan.Clear();

        List<TransmissionFrame> amSignals = new(segments.Count);
        TransmissionFrame capturedFMSegment = null;
        foreach (var segment in segments)
        {
            var straightMix = true;
            if (settings.RealisticRadioRxInterference && !segment.Receiver.NoAudioEffects)
            {
                switch (segment.Receiver.Modulation)
                {
                    case Modulation.FM:
                        if (capturedFMSegment == null || capturedFMSegment.Receiver.ReceivedPowerDbm < segment.Receiver.ReceivedPowerDbm)
                        {
                            capturedFMSegment = segment;
                        }
                        straightMix = false;
                        break;
                    case Modulation.AM:
                        amSignals.Add(segment);
                        straightMix = false;
                        break;
                }
            }

            if (straightMix)
            {
                // Everything else, just mix.
                // Accumulate in destination buffer.
                Mix(drySpan, segment.Audio.Span);
            }
        }

        ProcessAMSignals(drySpan, amSignals);

        if (capturedFMSegment != null)
        {
            // Use the last one (highest power).
            Mix(drySpan, capturedFMSegment.Audio.Span);
        }

        // Resolve the receiver specification from the actual radio model,
        // independent of whether per-radio effects are enabled.
        var isIntercomLike = segments.Count > 0 && segments[0].Receiver.Modulation.IsIntercomLike();
        var rxSpec = _context.Sounds.Models.GetRxSpec(isIntercomLike ? RadioModelFactory.Intercom : modelName);
        var radioModel = ResolveEffectModel(modelName, isIntercomLike, settings.PerRadioModelEffects);

        // Increase noise volume based on SNR.
        var refPowerDbm = segments
            .Select(s => s.Receiver.ReceivedPowerDbm)
            .Where(p => double.IsFinite(p))
            .DefaultIfEmpty(double.NaN)
            .Max();

        if (double.IsFinite(refPowerDbm)) _lastReceivedPowerDbm = refPowerDbm;

        // the server can ask for no effects on its lobby frequencies: that is the voice as it is
        var withoutEffects = segments.Count > 0 && segments.All(s => s.Receiver.NoAudioEffects);

        if (segments.Count > 0 && !withoutEffects) _voiceLevel.Process(drySpan);

        var voiceReferenceRmsDb = _voiceLevel.HasLevel
            ? _voiceLevel.RmsDb
            : Math.Clamp(_context.Voices.IncomingAudioAGCTarget, -60, 0);

        var longestNoiseLength = Math.Max(ambientNoise.Length, selfNoise.Length);
        if (longestNoiseLength > 0 && !withoutEffects)
        {
            var noiseBaseGainDb = (double)settings.NoiseGainDb + voiceReferenceRmsDb;

            using var noiseBuffer = new PooledArray<float>(longestNoiseLength);

            if (ambientNoise.Length > 0)
            {
                var kTbDbm = ReceiverNoise.ThermalPowerDbm;

                var ambientGainDb = noiseBaseGainDb + kTbDbm - _lastReceivedPowerDbm;
                var ambientLinearGain = (float)Decibels.DecibelsToLinear(ambientGainDb);

                var adjustedAmbientNoise = noiseBuffer.Span.Slice(0, ambientNoise.Length);
                TensorPrimitives.Multiply(ambientNoise, ambientLinearGain, adjustedAmbientNoise);
                Mix(drySpan, adjustedAmbientNoise);
            }

            if (selfNoise.Length > 0)
            {
                var selfNoiseGainDb = noiseBaseGainDb + rxSpec.NoiseFloorDbm - _lastReceivedPowerDbm;
                var adjustedSelfNoise = noiseBuffer.Span.Slice(0, selfNoise.Length);
                var selfLinearGain = (float)Decibels.DecibelsToLinear(selfNoiseGainDb);
                TensorPrimitives.Multiply(selfNoise, selfLinearGain, adjustedSelfNoise);
                Mix(drySpan, adjustedSelfNoise);
            }
        }

        radioModel.Effect.Bypass = ratio == 0 || withoutEffects;
        radioModel.Effect.Mix = ratio;

        if (segments.Count > 0)
        {
            _gainEffect.LinearGain = segments[0].Receiver.Volume;
        }

        _gainEffect.Process(drySpan);

        // Apply the effect pre-clipping.
        radioModel.Effect.Process(drySpan);

        // Wrap with ClippingProvider if needed
        ISampleProvider finalProvider = new TransmissionProvider(drySourceBuffer.Memory);
        if (settings.RadioEffectsClipping && ratio > 0f)
            finalProvider = new ClippingProvider(finalProvider, -1f, 1f);

        int samplesRead = 0;
        try
        {
            samplesRead = finalProvider.Read(audioOut);
        }
        catch (Exception e)
        {
            Logger.Error(e, "Failed to process segments: ");
            // Something borked - reset for the next packet(s).
            RxRadioModels.Clear();
        }

        return samplesRead;
    }

    internal void Mix(Span<float> target, ReadOnlySpan<float> source)
    {
        TensorPrimitives.Add(source, target.Slice(0, source.Length), target);
    }

    private int _oscillator = 0;

    private const double EmitterFrequencyErrorSigmaPpm = 1.0;
    private const double EmitterFrequencyTolerancePpm = 5.0;

    private static double EmitterFrequencyWithOffset(TransmissionFrame frame)
    {
        var nominalFrequency = frame.Receiver.Frequency;

        // Magic constant to ensure it uses a specific seed.
        const ulong emitterFrequencyErrorHashDomain = 0x517CC1B727220A95UL;

        // The carrier belongs to the radio that emitted this hop, not the original
        // creator of the audio, so a retransmission gets the retransmitter's error.
        var hash = frame.Guid.DeterministicHash(emitterFrequencyErrorHashDomain);

        // Box-Muller transform gives a center-weighted error population, bounded to
        // a realistic oscillator tolerance. Most transmitters are close to nominal,
        // with occasional units near the limits.
        var u1 = (((hash >> 32) & 0xFFFFFFFFUL) + 1) * (1.0 / (1UL << 32)); // (0, 1]
        var u2 = (hash & 0xFFFFFFFFUL) * (1.0 / (1UL << 32));                // [0, 1)
        var normal = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(Math.Tau * u2);
        var errorPpm = Math.Clamp(normal * EmitterFrequencyErrorSigmaPpm,
            -EmitterFrequencyTolerancePpm, EmitterFrequencyTolerancePpm);

        // Whole-Hz offsets keep the shared phase oscillator continuous across its
        // once-per-second wrap.
        var errorHz = Math.Round(nominalFrequency * errorPpm * 1e-6, MidpointRounding.AwayFromZero);
        return nominalFrequency + errorHz;
    }

    private static float EmitterModulationIndex(TransmissionFrame frame)
    {
        return 0.85f + 0.1f * ((BitConverter.ToUInt32(frame.Guid.ToByteArray(), 0) % 100) / 100f);
    }

    private static double RelativeAmplitude(double powerDbm, double referenceDbm)
    {
        if (!double.IsFinite(powerDbm) || !double.IsFinite(referenceDbm))
            return 1; // sentinel = distance model off, no weighting
        return Decibels.DecibelsToLinear(powerDbm - referenceDbm);
    }

    private void ProcessAMSignals(Span<float> target, List<TransmissionFrame> amSignals)
    {
        if (amSignals.Count == 0) return;

        // Highest power is reference.
        var reference = amSignals.MaxBy(frame => frame.Receiver.ReceivedPowerDbm);
        var referenceFrequency = EmitterFrequencyWithOffset(reference);
        var referenceReceivedPowerDbm = reference.Receiver.ReceivedPowerDbm;

        // Run IQ computation.
        using var envelopeI = new PooledArray<float>(target.Length);
        using var envelopeQ = new PooledArray<float>(envelopeI.Length);

        // Those are accumulators, need to start empty.
        envelopeI.Span.Clear();
        envelopeQ.Span.Clear();

        var thisRunOffset = _oscillator;
        foreach (var signal in amSignals)
        {
            // Compute the frequency offset between ours and the incoming signal.
            // TODO: Should assume a PLL (Phase Lock Loop), where the carrier actually lines up to the *strongest* one.
            var beatFreq = EmitterFrequencyWithOffset(signal) - referenceFrequency;
            using var phaseAngle = BuildPhaseAngle(signal.Audio.Length, beatFreq, thisRunOffset);

            // We can fix how much/strong the carrier is compared to the main signal.
            // We should look for the strongest signal, then play off of that in amplitude.
            // This will lead to beat tones for similar power, but little to none if the difference is strong enough,
            // And leave more of the ring modulation aspect.
            const float carrierPower = 1f;

            // Inputs
            var signalSlice = signal.Audio.Span;

            var amplitude = (float)RelativeAmplitude(signal.Receiver.ReceivedPowerDbm, referenceReceivedPowerDbm);

            using var modIndexedSignal = new PooledArray<float>(signalSlice.Length);
            TensorPrimitives.Multiply(signalSlice, EmitterModulationIndex(signal), modIndexedSignal.Span);

            // No need to clear, they will be initialized by the first vectorized ops.
            using var signalISlice = new PooledArray<float>(modIndexedSignal.Length);
            using var signalQSlice = new PooledArray<float>(modIndexedSignal.Length);

            var phaseSlice = phaseAngle.Span[..signalSlice.Length];

            // Outputs
            var envelopeSliceI = envelopeI.Span[..signalSlice.Length];
            var envelopeSliceQ = envelopeQ.Span[..signalSlice.Length];

            // Even for the same signal, if the emitter transmits on frequencies that are near enough,
            // they will self jam themselves.
            if (true)
            {
                // signalI[n] = cos(theta[n])
                // signalQ[n] = sin(theta[n])
                // TODO: SinCosPi is currently _not_ vectorized. Update when it is!
                TensorPrimitives.Cos(phaseSlice, signalISlice.Span);
                TensorPrimitives.Sin(phaseSlice, signalQSlice.Span);

                // signalI[n] = (carrier + x[n]) * cos
                // signalQ[n] = (carrier + x[n]) * sin
                TensorPrimitives.AddMultiply(modIndexedSignal.Span, carrierPower, signalISlice.Span, signalISlice.Span);
                TensorPrimitives.AddMultiply(modIndexedSignal.Span, carrierPower, signalQSlice.Span, signalQSlice.Span);

                TensorPrimitives.Multiply(signalISlice.Span, amplitude, signalISlice.Span);
                TensorPrimitives.Multiply(signalQSlice.Span, amplitude, signalQSlice.Span);

                // Now we can accumulate to our envelope.
                // envelopeI[n] += signalI[n]
                // envelopeQ[n] += signalQ[n]
                TensorPrimitives.Add(envelopeSliceI, signalISlice.Span, envelopeSliceI);
                TensorPrimitives.Add(envelopeSliceQ, signalQSlice.Span, envelopeSliceQ);
            }
        }

        // Rollover every second essentially, where Fm/Fn has gone full circle.
        _oscillator = (_oscillator + target.Length) % Constants.OUTPUT_SAMPLE_RATE;

        using var demodulatedSamples = new PooledArray<float>(envelopeI.Length);
        demodulatedSamples.Span.Clear();

        // Now compute the length to get the resulting samples.
        // envelopeI[n] = envelopeI[n]^2
        TensorPrimitives.Multiply(envelopeI.Span, envelopeI.Span, envelopeI.Span);
        // envelopeQ[n] = envelopeQ[n]^2
        TensorPrimitives.Multiply(envelopeQ.Span, envelopeQ.Span, envelopeQ.Span);

        // samples[n] = envelopeQ[n] + envelopeI[n]
        TensorPrimitives.Add(envelopeI.Span, envelopeQ.Span, demodulatedSamples.Span);

        // samples[n] = sqrt(samples[n])
        TensorPrimitives.Sqrt(demodulatedSamples.Span, demodulatedSamples.Span);

        _amDcBlocker.Process(demodulatedSamples.Span);

        TensorPrimitives.Add(target, demodulatedSamples.Span, target);
    }

    private PooledArray<float> BuildPhaseAngle(int length, double beat, int offset)
    {
        var phaseAngle = new PooledArray<float>(length);

        // ]-2pi,2pi[ depending on the beat direction.
        var rotationSpeedRadPerSec = (Math.Tau * beat / Constants.OUTPUT_SAMPLE_RATE) % Math.Tau;
#if true
        // Fill the array with incrementing integers, starting at offset.
        var vectorSize = Vector<float>.Count;
        var remainder = phaseAngle.Length % vectorSize;
        var limit = phaseAngle.Length - remainder;

        // Prepare our increment vectors.
        var v_increment = Vector<float>.Indices + new Vector<float>(offset);
        var v_step = Vector<float>.One;
        var v_rotationScale = new Vector<float>((float)rotationSpeedRadPerSec);
        var v_tau = new Vector<float>((float)Math.Tau);

        for (var v = 0; v < limit; v += vectorSize)
        {
            // v_angles = (v * vstep + v_increment) * v_rotationScale
            var v_angles = Vector.FusedMultiplyAdd(Vector.Create((float)v), v_step, v_increment) * v_rotationScale;

            // bring-your-own modulus.
            v_angles = v_angles - Vector.Floor(v_angles / v_tau) * v_tau;
            Vector.StoreUnsafe(v_angles, ref phaseAngle.Span[v]);
        }

        // Process any remaining non-vectorizable element.
        for (var i = limit; i < phaseAngle.Length; i++)
        {
            phaseAngle.Span[i] = (float)(((offset + i) * rotationSpeedRadPerSec) % Math.Tau);

        }
#else
        // Non-vectored version for reference.

        // Phase continuity: start from the last known offset.
        var currentPhase = (rotationSpeedRadPerSec * offset) % Math.Tau;

        // Precompute theta for the run - 2*n/F_s.
        // This somewhat simulates Phase Locking (ish).
        for (var i = 0; i < phaseAngle.Length; ++i)
        {
            phaseAngle.Span[i] = (float)currentPhase;
            currentPhase = (currentPhase + rotationSpeedRadPerSec) % Math.Tau;
        }
#endif

        // TODO: Revisit whenever TensorPrimitives.SinCosPi gets vectorized.
        //TensorPrimitives.Multiply(phaseAngle.Span, (float)(Math.PI / SampleRate), phaseAngle.Span);
        return phaseAngle;
    }
}
