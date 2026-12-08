using Brutal;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Brutal.VulkanApi.Vma;
using TerminalKit.Model;
using TerminalKit.Text.Images;

namespace TerminalKit.Brutal;

/// <summary>
/// One kitty graphics image on the GPU: a device-local, premultiplied RGBA8 texture with a full mip
/// chain, its view and its descriptor set (set 2 of the grid pipeline). Owned by the renderer's
/// image store; hosts only see it through statistics.
/// </summary>
public sealed class ImageTexture
{
    internal VkImage Image;
    internal VmaAllocation Allocation;
    internal VkImageView View;
    internal VkDescriptorSet Set;
    internal ulong PooledAt;

    public int Width { get; internal set; }

    public int Height { get; internal set; }

    public int MipLevels { get; internal set; }

    /// <summary>GPU memory of the texture (all mip levels).</summary>
    public long Bytes { get; internal set; }
}

/// <summary>
/// The GPU side of kitty graphics images: creates and uploads <see cref="ImageTexture"/>s for the
/// renderer's <see cref="ImageResidency{T}"/>, without ever waiting for the GPU.
/// <para>
/// Uploads are recorded into a command buffer of the host's queue as images arrive (copy to mip 0,
/// blits down the chain, a barrier to shader reads) and submitted, without a fence, before the next
/// grid draw or at the next frame start, so they always execute before the frame that samples them.
/// Command buffers, staging buffers and released textures go through the renderer's retire queue
/// (freed or reused once every frame that could touch them has completed): an in-place update of a
/// texture is ordered after earlier frames' reads by its first barrier. Staging buffers and textures
/// are kept in small pools for reuse (a video stream re-uploads into the same texture through the same
/// staging buffer every frame) and trimmed when idle.
/// </para>
/// Render thread only.
/// </summary>
internal sealed unsafe class ImageTextureStore : IImageTextureBackend<ImageTexture>, IDisposable
{
    private const VkFormat Format = VkFormat.R8G8B8A8UNorm;
    private const int SetsPerPool = 32;
    private const long MinStagingBytes = 64 << 10;
    private const long StagingPoolBytes = 64L << 20;
    private const long TexturePoolBytes = 32L << 20;
    private const ulong PoolIdleFrames = 600;

    private readonly TerminalGridRenderer _renderer;
    private readonly Queue _queue;
    private readonly DescriptorSetAllocator _sets;
    private readonly VkSampler _sampler;
    private readonly VkCommandPool _commandPool;
    private readonly Stack<CommandBuffer> _freeCommandBuffers = new(4);
    private readonly List<PooledStaging> _freeStaging = new(4);
    private readonly List<ImageTexture> _freeTextures = new(4);
    private CommandBuffer _open;
    private bool _recording;
    private bool _disposed;

    public ImageTextureStore(TerminalGridRenderer renderer, Queue queue, float maxAnisotropy, ImageResidencyOptions? options)
    {
        _renderer = renderer;
        _queue = queue;
        var device = renderer.Device;

        var binding = new VkDescriptorSetLayoutBinding
        {
            Binding = 0,
            DescriptorType = VkDescriptorType.CombinedImageSampler,
            DescriptorCount = 1,
            StageFlags = VkShaderStageFlags.FragmentBit,
        };
        Layout = device.CreateDescriptorSetLayout(
            new DescriptorSetLayoutEx.CreateInfo { Bindings = new Span<VkDescriptorSetLayoutBinding>(ref binding) }, null);
        _sets = new DescriptorSetAllocator(device, Layout, VkDescriptorType.CombinedImageSampler, 1, SetsPerPool);

        _sampler = device.CreateSampler(new VkSamplerCreateInfo
        {
            MagFilter = VkFilter.Linear,
            MinFilter = VkFilter.Linear,
            MipmapMode = VkSamplerMipmapMode.Linear,
            AddressModeU = VkSamplerAddressMode.ClampToEdge,
            AddressModeV = VkSamplerAddressMode.ClampToEdge,
            AddressModeW = VkSamplerAddressMode.ClampToEdge,
            AnisotropyEnable = maxAnisotropy > 1f,
            MaxAnisotropy = Math.Max(1f, maxAnisotropy),
            MinLod = 0f,
            MaxLod = 16f,
            BorderColor = VkBorderColor.FloatTransparentBlack,
        }, null);

        _commandPool = device.CreateCommandPool(new VkCommandPoolCreateInfo
        {
            Flags = VkCommandPoolCreateFlags.ResetCommandBufferBit | VkCommandPoolCreateFlags.TransientBit,
            QueueFamilyIndex = queue.Family,
        }, null);

        Residency = new ImageResidency<ImageTexture>(this, options);

        // Bound for every draw that is not an image (the pipeline layout always has set 2).
        Placeholder = Allocate(1, 1);
        Span<byte> white = [255, 255, 255, 255];
        RecordUpload(Placeholder, white, 1, 1, 0);
        Flush();
    }

