namespace SoundDeck.Models;

public sealed class LibraryData
{
    public List<SoundCategory> Categories { get; set; } = [];
    public List<SoundItem> Sounds { get; set; } = [];
    public AppSettings Settings { get; set; } = new();
}
