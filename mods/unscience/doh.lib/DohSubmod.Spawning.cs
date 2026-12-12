using System;
using System.Linq;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.DohLib.Spawning;
using MeowSci.WarPaintLib;
using MeowSci.Ui;

namespace MeowSci.DohLib;

public sealed partial class DohSubmod
{
    private static readonly string[] SmiteButton = { "SMITE" };
    private readonly ConsoleFilterCombo _paintPicker = new("doh-paint");

    private void RenderKittenList()
    {
        var kittens = _registry?.GetAll() ?? Array.Empty<SpawnedKittenEntry>();
        ConsoleUi.Section("Spawned kittens");
        if (kittens.Count == 0)
        {
            ConsoleUi.Hint("None yet.");
            return;
        }
        foreach (var entry in kittens)
        {
            ImGui.PushID(entry.KittenId);
            string name = entry.Vehicle?.Id ?? entry.KittenId;
            if (ConsoleUi.ActionRow(name, entry.CharacterId, "doh-kitten", SmiteButton, danger: true) == 0)
            {
                bool queued = _spawner?.RequestSmite(entry.KittenId) ?? false;
                LogStatus(queued ? $"Smite requested for '{name}'." : "That kitten is no longer available.", !queued);
            }
            ImGui.PopID();
        }
        ConsoleUi.Gap();
        if (ConsoleUi.Button("SMITE ALL", ConsoleUi.ButtonColumn(2), ConsoleButton.Danger, "doh-smite-all"))
        {
            int count = _spawner?.RequestSmiteAll() ?? 0;
            LogStatus($"Smite requested for {count} kitten(s) through KSA's native kill action.", count == 0);
        }
    }

    private void RenderPaintPresetRow()
    {
        var names = WarPaintService.Shared.Presets.Names;
        int current = -1;
        for (int i = 0; i < names.Count; i++) if (names[i] == _paintPresetName) current = i;
        // A preset deleted since it was picked keeps the colours it had.
        string preview = _paintPresetName == null ? "Stock" : $"{_paintPresetName} (saved colours)";
        if (_paintPicker.Row("War Paint preset", names, current, out int picked, preview, "Stock"))
            SelectPaintPreset(picked < 0 ? null : names[picked]);
    }

    private void SelectPaintPreset(string? name)
    {
        _paintPresetName = name;
        _spawnPaint = name != null && WarPaintService.Shared.Presets.TryGet(name, out var paint) ? paint.Clone() : null;
        _useCustomColor = _uniquePerKitten = false;
        _tintColor = float4.One;
    }

    // ---- Actions ----

    private void DoSpawn()
    {
        CancelPlacement();
        var target = GetSpawnTarget();
        if (_spawner == null || target == null) return;

        string? characterId = _selectedCharacterIndex >= 0 && _selectedCharacterIndex < _availableCharacters.Length
            ? _availableCharacters[_selectedCharacterIndex]
            : null;

        var request = new SpawnRequest
        {
            ReferenceVehicle = target,
            ReferenceVehicleId = target.Id,
            OffsetBodyFrame = new double3(_offset.X, _offset.Y, _offset.Z),
            Count = _spawnCount,
            VehicleName = _spawnName.ToString(),
            CharacterId = characterId,
            PaintPresetName = _paintPresetName,
            PaintSettings = _spawnPaint,
        };

        ReportSpawnResult(_spawner.Spawn(request), n => $"Spawned {n} kitten(s) at '{target.Id}'.");
    }

}
