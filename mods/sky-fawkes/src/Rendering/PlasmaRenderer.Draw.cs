using System.Numerics;
using System.Runtime.InteropServices;
using Brutal;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Core;
using KSA;
using KSA.Rendering;
using RenderCore;
using SkyFawkes.Gpu;
using SkyFawkes.Physics;

namespace SkyFawkes.Rendering;

/// <summary>The drawing side. In each view the gas of every craft is marched at half resolution, joined with the scene,
/// and streamers and sparks are added over it at full resolution; the soft glow round the streamers goes with the gas, up
/// close at a quarter of the resolution (<see cref="DrawQuarters"/>). The scene's depth is sampled, never attached.</summary>
internal sealed unsafe partial class PlasmaRenderer
{
    /// <summary>No streamers while the body's radius covers fewer pixels than this, and all of them from
    /// <see cref="StreamerFullPixels"/> on: as long as the craft can be made out it has the same streamers at every
    /// distance. Below that it is a streak, their number follows its size and the fewer are wider.</summary>
    private const float StreamerMinPixels = DetailPlanner.LeastPixels;

    private const float StreamerFullPixels = 2f * DetailPlanner.StreakPixels;
    private const int MinStreamers = 36;

    /// <summary><see cref="DrawPush.Layer"/> of the plume round the streamers, drawn at half the view's resolution or
    /// less (<see cref="QuarterLayer"/>; it is wide and soft, and from inside the trail each covers most of the view), and
    /// of the strands, drawn at the full one at every distance.</summary>
    private const uint PlumeLayer = 1, StrandLayer = 2;

    /// <summary><see cref="DrawPush.Layer"/> of the strands that pass close by the camera and are spread out for it
    /// (Streamer.vert): drawn with the plume's resolution after it, so that they lie over it as the strands
    /// at full resolution do. Only for a craft the camera is within <see cref="CloseRadii"/> body radii of, by its box
    /// drawn out to the end of its streamers: NEAR_FAR of Streamer.vert and what a streamer wanders off behind the
    /// box. The shader is told (<see cref="CraftDraw.Copies"/>.Z), and spreads no strand of another craft.</summary>
    private const uint CloseLayer = 3;

    private const float CloseRadii = 5f + 3f;

    /// <summary>Added to a <see cref="DrawPush.Layer"/> that is drawn at a quarter of the view's resolution: the plume and
    /// the close layer of a craft the camera is close to, which are then so wide on the screen that it does not show and
    /// cover it many times over. And the layer of the draw that lays that target over the half-resolution one
    /// (GlowJoin.frag). Sync with Glow.glsl.</summary>
    private const uint QuarterLayer = 4, UpLayer = 8;

    /// <summary>The longest streamer over the length that is set (Streamer.vert).</summary>
    private const float MostStreamerLength = 1.15f;

    /// <summary>All sparks while the craft can be made out, as with the streamers; finer than a pixel they fade
    /// (Spark.vert).</summary>
    private const float SparkMinPixels = DetailPlanner.StreakPixels;

    private const float SparkFullPixels = 2f * DetailPlanner.StreakPixels;

    /// <summary>Vertices of one streamer, one spark and the box round the gas.</summary>
    private const int StreamerVertices = 144, PlumeVertices = 72, SparkVertices = 6, BoxVertices = 36;

    /// <summary>One craft that is in sight of the view being recorded.</summary>
    private struct ViewCraft
    {
        public VkDescriptorSet Box;
        public DrawPush Push;
        public int Streamers, Sparks;

        /// <summary>The camera is near enough to its trail for strands to pass close by it.</summary>
        public bool Close;

        /// <summary>Its plume and those strands go to the quarter-resolution target.</summary>
        public bool Quarter;

        /// <summary>The part of the half-resolution target its gas can cover.</summary>
        public int Left, Top, Right, Bottom;

        public double Distance;
    }

    private readonly List<ViewCraft> _view = new(16);

