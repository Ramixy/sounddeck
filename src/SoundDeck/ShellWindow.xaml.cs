using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SoundDeck.Models;
using SoundDeck.Services;
using SoundDeck.ViewModels;

namespace SoundDeck;

public partial class ShellWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public ShellWindow()
    {
        InitializeComponent();
        try
        {
            SoundLibraryFolderService.GetOrCreatePath();
        }
        catch (Exception ex)
        {
            AppLogger.Error("Не удалось создать папку звуков", ex);
        }

        DataContext = _viewModel;
        PreviewKeyDown += OnPreviewKeyDown;
        _viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.IsDarkTheme))
                ApplyNativeTitleBarTheme(_viewModel.IsDarkTheme);
        };
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        await _viewModel.InitializeAsync(this);
        ApplyNativeTitleBarTheme(_viewModel.IsDarkTheme);
    }

    private void Window_Closing(object? sender, CancelEventArgs e) => _viewModel.Dispose();

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
            await _viewModel.ImportFilesAsync(files);
    }

    private void CategoryTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is CategoryNode category)
            _viewModel.SelectedCategoryNode = category;
    }

    private void SoundsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGrid { SelectedItem: SoundItem sound })
            _viewModel.PlaySound(sound);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (_viewModel.TryPlayLocalHotkey(key, Keyboard.Modifiers))
            e.Handled = true;
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void OpenSoundsFolder_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(SoundLibraryFolderService.GetOrCreatePath())
        {
            UseShellExecute = true
        });

    private void About_Click(object sender, RoutedEventArgs e) =>
        MessageBox.Show(this,
            "SoundDeck\n\nСовременная звуковая панель для Windows.\nВерсия 1.3",
            "О программе", MessageBoxButton.OK, MessageBoxImage.Information);

    private void ApplyNativeTitleBarTheme(bool isDark)
    {
        var enabled = isDark ? 1 : 0;
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
            return;

        if (DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int)) != 0)
            DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr windowHandle,
        int attribute,
        ref int attributeValue,
        int attributeSize);
}
