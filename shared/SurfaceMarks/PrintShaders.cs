namespace MeowSci.SurfaceMarks;

internal static class PrintShaders
{
    // Match the aspect of the 128 x 192 cells. The tread occupies 82 x 156 pixels.
    public const string Vertex = """
        #version 450
        #include "Common/Camera.glsl"
        layout(location=0) in vec3 cube;
        layout(location=1) in vec4 centreTile;
        layout(location=2) in vec4 low;
        layout(location=3) in vec4 forwardBody;
        layout(location=4) in vec4 normal;
        layout(location=5) in uvec4 packedWear;
        layout(push_constant) uniform View {
            vec4 eyeHighAtlas, eyeLow, x, y, z;
        } frame;
        layout(location=4) flat out uvec4 wear;
        layout(location=5) flat out vec4 imprint;
        layout(location=0) flat out vec4 centre;
        layout(location=1) flat out vec4 across;
        layout(location=2) flat out vec4 along;
        layout(location=3) flat out vec3 up;

        void main() {
            wear = packedWear;
            // Subtract high parts and residuals separately, retaining millimetres at planetary radii.
            precise vec3 delta = (centreTile.xyz - frame.eyeHighAtlas.xyz) + (low.xyz - frame.eyeLow.xyz);
            float distance2 = dot(delta,delta);
            if (distance2 >= 96.0*96.0) {
                gl_Position = vec4(2.0,2.0,2.0,1.0);
                return;
            }
            mat3 rotation = mat3(frame.x.xyz,frame.y.xyz,frame.z.xyz);
            centre = vec4(rotation * delta,centreTile.w);
            along = vec4(rotation * forwardBody.xyz,frame.eyeHighAtlas.w);
            up = rotation * normal.xyz;
            float fade = min(1.0,(96.0*96.0-distance2)/(96.0*96.0-72.0*72.0));
            across = vec4(cross(along.xyz,up),fade);
            // Soft landings still displace loose regolith. Remap the visual strength
            // once per vertex without changing the force stored in the trail.
            // Signed tiles 1–11 are walking and landing soles. Mirrored impacts
            // and vehicle marks use the same relief as their unmirrored versions.
            bool deepRelief = frame.eyeLow.w > 0.5 && abs(centreTile.w) >= 12.0;
            float strength = deepRelief ? 1.48 * sqrt(low.w) : low.w;
            imprint = vec4(forwardBody.w, normal.w, strength, deepRelief ? 1.0 : 0.0);
            vec3 local = cube * vec3(imprint.xy,.32);
            vec3 ego = centre.xyz + local.x * across.xyz + local.y * along.xyz + local.z * up;
            gl_Position = global.camera.viewProjection * vec4(ego, 1.0);
        }
        """;

