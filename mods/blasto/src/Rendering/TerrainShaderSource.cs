using System;

namespace Blasto.Rendering;

/// <summary>Pure, anchor-validated terrain shader source transformation, also used by offline validation.</summary>
internal static class TerrainShaderSource
{
    internal static string Transform(string source, string id) => id switch
    {
        "PlanetFrag" => TransformFragment(source),
        "PlanetVert" => ReplaceOnce(ReplaceOnce(source, "void main()", "layout(location = 7) out vec3 blastoSurfacePosition;\n\nvoid main()"),
            "    outWorldPosition = worldPos;", "    outWorldPosition = worldPos;\n    blastoSurfacePosition = worldPos.xyz;"),
        "PlanetTessEvaluation" => ReplaceOnce(ReplaceOnce(ReplaceOnce(source, "void main(void)",
            "layout(location = 7) out vec3 blastoSurfacePosition;\n\nvoid main(void)"),
            "\n        outWorldPosition = vec4(worldPos.xyz, 1.0f);",
            "\n        outWorldPosition = vec4(worldPos.xyz, 1.0f);\n        blastoSurfacePosition = worldPos.xyz;"),
            "\n    outWorldPosition = vec4(worldPos.xyz, 1.0f);",
            "\n    outWorldPosition = vec4(worldPos.xyz, 1.0f);\n    blastoSurfacePosition = displacedPosition;"),
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    private static string TransformFragment(string source)
    {
        source = ReplaceOnce(source, "void main()", FragmentDeclarations + "\nvoid main()");
        source = ReplaceOnce(source, "    // Lighting calculations",
            "    float blastoDirect = BlastoMaterial(blendedDiffuse, roughness, worldNormal);\n\n    // Lighting calculations");
        // Only the direct solar term gets the fine ridge contrast. Keep native shadows,
        // ambient light and vehicle lamps independent of that approximation.
        source = ReplaceOnce(source, "    lightColor *= global.camera.pbrExposure;",
            "    lightColor *= blastoDirect;\n    lightColor *= global.camera.pbrExposure;");
        return ReplaceOnce(source, "    outColor = finalColor;",
            "    BlastoHighlight(finalColor);\n    outColor = finalColor;");
    }

    private static string ReplaceOnce(string source, string anchor, string replacement)
    {
        int index = source.IndexOf(anchor, StringComparison.Ordinal);
        if (index < 0 || source.IndexOf(anchor, index + anchor.Length, StringComparison.Ordinal) >= 0)
            throw new InvalidOperationException($"Terrain shader integration anchor changed: {anchor}");
        return source[..index] + replacement + source[(index + anchor.Length)..];
    }

    // std430: 48-byte header (uvec4 + two tuning vec4s), then five vectors per mark.
    internal const string FragmentDeclarations = """
layout(location = 7) in vec3 blastoSurfacePosition;
struct BlastoMark {
    vec4 centerRadius;
    vec4 tangentUStrength;
    vec4 tangentVAnisotropy;
    vec4 tintRoughness;
    uvec4 meta;
};
layout(std430, set = 2, binding = 13) readonly buffer BlastoMarks {
    uvec4 header;
    vec4 tuning0; // size, visibility, darkness, streak strength (size/visibility applied when packing marks)
    vec4 tuning1; // center strength, edge softness, reserved, reserved
    BlastoMark marks[];
} blasto;
bool blastoProjectedMark = false;

// Projection diagnostics intentionally ignore height tolerance and lighting.
void BlastoHighlight(inout vec4 color) {
    if (blastoProjectedMark) color = vec4(1.0,0.03,0.7,1.0);
}

// Four lattice corners, hashed together. The saved site seed offsets the domain,
// so sweeps of a gimballed engine leave different, repeatable channel patterns.
// X is signed elevation, YZ its analytic gradient in the input coordinates.
// Evaluating both from one lattice avoids screen-quad stair steps at grazing sun.
vec3 BlastoDetail(vec2 p, float cellsPerPixel) {
    if (cellsPerPixel >= .55) return vec3(0);
    uvec2 cell = uvec2(ivec2(floor(p)));
    uvec4 h = cell.x + uvec4(0,1,0,1) + (cell.y + uvec4(0,0,1,1))*0x9e3779b9u;
    h = (h ^ (h >> 16u)) * 0x7feb352du;
    h = (h ^ (h >> 15u)) * 0x846ca68bu;
    vec4 v = vec4(h ^ (h >> 16u)) * (1.0 / 4294967296.0);
    vec2 f = fract(p);
    vec2 t = f*f*(3.0-2.0*f);
    vec2 rows = mix(v.xz,v.yw,t.x);
    vec2 gradient = vec2(mix(v.y-v.x,v.w-v.z,t.y),rows.y-rows.x) * (6.0*f*(1.0-f));
    return vec3(mix(rows.x,rows.y,t.y)-.5,gradient) * (1.0-smoothstep(.15,.55,cellsPerPixel));
}

// Smoothstep with the derivative of the same profile. The three components
// now describe height and slope in metres along the site's U and V axes.
vec3 BlastoRamp(float lo, float hi, vec3 field) {
    float t = clamp((field.x-lo)/(hi-lo),0.0,1.0);
    return vec3(t*t*(3.0-2.0*t),field.yz*(6.0*t*(1.0-t)/(hi-lo)));
}

vec3 BlastoLayer(vec2 p, float pixel, float frequency, vec2 seed) {
    vec3 layer = BlastoDetail(p*frequency+seed,pixel*frequency);
    return vec3(layer.x,layer.yz*frequency);
}

float BlastoMaterial(inout vec3 albedo, inout float roughness, inout vec3 normal) {
    if (blasto.header.x == 0u) return 1.0;
    // Only use derivatives for filtering, before any footprint-dependent branch.
    float pixel = max(length(dFdx(blastoSurfacePosition)),length(dFdy(blastoSurfacePosition)));
    vec3 slope = vec3(0);
    float crests = 0.0, disturbance = 0.0, strongest = 0.0;
    float roughTarget = 0.0;
    float lunarHalo = 0.0, strippedDust = 0.0;
    vec3 extinction = vec3(0);
    for (uint i = 0u; i < min(blasto.header.x, 64u); ++i) {
        BlastoMark mark = blasto.marks[i];
        vec3 delta = blastoSurfacePosition - mark.centerRadius.xyz;
        float radius = mark.centerRadius.w;
        vec3 U = mark.tangentUStrength.xyz, V = mark.tangentVAnisotropy.xyz;
        vec2 meters = vec2(dot(delta,U),dot(delta,V));
        vec2 p = (meters / radius) / vec2(mark.tangentVAnisotropy.w,1.0);
        float r = length(p);
        if (r >= 1.0) continue;
        if ((blasto.header.y & 1u) != 0u) {
            blastoProjectedMark = true;
            continue;
        }
        vec3 N = normalize(cross(U,V));
        if (abs(dot(delta,N)) > max(6.0, radius*0.2)) continue;
        bool lunar = mark.meta.y == 0u, mars = mark.meta.y == 1u;
        float yieldScale = lunar ? 1.0 : mars ? 1.12 : mark.meta.y == 2u ? .7 : .06;
        vec2 seed = vec2(mark.meta.x & 65535u, mark.meta.x >> 16u) * .00391;
        float footprint = pixel / radius;
        vec2 invSize = vec2(1.0/mark.tangentVAnisotropy.w,1.0)/max(radius,.001);
        vec3 mottling = BlastoLayer(p,footprint,9.0,seed);
        vec3 breakup = BlastoLayer(p,footprint,41.0,-seed);
        mottling.yz *= invSize;
        breakup.yz *= invSize;
        float feather = 1.0-exp(-5.0*(1.0-r)*(1.0+.6*mottling.x)/blasto.tuning1.y);
        float dose = mark.tangentUStrength.w * feather * (1.0-smoothstep(.2,.8,footprint));

        // Traverse the unit circle, avoiding the seam of an angle texture.
        // Project its gradient onto the local arc before undoing the ellipse.
        vec2 dir = p / max(r,.0001);
        float arc = footprint / max(r,.0001);
        vec3 fan = BlastoLayer(dir,arc,6.0,seed);
        vec3 channels = BlastoLayer(dir,arc,29.0,-seed);
        vec3 rills = BlastoLayer(dir,arc,103.0,seed);
        vec3 band = .43*fan + .69*channels + .39*rills;
        band.yz = (band.yz-dir*dot(dir,band.yz))*invSize/max(r,.0001);
        // Small local changes in soil cohesion interrupt even the long rays.
        vec3 seams = BlastoLayer(meters,pixel,2.6,seed.yx);
        band += .30*breakup + .17*mottling + .105*seams;
        float reach = smoothstep(.003,.049,r)*exp(-r*(mars ? 4.5 : 2.7))
            * (.81+.70*mottling.x+.66*breakup.x+.22*seams.x);
        vec3 cut = BlastoRamp(.025,.35,band);
        vec3 bank = BlastoRamp(-.16,.015,band)-BlastoRamp(.015,.15,band);
        float fans = reach * (.08+cut.x);

        // A shallow, ragged patch of stripped soil. On Mars add broken
        // pockets of exposed crust concentrated close to the nozzle.
        vec3 edge = vec3(r,dir*invSize)+.065*mottling+.027*breakup;
        vec3 core = vec3(1,0,0)-.68*BlastoRamp(.024,.17,edge)
            -.32*BlastoRamp(.049,.072,edge);
        vec3 pockets = BlastoRamp(.035,.32,breakup+.27*seams)*(mars ? .5 : .18);
        vec3 floorDepth = vec3(.74,0,0)+.33*breakup+.24*mottling+pockets;
        float center = core.x*floorDepth.x;
        float halo = smoothstep(.07,.28,r) * (1.0-smoothstep(.32,.97,r+.19*mottling.x));
        float central = blasto.tuning1.x;
        float streaks = blasto.tuning0.w;
        float scour = dose * (1.0-exp(-central*1.5));
        float flow = dose * (1.0-exp(-streaks*.8));
        float churn = scour*core.x + flow*reach*(.34+.85*cut.x+.45*bank.x);

        // Limit channel depth by local width so flutes converge smoothly.
        // Broad masks gate local microrelief without raising a circular lip.
        float depth = min(.008*radius,.13) * yieldScale;
        vec2 relief = -scour*depth*(core.x*floorDepth.yz+floorDepth.x*core.yz);
        relief += flow*reach*min(depth,.024*r*radius)*(.14*bank.yz-.40*cut.yz);

        // Grain size stays fixed in metres as the footprint grows. Rotate the
        // smaller scales to break up axis-aligned patterns on close inspection.
        mat2 turn = mat2(.8,.6,-.6,.8);
        vec2 q = turn*meters;
        vec3 clods = BlastoLayer(q,pixel,8.0,seed);
        vec3 grit = BlastoLayer(meters,pixel,32.0,-seed);
        vec3 dust = BlastoLayer(q,pixel,94.0,-seed);
        vec3 chips = BlastoRamp(.08,.34,clods+.15*dust);
        vec2 grainSlope = (.017*clods.yz+.006*chips.yz+.0028*dust.yz)*turn + .008*grit.yz;
        crests += yieldScale*(flow*reach*(.20*bank.x-.075*cut.x)
            + churn*(.23*grit.x+.35*dust.x+.11*(chips.x-.23)));
        relief += yieldScale*churn*grainSlope;
        slope += U*relief.x + V*relief.y;

        // Combine extinction before applying it, so overlapping nozzles cannot
        // paint black holes. Optical control products stay in log space.
        float shapeScale = max(1.0,max(central,streaks));
        float coverage = center*(central/shapeScale)
            + fans*.65*(streaks/shapeScale) + .08*exp(-r*r*7.0)/shapeScale;
        float darkness = blasto.tuning0.z;
        if (coverage > 0.0 && dose > 0.0 && darkness > 0.0) {
            float opticalLog = log(coverage)+log(shapeScale)+log(dose)+log(darkness);
            float grain = .32*clods.x+.40*grit.x+.44*dust.x;
            extinction += (1.0-mark.tintRoughness.rgb) * exp(min(opticalLog,12.0)-grain);
        }

        // Dust redistribution covers more ground than the individual cuts.
        // Keep its shape in site space, even where the camera resolves no rills.
        if ((lunar || mars) && dose > 0.0 && darkness > 0.0) {
            float drift = BlastoDetail(p*2.7+seed.yx,footprint*2.7).x;
            float fringe = r+.36*drift+.16*mottling.x-.21*fan.x;
            float spread = 1.0-smoothstep(lunar ? .46 : .28, lunar ? .99 : .82, fringe);
            float clearing = spread*dose*(1.0-exp(-darkness*.6))
                * (.95+.32*mottling.x+.19*fan.x+.12*breakup.x);
            // Multiple nozzles can only clear the same surface layer once.
            float exposed = min(1.0,clearing*smoothstep(.075,.21,edge.x));
            if (lunar) lunarHalo += (1.0-lunarHalo)*exposed;
            else strippedDust += (1.0-strippedDust)*exposed;
        }
        float weight = churn + dose*halo*.08;
        disturbance += weight;
        strongest = max(strongest,weight);
        roughTarget += weight*mark.tintRoughness.w;
    }
    float direct = 1.0;
    if (disturbance > 0.0) {
        roughness = mix(roughness,roughTarget/disturbance,1.0-exp(-disturbance));
        // Adjacent nozzles disturb the same grains. Preserve one site's full
        // slope but blend additional relief before the normal can saturate.
        float overlap = 1.0/(1.0+.55*(disturbance-strongest));
        crests *= overlap;
        slope *= overlap;
        // Bend the native normal within its tangent plane. Bound the combined
        // slope from overlapping engines without flattening the host texture.
        normal = normalize(normal);
        slope -= normal * dot(normal,slope);
        vec3 tilt = slope*inversesqrt(1.0+dot(slope,slope));
        vec3 sun = normalize(global.lighting.sunPosition.xyz-blastoSurfacePosition);
        float facing = smoothstep(0.0,.5,dot(normal,sun));
        // Recover the light/dark pair on each cut where the lunar scattering
        // model flattens relief. This is a multiplier, so shade stays dark.
        float reliefLight = crests - .86*facing*dot(tilt,sun);
        direct += .48*tanh(reliefLight/.48);
        normal = normalize(normal - tilt);
    }
    // Retreat of the red dust veneer leaves slightly less saturated soil.
    albedo *= (1.0 + .25*lunarHalo - vec3(.41,.38,.34)*strippedDust) * (.31+.69*exp(-extinction));
    return direct;
}
""";
}
