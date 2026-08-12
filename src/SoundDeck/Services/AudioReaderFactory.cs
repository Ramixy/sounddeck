using NAudio.Vorbis;
using NAudio.Wave;

namespace SoundDeck.Services;

public static class AudioReaderFactory
{
    private static readonly HashSet<string> SupportedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".mp3", ".wav", ".ogg", ".flac", ".m4a" };

    public static bool IsSupported(string path) => SupportedExtensions.Contains(Path.GetExtension(path));

    public static WaveStream Create(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException("Аудиофайл не найден.", path);

        if (!IsSupported(path))
            throw new NotSupportedException($"Формат {Path.GetExtension(path)} не поддерживается.");

        return Path.GetExtension(path).Equals(".ogg", StringComparison.OrdinalIgnoreCase)
            ? new VorbisWaveReader(path)
            : new MediaFoundationReader(path);
    }

    public static TimeSpan ReadDuration(string path)
    {
        using var reader = Create(path);
        return reader.TotalTime;
    }
}
