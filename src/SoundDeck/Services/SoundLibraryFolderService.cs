namespace SoundDeck.Services;

public static class SoundLibraryFolderService
{
    public static string GetOrCreatePath()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var path = Path.Combine(documents, "SoundDeck", "Звуки");
        Directory.CreateDirectory(path);
        return path;
    }
}
