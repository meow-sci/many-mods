using Brutal.Numerics;
using Core;
using KSA;
using KSA.Rendering;
using KSA.Rendering.Lighting;
using RenderCore;
using RenderCore.Systems;

namespace MeowSci.DancePartyLib;

/// <summary>Two rigid meshes on the same timeline as the approved Neat armature Action.</summary>
internal sealed class NeatCamera : IDisposable
{
    private readonly record struct Key(TransformTRS Body, float3 Button, float Energy);
    private readonly Key[] _keys;
    private readonly float _sampleRate;
    private readonly float3 _lamp, _color;
    private readonly StaticMeshRenderable _body, _button;
    private float4x4 _pose, _shutter;
    private float _energy;
    private int _previous;
    public bool Visible { get; private set; }
    public int Flashes { get; private set; }

    public NeatCamera(float duration)
    {
        using var stream = typeof(NeatCamera).Assembly.GetManifestResourceStream("Neat.prop")
            ?? throw new FileNotFoundException("Missing Neat.prop");
        using var reader = new BinaryReader(stream);
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("CAM1"u8))
            throw new InvalidDataException("Expected a CAM1 camera track.");
        int count = reader.ReadInt32();
        if (count < 2 || reader.ReadSingle() != duration || stream.Length != 36 + 48L * count)
            throw new InvalidDataException("Camera track does not match Neat.");
        _sampleRate = (count - 1) / duration;
        float3 Vector() => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        _lamp = Vector();
        _color = Vector();
        _keys = new Key[count];
        for (int i = 0; i < count; i++)
        {
            var pose = new TransformTRS
            {
                Translation = Vector(),
                Rotation = new floatQuat(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
                Scale = float3.One * reader.ReadSingle()
            };
            _keys[i] = new Key(pose, Vector(), reader.ReadSingle());
        }

        var system = Program.Instance.SuperMeshRenderSystem;
        StaticMeshRenderable Load(string id) =>
            new(system.MeshRendererStaticPbr, new AssetName(id), system.MeshRendererStaticPrePass);
        _body = Load("DanceParty_Camera");
        try { _button = Load("DanceParty_Shutter"); }
        catch { _body.Dispose(); throw; }
    }

    public void Sample(float phase)
    {
        float cursor = Math.Min(phase * _sampleRate, _keys.Length - 1);
        int frame = (int)cursor;
        int next = Math.Min(frame + 1, _keys.Length - 1);
        float t = cursor - frame;
        var pose = TransformTRS.Lerp(_keys[frame].Body, _keys[next].Body, t);
        Visible = pose.Scale.X > .001f;
        _pose = pose.CreateMatrix();
        _shutter = float4x4.CreateTranslation(float3.Lerp(_keys[frame].Button, _keys[next].Button, t));

        // Sample the flash on its leading edge. Keep a missed pulse for one draw
        // when a slow frame steps across the entire shutter press.
        _energy = _keys[frame].Energy;
        for (int i = frame < _previous ? 1 : _previous + 1; i <= frame; i++)
        {
            if (_keys[i].Energy > 0 && _keys[i - 1].Energy == 0)
            {
                Flashes++;
                if (Visible) _energy = _keys[i].Energy;
            }
        }
        _previous = frame;
    }

    public void Draw(float4x4 model, ViewHandle view)
    {
        if (!Visible) return;
        _body.Transform = _pose * model;
        _button.Transform = _shutter * _body.Transform;
        _body.Draw(view);
        _button.Draw(view);
    }

    // KSA collects lights before RenderViewport draws EVA kittens. Mirror
    // KittenRenderable.ModelToBodyMatrix and KittenEva's COM correction here.
    public void SubmitFlash(KittenEva owner, float scale)
    {
        if (!Visible || _energy <= 0) return;
        var modelToAssembly = float4x4.CreateScale(scale) * float4x4.CreateRotationX(-MathF.PI / 2)
            * float4x4.CreateRotationZ(-MathF.PI / 2);
        var offset = float3.Transform(_lamp, _pose * modelToAssembly) - owner.CenterOfMassAsmbF;
        foreach (var viewport in ViewportRegistry.Views)
        {
            if (!viewport.Visible || viewport.LightMode == ViewportLightMode.None ||
                owner.GetWorldMatrix(viewport.GetCamera()) is not { } world) continue;
            var position = double3.Unpack(float3.Transform(offset, world));
            // Blender watts are far brighter in KSA. Confine the pulse to the gloves and visor.
            var flash = Light.CreatePointLight(position, .45f, _color, _energy * .012f);
            Program.LightSystem.CreateLightInstance(flash, viewport);
        }
    }

    public void Dispose()
    {
        _button.Dispose();
        _body.Dispose();
    }
}
