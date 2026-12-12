using System;
using Brutal.Numerics;
using KSA;

namespace MeowSci.ThugLife;

/// <summary>
/// The tuned pose that drops a pair of sunglasses onto an EVA kitten's face (unscience's one-click "animate thug"
/// button, Spacecat Spiff's "Thug Life" toggle). Values are in the anchor part's local frame (the kitten's root
/// part, its MMU backpack), the same frame unscience's manual create form uses, so the preset and hand-tuning
/// stay interchangeable.
/// </summary>
internal static class KittenGlassesPreset
{
    /// <summary>Where unscience's slide begins: off the face, along the anchor part's -Z.</summary>
    public static readonly float3 StartPosition = new(0.251f, 0f, -2f);

    /// <summary>Where the glasses come to rest.</summary>
    public static readonly float3 EndPosition = new(0.251f, 0f, -0.761f);

    /// <summary>Pitch/yaw/roll, degrees. Fixed — the preset does not tune rotation.</summary>
    public static readonly float3 Rotation = new(-90f, 0f, 90f);

    /// <summary>Quad width in meters.</summary>
    public const float Width = 0.975f;

    /// <summary>Quad height in meters.</summary>
    public const float Height = 0.2f;

    /// <summary>Slide duration in seconds, on and off (ease-out, <see cref="ThugLifeSlide"/>).</summary>
    public const float SlideSeconds = 1.2f;

    /// <summary>How far along the slide axis <see cref="OffscreenPoint"/> looks before giving up.</summary>
    public const float MaxSlideDistance = 50f;

    private const float OffscreenStep = 0.25f;

    /// <summary>
    /// True when <paramref name="vehicle"/> is a kitten on EVA. Seated kittens are not
    /// vehicles and so never appear in a target list.
    /// </summary>
    public static bool IsKitten(Vehicle? vehicle) => vehicle is KittenEva;

    /// <summary>The part the pose is tuned in: the kitten's root part (its MMU backpack).</summary>
    public static Part Anchor(KittenEva kitten) => kitten.Parts.Root;

    /// <summary>A pair in the preset pose at <paramref name="start"/>, sliding onto the face.</summary>
    public static ThugLifeEntry CreateEntry(Vehicle kitten, Part anchor, float3 start) => new()
    {
        Vehicle = kitten,
        Part = anchor,
        Position = start,
        Rotation = Rotation,
        Width = Width,
        Height = Height,
        Visible = true,
        Slide = new ThugLifeSlide(start, EndPosition, SlideSeconds),
    };

    /// <summary>
    /// The first point on the slide axis (from <see cref="EndPosition"/> through <see cref="StartPosition"/> and
    /// on, never nearer than <see cref="StartPosition"/>) where the whole quad is outside
    /// <paramref name="camera"/>'s view, looked up in 0.25 m steps; <see cref="MaxSlideDistance"/> along the axis
    /// if the view never loses it. <see cref="StartPosition"/> when there is no camera. The point is in the
    /// part's frame, so it rides along with the kitten; it is measured once, when a slide starts.
    /// </summary>
    public static float3 OffscreenPoint(Vehicle kitten, Part anchor, Camera? camera)
    {
        float3 axis = StartPosition - EndPosition;
        float baseDistance = MathF.Sqrt(axis.X * axis.X + axis.Y * axis.Y + axis.Z * axis.Z);
        float3 direction = axis * (1f / baseDistance);
        if (camera == null || !ThugLifeQuadRenderer.TryComputePartEgo(kitten, anchor, camera, out float4x4 partEgo))
            return StartPosition;

        for (float d = baseDistance; d < MaxSlideDistance; d += OffscreenStep)
        {
            float3 point = EndPosition + direction * d;
            if (IsOffscreen(ThugLifeQuadRenderer.ComposeModel(partEgo, point, Rotation, Width, Height), camera))
                return point;
        }
        return EndPosition + direction * MaxSlideDistance;
    }

    /// <summary>True when all four corners of the unit quad lie outside one and the same clip plane.</summary>
    private static bool IsOffscreen(in float4x4 model, Camera camera)
    {
        bool left = true, right = true, below = true, above = true, behind = true;
        for (int i = 0; i < 4; i++)
        {
            var corner = new float3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, 0f);
            float4 clip = camera.EgoToClip(float3.Transform(corner, model));
            left &= clip.X < -clip.W;
            right &= clip.X > clip.W;
            below &= clip.Y < -clip.W;
            above &= clip.Y > clip.W;
            behind &= clip.W <= 0f;
        }
        return left || right || below || above || behind;
    }
}
