using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using SoundDeck.Models;

namespace SoundDeck.Services;

public sealed class VirtualMicrophoneService : IDisposable
{
    private readonly MMDeviceEnumerator _deviceEnumerator = new();
    private WasapiCapture? _capture;
    private WasapiOut? _output;
    private MMDevice? _captureDevice;
    private MMDevice? _outputDevice;
    private BufferedWaveProvider? _microphoneBuffer;
    private VolumeSampleProvider? _microphoneVolumeProvider;
    private MixingSampleProvider? _mixer;
    private WaveFormat? _mixFormat;

    public event Action<string>? RoutingError;
    public bool IsActive => _capture is not null && _output?.PlaybackState == PlaybackState.Playing;

    public IReadOnlyList<AudioDeviceInfo> GetCaptureDevices()
    {
        var devices = new List<AudioDeviceInfo>
        {
            new(string.Empty, "Микрофон Windows по умолчанию")
        };

        try
        {
            devices.AddRange(_deviceEnumerator
                .EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
                .Select(device => new AudioDeviceInfo(device.ID, device.FriendlyName)));
        }
        catch (Exception ex)
        {
            AppLogger.Error("Не удалось получить список микрофонов", ex);
        }

        return devices;
    }

    public AudioDeviceInfo? GetPreferredPhysicalMicrophone()
    {
        try
        {
            var defaultDevice = _deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
            if (!IsVirtualCaptureDevice(defaultDevice.FriendlyName))
                return new AudioDeviceInfo(defaultDevice.ID, defaultDevice.FriendlyName);

            return _deviceEnumerator
                .EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
                .Where(device => !IsVirtualCaptureDevice(device.FriendlyName))
                .Select(device => new AudioDeviceInfo(device.ID, device.FriendlyName))
                .FirstOrDefault();
        }
        catch (Exception ex)
        {
            AppLogger.Error("Не удалось выбрать физический микрофон", ex);
            return null;
        }
    }

