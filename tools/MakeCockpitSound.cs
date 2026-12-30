#:project ../Common/Common.csproj
#:property PublishAot=false
// Makes a cockpit sound model (.json) next to each recording (.wav). See DCS-SR-Client/AudioEffects/Ambient/HOWTO.md
//
//   dotnet run tools/MakeCockpitSound.cs -- fa18.wav f16.wav
//   dotnet run tools/MakeCockpitSound.cs -- uh1.wav@11       a helicopter: 11 blades pass in a second

using System.Globalization;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using NAudio.Wave;

if (args.Length == 0)
{
    Console.WriteLine("Usage: dotnet run tools/MakeCockpitSound.cs -- <recording.wav>[@<rotor blades per second>] ...");
    return 1;
}

foreach (var arg in args)
{
    var parts = arg.Split('@');
    var blades = parts.Length > 1 ? float.Parse(parts[1], CultureInfo.InvariantCulture) : 0f;

    using var reader = new WaveFileReader(parts[0]);
    if (reader.WaveFormat is not { SampleRate: 48000, Channels: 1, BitsPerSample: 16 })
    {
        Console.WriteLine($"{parts[0]} must be 48 kHz, 16 bit, mono");
        return 1;
    }

    var samples = new float[reader.SampleCount];
    reader.ToSampleProvider().Read(samples);
    var model = CockpitSoundAnalyser.Analyse(samples, reader.WaveFormat.SampleRate, blades);
    var folder = Path.GetDirectoryName(Path.GetFullPath(parts[0]))!;
    var name = Path.GetFileNameWithoutExtension(parts[0]).ToLowerInvariant();
    File.WriteAllText(Path.Combine(folder, $"{name}.json"), model.ToJson());

    var rotor = model.Rotor == null ? "" : $", {model.Rotor.BladesPerSecond} blades per second";
    Console.WriteLine($"{name}: {model.Tones.Length} tones{rotor}");
}

return 0;
