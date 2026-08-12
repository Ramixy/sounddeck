using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SoundDeck.Services;

namespace SoundDeck.Dialogs;

public partial class AddSoundsDialog : Window
{
    private readonly Stack<string> _history = new();
    private List<FileEntry> _allEntries = [];
    private string _currentPath = string.Empty;

    public AddSoundsDialog()
    {
        InitializeComponent();
    }

    public ObservableCollection<FileEntry> Entries { get; } = [];
    public IReadOnlyList<string> SelectedFiles { get; private set; } = [];

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var start = SoundLibraryFolderService.GetOrCreatePath();
        await NavigateAsync(start, false);
    }

    private async Task NavigateAsync(string path, bool rememberCurrent)
    {
        try
        {
            var fullPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim()));
            if (!Directory.Exists(fullPath))
                throw new DirectoryNotFoundException("Папка не найдена.");

            if (rememberCurrent && !string.IsNullOrWhiteSpace(_currentPath))
                _history.Push(_currentPath);

            IsEnabled = false;
            var entries = await Task.Run(() => ReadDirectory(fullPath));
            _currentPath = fullPath;
            PathTextBox.Text = fullPath;
            _allEntries = entries;
            ApplyFilter();
            BackButton.IsEnabled = _history.Count > 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Не удалось открыть папку:\n{ex.Message}", "SoundDeck",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            IsEnabled = true;
        }
    }

    private static List<FileEntry> ReadDirectory(string path)
    {
        var result = new List<FileEntry>();
        foreach (var directory in Directory.EnumerateDirectories(path))
        {
            try
            {
                var info = new DirectoryInfo(directory);
                if ((info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                    result.Add(new FileEntry(info.FullName, info.Name, true, "Папка", string.Empty, "\uE8B7"));
            }
            catch
            {
                // Папка могла исчезнуть между перечислением и чтением атрибутов.
            }
        }

        foreach (var file in Directory.EnumerateFiles(path).Where(AudioReaderFactory.IsSupported))
        {
            try
            {
                var info = new FileInfo(file);
                result.Add(new FileEntry(
                    info.FullName,
                    Path.GetFileNameWithoutExtension(info.Name),
                    false,
                    $"{info.Extension.TrimStart('.').ToUpperInvariant()} аудио",
                    FormatSize(info.Length),
                    "\uE8D6"));
            }
            catch
            {
                // Файл мог исчезнуть во время обновления списка.
            }
        }

        return result
            .OrderByDescending(entry => entry.IsDirectory)
            .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private void ApplyFilter()
    {
        var query = SearchTextBox.Text.Trim();
        Entries.Clear();
        foreach (var entry in _allEntries.Where(entry =>
                     string.IsNullOrWhiteSpace(query) ||
                     entry.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)))
            Entries.Add(entry);
        EmptyState.Visibility = Entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_history.TryPop(out var path))
            await NavigateAsync(path, false);
    }

    private async void Up_Click(object sender, RoutedEventArgs e)
    {
        var parent = Directory.GetParent(_currentPath);
        if (parent is not null)
            await NavigateAsync(parent.FullName, true);
    }

    private async void PathTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            await NavigateAsync(PathTextBox.Text, true);
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded)
            ApplyFilter();
    }

    private async void FilesGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FilesGrid.SelectedItem is not FileEntry entry)
            return;
        if (entry.IsDirectory)
            await NavigateAsync(entry.FullPath, true);
        else
            AddSelectedFiles();
    }

    private void FilesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var count = FilesGrid.SelectedItems.Cast<FileEntry>().Count(entry => !entry.IsDirectory);
        AddButton.IsEnabled = count > 0;
        SelectionText.Text = count switch
        {
            0 => "Ничего не выбрано",
            1 => "Выбран 1 аудиофайл",
            _ => $"Выбрано аудиофайлов: {count}"
        };
    }

    private void Add_Click(object sender, RoutedEventArgs e) => AddSelectedFiles();

    private void AddSelectedFiles()
    {
        SelectedFiles = FilesGrid.SelectedItems
            .Cast<FileEntry>()
            .Where(entry => !entry.IsDirectory)
            .Select(entry => entry.FullPath)
            .ToArray();
        if (SelectedFiles.Count > 0)
            DialogResult = true;
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes} Б";
        if (bytes < 1024 * 1024)
            return $"{bytes / 1024d:0.#} КБ";
        if (bytes < 1024L * 1024 * 1024)
            return $"{bytes / 1024d / 1024d:0.#} МБ";
        return $"{bytes / 1024d / 1024d / 1024d:0.#} ГБ";
    }

    public sealed record FileEntry(
        string FullPath,
        string Name,
        bool IsDirectory,
        string TypeText,
        string SizeText,
        string Glyph);
}
