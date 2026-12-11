using System;
using Brutal.Numerics;

namespace MeowSci.ProjectedDecals;

/// <summary>
/// Per-frame composition of a decal's <b>decal space</b>, the <c>[-0.5, 0.5]³</c> cube the fragment
/// shader projects the reconstructed scene position into: x = width (right), y = height ("up" in
/// the PNG), z = the outward surface normal, scaled by (width, height, depth) metres.
/// </summary>
/// <remarks>
/// <para>The matrix is composed <c>S · R · T · parent</c> in KSA's row-vector convention
/// (<c>v * M</c>), so reading it left to right is the order the operations happen in.</para>
/// <para><b>Recompose every frame.</b> Ego space is camera-relative: nothing derived here may be
/// cached across frames. Store the anchor in a part's local frame and pass that part's
/// <c>MatrixAsmb2Ego</c> as the parent.</para>
/// <para><b>Precision.</b> All of it is double, including the inverse; only the final rows are
/// packed to float. Inverting the packed float matrix instead loses the surface point to
/// cancellation at kilometre distances.</para>
/// </remarks>
internal static class DecalFrame
{
    private const double Deg2Rad = Math.PI / 180.0;

    // Below this the "up" reference is parallel to the decal normal and its projection onto the
    // tangent plane is numerical noise, so the fallback reference is used instead.
    private const double DegenerateUp = 1e-9;

    /// <summary>
    /// A decal lying on a surface point: centred on <paramref name="position"/>, its +z along
    /// <paramref name="normal"/>, its +y ("PNG up") along <paramref name="upHint"/> projected onto
    /// the tangent plane and then turned by <paramref name="rollDeg"/> about the normal. All three
    /// vectors are in the parent frame that <paramref name="parentToEgo"/> takes to ego.
    /// </summary>
    /// <param name="upHint">The direction the image's top should face; when it is parallel to the
    /// normal (or zero), the parent's +Y, then +X, stand in.</param>
    /// <returns>False when the frame is degenerate or non-finite; the caller skips the decal.</returns>
    internal static bool TryComposeOnSurface(double3 position, double3 normal, double3 upHint, double rollDeg,
        double width, double height, double depth, in double4x4 parentToEgo, out DecalDraw draw)
    {
        draw = default;
        var normalLength = normal.Length();
        if (!double.IsFinite(normalLength) || normalLength <= 0)
            return false;
        var axisZ = normal / normalLength;

        if (!TryTangent(upHint, axisZ, out var axisY)
            && !TryTangent(double3.UnitY, axisZ, out axisY)
            && !TryTangent(double3.UnitX, axisZ, out axisY))
            return false;
        var axisX = double3.Cross(axisY, axisZ);
        var roll = rollDeg * Deg2Rad;
        var cos = Math.Cos(roll);
        var sin = Math.Sin(roll);
        var rolledX = axisX * cos + axisY * sin;
        var rolledY = axisY * cos - axisX * sin;
        return TryFinish(Basis(rolledX, rolledY, axisZ), position, in parentToEgo, width, height, depth, out draw);
    }

    /// <summary>
    /// <see cref="TryComposeOnSurface"/> for a parent frame that may scale: a KSA part or sub-part, whose matrix
    /// carries its <c>Scale</c> (often uniform, sometimes non-uniform, possibly mirrored). The point, normal and
    /// up hint are taken to ego through the parent (the normal through the inverse transpose, as normals must),
    /// and the decal is built there, so it keeps its size in metres and its square corners whatever the parent's
    /// scale, and its box never turns inside out on a mirrored part.
    /// </summary>
    internal static bool TryComposeOnScaledSurface(double3 position, double3 normal, double3 upHint, double rollDeg,
        double width, double height, double depth, in double4x4 parentToEgo, out DecalDraw draw)
    {
        draw = default;
        if (!TryToEgo(position, normal, upHint, in parentToEgo, out var positionEgo, out var normalEgo, out var upEgo))
            return false;
        return TryComposeOnSurface(positionEgo, normalEgo, upEgo, rollDeg, width, height, depth, in IdentityMatrix,
            out draw);
    }