    /// <summary>Draws written into this frame's part of the crafts buffer.</summary>
    private int _written;

    /// <summary><c>Program.FrameNumber</c> of the last frame whose main view the glass site took.</summary>
    private ulong _mainViewFrame = ulong.MaxValue;

    /// <summary>
    /// Called from the <c>PartModelGlass.Shared.WriteCommandsColor</c> prefix: when the main view is from inside a craft
    /// (the game draws its interior: IVA), draws its plasma before the game draws the window glass, and the translucency
    /// postfix then leaves the main view alone for the rest of the frame. The glass writes depth and blends over what is
    /// already in the colour target, so the plasma outside a window shows through it, dimmed as the stars are. Every other
    /// main view is drawn after the translucency pass: from outside, the plasma lies in front of a craft's glass.
    /// </summary>
    public void DrawBeforeGlass(IViewport viewport, CommandBuffer commands)
    {
        if (!DrawsBeforeGlass(viewport)) return;
        _mainViewFrame = Program.FrameNumber;
        int before = _current.Marched;
        DrawCore(viewport, commands);
        _current.BeforeGlass += _current.Marched - before;
    }

    public static bool DrawsBeforeGlass(IViewport? viewport) =>
        viewport is not null && viewport.IsMain() && viewport.RendersInterior();

    /// <summary>Called from the <c>SuperMeshRenderSystem.RenderTranslucencyPass</c> postfix, for every view.</summary>
    /// <param name="insidePass">A render pass of the game's is still open: nothing can be drawn then. The game never calls
    /// it so.</param>
    public void Draw(IViewport viewport, CommandBuffer commands, bool insidePass)
    {
        if (insidePass || (_mainViewFrame == Program.FrameNumber && viewport is not null && viewport.IsMain())) return;
        DrawCore(viewport, commands);
    }

    private void DrawCore(IViewport? viewport, CommandBuffer commands)
    {
        // Without this frame's compute pass there is no slot for the parameters.
        if (_disposed || _failed || _items.Count == 0 || viewport is null || _computedFrame != Program.FrameNumber) return;
        try
        {
            DrawView(viewport, commands);
        }
        catch (Exception ex)
        {
            Fail("drawing", ex);
        }
        finally
        {
            GameProfiler.EndGpu(commands);
        }
    }

