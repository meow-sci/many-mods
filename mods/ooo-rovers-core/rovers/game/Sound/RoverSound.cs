using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.FmodApi;
using Brutal.Numerics;
using KSA;
using MeowSci.GameProfiler;

namespace MeowSci.OutOfOptions.Rovers;

/// <param name="Airless">How much of the sound comes through on a world without air, 0 to 1.</param>
internal sealed record SoundSettings(bool Enabled = true, float Motors = 1f, float Impacts = 1f, float Airless = .25f);

/// <summary>
/// Motors, wheel hits, chassis crunches and scraping as positional sounds in the game's own mixer (docs/rovers/sounds.md).
/// Main thread only: <see cref="Collect"/> copies what the last steps gave while the workers are idle, and
/// <see cref="BeforeUpdateAudio"/> places and tunes the channels just before the game sends them to the mixer. The number
/// of channels is fixed: the nearest <see cref="Voices"/> rovers have running sounds, <see cref="Shots"/> hits play at once.
/// </summary>
internal static class RoverSound
{
    private const int Voices = 4, Shots = 8;
    // What 100 % on the Sound page is, set by ear in the game (2026-12-22): a background to the drive, not its lead.
    private const float MotorGain = .15f, ScrapeLoudness = .16f, HitLoudness = .19f;
    // A rover keeps its voice through gaps this short, real seconds.
    private const float HoldSeconds = .3f;
    private const float MostShotSeconds = 8;
    private const double PascalToAtmosphere = 9.869232667160129E-06;

    internal const string LowId = "OutOfOptionsRoverMotorLow", HighId = "OutOfOptionsRoverMotorHigh", ScrapeId = "OutOfOptionsRoverScrape",
        ThudId = "OutOfOptionsRoverThud", LightId = "OutOfOptionsRoverCrunchLight", HeavyId = "OutOfOptionsRoverCrunchHeavy";

    private static string SettingsPath => Path.Combine(KSA.Constants.DocumentsFolderPath, "ooo-rovers-core", "sound.json");
    private static readonly ProfilerRows Profile = new(["OutOfOptions.SoundSamples", "OutOfOptions.Sound"], []);
    private static readonly string[] ProfileCpu = ["samples", "sound"], ProfileGpu = [];
    private static readonly RoverVoice[] Running = [new(), new(), new(), new()];
    private static readonly Shot[] Playing = new Shot[Shots];
    private static readonly RoverInstance?[] Near = new RoverInstance?[Voices];
    private static readonly double[] NearSquared = new double[Voices];

    private static SoundSettings _settings = new();
    private static RoverRegistry? _registry;
    private static Action<string>? _log;
    private static string? _fault;
    // _deaf: what the rovers gathered while the sounds were off is still to be dropped.
    private static bool _installed, _resolved, _busy, _deaf;
    private static double _air;
    // Counters for the harness.
    private static long _frames, _loopStarts, _thuds, _lights, _heavies, _dropped, _released, _notReleased;
    private static float _peakWheel, _peakChassis, _peakScrape;
    private static int _peakChannels;
    private static string? _lastThud, _lastCrunch;

    internal static SoundSettings Settings => _settings;
    internal static string? FaultText => _fault;
    internal static bool Enabled => _installed && _fault == null && _settings.Enabled;

    internal static void Start(RoverRegistry registry, Action<string> log)
    {
        _registry = registry;
        _log = log;
        _fault = null;
        _resolved = false;
        _deaf = true;
        _settings = new();
        try
        {
            if (File.Exists(SettingsPath)) _settings = Clamp(JsonSerializer.Deserialize<SoundSettings>(File.ReadAllText(SettingsPath)) ?? new());
        }
        catch (Exception ex) { log("rover sound settings: " + ex.Message); }
        Profile.Register();
        _installed = true;
    }

    internal static void Stop()
    {
        ClearWorld();
        Profile.Unregister();
        _installed = false;
        _registry = null;
        _log = null;
    }

