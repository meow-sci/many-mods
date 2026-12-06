using Brutal.ImGuiApi;
using Brutal.VulkanApi;
using KSA;
using purrTTY.Logging;
using TerminalKit.Brutal;

namespace purrTTY.Display.Rendering;

/// <summary>
/// purrTTY's one TerminalKit <see cref="TerminalGridRenderer"/> on KSA's Vulkan device: the shared
/// glyph mirrors of <see cref="TerminalText.Engine"/>, the grid pipelines, and the ImGui bridge wired
/// to KSA's ImGui backend (its published <c>Renderer_RenderState</c> gives a draw callback the command
/// buffer and target formats, the same way KSA's own gauges draw). Created lazily on the render
/// thread; render thread only.
/// </summary>
public static unsafe class TerminalGpu
{
    private static TerminalGridRenderer? s_renderer;
    private static bool s_failed;
    private static long s_imageBudgetBytes = 96L << 20;

    /// <summary>
    /// Kitty image texture memory kept for images that are not on screen (all windows and panels);
    /// images on screen always stay. Settable at any time (Window menu).
    /// </summary>
    public static long ImageBudgetBytes
    {
        get => s_renderer?.ImageOptions.BudgetBytes ?? s_imageBudgetBytes;
        set
        {
            s_imageBudgetBytes = Math.Max(1L << 20, value);
            if (s_renderer != null)
            {
                s_renderer.ImageOptions.BudgetBytes = s_imageBudgetBytes;
            }
        }
    }

    // Cached once: a method group converted per call would allocate a delegate.
    private static readonly ImGuiRenderContextResolver s_resolver = ResolveKsaImGui;

    /// <summary>The renderer, or null if it could not be created (logged once).</summary>
    public static TerminalGridRenderer? Renderer
    {
        get
        {
            if (s_renderer != null || s_failed)
            {
                return s_renderer;
            }

            try
            {
                s_renderer = Create();
            }
            catch (Exception ex)
            {
                s_failed = true;
                ModLog.Log.Error($"purrTTY text: could not start the GPU renderer ({ex.GetType().Name}: {ex.Message})");
            }

            return s_renderer;
        }
    }

    /// <summary>
    /// The renderer with this game frame started (idempotent per frame: every caller that is about to
    /// queue or record a draw calls it). Null when the renderer is unavailable.
    /// </summary>
    public static TerminalGridRenderer? BeginFrame()
    {
        var renderer = Renderer;
        var ksa = Program.GetRenderer();
        if (renderer == null || ksa == null)
        {
            return null;
        }

        renderer.BeginFrame(ksa.FrameCount);
        return renderer;
    }

    /// <summary>
    /// Frees the renderer (mod unload). <paramref name="freeGpu"/> false at game shutdown, when the
    /// device is already gone: the objects are dropped and the process exit reclaims them.
    /// </summary>
    public static void Shutdown(bool freeGpu)
    {
        ImGuiGridBridge.ContextResolver = null;
        ImGuiGridBridge.Detach();
        if (s_renderer != null && freeGpu)
        {
            try
            {
                Program.GetRenderer()?.Device.WaitIdle();
                s_renderer.Dispose();
            }
            catch (Exception ex)
            {
                ModLog.Log.Debug($"purrTTY text: GPU renderer teardown failed: {ex.Message}");
            }
        }

        s_renderer = null;
        s_failed = false;
    }

    private static TerminalGridRenderer Create()
    {
        var engine = TerminalText.Engine ?? throw new InvalidOperationException("the font engine is unavailable");
        var ksa = Program.GetRenderer() ?? throw new InvalidOperationException("Program.GetRenderer() returned null");
        // Images upload on the queue KSA submits its frames on (ahead of the frame that samples them);
        // KSA enables samplerAnisotropy, so panels seen at an angle keep their images sharp.
        var renderer = new TerminalGridRenderer(ksa.Device, ksa.Allocator, engine.MaskAtlas, engine.ColorAtlas, engine.GpuStore,
            new TerminalGridRendererOptions
            {
                FramesInFlight = Math.Max(1, ksa.MaxFramesInFlight),
                UploadQueue = ksa.Graphics,
                MaxAnisotropy = 8f,
                Images = new TerminalKit.Text.Images.ImageResidencyOptions { BudgetBytes = s_imageBudgetBytes },
            });
        ImGuiGridBridge.Attach(renderer);
        ImGuiGridBridge.ContextResolver = s_resolver;
        ModLog.Log.Info($"purrTTY text: GPU renderer ready (hb-gpu {(renderer.HbGpuAvailable ? "on" : "unavailable: in-world text off")})");
        return renderer;
    }

    // KSA's ImGuiBackendVulkanImpl.RenderDrawData publishes its RenderState while it replays draw
    // lists (and clears it afterwards), for every viewport and backend instance.
    private static bool ResolveKsaImGui(out ImGuiRenderContext context)
    {
        var state = (ImGuiBackendVulkanImpl.RenderState*)ImGui.GetPlatformIO().Renderer_RenderState;
        if (state == null || state->ClipScale.X <= 0f || state->ClipScale.Y <= 0f)
        {
            context = default;
            return false;
        }

        context = new ImGuiRenderContext(
            state->CommandBuffer,
            state->ColorFormat,
            state->DepthFormat,
            state->SampleCount,
            state->ClipOffset,
            state->FramebufferSize / state->ClipScale,
            state->ClipScale);
        return true;
    }
}