    /// <summary>
    /// A surface point, its normal and a direction from <paramref name="parentToEgo"/>'s frame into ego. The
    /// normal goes through the inverse transpose of the linear part, so it stays perpendicular to the surface
    /// under non-uniform scale and keeps pointing out of a mirrored one. Directions come back unit length.
    /// </summary>
    internal static bool TryToEgo(double3 position, double3 normal, double3 direction, in double4x4 parentToEgo,
        out double3 positionEgo, out double3 normalEgo, out double3 directionEgo)
    {
        positionEgo = double3.Transform(position, parentToEgo);
        normalEgo = default;
        directionEgo = default;
        if (!double4x4.Invert(parentToEgo, out var egoToParent))
            return false;
        // Row vectors: n' = n * (L^-1)^T, so component j is n . (row j of L^-1).
        normalEgo = new double3(
            double3.Dot(normal, egoToParent.X.XYZ),
            double3.Dot(normal, egoToParent.Y.XYZ),
            double3.Dot(normal, egoToParent.Z.XYZ));
        directionEgo = double3.Transform(position + direction, parentToEgo) - positionEgo;
        var normalLength = normalEgo.Length();
        var directionLength = directionEgo.Length();
        if (!double.IsFinite(normalLength) || normalLength <= 0 || !double.IsFinite(positionEgo.X)
            || !double.IsFinite(positionEgo.Y) || !double.IsFinite(positionEgo.Z))
            return false;
        normalEgo /= normalLength;
        directionEgo = double.IsFinite(directionLength) && directionLength > 0 ? directionEgo / directionLength : default;
        return true;
    }

    private static readonly double4x4 IdentityMatrix = double4x4.Identity;

    /// <summary>
    /// Composes <c>S · R · T · parent</c>, inverts it in double and packs both into
    /// <paramref name="draw"/> (matrices and <see cref="DecalDraw.DistanceEgo"/> only).
    /// </summary>
    internal static bool TryFinish(double4x4 rotation, double3 translation, in double4x4 parentToEgo,
        double width, double height, double depth, out DecalDraw draw)
    {
        draw = default;
        if (!(width > 0) || !(height > 0) || !(depth > 0))
            return false;
        var scale = double4x4.CreateScale(width, height, depth);
        var decalToEgo = scale * rotation * double4x4.CreateTranslation(translation) * parentToEgo;
        if (!double.IsFinite(decalToEgo.W.X) || !double.IsFinite(decalToEgo.W.Y)
            || !double.IsFinite(decalToEgo.W.Z))
            return false;
        if (!double4x4.Invert(decalToEgo, out var egoToDecal))
            return false;

        var distance = decalToEgo.W.XYZ.Length();
        if (!double.IsFinite(distance))
            return false;
        draw.DecalToEgo = float4x4.Pack(in decalToEgo);
        draw.EgoToDecal = float4x4.Pack(in egoToDecal);
        draw.DistanceEgo = distance;
        draw.UvScale = new float2(1f, 1f);
        draw.Alpha = 1f;
        draw.Brightness = 1f;
        return true;
    }

    // A wrapped decal paints the hull within this many radii of the cylinder (half of it inside, half outside): a
    // faceted hull's flat panels sit a few percent inside the circle through their corners, and a thin one leaves
    // room for the radius measured from three points to be a little off.
    private const double MinWrapThickness = 0.05;
    private const double MaxWrapThickness = 0.5;

