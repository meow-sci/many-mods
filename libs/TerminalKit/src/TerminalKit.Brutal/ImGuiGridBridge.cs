using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using Brutal.VulkanApi;
using TerminalKit.Text.Grid;

namespace TerminalKit.Brutal;

/// <summary>
/// What an ImGui draw callback needs from the renderer backend that is replaying the draw data: the
/// command buffer being recorded and the open dynamic-rendering scope's formats, plus the draw data's
/// display rectangle and framebuffer scale.
/// </summary>
public readonly record struct ImGuiRenderContext(
    CommandBuffer CommandBuffer,
    VkFormat ColorFormat,
    VkFormat DepthFormat,
    VkSampleCountFlags Samples,
    float2 DisplayPos,
    float2 DisplaySize,
    float2 FramebufferScale);

/// <summary>
/// Supplies the <see cref="ImGuiRenderContext"/> from inside a draw callback when no
/// <see cref="ImGuiGridBridge.BeginRender(in ImGuiRenderContext)"/> scope is open. Must not allocate.
/// </summary>
public delegate bool ImGuiRenderContextResolver(out ImGuiRenderContext context);

/// <summary>
/// Called around every grid draw <see cref="ImGuiGridBridge"/> records (from inside the ImGui draw callback, with
/// the command buffer being recorded), so a host can measure the grids' cost: open profiler zones in
/// <see cref="BeforeDraw"/> (CPU time, GPU timestamps) and close them in <see cref="AfterDraw"/>. Must not allocate
/// or throw.
/// </summary>
public interface IGridDrawObserver
{
    /// <summary>Before the draw's commands are recorded into <paramref name="commandBuffer"/>; the value returned
    /// is handed to <see cref="AfterDraw"/>.</summary>
    int BeforeDraw(CommandBuffer commandBuffer);

    /// <summary>After the draw's commands were recorded (also when recording failed).</summary>
    void AfterDraw(CommandBuffer commandBuffer, int token);
}

/// <summary>
/// Draws TerminalKit grids inside ImGui windows, in ImGui's draw order (over what the window drew
/// before, under what it draws after, clipped by its clip rect).
/// <para>
/// <see cref="AddGrid"/> (UI code, between <c>ImGui.Begin</c>/<c>End</c>) stores a draw request in a
/// preallocated ring and adds an <c>ImDrawList</c> user callback whose user data is the request's slot
/// and sequence number (no copy, no allocation). When the backend replays the draw data it calls the
/// callback; the callback sets the viewport and scissor (the ImGui clip rect), builds the
/// display-to-clip transform and calls <see cref="TerminalGridRenderer.Draw"/>.
/// </para>
/// <para>
/// The backend does not pass the command buffer to user callbacks, so the host provides it: either
/// open a scope around the backend's render call (<see cref="BeginRender(in ImGuiRenderContext)"/> /
/// <see cref="EndRender"/>, e.g. a Harmony prefix/postfix on it), or set <see cref="ContextResolver"/>
/// to read the backend's render state at callback time. KSA's <c>ImGuiBackendVulkanImpl.RenderDrawData</c>
/// publishes a <c>RenderState</c> (command buffer, colour/depth format, sample count, clip offset and
/// scale, framebuffer size) through <c>ImGui.GetPlatformIO().Renderer_RenderState</c> for exactly
/// this, and it works for every viewport and every backend instance.
/// </para>
/// <para>
/// KSA's backend calls a user callback with a copy of the <c>ImDrawCmd</c>, treats
/// <c>ImDrawCallback_ResetRenderState</c> (-8) itself, and after every callback calls its
/// <c>SetupRenderState</c> again (pipeline, vertex/index buffers, viewport, push constants) and
/// re-binds its descriptor set and scissor on its next draw, so nothing needs restoring here.
/// </para>
/// Render thread only (the ImGui thread).
/// </summary>
public static unsafe class ImGuiGridBridge
{
    private static Request[] s_requests = new Request[256];
    private static uint s_sequence;
    private static TerminalGridRenderer? s_renderer;
    private static bool s_inScope;
    private static ImGuiRenderContext s_scope;

