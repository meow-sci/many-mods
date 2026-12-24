namespace MeowSci.ProjectedDecals;

/// <summary>
/// The GLSL for the projected-decal pass, compiled at runtime with shaderc against KSA's own
/// shader include directory (so <c>Common/Camera.glsl</c> / <c>Common/TextureSet.glsl</c>
/// resolve to the shipped headers, whatever the game build).
/// </summary>
internal static class DecalShaders
{
    /// <summary>
    /// The push block, spelled identically in both stages (Vulkan requires the layouts to match).
    /// Each e2d vec4 is one COLUMN of the row-vector 3×4 ego → frame matrix — see <c>DecalRenderer.DecalPush</c>.
    /// The frame is the decal's unit box, or for a wrapped decal the hull's cylinder in radius units (axis +y, the
    /// anchor at +z = 1). boxMin/boxMax bound, in that frame, what the decal can paint: the cube drawn. boxMin.w is
    /// the wrapped decal's radial half-thickness (0 = flat); sheet is the 2×2 from the unrolled cylinder (angle,
    /// height) to the decal's xy. 128 bytes, the Vulkan minimum: full.
    /// </summary>
    private const string PushBlock =
        """
        layout(push_constant) uniform Decal {
            vec4 e2d0; vec4 e2d1; vec4 e2d2;
            vec4 boxMin; vec4 boxMax;
            vec4 sheet;
            uint texId;
            float alpha;
            float brightness;
            uint tint;
            vec2 uvMul;
            vec2 uvAdd;
        } dc;

        // Below this cosine between the receiving surface and the decal's outward axis the decal fades out and then
        // stops drawing: a projected decal stretches without bound at grazing angles, and this cut-off hides it.
        const float NormalCutoff = 0.2;
        """;

    /// <summary>
    /// Stretches the unit cube over the frame's paint bounds, takes it to ego through the inverse of the ego → frame
    /// matrix and projects it. Nothing is interpolated: the fragment shader works entirely from the depth buffer and
    /// the push constants.
    /// </summary>
    internal const string Vertex =
        $$"""
          #version 450

          #include "Common/Camera.glsl"

          layout(location = 0) in vec3 inPos;

          {{PushBlock}}

          void main()
          {
              // frame = M * ego + c, with the rows of M and c packed in e2d (columns of the row-vector matrix).
              // Inverted here, in float: only the cube's corners depend on it, and a few millimetres there move
              // nothing (the fragment shader tests every pixel against the exact matrix the CPU inverted in double).
              mat3 m = transpose(mat3(dc.e2d0.xyz, dc.e2d1.xyz, dc.e2d2.xyz));
              vec3 c = vec3(dc.e2d0.w, dc.e2d1.w, dc.e2d2.w);
              vec3 frame = mix(dc.boxMin.xyz, dc.boxMax.xyz, inPos + 0.5);
              vec3 ego = inverse(m) * (frame - c);
              gl_Position = global.camera.viewProjection * vec4(ego, 1.0);
          }
          """;

