using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace SoundDeck.Services;

public static class TestToneService
{
    public static string GetOrCreatePath()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SoundDeck",
            "Cache");
        var path = Path.Combine(directory, "output-test.wav");
        if (File.Exists(path))
            return path;

        Directory.CreateDirectory(directory);
        var signal = new SignalGenerator(48_000, 2)
        {
            Frequency = 660,
            Gain = 0.16,
            Type = SignalGeneratorType.Sin
        };
        var finiteSignal = new OffsetSampleProvider(signal)
        {
            Take = TimeSpan.FromMilliseconds(420)
        };
        WaveFileWriter.CreateWaveFile16(path, finiteSignal);
        return path;
    }
}