    public DescriptorSetLayoutEx Layout { get; }

    public ImageResidency<ImageTexture> Residency { get; }

    /// <summary>A 1x1 white texture for draws without an image.</summary>
    public ImageTexture Placeholder { get; }

    /// <summary>Bytes of idle staging buffers kept for reuse.</summary>
    public long StagingBytes { get; private set; }

    /// <summary>Bytes of released textures kept for reuse.</summary>
    public long PooledTextureBytes { get; private set; }

    /// <summary>Command buffers allocated (diagnostics: stays small).</summary>
    public int CommandBuffers { get; private set; }

    /// <summary>Starts a frame: submits pending uploads, advances the residency clock, trims idle pools.</summary>
    public void BeginFrame(ulong frame)
    {
        Flush();
        Residency.BeginFrame();
        if ((frame & 63) == 0)
        {
            Trim(frame);
        }
    }

    /// <summary>Submits the uploads recorded so far (no fence: the frame fences cover it).</summary>
    public void Flush()
    {
        if (!_recording)
        {
            return;
        }

        _recording = false;
        _open.End();
        var cb = _open;
        _queue.Submit(default, default, new Span<CommandBuffer>(ref cb), default, default);
        _renderer.RetireCommandBuffer(cb);
        _open = default;
    }

    // ---- IImageTextureBackend ----

    public ImageTexture? Create(TerminalImage image, int width, int height, int shift)
    {
        ImageTexture? texture = null;
        try
        {
            texture = TakePooled(width, height) ?? Allocate(width, height);
            RecordUpload(texture, image.Rgba, image.Width, image.Height, shift);
            return texture;
        }
        catch (Exception)
        {
            if (texture != null)
            {
                Destroy(texture);
            }

            return null;
        }
    }

