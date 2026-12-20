using System.Text.Json.Nodes;
using AgentBridge.Core;
using Brutal.Numerics;
using KSA;
using KSA.Rendering.Lighting;
using static AgentBridge.Game.GameAccess;

namespace AgentBridge.Game;

/// <summary>One named native subpart. Animation replaces its local XML pose, then the whole rig is placed.</summary>
internal sealed class StudioMotion
{
    private readonly double4x4 _local, _parent;
    private readonly KeyframeAnimationData? _clip;
    private readonly KeyframeAnimationData.AnimatedPart? _track;
    internal string? Key { get; }
    internal bool Animated => _track != null;

    internal StudioMotion(CommandContext c, string directory, Dictionary<string, KeyframeAnimationData> clips)
    {
        Key = c.Str("key");
        _local = Transform(c);
        _parent = c.Node("parent") is { } parent ? Transform(new CommandContext(c.Method, parent.AsObject())) : double4x4.Identity;
        if (c.Str("animation") is not { } source) return;
        if (string.IsNullOrEmpty(Key)) throw CommandContext.Invalid("key", "the animation's subpart key");
        string path = Path.GetFullPath(source, directory);
        if (!clips.TryGetValue(path, out _clip))
        {
            var file = new KeyframeAnimationData.Template { LocalPath = Path.GetFileName(path) };
            file.OnDataLoad(new KSA.Mod { DirectoryPath = Path.GetDirectoryName(path)! });
            try
            {
                file.Load();
                _clip = file.GetInstance();
                if (!(_clip.Duration > 0 && float.IsFinite(_clip.Duration)) || _clip.PartLookup.Count == 0)
                    throw new InvalidDataException($"Expected a native subpart keyframe clip in {path}.");
                clips.Add(path, _clip);
            }
            finally
            {
                // KSA registers even partially loaded clips globally. This instance belongs to the scene.
                KeyframeAnimationData.InstanceLookup.TryRemove(file, out _);
            }
        }
        if (!_clip.PartLookup.TryGetValue(Key, out _track))
            throw new InvalidDataException($"No native animation track for '{Key}' in {path}.");
    }

    internal static double4x4 Transform(CommandContext c)
    {
        var pos = ToDouble3(c.Vec3("position") ?? default);
        var rot = ToDouble3(c.Vec3("rotation") ?? default);
        double3 scale;
        if (c.Node("scale") is JsonArray)
            scale = ToDouble3(c.Vec3("scale")!.Value);
        else
        {
            double uniform = c.Num("scale", 1);
            scale = new double3(uniform, uniform, uniform);
        }
        if (!(scale.X is > 0 and <= 1000 && scale.Y is > 0 and <= 1000 && scale.Z is > 0 and <= 1000 && pos.Length() < 1e6 && rot.Length() < 1e6))
            throw new InvalidDataException("Expected a finite transform with a positive scale up to 1000.");
        return double4x4.CreateScale(scale) * double4x4.CreateFromQuaternion(
            QuaternionEx.CreateFromXyzRadians(rot * (Math.PI / 180))) * double4x4.CreateTranslation(pos);
    }

    internal double4x4 Sample(double phase, double elapsed)
    {
        if (_clip == null || _track == null) return _local * _parent;
        double time = phase * _clip.Duration;
        if (elapsed > 0) time = (time + elapsed) % _clip.Duration;
        return double4x4.Unpack(_clip.EvaluateWorldMatrix(_track, time)) * _parent;
    }
}

internal sealed class StudioLight
{
    private readonly StudioMotion _mount;
    private readonly double4x4 _local;
    private readonly float3 _color;
    private readonly float _range, _intensity, _outer, _inner;
    private readonly ELightFlags _flags;
    internal bool Spot { get; }

    internal StudioLight(JsonObject args, string directory, Dictionary<string, KeyframeAnimationData> clips)
    {
        var c = new CommandContext("studio.load", args);
        _mount = new StudioMotion(new CommandContext(c.Method, args["mount"]?.AsObject() ?? []), directory, clips);
        _local = StudioMotion.Transform(c);
        Spot = c.RequireStr("type").ToLowerInvariant() switch
        {
            "spot" => true, "point" => false, _ => throw CommandContext.Invalid("type", "Point or Spot")
        };
        _color = Color(c, "color");
        _range = (float)c.Num("range", 1);
        _intensity = (float)c.Num("intensity", 1);
        _inner = (float)Radians(c.Num("innerAngle", 22.5));
        _outer = (float)Radians(c.Num("outerAngle", 45));
        if (!(_range is > 0 and <= 1e6f && _intensity is >= 0 and <= 1e9f &&
              _inner >= 0 && _outer >= _inner && _outer is > 0 and < (float)(Math.PI * 0.5)))
            throw new InvalidDataException("Invalid light. Use positive range, nonnegative intensity and 0 ≤ innerAngle ≤ outerAngle < 90 degrees.");
        if (c.Flag("shadows", true)) _flags = ELightFlags.CastsShadows | ELightFlags.SoftShadows;
    }

    internal static float3 Color(CommandContext c, string name)
    {
        var rgb = ToDouble3(c.Vec3(name) ?? (1, 1, 1));
        if (!(rgb.X is >= 0 and <= 1 && rgb.Y is >= 0 and <= 1 && rgb.Z is >= 0 and <= 1))
            throw CommandContext.Invalid(name, "RGB components from 0 to 1");
        return float3.Pack(rgb);
    }

    internal Light Evaluate(StudioView view, double elapsed, in double4x4 toEgo)
    {
        // Mirror LightModule.UpdateRenderData. Local +X is the cone axis and angles are half angles.
        var matrix = _local * _mount.Sample(view.Phase, elapsed) * toEgo;
        var origin = double3.Transform(double3.Zero, matrix);
        var rgb = _color * view.LightColor;
        var intensity = _intensity * view.LightScale;
        var flags = view.LightShadows ? _flags : ELightFlags.None;
        return Spot
            ? Light.CreateSpotLight(origin, double3.TransformNormal(double3.UnitX, matrix).Normalized(),
                _range, _outer, _inner, rgb, intensity, flags)
            : Light.CreatePointLight(origin, _range, rgb, intensity, flags);
    }
}