    /// <summary>The mixer is about to close: end our channels while their handles are good, and touch it no more.</summary>
    internal static void BeforeGameDispose()
    {
        ClearWorld();
        _installed = false;
    }

    private static float Bounded(float value, float fallback, float max) => float.IsFinite(value) ? Math.Clamp(value, 0, max) : fallback;

    private static SoundSettings Clamp(SoundSettings value) => value with
    {
        Motors = Bounded(value.Motors, 1, 1.5f), Impacts = Bounded(value.Impacts, 1, 1.5f), Airless = Bounded(value.Airless, .25f, 1)
    };

    internal static void Set(SoundSettings value, bool persist)
    {
        _settings = Clamp(value);
        if (!Enabled)
        {
            ClearWorld();
            _deaf = true;
        }
        if (!persist) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(_settings));
        }
        catch (Exception ex) { _log?.Invoke("rover sound settings: " + ex.Message); }
    }

    /// <summary>Ends every sound at once (another world, a load, switched off).</summary>
    internal static void ClearWorld()
    {
        foreach (RoverVoice voice in Running) voice.Cut();
        for (int i = 0; i < Playing.Length; i++) Playing[i].Cut();
        Array.Clear(Near);
        _busy = false;
    }

    /// <summary>In the <c>ApplyVehicleSolvers</c> postfix: the workers are idle and the frame's snapshots are copied.</summary>
    internal static void Collect(RoverRegistry registry)
    {
        if (!Enabled) return;
        using (Profile.Cpu(0))
        {
            try
            {
                float real = Math.Clamp((float)Program.GetPlayerDeltaTime(), 0, .25f);
                foreach (RoverInstance rover in registry.Rovers)
                {
                    rover.CollectSound(real);
                    if (_deaf) rover.Voice.Forget();
                }
                _deaf = false;
            }
            catch (Exception ex) { Fault(ex); }
        }
    }

    /// <summary>Prefix on <c>GameAudio.UpdateAudio</c>.</summary>
    internal static void BeforeUpdateAudio(double deltaTime)
    {
        if (!Enabled || _deaf || _registry is not { } registry) return;
        ReadOnlySpan<RoverInstance> rovers = registry.Rovers;
        if (rovers.Length == 0 && !_busy) return;
        using (Profile.Cpu(1))
        {
            try { Frame(rovers, Math.Clamp((float)deltaTime, 0, .25f)); }
            catch (Exception ex) { Fault(ex); }
        }
    }

    private static void Frame(ReadOnlySpan<RoverInstance> rovers, float dt)
    {
        if (!Resolve()) return;
        _frames++;
        double speed = Universe.SimulationSpeed;
        bool running = Universe.CurrentSystem != null && !Program.IsEditorOpen && speed is > 0 and <= GameAudio.MAX_SIM_SPEED_FOR_SOUND;
        Camera camera = GameAudio.GetAudioCamera();
        Array.Clear(Near);
        if (running && rovers.Length > 0)
        {
            _air = SoundMix.Air(camera.ComputeAtmosphericPressure() * PascalToAtmosphere, _settings.Airless);
            for (int i = 0; i < rovers.Length; i++) Hear(rovers[i], camera, dt);
        }

        // A rover keeps its voice while it is among the nearest; a voice that lost its rover fades before it serves another.
        foreach (RoverVoice voice in Running)
        {
            int at = voice.Owner == null ? -1 : Array.IndexOf(Near, voice.Owner);
            if (at >= 0) Near[at] = null;
            else voice.Owner = null;
        }
        for (int i = 0; i < Near.Length; i++)
        {
            if (Near[i] is not { } rover) continue;
            RoverVoice? free = null;
            foreach (RoverVoice voice in Running)
            {
                if (voice.Owner != null) continue;
                // Its own voice, still fading: carry on with it.
                if (voice.Last == rover) { free = voice; break; }
                if (!voice.Sounding) free ??= voice;
            }
            if (free != null) free.Owner = free.Last = rover;
        }

        int channels = 0;
        foreach (RoverVoice voice in Running) channels += voice.Frame(camera, dt);
        for (int i = 0; i < Playing.Length; i++) if (Playing[i].Frame(camera, running, dt)) channels++;
        _peakChannels = Math.Max(_peakChannels, channels);
        _busy = channels > 0;
    }

    // This frame's hits of one rover, and its place among the nearest.
    private static void Hear(RoverInstance rover, Camera camera, float dt)
    {
        RoverVoiceInput input = rover.Voice;
        ref SoundTap tap = ref input.Tap;
        if (rover.Vehicle.IsDisposed) return;
        input.Listen(dt);
        PartSounds chassis = input.Chassis ??= PartSounds.ForChassis(rover.Layout);
        double squared = camera.GetPositionEgo(rover.Vehicle).LengthSquared();
        if (!(squared < SoundMix.HitRange * SoundMix.HitRange)) return;

        _peakWheel = MathF.Max(_peakWheel, tap.WheelHit);
        _peakChassis = MathF.Max(_peakChassis, tap.ChassisHit);
        _peakScrape = MathF.Max(_peakScrape, tap.Scrape);
        if (input.WheelGate.Next(SoundMix.WheelLevel(tap.WheelHit, input.Gravity), tap.WheelAt, dt, out float hit, out Vector3 place,
            tap.WheelPart))
        {
            _thuds++;
            PartSound thud = PartSounds.For(input.WheelGate.Part).Hit;
            _lastThud = thud.Sound?.Id;
            Strike(thud, rover, place, SoundMix.HitGain(hit) * .85f, camera);
        }
        if (input.ChassisGate.Next(SoundMix.ChassisLevel(tap.ChassisHit), tap.ChassisAt, dt, out hit, out place))
        {
            bool heavy = hit >= SoundMix.HeavyLevel;
            if (heavy) _heavies++;
            else _lights++;
            PartSound crunch = heavy ? chassis.Heavy : chassis.Light;
            _lastCrunch = crunch.Sound?.Id;
            Strike(crunch, rover, place, SoundMix.HitGain(hit), camera);
        }

        if (!(squared < SoundMix.MotorRange * SoundMix.MotorRange)) return;
        // Silent rovers, however near, leave the voices to those that make a sound.
        if (input.Quiet > HoldSeconds) return;
        for (int i = 0; i < Near.Length; i++)
        {
            if (Near[i] != null && NearSquared[i] <= squared) continue;
            for (int k = Near.Length - 1; k > i; k--) (Near[k], NearSquared[k]) = (Near[k - 1], NearSquared[k - 1]);
            (Near[i], NearSquared[i]) = (rover, squared);
            break;
        }
    }

    private static void Strike(PartSound part, RoverInstance rover, Vector3 place, float gain, Camera camera)
    {
        gain *= HitLoudness * part.Volume * _settings.Impacts * SoundMix.WeightGain(rover.Voice.Mass);
        if (part.Sound is not { } sound) return;
        SpatialAudio at = Place(rover, place, camera);
        gain *= SoundMix.Distance(at.Distance(), SoundMix.HitRange);
        if (!(gain > .001f)) return;
        int slot = 0;
        for (int i = 0; i < Playing.Length; i++)
        {
            if (!Playing[i].Active) { slot = i; break; }
            if (Playing[i].Gain < Playing[slot].Gain) slot = i;
        }
        if (Playing[slot].Active && Playing[slot].Gain > gain) { _dropped++; return; }
        Playing[slot].Cut();
        Playing[slot].Start(sound, rover, place, at, gain, SoundMix.WeightPitch(rover.Voice.Mass));
    }

    private static bool Resolve()
    {
        if (_resolved) return true;
        if (GameAudio.System.IsNull()) return false;
        PartSounds.Load(new(
            Low: new(ModLibrary.Get<SoundBehavior>(LowId), Note: SoundMix.LowLoopHz), High: new(ModLibrary.Get<SoundBehavior>(HighId), Note: SoundMix.HighLoopHz),
            Hit: new(ModLibrary.Get<SoundBehavior>(ThudId)), Light: new(ModLibrary.Get<SoundBehavior>(LightId)),
            Heavy: new(ModLibrary.Get<SoundBehavior>(HeavyId)), Scrape: new(ModLibrary.Get<SoundBehavior>(ScrapeId))), _log);
        return _resolved = true;
    }

    // Sound never takes a frame down: the first fault silences the rovers until the next start.
    private static void Fault(Exception ex)
    {
        if (_fault != null) return;
        _fault = ex.ToString();
        ClearWorld();
        _log?.Invoke("rover sounds disabled: " + _fault);
    }

    /// <summary>A place on a craft against the listener, with the air it is heard through.</summary>
    private static SpatialAudio Place(RoverInstance rover, Vector3 body, Camera camera)
    {
        double3 at = camera.GetPositionEgo(rover.Vehicle) + new double3(body.X, body.Y, body.Z).Transform(rover.Vehicle.Body2Cce);
        // No velocity: our channels have Doppler off, as the camera's own motion would bend their pitch.
        return new SpatialAudio(at, double3.Zero, _air);
    }

    private static IChannel? Open(SoundBehavior? sound, in SpatialAudio at, float gain)
    {
        if (sound == null) return null;
        GameAudio.PlaySound(sound, at, out IChannel? channel, gain, startPaused: true);
        if (channel is ChannelWrapper wrapper) wrapper.Channel.TrySet3dDopplerLevel(0);
        return channel;
    }

    private static bool Alive(IChannel? channel) => channel is not null && (channel.IsPlaying() || channel.IsVirtual());

    // The game makes a filter for each channel and leaves it in the mixer when the channel ends: give ours back.
    private static void Close(ref IChannel? channel)
    {
        IChannel? old = channel;
        channel = null;
        if (old == null) return;
        try
        {
            old.Stop(stopImmediate: true);
            if (old is not ChannelWrapper wrapper) return;
            // The game would still write to the filter this frame.
            GameAudio.ActiveChannels.Remove(old);
            if (wrapper.MultibandEq.TryRelease() == Result.Ok) _released++;
            else _notReleased++;
        }
        catch (Exception) { _notReleased++; }
    }

    /// <summary>A running sound that starts when it is wanted, glides to its gain and pitch and ends after a quiet while.</summary>
    private struct Loop
    {
        private const float Quiet = .0006f, IdleSeconds = 2f, RetrySeconds = 1f;
        private IChannel? _channel;
        private SoundBehavior? _sound;
        private float _gain, _pitch, _idle, _retry;
        private bool _paused;

        public readonly float Gain => _gain;
        public readonly float Pitch => _pitch;
        public readonly bool Open => _channel != null;
        public readonly bool Sounding => _channel != null && !_paused;
        public readonly string? SoundId => _channel == null ? null : _sound?.Id;

        /// <param name="sound">Null while nothing is wanted: what runs fades out.</param>
        public void Frame(SoundBehavior? sound, SpatialAudio? at, float gain, float pitch, float dt)
        {
            bool wanted = gain > Quiet && at != null;
            _retry -= dt;
            // The voice serves another rover now, or the rover another motor: a channel plays one sound only.
            if (wanted && _channel != null && sound != _sound)
            {
                Close(ref _channel);
                _retry = 0;
            }
            if (_channel == null)
            {
                if (!wanted || _retry > 0) return;
                _channel = RoverSound.Open(sound, at!.Value, 0);
                _retry = RetrySeconds;
                if (_channel == null) return;
                _sound = sound;
                _loopStarts++;
                (_gain, _pitch, _idle, _paused) = (0, pitch, 0, true);
            }
            _gain = SoundMix.Toward(_gain, wanted ? gain : 0, dt, .06f);
            if (!wanted && _gain <= Quiet)
            {
                if (!_paused) _channel.SetPaused(_paused = true);
                _idle += dt;
                if (_idle > IdleSeconds) Close(ref _channel);
                return;
            }
            // Out of the mixer's hands (stolen, or the device changed): start again after a moment.
            if (!Alive(_channel)) { Close(ref _channel); return; }
            _idle = 0;
            if (wanted) _pitch = _paused ? pitch : SoundMix.Toward(_pitch, pitch, dt, .05f);
            if (at != null) _channel.SetSpatialAudio(at.Value);
            // The game's own pass, right after this one, sends both to the mixer.
            _channel.VolumeMultiplier = _gain;
            _channel.PitchMultiplier = _pitch;
            if (_paused) _channel.SetPaused(_paused = false);
        }

        public void Cut() => Close(ref _channel);
    }

    /// <summary>The running sounds of one of the nearest rovers: two motor loops a side, and scraping.</summary>
    private sealed class RoverVoice
    {
        /// <summary>The rover heard, and the last one heard while its loops fade.</summary>
        public RoverInstance? Owner, Last;
        private Loop _leftLow, _leftHigh, _rightLow, _rightHigh, _scrape;

        public bool Sounding => _leftLow.Sounding || _leftHigh.Sounding || _rightLow.Sounding || _rightHigh.Sounding || _scrape.Sounding;

        public int Frame(Camera camera, float dt)
        {
            if (Owner is { } rover)
            {
                RoverVoiceInput input = rover.Voice;
                Side(ref _leftLow, ref _leftHigh, input.Left, rover, camera, dt);
                Side(ref _rightLow, ref _rightHigh, input.Right, rover, camera, dt);
                float gain = SoundMix.ScrapeGain(input.Drag);
                if (gain > 0 || _scrape.Open)
                {
                    SpatialAudio at = Place(rover, input.DragAt, camera);
                    PartSound scrape = (input.Chassis ?? PartSounds.Standard).Scrape;
                    gain *= ScrapeLoudness * scrape.Volume * _settings.Impacts * SoundMix.WeightGain(input.Mass) * SoundMix.Distance(at.Distance(), SoundMix.HitRange);
                    _scrape.Frame(scrape.Sound, at, gain, SoundMix.ScrapePitch(input.Drag) * SoundMix.WeightPitch(input.Mass), dt);
                }
            }
            else
            {
                _leftLow.Frame(null, null, 0, 1, dt);
                _leftHigh.Frame(null, null, 0, 1, dt);
                _rightLow.Frame(null, null, 0, 1, dt);
                _rightHigh.Frame(null, null, 0, 1, dt);
                _scrape.Frame(null, null, 0, 1, dt);
            }
            return (_leftLow.Open ? 1 : 0) + (_leftHigh.Open ? 1 : 0) + (_rightLow.Open ? 1 : 0) + (_rightHigh.Open ? 1 : 0) + (_scrape.Open ? 1 : 0);
        }

        private static void Side(ref Loop low, ref Loop high, in MotorSide side, RoverInstance rover, Camera camera, float dt)
        {
            float gain = side.Motors == 0 ? 0 : MotorGain * _settings.Motors * SoundMix.Motor(side.Hz, side.Load);
            if (gain <= 0 && !low.Open && !high.Open) return;
            SpatialAudio at = Place(rover, side.At, camera);
            gain *= SoundMix.Distance(at.Distance(), SoundMix.MotorRange);
            var (lowShare, highShare) = SoundMix.Blend(side.Hz);
            PartSounds motor = PartSounds.For(side.Part);
            low.Frame(motor.Low.Sound, at, gain * lowShare * motor.Low.Volume, SoundMix.LowPitch(side.Hz, motor.Low.Note), dt);
            high.Frame(motor.High.Sound, at, gain * highShare * motor.High.Volume, SoundMix.HighPitch(side.Hz, motor.High.Note), dt);
        }

        public void Cut()
        {
            _leftLow.Cut();
            _leftHigh.Cut();
            _rightLow.Cut();
            _rightHigh.Cut();
            _scrape.Cut();
            Owner = Last = null;
        }

        public JsonObject State() => new()
        {
            ["rover"] = Owner?.Vehicle.Id, ["leftHz"] = Owner?.Voice.Left.Hz ?? 0, ["rightHz"] = Owner?.Voice.Right.Hz ?? 0,
            ["load"] = Owner is { } o ? (o.Voice.Left.Load + o.Voice.Right.Load) / 2 : 0, ["sounding"] = Sounding,
            ["motorGain"] = _leftLow.Gain + _leftHigh.Gain + _rightLow.Gain + _rightHigh.Gain,
            ["lowPitch"] = _leftLow.Pitch, ["highPitch"] = _leftHigh.Pitch, ["lowSound"] = _leftLow.SoundId,
            ["highSound"] = _leftHigh.SoundId, ["scrapeSound"] = _scrape.SoundId, ["scrapeGain"] = _scrape.Sounding ? _scrape.Gain : 0
        };
    }

    /// <summary>One hit, carried along by its craft until it has rung out.</summary>
    private struct Shot
    {
        private IChannel? _channel;
        private RoverInstance? _rover;
        private Vector3 _place;
        private float _age;
        public float Gain;
        public readonly bool Active => _channel != null;

        public void Start(SoundBehavior sound, RoverInstance rover, Vector3 place, in SpatialAudio at, float gain, float pitch)
        {
            _channel = Open(sound, at, gain);
            if (_channel == null) return;
            (_rover, _place, _age, Gain) = (rover, place, 0, gain);
            _channel.PitchMultiplier = pitch;
            _channel.UpdatePitch();
            _channel.SetPaused(false);
        }

        public bool Frame(Camera camera, bool running, float dt)
        {
            if (_channel == null) return false;
            if (running) _age += dt;
            // A part may name a loop for a hit: it must not ring for good.
            if (_age > MostShotSeconds || !Alive(_channel)) { Cut(); return false; }
            _channel.SetPaused(!running);
            if (running && _rover is { Vehicle.IsDisposed: false } rover) _channel.SetSpatialAudio(RoverSound.Place(rover, _place, camera));
            return true;
        }

        public void Cut()
        {
            Close(ref _channel);
            _rover = null;
            Gain = 0;
        }
    }

    internal static void ResetCounters()
    {
        _frames = _loopStarts = _thuds = _lights = _heavies = _dropped = _released = _notReleased = 0;
        _peakWheel = _peakChassis = _peakScrape = 0;
        _peakChannels = 0;
        _lastThud = _lastCrunch = null;
    }

    internal static JsonObject State()
    {
        var voices = new JsonArray();
        int loops = 0, shots = 0;
        foreach (RoverVoice voice in Running)
            if (voice.Owner != null) { voices.Add((JsonNode)voice.State()); loops++; }
        foreach (ref readonly Shot shot in Playing.AsSpan()) if (shot.Active) shots++;
        return new JsonObject
        {
            ["enabled"] = Enabled, ["fault"] = _fault, ["resolved"] = _resolved, ["motors"] = _settings.Motors, ["impacts"] = _settings.Impacts,
            ["airless"] = _settings.Airless, ["air"] = _air, ["frames"] = _frames, ["voices"] = voices, ["activeVoices"] = loops, ["activeHits"] = shots,
            ["peakChannels"] = _peakChannels, ["loopStarts"] = _loopStarts, ["thuds"] = _thuds, ["lightCrunches"] = _lights,
            ["heavyCrunches"] = _heavies, ["dropped"] = _dropped, ["peakWheelHit"] = _peakWheel, ["peakChassisHit"] = _peakChassis,
            ["peakScrape"] = _peakScrape, ["filtersReleased"] = _released, ["filtersKept"] = _notReleased,
            ["lastThud"] = _lastThud, ["lastCrunch"] = _lastCrunch, ["partSounds"] = PartSounds.State(),
            ["gameChannels"] = GameAudio.ActiveChannels.Count, ["profiler"] = Profile.Report(ProfileCpu, ProfileGpu)
        };
    }
}
