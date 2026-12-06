using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace TerminalKit.Brutal;

/// <summary>
/// Hands out descriptor sets of one layout (storage buffers only) from a growing list of pools and
/// recycles released sets instead of freeing them, so steady state allocates nothing. Callers
/// release a set only once no frame in flight can still use it (through the renderer's deferred
/// release queue).
/// </summary>
internal sealed class DescriptorSetAllocator : IDisposable
{
    private readonly Device _device;
    private readonly DescriptorSetLayoutEx _layout;
    private readonly int _storageBuffersPerSet;
    private readonly int _setsPerPool;
    private readonly List<DescriptorPoolEx> _pools = new(4);
    private readonly Stack<VkDescriptorSet> _free = new(16);

    public DescriptorSetAllocator(Device device, DescriptorSetLayoutEx layout, int storageBuffersPerSet, int setsPerPool)
    {
        _device = device;
        _layout = layout;
        _storageBuffersPerSet = storageBuffersPerSet;
        _setsPerPool = setsPerPool;
    }

    public VkDescriptorSet Allocate()
    {
        if (_free.TryPop(out var set))
        {
            return set;
        }

        DescriptorPoolEx? pool = _pools.Count > 0 ? _pools[^1] : null;
        if (pool == null || pool.RemainingSets <= 0)
        {
            var size = new VkDescriptorPoolSize
            {
                Type = VkDescriptorType.StorageBuffer,
                DescriptorCount = _setsPerPool * _storageBuffersPerSet,
            };
            pool = _device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo
            {
                MaxSets = _setsPerPool,
                PoolSizes = new Span<VkDescriptorPoolSize>(ref size),
            }, null);
            _pools.Add(pool);
        }

        return _device.AllocateDescriptorSet(pool, _layout);
    }

    public void Release(VkDescriptorSet set)
    {
        if (!set.IsNull())
        {
            _free.Push(set);
        }
    }

    public void Dispose()
    {
        foreach (var pool in _pools)
        {
            pool.Dispose();
        }

        _pools.Clear();
        _free.Clear();
    }
}
