using System.Threading;
using KSA;

namespace Purr2D2.Rendering;

/// <summary>One main-thread registration cursor; each advance performs at most one native call.</summary>
internal sealed class AuthoredDebrisRegistration : IAuthoredDebrisRegistration
{
    private readonly PreparedAuthoredDebrisAsset _prepared;
    private readonly FragmentAssetRegistration? _registration;
    private bool _recorded;

    public PartTemplate? Template { get; private set; }
    public bool Done => Template != null;

    internal AuthoredDebrisRegistration(PartTemplate existing)
    {
        Template = existing;
        _prepared = null!;
        _registration = null;
    }

    internal AuthoredDebrisRegistration(PreparedAuthoredDebrisAsset prepared, KSA.Mod mod)
    {
        _prepared = prepared;
        _registration = new(prepared.Bundle, mod);
    }

    /// <summary>Advance one registration, complete reference pass, or native initialization.</summary>
    public void AdvanceOne()
    {
        if (Done) return;
        if (!_registration!.Done)
        {
            _registration.AdvanceOne();
            return;
        }
        if (!_recorded)
        {
            RuntimeFragmentAssets.RecordAuthoredDebrisRegistration(_prepared.Bundle);
            _recorded = true;
        }
        Template = ModLibrary.Get<PartTemplate>(_prepared.Id);
    }

}

internal static partial class RuntimeFragmentAssets
{
    /// <summary>Install the worker/main-thread bridge after RuntimeFragmentAssets.Initialize.</summary>
    internal static void InstallAuthoredDebrisCallbacks()
    {
        AuthoredDebrisAssets.PrepareOnWorker = PrepareAuthoredDebrisWorker;
        AuthoredDebrisAssets.BeginRegistration = BeginAuthoredDebrisRegistration;
    }

    /// <summary>Pure-data preparation. Never reads KSA world or registry state, never touches the disk.</summary>
    internal static PreparedAuthoredDebrisAsset[] PrepareAuthoredDebrisWorker(AuthoredDebrisShape[] shapes, CancellationToken cancel)
    {
        var serializer = FragmentTemplateLoader.CreateSerializer();
        var prepared = new PreparedAuthoredDebrisAsset[shapes.Length];
        for (int i = 0; i < prepared.Length; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var (id, xml) = AuthoredDebrisAssets.Build(shapes[i], cancel);
            prepared[i] = new(id, FragmentTemplateLoader.Read(serializer, xml, id, shapes[i].Surfaces.Length));
            Descriptions[id] = xml;
        }
        return prepared;
    }

    /// <summary>Called on the main thread after detached worker preparation completes.</summary>
    internal static IAuthoredDebrisRegistration BeginAuthoredDebrisRegistration(PreparedAuthoredDebrisAsset prepared)
    {
        if (!_initialized || _mod == null) throw new InvalidOperationException("Runtime slice assets are unavailable.");
        if (FragmentAssetRegistration.TryGetAsset<PartTemplate>(prepared.Id, out var existing) && existing != null)
            return new AuthoredDebrisRegistration(existing);
        return new AuthoredDebrisRegistration(prepared, _mod);
    }

    internal static void RecordAuthoredDebrisRegistration(AssetBundle bundle) =>
        _registeredTemplates += bundle.Assets.OfType<PartTemplate>().Count();

}