    private void DrawView(IViewport viewport, CommandBuffer commands)
    {
        // The colour is the multisampled attachment when there is one (the game resolves it later), the depth the
        // resolved image.
        if (!_hasPasses || !_noiseReady || !IsPlasmaView(viewport)
            || viewport.OffscreenTarget is not { ColorAttachment: { } color, DepthImage: { } depth } target) return;

        int2 size = Program.CompositeViewportSizeOverride ?? viewport.Size;
        (int width, int height) = (Math.Min(size.X, (int)target.Extent.Width), Math.Min(size.Y, (int)target.Extent.Height));
        if (width < 2 || height < 2) return;
        PrepareView(viewport, target, width, height);
        if (_view.Count == 0) return;
        _view.Sort(static (a, b) => b.Distance.CompareTo(a.Distance));

        Span<ViewCraft> view = CollectionsMarshal.AsSpan(_view);
        (int left, int top, int right, int bottom) = (int.MaxValue, int.MaxValue, 0, 0);
        bool streamers = false, sparks = false, quarters = false;
        foreach (ref readonly ViewCraft craft in view)
        {
            (left, top) = (Math.Min(left, craft.Left), Math.Min(top, craft.Top));
            (right, bottom) = (Math.Max(right, craft.Right), Math.Max(bottom, craft.Bottom));
            streamers |= craft.Streamers > 0;
            sparks |= craft.Sparks > 0;
            quarters |= craft.Quarter;
            _current.Streamers += craft.Streamers;
            _current.Sparks += craft.Sparks;
        }

        _current.Marched += view.Length;
        RenderImage half = HalfTarget((width + 1) / 2, (height + 1) / 2);
        VkDescriptorSet shared = ViewSetOf(depth, half);
        VkPipeline[] pipelines = ViewPipelines(target);
        Span<VkImageMemoryBarrier2> images = stackalloc VkImageMemoryBarrier2[3];

        // March.
        GameProfiler.BeginGpu(GameProfiler.Gpu.Glow, commands);
        var batch = new BarrierBatch(images);
        batch.Add(half, ImageBarrierInfo.Presets.ColorAttachmentReadWrite, inForceBarrier: true);
        batch.Add(depth, ImageBarrierInfo.Presets.DepthSampledReadF, inForceBarrier: true);
        batch.SubmitAndFlush(commands);
        // The join reads a pixel beyond the edge of what was marched.
        VkRect2D area = Rect(Math.Max(left - 1, 0), Math.Max(top - 1, 0), Math.Min(right + 1, (width + 1) / 2), Math.Min(bottom + 1, (height + 1) / 2));
        Begin(commands, half.ImageView, area, VkAttachmentLoadOp.Clear);
        SetView(commands, 0.5f * width, 0.5f * height, in area);
        commands.BindPipeline(VkPipelineBindPoint.Graphics, _glowPipeline);
        foreach (ref readonly ViewCraft craft in view)
        {
            SetScissor(commands, Rect(craft.Left, craft.Top, craft.Right, craft.Bottom));
            Bind(commands, shared, in craft);
            commands.Draw(BoxVertices, 1, 0, 0);
        }

        bool bound = false;
        foreach (ref ViewCraft craft in view)
        {
            if (craft.Streamers == 0 || craft.Quarter) continue;
            if (!bound) commands.BindPipeline(VkPipelineBindPoint.Graphics, _plumePipeline);
            bound = true;
            SetScissor(commands, Rect(craft.Left, craft.Top, craft.Right, craft.Bottom));
            craft.Push.Layer = PlumeLayer;
            Bind(commands, shared, in craft);
            commands.Draw(PlumeVertices, craft.Streamers, 0, 0);
            craft.Push.Layer = StrandLayer;
        }

        foreach (ref ViewCraft craft in view)
        {
            if (!craft.Close || craft.Quarter) continue;
            if (!bound) commands.BindPipeline(VkPipelineBindPoint.Graphics, _plumePipeline);
            bound = true;
            SetScissor(commands, Rect(craft.Left, craft.Top, craft.Right, craft.Bottom));
            craft.Push.Layer = CloseLayer;
            Bind(commands, shared, in craft);
            commands.Draw(StreamerVertices, craft.Streamers, 0, 0);
            craft.Push.Layer = StrandLayer;
        }

        commands.EndRendering();
        if (quarters) DrawQuarters(commands, depth, half, shared, width, height, (left, top, right, bottom), in area);

        batch = new BarrierBatch(images);
        batch.Add(half, ImageBarrierInfo.Presets.SampledReadF, inForceBarrier: true);
        batch.Add(color, ImageBarrierInfo.Presets.ColorAttachmentReadWrite, inForceBarrier: true);
        batch.SubmitAndFlush(commands);

        // Join, then what is drawn at full resolution.
        VkRect2D whole = Rect(0, 0, width, height);
        Begin(commands, color.GetRenderView(), whole, VkAttachmentLoadOp.Load);
        SetView(commands, width, height, Rect(2 * left, 2 * top, Math.Min(2 * right, width), Math.Min(2 * bottom, height)));
        commands.BindPipeline(VkPipelineBindPoint.Graphics, pipelines[(int)Draws.Join]);
        Bind(commands, shared, in view[0]);
        commands.Draw(3, 1, 0, 0);
        GameProfiler.EndGpu(commands);

        if (streamers || sparks)
        {
            GameProfiler.BeginGpu(GameProfiler.Gpu.Streamers, commands);
            SetScissor(commands, whole);
            for (Draws kind = Draws.Streamers; kind <= Draws.Sparks; kind++)
            {
                bound = false;
                foreach (ref readonly ViewCraft craft in view)
                {
                    int count = kind == Draws.Streamers ? craft.Streamers : craft.Sparks;
                    if (count == 0) continue;
                    if (!bound) commands.BindPipeline(VkPipelineBindPoint.Graphics, pipelines[(int)kind]);
                    bound = true;
                    Bind(commands, shared, in craft);
                    commands.Draw(kind == Draws.Streamers ? StreamerVertices : SparkVertices, count, 0, 0);
                }
            }

            GameProfiler.EndGpu(commands);
        }

        commands.EndRendering();
        batch = new BarrierBatch(images);
        batch.Add(depth, ImageBarrierInfo.Presets.DepthStencilAttachmentReadWrite, inForceBarrier: true);
        batch.SubmitAndFlush(commands);
    }

