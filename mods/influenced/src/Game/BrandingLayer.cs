using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Brutal.Numerics;
using Brutal.VulkanApi;
using KSA;
using MeowSci.ProjectedDecals;

namespace MeowSci.Influenced.Game;

/// <summary>
/// Every logo on every vessel of the loaded game (stored with each game save: <see cref="SaveHooks"/>), and the GPU side that draws them: the shared projected-decal renderer,
/// the bindless image cache and the per-frame draw list (plus the placement preview). While the vehicle editor is
/// open it draws the logos on the editor's craft instead (BrandingLayer.Editor.cs). Game thread only; the render
/// postfix runs on the same thread inside the frame's recording.
/// </summary>
internal sealed partial class BrandingLayer : IDisposable
{
    /// <summary>Logos further than this from the camera are not drawn.</summary>
    private const double MaxDrawDistance = 50_000;

    /// <summary>Frames between searches of every vessel for logos whose part moved (staging).</summary>
    private const int MovedPartSearchInterval = 30;

    private readonly List<PlacedLogo> _logos = new();
    // Logos load at the size the player made them: no downscale, so the size (and its video memory) is theirs to
    // choose. The built-in brand ships at 1024 px on the long edge.
    private readonly DecalTextureCache _textures = new("influenced", maxDimension: DecalTextureCache.NativeSize);
    private DecalRenderer? _renderer;
    private DecalDraw[] _draws = Array.Empty<DecalDraw>();
    private int _drawCount;
    private DecalDraw? _preview;
    private bool _gpuFailed;
    private bool _drawFaultLogged;
    private int _frame;
    private double _frameClockMs;

    /// <summary>Frames updated so far (<see cref="PlacedLogo.PreviewUntilFrame"/> counts in these).</summary>
    public int Frame => _frame;

    /// <param name="brandsRoot">The brands folder: a logo whose brand is gone looks for its image there.</param>
    /// <param name="imageCache">
    /// Where built images are kept: each logo image is decoded (every GIF frame), BC7-compressed with its mips in the
    /// background and cached there, so it loads without a stall and takes a quarter of the video memory.
    /// </param>
    public BrandingLayer(string brandsRoot, string imageCache)
    {
        _brandsRoot = brandsRoot;
        _textures.UseBuiltImages(imageCache);
        DecalPassHook.DrawInEditor = true; // only the editor craft's logos are published while the editor is open
    }

    private readonly string _brandsRoot;

    /// <summary>The logos on vessels (saved with the game save); the editor craft's are <see cref="EditorLogos"/>.</summary>
    public IReadOnlyList<PlacedLogo> Logos => _logos;

    /// <summary>Where a brand's logo image is: brand, file name → path (null when the brand has no such logo).</summary>
    public Func<string, string, string?>? FindBrandImage;

    /// <summary>The image path of a stored logo: its brand's file, else where that file would be.</summary>
    public string ImagePathOf(string brand, string file)
        => FindBrandImage?.Invoke(brand, file) ?? Path.Combine(_brandsRoot, brand, file);

    // ---- game saves ----------------------------------------------------------------------------

    /// <summary>What the last game save, load or world change did to the logos, for the test harness.</summary>
    public string LastSaveEvent { get; private set; } = "";

