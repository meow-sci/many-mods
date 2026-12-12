using System;
using System.Collections.Generic;
using Brutal.Numerics;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.ThugLife;
using MeowSci.Ui;

namespace MeowSci.ThugLifeLib;

/// <summary>
/// ImGui surface for the thug-life mod: create new anchored sunglasses entries on a
/// selected vehicle/part/subpart and tune position, rotation, and size per entry.
/// </summary>
public sealed partial class ThugLifeSubmod : ISubmod, MeowSci.KsaAbstractions.Persistence.ISaveParticipantSource
{
    public string Name => "Thug Life - Sunglasses Anchor";
    public string Tooltip => "Apply the thug-life sunglasses meme as a 2D quad anchored to any part/subpart on a vehicle.";

    public static ThugLifeSubmod? Instance { get; private set; }

    private ThugLifeRenderManager? _manager;

    // Create-form state
    private readonly AnchorPicker _anchor = new("tl", subParts: true);
    private float3 _pendingPosition = new(0f, 0f, 0f);
    private float3 _pendingRotation = new(0f, 0f, 0f);
    private float _pendingWidth = 0.975f;
    private float _pendingHeight = 0.1875f;
    private string? _createError;

    public void Initialize()
    {
        Instance = this;
        _manager = new ThugLifeRenderManager("thug-life");
    }

    public void Update(double dt)
    {
        _manager?.Update(dt);
    }

    public void Dispose()
    {
        _manager?.Dispose();
        _manager = null;
        Instance = null;
    }

    internal ThugLifeRenderManager? Manager => _manager;

    public void RenderContent()
    {
        // The GPU resources come up lazily on the first entry (see ThugLifeRenderManager),
        // so "not ready" here means a real fault, not "not built yet".
        if (_manager == null || !_manager.IsReady)
        {
            ConsoleUi.Error(_manager?.LastError ?? "The sunglasses renderer is not running.");
            return;
        }

        RenderCreateSection();

        var entries = _manager.Entries;
        ConsoleUi.Section($"Sunglasses ({entries.Count})");
        if (entries.Count == 0) ConsoleUi.Hint("Nobody is wearing any yet.");
        ThugLifeEntry? toRemove = null;
        for (int i = 0; i < entries.Count; i++)
        {
            ImGui.PushID(i);
            RenderEntrySection(entries[i], first: i == 0, ref toRemove);
            ImGui.PopID();
        }
        if (toRemove != null) _manager.Remove(toRemove);
    }

    // ---- Create Section ----

    private void RenderCreateSection()
    {
        ConsoleUi.Section("New sunglasses", first: true);
        _anchor.Render();
        ConsoleUi.Gap();
        RenderTransformFields("tl-new", ref _pendingPosition, ref _pendingRotation, ref _pendingWidth, ref _pendingHeight);
        ConsoleUi.Gap();

        // The second button is a one-click preset for kittens: KittenGlassesPreset's pose is tuned to land on a cat's
        // face and means nothing on a rocket.
        bool kitten = KittenGlassesPreset.IsKitten(_anchor.Vehicle);
        float width = kitten ? ConsoleUi.ButtonColumn(2) : ConsoleUi.FullWidth;
        if (ConsoleUi.Button("ADD SUNGLASSES", width, ConsoleButton.Primary, "tl-add", _anchor.Anchor != null))
            CreateEntry(_anchor.Vehicle!);
        if (kitten)
        {
            ConsoleUi.SameLine();
            if (ConsoleUi.Button("THUG LIFE", width, ConsoleButton.Positive, "tl-kitten",
                    tip: "Slides a fitted pair onto this kitten's face. No part needed."))
                AnimateKittenGlasses(_anchor.Vehicle!);
        }
        ConsoleUi.Message(_createError, true);
    }

