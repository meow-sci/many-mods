using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.ByoMusicLib;

public sealed partial class ByoMusicSubmod : ISubmod
{
    private readonly LibraryFileBrowser _browser = new(SoundLibrary.Files, "byo_music", "IMPORT SOUND") { ConsoleSignature = SubmodWindow.Signature };
    private readonly ConsoleFilterCombo _soundPicker = new("byo-sound"), _vesselPicker = new("byo-vessel");
    private readonly List<VesselSound> _sounds = new();
    private string[] _files = Array.Empty<string>();
    private string? _file, _targetId;
    private bool _repeat;
    private float _gap, _volume = .5f, _range = 1000;
    private double _scanTimer;
    private string _status = "";
    public string Name => "BYO Music";
    public string Tooltip => "Attach imported sounds to vessels in 3D, with repeat and gaps.";
    public void Initialize() => _files = SoundLibrary.Files.Scan();
    public void Update(double dt)
    {
        _scanTimer += dt;
        if (_scanTimer >= 2) { _scanTimer = 0; _files = SoundLibrary.Files.Scan(); }
        foreach (var sound in _sounds) sound.Update(dt);
    }
    public void RenderFloatingWindows() => _browser.Render(name =>
    {
        _file = name;
        _files = SoundLibrary.Files.Scan();
        _status = $"Imported {name}.";
    });

    public void RenderContent()
    {
        ConsoleUi.Section("Play a sound", first: true);
        int selected = _file == null ? -1 : Array.IndexOf(_files, _file);
        if (_soundPicker.Row("Sound", _files, selected, out int sound, _files.Length == 0 ? "Import one first" : "Choose a sound..."))
            _file = _files[sound];
        _targetId ??= VehicleProvider.GetControlledVehicle()?.Id;
        if (_vesselPicker.VehicleRow("Vessel", _targetId, out var picked, tip: "The sound comes from this vessel, also in space and in time warp."))
            _targetId = picked!.Id;
        ConsoleUi.PercentRow("Volume", "byo-volume", ref _volume, "Of the game's sound effects volume.");
        ConsoleUi.DragRow("Heard within", "byo-range", ref _range, 1, 100000, 10, 0, " m");
        ConsoleUi.CheckboxRow("Repeat", "byo-repeat", ref _repeat);
        ImGui.BeginDisabled(!_repeat);
        ConsoleUi.DragRow("Pause between plays", "byo-gap", ref _gap, 0, 3600, .1f, 1, " s");
        ImGui.EndDisabled();

        ConsoleUi.Gap();
        var target = VehicleProvider.GetAllVehicles().FirstOrDefault(v => !v.IsDisposed && v.Id == _targetId);
        bool ready = target != null && _file != null && _files.Contains(_file);
        if (ConsoleUi.Button("PLAY ON VESSEL", ConsoleUi.FullWidth, ConsoleButton.Primary, "byo-play", ready))
        {
            try
            {
                // Replaying the same file on the same vessel replaces it rather than doubling gain.
                foreach (var old in _sounds.Where(s => s.Target == target && s.FileName == _file)) old.Stop();
                _sounds.RemoveAll(s => s.Target == target && s.FileName == _file);
                _sounds.Add(new(target!, _file!, _repeat, _gap, _volume, _range));
                _status = $"Loading {_file} on {target!.Id}...";
            }
            catch (Exception ex) { _status = ex.Message; Console.WriteLine($"byo-music: {ex}"); }
        }
        float width = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("IMPORT SOUND...", width, id: "byo-import", tip: "OGG, WAV or MP3.")) _browser.Open();
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("REFRESH LIBRARY", width, id: "byo-refresh", tip: SoundLibrary.Files.DirectoryPath)) _files = SoundLibrary.Files.Scan();
        if (_status.Length > 0)
        {
            ConsoleUi.Gap();
            ConsoleUi.Hint(_status);
        }

        if (_sounds.Count == 0) return;
        ConsoleUi.Section("On vessels");
        width = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("STOP ALL", width, ConsoleButton.Danger, "byo-stop-all")) foreach (var playing in _sounds) playing.Stop();
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("CLEAR STOPPED", width, id: "byo-clear")) _sounds.RemoveAll(s => s.Finished);
        for (int i = 0; i < _sounds.Count; i++) RenderSound(_sounds[i], i);
    }

    private static void RenderSound(VesselSound sound, int index)
    {
        ImGui.PushID(index);
        if (ConsoleUi.Fold(sound.FileName, "byo-playing", defaultOpen: true, note: sound.Target.Id))
        {
            ConsoleUi.Readout("State", sound.Status);
            ImGui.BeginDisabled(sound.Finished);
            ConsoleUi.PercentRow("Volume", "byo-playing-volume", ref sound.Volume);
            ConsoleUi.DragRow("Heard within", "byo-playing-range", ref sound.RangeMetres, 1, 100000, 10, 0, " m");
            ConsoleUi.CheckboxRow("Repeat", "byo-playing-repeat", ref sound.Repeat);
            ConsoleUi.DragRow("Pause between plays", "byo-playing-gap", ref sound.GapSeconds, 0, 3600, .1f, 1, " s");
            ImGui.EndDisabled();
            ConsoleUi.Gap();
            float width = ConsoleUi.ButtonColumn(2);
            if (ConsoleUi.Button(sound.Paused ? "RESUME" : "PAUSE", width, id: "byo-playing-pause", enabled: !sound.Finished)) sound.Paused = !sound.Paused;
            ConsoleUi.SameLine();
            if (ConsoleUi.Button("STOP", width, ConsoleButton.Danger, "byo-playing-stop", !sound.Finished)) sound.Stop();
        }
        ImGui.PopID();
    }

    public void Dispose()
    {
        foreach (var sound in _sounds) sound.Dispose();
        _sounds.Clear();
    }
}
