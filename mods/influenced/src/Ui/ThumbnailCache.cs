using System;
using System.Collections.Generic;
using System.IO;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.ProjectedDecals;
using RenderCore;

namespace MeowSci.Influenced.Ui;

/// <summary>
/// Small GPU copies of logo PNGs registered with the ImGui Vulkan backend, for the brand window's
/// previews. Lazy: an image is uploaded only when a preview in view asks for it (a few per frame at most),
/// rechecked against its file every couple of seconds rather than every frame, and freed once no preview
/// has asked for it for a while; a freed image is released after every frame that may still draw it has
/// finished. Game thread only.
/// </summary>
internal sealed class ThumbnailCache : IDisposable
{
    private const int MaxDimension = 256;

    /// <summary>Uploads per frame, so opening a large brand does not stall one frame on every image.</summary>
    private const int UploadsPerFrame = 3;

    /// <summary>Frames between checks of a cached image's file for changes.</summary>
    private const int RecheckFrames = 120;

    /// <summary>Frames an image may go unasked before it is freed (re-uploaded if it scrolls back into view).</summary>
    private const int EvictAfterFrames = 1800;

    private sealed class Entry(SimpleVkTexture? image, ImTextureRef texture, DateTime lastWriteUtc, bool failed, long frame)
    {
        public SimpleVkTexture? Image { get; } = image;
        public ImTextureRef Texture { get; } = texture;
        public DateTime LastWriteUtc { get; } = lastWriteUtc;
        public bool Failed { get; } = failed;
        public long CheckedFrame { get; set; } = frame;
        public long UsedFrame { get; set; } = frame;
    }

    private readonly Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(SimpleVkTexture Image, ImTextureRef Texture, int Ticks)> _retiring = new();
    private readonly List<string> _stale = new();
    private int _uploadsThisFrame;
    private long _frame;

    /// <summary>How many images are on the GPU now (for the agent state).</summary>
    public int Count => _entries.Count;

    /// <summary>How many images a preview asked for this frame or the last: the previews in view (for the agent state).</summary>
    public int InView
    {
        get
        {
            var count = 0;
            foreach (var entry in _entries.Values)
                if (_frame - entry.UsedFrame <= 1)
                    count++;
            return count;
        }
    }

    /// <summary>Once per frame: frees images no preview has asked for lately and ages the retire queue.</summary>
    public void Tick()
    {
        _uploadsThisFrame = 0;
        _frame++;
        if (_frame % 60 == 0)
        {
            _stale.Clear();
            foreach (var (path, entry) in _entries)
                if (_frame - entry.UsedFrame > EvictAfterFrames)
                    _stale.Add(path);
            foreach (var path in _stale)
                Release(path);
        }
        for (var i = _retiring.Count - 1; i >= 0; i--)
        {
            var (image, texture, ticks) = _retiring[i];
            if (--ticks > 0)
            {
                _retiring[i] = (image, texture, ticks);
                continue;
            }
            _retiring.RemoveAt(i);
            Destroy(image, texture);
        }
    }

    /// <summary>The ImGui texture for the PNG at <paramref name="path"/>, or null while not (yet) available.</summary>
    public ImTextureRef? Get(string path)
    {
        if (_entries.TryGetValue(path, out var cached) && _frame - cached.CheckedFrame < RecheckFrames)
        {
            cached.UsedFrame = _frame;
            return cached.Failed ? null : cached.Texture;
        }

        DateTime lastWrite;
        try { lastWrite = File.GetLastWriteTimeUtc(path); }
        catch { return null; }

        if (_entries.TryGetValue(path, out var entry))
        {
            if (entry.LastWriteUtc == lastWrite)
            {
                entry.CheckedFrame = entry.UsedFrame = _frame;
                return entry.Failed ? null : entry.Texture;
            }
            Release(path);
        }
        if (_uploadsThisFrame >= UploadsPerFrame || Program.GetRenderer() is not { } renderer)
            return null;
        _uploadsThisFrame++;
        try
        {
            var image = DecalTextureCache.UploadImage(renderer, File.ReadAllBytes(path),
                $"influenced:thumb/{Path.GetFileName(path)}", MaxDimension, "influenced");
            var texture = ImGuiBackend.Vulkan.AddTexture(Program.LinearClampedSampler, image.VkImageView);
            _entries[path] = new Entry(image, texture, lastWrite, false, _frame);
            return texture;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"influenced: thumbnail for {Path.GetFileName(path)} failed: {ex.Message}");
            _entries[path] = new Entry(null, default, lastWrite, true, _frame);
            return null;
        }
    }

    private void Release(string path)
    {
        if (!_entries.Remove(path, out var entry) || entry.Image is not { } image)
            return;
        var frames = Program.GetRenderer()?.MaxFramesInFlight ?? 3;
        _retiring.Add((image, entry.Texture, frames + 1));
    }

    private static void Destroy(SimpleVkTexture image, ImTextureRef texture)
    {
        try { ImGuiBackend.Vulkan.RemoveTexture(texture); }
        catch (Exception ex) { Console.WriteLine($"influenced: thumbnail release failed: {ex.Message}"); }
        try { image.Dispose(); }
        catch (Exception ex) { Console.WriteLine($"influenced: thumbnail dispose failed: {ex.Message}"); }
    }

    /// <summary>Frees everything now; only legal once the device is idle.</summary>
    public void Dispose()
    {
        foreach (var entry in _entries.Values)
            if (entry.Image is { } image)
                Destroy(image, entry.Texture);
        _entries.Clear();
        foreach (var (image, texture, _) in _retiring)
            Destroy(image, texture);
        _retiring.Clear();
    }
}