    private void CreateEntry(Vehicle vehicle)
    {
        Part? anchor = _anchor.Anchor;
        if (anchor == null)
        {
            _createError = "Select a part first.";
            return;
        }

        if (_manager == null) { _createError = "Renderer not ready."; return; }

        var entry = new ThugLifeEntry
        {
            Vehicle = vehicle,
            Part = anchor,
            Position = _pendingPosition,
            Rotation = _pendingRotation,
            Width = _pendingWidth,
            Height = _pendingHeight,
            Visible = true,
        };
        // The first Add is what brings the GPU pipeline up, so this is where a render
        // fault surfaces to the player.
        if (!_manager.Add(entry))
        {
            _createError = _manager.LastError ?? "thug-life renderer is unavailable.";
            return;
        }

        _createError = null;
        Console.WriteLine($"thug-life: anchored sunglasses to {vehicle.Id} / {anchor.Id}");

        // Reset offsets but keep dropdowns where they are so the user can iterate.
        _pendingPosition = new float3(0f, 0f, 0f);
        _pendingRotation = new float3(0f, 0f, 0f);
    }

    /// <summary>The panel's "Thug Life a kitten" button for <paramref name="kitten"/> (harness
    /// <c>unscience.thugLife</c>); returns the panel's error, or null.</summary>
    internal string? WearKittenGlasses(Vehicle kitten)
    {
        AnimateKittenGlasses(kitten);
        return _createError;
    }

    /// <summary>
    /// One-click kitten glasses: anchors the tuned preset and slides it onto the face.
    /// The create form's position/rotation/size fields are deliberately ignored — the whole
    /// point of the button is that it needs no tuning.
    /// </summary>
    private void AnimateKittenGlasses(Vehicle kitten)
    {
        if (_manager == null) { _createError = "Renderer not ready."; return; }

        Part? anchor = (ReferenceEquals(_anchor.Vehicle, kitten) ? _anchor.Anchor : null) ?? FirstTopLevelPart(kitten);
        if (anchor == null)
        {
            _createError = $"'{kitten.Id}' has no part to anchor to.";
            return;
        }

        var entry = KittenGlassesPreset.CreateEntry(kitten, anchor, KittenGlassesPreset.StartPosition);

        if (!_manager.Add(entry))
        {
            _createError = _manager.LastError ?? "thug-life renderer is unavailable.";
            return;
        }

        _createError = null;
        Console.WriteLine($"thug-life: animating sunglasses onto kitten {kitten.Id} / {anchor.Id}");
    }

    /// <summary>A kitten on EVA is rooted at its MMU backpack part; that is the fallback anchor.</summary>
    private static Part? FirstTopLevelPart(Vehicle vehicle)
    {
        foreach (var part in vehicle.Parts.Parts)
            return part;
        return null;
    }

    // ---- Entry Section ----

    private static void RenderEntrySection(ThugLifeEntry entry, bool first, ref ThugLifeEntry? toRemove)
    {
        if (!ConsoleUi.Fold(entry.Vehicle.Id, "tl-entry", defaultOpen: true, "on " + entry.Part.Id, first)) return;
        ConsoleUi.CheckboxRow("Visible", "tl-visible", ref entry.Visible);
        RenderTransformFields("tl-entry", ref entry.Position, ref entry.Rotation, ref entry.Width, ref entry.Height);
        ConsoleUi.Gap();
        if (ConsoleUi.Button("REMOVE", ConsoleUi.ButtonColumn(3), ConsoleButton.Danger, "tl-remove")) toRemove = entry;
    }

    // ---- Shared Fields ----

    private static readonly string[] RotationNames = { "P", "Y", "R" };

    private static void RenderTransformFields(string id, ref float3 position, ref float3 rotation, ref float width, ref float height)
    {
        ConsoleUi.Drag3Row("Position", id + "-pos", ref position, 0f, 0f, 0.001f, 3, " m", "In the part's own directions.");
        ConsoleUi.Drag3Row("Rotation", id + "-rot", ref rotation, -180f, 180f, 0.25f, 1, " deg", names: RotationNames);
        ConsoleUi.DragRow("Width", id + "-width", ref width, 0.001f, 50f, 0.001f, 3, " m");
        ConsoleUi.DragRow("Height", id + "-height", ref height, 0.001f, 50f, 0.001f, 3, " m");
    }
}
