using System.Xml.Linq;
using System.Xml.Serialization;
using KSA;

namespace Purr2D2.Rendering;

/// <summary>Reads the description of a piece on a worker, with a private serializer.</summary>
internal static class FragmentTemplateLoader
{
    // Overrides generate a dynamic serialization assembly: create it once, not once per cut.
    private static readonly Lazy<XmlSerializer> Serializer = new(BuildSerializer);
    internal static XmlSerializer CreateSerializer() => Serializer.Value;

    /// <summary>Keep generated roots and visual subparts out of both editor catalogs.</summary>
    internal static void HideFromEditor(AssetBundle bundle)
    {
        foreach (var part in bundle.Assets.OfType<PartTemplate>()) HideFromEditor(part);
    }

    internal static void HideFromEditor(PartTemplate part)
    {
        // OnDataLoad also appends resolved tags. Keep this repair idempotent on
        // decoded and initialized templates.
        bool found = false;
        for (int i = 0; i < part.EditorTags.Count; i++)
            if (part.EditorTags[i] == EditorTag.Hidden)
            {
                if (found) part.EditorTags.RemoveAt(i--);
                else found = true;
            }
        if (!found) part.EditorTags.Add(EditorTag.Hidden);
    }

    private static XmlSerializer BuildSerializer()
    {
        // Components is an XmlArray in 5801. The native override maps array items;
        // XmlElements would retain the old unwrapped schema and lose native rows.
        var components = new XmlAttributes { XmlArray = new("Components") };
        components.XmlArrayItems.Add(new("PartModel", typeof(PartModelModule.Template)));
        components.XmlArrayItems.Add(new("PartModelGlass", typeof(PartModelGlassModule.Template)));
        components.XmlArrayItems.Add(new("MeshView", typeof(MeshViewModule.Template)));
        components.XmlArrayItems.Add(new("Collider", typeof(ColliderModule.Template)));
        var overrides = new XmlAttributeOverrides();
        overrides.Add(typeof(PartTemplate), nameof(PartTemplate.Components), components);
        return new XmlSerializer(typeof(AssetBundle), overrides);
    }

    internal static AssetBundle Read(XmlSerializer serializer, byte[] xml, string id, int surfaceCount)
    {
        using var input = new MemoryStream(xml, writable: false);
        var document = XDocument.Load(input);
        if (document.Root?.Name != "Assets") throw new InvalidDataException("Generated fragment XML must have an Assets root.");
        FragmentTopology.Remove(document); // The mod's own, not a native content row.
        if (document.Root.Elements().FirstOrDefault(row => row.Name != "Part" && row.Name != "SubPart") is { } other)
            throw new InvalidDataException("Unsupported generated asset: " + other.Name);
        AssetBundle bundle;
        try
        {
            using var reader = document.CreateReader();
            bundle = serializer.Deserialize(reader, new XmlDeserializationEvents
            {
                OnUnknownAttribute = (_, args) => throw new InvalidDataException("Unknown generated XML attribute: " + args.Attr.Name),
                OnUnknownElement = (_, args) => throw new InvalidDataException("Unknown generated XML element: " + args.Element.Name),
            }) as AssetBundle ?? throw new InvalidDataException("Fragment XML could not be decoded.");
        }
        catch (InvalidOperationException error) { throw new InvalidDataException("Fragment XML could not be decoded without losing data.", error); }
        var parts = bundle.Assets.OfType<PartTemplate>().ToArray();
        var full = parts.SingleOrDefault(p => p.Id == id) ?? throw new InvalidDataException("Fragment template is missing.");
        // Native hover raycasts visit visual subparts only.
        var children = full.SubPartInstances.Select(p => p.Ref).ToHashSet(StringComparer.Ordinal);
        bool hasPicking = parts.Any(p => children.Contains(p.Id) && p.Components.OfType<MeshViewModule.Template>().Any());
        if (!full.Components.OfType<ColliderModule.Template>().Any(c => c.Colliders.Count > 0)
            || !hasPicking
            || full.InertMasses.Count == 0
            || parts.Sum(p => p.Components.Count(c => c is PartModelModule.Template or PartModelGlassModule.Template)) != surfaceCount)
            throw new InvalidDataException("Fragment XML lost its render, collision or mass components.");
        HideFromEditor(bundle);
        return bundle; // Registration, reference resolution and OnDataLoad stay on the game thread.
    }
}
