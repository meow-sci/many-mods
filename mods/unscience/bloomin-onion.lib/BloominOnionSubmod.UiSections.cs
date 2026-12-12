using System;
using Brutal.Numerics;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.RockyMcRockFaceLib;
using MeowSci.Ui;

namespace MeowSci.BloominOnionLib;

public sealed partial class BloominOnionSubmod
{
    private const string StockTextureLabel = "Stock Saturn texture";
    private const string StockMeshLabel = "Stock ring rock";
    private static readonly string[] Frames = { "EQUATORIAL", "ECLIPTIC" };
    private static readonly string[] BandSources = { "PAINTED", "TEXTURE" };

    private void RenderGeometrySection(Celestial body)
    {
        if (!ConsoleUi.Fold("Geometry", "onion-geometry", defaultOpen: true)) return;

        double bodyRadiusKm = body.MeanRadius / 1000.0;
        int frame = _editor.UseEclipticFrame ? 1 : 0;
        ImGui.BeginDisabled(body.Parent == null && frame == 0);
        if (ConsoleUi.ChoiceRow("Tilt from", "onion-frame", Frames, ref frame,
                "Equatorial tilts from the body's equator, ecliptic from its parent's plane."))
            _editor.UseEclipticFrame = frame == 1;
        ImGui.EndDisabled();
        ConsoleUi.DragRow("Inclination", "onion-inclination", ref _editor.InclinationDeg, -180, 180, 0.1f, 2, " deg");
        ConsoleUi.DragRow("Ascending node", "onion-node", ref _editor.LongitudeOfAscendingNodeDeg, 0, 360, 0.5f, 1, " deg");
        float radiusSpeed = (float)Math.Max(1.0, bodyRadiusKm * 0.002);
        ConsoleUi.DragRow("Inner radius", "onion-inner", ref _editor.InnerRadiusKm, 1, 10000000, radiusSpeed, 0, " km");
        ConsoleUi.DragRow("Outer radius", "onion-outer", ref _editor.OuterRadiusKm, 1, 10000000, radiusSpeed, 0, " km");
        ConsoleUi.DragRow("Detail scale", "onion-detail", ref _editor.DetailScale, 1, 5000, 1f, 0);
        ConsoleUi.Readout("In body radii", $"{_editor.InnerRadiusKm / bodyRadiusKm:F2} to {_editor.OuterRadiusKm / bodyRadiusKm:F2}");
        ConsoleUi.Gap();
        if (ConsoleUi.Button("FIT TO BODY", ConsoleUi.ButtonColumn(2), id: "onion-fit", tip: "From 1.3 to 2.8 body radii."))
        {
            _editor.InnerRadiusKm = Math.Round(bodyRadiusKm * 1.3);
            _editor.OuterRadiusKm = Math.Round(bodyRadiusKm * 2.8);
        }
    }

    private void RenderBandSection()
    {
        if (!ConsoleUi.Fold("Ring band", "onion-band", defaultOpen: true)) return;

        int source = _editor.BandSource == RingBandSource.Painted ? 0 : 1;
        ImGui.BeginDisabled(!PaintedTextureReference.IsSupported && source == 1);
        if (ConsoleUi.ChoiceRow("Look", "onion-band-source", BandSources, ref source,
                "The flat strip seen from afar, which also casts the ring's shadow: painted from stripes, or a game texture."))
            _editor.BandSource = source == 0 ? RingBandSource.Painted : RingBandSource.Texture;
        ImGui.EndDisabled();

        if (_editor.BandSource == RingBandSource.Texture)
        {
            _textures.IdRow("Band texture", "band", _controller.Catalog.TextureIds, ref _editor.BandTextureId, StockTextureLabel);
            _textures.IdRow("Control strip", "control", _controlTextureIds, ref _editor.ControlTextureId, StockTextureLabel,
                "Red allows rocks, green is the dust's thickness. Only uncompressed RGBA textures are listed.");
            return;
        }

        ConsoleUi.Gap();
        RenderBandPreview();
        ConsoleUi.Gap();
        ConsoleUi.Color4Row("Base colour", "onion-base-colour", ref _editor.BaseColor);
        ConsoleUi.DragRow("Ringlet noise", "onion-noise", ref _editor.NoiseAmount, 0, 1, 0.005f);
        ConsoleUi.DragRow("Noise scale", "onion-noise-scale", ref _editor.NoiseScale, 0.05, 8, 0.01f);
        ConsoleUi.DragIntRow("Noise seed", "onion-noise-seed", ref _editor.NoiseSeed, 0, 100000, 1f);
        ConsoleUi.DragRow("Rocks above alpha", "onion-coverage", ref _editor.MeshCoverageThreshold, 0, 1, 0.005f,
            tip: "Rocks appear only where the band is more opaque than this.");
        RenderStripes();
    }