    /// <summary>The soft layers of the craft the camera is close to: into a target a quarter of the view's size, which is
    /// then laid over the half-resolution one.</summary>
    /// <param name="covered">The part of the half-resolution target any craft's gas can cover.</param>
    /// <param name="area">And what is laid over of it.</param>
    private void DrawQuarters(CommandBuffer commands, RenderImage depth, RenderImage half, VkDescriptorSet shared, int width, int height,
        (int Left, int Top, int Right, int Bottom) covered, in VkRect2D area)
    {
        RenderImage quarter = QuarterTarget();
        VkDescriptorSet laid = ViewSetOf(depth, quarter);
        Span<VkImageMemoryBarrier2> images = stackalloc VkImageMemoryBarrier2[1];
        var batch = new BarrierBatch(images);
        batch.Add(quarter, ImageBarrierInfo.Presets.ColorAttachmentReadWrite, inForceBarrier: true);
        batch.SubmitAndFlush(commands);
        // The join reads a pixel beyond the edge of what was drawn, and lays a pixel beyond the edge of the half's.
        VkRect2D drawn = Rect(Math.Max(covered.Left / 2 - 2, 0), Math.Max(covered.Top / 2 - 2, 0),
            Math.Min((covered.Right + 1) / 2 + 2, (width + 3) / 4), Math.Min((covered.Bottom + 1) / 2 + 2, (height + 3) / 4));
        Begin(commands, quarter.ImageView, drawn, VkAttachmentLoadOp.Clear);
        SetView(commands, 0.25f * width, 0.25f * height, in drawn);
        commands.BindPipeline(VkPipelineBindPoint.Graphics, _plumePipeline);
        Span<ViewCraft> view = CollectionsMarshal.AsSpan(_view);
        for (int pass = 0; pass < 2; pass++)
        {
            // The strands after every craft's plume, as at half resolution.
            (uint layer, int vertices) = pass == 0 ? (PlumeLayer, PlumeVertices) : (CloseLayer, StreamerVertices);
            foreach (ref ViewCraft craft in view)
            {
                if (!craft.Quarter) continue;
                SetScissor(commands, Rect(craft.Left / 2, craft.Top / 2, (craft.Right + 1) / 2, (craft.Bottom + 1) / 2));
                craft.Push.Layer = layer | QuarterLayer;
                Bind(commands, shared, in craft);
                commands.Draw(vertices, craft.Streamers, 0, 0);
                craft.Push.Layer = StrandLayer;
            }
        }

        commands.EndRendering();
        batch = new BarrierBatch(images);
        batch.Add(quarter, ImageBarrierInfo.Presets.SampledReadF, inForceBarrier: true);
        batch.SubmitAndFlush(commands);
        Begin(commands, half.ImageView, area, VkAttachmentLoadOp.Load);
        SetView(commands, 0.5f * width, 0.5f * height, in area);
        commands.BindPipeline(VkPipelineBindPoint.Graphics, _upPipeline);
        ref ViewCraft any = ref view[0];
        any.Push.Layer = UpLayer;
        Bind(commands, laid, in any);
        commands.Draw(3, 1, 0, 0);
        any.Push.Layer = StrandLayer;
        commands.EndRendering();
    }

