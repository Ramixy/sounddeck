using System.Collections.ObjectModel;
using SoundDeck.Infrastructure;

namespace SoundDeck.Models;

public sealed class CategoryNode : ObservableObject
{
    private string _name = string.Empty;
    private int _count;

    public Guid? CategoryId { get; init; }
    public string Name { get => _name; set => SetProperty(ref _name, value); }
    public int Count { get => _count; set => SetProperty(ref _count, value); }
    public ObservableCollection<CategoryNode> Children { get; } = [];
}
