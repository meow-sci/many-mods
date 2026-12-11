using System;
using System.Linq;
using KSA;

namespace MeowSci.SpacecatSpiff;

/// <summary>How the flight computer helps in Spacecat Spiff mode. In Hold and Upright the steering keys stay with the
/// flight computer (Auto), which turns them into rate commands and steers the foot rockets' gimbals.</summary>
public enum SpiffAssist
{
    /// <summary>Stock manual control: steering keys deflect the engines, nothing damps rotation.</summary>
    Off,
    /// <summary>Released keys: the flight computer stops the turn (rate hold in the local horizon frame). The tilt is
    /// not held, so air on the helmet slowly rocks a hovering kitten (measured: about 15 degrees, 13 s period).</summary>
    Hold,
    /// <summary>Released keys: the flight computer turns the head back up and holds it there (the default; measured
    /// hover: tilt under 0.5 degrees, rates under 0.1 degrees/s).</summary>
    Upright,
}

public sealed partial class SpiffController
{
    private KittenEva? _enableAfterEditor;
    private SpiffAssist? _appliedAssist;

    /// <summary>The stability assist for kittens in Spacecat Spiff mode (window and <c>spiff.assist</c>).</summary>
    public SpiffAssist Assist { get; set; } = SpiffAssist.Upright;

    /// <summary>Whether the assist last saw steering input (for the harness).</summary>
    internal bool AssistSteering { get; private set; }

    /// <summary>The kitten the window acts on: the flown EVA kitten, or the one in the editor.</summary>
    internal static KittenEva? Target => Program.Editor?.ExistingVehicle as KittenEva
        ?? Program.ControlledVehicle as KittenEva;

    /// <summary>Whether the two "make it a Spacecat Spiff" buttons can be pressed now; <paramref name="hint"/> says
    /// why not.</summary>
    internal bool CanPromote(KittenEva? kitten, out string hint)
    {
        hint = "";
        if (!SpiffPatches.Ready) hint = "Spacecat Spiff could not hook into the game; see the log.";
        else if (Program.IsEditorOpen) hint = "Leave the editor first.";
        else if (kitten == null || kitten.IsDisposed) hint = "Go on EVA with a kitten to use these.";
        else if (!ReferenceEquals(Program.ControlledVehicle, kitten)) hint = "Fly the kitten first.";
        else if (kitten.LocomotionState.Mode == LocomotionMode.Ladder) hint = "Let go of the ladder first.";
        else if (_pending) hint = "Working...";
        return hint.Length == 0;
    }

    /// <summary>Whether "Back to EVA" can be pressed now.</summary>
    internal bool CanUndo(KittenEva? kitten, out string hint)
    {
        hint = "";
        if (kitten == null || kitten.IsDisposed || (!IsEnabled(kitten) && !IsConfigured(kitten))) hint = "";
        else if (Program.IsEditorOpen) hint = "Leave the editor first.";
        else if (_pending) hint = "Working...";
        else return true;
        return false;
    }

    /// <summary>"Transmogrify in Editor": fit the default parts, open the vehicle editor on the kitten, and
    /// switch to Spacecat Spiff mode when the editor closes.</summary>
    internal void RequestLoadInEditor(KittenEva kitten) => Queue(kitten, () =>
    {
        CheckCanEnter(kitten);
        if (!ReferenceEquals(Program.ControlledVehicle, kitten))
            throw new InvalidOperationException("Fly the kitten first.");
        Configure(kitten);
        SpiffFitting.Fit(kitten);
        OpenEditor(kitten);
        _enableAfterEditor = kitten;
        SetStatus("Edit away, then exit the editor to fly.");
    });

    /// <summary>"Transmogrify Now!": fit the default parts where the kitten is and switch to
    /// Spacecat Spiff mode with its engines armed.</summary>
    internal void RequestTransmogrify(KittenEva kitten) => Queue(kitten, () =>
    {
        CheckCanEnter(kitten);
        Configure(kitten);
        SpiffFitting.Fit(kitten);
        Enable(kitten);
        ArmEngines(kitten);
        ApplyAssist(kitten, force: true);
        SetStatus("Transmogrified! Ignite and throttle up.");
    });

    /// <summary>"Back to EVA": leave Spacecat Spiff mode, take the Spacecat Spiff parts and nodes off.</summary>
    internal void RequestUndo(KittenEva kitten) => Queue(kitten, () => Undo(kitten));

    /// <summary>Arms or ignites/shuts down the kitten's engines (window and <c>spiff.engines</c>).</summary>
    internal void RequestEngines(KittenEva kitten, bool ignite) => Queue(kitten, () =>
    {
        if (!IsEnabled(kitten)) throw new InvalidOperationException("Transmogrify first.");
        if (ignite)
        {
            ArmEngines(kitten);
            kitten.SetEnum(VehicleEngine.MainIgnite);
            SetStatus("Engines lit. Throttle to climb.");
        }
        else
        {
            StopEngines(kitten);
            SetStatus("Engines off.");
        }
    });

    /// <summary>Queues the old mode switch directly (harness <c>spiff.mode</c>): Spacecat Spiff mode on or off
    /// without fitting or removing parts.</summary>
    internal void RequestMode(KittenEva kitten, bool spiff)
    {
        if (spiff) Queue(kitten, () => Enable(kitten));
        else Queue(kitten, () => Disable(kitten));
    }