    /// <summary>Fills <see cref="_view"/> with the craft whose gas this view can see, and writes their parameters.</summary>
    private void PrepareView(IViewport viewport, RenderTarget target, int width, int height)
    {
        _view.Clear();
        Camera camera = viewport.GetCamera();
        float4x4 viewProjection = camera.MVP.viewProjection;
        float focal = FocalPixels(camera, target);
        Vehicle? inside = viewport.RendersInterior() ? camera.Following as Vehicle : null;
        Span<CraftDraw> draws = _craftsMemory.AsSpan<CraftDraw>().Slice((int)_frameIndex * MaxDraws, MaxDraws);
        foreach (ref readonly PlasmaDrawItem item in CollectionsMarshal.AsSpan(_items))
        {
            if (item.Gas.Box is not { HasField: true } box || item.Vehicle is not { IsDisposed: false } vehicle || _written >= MaxDraws) continue;
            GasPlacement place = item.Gas.Placement;
            if (place.Cells != box.Cells || !(place.CellSize > 0f)) continue;

            float h = place.CellSize;
            Vector3 x = place.AxisX * h, y = place.AxisY * h, z = place.Flow * h;
            var cellToAsmb = new double4x4(
                x.X, x.Y, x.Z, 0.0, y.X, y.Y, y.Z, 0.0, z.X, z.Y, z.Z, 0.0, place.Origin.X, place.Origin.Y, place.Origin.Z, 1.0);
            double4x4 cellToEgo = cellToAsmb * vehicle.GetMatrixAsmb2Ego(camera);
            double3 t = cellToEgo.Translation;
            if (!IsFinite(t)) continue;
            double scale = -1.0 / ((double)h * h);
            var cameraCell = new Vector3(
                (float)(double3.Dot(t, cellToEgo.X.XYZ) * scale),
                (float)(double3.Dot(t, cellToEgo.Y.XYZ) * scale),
                (float)(double3.Dot(t, cellToEgo.Z.XYZ) * scale));

            PlasmaFrame frame = item.Frame;
            float radius = MathF.Max(frame.BodyRadius / h, 1f);
            float trail = MathF.Max(frame.TrailLength / h, 1f);
            float4x4 cellToClip = float4x4.Pack(in cellToEgo) * viewProjection;
            float end = MathF.Max(box.Cells * 2f, place.BackStation + trail);
            var craft = new ViewCraft { Box = box.DrawSet, Distance = Vector3.Distance(cameraCell, new Vector3(0.5f * box.Cells, 0.5f * box.Cells, box.Cells)) * (double)h };
            float pixels = focal * frame.BodyRadius / (float)Math.Max(craft.Distance, frame.BodyRadius);
            float boost = FarLook.Boost(FarLook.Distance(pixels, height), frame.FarStart * FarLook.StartRadii, frame.FarGlow);
            float presence = FarLook.Presence(pixels, DetailPlanner.LeastPixels);
            // Its box is there for another view.
            if (!(presence > 0f)) continue;
            float glare = _sliceView == 0 ? FarLook.Glare(pixels, height, boost) : 0f;
            float stride = DetailPlanner.Stride(radius, pixels);
            Vector2 copies = item.Gas.Copies = _sliceView == 0 ? DetailPlanner.Copies(stride) : default;
            float longest = NonNegative(frame.StreamerLength / h) * FarLook.Stretch(boost);
            // Streamers can run on behind the trail, and the plume round them is wider than the box.
            float margin = longest > 0f ? radius : 0f;
            if (!Cover(in cellToClip, -margin, box.Cells + margin, -margin, MathF.Max(end, place.BackStation + longest * MostStreamerLength) + margin, width, height, ref craft)) continue;

            craft.Streamers = longest > 0f && frame.StreamerBrightness > 0f && _sliceView == 0 ? Few(frame.StreamerCount, MinStreamers, pixels, StreamerMinPixels, StreamerFullPixels) : 0;
            craft.Sparks = frame.SparkRate > 0f && frame.SparkBrightness > 0f && _sliceView == 0 ? Few(frame.SparkCount, 1, pixels, SparkMinPixels, SparkFullPixels) : 0;
            var beyond = Vector3.Max(Vector3.Max(-cameraCell, cameraCell - new Vector3(box.Cells, box.Cells, place.BackStation + longest * MostStreamerLength)), Vector3.Zero);
            craft.Close = craft.Streamers > 0 && beyond.Length() < CloseRadii * radius && !ReferenceEquals(vehicle, inside);
            craft.Quarter = craft.Close && !_fineGlow;
            if (_sliceView == 0) (item.Gas.CloseStrands, item.Gas.QuarterGlow) = (craft.Close, craft.Quarter);
            // The first of the sparks is the glare (Spark.vert).
            if (glare > 0f) craft.Sparks++;
            float slender = frame.Slenderness;
            float wider = MathF.Sqrt(MathF.Min(LookTuning.SurfacePoints / (Math.Max(craft.Streamers, 1) * slender), LookTuning.StreamerWidening));

            draws[_written] = new CraftDraw
            {
                CellToClip = cellToClip,
                Camera = new Vector4(cameraCell, frame.Phase),
                Layer = new Vector4(frame.ShockRadiance * (NonNegative(frame.ShockBrightness) * LookTuning.LayerGlow * presence / radius), _sliceView),
                Wake = new Vector4(frame.WakeRadiance * (NonNegative(frame.TrailBrightness) * LookTuning.TrailGlow * presence / radius), trail),
                Hull = new Vector4(frame.HullRadiance * presence, ReferenceEquals(vehicle, inside) ? 1f : 0f),
                Size = new Vector4(box.Cells, 2f * box.Cells, radius, place.BackStation),
                Streak = new Vector4(frame.StreakContrast, (frame.Seed & 0xFF) / 255f, DetailPlanner.Step(_quality.StepCells, stride, copies), _quality.MaxSteps),
                Trail = new Vector4(frame.Raggedness, focal * h,
                    LookTuning.LayerDepth * NonNegative(frame.FrontOpacity) / radius, LookTuning.TrailDepth * NonNegative(frame.TrailOpacity) / radius),
                CellFromAsmbX = place.CellRow(place.AxisX),
                CellFromAsmbY = place.CellRow(place.AxisY),
                CellFromAsmbZ = place.CellRow(place.Flow),
                Streamer = new Vector4(longest, LookTuning.StreamerWidth * frame.StreamerWidth * radius * slender * wider, LookTuning.StreamerGlow * NonNegative(frame.StreamerBrightness) * MathF.Sqrt(slender) * wider * presence,
                    LookTuning.StreamerDepth * NonNegative(frame.TrailOpacity)),
                Ribbon = new Vector4(NonNegative(frame.StreamerTaper), NonNegative(frame.StreamerVariation), slender, NonNegative(frame.PlumeGlow)),
                Spark = new Vector4(frame.SparkRate, LookTuning.SparkGlow * NonNegative(frame.SparkBrightness) * presence, frame.SparkLength, frame.SparkSize),
                Hot = new Vector4(frame.ShockRadiance, boost),
                Cool = new Vector4(frame.WakeRadiance, glare),
                Copies = new Vector4(copies, craft.Close ? 1f : 0f, 0f),
            };
            craft.Push = new DrawPush { Craft = _frameIndex * MaxDraws + (uint)_written, Layer = StrandLayer, Pixel = new Vector2(1f / width, 1f / height) };
            _written++;
            _view.Add(craft);
        }
    }