    /// <summary>
    /// Reconstructs the scene position under the pixel from the resolved reverse-Z depth, rejects it if it falls
    /// outside the decal box or the surface faces the wrong way, and lights the sampled texel the way KSA lights a
    /// vessel part (the deferred <c>PbrMaterial.frag</c> since KSA 6042, its shadow term from
    /// <c>PbrMaterialShadowPrePass.frag</c>): the sun through the atmosphere (<c>occlusionColor</c>), screen
    /// cloud shadows, the darker of cascaded and screen space shadows, and celestial shadows; planet shine; the
    /// clustered lights' pre-pass; the sky's ambient light with SSAO. The decal is a matte print: no metal, fairly rough.
    /// </summary>
    internal const string Fragment =
        $$"""
          #version 450

          // Set numbers match DecalRenderer.BuildPipelineLayout. TextureSet.glsl reads SET_TEXTURE.
          #define SET_TEXTURE 2
          #define SET_CSM 3
          #define SET_LIGHTING 4
          #define SET_AO 5
          // As stock fragment shaders: the cascaded shadows then take the noise that picks a cascade and turns the
          // sample disk from the pixel, not the position (which shows stripes). They take no screen derivatives,
          // which would be undefined after this shader's discards.
          #define FRAGMENT_SHADER
          #include "Common/Camera.glsl"
          #include "Common/TextureSet.glsl"
          #include "Common/Lighting.glsl"
          #include "Lighting/PunctualLighting.glsl"
          #include "Lighting/CascadedShadows.glsl"
          #include "Common/CelestialShadows.glsl"

          layout(set = 1, binding = 0) uniform sampler2D sceneDepth;
          // The g-buffer normals (OpaquePrePassData.NormalTextureForSampling, GBUFFER_NORMAL_TARGET): ego-space, the
          // mesh's interpolated normal with its normal map applied, Common/GBuffer.glsl EncodeNormal ((1 + n) / 2,
          // A2R10G10B10), cleared to 0.5 so an empty texel decodes to zero. What PbrMaterial.frag lights parts with.
          layout(set = 1, binding = 1) uniform sampler2D sceneNormal;
          layout(set = SET_AO, binding = 0) uniform sampler2D aoTexture;

          {{PushBlock}}

          layout(location = 0) out vec4 outColor;

          // A printed sticker: dielectric and fairly rough, so it takes the light like painted hull.
          const float DecalRoughness = 0.7;
          const float DecalMetallic = 0.0;

          // The lit colour of an albedo at pEgo with normal N, as PbrMaterial.frag computes it for a part with
          // celestial shadows and planet shine on. Its shadow factor is what PbrMaterialShadowPrePass.frag writes into
          // the shadow pre-pass (the darker of cascades and screen space shadows x screen cloud shadows x celestial
          // shadows), computed here inline: the editor frame does not run the shadow pre-pass, and stock forward-lit
          // surfaces (buildings) are not in it. The editor has no screen space shadows: they read as 1 there.
          vec3 LightDecal(vec3 albedo, vec3 pEgo, vec3 N)
          {
              vec3 V = normalize(-pEgo);
              vec4 sunPosition = global.lighting.sunPosition;
              vec3 L = normalize(sunPosition.xyz - pEgo);
              float dotNV = clamp(dot(N, V), 0.0, 1.0);
              float dotNL = clamp(dot(N, L), 0.0, 1.0);
              vec3 F0 = mix(vec3(0.04), albedo, DecalMetallic);

              float ao = texture(aoTexture, gl_FragCoord.xy / vec2(textureSize(aoTexture, 0))).r;

              // The sun, dimmed and reddened by the atmosphere it shines through (zero once it has set) and by
              // cloud shadows, then shadowed by the vessel, the ground and the bodies between it and the sun.
              vec3 sunColor = global.lighting.sunColor.rgb * global.lighting.occlusionColor.rgb
                  * GetScreenCloudShadows(gl_FragCoord);
              vec3 light = getPBRLightingDirect(sunPosition.xyz, sunColor, 1.0, pEgo, N, V, L, dotNV, dotNL, F0,
                  albedo, DecalMetallic, DecalRoughness);
              float viewDepth = -(global.camera.view * vec4(pEgo, 1.0)).z;
              light *= min(GetCascadedShadow(pEgo, N, dotNL, viewDepth), GetScreenSpaceShadow(gl_FragCoord));
              light *= getCelestialShadow(pEgo, sunPosition);

              // Light from the lit side of the nearby planet.
              if (any(greaterThan(global.lighting.planetColor.xyz, vec3(0.01))))
              {
                  float atmosDist = atmosDistFactor(pEgo);
                  if (atmosDist > 0.01)
                  {
                      vec3 pPos = global.lighting.planetPosition.xyz;
                      vec3 planetEdgePos = pPos + global.lighting.planetRadius * normalize(pEgo - pPos);
                      float planetAtt = invSquareAttenuationAU(pEgo, planetEdgePos);
                      vec3 planetLight = getPBRLightingDirect(pPos, global.lighting.planetColor.xyz, planetAtt,
                          pEgo, N, V, dotNV, F0, albedo, DecalMetallic, DecalRoughness);
                      float distanceToPlanet = length(pEgo - pPos) * METERS_TO_AU;
                      light += planetLight * smoothstep(0.0001, 0.0, distanceToPlanet) * atmosDist * ao;
                  }
              }

              // Lamps and spotlights, from the screen-space pre-pass computed for the surface under this pixel.
              light += SampleLightPrePass(dotNV, F0, albedo, DecalMetallic);
              light += SampleMeshForwardLights(pEgo, N, albedo, DecalMetallic);

              // The sky's light.
              light += getPBRLightingAmbient(pEgo, N, V, dotNV, F0, albedo, DecalMetallic, DecalRoughness, ao,
                  1u, 1u, 1.0);
              return light;
          }

          void main()
          {
              // Screen-sized and single-sample after ResolveAttachments: exactly one texel per fragment.
              ivec2 size = textureSize(sceneDepth, 0);
              float z = texelFetch(sceneDepth, ivec2(gl_FragCoord.xy), 0).r;

              // Same convention as Camera.ScreenToEgoNearPlane: ndc = 2*p/size - 1 on BOTH axes,
              // no Y flip -- the reverse-Z projection already carries it.
              vec2 ndc = (gl_FragCoord.xy / vec2(size)) * 2.0 - 1.0;
              vec4 v = global.camera.inverseProjection * vec4(ndc, z, 1.0);
              v /= v.w;

              // The view matrix is rotation-only, so undoing it lands in ego.
              vec3 pEgo = (global.camera.inverseView * vec4(v.xyz, 1.0)).xyz;

              // The receiving surface's normal, from the reconstructed position's screen
              // derivatives. Taken BEFORE any discard: derivatives are only defined in uniform
              // control flow. (Noisy at depth discontinuities -- that is the known one-pixel edge
              // artifact of a projected decal, and the NaN-safe tests below eat it.)
              vec3 n = normalize(cross(dFdx(pEgo), dFdy(pEgo)));

              // Reverse-Z: 0 is the far plane AND what untouched background reads as. A decal has
              // nothing to stick to there.
              if (z <= 0.0) discard;

              vec4 p4 = vec4(pEgo, 1.0);
              vec3 f = vec3(dot(dc.e2d0, p4), dot(dc.e2d1, p4), dot(dc.e2d2, p4));
              // The point on the decal (xy in [-0.5, 0.5] inside it) and the direction the surface there should face.
              // The tests are in negated form so a NaN coordinate (a degenerate reconstruction) discards too.
              vec2 pDec;
              vec3 axisZ;
              if (dc.boxMin.w > 0.0)
              {
                  // Wrapped round the hull: f is in the cylinder's frame, radius units, axis +y, anchor at +z. The
                  // decal is laid on the unrolled cylinder: (angle from the anchor, height) is the arc in metres
                  // over the radius, and the sheet matrix turns and scales that onto the decal. Every panel round
                  // the hull gets its own slice, and is judged against the way out of the cylinder where it is.
                  if (!(abs(length(f.xz) - 1.0) <= dc.boxMin.w)) discard;
                  vec2 unrolled = vec2(atan(f.x, f.z), f.y);
                  pDec = vec2(dot(dc.sheet.xy, unrolled), dot(dc.sheet.zw, unrolled));
                  axisZ = normalize(f.x * dc.e2d0.xyz + f.z * dc.e2d2.xyz);
              }
              else
              {
                  if (!(abs(f.z) <= 0.5)) discard;
                  pDec = f.xy;
                  // Decal +z in ego: row 2 of the ego -> decal matrix is that axis over the depth.
                  axisZ = normalize(dc.e2d2.xyz);
              }
              if (!all(lessThanEqual(abs(pDec), vec2(0.5)))) discard;

              // The winding the derivatives produce is arbitrary, so orient the normal towards the
              // camera (the ego origin): a surface that is seen faces the camera. Then a box deeper
              // than the hull it sits on still paints only the side it was put on, not the far wall
              // behind it (which faces away from +z and is discarded below).
              if (dot(n, pEgo) > 0.0) n = -n;

              // That derivative normal is flat per triangle, so lighting with it shows a curved hull's facets. The
              // pre-pass normal is smooth (and carries the normal map), so it lights the logo exactly like the hull
              // under it. Its clear value unpacks to zero: where nothing was drawn, keep the derivative normal.
              // Fetched only for pixels inside the box (most of a box's screen footprint is not).
              ivec2 normalSize = textureSize(sceneNormal, 0);
              vec3 smoothN = texelFetch(sceneNormal, ivec2(gl_FragCoord.xy * vec2(normalSize) / vec2(size)), 0).xyz
                             * 2.0 - 1.0;
              if (dot(smoothN, smoothN) > 0.25)
              {
                  smoothN = normalize(smoothN);
                  // A normal map can tip a texel's normal past the silhouette; keep it on the seen side.
                  if (dot(smoothN, pEgo) > 0.0) smoothN = n;
                  n = smoothN;
              }
              float facing = dot(n, axisZ);
              // Negated again: a NaN normal must discard, not sail through as "not less than".
              if (!(facing >= NormalCutoff)) discard;

              // Debug: an 8x8 magenta checker in decal space proves the box, the reverse-Z
              // reconstruction and the NDC convention without involving any art.
              if (dc.texId == 0xFFFFFFFFu)
              {
                  vec2 cell = floor(pDec * 8.0);
                  float checker = mod(cell.x + cell.y, 2.0);
                  outColor = vec4(1.0, 0.0, 1.0, 0.35 + 0.3 * checker);
                  return;
              }

              // Sampler 0 is the bindless table's linear-clamped, full-mip sampler. uvMul and uvAdd carry the
              // image's v flip (row 0 is the top), a mirror (never the box) and the rect drawn (an animation frame).
              vec4 texel = SAMPLE_TEXTURE(dc.texId, 0, pDec * dc.uvMul + dc.uvAdd);
              if (texel.a < 0.004) discard;

              vec3 lit = LightDecal(pow(texel.rgb, vec3(2.2)), pEgo, n) * dc.brightness;
              // The tint (a highlight) is an overlay on what the screen shows, not on HDR light: a sunlit white is
              // many times the level the game's tonemap already shows as white, so a plain mix would still clip to
              // white. The mix happens on a copy compressed to the screen's range and gamma (ShownWhite is about the
              // level the tonemap shows as mid-bright), at the pixel's own brightness with a floor so it shows in
              // shadow, and is expanded back.
              vec4 tint = unpackUnorm4x8(dc.tint);
              if (tint.a > 0.0)
              {
                  const float ShownWhite = 0.6;
                  vec3 shown = pow(lit / (ShownWhite + lit), vec3(1.0 / 2.2));
                  float peak = max(max(shown.r, shown.g), max(shown.b, 0.3));
                  shown = pow(min(mix(shown, tint.rgb * peak, tint.a), vec3(0.995)), vec3(2.2));
                  lit = ShownWhite * shown / (1.0 - shown);
              }
              outColor = vec4(lit,
                  texel.a * dc.alpha * smoothstep(NormalCutoff, NormalCutoff + 0.2, facing));
          }
          """;
}
