using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.VulkanApi;
using KSA;
using MeowSci.ProjectedDecals;

namespace MeowSci.Influenced.Game;

/// <summary>
/// Every logo on every vessel, and the GPU side that draws them: the shared projected-decal renderer,
/// the bindless image cache and the per-frame draw list (plus the placement preview). Game thread only;
/// the render postfix runs on the same thread inside the frame's recording.
/// </summary>
internal sealed class BrandingLayer : IDisposable
{
    /// <summary>Logos further than this from the camera are not drawn.</summary>
    private const double MaxDrawDistance = 50_000;

    /// <summary>Frames between searches of every vessel for logos whose part moved (staging).</summary>
    private const int MovedPartSearchInterval = 30;

    private readonly List<PlacedLogo> _logos = new();
    private readonly DecalTextureCache _textures = new("influenced");
    private readonly string _savePath;
    private DecalRenderer? _renderer;
    private DecalDraw[] _draws = Array.Empty<DecalDraw>();
    private int _drawCount;
    private DecalDraw? _preview;
    private bool _gpuFailed;
    private bool _drawFaultLogged;
    private bool _saveDue;
    private double _saveDelay;
    private int _frame;

    public BrandingLayer(string savePath)
    {
        _savePath = savePath;
        _logos.AddRange(PlacedLogoFile.Load(savePath));
    }

    public IReadOnlyList<PlacedLogo> Logos => _logos;

    /// <summary>The last GPU fault, empty while healthy.</summary>
    public string LastError { get; private set; } = "";

    /// <summary>Draw the magenta box checker instead of images (a debugging aid).</summary>
    public bool DebugBoxes;

    public int LiveCount { get; private set; }

    /// <summary>Uploads (or finds) the image at <paramref name="path"/>; null when missing or broken.</summary>
    public int? ResolveImage(string path, out DecalImageState state) => _textures.Resolve(path, out state);

    public string ImageError => _textures.LastError;

    public void Add(PlacedLogo logo)
    {
        logo.TextureHandle = _textures.Resolve(logo.ImagePath, out var state) ?? -1;
        logo.ImageState = state;
        _logos.Add(logo);
        RequestSave();
    }

    public void Remove(IReadOnlyCollection<PlacedLogo> logos)
    {
        if (logos.Count == 0)
            return;
        foreach (var logo in logos)
            _logos.Remove(logo);
        Reconcile();
        RequestSave();
    }

    /// <summary>Removes every logo on vessel <paramref name="vehicleId"/> (only auto-placed ones when <paramref name="autoOnly"/>).</summary>
    public int RemoveFromVehicle(string vehicleId, bool autoOnly)
    {
        var doomed = _logos.Where(l => l.VehicleId == vehicleId && (!autoOnly || l.Auto)).ToList();
        Remove(doomed);
        return doomed.Count;
    }

    /// <summary>Re-reads every logo's image (after files changed on disk) and frees unused ones.</summary>
    public void RefreshImages()
    {
        foreach (var logo in _logos)
        {
            logo.TextureHandle = _textures.Resolve(logo.ImagePath, out var state) ?? -1;
            logo.ImageState = state;
        }
        Reconcile();
    }

    /// <summary>The placement preview drawn this frame (null hides it).</summary>
    public void SetPreview(DecalDraw? preview) => _preview = preview;

    public void RequestSave()
    {
        _saveDue = true;
        _saveDelay = 1.0;
    }

    /// <summary>
    /// Once per frame before the scene renders: re-resolves anchors, composes matrices against this
    /// frame's camera, brings the renderer up on the first drawable logo and publishes the draw list.
    /// </summary>
    public void Update(double dt)
    {
        _textures.Drain();
        FlushSave(dt);
        _frame++;

        var camera = SafeMainCamera();
        var system = Universe.CurrentSystem;
        var search = _frame % MovedPartSearchInterval == 0;
        _drawCount = 0;
        if (_draws.Length < _logos.Count + 1)
            _draws = new DecalDraw[_logos.Count + 16];

        var live = 0;
        foreach (var logo in _logos)
        {
            var vehicleBefore = logo.VehicleId;
            logo.Resolve(system, search);
            if (logo.VehicleId != vehicleBefore)
                RequestSave(); // followed its part onto a new vessel (staging)
            if (logo.TextureHandle < 0 && logo.ImageState == DecalImageState.Missing && search)
            {
                logo.TextureHandle = _textures.Resolve(logo.ImagePath, out var state) ?? -1;
                logo.ImageState = state;
            }
            logo.Live = camera != null && logo.Compose(camera);
            if (!logo.Live)
                continue;
            live++;
            if (logo.Draw.DistanceEgo <= MaxDrawDistance)
                _draws[_drawCount++] = logo.Draw;
        }
        if (_preview is { } preview)
            _draws[_drawCount++] = preview;
        LiveCount = live;

        if (_drawCount > 0 && _renderer == null && !_gpuFailed)
            EnsureGpu();
        DecalPassHook.Active = _drawCount > 0 && _renderer is { IsValid: true } && !_gpuFailed;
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
        _textures.Reconcile(referenced);
    }

    private void FlushSave(double dt)
    {
        if (!_saveDue)
            return;
        _saveDelay -= dt;
        if (_saveDelay > 0)
            return;
        SaveNow();
    }

    public void SaveNow()
    {
        _saveDue = false;
        try { PlacedLogoFile.Save(_savePath, _logos); }
        catch (Exception ex) { Console.WriteLine($"influenced: saving placed logos failed: {ex.Message}"); }
    }

    private static Camera? SafeMainCamera()
    {
        try { return Program.GetMainCamera(); }
        catch { return null; }
    }

    public void Dispose()
    {
        DecalPassHook.Active = false;
        if (_saveDue)
            SaveNow();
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
    }
}