    /// <summary>
    /// Lays <paramref name="draw"/>, already composed flat (<see cref="TryComposeOnSurface"/>), round the cylinder
    /// through <paramref name="anchorEgo"/> about the line through <paramref name="centreEgo"/> along
    /// <paramref name="axisEgo"/>. The decal keeps its size in metres along the curve, its turn relative to the axis
    /// and its flips; its depth sets how far in and out of the cylinder it reaches. All in ego.
    /// </summary>
    /// <returns>False when the cylinder is degenerate; <paramref name="draw"/> is then left flat.</returns>
    internal static bool TryWrap(ref DecalDraw draw, double3 anchorEgo, double3 centreEgo, double3 axisEgo,
        double width, double height, double depth)
    {
        var axisLength = axisEgo.Length();
        if (!double.IsFinite(axisLength) || axisLength <= 0 || !(width > 0) || !(height > 0) || !(depth > 0))
            return false;
        var axisY = axisEgo / axisLength;
        var radial = anchorEgo - centreEgo;
        radial -= axisY * double3.Dot(radial, axisY);
        var radius = radial.Length();
        if (!double.IsFinite(radius) || radius <= 1e-6)
            return false;
        var axisZ = radial / radius;
        var axisX = double3.Cross(axisY, axisZ);
        var onAxis = anchorEgo - axisZ * radius;
        var frameToEgo = double4x4.CreateScale(radius, radius, radius) * Basis(axisX, axisY, axisZ)
                         * double4x4.CreateTranslation(onAxis);
        if (!double4x4.Invert(frameToEgo, out var egoToFrame))
            return false;

        // The flat decal's right, measured round the cylinder from its tangent: the turn the image keeps.
        var right = new double3(draw.DecalToEgo.X.X, draw.DecalToEgo.X.Y, draw.DecalToEgo.X.Z);
        var turn = Math.Atan2(double3.Dot(right, axisY), double3.Dot(right, axisX));
        if (!double.IsFinite(turn))
            return false;
        var cos = Math.Cos(turn);
        var sin = Math.Sin(turn);

        // The decal's half extents on the unrolled cylinder: round it (radians, at most all the way round) and along it.
        var halfAngle = Math.Min(Math.PI, 0.5 * (width * Math.Abs(cos) + height * Math.Abs(sin)) / radius);
        var halfHeight = 0.5 * (width * Math.Abs(sin) + height * Math.Abs(cos)) / radius;
        var thickness = Math.Clamp(0.5 * depth / radius, MinWrapThickness, MaxWrapThickness);
        var outer = 1 + thickness;
        var inner = 1 - thickness;
        var halfX = outer * Math.Sin(Math.Min(halfAngle, 0.5 * Math.PI));
        var minZ = Math.Min(inner * Math.Cos(halfAngle), outer * Math.Cos(halfAngle));

        draw.EgoToDecal = float4x4.Pack(in egoToFrame);
        draw.Wrap = new DecalWrap
        {
            On = true,
            BoxMin = new float4((float)-halfX, (float)-halfHeight, (float)minZ, (float)thickness),
            BoxMax = new float4((float)halfX, (float)halfHeight, (float)outer, 0f),
            // Decal x = (angle * cos + height * sin) * radius / width; y = (height * cos - angle * sin) * radius / height.
            Sheet = new float4((float)(radius * cos / width), (float)(radius * sin / width),
                (float)(-radius * sin / height), (float)(radius * cos / height)),
        };
        return true;
    }

    /// <summary>
    /// The centre (<paramref name="cu"/>, <paramref name="cv"/>) of the circle through the origin and two points of a
    /// plane: the hull's cross-section, from a surface point and two neighbours. False when the three are in a line.
    /// </summary>
    internal static bool TryCircleThroughOrigin(double u1, double v1, double u2, double v2, out double cu,
        out double cv)
    {
        var det = 2 * (u1 * v2 - u2 * v1);
        var a = u1 * u1 + v1 * v1;
        var b = u2 * u2 + v2 * v2;
        cu = (a * v2 - b * v1) / det;
        cv = (u1 * b - u2 * a) / det;
        return det != 0 && double.IsFinite(cu) && double.IsFinite(cv);
    }

    /// <summary>Projects <paramref name="reference"/> onto the plane perpendicular to <paramref name="axisZ"/>.</summary>
    internal static bool TryTangent(double3 reference, double3 axisZ, out double3 tangent)
    {
        tangent = reference - axisZ * double3.Dot(reference, axisZ);
        var length = tangent.Length();
        if (!double.IsFinite(length) || length <= DegenerateUp)
            return false;
        tangent /= length;
        return true;
    }

    /// <summary>
    /// A rotation whose <b>rows</b> are the decal axes expressed in the parent frame (row-vector
    /// form, so <c>UnitX * R = axisX</c>).
    /// </summary>
    internal static double4x4 Basis(double3 axisX, double3 axisY, double3 axisZ)
        => new(
            axisX.X, axisX.Y, axisX.Z, 0,
            axisY.X, axisY.Y, axisY.Z, 0,
            axisZ.X, axisZ.Y, axisZ.Z, 0,
            0, 0, 0, 1);
}
