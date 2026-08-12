using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using SoundDeck.Dialogs;
using SoundDeck.Infrastructure;
using SoundDeck.Models;
using SoundDeck.Services;

namespace SoundDeck.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly JsonLibraryStore _store = new();
    private readonly AudioService _audio = new();
    private readonly VirtualMicrophoneService _virtualMicrophone = new();
    private readonly GlobalHotkeyService _hotkeys = new();
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private readonly DispatcherTimer _playbackTimer;
    private AppSettings _settings = new();
    private ICollectionView? _filteredSounds;
    private SoundItem? _selectedSound;
    private CategoryNode? _selectedCategoryNode;
    private AudioDeviceInfo? _primaryDevice;
    private AudioDeviceInfo? _secondaryDevice;
    private string _searchText = string.Empty;
    private string _notification = string.Empty;
    private string _nowPlaying = "Готово к воспроизведению";
    private double _playbackPosition;
    private double _playbackMaximum = 1;
    private bool _isUpdatingPosition;
    private bool _isBusy;
    private bool _initialized;

    public MainViewModel()
    {
        AddFilesCommand = new AsyncRelayCommand(ChooseAndImportFilesAsync, () => !IsBusy);
        PlayCommand = new RelayCommand(PlaySelected, () => SelectedSound is not null);
        PauseCommand = new RelayCommand(TogglePause);
        StopCommand = new RelayCommand(_audio.Stop);
        PreviousCommand = new RelayCommand(() => SelectRelative(-1), () => Sounds.Count > 0);
        NextCommand = new RelayCommand(() => SelectRelative(1), () => Sounds.Count > 0);
        DeleteSoundCommand = new AsyncRelayCommand(DeleteSelectedSoundAsync, () => SelectedSound is not null);
        RenameSoundCommand = new AsyncRelayCommand(RenameSelectedSoundAsync, () => SelectedSound is not null);
        MoveSoundCommand = new AsyncRelayCommand(MoveSelectedSoundAsync, () => SelectedSound is not null);
        AssignHotkeyCommand = new AsyncRelayCommand(AssignHotkeyAsync, () => SelectedSound is not null);
        AddCategoryCommand = new AsyncRelayCommand(AddCategoryAsync);
        RenameCategoryCommand = new AsyncRelayCommand(RenameCategoryAsync, () => SelectedCategoryNode?.CategoryId is not null);
        DeleteCategoryCommand = new AsyncRelayCommand(DeleteCategoryAsync, () => SelectedCategoryNode?.CategoryId is not null);
        ToggleThemeCommand = new AsyncRelayCommand(ToggleThemeAsync);
        ClearSearchCommand = new RelayCommand(() => SearchText = string.Empty);
        TestSoundCommand = new RelayCommand(TestSound);
        ConfigureMicrophoneCommand = new RelayCommand(ConfigureMicrophone);

        _audio.PlaybackChanged += (_, _) => Application.Current.Dispatcher.Invoke(UpdatePlaybackState);
        _audio.PlaybackError += message => Application.Current.Dispatcher.Invoke(() => Notification = message);
        _virtualMicrophone.RoutingError += message => Application.Current.Dispatcher.Invoke(() =>
        {
            Notification = message;
            OnPropertyChanged(nameof(VirtualMicrophoneStatus));
        });
        _hotkeys.HotkeyPressed += OnGlobalHotkeyPressed;

        _playbackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _playbackTimer.Tick += (_, _) => UpdatePlaybackState();
        _playbackTimer.Start();
    }

    public ObservableCollection<SoundItem> Sounds { get; } = [];
    public ObservableCollection<SoundCategory> Categories { get; } = [];
    public ObservableCollection<CategoryNode> CategoryTree { get; } = [];
    public ObservableCollection<AudioDeviceInfo> OutputDevices { get; } = [];

    public ICollectionView FilteredSounds =>
        _filteredSounds ??= CollectionViewSource.GetDefaultView(Sounds);

    public SoundItem? SelectedSound
    {
        get => _selectedSound;
        set
        {
            if (!SetProperty(ref _selectedSound, value))
                return;
            RaiseCommandStates();
            OnPropertyChanged(nameof(SelectedCountText));
        }
    }

    public CategoryNode? SelectedCategoryNode
    {
        get => _selectedCategoryNode;
        set
        {
            if (!SetProperty(ref _selectedCategoryNode, value))
                return;
            FilteredSounds.Refresh();
            RaiseCommandStates();
            OnPropertyChanged(nameof(CurrentCategoryName));
            UpdateStatistics();
        }
    }

    public AudioDeviceInfo? PrimaryDevice
    {
        get => _primaryDevice;
        set
        {
            if (!SetProperty(ref _primaryDevice, value) || value is null)
                return;
            _settings.PrimaryDeviceId = value.Id;
            _ = SaveAsync();
        }
    }

    public AudioDeviceInfo? SecondaryDevice
    {
        get => _secondaryDevice;
        set
        {
            if (!SetProperty(ref _secondaryDevice, value) || value is null)
                return;
            _settings.SecondaryDeviceId = value.Id;
            _ = SaveAsync();
        }
    }

    public bool UseSecondaryDevice
    {
        get => _settings.UseSecondaryDevice;
        set
        {
            if (_settings.UseSecondaryDevice == value)
                return;
            _settings.UseSecondaryDevice = value;
            OnPropertyChanged();
            _ = SaveAsync();
        }
    }

    public bool AllowSimultaneousPlayback
    {
        get => _settings.PlaybackBehavior == PlaybackBehavior.PlaySimultaneously;
        set
        {
            var behavior = value ? PlaybackBehavior.PlaySimultaneously : PlaybackBehavior.StopPrevious;
            if (_settings.PlaybackBehavior == behavior)
                return;
            _settings.PlaybackBehavior = behavior;
            OnPropertyChanged();
            _ = SaveAsync();
        }
    }

    public bool IsDarkTheme => _settings.IsDarkTheme;
    public string ThemeButtonText => IsDarkTheme ? "☀" : "☾";

    public double Volume
    {
        get => _settings.Volume;
        set
        {
            var normalized = Math.Clamp(value, 0, 1);
            if (Math.Abs(_settings.Volume - normalized) < 0.001)
                return;
            _settings.Volume = normalized;
            _audio.Volume = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(VolumeText));
            _ = SaveAsync();
        }
    }

    public string VolumeText => $"{Volume:P0}";

    public double BroadcastGain
    {
        get => _settings.SoundboardBroadcastGain;
        set
        {
            var normalized = Math.Clamp(value, 0.25, 4);
            if (Math.Abs(_settings.SoundboardBroadcastGain - normalized) < 0.01)
                return;
            _settings.SoundboardBroadcastGain = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(BroadcastGainText));
            _ = SaveAsync();
        }
    }

    public string BroadcastGainText => $"×{BroadcastGain:0.0}";

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!SetProperty(ref _searchText, value))
                return;
            FilteredSounds.Refresh();
            UpdateStatistics();
        }
    }

    public string Notification
    {
        get => _notification;
        private set
        {
            if (SetProperty(ref _notification, value))
                OnPropertyChanged(nameof(HasNotification));
        }
    }

    public bool HasNotification => !string.IsNullOrWhiteSpace(Notification);
    public bool IsLibraryEmpty => !FilteredSounds.Cast<object>().Any();
    public string NowPlaying { get => _nowPlaying; private set => SetProperty(ref _nowPlaying, value); }
    public bool IsBusy { get => _isBusy; private set { if (SetProperty(ref _isBusy, value)) ((AsyncRelayCommand)AddFilesCommand).RaiseCanExecuteChanged(); } }
    public string CurrentCategoryName => SelectedCategoryNode?.Name ?? "Все звуки";
    public string VirtualMicrophoneStatus => _virtualMicrophone.IsActive
        ? "Общий микрофон включён"
        : "Общий микрофон выключен";
    public string SoundCountText => $"{FilteredSounds.Cast<object>().Count()} звуков";
    public string SelectedCountText => SelectedSound is null ? "Ничего не выбрано" : "Выбрано: 1";
    public string TotalDurationText => $"Общая длительность: {FormatDuration(FilteredSounds.Cast<SoundItem>().Aggregate(TimeSpan.Zero, (sum, item) => sum + item.Duration))}";
    public string PositionText => $"{FormatDuration(TimeSpan.FromSeconds(PlaybackPosition))} / {FormatDuration(TimeSpan.FromSeconds(PlaybackMaximum))}";

    public double PlaybackPosition
    {
        get => _playbackPosition;
        set
        {
            if (!SetProperty(ref _playbackPosition, value))
                return;
            OnPropertyChanged(nameof(PositionText));
            if (!_isUpdatingPosition)
                _audio.Seek(TimeSpan.FromSeconds(value));
        }
    }

    public double PlaybackMaximum
    {
        get => _playbackMaximum;
        private set
        {
            if (SetProperty(ref _playbackMaximum, Math.Max(1, value)))
                OnPropertyChanged(nameof(PositionText));
        }
    }

    public AsyncRelayCommand AddFilesCommand { get; }
    public RelayCommand PlayCommand { get; }
    public RelayCommand PauseCommand { get; }
    public RelayCommand StopCommand { get; }
    public RelayCommand PreviousCommand { get; }
    public RelayCommand NextCommand { get; }
    public AsyncRelayCommand DeleteSoundCommand { get; }
    public AsyncRelayCommand RenameSoundCommand { get; }
    public AsyncRelayCommand MoveSoundCommand { get; }
    public AsyncRelayCommand AssignHotkeyCommand { get; }
    public AsyncRelayCommand AddCategoryCommand { get; }
    public AsyncRelayCommand RenameCategoryCommand { get; }
    public AsyncRelayCommand DeleteCategoryCommand { get; }
    public AsyncRelayCommand ToggleThemeCommand { get; }
    public RelayCommand ClearSearchCommand { get; }
    public RelayCommand TestSoundCommand { get; }
    public RelayCommand ConfigureMicrophoneCommand { get; }

    public async Task InitializeAsync(Window owner)
    {
        if (_initialized)
            return;
        _initialized = true;

        _hotkeys.Attach(owner);
        var data = await _store.LoadAsync();
        _settings = data.Settings ?? new AppSettings();
        NotifyLoadedSettings();

        foreach (var category in data.Categories)
            Categories.Add(category);
        if (Categories.Count == 0)
            Categories.Add(new SoundCategory { Name = "Мои звуки" });
        foreach (var sound in data.Sounds)
            Sounds.Add(sound);

        var removedLegacyStarterSounds = RemoveLegacyStarterSounds();

        _filteredSounds = CollectionViewSource.GetDefaultView(Sounds);
        _filteredSounds.Filter = FilterSound;

        OutputDevices.Clear();
        foreach (var device in _audio.GetOutputDevices())
            OutputDevices.Add(device);

        _primaryDevice = FindDevice(_settings.PrimaryDeviceId);
        _secondaryDevice = FindDevice(_settings.SecondaryDeviceId);
        OnPropertyChanged(nameof(PrimaryDevice));
        OnPropertyChanged(nameof(SecondaryDevice));

        _audio.Volume = _settings.Volume;
        ApplyTheme();
        RebuildCategoryTree();
        SelectedCategoryNode = CategoryTree.FirstOrDefault();
        RegisterHotkeys();
        UpdateStatistics();

        AutoConfigureInstalledVirtualCable();
        if (_settings.IsVirtualMicrophoneEnabled)
            TryStartVirtualMicrophone();

        var missingCount = Sounds.Count(sound => !sound.FileExists);
        if (missingCount > 0)
            Notification = $"Не найдено файлов: {missingCount}. Проверьте пути к аудиофайлам.";
        else if (removedLegacyStarterSounds)
        {
            Notification = "Стартовые звуки удалены. Ваши аудиофайлы не изменялись.";
            await SaveAsync();
        }
    }

    public async Task ImportFilesAsync(IEnumerable<string> paths)
    {
        var files = paths
            .Where(AudioReaderFactory.IsSupported)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(path => !Sounds.Any(sound => string.Equals(sound.FilePath, path, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        if (files.Length == 0)
        {
            Notification = "Новых поддерживаемых аудиофайлов не найдено.";
            return;
        }

        IsBusy = true;
        Notification = $"Добавление файлов: {files.Length}…";
        var targetCategoryId = SelectedCategoryNode?.CategoryId ?? Categories.First().Id;
        var added = 0;
        var failed = new List<string>();

        try
        {
            foreach (var file in files)
            {
                try
                {
                    var duration = await Task.Run(() => AudioReaderFactory.ReadDuration(file));
                    Sounds.Add(new SoundItem
                    {
                        Name = Path.GetFileNameWithoutExtension(file),
                        FilePath = Path.GetFullPath(file),
                        Duration = duration,
                        CategoryId = targetCategoryId
                    });
                    added++;
                }
                catch (Exception ex)
                {
                    failed.Add(Path.GetFileName(file));
                    AppLogger.Error($"Не удалось добавить файл {file}", ex);
                }
            }

            await SaveAsync();
            RebuildCategoryTree();
            FilteredSounds.Refresh();
            Notification = failed.Count == 0
                ? $"Добавлено звуков: {added}."
                : $"Добавлено: {added}. Не удалось прочитать: {failed.Count}.";
        }
        finally
        {
            IsBusy = false;
            UpdateStatistics();
        }
    }

    public void PlaySound(SoundItem? sound)
    {
        if (sound is null)
            return;

        try
        {
            if (!File.Exists(sound.FilePath))
                throw new FileNotFoundException("Файл был перемещён или удалён.", sound.FilePath);

            var secondaryId = UseSecondaryDevice && SecondaryDevice is not null && !_virtualMicrophone.IsActive
                ? SecondaryDevice.Id
                : null;
            InjectIntoVirtualMicrophone(sound.FilePath);
            _audio.Play(
                sound.FilePath,
                PrimaryDevice?.Id ?? string.Empty,
                secondaryId,
                _settings.PlaybackBehavior == PlaybackBehavior.StopPrevious);
            SelectedSound = sound;
            NowPlaying = sound.Name;
            Notification = string.Empty;
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Не удалось воспроизвести {sound.FilePath}", ex);
            Notification = $"Не удалось воспроизвести «{sound.Name}»: {ex.Message}";
        }
    }

    private async Task ChooseAndImportFilesAsync()
    {
        var dialog = new AddSoundsDialog { Owner = Owner };
        if (dialog.ShowDialog() == true)
            await ImportFilesAsync(dialog.SelectedFiles);
    }

    private void PlaySelected() => PlaySound(SelectedSound);

    private void TogglePause()
    {
        if (_audio.IsPaused)
            _audio.Resume();
        else
            _audio.Pause();
    }

    private void TestSound()
    {
        try
        {
            var path = TestToneService.GetOrCreatePath();
            var secondaryId = UseSecondaryDevice && SecondaryDevice is not null && !_virtualMicrophone.IsActive
                ? SecondaryDevice.Id
                : null;
            InjectIntoVirtualMicrophone(path);
            _audio.Play(path, PrimaryDevice?.Id ?? string.Empty, secondaryId, true);
            NowPlaying = "Проверка аудиовыхода";
            Notification = $"Тестовый сигнал отправлен на: {PrimaryDevice?.Name ?? "устройство Windows по умолчанию"}.";
        }
        catch (Exception ex)
        {
            AppLogger.Error("Не удалось воспроизвести тестовый звук", ex);
            Notification = $"Проверка звука не удалась: {ex.Message}";
        }
    }

    private void SelectRelative(int offset)
    {
        var visible = FilteredSounds.Cast<SoundItem>().ToList();
        if (visible.Count == 0)
            return;

        var index = SelectedSound is null ? 0 : visible.IndexOf(SelectedSound) + offset;
        index = (index % visible.Count + visible.Count) % visible.Count;
        SelectedSound = visible[index];
        PlaySelected();
    }

    private async Task DeleteSelectedSoundAsync()
    {
        var sound = SelectedSound;
        if (sound is null)
            return;

        var result = MessageBox.Show(
            Owner,
            $"Убрать «{sound.Name}» из библиотеки?\n\nСам аудиофайл останется на диске.",
            "SoundDeck",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes)
            return;

        Sounds.Remove(sound);
        SelectedSound = null;
        await SaveAsync();
        RebuildCategoryTree();
        UpdateStatistics();
    }

    private async Task RenameSelectedSoundAsync()
    {
        if (SelectedSound is null)
            return;
        var dialog = new TextPromptDialog("Переименовать звук", "Новое название", SelectedSound.Name) { Owner = Owner };
        if (dialog.ShowDialog() != true)
            return;
        SelectedSound.Name = dialog.Value;
        await SaveAsync();
        FilteredSounds.Refresh();
    }

    private async Task MoveSelectedSoundAsync()
    {
        if (SelectedSound is null)
            return;
        var dialog = new CategoryPickerDialog(Categories, SelectedSound.CategoryId) { Owner = Owner };
        if (dialog.ShowDialog() != true || dialog.SelectedCategory is null)
            return;
        SelectedSound.CategoryId = dialog.SelectedCategory.Id;
        await SaveAsync();
        RebuildCategoryTree();
        FilteredSounds.Refresh();
    }

    private async Task AssignHotkeyAsync()
    {
        if (SelectedSound is null)
            return;
        var dialog = new HotkeyDialog(SelectedSound.Hotkey, SelectedSound.IsGlobalHotkey) { Owner = Owner };
        if (dialog.ShowDialog() != true)
            return;
        SelectedSound.Hotkey = dialog.Hotkey;
        SelectedSound.IsGlobalHotkey = dialog.IsGlobal;
        await SaveAsync();
        RegisterHotkeys();
    }

    public bool TryPlayLocalHotkey(Key key, ModifierKeys modifiers)
    {
        if (key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
            Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return false;

        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(key.ToString());
        var hotkey = string.Join("+", parts);
        var sound = Sounds.FirstOrDefault(item =>
            !item.IsGlobalHotkey && string.Equals(item.Hotkey, hotkey, StringComparison.OrdinalIgnoreCase));
        if (sound is null)
            return false;
        PlaySound(sound);
        return true;
    }

    private async Task AddCategoryAsync()
    {
        var dialog = new TextPromptDialog("Новая категория", "Название категории") { Owner = Owner };
        if (dialog.ShowDialog() != true)
            return;
        var category = new SoundCategory { Name = dialog.Value };
        Categories.Add(category);
        await SaveAsync();
        RebuildCategoryTree();
        SelectedCategoryNode = CategoryTree[0].Children.FirstOrDefault(node => node.CategoryId == category.Id);
    }

    private async Task RenameCategoryAsync()
    {
        var category = Categories.FirstOrDefault(item => item.Id == SelectedCategoryNode?.CategoryId);
        if (category is null)
            return;
        var dialog = new TextPromptDialog("Переименовать категорию", "Новое название", category.Name) { Owner = Owner };
        if (dialog.ShowDialog() != true)
            return;
        category.Name = dialog.Value;
        await SaveAsync();
        RebuildCategoryTree();
    }

    private async Task DeleteCategoryAsync()
    {
        var category = Categories.FirstOrDefault(item => item.Id == SelectedCategoryNode?.CategoryId);
        if (category is null)
            return;
        if (MessageBox.Show(Owner,
                $"Удалить категорию «{category.Name}»?\nЗвуки будут перемещены в другую категорию.",
                "SoundDeck", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        var fallback = Categories.FirstOrDefault(item => item.Id != category.Id);
        if (fallback is null)
        {
            fallback = new SoundCategory { Name = "Мои звуки" };
            Categories.Add(fallback);
        }
        foreach (var sound in Sounds.Where(sound => sound.CategoryId == category.Id))
            sound.CategoryId = fallback.Id;
        Categories.Remove(category);
        await SaveAsync();
        RebuildCategoryTree();
        SelectedCategoryNode = CategoryTree.FirstOrDefault();
    }

    private async Task ToggleThemeAsync()
    {
        _settings.IsDarkTheme = !_settings.IsDarkTheme;
        ApplyTheme();
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(ThemeButtonText));
        await SaveAsync();
    }

    private void ConfigureMicrophone()
    {
        var microphones = _virtualMicrophone.GetCaptureDevices();
        var dialog = new MicrophoneSetupDialog(
            microphones,
            OutputDevices,
            _settings.MicrophoneDeviceId,
            _settings.VirtualMicrophoneOutputDeviceId,
            _settings.IsVirtualMicrophoneEnabled,
            _settings.SetVirtualMicrophoneAsDefault,
            _settings.MicrophoneVolume,
            _settings.SoundboardBroadcastGain)
        {
            Owner = Owner
        };

        if (dialog.ShowDialog() != true)
            return;

        _settings.MicrophoneDeviceId = dialog.SelectedMicrophone?.Id ?? string.Empty;
        _settings.VirtualMicrophoneOutputDeviceId = dialog.SelectedVirtualOutput?.Id ?? string.Empty;
        _settings.MicrophoneVolume = dialog.MicrophoneVolume;
        _settings.IsVirtualMicrophoneEnabled = dialog.IsRoutingEnabled;
        _settings.SetVirtualMicrophoneAsDefault = dialog.MakeVirtualMicrophoneDefault;
        _settings.SoundboardBroadcastGain = dialog.BroadcastGain;
        OnPropertyChanged(nameof(BroadcastGain));
        OnPropertyChanged(nameof(BroadcastGainText));

        if (_settings.IsVirtualMicrophoneEnabled)
            TryStartVirtualMicrophone();
        else
        {
            _virtualMicrophone.Stop();
            Notification = "Общий виртуальный микрофон выключен.";
        }

        OnPropertyChanged(nameof(VirtualMicrophoneStatus));
        _ = SaveAsync();
    }

    private void TryStartVirtualMicrophone()
    {
        try
        {
            _virtualMicrophone.Start(
                _settings.MicrophoneDeviceId,
                _settings.VirtualMicrophoneOutputDeviceId,
                (float)_settings.MicrophoneVolume);
            if (_settings.SetVirtualMicrophoneAsDefault)
            {
                var virtualCapture = _virtualMicrophone.FindVirtualCaptureDevice();
                if (virtualCapture is not null)
                    DefaultAudioDeviceService.SetDefaultCaptureDevice(virtualCapture.Id);
            }
            Notification = _settings.SetVirtualMicrophoneAsDefault
                ? "Общий микрофон включён и назначен основным входом Windows."
                : "Общий микрофон включён. Выберите CABLE Output в Discord или игре.";
        }
        catch (Exception ex)
        {
            _settings.IsVirtualMicrophoneEnabled = false;
            AppLogger.Error("Не удалось включить общий виртуальный микрофон", ex);
            Notification = $"Не удалось включить общий микрофон: {ex.Message}";
        }

        OnPropertyChanged(nameof(VirtualMicrophoneStatus));
    }

    private void AutoConfigureInstalledVirtualCable()
    {
        if (!string.IsNullOrWhiteSpace(_settings.VirtualMicrophoneOutputDeviceId))
            return;

        var virtualOutput = OutputDevices.FirstOrDefault(device =>
            device.Name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase));
        var virtualCapture = _virtualMicrophone.FindVirtualCaptureDevice();
        if (virtualOutput is null || virtualCapture is null)
            return;

        var physicalMicrophone = _virtualMicrophone.GetPreferredPhysicalMicrophone();
        if (physicalMicrophone is null)
        {
            Notification = "VB-CABLE найден, но физический микрофон не обнаружен.";
            return;
        }

        _settings.MicrophoneDeviceId = physicalMicrophone.Id;
        _settings.VirtualMicrophoneOutputDeviceId = virtualOutput.Id;
        _settings.IsVirtualMicrophoneEnabled = true;
        _settings.SetVirtualMicrophoneAsDefault = true;
        _ = SaveAsync();
    }

    private void InjectIntoVirtualMicrophone(string filePath)
    {
        if (!_virtualMicrophone.IsActive)
            return;

        try
        {
            _virtualMicrophone.InjectSound(filePath, (float)(Volume * BroadcastGain));
        }
        catch (Exception ex)
        {
            AppLogger.Error("Не удалось добавить звук в виртуальный микрофон", ex);
            Notification = $"Звук играет локально, но не попал в общий микрофон: {ex.Message}";
        }
    }

    private void ApplyTheme()
    {
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var currentTheme = dictionaries.FirstOrDefault(dictionary =>
            dictionary.Source?.OriginalString.Contains("/Light.xaml", StringComparison.OrdinalIgnoreCase) == true ||
            dictionary.Source?.OriginalString.Contains("/Dark.xaml", StringComparison.OrdinalIgnoreCase) == true);
        var theme = new ResourceDictionary
        {
            Source = new Uri(_settings.IsDarkTheme ? "Themes/Dark.xaml" : "Themes/Light.xaml", UriKind.Relative)
        };
        if (currentTheme is not null)
            dictionaries[dictionaries.IndexOf(currentTheme)] = theme;
        else
            dictionaries.Add(theme);
    }

    private bool FilterSound(object item)
    {
        if (item is not SoundItem sound)
            return false;
        var categoryMatches = SelectedCategoryNode?.CategoryId is null ||
                              sound.CategoryId == SelectedCategoryNode.CategoryId;
        var searchMatches = string.IsNullOrWhiteSpace(SearchText) ||
                            sound.Name.Contains(SearchText, StringComparison.CurrentCultureIgnoreCase) ||
                            sound.FilePath.Contains(SearchText, StringComparison.CurrentCultureIgnoreCase);
        return categoryMatches && searchMatches;
    }

    private void RebuildCategoryTree()
    {
        var selectedId = SelectedCategoryNode?.CategoryId;
        var root = new CategoryNode { Name = "Все звуки", Count = Sounds.Count };
        foreach (var category in Categories)
            root.Children.Add(new CategoryNode
            {
                CategoryId = category.Id,
                Name = category.Name,
                Count = Sounds.Count(sound => sound.CategoryId == category.Id)
            });

        CategoryTree.Clear();
        CategoryTree.Add(root);
        SelectedCategoryNode = selectedId is null
            ? root
            : root.Children.FirstOrDefault(node => node.CategoryId == selectedId) ?? root;
        OnPropertyChanged(nameof(CategoryTree));
    }

    private bool RemoveLegacyStarterSounds()
    {
        var legacySounds = Sounds
            .Where(sound => string.Equals(
                Path.GetFileName(Path.GetDirectoryName(sound.FilePath)),
                "StarterSounds",
                StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var sound in legacySounds)
            Sounds.Remove(sound);

        var emptyDemoCategories = Categories
            .Where(category =>
                string.Equals(category.Name, "Демо-звуки", StringComparison.OrdinalIgnoreCase) &&
                Sounds.All(sound => sound.CategoryId != category.Id))
            .ToList();
        foreach (var category in emptyDemoCategories)
            Categories.Remove(category);

        if (Categories.Count == 0)
            Categories.Add(new SoundCategory { Name = "Мои звуки" });

        return legacySounds.Count > 0 || emptyDemoCategories.Count > 0;
    }

    private void RegisterHotkeys()
    {
        var failed = _hotkeys.Register(Sounds);
        if (failed.Count > 0)
            Notification = $"Не удалось зарегистрировать горячие клавиши: {string.Join(", ", failed)}.";
    }

    private void OnGlobalHotkeyPressed(Guid soundId)
    {
        var sound = Sounds.FirstOrDefault(item => item.Id == soundId);
        Application.Current.Dispatcher.Invoke(() => PlaySound(sound));
    }

    private AudioDeviceInfo FindDevice(string id) =>
        OutputDevices.FirstOrDefault(device => device.Id == id) ?? OutputDevices.First();

    private async Task SaveAsync()
    {
        if (!_initialized)
            return;
        await _saveGate.WaitAsync();
        try
        {
            await _store.SaveAsync(new LibraryData
            {
                Categories = Categories.ToList(),
                Sounds = Sounds.ToList(),
                Settings = _settings
            });
        }
        catch (Exception ex)
        {
            AppLogger.Error("Не удалось сохранить библиотеку", ex);
            Notification = $"Не удалось сохранить настройки: {ex.Message}";
        }
        finally
        {
            _saveGate.Release();
        }
    }

    private void UpdatePlaybackState()
    {
        _isUpdatingPosition = true;
        PlaybackMaximum = Math.Max(1, _audio.Duration.TotalSeconds);
        PlaybackPosition = Math.Min(_audio.Position.TotalSeconds, PlaybackMaximum);
        _isUpdatingPosition = false;
        if (!_audio.IsPlaying && !_audio.IsPaused && _audio.Position == TimeSpan.Zero)
            NowPlaying = "Готово к воспроизведению";
    }

    private void UpdateStatistics()
    {
        OnPropertyChanged(nameof(SoundCountText));
        OnPropertyChanged(nameof(SelectedCountText));
        OnPropertyChanged(nameof(TotalDurationText));
        OnPropertyChanged(nameof(IsLibraryEmpty));
    }

    private void NotifyLoadedSettings()
    {
        OnPropertyChanged(nameof(Volume));
        OnPropertyChanged(nameof(VolumeText));
        OnPropertyChanged(nameof(BroadcastGain));
        OnPropertyChanged(nameof(BroadcastGainText));
        OnPropertyChanged(nameof(UseSecondaryDevice));
        OnPropertyChanged(nameof(AllowSimultaneousPlayback));
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(ThemeButtonText));
    }

    private void RaiseCommandStates()
    {
        PlayCommand.RaiseCanExecuteChanged();
        DeleteSoundCommand.RaiseCanExecuteChanged();
        RenameSoundCommand.RaiseCanExecuteChanged();
        MoveSoundCommand.RaiseCanExecuteChanged();
        AssignHotkeyCommand.RaiseCanExecuteChanged();
        RenameCategoryCommand.RaiseCanExecuteChanged();
        DeleteCategoryCommand.RaiseCanExecuteChanged();
    }

    private static string FormatDuration(TimeSpan duration) =>
        duration.TotalHours >= 1 ? duration.ToString(@"h\:mm\:ss") : duration.ToString(@"m\:ss");

    private static Window? Owner => Application.Current.MainWindow;

    public void Dispose()
    {
        _playbackTimer.Stop();
        _hotkeys.Dispose();
        _virtualMicrophone.Dispose();
        _audio.Dispose();
        _saveGate.Dispose();
    }
}
