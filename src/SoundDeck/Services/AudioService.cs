using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using SoundDeck.Models;

namespace SoundDeck.Services;

public sealed class AudioService : IDisposable
{
    private readonly MMDeviceEnumerator _deviceEnumerator = new();
    private readonly List<PlaybackSession> _sessions = [];
    private readonly object _gate = new();
    private double _volume = 0.85;
    private PlaybackSession? _current;

    public event EventHandler? PlaybackChanged;
    public event Action<string>? PlaybackError;

    public double Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0, 1);
            lock (_gate)
                foreach (var session in _sessions)
                    session.Volume = (float)_volume;
        }
    }

    public bool IsPlaying => _current?.IsPlaying == true;
    public bool IsPaused => _current?.IsPaused == true;
    public TimeSpan Position => _current?.Position ?? TimeSpan.Zero;
    public TimeSpan Duration => _current?.Duration ?? TimeSpan.Zero;

    public IReadOnlyList<AudioDeviceInfo> GetOutputDevices()
    {
        var devices = new List<AudioDeviceInfo> { new(string.Empty, "Устройство Windows по умолчанию") };
        try
        {
            devices.AddRange(_deviceEnumerator
                .EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
                .Select(device => new AudioDeviceInfo(device.ID, device.FriendlyName)));
        }
        catch (Exception ex)
        {
            AppLogger.Error("Не удалось получить список аудиоустройств", ex);
        }

        return devices;
    }

    public void Play(string filePath, string primaryDeviceId, string? secondaryDeviceId, bool stopPrevious)
    {
        if (stopPrevious)
            Stop();
        else
            PruneFinishedSessions();

        var deviceIds = new[] { primaryDeviceId, secondaryDeviceId }
            .Where(id => id is not null)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var session = new PlaybackSession(
            filePath,
            deviceIds!,
            ResolveDevice,
            (float)_volume,
            exception => PlaybackError?.Invoke($"Ошибка аудиоустройства: {exception.Message}"));
        session.Completed += OnSessionCompleted;

        lock (_gate)
        {
            _sessions.Add(session);
            _current = session;
        }

        session.Play();
        PlaybackChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Pause()
    {
        _current?.Pause();
        PlaybackChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Resume()
    {
        _current?.Play();
        PlaybackChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Stop()
    {
        PlaybackSession[] sessions;
        lock (_gate)
        {
            sessions = _sessions.ToArray();
            _sessions.Clear();
            _current = null;
        }

        foreach (var session in sessions)
        {
            session.Completed -= OnSessionCompleted;
            session.Dispose();
        }

        PlaybackChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Seek(TimeSpan position)
    {
        _current?.Seek(position);
        PlaybackChanged?.Invoke(this, EventArgs.Empty);
    }

    private MMDevice ResolveDevice(string id) =>
        string.IsNullOrWhiteSpace(id)
            ? _deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
            : _deviceEnumerator.GetDevice(id);

    private void OnSessionCompleted(object? sender, EventArgs e)
    {
        if (sender is not PlaybackSession session)
            return;

        lock (_gate)
        {
            _sessions.Remove(session);
            if (ReferenceEquals(_current, session))
                _current = _sessions.LastOrDefault();
        }

        session.Completed -= OnSessionCompleted;
        session.Dispose();
        PlaybackChanged?.Invoke(this, EventArgs.Empty);
    }

    private void PruneFinishedSessions()
    {
        PlaybackSession[] finished;
        lock (_gate)
            finished = _sessions.Where(session => session.IsFinished).ToArray();

        foreach (var session in finished)
            OnSessionCompleted(session, EventArgs.Empty);
    }

    public void Dispose()
    {
        Stop();
        _deviceEnumerator.Dispose();
    }

    private sealed class PlaybackSession : IDisposable
    {
        private readonly List<OutputTrack> _tracks = [];
        private int _finishedTracks;
        private bool _disposed;

        public PlaybackSession(
            string filePath,
            IEnumerable<string> deviceIds,
            Func<string, MMDevice> resolveDevice,
            float volume,
            Action<Exception> reportError)
        {
            try
            {
                foreach (var deviceId in deviceIds)
                {
                    var track = new OutputTrack(filePath, resolveDevice(deviceId), volume, reportError);
                    track.Finished += OnTrackFinished;
                    _tracks.Add(track);
                }
            }
            catch
            {
                Dispose();
                throw;
            }

            if (_tracks.Count == 0)
                throw new InvalidOperationException("Не выбрано устройство воспроизведения.");
        }

        public event EventHandler? Completed;
        public bool IsPlaying => _tracks.Any(track => track.PlaybackState == PlaybackState.Playing);
        public bool IsPaused => _tracks.Count > 0 && _tracks.All(track => track.PlaybackState == PlaybackState.Paused);
        public bool IsFinished => _finishedTracks >= _tracks.Count;
        public TimeSpan Position => _tracks.FirstOrDefault()?.Position ?? TimeSpan.Zero;
        public TimeSpan Duration => _tracks.FirstOrDefault()?.Duration ?? TimeSpan.Zero;

        public float Volume
        {
            set
            {
                foreach (var track in _tracks)
                    track.Volume = value;
            }
        }

        public void Play()
        {
            foreach (var track in _tracks)
                track.Play();
        }

        public void Pause()
        {
            foreach (var track in _tracks)
                track.Pause();
        }

        public void Seek(TimeSpan position)
        {
            foreach (var track in _tracks)
                track.Seek(position);
        }

        private void OnTrackFinished(object? sender, EventArgs e)
        {
            if (Interlocked.Increment(ref _finishedTracks) == _tracks.Count)
                Completed?.Invoke(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            foreach (var track in _tracks)
            {
                track.Finished -= OnTrackFinished;
                track.Dispose();
            }
            _tracks.Clear();
        }
    }

    private sealed class OutputTrack : IDisposable
    {
        private readonly WaveStream _reader;
        private readonly VolumeSampleProvider _volumeProvider;
        private readonly WasapiOut _output;
        private readonly MMDevice _device;
        private int _finishedRaised;

        public OutputTrack(string filePath, MMDevice device, float volume, Action<Exception> reportError)
        {
            _device = device;
            _reader = AudioReaderFactory.Create(filePath);
            var targetFormat = device.AudioClient.MixFormat;
            ISampleProvider provider = _reader.ToSampleProvider();

            if (provider.WaveFormat.Channels == 1 && targetFormat.Channels == 2)
                provider = new MonoToStereoSampleProvider(provider);
            else if (provider.WaveFormat.Channels == 2 && targetFormat.Channels == 1)
                provider = new StereoToMonoSampleProvider(provider);
            else if (provider.WaveFormat.Channels != targetFormat.Channels)
                throw new NotSupportedException(
                    $"Устройство использует {targetFormat.Channels} каналов, а файл — {provider.WaveFormat.Channels}.");

            if (provider.WaveFormat.SampleRate != targetFormat.SampleRate)
                provider = new WdlResamplingSampleProvider(provider, targetFormat.SampleRate);

            _volumeProvider = new VolumeSampleProvider(provider) { Volume = volume };
            _output = new WasapiOut(device, AudioClientShareMode.Shared, false, 120);
            _output.PlaybackStopped += (_, args) =>
            {
                if (args.Exception is not null)
                    reportError(args.Exception);
                OnPlaybackStopped(args);
            };
            try
            {
                _output.Init(_volumeProvider);
            }
            catch
            {
                _output.Dispose();
                _reader.Dispose();
                _device.Dispose();
                throw;
            }
        }

        public event EventHandler? Finished;
        public PlaybackState PlaybackState => _output.PlaybackState;
        public TimeSpan Position => _reader.CurrentTime;
        public TimeSpan Duration => _reader.TotalTime;
        public float Volume { set => _volumeProvider.Volume = value; }
        public void Play() => _output.Play();
        public void Pause() => _output.Pause();
        public void Seek(TimeSpan position) => _reader.CurrentTime = position.Clamp(TimeSpan.Zero, _reader.TotalTime);

        private void OnPlaybackStopped(StoppedEventArgs e)
        {
            if (e.Exception is not null)
                AppLogger.Error("Ошибка воспроизведения", e.Exception);
            if (Interlocked.Exchange(ref _finishedRaised, 1) == 0)
                Finished?.Invoke(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            _output.Stop();
            _output.Dispose();
            _reader.Dispose();
            _device.Dispose();
        }
    }
}

internal static class TimeSpanExtensions
{
    public static TimeSpan Clamp(this TimeSpan value, TimeSpan minimum, TimeSpan maximum) =>
        value < minimum ? minimum : value > maximum ? maximum : value;
}
