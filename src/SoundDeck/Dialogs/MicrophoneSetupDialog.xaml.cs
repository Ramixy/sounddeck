using System.Diagnostics;
using System.Windows;
using SoundDeck.Models;

namespace SoundDeck.Dialogs;

public partial class MicrophoneSetupDialog : Window
{
    public MicrophoneSetupDialog(
        IEnumerable<AudioDeviceInfo> microphones,
        IEnumerable<AudioDeviceInfo> outputs,
        string microphoneDeviceId,
        string outputDeviceId,
        bool isEnabled,
        bool makeDefault,
        double microphoneVolume,
        double broadcastGain)
    {
        InitializeComponent();

        var microphoneList = microphones.ToList();
        var outputList = outputs.ToList();
        MicrophoneComboBox.ItemsSource = microphoneList;
        VirtualOutputComboBox.ItemsSource = outputList;
        MicrophoneComboBox.SelectedItem =
            microphoneList.FirstOrDefault(device => device.Id == microphoneDeviceId)
            ?? microphoneList.FirstOrDefault();
        VirtualOutputComboBox.SelectedItem =
            outputList.FirstOrDefault(device => device.Id == outputDeviceId)
            ?? outputList.FirstOrDefault(IsLikelyVirtualCable)
            ?? outputList.FirstOrDefault();
        EnabledCheckBox.IsChecked = isEnabled;
        MakeDefaultCheckBox.IsChecked = makeDefault;
        MicrophoneVolumeSlider.Value = Math.Clamp(microphoneVolume, 0, 2);
        BroadcastGainSlider.Value = Math.Clamp(broadcastGain, 0.25, 4);
        UpdateVolumeText();
        MicrophoneVolumeSlider.ValueChanged += (_, _) => UpdateVolumeText();
        BroadcastGainSlider.ValueChanged += (_, _) => UpdateVolumeText();
    }

    public AudioDeviceInfo? SelectedMicrophone => MicrophoneComboBox.SelectedItem as AudioDeviceInfo;
    public AudioDeviceInfo? SelectedVirtualOutput => VirtualOutputComboBox.SelectedItem as AudioDeviceInfo;
    public bool IsRoutingEnabled => EnabledCheckBox.IsChecked == true;
    public bool MakeVirtualMicrophoneDefault => MakeDefaultCheckBox.IsChecked == true;
    public double MicrophoneVolume => MicrophoneVolumeSlider.Value;
    public double BroadcastGain => BroadcastGainSlider.Value;

    private static bool IsLikelyVirtualCable(AudioDeviceInfo device) =>
        device.Name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase)
        || device.Name.Contains("VoiceMeeter Input", StringComparison.OrdinalIgnoreCase)
        || device.Name.Contains("Virtual", StringComparison.OrdinalIgnoreCase);

    private void UpdateVolumeText()
    {
        MicrophoneVolumeText.Text = $"{MicrophoneVolumeSlider.Value:P0}";
        BroadcastGainText.Text = $"×{BroadcastGainSlider.Value:0.0}";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (IsRoutingEnabled &&
            (SelectedVirtualOutput is null || string.IsNullOrWhiteSpace(SelectedVirtualOutput.Id)))
        {
            MessageBox.Show(this,
                "Выберите конкретное виртуальное устройство, например CABLE Input.",
                "SoundDeck", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (IsRoutingEnabled && SelectedVirtualOutput is not null &&
            !IsLikelyVirtualCable(SelectedVirtualOutput))
        {
            MessageBox.Show(this,
                "Выбранное устройство не похоже на виртуальный кабель. Установите VB-CABLE и выберите CABLE Input, чтобы избежать эха и обратной связи.",
                "SoundDeck", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        DialogResult = true;
    }

    private void OpenCableSite_Click(object sender, RoutedEventArgs e) =>
        OpenExternal("https://vb-audio.com/Cable/");

    private void OpenWindowsSound_Click(object sender, RoutedEventArgs e) =>
        OpenExternal("ms-settings:sound");

    private static void OpenExternal(string target) =>
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
}
