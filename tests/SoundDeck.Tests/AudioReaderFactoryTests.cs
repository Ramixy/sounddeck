using SoundDeck.Services;
using Xunit;

namespace SoundDeck.Tests;

public sealed class AudioReaderFactoryTests
{
    [Fact]
    public void GeneratedTestTone_CanBeDecoded()
    {
        var path = TestToneService.GetOrCreatePath();
        Assert.True(File.Exists(path));
        Assert.InRange(AudioReaderFactory.ReadDuration(path).TotalMilliseconds, 390, 450);
    }
}
