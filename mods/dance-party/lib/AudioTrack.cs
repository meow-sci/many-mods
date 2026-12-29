using System.Diagnostics;
using System.Text;
using Brutal.FmodApi;
using KSA;

namespace MeowSci.DancePartyLib;

/// <summary>One real-time stream on the music bus. Only settings previews are 2D.</summary>
public sealed class AudioTrack : IDisposable
{
    private readonly KittenEva? _source;
    public bool Paired { get; }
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

    public float? SourceDistance()
    {
        if (!_playing || _channel.TryGetMode(out var mode) != Result.Ok || (mode & Mode._3d) == 0)
            return null;
        return _channel.TryGet3dAttributes(out var position, out _) == Result.Ok ? position.Length() : null;
    }

    public AudioTrack(string path, AudioOptions options, KittenEva? source, bool paired)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Missing file. Rescan the audio folder.");
        if (GameAudio.System.IsNull()) throw new InvalidOperationException("Game audio is unavailable.");
        FileName = Path.GetFileName(path);
        _source = source;
        Paired = paired;
        Options = source == null ? options : options.Snapshot();
        var mode = source == null ? Mode._2d : Mode._3d | Mode._3dLinearSquareRolloff;
        var bytes = Encoding.UTF8.GetBytes(path + "\0");
        Check(GameAudio.System.TryCreateStream(bytes.AsSpan(), mode | Mode.NonBlocking | Mode.LoopOff,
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
            // FMOD can reuse a finished channel before the next poll, notably
            // while another vehicle is loading. Preserve this track's repeat policy.
            if (result is not (Result.ErrInvalidHandle or Result.ErrChannelStolen)) Check(result);
            if (result == Result.Ok && playing)
            {
                if (Apply()) return true;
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
        if (_source != null)
        {
            Check(_channel.TrySet3dMinMaxDistance(3f, 60f));
            Check(_channel.TrySet3dLevel(1));
            // Keep the configured speed during camera jumps and orbital motion.
            Check(_channel.TrySet3dDopplerLevel(0));
        }
        _speed = _volume = -1;
        if (!Apply())
        {
            _playing = false;
            _timer.Restart();
        }
        return true;
    }

    // FMOD interpolates gain on the mixer's clock, even between long game frames.
    // Fade points multiply the configured volume. Never start another play on this channel.
    public bool BeginFade()
    {
        if (!_playing || _speed <= 0 || _volume <= 0 ||
            GameAudio.System.TryGetSoftwareFormat(out var rate, out _, out _) != Result.Ok || rate <= 0 ||
            _channel.TryGetDspClock(out _, out var start) != Result.Ok) return false;
        ulong end = start + (ulong)Math.Round(rate * .150);
        if (_channel.TryAddFadePoint(start, 1) != Result.Ok ||
            _channel.TryAddFadePoint(end, 0) != Result.Ok ||
            _channel.TrySetDelay(0, end, true) != Result.Ok) return false;
        _timer.Restart();
        return true;
    }

    public bool Fading => _timer.ElapsedMilliseconds < 500 &&
        _channel.TryIsPlaying(out var playing) == Result.Ok && playing;

    private bool Apply()
    {
        if (_source != null)
        {
            // KSA uses listener-view coordinates, including on the first paused frame.
            var spatial = new SpatialAudio(_source);
            var result = _channel.TrySet3dAttributes(spatial.PositionView(), spatial.VelocityView());
            if (result is Result.ErrInvalidHandle or Result.ErrChannelStolen) return false;
            Check(result);
        }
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
        return true;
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