    /// <summary>Fallback for callbacks outside a <see cref="BeginRender(in ImGuiRenderContext)"/> scope.</summary>
    public static ImGuiRenderContextResolver? ContextResolver { get; set; }

    /// <summary>Optional hooks around every grid draw the bridge records (a host's profiler zones), or null.</summary>
    public static IGridDrawObserver? DrawObserver { get; set; }

    /// <summary>The last exception a callback swallowed (an exception must not unwind into native ImGui).</summary>
    public static Exception? LastError { get; private set; }

    /// <summary>Callbacks that failed since <see cref="Attach"/>.</summary>
    public static int ErrorCount { get; private set; }

    /// <summary>Callbacks that found no render context (nothing drawn).</summary>
    public static int MissingContextCount { get; private set; }

    /// <summary>
    /// Connects the bridge to a renderer. <paramref name="capacity"/> is the request ring size: it must
    /// exceed the grids added between two renders of the same draw data (a request older than that is
    /// skipped, never drawn wrong).
    /// </summary>
    public static void Attach(TerminalGridRenderer renderer, int capacity = 256)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        s_renderer = renderer;
        if (s_requests.Length != capacity)
        {
            s_requests = new Request[Math.Max(16, capacity)];
        }

        ErrorCount = 0;
        MissingContextCount = 0;
        LastError = null;
    }

    public static void Detach()
    {
        s_renderer = null;
        Array.Clear(s_requests);
    }

    /// <summary>Opens a render scope: callbacks until <see cref="EndRender"/> draw with this context.</summary>
    public static void BeginRender(in ImGuiRenderContext context)
    {
        s_scope = context;
        s_inScope = true;
    }

    public static void BeginRender(CommandBuffer commandBuffer, VkFormat colorFormat, VkSampleCountFlags samples,
        float2 displayPos, float2 displaySize, float2 framebufferScale)
        => BeginRender(new ImGuiRenderContext(commandBuffer, colorFormat, VkFormat.Undefined, samples, displayPos, displaySize, framebufferScale));

    public static void EndRender()
    {
        s_inScope = false;
        s_scope = default;
    }

    /// <summary>
    /// Queues a grid draw into <paramref name="drawList"/> (usually <c>ImGui.GetWindowDrawList()</c>).
    /// The grid is drawn with its top-left at <paramref name="origin"/> (ImGui display coordinates;
    /// snapped to a whole framebuffer pixel when <paramref name="scale"/> is 1, so nearest atlas
    /// sampling is exact) and one grid pixel = <paramref name="scale"/> framebuffer pixels. Build the
    /// geometry at framebuffer resolution (font size times the framebuffer scale) and keep scale 1 for
    /// crisp text. <paramref name="clipRect"/> (grid pixels) defaults to the whole grid.
    /// <paramref name="geometry"/> must not change again before the draw data is rendered.
    /// </summary>
    public static bool AddGrid(ImDrawListPtr drawList, GridGpuHandle grid, GridGeometry geometry, float2 origin,
        float scale = 1f, float4? clipRect = null)
    {
        if (s_renderer == null || grid.IsDisposed || geometry.Count == 0 || drawList.IsNull())
        {
            return false;
        }

        uint sequence = ++s_sequence;
        int slot = (int)(sequence % (uint)s_requests.Length);
        s_requests[slot] = new Request
        {
            Grid = grid,
            Geometry = geometry,
            Origin = origin,
            Scale = scale > 0f ? scale : 1f,
            Clip = clipRect ?? new float4(0f, 0f, geometry.Width, geometry.Height),
            Sequence = sequence,
        };

        nint userData = (nint)(((long)sequence << 32) | (uint)slot);
        drawList.AddCallback(&OnDraw, (global::Brutal.Pointers.Ptr)userData, 0u);
        return true;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void OnDraw(ImDrawList* parentList, ImDrawCmd* cmd)
    {
        try
        {
            Draw(cmd);
        }
        catch (Exception ex)
        {
            ErrorCount++;
            LastError = ex;
        }
    }

    private static void Draw(ImDrawCmd* cmd)
    {
        var renderer = s_renderer;
        if (renderer == null || cmd == null)
        {
            return;
        }

        long userData = cmd->UserCallbackData;
        int slot = (int)(uint)userData;
        uint sequence = (uint)((ulong)userData >> 32);
        if ((uint)slot >= (uint)s_requests.Length)
        {
            return;
        }

        ref var request = ref s_requests[slot];
        if (request.Sequence != sequence || request.Grid == null || request.Geometry == null)
        {
            return; // overwritten by a newer request: the ring was too small
        }

        ImGuiRenderContext context;
        if (s_inScope)
        {
            context = s_scope;
        }
        else if (ContextResolver == null || !ContextResolver(out context))
        {
            MissingContextCount++;
            return;
        }

        float2 fbScale = context.FramebufferScale;
        float fbWidth = context.DisplaySize.X * fbScale.X;
        float fbHeight = context.DisplaySize.Y * fbScale.Y;
        if (fbWidth <= 0f || fbHeight <= 0f || context.CommandBuffer.IsNull())
        {
            return;
        }

        // Scissor: the ImGui clip rect in framebuffer pixels, clamped, exactly as the backend does.
        float4 clip = cmd->ClipRect;
        float x0 = MathF.Max((clip.X - context.DisplayPos.X) * fbScale.X, 0f);
        float y0 = MathF.Max((clip.Y - context.DisplayPos.Y) * fbScale.Y, 0f);
        float x1 = MathF.Min((clip.Z - context.DisplayPos.X) * fbScale.X, fbWidth);
        float y1 = MathF.Min((clip.W - context.DisplayPos.Y) * fbScale.Y, fbHeight);
        if (x1 <= x0 || y1 <= y0)
        {
            return;
        }

        var cb = context.CommandBuffer;
        var observer = DrawObserver;
        int token = observer?.BeforeDraw(cb) ?? 0;
        try
        {
            Record(cb, renderer, in context, ref request, fbWidth, fbHeight, x0, y0, x1, y1);
        }
        finally
        {
            observer?.AfterDraw(cb, token);
        }
    }

    private static void Record(CommandBuffer cb, TerminalGridRenderer renderer, in ImGuiRenderContext context,
        ref Request request, float fbWidth, float fbHeight, float x0, float y0, float x1, float y1)
    {
        float2 fbScale = context.FramebufferScale;
        var viewport = new VkViewport { X = 0f, Y = 0f, Width = fbWidth, Height = fbHeight, MinDepth = 0f, MaxDepth = 1f };
        cb.SetViewport(0, new ReadOnlySpan<VkViewport>(ref viewport));
        var scissor = new VkRect2D
        {
            Offset = new VkOffset2D { X = (int)x0, Y = (int)y0 },
            Extent = new VkExtent2D { Width = (int)(x1 - x0), Height = (int)(y1 - y0) },
        };
        cb.SetScissor(0, new ReadOnlySpan<VkRect2D>(ref scissor));

        // Grid pixels -> framebuffer pixels -> clip space (Vulkan: y down, like ImGui).
        float s = request.Scale;
        float ox = (request.Origin.X - context.DisplayPos.X) * fbScale.X;
        float oy = (request.Origin.Y - context.DisplayPos.Y) * fbScale.Y;
        bool exact = s == 1f;
        if (exact)
        {
            ox = MathF.Round(ox);
            oy = MathF.Round(oy);
        }

        var transform = new float4x4(
            2f * s / fbWidth, 0f, 0f, 0f,
            0f, 2f * s / fbHeight, 0f, 0f,
            0f, 0f, 1f, 0f,
            2f * ox / fbWidth - 1f, 2f * oy / fbHeight - 1f, 0f, 1f);

        var target = new GridDrawTarget(context.ColorFormat, context.DepthFormat, context.Samples, GridTargetKind.Screen);
        renderer.Draw(cb, target, request.Grid!, request.Geometry!, transform, request.Clip, 1f,
            exact ? GridDrawFlags.None : GridDrawFlags.BilinearAtlas);
    }

    private struct Request
    {
        public GridGpuHandle? Grid;
        public GridGeometry? Geometry;
        public float2 Origin;
        public float Scale;
        public float4 Clip;
        public uint Sequence;
    }
}