    private void Undo(KittenEva kitten)
    {
        if (Program.IsEditorOpen) throw new InvalidOperationException("Leave the editor first.");
        if (ReferenceEquals(_enableAfterEditor, kitten)) _enableAfterEditor = null;
        Disable(kitten);
        StopEngines(kitten);
        int removed = SpiffFitting.Strip(kitten);
        var root = kitten.Parts.Root;
        bool nodesGone = SpiffConnectors.RemoveAll(root);
        if (nodesGone)
        {
            kitten.Parts.RecomputeAllDerivedData();
            kitten.UpdateVehicleConfiguration();
            _configured.Remove(kitten);
        }
        SetStatus(nodesGone
            ? "Back to EVA."
            : "Back to EVA. Some parts could not be removed; take them off in the editor.");
        Console.WriteLine($"spacecat-spiff: back to EVA {kitten.Id} ({removed} part(s) removed)");
    }

    private static void ArmEngines(KittenEva kitten)
    {
        foreach (var engine in kitten.Parts.Modules.Get<EngineController>())
            engine.SetIsActive(null, true);
        kitten.Parts.RecomputeAllDerivedData();
        // The flight computer only steers with gimbals of engines that were active when it last read the vehicle
        // (FlightComputer.ReadUpdatedVehicleConfiguration, GimbalController.HasActiveEngine); the stock staging
        // input queues the same re-read. Without it the foot rockets never gimbal (measured: no TVC at all).
        kitten.FlightComputer.ReadUpdatedVehicleConfiguration(kitten);
    }

    partial void OnUpdate()
    {
        if (_disposed) return;
        SpiffModeStore.Capturer ??= CaptureMode;
        // Load-in-editor switches to Spacecat Spiff mode once the editor has closed.
        if (_enableAfterEditor is { } edited && !Program.IsEditorOpen && !_pending)
        {
            _enableAfterEditor = null;
            if (!edited.IsDisposed && IsConfigured(edited))
                Queue(edited, () =>
                {
                    Enable(edited);
                    ArmEngines(edited);
                    ApplyAssist(edited, force: true);
                    SetStatus("Ready to fly. Ignite and throttle up.");
                });
        }
        if (Universe.CurrentSystem == null || Program.IsEditorOpen) return;
        RestoreLoaded();
        if (Program.ControlledVehicle is KittenEva flown && IsEnabled(flown))
        {
            AssistSteering = (flown.GetThrusterFlags() & ThrusterMapFlagsEx.AllRotation) != ThrusterMapFlags.None;
            // The flight computer is copied into the physics worker and back every step: a change made here, after
            // the frame, is overwritten by the worker's copy (measured: the assist buttons did nothing). Change it
            // at the frame hook, where no worker runs, as Queue does.
            if (_appliedAssist != Assist && !_assistQueued)
            {
                _assistQueued = true;
                SpiffFrameHook.Enqueue(() =>
                {
                    _assistQueued = false;
                    if (_disposed || flown.IsDisposed || !IsEnabled(flown)) return;
                    ApplyAssist(flown, force: false);
                });
            }
        }
    }

    private bool _assistQueued;

    /// <summary>Applies the stability assist to the flight computer (frame hook only: see OnUpdate).
    /// Steering keys stay with the flight computer in Auto: it turns them into rate commands and ramps the gimbals
    /// (FlightComputer.UpdateAttitudeError, ManualAxisOverride), then holds or tracks again when they are released.
    /// Switching to Manual while steering (the first design) gave full gimbal deflection with no damping, and the
    /// kitten tumbled.</summary>
    private void ApplyAssist(KittenEva kitten, bool force)
    {
        bool changed = _appliedAssist != Assist;
        _appliedAssist = Assist;
        if (!changed && !force) return;
        var computer = kitten.FlightComputer;
        if (Assist == SpiffAssist.Off)
        {
            computer.AttitudeMode = FlightComputerAttitudeMode.Manual; // stock manual flight from now on
            return;
        }
        computer.AttitudeFrame = VehicleReferenceFrame.EnuBody;
        if (Assist == SpiffAssist.Upright) computer.TrackTarget(FlightComputerAttitudeTrackTarget.Up);
        else computer.RateHold(VehicleReferenceFrame.EnuBody);
    }

    /// <summary>Kittens loaded from a save: configure every kitten that carries Spacecat Spiff nodes,
    /// and put those saved in Spacecat Spiff mode back into it.</summary>
    private void RestoreLoaded()
    {
        if (_pending) return;
        foreach (var vehicle in VehicleProvider.GetAllVehicles(includeDebris: true))
        {
            if (vehicle is not KittenEva kitten || kitten.IsDisposed) continue;
            var root = kitten.Parts.Root;
            if (!IsConfigured(kitten) && SpiffConnectors.GetOwned(root).Count > 0) _configured.Add(kitten);
            if (!SpiffModeStore.TryTake(root, out var json) || IsEnabled(kitten)) continue;
            SpiffModeRecord record;
            try
            {
                record = SaveJson.Deserialize<SpiffModeRecord>(json);
                SpiffModeRecord.Validate(record);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"spacecat-spiff: {kitten.Id} loads in EVA mode; its saved mode is unreadable: {ex.Message}");
                continue;
            }
            Queue(kitten, () =>
            {
                Enable(kitten); // engines stay disarmed after a load, by design
                _enabled[kitten] = new SpiffEvaSettings(record);
                if (record.Current != null) new SpiffFlightSettings(record.Current).Restore(kitten.FlightComputer);
                SetStatus("Spacecat Spiff mode restored. Ignite when ready.");
            });
            return; // one per frame: Queue takes one change at a time
        }
    }

    /// <summary>The mode record saved with a kitten's root part, or empty when it is not in Spacecat Spiff mode.</summary>
    private string CaptureMode(Part root)
    {
        foreach (var (kitten, original) in _enabled)
        {
            if (kitten.IsDisposed || !ReferenceEquals(kitten.Parts.Root, root)) continue;
            return SaveJson.Serialize(original.Capture(new SpiffFlightSettings(kitten.FlightComputer)));
        }
        return "";
    }
}
