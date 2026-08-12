namespace SoundDeck.Models;

public enum PlaybackBehavior
{
    StopPrevious,
    PlaySimultaneously
}

public sealed class AppSettings
{
    public double Volume { get; set; } = 0.85;
    public string PrimaryDeviceId { get; set; } = string.Empty;
    public string SecondaryDeviceId { get; set; } = string.Empty;
    public bool UseSecondaryDevice { get; set; }
    public bool IsDarkTheme { get; set; }
    public PlaybackBehavior PlaybackBehavior { get; set; } = PlaybackBehavior.StopPrevious;
    public string MicrophoneDeviceId { get; set; } = string.Empty;
    public string VirtualMicrophoneOutputDeviceId { get; set; } = string.Empty;
    public bool IsVirtualMicrophoneEnabled { get; set; }
    public bool SetVirtualMicrophoneAsDefault { get; set; } = true;
    public double MicrophoneVolume { get; set; } = 1.0;
    public double SoundboardBroadcastGain { get; set; } = 1.8;
}
