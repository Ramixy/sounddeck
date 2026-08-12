using System.Text.Json;
using SoundDeck.Models;

namespace SoundDeck.Services;

public sealed class JsonLibraryStore
{
    private readonly string _filePath;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public JsonLibraryStore(string? dataDirectory = null)
    {
        dataDirectory ??= Environment.GetEnvironmentVariable("SOUNDDECK_DATA_DIR");
        dataDirectory ??= Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SoundDeck");
        _filePath = Path.Combine(dataDirectory, "library.json");
    }

    public async Task<LibraryData> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_filePath))
            return CreateDefault();

        try
        {
            await using var stream = File.OpenRead(_filePath);
            return await JsonSerializer.DeserializeAsync<LibraryData>(stream, _jsonOptions, cancellationToken)
                   ?? CreateDefault();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            AppLogger.Error("Не удалось прочитать библиотеку", ex);
            return CreateDefault();
        }
    }

    public async Task SaveAsync(LibraryData data, CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(_filePath)!;
        Directory.CreateDirectory(directory);

        var temporaryPath = _filePath + ".tmp";
        await using (var stream = File.Create(temporaryPath))
            await JsonSerializer.SerializeAsync(stream, data, _jsonOptions, cancellationToken);

        File.Move(temporaryPath, _filePath, true);
    }

    private static LibraryData CreateDefault()
    {
        var category = new SoundCategory { Name = "Мои звуки" };
        return new LibraryData { Categories = [category] };
    }
}
