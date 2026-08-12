using SoundDeck.Models;
using SoundDeck.Services;
using Xunit;

namespace SoundDeck.Tests;

public sealed class JsonLibraryStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SoundDeck.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task LoadAsync_WhenFileDoesNotExist_CreatesDefaultCategory()
    {
        var store = new JsonLibraryStore(_directory);

        var data = await store.LoadAsync();

        Assert.Single(data.Categories);
        Assert.Equal("Мои звуки", data.Categories[0].Name);
        Assert.Empty(data.Sounds);
    }

    [Fact]
    public async Task SaveAndLoad_PreservesLibraryAndSettings()
    {
        var category = new SoundCategory { Name = "Мемы" };
        var sound = new SoundItem
        {
            Name = "Сигнал",
            FilePath = @"C:\Audio\signal.wav",
            Duration = TimeSpan.FromSeconds(7),
            CategoryId = category.Id,
            Hotkey = "Ctrl+Alt+K"
        };
        var expected = new LibraryData
        {
            Categories = [category],
            Sounds = [sound],
            Settings = new AppSettings
            {
                Volume = 0.42,
                IsDarkTheme = true,
                MicrophoneDeviceId = "microphone-id",
                VirtualMicrophoneOutputDeviceId = "cable-input-id",
                IsVirtualMicrophoneEnabled = true,
                MicrophoneVolume = 1.25,
                SoundboardBroadcastGain = 2.2
            }
        };
        var store = new JsonLibraryStore(_directory);

        await store.SaveAsync(expected);
        var actual = await store.LoadAsync();

        Assert.Equal("Мемы", actual.Categories.Single().Name);
        Assert.Equal("Сигнал", actual.Sounds.Single().Name);
        Assert.Equal(TimeSpan.FromSeconds(7), actual.Sounds.Single().Duration);
        Assert.Equal("Ctrl+Alt+K", actual.Sounds.Single().Hotkey);
        Assert.Equal(0.42, actual.Settings.Volume, 3);
        Assert.True(actual.Settings.IsDarkTheme);
        Assert.Equal("microphone-id", actual.Settings.MicrophoneDeviceId);
        Assert.Equal("cable-input-id", actual.Settings.VirtualMicrophoneOutputDeviceId);
        Assert.True(actual.Settings.IsVirtualMicrophoneEnabled);
        Assert.Equal(1.25, actual.Settings.MicrophoneVolume, 3);
        Assert.Equal(2.2, actual.Settings.SoundboardBroadcastGain, 3);
    }

    [Fact]
    public async Task LoadAsync_WhenJsonIsCorrupt_ReturnsUsableDefault()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(Path.Combine(_directory, "library.json"), "{ broken");
        var store = new JsonLibraryStore(_directory);

        var data = await store.LoadAsync();

        Assert.Single(data.Categories);
        Assert.Empty(data.Sounds);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, true);
    }
}