    public const string Fragment = """
        #version 450
        #define SET_TEXTURE 2
        #include "Common/Camera.glsl"
        #include "Common/TextureSet.glsl"
        layout(set=1,binding=0) uniform sampler2D sceneDepth;
        layout(location=4) flat in uvec4 wear;
        layout(location=5) flat in vec4 imprint;
        layout(location=0) flat in vec4 centre;
        layout(location=1) flat in vec4 across;
        layout(location=2) flat in vec4 along;
        layout(location=3) flat in vec3 up;
        layout(location=0) out vec4 outColor;
        layout(early_fragment_tests) in;

        // B holds height in texel units. Neighbour lookups stay inside the cell's apron.
        vec4 reliefSample(vec4 cell, vec2 uv, float lod) {
            // Clamp only by the half texel needed at the coarser sampled mip.
            // A fixed inset smears the toe and heel rim across the texture apron.
            vec2 inset = exp2(ceil(lod)) * (.5 / cell.zw);
            vec2 coord = (cell.xy + cell.zw * clamp(uv, inset, 1.0-inset)) / vec2(768,cell.z > 200.0 ? 3072 : 960);
            return textureLod(TEXTURE_SAMPLER(uint(along.w), 0), coord, lod);
        }
        float elevation(vec4 tap) { return tap.b * 24.0 - 16.0; }

        float remaining(ivec2 p) {
            uint level = bitfieldExtract(wear[p.y / 2], 2*(8*(p.y%2)+p.x), 2);
            return vec4(1.0, .48, .10, 0.0)[level];
        }
        float contrast(vec2 uv) {
            if (all(equal(wear, uvec4(0)))) return 1.0;
            vec2 p = clamp((uv - .5) * (8.0/.75) + 3.5, 0.0, 6.999);
            ivec2 i = ivec2(p);
            vec2 f = fract(p);
            return mix(mix(remaining(i), remaining(i+ivec2(1,0)), f.x),
                       mix(remaining(i+ivec2(0,1)), remaining(i+ivec2(1,1)), f.x), f.y);
        }

        void main() {
            float depth = texelFetch(sceneDepth, ivec2(gl_FragCoord.xy), 0).r;
            vec2 ndc = gl_FragCoord.xy * 2.0 / vec2(textureSize(sceneDepth, 0)) - 1.0;
            vec4 v = global.camera.inverseProjection * vec4(ndc, depth, 1.0);
            vec3 p = (global.camera.inverseView * vec4(v.xyz / v.w, 1.0)).xyz;
            vec3 n = normalize(cross(dFdx(p), dFdy(p)));
            if (dot(n, p) > 0.0) n = -n;
            vec3 rel = p - centre.xyz;
            vec3 x = across.xyz * sign(centre.w);
            vec3 y = -along.xyz;
            vec3 size = vec3(imprint.xy,.32);
            vec2 uv = vec2(dot(rel,x), dot(rel,y)) / size.xy + 0.5;
            float height = abs(dot(rel,up)) / size.z;
            float facing = dot(n,up);
            // Take derivatives before any discard. Fade subpixel prints before mip tails cross cells.
            vec2 footprint = fwidth(uv);
            bool vehicle = abs(centre.w) >= 30.0;
            vec2 pixels = vehicle ? vec2(256) : vec2(128,192);
            vec2 span = pixels * footprint;
            float lod = clamp(log2(max(1.0, max(span.x, span.y))), 0.0, 4.0);
            if (!(depth > 0.0 && height < 0.5 && facing > 0.53 &&
                  all(greaterThan(uv,vec2(0))) && all(lessThan(uv,vec2(1))))) discard;
            float tile = abs(centre.w) - 1.0;
            // Each owner binds a separate atlas. The 3x12 vehicle cells are square.
            float slot = vehicle ? tile - 29.0 : tile;
            float columns = vehicle ? 3.0 : 6.0;
            vec2 origin = vec2(mod(slot,columns),floor(slot/columns))*pixels;
            vec4 cell = vec4(origin,pixels);
            vec4 sampleData = reliefSample(cell,uv,lod);
            if (sampleData.a < .004) discard;
            vec2 texel = 1.0 / pixels;
            // A stretched scrape still has one physical depth scale. Convert
            // eye and light displacements to the shorter axis' texel size.
            vec2 metric = vehicle ? min(imprint.x,imprint.y)/imprint.xy : vec2(1);
            bool deepRelief = imprint.w > 0.5;
            float strength = imprint.z;
            float detail = 1.0 - smoothstep(1.5,3.9,lod);
            if (lod < 2.0) {
                // The floor of a depression moves away from the eye at oblique angles.
                vec3 eye = -normalize(p);
                vec2 ray = vec2(dot(eye,x),dot(eye,y)) / max(.65,dot(eye,up));
                uv += texel * metric * ray * elevation(sampleData) * strength * .48 * (1.0-smoothstep(.5,2.0,lod));
                sampleData = reliefSample(cell,uv,lod);
            }
            float coverage = sampleData.a * mix(.52,1.0,min(1.0,strength)) * contrast(uv) * across.w * smoothstep(0.53,0.86,facing)
                * (1.0-smoothstep(0.3,0.5,height)) * (1.0-smoothstep(0.16,0.48,max(footprint.x,footprint.y)));
            // Each end extends 84 mm beyond the sampled segment. Adjacent
            // smoothsteps are complementary even when the lengths differ.
            if (tile >= 47.0)
                coverage *= smoothstep(0.0,.168,(.5-abs(uv.y-.5))*imprint.y);
            vec3 sun = normalize(global.lighting.sunPosition.xyz - p);
            vec2 light = vec2(dot(x,sun),dot(y,sun));
            float rise = max(dot(up,sun),0.0);
            float h = elevation(sampleData) * strength;
            vec2 slope = (sampleData.rg * 2.0 - 1.0) * strength;
            float shadow = 0.0;
            float localHeight = 0.0;
            // Share the outer horizon sample between the fine shadows and the
            // broad wall lighting that survives filtering at flight distances.
            // As each 14-texel boot rib approaches two screen pixels, shift
            // emphasis from individual ribs to the sunlit wall of the sole.
            bool boot = tile < 11.0; // zero-based walking and landing cells
            float treadFade = smoothstep(2.0,3.65,lod);
            float broad = deepRelief ? smoothstep(1.0,3.6,lod) : (boot ? treadFade : 0.0);
            vec2 stepUV = light*texel*metric;
            float reach = 13.0 + 4.0*broad;
            float sunward = 0.0;
            if (detail > 0.0 || broad > 0.0)
                sunward = elevation(reliefSample(cell,uv + reach*stepUV,lod));
            if (detail > 0.0) {
                // Soft self-shadow from the nearest tread or the raised lip towards the sun.
                float bias = .72 * rise / max(1.0,strength);
                float a = elevation(reliefSample(cell,uv + 3.0*stepUV,lod)) - 3.0*bias;
                float b = elevation(reliefSample(cell,uv + 7.0*stepUV,lod)) - 7.0*bias;
                float c = sunward - reach*bias;
                shadow = smoothstep(.0,2.4,max(a,max(b,c))-elevation(sampleData)) * detail * min(1.0,strength);
                // Local relief keeps ridges readable in overhead light without a static outline.
                localHeight = (h-strength*elevation(reliefSample(cell,uv,3.1))) * detail;
            }
            float relief = dot(slope*metric,light) * 1.35 - .65*shadow;
            float value = 1.03 + .024*h + .115*localHeight + relief*mix(.22,1.0,smoothstep(0.0,.22,rise));
            // As ribs filter together, retain some of the shadow lost in the averaged normals.
            // Only the depressed bed contributes, leaving the rim and close-up shading alone.
            float bedShadow = boot ? .23*treadFade : .085*smoothstep(2.15,3.95,lod);
            value -= bedShadow*smoothstep(.25,5.5,-h)*smoothstep(.0,.28,rise);
            if (broad > 0.0) {
                float away = elevation(reliefSample(cell,uv - reach*stepUV,lod));
                float wall = boot ? .05 : .105;
                value += wall * (away-sunward) * strength * broad * smoothstep(.0,.22,rise);
            }
            if (deepRelief) {
                // The bed traps light even under overhead sun. Keep the outer
                // apron neutral and leave the raised soil free to catch light.
                value -= mix(.20,.38,broad) * smoothstep(.0,6.0,-h);
            }
            // Multiply the scene's lit terrain. The dark side moves with the sun.
            value = clamp(value, .23, 2.25);
            outColor = vec4(vec3(value * coverage), coverage);
        }
        """;
}
