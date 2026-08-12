using SoundDeck.Infrastructure;

namespace SoundDeck.Models;

public sealed class SoundCategory : ObservableObject
{
    private string _name = string.Empty;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get => _name; set => SetProperty(ref _name, value); }
}