    public bool Update(ImageTexture texture, TerminalImage image, int shift)
    {
        try
        {
            RecordUpload(texture, image.Rgba, image.Width, image.Height, shift);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public void Release(ImageTexture texture) => _renderer.RetireTexture(texture);

    // ---- retire callbacks (the GPU is done with these) ----

    public void OnTextureRetired(ImageTexture texture, ulong frame)
    {
        if (_disposed || PooledTextureBytes + texture.Bytes > TexturePoolBytes)
        {
            Destroy(texture);
            return;
        }

        texture.PooledAt = frame;
        _freeTextures.Add(texture);
        PooledTextureBytes += texture.Bytes;
    }

    public void OnStagingRetired(GpuBuffer buffer, ulong frame)
    {
        if (_disposed || StagingBytes + buffer.Size > StagingPoolBytes)
        {
            buffer.Destroy(_renderer.Allocator);
            return;
        }

        _freeStaging.Add(new PooledStaging { Buffer = buffer, Frame = frame });
        StagingBytes += buffer.Size;
    }

    public void OnCommandBufferRetired(CommandBuffer cb)
    {
        if (_disposed)
        {
            return; // freed with the pool
        }

        cb.Reset(VkCommandBufferResetFlags.None);
        _freeCommandBuffers.Push(cb);
    }

    /// <summary>The descriptor set of a texture (set 2).</summary>
    public static VkDescriptorSet SetOf(ImageTexture texture) => texture.Set;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        // The renderer disposes with the device idle: everything can go now.
        if (_recording)
        {
            _open.End();
            _recording = false;
        }

        // Disposed first: the textures Clear releases come straight back (the renderer is disposed
        // and retires nothing) and are destroyed instead of pooled.
        _disposed = true;
        Residency.Clear();
        foreach (var t in _freeTextures)
        {
            Destroy(t);
        }

        _freeTextures.Clear();
        PooledTextureBytes = 0;
        foreach (var s in _freeStaging)
        {
            var b = s.Buffer;
            b.Destroy(_renderer.Allocator);
        }

        _freeStaging.Clear();
        StagingBytes = 0;
        if (Placeholder != null)
        {
            Destroy(Placeholder);
        }

        var device = _renderer.Device;
        if (!_commandPool.IsNull())
        {
            device.DestroyCommandPool(_commandPool, null);
        }

        if (!_sampler.IsNull())
        {
            device.DestroySampler(_sampler, null);
        }

        _sets.Dispose();
        Layout.Dispose();
    }

    /// <summary>Destroys a texture now (pool trim, failure, shutdown); the GPU must be done with it.</summary>
    internal void Destroy(ImageTexture texture)
    {
        var device = _renderer.Device;
        if (!texture.View.IsNull())
        {
            device.DestroyImageView(texture.View, null);
        }

        if (!texture.Allocation.IsNull())
        {
            _renderer.Allocator.DestroyImage(texture.Image, texture.Allocation);
        }

        if (!texture.Set.IsNull())
        {
            _sets.Release(texture.Set);
        }

        texture.View = default;
        texture.Allocation = default;
        texture.Image = default;
        texture.Set = default;
    }

    private ImageTexture Allocate(int width, int height)
    {
        int levels = ImagePixels.MipLevels(width, height);
        var imageInfo = new VkImageCreateInfo
        {
            ImageType = VkImageType._2D,
            Format = Format,
            Extent = new VkExtent3D { Width = width, Height = height, Depth = 1 },
            MipLevels = levels,
            ArrayLayers = 1,
            Samples = VkSampleCountFlags._1Bit,
            Tiling = VkImageTiling.Optimal,
            Usage = VkImageUsageFlags.TransferSrcBit | VkImageUsageFlags.TransferDstBit | VkImageUsageFlags.SampledBit,
            SharingMode = VkSharingMode.Exclusive,
            InitialLayout = VkImageLayout.Undefined,
        };
        var allocInfo = new VmaAllocationCreateInfo
        {
            Usage = VmaMemoryUsage.AutoPreferDevice,
            Priority = 0.5f,
        };
        var result = _renderer.Allocator.CreateImage(imageInfo, allocInfo, out var image, out var allocation, out _);
        if (result != VkResult.Success)
        {
            throw new InvalidOperationException($"TerminalKit: vmaCreateImage({width}x{height}) failed: {result}");
        }

        var texture = new ImageTexture
        {
            Image = image,
            Allocation = allocation,
            Width = width,
            Height = height,
            MipLevels = levels,
            Bytes = ImagePixels.TextureBytes(width, height),
        };

        try
        {
            texture.View = _renderer.Device.CreateImageView(new VkImageViewCreateInfo
            {
                Image = image,
                ViewType = VkImageViewType._2D,
                Format = Format,
                SubresourceRange = FullRange(levels),
            }, null);

            texture.Set = _sets.Allocate();
            var info = new VkDescriptorImageInfo
            {
                Sampler = _sampler,
                ImageView = texture.View,
                ImageLayout = VkImageLayout.ShaderReadOnlyOptimal,
            };
            var write = new VkWriteDescriptorSet
            {
                DstSet = texture.Set,
                DstBinding = 0,
                DescriptorCount = 1,
                DescriptorType = VkDescriptorType.CombinedImageSampler,
                ImageInfo = &info,
            };
            _renderer.Device.UpdateDescriptorSets(new ReadOnlySpan<VkWriteDescriptorSet>(ref write), default);
        }
        catch
        {
            Destroy(texture);
            throw;
        }

        return texture;
    }

    private ImageTexture? TakePooled(int width, int height)
    {
        for (int i = 0; i < _freeTextures.Count; i++)
        {
            var t = _freeTextures[i];
            if (t.Width == width && t.Height == height)
            {
                _freeTextures[i] = _freeTextures[^1];
                _freeTextures.RemoveAt(_freeTextures.Count - 1);
                PooledTextureBytes -= t.Bytes;
                return t;
            }
        }

        return null;
    }

    /// <summary>
    /// Records: discard the old contents (after earlier reads), copy the premultiplied pixels into mip
    /// 0, blit each level from the one above, and make every level readable by fragment shaders.
    /// </summary>
    private void RecordUpload(ImageTexture texture, ReadOnlySpan<byte> rgba, int sourceWidth, int sourceHeight, int shift)
    {
        int w = texture.Width;
        int h = texture.Height;
        long bytes = (long)w * h * 4;
        var staging = TakeStaging(bytes);
        try
        {
            ImagePixels.WritePremultiplied(rgba, sourceWidth, sourceHeight, shift, new Span<byte>(staging.Mapped, (int)bytes));
            _renderer.Allocator.FlushAllocation(staging.Allocation, default, (ByteSize)(ulong)bytes);
        }
        catch
        {
            _renderer.RetireStaging(staging);
            throw;
        }

        var cb = Begin();
        _renderer.RetireStaging(staging); // freed (or pooled) once this frame's submissions completed

        int levels = texture.MipLevels;
        var toTransfer = new VkImageMemoryBarrier
        {
            SrcAccessMask = VkAccessFlags.None,
            DstAccessMask = VkAccessFlags.TransferWriteBit,
            OldLayout = VkImageLayout.Undefined,
            NewLayout = VkImageLayout.TransferDstOptimal,
            SrcQueueFamilyIndex = -1,
            DstQueueFamilyIndex = -1,
            Image = texture.Image,
            SubresourceRange = FullRange(levels),
        };
        // Source stage: earlier frames' fragment shaders may still read this texture (an update).
        cb.PipelineBarrier(VkPipelineStageFlags.FragmentShaderBit, VkPipelineStageFlags.TransferBit, VkDependencyFlags.None,
            default, default, new ReadOnlySpan<VkImageMemoryBarrier>(in toTransfer));

        var copy = new VkBufferImageCopy
        {
            BufferOffset = default,
            BufferRowLength = 0,
            BufferImageHeight = 0,
            ImageSubresource = new VkImageSubresourceLayers { AspectMask = VkImageAspectFlags.ColorBit, MipLevel = 0, BaseArrayLayer = 0, LayerCount = 1 },
            ImageExtent = new VkExtent3D { Width = w, Height = h, Depth = 1 },
        };
        cb.CopyBufferToImage(staging.Buffer, texture.Image, VkImageLayout.TransferDstOptimal, new ReadOnlySpan<VkBufferImageCopy>(in copy));

        for (int level = 1; level < levels; level++)
        {
            var srcReady = new VkImageMemoryBarrier
            {
                SrcAccessMask = VkAccessFlags.TransferWriteBit,
                DstAccessMask = VkAccessFlags.TransferReadBit,
                OldLayout = VkImageLayout.TransferDstOptimal,
                NewLayout = VkImageLayout.TransferSrcOptimal,
                SrcQueueFamilyIndex = -1,
                DstQueueFamilyIndex = -1,
                Image = texture.Image,
                SubresourceRange = LevelRange(level - 1),
            };
            cb.PipelineBarrier(VkPipelineStageFlags.TransferBit, VkPipelineStageFlags.TransferBit, VkDependencyFlags.None,
                default, default, new ReadOnlySpan<VkImageMemoryBarrier>(in srcReady));

            var blit = new VkImageBlit
            {
                SrcSubresource = new VkImageSubresourceLayers { AspectMask = VkImageAspectFlags.ColorBit, MipLevel = level - 1, LayerCount = 1 },
                DstSubresource = new VkImageSubresourceLayers { AspectMask = VkImageAspectFlags.ColorBit, MipLevel = level, LayerCount = 1 },
            };
            blit.SrcOffsets[1] = new VkOffset3D { X = Math.Max(1, w >> (level - 1)), Y = Math.Max(1, h >> (level - 1)), Z = 1 };
            blit.DstOffsets[1] = new VkOffset3D { X = Math.Max(1, w >> level), Y = Math.Max(1, h >> level), Z = 1 };
            cb.BlitImage(texture.Image, VkImageLayout.TransferSrcOptimal, texture.Image, VkImageLayout.TransferDstOptimal,
                new ReadOnlySpan<VkImageBlit>(in blit), VkFilter.Linear);
        }

        Span<VkImageMemoryBarrier> toShader = stackalloc VkImageMemoryBarrier[2];
        int count = 0;
        if (levels > 1)
        {
            toShader[count++] = new VkImageMemoryBarrier
            {
                SrcAccessMask = VkAccessFlags.TransferReadBit,
                DstAccessMask = VkAccessFlags.ShaderReadBit,
                OldLayout = VkImageLayout.TransferSrcOptimal,
                NewLayout = VkImageLayout.ShaderReadOnlyOptimal,
                SrcQueueFamilyIndex = -1,
                DstQueueFamilyIndex = -1,
                Image = texture.Image,
                SubresourceRange = new VkImageSubresourceRange { AspectMask = VkImageAspectFlags.ColorBit, BaseMipLevel = 0, LevelCount = levels - 1, BaseArrayLayer = 0, LayerCount = 1 },
            };
        }

        toShader[count++] = new VkImageMemoryBarrier
        {
            SrcAccessMask = VkAccessFlags.TransferWriteBit,
            DstAccessMask = VkAccessFlags.ShaderReadBit,
            OldLayout = VkImageLayout.TransferDstOptimal,
            NewLayout = VkImageLayout.ShaderReadOnlyOptimal,
            SrcQueueFamilyIndex = -1,
            DstQueueFamilyIndex = -1,
            Image = texture.Image,
            SubresourceRange = LevelRange(levels - 1),
        };
        cb.PipelineBarrier(VkPipelineStageFlags.TransferBit, VkPipelineStageFlags.FragmentShaderBit, VkDependencyFlags.None,
            default, default, toShader.Slice(0, count));
    }

    private CommandBuffer Begin()
    {
        if (_recording)
        {
            return _open;
        }

        if (!_freeCommandBuffers.TryPop(out var cb))
        {
            cb = _renderer.Device.AllocateCommandBuffer(new VkCommandBufferAllocateInfo
            {
                CommandPool = _commandPool,
                Level = VkCommandBufferLevel.Primary,
            });
            CommandBuffers++;
        }

        cb.Begin(VkCommandBufferUsageFlags.OneTimeSubmitBit);
        _open = cb;
        _recording = true;
        return cb;
    }

    private GpuBuffer TakeStaging(long bytes)
    {
        int best = -1;
        for (int i = 0; i < _freeStaging.Count; i++)
        {
            long size = _freeStaging[i].Buffer.Size;
            if (size >= bytes && (best < 0 || size < _freeStaging[best].Buffer.Size))
            {
                best = i;
            }
        }

        if (best >= 0)
        {
            var buffer = _freeStaging[best].Buffer;
            _freeStaging[best] = _freeStaging[^1];
            _freeStaging.RemoveAt(_freeStaging.Count - 1);
            StagingBytes -= buffer.Size;
            return buffer;
        }

        long capacity = (long)System.Numerics.BitOperations.RoundUpToPowerOf2((ulong)Math.Max(MinStagingBytes, bytes));
        return GpuBuffer.Create(_renderer.Allocator, capacity, VkBufferUsageFlags.TransferSrcBit, preferHost: true);
    }

    /// <summary>Destroys pooled staging buffers and textures nobody reused for a while.</summary>
    private void Trim(ulong frame)
    {
        for (int i = _freeStaging.Count - 1; i >= 0; i--)
        {
            if (frame > _freeStaging[i].Frame + PoolIdleFrames)
            {
                var b = _freeStaging[i].Buffer;
                StagingBytes -= b.Size;
                b.Destroy(_renderer.Allocator);
                _freeStaging[i] = _freeStaging[^1];
                _freeStaging.RemoveAt(_freeStaging.Count - 1);
            }
        }

        for (int i = _freeTextures.Count - 1; i >= 0; i--)
        {
            var t = _freeTextures[i];
            if (frame > t.PooledAt + PoolIdleFrames)
            {
                PooledTextureBytes -= t.Bytes;
                Destroy(t);
                _freeTextures[i] = _freeTextures[^1];
                _freeTextures.RemoveAt(_freeTextures.Count - 1);
            }
        }
    }

    private static VkImageSubresourceRange FullRange(int levels) => new()
    {
        AspectMask = VkImageAspectFlags.ColorBit,
        BaseMipLevel = 0,
        LevelCount = levels,
        BaseArrayLayer = 0,
        LayerCount = 1,
    };

    private static VkImageSubresourceRange LevelRange(int level) => new()
    {
        AspectMask = VkImageAspectFlags.ColorBit,
        BaseMipLevel = level,
        LevelCount = 1,
        BaseArrayLayer = 0,
        LayerCount = 1,
    };

    private struct PooledStaging
    {
        public GpuBuffer Buffer;
        public ulong Frame;
    }
}
