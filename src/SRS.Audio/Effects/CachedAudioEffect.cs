using System;
using System.IO;
using NAudio.Wave;
using NLog;
using SRS.Protocol;

namespace SRS.Audio.Effects;

public class CachedAudioEffect
{
    public enum AudioEffectTypes
    {
        RADIO_TRANS_START = 0,
        RADIO_TRANS_END = 1,
        KY_58_TX = 2,
        KY_58_RX = 3,
        NATO_TONE = 4,
        MIDS_TX = 5,
        MIDS_TX_END = 6,
        HAVEQUICK_TONE = 7,
        INTERCOM_TRANS_START = 12,
        INTERCOM_TRANS_END = 13,
        AMBIENT_COCKPIT = 15
    }

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly WaveFormat RequiredFormat = new(Constants.OUTPUT_SAMPLE_RATE, 16, 1);
    private readonly AudioEffectLibrary.EffectLoader _loaderDelegate;

    public CachedAudioEffect(AudioEffectTypes audioEffect,
        AudioEffectLibrary.EffectLoader cachedEffectsLoaderDelegate) : this(audioEffect,
        audioEffect + ".wav",
        AppDomain.CurrentDomain.BaseDirectory +
        $"{Path.DirectorySeparatorChar}AudioEffects{Path.DirectorySeparatorChar}" + audioEffect + ".wav",
        cachedEffectsLoaderDelegate)
    {
    }
    
    public double RMS { get; }

    public CachedAudioEffect(AudioEffectTypes audioEffect, string fileName, string path,
        AudioEffectLibrary.EffectLoader cachedEffectsLoaderDelegate)
    {
        _loaderDelegate = cachedEffectsLoaderDelegate;
        FileName = fileName;
        AudioEffectType = audioEffect;

        var file = path;

        AudioEffectFloat = null;

        try
        {
            if (_loaderDelegate != null)
            {
                using (var str = _loaderDelegate(fileName))
                {
                    //TODO check this isnt leaking memory - it should close the stream
                    using (var reader = new WaveFileReader(str))
                    {
                        //    Assert.AreEqual(16, reader.WaveFormat.BitsPerSample, "Only works with 16 bit audio");
                        if (reader.WaveFormat.BitsPerSample == RequiredFormat.BitsPerSample &&
                            reader.WaveFormat.SampleRate == RequiredFormat.SampleRate &&
                            reader.WaveFormat.Channels == 1)
                        {
                            var tmpBytes = new byte[reader.Length];
                            var read = reader.Read(tmpBytes, 0, tmpBytes.Length);
                            Logger.Info(
                                $"Read Effect {audioEffect} from Stream Successfully - Format {reader.WaveFormat}");

                            //convert to short  - 16 - then to float 32
                            var tmpShort = PCM16.ByteArrayToShortArray(tmpBytes);

                            //now to float
                            AudioEffectFloat = PCM16.ShortPCM16ArrayToFloat32Array(tmpShort);

                            RMS = Decibels.CalculateRMS(AudioEffectFloat, 0, AudioEffectFloat.Length);

                            Loaded = true;
                        }
                        else
                        {
                            Logger.Info(
                                $"Unable to read Effect {audioEffect} from Stream Successfully - {reader.WaveFormat} is not {RequiredFormat} !");
                        }
                    }
                }
            }
            else
            {
                if (File.Exists(file))
                    using (var reader = new WaveFileReader(file))
                    {
                        //    Assert.AreEqual(16, reader.WaveFormat.BitsPerSample, "Only works with 16 bit audio");
                        if (reader.WaveFormat.BitsPerSample == RequiredFormat.BitsPerSample &&
                            reader.WaveFormat.SampleRate == RequiredFormat.SampleRate &&
                            reader.WaveFormat.Channels == 1)
                        {
                            var tmpBytes = new byte[reader.Length];
                            var read = reader.Read(tmpBytes, 0, tmpBytes.Length);
                            Logger.Info(
                                $"Read Effect {audioEffect} from {file} Successfully - Format {reader.WaveFormat}");

                            //convert to short  - 16 - then to float 32
                            var tmpShort = PCM16.ByteArrayToShortArray(tmpBytes);

                            //now to float
                            AudioEffectFloat = PCM16.ShortPCM16ArrayToFloat32Array(tmpShort);
                            
                            RMS = Decibels.CalculateRMS(AudioEffectFloat, 0, AudioEffectFloat.Length);

                            Loaded = true;
                        }
                        else
                        {
                            Logger.Info(
                                $"Unable to read Effect {audioEffect} from {file} Successfully - {reader.WaveFormat} is not {RequiredFormat} !");
                        }
                    }
                else
                    Logger.Info(
                        $"Unable to find file for effect {audioEffect} in AudioEffects{Path.DirectorySeparatorChar}{FileName} ");
            }
        }
        catch (Exception ex)
        {
            Logger.Error(
                $"Unable to find file for effect {audioEffect} in AudioEffects{Path.DirectorySeparatorChar}{FileName} ",
                ex);
        }

        if (AudioEffectFloat is not { Length: 0 }) return;

        // playing it again and again would never end
        Logger.Info($"{FileName} has no sound in it, so effect {audioEffect} is off");
        AudioEffectFloat = null;
        RMS = 0;
        Loaded = false;
    }

    /** Needed for list view ***/
    public string Text => FileName;

    /** Needed for list view ***/
    public object Value => this;

    public string FileName { get; }

    public bool Loaded { get; }

    public AudioEffectTypes AudioEffectType { get; }

    public float[] AudioEffectFloat { get; set; }

    /** Needed for list view ***/
    public override string ToString()
    {
        return Text;
    }
}