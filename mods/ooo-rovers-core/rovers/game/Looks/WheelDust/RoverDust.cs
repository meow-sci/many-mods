using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using KSA.Rendering.Particles;

namespace MeowSci.OutOfOptions.Rovers;

internal sealed record DustSettings(bool Enabled = true, float Amount = 1f, float Size = 1f, float Kick = 1f,
    float Lifetime = 1f, float Opacity = 1f, bool Haze = true);

/// <summary>Optional nearby wheel dust. One native continuous CCF emitter per visible layer, shared by all wheels.
/// Samples are copied on the main thread with the solver workers idle. Native particles survive camera/vehicle motion.</summary>
internal static class RoverDust
{
    private const int MaxSamples = 64, GritLimit = 192, HazeLimit = 208;
    private const double ViewRange = 120, AnchorRange = 180;
    private static string SettingsPath => Path.Combine(KSA.Constants.DocumentsFolderPath, "ooo-rovers-core", "wheel-dust.json");
    private static DustSettings _settings = new();
    private static Action<string>? _log;
    private static bool _installed;
    private static string? _fault;
    private static CelestialSystem? _world;
    private static Celestial? _cameraBody;
    private static double3 _eye;
    private static ParticleEmitterReference? _gritReference, _hazeReference;
    private static Sample[]? _samples;
    private static Stream[]? _streams;
    private static int _count;
    private static float _total, _stepSeconds;
    private static double _now;
    private static long _emitted, _started, _sampledFrames, _rejected;
    private static float _lastRate, _peakSlip;
    internal static DustSettings Settings => _settings;
    internal static bool Enabled => _installed && _settings.Enabled && _settings.Amount > 0 && _fault == null;
    internal static Celestial? CameraBody => _cameraBody;

    internal readonly record struct Sample(double3 Point, double3 Normal, double3 Direction, double3 Across,
        float Width, float RelativeSlip, float Tread, float AlongKick, float Activity, float Weight);

    internal static void Start(Action<string> log)
    {
        _log = log;
        _installed = true;
        _fault = null;
        _settings = new();
        try
        {
            _settings = File.Exists(SettingsPath) ? Clamp(JsonSerializer.Deserialize<DustSettings>(File.ReadAllText(SettingsPath)) ?? new()) : new();
        }
        catch (Exception ex) { log("wheel dust settings: " + ex.Message); }
    }

    internal static void Stop()
    {
        ClearWorld();
        _installed = false;
        _log = null;
        _streams = null;
        _samples = null;
        _gritReference = _hazeReference = null;
    }

    private static float Bounded(float value, float fallback, float min, float max) =>
        float.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

    private static DustSettings Clamp(DustSettings value) => value with
    {
        Amount = Bounded(value.Amount, 1, 0, 2), Size = Bounded(value.Size, 1, .5f, 1.75f),
        Kick = Bounded(value.Kick, 1, .5f, 2), Lifetime = Bounded(value.Lifetime, 1, .5f, 1.5f),
        Opacity = Bounded(value.Opacity, 1, .2f, 2)
    };

