using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Brutal.Numerics;
using KSA;
using RenderCore;
using RenderCore.Animation;

namespace MeowSci.KittenAnimationsLib;

/// <summary>Baked local transforms. Each catalog binds once to its own live rig.</summary>
internal sealed class BlenderClip : IOneShot
{
    private readonly TransformTRS[] _rest;
    private readonly Dictionary<int, TransformTRS[]> _tracks = new();
    public float AnimLength { get; }
    public float LastSample { get; private set; }

    public BlenderClip(Stream stream, Skeleton rig)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("EVA1"u8))
            throw new InvalidDataException("Expected an EVA1 clip.");
        int tracks = reader.ReadInt32(), frames = reader.ReadInt32();
        AnimLength = reader.ReadSingle();
        if (tracks < 1 || tracks >= rig.BoneCount || frames is < 2 or > 18001
            || !float.IsFinite(AnimLength) || AnimLength <= 0 || AnimLength > 3600
            || (long)frames * tracks * 40 > stream.Length - stream.Position)
            throw new InvalidDataException("Invalid track count, sample count or duration.");

        var names = rig.BoneNames ?? throw new InvalidDataException("Missing bone names.");
        var rest = rig.DefaultLocalPose ?? throw new InvalidDataException("Missing default pose.");
        _rest = new TransformTRS[rig.BoneCount];
        for (int i = 0; i < _rest.Length; i++)
            _rest[i] = TransformTRS.FromMatrix(rest[i]);

        string Name() => Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadByte()));
        for (int i = 0; i < tracks; i++)
        {
            string name = Name(), parent = Name();
            int bone = names.IndexOf(name);
            if (bone <= 0 || names[rig.GetBoneInfo(bone).ParentIndex] != parent || _tracks.ContainsKey(bone))
                throw new InvalidDataException($"Unknown, mismatched or repeated joint {parent}/{name}.");
            var keys = new TransformTRS[frames];
            _tracks.Add(bone, keys);
            for (int j = 0; j < frames; j++)
                keys[j] = ReadKey(reader);
        }
        if (stream.Position != stream.Length) throw new InvalidDataException("Trailing clip data.");
    }

    private static TransformTRS ReadKey(BinaryReader reader)
    {
        float Next()
        {
            float n = reader.ReadSingle();
            return float.IsFinite(n) && MathF.Abs(n) < 100000 ? n : throw new InvalidDataException("Invalid transform.");
        }
        var p = new float3(Next(), Next(), Next());
        float x = Next(), y = Next(), z = Next(), w = Next();
        var s = new float3(Next(), Next(), Next());
        if (MathF.Abs(x*x + y*y + z*z + w*w - 1) > 0.001f || s.X <= 0 || s.Y <= 0 || s.Z <= 0)
            throw new InvalidDataException("Invalid quaternion or scale.");
        return new TransformTRS { Translation = p, Rotation = new floatQuat(x, y, z, w), Scale = s };
    }

    public void Sample(float time, Span<TransformTRS> output)
    {
        LastSample = Math.Clamp(time, 0, AnimLength);
        _rest.AsSpan().CopyTo(output);
        foreach (var (bone, keys) in _tracks)
        {
            float cursor = LastSample / AnimLength * (keys.Length - 1);
            int index = Math.Min((int)cursor, keys.Length - 2);
            output[bone] = TransformTRS.Lerp(keys[index], keys[index + 1], cursor - index);
        }
    }
}