    /// <summary>A game save was written to <paramref name="folder"/>: the logos on its vessels go with it.</summary>
    public void OnGameSaved(string folder)
    {
        try
        {
            PlacedLogoFile.Save(folder, _logos);
            LastSaveEvent = $"Saved {_logos.Count} logo(s) with the game save.";
            Console.WriteLine($"influenced: {LastSaveEvent}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastSaveEvent = $"Saving logos with the game save failed: {ex.Message}";
            Console.WriteLine($"influenced: {LastSaveEvent}");
        }
    }

    /// <summary>The world was replaced: the old world's logos go (a loaded save brings its own next).</summary>
    public void OnWorldReplaced()
    {
        LastSaveEvent = "World replaced.";
        if (_logos.Count == 0)
            return;
        _logos.Clear();
        Reconcile();
    }

    /// <summary>A game save from <paramref name="folder"/> is now the world: its logos come back.</summary>
    public void OnGameLoaded(string folder)
    {
        _logos.Clear();
        foreach (var logo in PlacedLogoFile.Load(folder, ImagePathOf))
        {
            ResolveImageOf(logo);
            _logos.Add(logo);
        }
        Reconcile();
        LastSaveEvent = $"Loaded {_logos.Count} logo(s) with the game save.";
        Console.WriteLine($"influenced: {LastSaveEvent}");
    }

    /// <summary>The last GPU fault, empty while healthy.</summary>
    public string LastError { get; private set; } = "";

    /// <summary>Draw the magenta box checker instead of images (a debugging aid).</summary>
    public bool DebugBoxes;

    public int LiveCount { get; private set; }

    /// <summary>Uploads (or finds) the image at <paramref name="path"/>; null when missing or broken.</summary>
    public int? ResolveImage(string path, out DecalImageState state) => _textures.Resolve(path, out state);

    /// <summary>Resolves a logo's image: its bindless slot, state and frame layout (null for a still image).</summary>
    public void ResolveImageOf(PlacedLogo logo)
    {
        logo.TextureHandle = _textures.Resolve(logo.ImagePath, out var state) ?? -1;
        logo.ImageState = state;
        logo.Atlas = _textures.AtlasOf(logo.ImagePath);
    }

    /// <summary>
    /// The part of the image at <paramref name="path"/> to draw now: the current frame of an animation (at
    /// <paramref name="speed"/>, frame 0 when not <paramref name="animate"/>), zero (the whole image) for a still one.
    /// </summary>
    public float4 FrameNow(string path, bool animate, double speed)
        => PlacedLogo.FrameOf(_textures.AtlasOf(path), animate, speed, ClockMs);

    /// <summary>Milliseconds since the layer started: the clock every animation plays by (real time, not game time).</summary>
    public double ClockMs => _clock.Elapsed.TotalMilliseconds;

    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

    /// <summary>Images still being built (BC7, in the background) for placed logos.</summary>
    public int LoadingImages => _logos.Count(l => l.ImageState == DecalImageState.Loading)
                                + _editorLogos.Count(l => l.ImageState == DecalImageState.Loading);

    public string ImageError => _textures.LastError;

    /// <summary>Adds a logo anchored by <see cref="TryAnchor"/>: to a vessel (and saves), or to the editor's craft.</summary>
    public void Add(PlacedLogo logo)
    {
        ResolveImageOf(logo);
        if (logo.InEditor)
        {
            _editorLogos.Add(logo);
            return;
        }
        _logos.Add(logo);
    }

    public void Remove(IReadOnlyCollection<PlacedLogo> logos)
    {
        if (logos.Count == 0)
            return;
        foreach (var logo in logos)
        {
            if (!_logos.Remove(logo))
                _editorLogos.Remove(logo);
        }
        Reconcile();
    }

    /// <summary>
    /// Moves <paramref name="logo"/> to just before (or <paramref name="after"/>) <paramref name="anchor"/>. The order
    /// is the draw order, so a later logo draws over an earlier one where they overlap; it is saved with the game (or
    /// with the craft's design in the editor). False when the two are not placed side by side in one list.
    /// </summary>
    public bool MoveNextTo(PlacedLogo logo, PlacedLogo anchor, bool after)
    {
        if (ReferenceEquals(logo, anchor) || logo.InEditor != anchor.InEditor)
            return false;
        var list = logo.InEditor ? _editorLogos : _logos;
        var from = list.IndexOf(logo);
        if (from < 0 || !list.Contains(anchor))
            return false;
        list.RemoveAt(from);
        list.Insert(list.IndexOf(anchor) + (after ? 1 : 0), logo);
        return true;
    }

    /// <summary>Removes every logo on vessel <paramref name="vehicleId"/> (only auto-placed ones when <paramref name="autoOnly"/>).</summary>
    public int RemoveFromVehicle(string vehicleId, bool autoOnly)
    {
        var doomed = _logos.Where(l => l.VehicleId == vehicleId && (!autoOnly || l.Auto)).ToList();
        Remove(doomed);
        return doomed.Count;
    }

    /// <summary>Removes every logo on <paramref name="target"/> (only auto-placed ones when <paramref name="autoOnly"/>).</summary>
    public int RemoveFrom(BrandTarget target, bool autoOnly)
    {
        if (!target.IsEditor)
            return RemoveFromVehicle(target.Id, autoOnly);
        var doomed = _editorLogos.Where(l => !autoOnly || l.Auto).ToList();
        Remove(doomed);
        return doomed.Count;
    }

    /// <summary>
    /// Swaps <paramref name="target"/>'s auto-placed logos for <paramref name="fresh"/> (anchored already). Images the
    /// new layout still uses stay on the graphics card: removing first and adding after would free and upload each again.
    /// </summary>
    public void ReplaceAuto(BrandTarget target, IReadOnlyList<PlacedLogo> fresh)
    {
        if (target.IsEditor)
            _editorLogos.RemoveAll(l => l.Auto);
        else
        {
            var id = target.Id;
            _logos.RemoveAll(l => l.Auto && l.VehicleId == id);
        }
        foreach (var logo in fresh)
            Add(logo);
        Reconcile();
    }

    /// <summary>Fills <paramref name="into"/> with the logos on <paramref name="target"/> (cleared first).</summary>
    public void LogosOn(BrandTarget target, List<PlacedLogo> into)
    {
        into.Clear();
        if (target.IsEditor)
        {
            into.AddRange(_editorLogos);
            return;
        }
        var id = target.Id;
        for (var i = 0; i < _logos.Count; i++)
            if (_logos[i].VehicleId == id)
                into.Add(_logos[i]);
    }

    /// <summary>
    /// Anchors <paramref name="logo"/> to <paramref name="part"/> of <paramref name="target"/>: a vessel's save-stable
    /// address, or the editor's part id. False when the part is not on the target.
    /// </summary>
    public bool TryAnchor(BrandTarget target, Part part, PlacedLogo logo)
    {
        if (target.Vehicle is { } vehicle)
        {
            if (!PartAddress.TryCapture(vehicle, part, out var tree, out var sub))
                return false;
            logo.VehicleId = vehicle.Id;
            logo.TreePath = tree;
            logo.SubPartPath = sub;
            logo.PartInstanceId = part.InstanceId;
            return true;
        }
        return target.Editor is { } editor && TryAnchorInEditor(editor, part, logo);
    }

    /// <summary>Re-reads every logo's image (after files changed on disk) and frees unused ones.</summary>
    public void RefreshImages()
    {
        foreach (var logo in _logos)
        {
            ResolveImageOf(logo);
        }
        foreach (var logo in _editorLogos)
        {
            ResolveImageOf(logo);
        }
        Reconcile();
    }

    /// <summary>The red laid over a highlighted logo: 25 %.</summary>
    private static readonly float4 HighlightTint = new(1f, 0f, 0f, 0.25f);

    private int _highlight;

    /// <summary>
    /// The logo to highlight next frame (its id; 0 for none). The window sets it while the pointer is over a logo's
    /// row; each update takes it and clears it, so a window that stops drawing stops the highlight.
    /// </summary>
    public int HighlightNext;

    /// <summary>The logo highlighted this frame (0 for none).</summary>
    public int Highlighted => _highlight;

    /// <summary>Whether <paramref name="logo"/> is still one of the placed logos.</summary>
    public bool Holds(PlacedLogo logo) => logo.InEditor ? _editorLogos.Contains(logo) : _logos.Contains(logo);

    private void Publish(PlacedLogo logo)
    {
        logo.Draw.Tint = logo.Id == _highlight ? HighlightTint : default;
        _draws[_drawCount++] = logo.Draw;
    }

    /// <summary>The placement preview drawn this frame (null hides it).</summary>
    public void SetPreview(DecalDraw? preview) => _preview = preview;

    /// <summary>
    /// Once per frame before the scene renders: re-resolves anchors, composes matrices against this
    /// frame's camera, brings the renderer up on the first drawable logo and publishes the draw list.
    /// </summary>
    public void Update(double dt)
    {
        _textures.Drain();
        _frame++;
        _highlight = HighlightNext;
        HighlightNext = 0;

        var camera = SafeMainCamera();
        var search = _frame % MovedPartSearchInterval == 0;
        _frameClockMs = ClockMs;
        _drawCount = 0;
        int live;
        if (Program.EditorFlag)
            live = Program.Editor is { } editor ? UpdateEditor(editor, camera, search) : 0;
        else
        {
            if (_openEditor != null)
                OnEditorClosed(_openEditor); // closed without passing VehicleEditor.Dispose (should not happen)
            live = UpdateVessels(camera, search);
        }
        if (_preview is { } preview)
        {
            EnsureDrawCapacity(_drawCount + 1);
            _draws[_drawCount++] = preview;
        }
        LiveCount = live;

        if (_drawCount > 0 && _renderer == null && !_gpuFailed)
            EnsureGpu();
        DecalPassHook.Active = _drawCount > 0 && _renderer is { IsValid: true } && !_gpuFailed;
    }

    private void EnsureDrawCapacity(int count)
    {
        if (_draws.Length < count)
            Array.Resize(ref _draws, count + 16);
    }

    /// <summary>Retries a missing image now and then (a file that appears later), and one being built every few frames.</summary>
    private void RetryImage(PlacedLogo logo, bool search)
    {
        if (logo.TextureHandle < 0 && ((logo.ImageState == DecalImageState.Missing && search)
                                       || (logo.ImageState == DecalImageState.Loading && _frame % 4 == 0)))
        {
            ResolveImageOf(logo);
        }
    }

    private int UpdateVessels(Camera? camera, bool search)
    {
        var system = Universe.CurrentSystem;
        EnsureDrawCapacity(_logos.Count + 1);
        var live = 0;
        foreach (var logo in _logos)
        {
            logo.Resolve(system, search);
            RetryImage(logo, search);
            logo.UpdateFrame(_frameClockMs, _frame);
            logo.Live = camera != null && logo.Compose(camera);
            if (!logo.Live)
                continue;
            live++;
            if (logo.Draw.DistanceEgo <= MaxDrawDistance && !logo.Hidden)
                Publish(logo);
        }
        return live;
    }

    /// <summary>Called by the render postfix: records this frame's logos.</summary>
    public void RecordPass(CommandBuffer commandBuffer)
    {
        if (_renderer is not { IsValid: true } renderer)
            return;
        try
        {
            using var cpu = InfluencedProfiler.Cpu(CpuRow.Draw);
            using var gpu = InfluencedProfiler.Gpu(GpuRow.Logos, commandBuffer);
            renderer.RecordPass(commandBuffer, new ReadOnlySpan<DecalDraw>(_draws, 0, _drawCount), DebugBoxes);
        }
        catch (Exception ex)
        {
            DecalPassHook.Active = false;
            _gpuFailed = true;
            LastError = ex.Message;
            if (!_drawFaultLogged)
            {
                _drawFaultLogged = true;
                Console.WriteLine($"influenced: logo drawing disabled after an error: {ex.Message}");
            }
        }
    }

    private void EnsureGpu()
    {
        try
        {
            var renderer = Program.GetRenderer() ?? throw new InvalidOperationException("the renderer is not running yet");
            _renderer = new DecalRenderer(renderer, "influenced");
            LastError = "";
            Console.WriteLine("influenced: logo renderer initialized");
        }
        catch (Exception ex)
        {
            _gpuFailed = true;
            LastError = ex.Message;
            try { _renderer?.Dispose(); } catch { /* best effort */ }
            _renderer = null;
            Console.WriteLine($"influenced: logo renderer init failed (logos will not draw): {ex.Message}");
        }
    }

    private void Reconcile()
    {
        var referenced = new HashSet<string>(_logos.Select(l => l.ImagePath), StringComparer.OrdinalIgnoreCase);
        foreach (var logo in _editorLogos)
            referenced.Add(logo.ImagePath);
        _textures.Reconcile(referenced);
    }

    private static Camera? SafeMainCamera()
    {
        try { return Program.GetMainCamera(); }
        catch { return null; }
    }

    public void Dispose()
    {
        DecalPassHook.Active = false;
        DecalPassHook.DrawInEditor = false;
        // Teardown: wait for every frame in flight before freeing what they may still sample.
        if (_renderer != null || _textures.HasResources)
        {
            try { Program.GetRenderer()?.GraphicsAndCompute?.WaitIdle(); }
            catch (Exception ex) { Console.WriteLine($"influenced: teardown wait failed: {ex.Message}"); }
        }
        try { _renderer?.Dispose(); }
        catch (Exception ex) { Console.WriteLine($"influenced: renderer dispose failed: {ex.Message}"); }
        _renderer = null;
        _textures.DisposeAll();
        _logos.Clear();
        _editorLogos.Clear();
    }
}
