using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.Effects;
using NAudio.Utils;
using NAudio.Wave;
using NLog;
using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    /// <summary>
    /// Renders an ambient cockpit loop relative to a supplied voice reference level.
    /// </summary>
    public sealed class AmbientProvider : IDisposable
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly ConcurrentDictionary<(StationModel Station, string Track), Lazy<Task<float>>>
            ProcessedAmbientRmsTasks = new();

        // Typical decoded voice RMS (-22 dBFS). Used only while the sender has not
        // produced a measurable voice level, so open-mic ambient is still audible.
        internal static readonly float DefaultVoiceReferenceRms =
            (float)Decibels.DecibelsToLinear(-22d);
        // The voice tracker attacks quickly (20 ms) to follow syllables. Ambient gain
        // follows a slower reference so it tracks phrase loudness without pumping.
        private static readonly TimeSpan ReferenceAttack = TimeSpan.FromSeconds(0.25);
        private static readonly TimeSpan ReferenceRelease = TimeSpan.FromSeconds(1.0);
        // Wait for the voice tracker's first envelope to settle before accepting
        // its measured level as the ambient reference.
        private static readonly TimeSpan InitialReferenceSettle = TimeSpan.FromMilliseconds(100);
        // Smoothly duck from the open-mic fallback level once the first measured
        // voice level replaces it.
        private static readonly TimeSpan InitialReferenceDuck = TimeSpan.FromSeconds(0.05);

        private readonly WaveFormat _waveFormat;
        private readonly double _normalizedAmbientOffset;
        private readonly GainEffect _gain = new();
        private readonly ProfileSettingsStore _profileStore;
        private CachedEffectProvider _cachedEffectProvider;
        private StationModel _station;
        private IAudioEffect _ambientPreMic;
        private string _currentType;
        private float _effectGainDb = 0f;
        private float _smoothedVoiceReferenceRms = DefaultVoiceReferenceRms;
        private float _processedAmbientRmsLinear;
        private Task<float> _processedAmbientRmsTask;
        private float _lastLinearGain;
        private float _duckStartGain;
        private float _duckBlend;
        private TimeSpan _pendingVoiceReferenceElapsed;
        private float _pendingVoiceReferenceRms;
        private bool _hasPendingVoiceReference;
        private bool _hasMeasuredVoiceReference;
        private bool _hasRenderedGain;
        private bool _gainPrimed;
        private bool _disposed;

        public AmbientProvider(WaveFormat waveFormat, double normalizedAmbientOffset)
        {
            if (!double.IsFinite(normalizedAmbientOffset) ||
                normalizedAmbientOffset < 0d ||
                normalizedAmbientOffset >= 1d)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(normalizedAmbientOffset),
                    normalizedAmbientOffset,
                    "Ambient offset must be normalized to the range [0, 1).");
            }

            _waveFormat = waveFormat;
            _normalizedAmbientOffset = normalizedAmbientOffset;
            _gain.Configure(waveFormat);

            _profileStore = GlobalSettingsStore.Instance.ProfileSettingsStore;
            _profileStore.OnSettingChanged += OnProfileSettingChanged;
            OnProfileSettingChanged(_profileStore, new(
                ProfileSettingsKeys.AmbientCockpitNoiseEffectGainDb,
                _profileStore.GetClientSettingFloat(ProfileSettingsKeys.AmbientCockpitNoiseEffectGainDb)));
        }

        public WaveFormat WaveFormat => _waveFormat;

        /// <summary>
        /// Starts measuring the station's processed ambient loop on a background thread,
        /// or returns the already running/completed measurement for the same station and track.
        /// </summary>
        public Task<float> PrepareAsync(StationModel station)
        {
            if (station == null || string.IsNullOrEmpty(station.AmbientTrack))
                return Task.FromResult(0f);

            return GetProcessedAmbientRmsTask(station, station.AmbientTrack);
        }

        /// <summary>
        /// Fills <paramref name="destination"/> with the station's ambient loop scaled
        /// relative to <paramref name="voiceReferenceRms"/>. The loop is advanced even
        /// when muted.
        /// </summary>
        public void Render(StationModel station, Ambient ambient, float voiceReferenceRms, Span<float> destination)
        {
            if (destination.IsEmpty)
                return;

            destination.Clear();

            var stationChanged = !ReferenceEquals(_station, station);
            if (stationChanged)
            {
                _station = station;
                _ambientPreMic = station?.CreateAmbientPreMicEffect();
                if (!_hasMeasuredVoiceReference)
                {
                    _hasPendingVoiceReference = false;
                    _pendingVoiceReferenceElapsed = TimeSpan.Zero;
                    _pendingVoiceReferenceRms = 0f;
                }
            }

            var desiredType = station?.AmbientTrack;
            var trackChanged = desiredType != _currentType;
            if (stationChanged || trackChanged)
            {
                if (trackChanged)
                {
                    _currentType = desiredType;
                    _cachedEffectProvider = null;
                }

                if (string.IsNullOrEmpty(desiredType))
                {
                    _cachedEffectProvider = null;
                    _processedAmbientRmsLinear = 0f;
                    _processedAmbientRmsTask = null;
                    return;
                }

                _processedAmbientRmsLinear = 0f;
                _processedAmbientRmsTask = GetProcessedAmbientRmsTask(_station, desiredType);
            }

            if (_processedAmbientRmsTask != null)
            {
                if (!_processedAmbientRmsTask.IsCompleted)
                    return;

                _processedAmbientRmsLinear = _processedAmbientRmsTask.IsCompletedSuccessfully
                    ? _processedAmbientRmsTask.Result
                    : 0f;
                _processedAmbientRmsTask = null;
            }

            if (_cachedEffectProvider == null)
                LoadAmbient(desiredType);

            var currentProvider = _cachedEffectProvider;
            if (currentProvider == null || !currentProvider.Active)
            {
                _processedAmbientRmsLinear = 0f;
                return;
            }

            var frameDuration = Constants.SamplesToTimeSpan(destination.Length, _waveFormat.SampleRate);
            if (voiceReferenceRms > 0f && float.IsFinite(voiceReferenceRms))
            {
                if (!_hasMeasuredVoiceReference)
                {
                    if (!_hasPendingVoiceReference)
                    {
                        _hasPendingVoiceReference = true;
                        _pendingVoiceReferenceElapsed = TimeSpan.Zero;
                        _pendingVoiceReferenceRms = voiceReferenceRms;
                    }
                    else
                    {
                        _pendingVoiceReferenceRms = Math.Max(_pendingVoiceReferenceRms, voiceReferenceRms);
                    }

                    _pendingVoiceReferenceElapsed += frameDuration;
                    if (_pendingVoiceReferenceElapsed >= InitialReferenceSettle)
                    {
                        _hasPendingVoiceReference = false;
                        _hasMeasuredVoiceReference = true;
                        if (_hasRenderedGain && _lastLinearGain > 0f)
                        {
                            _duckStartGain = _lastLinearGain;
                            _duckBlend = 1f;
                        }

                        _smoothedVoiceReferenceRms = _pendingVoiceReferenceRms;
                    }
                }
                else
                {
                    var timeConstant = voiceReferenceRms > _smoothedVoiceReferenceRms
                        ? ReferenceAttack
                        : ReferenceRelease;
                    var coefficient = 1d - Math.Exp(-frameDuration / timeConstant);
                    _smoothedVoiceReferenceRms += (float)((voiceReferenceRms - _smoothedVoiceReferenceRms) * coefficient);
                }
            }

            var linearGain = 0f;
            if (_smoothedVoiceReferenceRms > 0f &&
                _processedAmbientRmsLinear > 1e-9f &&
                ambient != null &&
                ambient.TryGetTargetGainDb(
                    _station?.AmbientReferenceDb ?? StationModel.DefaultAmbientReferenceDb,
                    _effectGainDb,
                    out var targetGainDb))
            {
                // Normalize after ambientPreMic so station filtering does not change the
                // calibrated speech-to-ambient ratio.
                var targetAmbientRms = _smoothedVoiceReferenceRms *
                    Decibels.DecibelsToLinear(targetGainDb);
                linearGain = (float)(targetAmbientRms / _processedAmbientRmsLinear);
            }

            var renderedGain = linearGain;
            if (_duckBlend > 0f)
            {
                var coefficient = 1d - Math.Exp(-frameDuration / InitialReferenceDuck);
                _duckBlend += (float)(-_duckBlend * coefficient);
                if (_duckBlend < 0.005f)
                    _duckBlend = 0f;

                renderedGain += (_duckStartGain - renderedGain) * _duckBlend;
            }

            _lastLinearGain = linearGain;
            _hasRenderedGain = true;
            _gain.LinearGain = renderedGain;

            if (!_gainPrimed)
            {
                // GainEffect starts from unity and smooths parameter changes. Let it settle
                // on the first target over silence before the first audible frame.
                var warmupSamples = Math.Max(1, _waveFormat.SampleRate / 10);
                while (warmupSamples > 0)
                {
                    var count = Math.Min(warmupSamples, destination.Length);
                    _gain.Process(destination.Slice(0, count));
                    warmupSamples -= count;
                }

                _gainPrimed = true;
            }

            var read = currentProvider.Read(destination);
            _ambientPreMic?.Process(destination.Slice(0, read));
            _gain.Process(destination.Slice(0, read));
        }

        private static Task<float> GetProcessedAmbientRmsTask(StationModel station, string track)
        {
            return ProcessedAmbientRmsTasks.GetOrAdd(
                (station, track),
                key => new Lazy<Task<float>>(
                    () => Task.Run(() => MeasureProcessedAmbientRms(key.Station, key.Track)),
                    LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        }

        private static float MeasureProcessedAmbientRms(StationModel station, string track)
        {
            try
            {
                var effect = CachedAudioEffectProvider.Instance.GetAmbientEffect(track);
                var source = effect?.AudioEffectFloat;
                if (source == null || source.Length == 0)
                    return 0f;

                // Measure one steady-state loop pass through a separate pre-mic instance so
                // live playback state is untouched.
                using var scratch = new PooledArray<float>(source.Length);
                var measureEffect = station.CreateAmbientPreMicEffect();
                source.AsSpan().CopyTo(scratch.Span);
                measureEffect.Process(scratch.Span);
                source.AsSpan().CopyTo(scratch.Span);
                measureEffect.Process(scratch.Span);

                var rmsDb = VolumeConversionHelper.CalculateRMS(scratch.Span);
                return rmsDb <= -96.5
                    ? 0f
                    : (float)Decibels.DecibelsToLinear(rmsDb);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Unable to measure ambient \"{track}\"");
                return 0f;
            }
        }

        private void LoadAmbient(string desiredType)
        {
            if (!string.IsNullOrEmpty(desiredType))
            {
                _cachedEffectProvider = new()
                {
                    Effect = CachedAudioEffectProvider.Instance.GetAmbientEffect(desiredType)
                };
            }
            else
            {
                _cachedEffectProvider = null;
            }

            var trackLength = _cachedEffectProvider?.Effect?.AudioEffectFloat?.Length ?? 0;
            if (trackLength > 0)
                _cachedEffectProvider.Seek((int)(_normalizedAmbientOffset * trackLength));

            _currentType = desiredType;
        }

        private void OnProfileSettingChanged(object profileStore, ProfileSettingsStore.SettingChangedEventArgs e)
        {
            switch (e.Key)
            {
                case ProfileSettingsKeys.AmbientCockpitNoiseEffectGainDb:
                    _effectGainDb = Math.Clamp((float)e.Value, Ambient.MinUserGainDb, Ambient.MaxUserGainDb);
                    break;
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _profileStore.OnSettingChanged -= OnProfileSettingChanged;
            _disposed = true;
        }
    }
}