    internal static void Set(DustSettings value, bool persist)
    {
        _settings = Clamp(value);
        if (!Enabled) ClearWorld();
        else if (!_settings.Haze && _streams != null)
            foreach (Stream stream in _streams) if (stream.Haze) stream.Release();
        if (!persist) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(_settings));
        }
        catch (Exception ex) { _log?.Invoke("wheel dust settings: " + ex.Message); }
    }

    internal static void ClearWorld()
    {
        if (_streams != null)
            foreach (Stream stream in _streams) stream.Release();
        _cameraBody = null;
        _world = null;
        _count = 0;
        _total = _lastRate = 0;
    }

    internal static void BeforeGameDispose() => ClearWorld();

    internal static bool BeginFrame()
    {
        try
        {
            _count = 0;
            _total = _lastRate = 0;
            if (Program.EditorFlag || !GameSettings.Current.Graphics.Particles || Universe.CurrentSystem == null)
            { ClearWorld(); return false; }
            if (_world != Universe.CurrentSystem) { ClearWorld(); _world = Universe.CurrentSystem; }
            Camera camera = Program.MainViewport.GetCamera();
            if (camera.GetEffectiveNearbyCelestial() is not { } body)
            { ClearWorld(); return false; }
            if (_cameraBody != null && _cameraBody != body) ClearWorld();
            _world = Universe.CurrentSystem;
            _cameraBody = body;
            _eye = (-camera.GetPositionEgo(body)).Transform(body.GetCcf2Cce().Inverse());
            _now = Universe.GetElapsedTime().Seconds();
            _stepSeconds = Math.Clamp((float)Universe.GetNextSimStep().DeltaTime, 0, .05f);
            _samples ??= new Sample[MaxSamples];
            _streams ??= [new Stream(false), new Stream(false), new Stream(true), new Stream(true)];
            _sampledFrames++;
            return true;
        }
        catch (Exception ex) { Fault(ex); return false; }
    }

    internal static void SampleRover(RoverInstance rover)
    {
        try { rover.SampleWheelDust(); }
        catch (Exception ex) { Fault(ex); }
    }

    internal static void Add(Sample sample)
    {
        if (_samples == null || _count >= MaxSamples || (sample.Point - _eye).LengthSquared() > ViewRange * ViewRange)
        { _rejected++; return; }
        _samples[_count++] = sample;
        _total += sample.Weight;
        _peakSlip = Math.Max(_peakSlip, Math.Abs(sample.RelativeSlip));
    }

    internal static void EndFrame()
    {
        if (!Enabled || _streams == null || _cameraBody == null) return;
        try
        {
            bool air = _cameraBody.GetAtmosphereReference() != null;
            // Each layer owns at most one running emitter plus one draining tail. No emitter is created per wheel.
            StepLayer(false, air, _total * _settings.Amount);
            StepLayer(true, air, _settings.Haze ? _total * _settings.Amount * (air ? 1.35f : .94f) : 0);
        }
        catch (Exception ex) { Fault(ex); }
    }

    private static void StepLayer(bool haze, bool air, float rate)
    {
        Stream? current = null, free = null;
        foreach (Stream stream in _streams!)
        {
            if (stream.Haze != haze) continue;
            stream.Reap();
            if (!stream.Owned) free ??= stream;
            else if (stream.Running) current = stream;
        }
        if (current != null && rate > 0 && (_samples![0].Point - current.Anchor).LengthSquared() > AnchorRange * AnchorRange)
        { current.Drain(); current = null; }
        if (rate <= 0 || _count == 0)
        {
            current?.Idle(_now);
            return;
        }
        if (current == null && free != null)
        {
            var reference = haze ? _hazeReference ??= CreateReference(true) : _gritReference ??= CreateReference(false);
            if (free.TryStart(_cameraBody!, _samples![0].Point, reference, air)) current = free;
        }
        if (current == null) return;
        current.SetRate(rate, _now);
        _lastRate += current.Rate;
    }

    private static ParticleEmitterReference CreateReference(bool haze)
    {
        var impact = ModLibrary.Get<ParticleEmitterReference>("PlanetImpact");
        var mesh = haze ? impact.ParticleEmitters[0]?.Value?.Mesh : impact.Mesh;
        if (mesh?.Value is null || (!haze && impact.Material?.Value is null))
            throw new InvalidOperationException("Native dust particle mesh or material unavailable.");
        var reference = new ParticleEmitterReference
        {
            Mesh = mesh, MaxParticles = new IntegerReference(haze ? HazeLimit : GritLimit), SpawnMode = EmitterSpawnMode.Endless,
            Renderer = haze ? ParticleEmitterReference.ParticleRenderer.Volumetric : ParticleEmitterReference.ParticleRenderer.PlanetColor,
            Material = haze ? null : impact.Material,
            Updaters = new List<ParticleEmitterReference.ParticleUpdater?>
            {
                ParticleEmitterReference.ParticleUpdater.SimpleMovement,
                ParticleEmitterReference.ParticleUpdater.LifetimeEnvelope,
                ParticleEmitterReference.ParticleUpdater.Age
            },
            Density = haze ? 1.36f : 2600f, Drag = haze ? 2.8f : .25f,
            InheritVelocity = new BoolReference(false), VehicleIsParent = new BoolReference(false), EmitterRelative = new BoolReference(false),
            ParticleLifespan = new Vector2Reference(new float2(.3f, 1.5f)),
            ParticleSize = new Vector2Reference(new float2(.004f, .14f)),
            ScaleEnvelope = haze ? null : new ParticleEnvelopeStops { Start = 1f, Peak = 1f, PeakAt = .75f, End = 0f }
        };
        reference.Updaters.Insert(2, ParticleEmitterReference.ParticleUpdater.ModelMatrix);
        if (haze)
        {
            reference.Updaters[1] = ParticleEmitterReference.ParticleUpdater.GrowOverLifetime;
            reference.EmitterExtra = new Vector4Reference(new float4(.1f, 0f, 0f, 1.35f));
        }
        return reference;
    }

    private static void Fault(Exception ex)
    {
        if (_fault != null) return;
        _fault = ex.ToString();
        ClearWorld();
        _log?.Invoke("wheel dust disabled: " + _fault);
    }

    private sealed class Stream(bool haze)
    {
        private Celestial? _body;
        private ParticleEmitter<ParticleUpdateData, ParticleRenderData>.Handle _handle;
        private bool _air;
        private double _lastSample;
        private uint _random = 0xA129F3u;
        private float _sourcePhase;
        public bool Haze { get; } = haze;
        public bool Owned => _body != null;
        public bool Running { get; private set; }
        public double3 Anchor { get; private set; }
        public float Rate { get; private set; }
        public int Particles => _handle.TryGet()?.ActiveParticles ?? 0;

        public bool TryStart(Celestial body, double3 point, ParticleEmitterReference reference, bool air)
        {
            var system = Program.Instance?.ParticleSystem;
            if (system == null || !system.EmitterPool.Get(1, out var acquired)) return false;
            var emitter = acquired[0];
            try
            {
                system.InitializeEmitter(emitter, reference);
                _body = body;
                _air = air;
                Anchor = point;
                emitter.Context.Astronomical = body;
                emitter.Context.Vehicle = null;
                emitter.Context.Part = null;
                emitter.Origin = new BubbleOrigin { Parent = body, Time = Universe.GetElapsedTime(), BubFrame = BubbleFrame.Ccf,
                    PositionBub = Anchor, VelocityBub = double3.Zero };
                emitter.LocalOffset = float4x4.Identity;
                emitter.SpawnRate = 0;
                emitter.ParticleInfo.ParticleSpawnLogic = Spawn;
                _handle = emitter.CreateHandle();
                body.AddEmitter(_handle);
                Running = true;
                _started++;
                return true;
            }
            catch { emitter.Kill(); Release(); throw; }
        }

        public void SetRate(float rate, double now)
        {
            if (_handle.TryGet() is not { } emitter) return;
            // Never fill the native ring faster than its oldest grains can expire, including reduced ParticleQuality.
            float life = (Haze ? (_air ? 1.05f : .75f) : _air ? .78f : 1.45f) * _settings.Lifetime;
            Rate = Math.Min(rate, .8f * emitter.MaximumParticleCount / Math.Max(.15f, life));
            emitter.SpawnRate = Rate;
            emitter.Opacity = Haze ? (_air ? 13.5f : 7.2f) * _settings.Opacity : 1f;
            _lastSample = now;
        }

        public void Idle(double now)
        {
            if (_handle.TryGet() is not { } emitter) return;
            Rate = emitter.SpawnRate = 0;
            if (now - _lastSample > .28) Drain();
        }

        public void Drain()
        {
            Running = false;
            Rate = 0;
            _handle.TryGet()?.ForceSpawningComplete();
        }

        public void Reap()
        {
            if (_body != null && !_handle.IsValid) { _body.RemoveEmitter(_handle); _body = null; Running = false; Rate = 0; }
        }

        public void Release()
        {
            if (_body == null) return;
            if (_handle.TryGet() is { } emitter) { emitter.Opacity = 0; emitter.Kill(); }
            _body.RemoveEmitter(_handle);
            _body = null;
            Running = false;
            Rate = 0;
        }

        private float Rand()
        {
            _random ^= _random << 13; _random ^= _random >> 17; _random ^= _random << 5;
            return (_random >> 8) * (1f / 16777216f);
        }

        private ParticleUpdateData? Spawn(ParticleEmitter<ParticleUpdateData, ParticleRenderData> emitter)
        {
            // Native update follows the main-thread sample pass. No callback can run on a disabled/retiring emitter.
            // This guard handles a world or graphics change between the two passes without creating a ghost particle.
            if (!Running || _count == 0 || _samples == null) return null;
            // Advance through the weighted wheel intervals by the golden ratio to avoid
            // runs of identical random picks leaving gaps along a fast-moving tread.
            _sourcePhase += .618034f;
            if (_sourcePhase >= 1f) _sourcePhase -= 1f;
            float target = _sourcePhase * _total;
            int i = 0;
            while (i < _count - 1 && (target -= _samples[i].Weight) > 0) i++;
            ref readonly Sample s = ref _samples[i];
            float activity = Math.Min(s.Activity, 6f), kick = _settings.Kick;
            float spray = Math.Clamp(.14f * activity + .012f * s.Tread, 0, 1);
            float sideways = (Rand() * 2 - 1) * (.14f + (Haze ? .56f : 1.2f) * spray);
            float variation = Haze && _air ? .87f + Rand() * .26f : .65f + Rand() * .70f;
            float speed = (.10f * s.Tread + .47f * activity + .18f) * variation * kick;
            float lift = Haze ? (_air ? .48f + .79f * spray : .26f + .58f * spray) + Rand() * .42f : _air
                ? (.55f + 1.14f * spray + Rand() * .9f) : (.22f + .72f * spray + Rand() * .52f);
            lift *= kick;
            double3 position = s.Point - Anchor + s.Normal * (.018f + Rand() * .025f)
                + s.Across * ((Rand() - .5f) * s.Width * .8f) + s.Direction * (.03f + Rand() * .065f);
            // Spread births back along the rolling path within this frame. The wheel can spin
            // in place, so use signed travel instead of tread speed and cap the offset at warp.
            position -= s.Direction * (Math.Clamp(s.AlongKick * _stepSeconds, -.45f, .45f) * Rand());
            double3 velocity = s.Direction * speed + s.Across * (sideways * kick) + s.Normal * lift;
            float life = Haze ? (_air ? .65f : .35f) + Rand() * .40f : _air ? .25f + Rand() * .46f : Math.Clamp(1.20f * lift, .38f, 1.45f);
            if (!Haze && !_air) life = Math.Min(life, 1.45f);
            life *= _settings.Lifetime;
            float size = Haze ? Math.Clamp(s.Width * (.64f + Rand() * .38f), .13f, _air ? .27f : .16f)
                    * (1f + (_air ? .33f : .13f) * spray)
                : Math.Clamp(s.Width * (.0025f + Rand() * .004f), .0008f, .0023f);
            var p = ParticleUpdateData.Create(Float(position), life, size * _settings.Size);
            if (Haze) p.Position += Float(s.Normal * (_air ? .11 : .055));
            p.Velocity = Float(velocity);
            float tint = .84f + Rand() * .32f;
            bool mars = _body?.Id == "Mars";
            p.Color = Haze ? (mars ? new float4(.48f, .23f, .11f, 1) : (_air ? new float4(.38f, .28f, .17f, 1) : new float4(.26f, .25f, .24f, 1)))
                : _air ? (mars ? new float4(.30f, .13f, .07f, 1) : new float4(.23f, .15f, .085f, 1)) : new float4(.11f, .10f, .095f, 1);
            p.Color.X *= tint; p.Color.Y *= tint; p.Color.Z *= tint;
            if (!Haze) p.AngularVelocity = new float3(Rand() * 5, Rand() * 5, Rand() * 5);
            _emitted++;
            return p;
        }
    }

    private static float3 Float(double3 p) => new((float)p.X, (float)p.Y, (float)p.Z);

    internal static void ResetCounters() => (_emitted, _started, _sampledFrames, _rejected, _peakSlip) = (0, 0, 0, 0, 0);
    internal static JsonObject State()
    {
        int emitters = 0, particles = 0;
        if (_streams != null) foreach (Stream stream in _streams) if (stream.Owned) { emitters++; particles += stream.Particles; }
        return new JsonObject { ["enabled"] = Enabled, ["amount"] = _settings.Amount, ["haze"] = _settings.Haze,
            ["activeEmitters"] = emitters, ["particleSlots"] = particles, ["emitted"] = _emitted, ["started"] = _started,
            ["sampledFrames"] = _sampledFrames, ["rejected"] = _rejected, ["samples"] = _count,
            ["rate"] = _lastRate, ["peakSlip"] = _peakSlip, ["body"] = _cameraBody?.Id, ["fault"] = _fault };
    }
}
