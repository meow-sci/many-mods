using System.Reflection;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using KSA;
using KSA.Rendering.Raytracing;
using NativeQueue = Brutal.VulkanApi.Queue;

namespace Purr2D2.Rendering;

/// <summary>Fail-closed private adapter for the audited 2026.12.16.6121 host.</summary>
internal static class NativeMeshGrowthHost
{
    // 6121 ships two KSA.dll builds with the same version: the pinned assembly snapshot and the
    // installed game. Their method IL is identical (only the generated regex class
    // names differ), so both module IDs are audited. Brutal.Vulkan and its abstractions are byte-identical to 5949.
    internal static readonly Guid[] AuditedKsaModules = [new("204dbd4c-4b39-4d16-adf3-98dc60c35f06"), new("b549c9a1-7c1b-41cf-9d40-38b597298655")];
    internal static readonly Guid AuditedVulkanModule = new("52acb320-b412-4d37-82d8-0f5036a87c3f");
    internal static readonly Guid AuditedAbstractionsModule = new("64b0e253-f675-44c8-83ea-94a473555e8f");
    internal static readonly Guid AuditedRenderCoreModule = new("db0d33d0-3169-4cb8-bd75-ccfa08c8bd63");
    internal static readonly Guid AuditedCoreModule = new("a2943e59-79c6-4a50-a238-5435756d499a");
    internal static readonly FieldInfo QueueCacheField = RequireField(typeof(Device), "_queues", typeof(Dictionary<(int, int), NativeQueue>));
    internal static readonly FieldInfo QueueLockField = RequireField(typeof(NativeQueue), "_lock", typeof(System.Threading.Lock));
    internal static readonly FieldInfo RaytraceCreateInfoField = RequireField(typeof(RaytracePipeline), "_createInfo", typeof(RaytracePipeline.CreateInfo));
    internal static readonly FieldInfo RaytraceDescriptorField = RequireField(typeof(RaytracePipeline), "_descriptorSet", typeof(VkDescriptorSet));

    internal static void ValidateLayout()
    {
        ValidateBuild(typeof(Program).Module.ModuleVersionId, typeof(Device).Module.ModuleVersionId,
            typeof(BufferEx).Module.ModuleVersionId, typeof(global::Core.Renderer).Module.ModuleVersionId,
            typeof(global::Core.CommandBufferPool).Module.ModuleVersionId);
        // These members are deliberately touched here as well as by their static
        // initializers, so host checks exercise the production field contract.
        _ = QueueCacheField; _ = QueueLockField; _ = RaytraceCreateInfoField; _ = RaytraceDescriptorField;
    }

    internal static void ValidateBuild(Guid ksa, Guid vulkan, Guid abstractions, Guid renderCore, Guid core)
    {
        if (Array.IndexOf(AuditedKsaModules, ksa) < 0 || vulkan != AuditedVulkanModule || abstractions != AuditedAbstractionsModule
            || renderCore != AuditedRenderCoreModule || core != AuditedCoreModule)
            throw new NotSupportedException("Native mesh growth requires the audited KSA 2026.12.16.6121 rendering modules; this host build needs a new compatibility audit.");
    }

    internal static FieldInfo RequireField(Type type, string name, Type fieldType)
    {
        var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null || field.FieldType != fieldType || field.IsStatic)
            throw new NotSupportedException($"Native mesh growth is unavailable: {type.FullName}.{name} changed.");
        return field;
    }
}