    public AudioDeviceInfo? FindVirtualCaptureDevice()
    {
        try
        {
            return _deviceEnumerator
                .EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
                .Where(device => IsVirtualCaptureDevice(device.FriendlyName))
                .OrderBy(device => device.FriendlyName.Contains("CABLE Output", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .Select(device => new AudioDeviceInfo(device.ID, device.FriendlyName))
                .FirstOrDefault();
        }
        catch (Exception ex)
        {
            AppLogger.Error("Не удалось найти виртуальный микрофон", ex);
            return null;
        }
    }

    public void Start(string microphoneDeviceId, string virtualOutputDeviceId, float microphoneVolume)
    {
        Stop();
        if (string.IsNullOrWhiteSpace(virtualOutputDeviceId))
            throw new InvalidOperationException(
                "Выберите CABLE Input или другое виртуальное устройство вывода.");

        try
        {
            _captureDevice = string.IsNullOrWhiteSpace(microphoneDeviceId)
                ? _deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications)
                : _deviceEnumerator.GetDevice(microphoneDeviceId);
            _outputDevice = _deviceEnumerator.GetDevice(virtualOutputDeviceId);
            if (!IsVirtualAudioDevice(_outputDevice.FriendlyName))
                throw new InvalidOperationException(
                    "Выбранный выход не является виртуальным кабелем. Выберите CABLE Input или VoiceMeeter Input.");

            _capture = new WasapiCapture(_captureDevice);
            _mixFormat = WaveFormat.CreateIeeeFloatWaveFormat(
                _outputDevice.AudioClient.MixFormat.SampleRate,
                _outputDevice.AudioClient.MixFormat.Channels);
            _microphoneBuffer = new BufferedWaveProvider(_capture.WaveFormat)
            {
                BufferDuration = TimeSpan.FromSeconds(2),
                DiscardOnBufferOverflow = true,
                ReadFully = true
            };

            ISampleProvider microphone = _microphoneBuffer.ToSampleProvider();
            microphone = ConvertToFormat(microphone, _mixFormat);
            _microphoneVolumeProvider = new VolumeSampleProvider(microphone)
            {
                Volume = Math.Clamp(microphoneVolume, 0f, 2f)
            };

            _mixer = new MixingSampleProvider(_mixFormat) { ReadFully = true };
            _mixer.AddMixerInput(_microphoneVolumeProvider);

            _capture.DataAvailable += OnMicrophoneDataAvailable;
            _capture.RecordingStopped += OnCaptureStopped;

            _output = new WasapiOut(_outputDevice, AudioClientShareMode.Shared, false, 100);
            _output.PlaybackStopped += OnOutputStopped;
            _output.Init(new SoftLimiterSampleProvider(_mixer));
            _output.Play();
            _capture.StartRecording();
        }
        catch
        {
            Stop();
            throw;
        }
    }

    public void InjectSound(string filePath, float volume)
    {
        if (_mixer is null || _mixFormat is null)
            return;

        WaveStream? reader = null;
        try
        {
            reader = AudioReaderFactory.Create(filePath);
            ISampleProvider sound = reader.ToSampleProvider();
            sound = ConvertToFormat(sound, _mixFormat);
            sound = new VolumeSampleProvider(sound) { Volume = Math.Clamp(volume, 0f, 4f) };
            _mixer.AddMixerInput(new AutoDisposeSampleProvider(sound, reader));
            reader = null;
        }
        catch
        {
            reader?.Dispose();
            throw;
        }
    }

    public void SetMicrophoneVolume(float volume)
    {
        if (_microphoneVolumeProvider is not null)
            _microphoneVolumeProvider.Volume = Math.Clamp(volume, 0f, 2f);
    }

    public void Stop()
    {
        if (_capture is not null)
        {
            _capture.DataAvailable -= OnMicrophoneDataAvailable;
            _capture.RecordingStopped -= OnCaptureStopped;
            try { _capture.StopRecording(); } catch { }
            _capture.Dispose();
        }

        if (_output is not null)
        {
            _output.PlaybackStopped -= OnOutputStopped;
            try { _output.Stop(); } catch { }
            _output.Dispose();
        }

        _captureDevice?.Dispose();
        _outputDevice?.Dispose();
        _capture = null;
        _output = null;
        _captureDevice = null;
        _outputDevice = null;
        _microphoneBuffer = null;
        _microphoneVolumeProvider = null;
        _mixer = null;
        _mixFormat = null;
    }

    private void OnMicrophoneDataAvailable(object? sender, WaveInEventArgs e)
    {
        try
        {
            _microphoneBuffer?.AddSamples(e.Buffer, 0, e.BytesRecorded);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Ошибка чтения микрофона", ex);
            RoutingError?.Invoke($"Не удалось прочитать микрофон: {ex.Message}");
        }
    }

    private void OnCaptureStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is null)
            return;
        AppLogger.Error("Микрофон был остановлен", e.Exception);
        RoutingError?.Invoke($"Микрофон остановлен: {e.Exception.Message}");
    }

    private void OnOutputStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is null)
            return;
        AppLogger.Error("Виртуальный микрофон был остановлен", e.Exception);
        RoutingError?.Invoke($"Виртуальный выход остановлен: {e.Exception.Message}");
    }

    private static ISampleProvider ConvertToFormat(ISampleProvider provider, WaveFormat target)
    {
        if (provider.WaveFormat.Channels == 1 && target.Channels == 2)
            provider = new MonoToStereoSampleProvider(provider);
        else if (provider.WaveFormat.Channels == 2 && target.Channels == 1)
            provider = new StereoToMonoSampleProvider(provider);
        else if (provider.WaveFormat.Channels != target.Channels)
            throw new NotSupportedException(
                $"Нельзя преобразовать {provider.WaveFormat.Channels} каналов в {target.Channels}.");

        if (provider.WaveFormat.SampleRate != target.SampleRate)
            provider = new WdlResamplingSampleProvider(provider, target.SampleRate);

        return provider;
    }

    private static bool IsVirtualAudioDevice(string name) =>
        name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase)
        || name.Contains("VoiceMeeter Input", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Virtual", StringComparison.OrdinalIgnoreCase);

    private static bool IsVirtualCaptureDevice(string name) =>
        name.Contains("CABLE Output", StringComparison.OrdinalIgnoreCase)
        || name.Contains("VoiceMeeter Output", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Virtual", StringComparison.OrdinalIgnoreCase);

    public void Dispose()
    {
        Stop();
        _deviceEnumerator.Dispose();
    }

    private sealed class AutoDisposeSampleProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private IDisposable? _resource;

        public AutoDisposeSampleProvider(ISampleProvider source, IDisposable resource)
        {
            _source = source;
            _resource = resource;
        }

        public WaveFormat WaveFormat => _source.WaveFormat;

        public int Read(float[] buffer, int offset, int count)
        {
            var read = _source.Read(buffer, offset, count);
            if (read == 0)
            {
                Interlocked.Exchange(ref _resource, null)?.Dispose();
            }
            return read;
        }
    }

    private sealed class SoftLimiterSampleProvider : ISampleProvider
    {
        private const float Threshold = 0.86f;
        private readonly ISampleProvider _source;

        public SoftLimiterSampleProvider(ISampleProvider source)
        {
            _source = source;
        }

        public WaveFormat WaveFormat => _source.WaveFormat;

        public int Read(float[] buffer, int offset, int count)
        {
            var read = _source.Read(buffer, offset, count);
            for (var index = offset; index < offset + read; index++)
            {
                var sample = buffer[index];
                var magnitude = Math.Abs(sample);
                if (magnitude <= Threshold)
                    continue;

                var compressed = Threshold +
                                 (1f - Threshold) *
                                 (1f - MathF.Exp(-(magnitude - Threshold) / (1f - Threshold)));
                buffer[index] = MathF.CopySign(Math.Min(0.999f, compressed), sample);
            }
            return read;
        }
    }
}
