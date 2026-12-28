using System.Diagnostics;
using System.Text;
using Brutal.FmodApi;
using KSA;

namespace MeowSci.DancePartyLib;

/// <summary>One local stereo stream on the game's music bus. No simulation warp or positional attenuation.</summary>
public sealed class AudioTrack : IDisposable
{
    private Sound _sound;
    private Channel _channel;
    private readonly Stopwatch _timer = Stopwatch.StartNew();
    private bool _ready, _playing, _disposed;
    private float _volume = -1, _speed = -1;
    public string FileName { get; }
    public AudioOptions Options { get; }
    public int Plays { get; private set; }
    public string Status { get; private set; } = "Loading";

    public (float? Volume, float? Speed) Levels()
    {
        if (!_playing) return (null, null);
        float? volume = _channel.TryGetVolume(out var gain) == Result.Ok ? gain * 100 : null;
        float? speed = _speed == 0 ? 0 : _channel.TryGetPitch(out var pitch) == Result.Ok ? pitch * 100 : null;
        return (volume, speed);
    }

    public AudioTrack(string path, AudioOptions options)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Missing file. Rescan the audio folder.");
        if (GameAudio.System.IsNull()) throw new InvalidOperationException("Game audio is unavailable.");
        FileName = Path.GetFileName(path);
        Options = options;
        var bytes = Encoding.UTF8.GetBytes(path + "\0");
        Check(GameAudio.System.TryCreateStream(bytes.AsSpan(), Mode._2d | Mode.NonBlocking | Mode.LoopOff,
            new CreateSoundExInfo(), out _sound));
    }

    public bool Update()
    {
        if (_disposed) return false;
        if (!_ready)
        {
            Check(_sound.TryGetOpenState(out var state, out _, out _, out _));
            if (state == OpenState.Error) throw new IOException("Cannot decode " + FileName);
            if (state != OpenState.Ready)
            {
                if (_timer.Elapsed.TotalSeconds > 15) throw new TimeoutException("Audio load timed out.");
                return true;
            }
            _ready = true;
        }
        if (_playing)
        {
            var result = _channel.TryIsPlaying(out var playing);
            if (result == Result.ErrChannelStolen) return false;
            if (result != Result.ErrInvalidHandle) Check(result);
            if (result == Result.Ok && playing)
            {
                Apply();
                return true;
            }
            _playing = false;
            _timer.Restart();
        }
        // Start the initial wait at selection, overlapping asynchronous decoder startup.
        // Only the first play uses this timer. Later waits start at channel completion.
        if (Plays == 0 && _timer.Elapsed.TotalSeconds < Options.InitialDelay)
        {
            Status = "Scheduled";
            return true;
        }
        if (Plays != 0)
        {
            if (!Options.RepeatAfter(Plays)) return false;
            if (_timer.Elapsed.TotalSeconds < Options.Delay)
            {
                Status = "Waiting";
                return true;
            }
        }
        var bus = ModLibrary.Get<ChannelGroupReference>("MusicChannel").ChannelGroup;
        Check(GameAudio.System.TryPlaySound(_sound, bus, true, out _channel));
        _playing = true;
        Plays++;
        _speed = _volume = -1;
        Apply();
        return true;
    }

    private void Apply()
    {
        if (_volume != Options.Volume)
        {
            Check(_channel.TrySetVolume(Options.Volume / 100));
            _volume = Options.Volume;
        }
        if (_speed != Options.Speed)
        {
            if (Options.Speed > 0) Check(_channel.TrySetPitch(Options.Speed / 100));
            Check(_channel.TrySetPaused(Options.Speed == 0));
            _speed = Options.Speed;
            Status = _speed == 0 ? "Paused" : "Playing";
        }
    }

    private static void Check(Result result)
    {
        if (result != Result.Ok) throw new IOException($"Audio error ({result}).");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_playing) _channel.TryStop();
        if (!_sound.IsNull()) _sound.TryRelease();
    }
}