    private static int Few(int count, int least, float pixels, float none, float all)
    {
        if (count <= 0 || !(pixels >= none)) return 0;
        return Math.Clamp((int)(count * Math.Min(pixels / all, 1f)), Math.Min(least, count), count);
    }

    /// <summary>The half-resolution pixels that a box of cells can cover: from near to far both ways across.</summary>
    /// <returns>False when it is out of sight.</returns>
    private static bool Cover(in float4x4 m, float near, float far, float from, float to, int width, int height, ref ViewCraft craft)
    {
        (craft.Left, craft.Top, craft.Right, craft.Bottom) = (0, 0, (width + 1) / 2, (height + 1) / 2);
        (float left, float top, float right, float bottom) = (float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
        int behind = 0;
        for (int i = 0; i < 8; i++)
        {
            float px = (i & 1) == 0 ? near : far, py = (i & 2) == 0 ? near : far, pz = i < 4 ? from : to;
            float w = m.X.W * px + m.Y.W * py + m.Z.W * pz + m.W.W;
            if (w < 1e-3f)
            {
                behind++;
                continue;
            }

            float x = (m.X.X * px + m.Y.X * py + m.Z.X * pz + m.W.X) / w, y = (m.X.Y * px + m.Y.Y * py + m.Z.Y * pz + m.W.Y) / w;
            (left, right) = (MathF.Min(left, x), MathF.Max(right, x));
            (top, bottom) = (MathF.Min(top, y), MathF.Max(bottom, y));
        }

        if (behind == 8) return false;
        // Reaches behind the camera: anywhere in the view.
        if (behind > 0) return true;
        int l = (int)MathF.Floor((Math.Clamp(left, -1f, 1f) * 0.5f + 0.5f) * width * 0.5f);
        int r = (int)MathF.Ceiling((Math.Clamp(right, -1f, 1f) * 0.5f + 0.5f) * width * 0.5f);
        int u = (int)MathF.Floor((Math.Clamp(top, -1f, 1f) * 0.5f + 0.5f) * height * 0.5f);
        int d = (int)MathF.Ceiling((Math.Clamp(bottom, -1f, 1f) * 0.5f + 0.5f) * height * 0.5f);
        if (r <= l || d <= u) return false;
        (craft.Left, craft.Top, craft.Right, craft.Bottom) = (l, u, Math.Min(r, craft.Right), Math.Min(d, craft.Bottom));
        return true;
    }

    private void Bind(CommandBuffer commands, VkDescriptorSet shared, in ViewCraft craft)
    {
        Span<VkDescriptorSet> sets = stackalloc VkDescriptorSet[2];
        (sets[0], sets[1]) = (shared, craft.Box);
        commands.BindDescriptorSets(VkPipelineBindPoint.Graphics, _glowLayout, 0, sets, default);
        commands.PushConstants(_glowLayout, DrawStages, ByteSize.Zero, craft.Push);
    }

    private static void Begin(CommandBuffer commands, VkImageView view, VkRect2D area, VkAttachmentLoadOp load)
    {
        var attachment = new VkRenderingAttachmentInfo
        {
            ImageLayout = VkImageLayout.ColorAttachmentOptimal,
            ImageView = view,
            ResolveMode = VkResolveModeFlags.None,
            LoadOp = load,
            StoreOp = VkAttachmentStoreOp.Store,
        };
        var rendering = new VkRenderingInfo { RenderArea = area, LayerCount = 1, ColorAttachmentCount = 1, ColorAttachments = &attachment };
        commands.BeginRendering(in rendering);
    }

    private static void SetView(CommandBuffer commands, float width, float height, in VkRect2D scissor)
    {
        var viewport = new VkViewport { X = 0f, Y = 0f, Width = width, Height = height, MinDepth = 0f, MaxDepth = 1f };
        commands.SetViewport(0, new ReadOnlySpan<VkViewport>(in viewport));
        SetScissor(commands, in scissor);
    }

    private static void SetScissor(CommandBuffer commands, in VkRect2D scissor) =>
        commands.SetScissor(0, new ReadOnlySpan<VkRect2D>(in scissor));

    private static VkRect2D Rect(int left, int top, int right, int bottom) => new()
    {
        Offset = new VkOffset2D(left, top),
        Extent = new VkExtent2D(Math.Max(right - left, 1), Math.Max(bottom - top, 1)),
    };
}