    /// <summary>A live strip of the painted band, inner edge on the left.</summary>
    private void RenderBandPreview()
    {
        const int samples = 256;
        var drawList = ImGui.GetWindowDrawList();
        float2 origin = ImGui.GetCursorScreenPos();
        float width = ConsoleStyle.ContentAvailWidth(), height = ConsoleStyle.FrameHeightPx;
        drawList.AddRectFilled(origin, origin + new float2(width, height), ConsoleStyle.InsetU32, ConsoleStyle.FrameRoundingPx);
        float step = width / samples;
        for (int i = 0; i < samples; i++)
        {
            float4 color = RingBandPainter.Evaluate(_editor, i * RingBandPainter.Width / samples);
            if (color.W <= 0.002f) continue;
            float2 a = origin + new float2(i * step, 0f);
            float2 b = origin + new float2(MathF.Min(width, (i + 1) * step + 0.5f), height);
            drawList.AddRectFilled(a, b, (ImColor8)color, 0f);
        }
        ImGui.Dummy(new float2(width, height));
        ConsoleUi.Hint("Preview, from the inner edge to the outer edge.");
    }

    private void RenderStripes()
    {
        ConsoleUi.Gap();
        ConsoleUi.Hint("Stripes: start and end go from 0 to 1 across the ring.");
        ConsoleUi.Gap();
        float spacing = ImGui.GetStyle().ItemSpacing.X, square = ConsoleWidgets.ButtonHeight;
        int remove = -1;
        for (int i = 0; i < _editor.Stripes.Count; i++)
        {
            var stripe = _editor.Stripes[i];
            ImGui.PushID(i);
            float cell = MathF.Max(1f, (ConsoleStyle.ContentAvailWidth() - square * 3f - spacing * 4f) / 3f);
            ConsoleUi.ColorCell("onion-stripe-colour", ref stripe.Color, square * 2f);
            ConsoleUi.SameLine();
            float start = (float)stripe.Start, end = (float)stripe.End, feather = (float)stripe.Feather;
            if (ConsoleUi.DragCell("onion-stripe-start", ref start, 0f, 1f, 0.002f, 3, "", "Start", cell)) stripe.Start = start;
            ConsoleUi.SameLine();
            if (ConsoleUi.DragCell("onion-stripe-end", ref end, 0f, 1f, 0.002f, 3, "", "End", cell)) stripe.End = end;
            ConsoleUi.SameLine();
            if (ConsoleUi.DragCell("onion-stripe-soft", ref feather, 0f, 0.25f, 0.0005f, 3, "", "Soft", cell)) stripe.Feather = feather;
            ConsoleUi.SameLine();
            if (ConsoleUi.Button("X", square, ConsoleButton.Danger, "onion-stripe-remove")) remove = i;
            ImGui.PopID();
        }
        if (remove >= 0) _editor.Stripes.RemoveAt(remove);

        ConsoleUi.Gap();
        float width = ConsoleUi.ButtonColumn(3);
        if (ConsoleUi.Button("ADD STRIPE", width, id: "onion-stripe-add"))
            _editor.Stripes.Add(new RingStripe(0.3, 0.5, new float4(0.85f, 0.8f, 0.68f, 0.9f)));
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("LIKE SATURN", width, id: "onion-stripe-saturn")) _editor.ResetStripesToSaturnLike();
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("CLEAR", width, ConsoleButton.Danger, "onion-stripe-clear")) _editor.Stripes.Clear();
    }

    private void RenderVolumetricsSection()
    {
        if (!ConsoleUi.Fold("Dust", "onion-dust")) return;
        ConsoleUi.Hint("The dust seen up close. The band decides where between the two values each part of the ring is.");
        ConsoleUi.Gap();
        ConsoleUi.DragRow("Least thickness", "onion-dust-thick-min", ref _editor.VolumeMinThicknessKm, 0.01, 100000, 0.05f, 2, " km");
        ConsoleUi.DragRow("Most thickness", "onion-dust-thick-max", ref _editor.VolumeMaxThicknessKm, 0.01, 100000, 5f, 0, " km");
        ConsoleUi.DragRow("Least draw distance", "onion-dust-distance-min", ref _editor.VolumeMinRenderDistanceKm, 1, 10000000, 5f, 0, " km");
        ConsoleUi.DragRow("Most draw distance", "onion-dust-distance-max", ref _editor.VolumeMaxRenderDistanceKm, 1, 10000000, 50f, 0, " km");
        ConsoleUi.DragRow("Least step", "onion-dust-step-min", ref _editor.StepMinSizeKm, 0.001, 10000, 0.01f, 3, " km",
            "Shorter steps look smoother and cost more GPU time.");
        ConsoleUi.DragRow("Most step", "onion-dust-step-max", ref _editor.StepMaxSizeKm, 0.001, 100000, 1f, 1, " km");
        ConsoleUi.DragRow("Step scale", "onion-dust-step-scale", ref _editor.StepScale, 0.0001f, 1f, 0.0005f, 4);
        ConsoleUi.CheckboxRow("Fade into the rocks", "onion-dust-fade", ref _editor.FadeToMeshes);
    }

    private void RenderRockFieldSection()
    {
        if (!ConsoleUi.Fold("Rocks", "onion-rocks")) return;
        ConsoleUi.DragRow("Rock size", "onion-rock-size", ref _editor.ObjectSizeM, 0.1, 5000, 0.1f, 2, " m");
        ConsoleUi.DragRow("Density", "onion-rock-density", ref _editor.ObjectDensityPerKm3, 1, 1000000, 10f, 0, " /km3");
        ConsoleUi.DragRow("Draw distance", "onion-rock-distance", ref _editor.ObjectRenderDistanceKm, 1, 500, 0.5f, 1, " km");
        ConsoleUi.DragRow("Thickness", "onion-rock-thickness", ref _editor.ObjectThicknessKm, 0.01, 1000, 0.05f, 2, " km");
        RenderInstanceEstimate();

        ConsoleUi.Gap();
        _textures.IdRow("Colour", "diffuse", _controller.Catalog.TextureIds, ref _editor.DiffuseId, StockTextureLabel);
        _textures.IdRow("Normal", "normal", _controller.Catalog.NormalTextureIds, ref _editor.NormalId, StockTextureLabel, "Surface bumps.");
        _textures.IdRow("Material", "pbr", _controller.Catalog.TextureIds, ref _editor.PbrId, StockTextureLabel,
            "Ambient occlusion, roughness and metal (AoRoughMetal).");

        ConsoleUi.Gap();
        ConsoleUi.Hint("Meshes by size on screen, the closest (LOD 0) first.");
        ConsoleUi.Gap();
        for (int i = 0; i < _editor.Lods.Count; i++)
        {
            var lod = _editor.Lods[i];
            ImGui.PushID(i);
            ConsoleUi.DragRow($"LOD {i} from", "onion-lod-size", ref lod.MinScreenSizePixels, 0.5f, 512f, 0.5f, 0, " px");
            _meshes.IdRow($"LOD {i} mesh", "mesh", _controller.Catalog.MeshIds, ref lod.MeshId, StockMeshLabel);
            ImGui.PopID();
        }
        RenderMeshCostSummary();

        ConsoleUi.Gap();
        float width = ConsoleUi.ButtonColumn(3);
        if (ConsoleUi.Button("ADD LOD", width, id: "onion-lod-add", enabled: _editor.Lods.Count < RingDefinition.MaxLods))
        {
            float last = _editor.Lods.Count > 0 ? _editor.Lods[^1].MinScreenSizePixels : 64f;
            _editor.Lods.Add(new RingLodDefinition(Math.Max(1f, last / 2f)));
        }
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("REMOVE LAST LOD", width, id: "onion-lod-remove", enabled: _editor.Lods.Count > 1))
            _editor.Lods.RemoveAt(_editor.Lods.Count - 1);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("STOCK LODS", width, id: "onion-lod-stock")) _editor.ResetLodsToStock();
    }

    /// <summary>Mirrors PlanetaryRingsRenderData's chunk sizing so the cost of density x distance is visible.</summary>
    private void RenderInstanceEstimate()
    {
        double areaKm = _editor.ObjectRenderDistanceKm * 2.0;
        double perChunk = _editor.ObjectDensityPerKm3 * areaKm * areaKm * areaKm / (40.0 * 40.0 * 40.0);
        const double stock = 3125.0;
        string text = $"About {perChunk:N0} rocks in a chunk, {stock:N0} for a stock ring";
        if (perChunk > stock * 8) ConsoleUi.Error(text + ": very heavy.");
        else if (perChunk > stock * 3) ConsoleUi.Warning(text + ": heavy.");
        else ConsoleUi.Hint(text + ".");
    }

    private void RenderMeshCostSummary()
    {
        for (int i = 0; i < _editor.Lods.Count; i++)
        {
            string id = _editor.Lods[i].MeshId;
            if (id.Length == 0) continue;
            int indexCount = _controller.Catalog.GetMeshIndexCount(id);
            if (indexCount == 0) indexCount = _controller.MeshFactory.GetConvertedIndexCount(id);
            RockyUi.MeshCost(i, indexCount);
        }
    }
}
