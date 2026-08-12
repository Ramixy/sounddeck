using System.Text.Json.Serialization;
using SoundDeck.Infrastructure;

namespace SoundDeck.Models;

public sealed class SoundItem : ObservableObject
{
    private string _name = string.Empty;
    private string _filePath = string.Empty;
    private TimeSpan _duration;
    private Guid _categoryId;
    private string _hotkey = string.Empty;
    private bool _isGlobalHotkey = true;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get => _name; set => SetProperty(ref _name, value); }
    public string FilePath
    {
        get => _filePath;
        set
        {
            if (!SetProperty(ref _filePath, value))
                return;
            OnPropertyChanged(nameof(FormatText));
            OnPropertyChanged(nameof(FolderText));
            OnPropertyChanged(nameof(FileExists));
        }
    }
    public TimeSpan Duration { get => _duration; set { if (SetProperty(ref _duration, value)) OnPropertyChanged(nameof(DurationText)); } }
    public Guid CategoryId { get => _categoryId; set => SetProperty(ref _categoryId, value); }
    public string Hotkey { get => _hotkey; set => SetProperty(ref _hotkey, value); }
    public bool IsGlobalHotkey { get => _isGlobalHotkey; set => SetProperty(ref _isGlobalHotkey, value); }

    [JsonIgnore]
    public string DurationText => Duration.TotalSeconds < 1
        ? $"{Math.Max(0.1, Math.Round(Duration.TotalSeconds, 1)):0.0} с"
        : Duration.TotalHours >= 1
            ? Duration.ToString(@"h\:mm\:ss")
            : Duration.ToString(@"m\:ss");

    [JsonIgnore]
    public bool FileExists => File.Exists(FilePath);

    [JsonIgnore]
    public string FormatText
    {
        get
        {
            var extension = Path.GetExtension(FilePath).TrimStart('.').ToUpperInvariant();
            return string.IsNullOrWhiteSpace(extension) ? "АУДИО" : extension;
        }
    }

    [JsonIgnore]
    public string FolderText => FileExists
        ? Path.GetDirectoryName(FilePath) ?? string.Empty
        : "Файл не найден";
}
