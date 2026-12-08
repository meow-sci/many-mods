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
/// previews. Uploaded on first draw (a few per frame at most), replaced when the file changes, and
/// released after every frame that may still draw them has finished. Game thread only.
/// </summary>
internal sealed class ThumbnailCache : IDisposable
{
    private const int MaxDimension = 256;

    /// <summary>Uploads per frame, so opening a large brand does not stall one frame on every image.</summary>
    private const int UploadsPerFrame = 3;

    private sealed record Entry(SimpleVkTexture? Image, ImTextureRef Texture, DateTime LastWriteUtc, bool Failed);

    private readonly Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(SimpleVkTexture Image, ImTextureRef Texture, int Ticks)> _retiring = new();
    private int _uploadsThisFrame;

    /// <summary>Once per frame: ages the retire queue.</summary>
    public void Tick()
    {
        _uploadsThisFrame = 0;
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
        DateTime lastWrite;
        try { lastWrite = File.GetLastWriteTimeUtc(path); }
        catch { return null; }

        if (_entries.TryGetValue(path, out var entry))
        {
            if (entry.LastWriteUtc == lastWrite)
                return entry.Failed ? null : entry.Texture;
            Release(path);
        }
        if (_uploadsThisFrame >= UploadsPerFrame || Program.GetRenderer() is not { } renderer)
            return null;
        _uploadsThisFrame++;
        try
        {
            var image = DecalTextureCache.UploadPng(renderer, File.ReadAllBytes(path),
                $"influenced:thumb/{Path.GetFileName(path)}", MaxDimension, "influenced");
            var texture = ImGuiBackend.Vulkan.AddTexture(Program.LinearClampedSampler, image.VkImageView);
            _entries[path] = new Entry(image, texture, lastWrite, false);
            return texture;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"influenced: thumbnail for {Path.GetFileName(path)} failed: {ex.Message}");
            _entries[path] = new Entry(null, default, lastWrite, true);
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
