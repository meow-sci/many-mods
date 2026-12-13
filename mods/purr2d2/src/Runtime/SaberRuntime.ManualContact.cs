using Brutal.Numerics;
using KSA;
using Purr2D2.Core;
using Purr2D2.Cutting;
using Purr2D2.Force;
using Purr2D2.Slicing;
using Purr2D2.Slicing.Detection;
using Purr2D2.Slicing.Planes;

namespace Purr2D2.Runtime;

internal enum SwingCutting { None, Manual, Passive }

// Cuts by touch: holding SWING (or a lit blade with "Cut while moving" on) cuts what the blade goes through. Every
// movement is tested in the frame it is made, also while earlier cuts are still being worked on. What it touched is cut
// at once (see ContactCuts) and is dropped only when the thing itself is gone.
internal sealed partial class SaberRuntime
{
    private readonly record struct RenderedPose(BladePose Blade, float2 Drag, bool Held, double Scale, double Length);
    // Either a part of a vessel or a tree or rock.
    private readonly record struct PendingContact(SwingContactDetector.Contact? Vessel, GroundContactDetector.Contact? Ground,
        double3 Emitter)
    {
        /// <summary>Real time, so that a cut's timeline includes its wait.</summary>
        internal long Found { get; } = System.Diagnostics.Stopwatch.GetTimestamp();
        internal double Time => Vessel?.Time ?? Ground!.Time;
        internal ulong Stroke => Vessel?.Stroke ?? Ground!.Stroke;
    }

    /// <summary>How long a touched thing may wait for the cuts before it.</summary>
    internal const double ContactPatience = 5;

    private readonly SwingPath _swingPath = new();
    private readonly SliceStrokeProvenance<Part> _vesselProvenance = new();
    private SwingContactDetector? _contacts;
    private SwingContactDetector Contacts => _contacts ??= new(_vesselProvenance);
    private readonly List<SwingContactDetector.Contact> _vesselHits = [];
    private readonly GroundContactDetector _ground = new();
    private readonly List<GroundContactDetector.Contact> _groundHits = [];
    private readonly List<PendingContact> _pendingContacts = [];
    // When the blade touched what it then cut, as far back as a contact may still wait.
    private readonly List<double> _cutTouches = [];
    private SwingCutting _swingCutting;
    private double _lastScale = 1;
    private SwingPath.Step? _swingStep;
    private RenderedPose? _renderedPose;
    private double _swingLength, _nextSwingPreparation;
    private float2 _swingDrag;
    private long _cosmeticVesselContacts, _confirmedVesselContacts, _admittedVesselCuts, _declinedVesselContacts;
    private string _lastVesselContactOutcome = "", _lastContactDecline = "";
    private bool SliceWorkActive => _sliceSequence.Active || _pendingContacts.Count != 0 || _cuts.Count != 0;

    private void BeginManualSwing(float2 pointer = default, float swooshThresholdPixels = 4)
    {
        BeginManualSwingSwoosh(pointer, swooshThresholdPixels);
        _swingPath.Break();
        _renderedPose = null;
    }

    // The last pose drawn while SWING was held is still to be looked at; it is marked as held.
    private void ReleaseManualSwing()
    {
        _manualSwingSwoosh.Release();
        _overlayDrag.Release();
    }

    // The swing was taken away (focus, overlay, kitten): it stops here, but what it already went through is still cut.
    private void InvalidateManualContact()
    {
        _swingPath.Break();
        _renderedPose = null;
    }

    private void ClearContacts()
    {
        _swingPath.Clear(); _contacts?.Reset(); _ground.Reset(); _pendingContacts.Clear(); _cutTouches.Clear(); _vesselProvenance.Clear(); CancelCuts();
        _renderedPose = null; _swingStep = null; _swingCutting = SwingCutting.None;
    }

    // Milliseconds of the latest movements, for the diagnostics page and the harness.
    private readonly Queue<double> _swingCost = new();
    private (double Median, double Worst) SwingCost => _swingCost.Count == 0 ? default
        : (_swingCost.Order().ElementAt(_swingCost.Count / 2), _swingCost.Max());
    private string SwingDiagnostics => $"Swing contact: {SwingCost.Median:F3} ms median, {SwingCost.Worst:F3} ms worst of {_swingCost.Count} movements; "
        + $"last {Contacts.Vessels} vessels, {Contacts.Meshes} meshes, {Contacts.MeshesTested} near the blade, {_ground.Rays} ground rays";

    private void ResetVesselContactDiagnostics()
    {
        _cosmeticVesselContacts = _confirmedVesselContacts = _admittedVesselCuts = _declinedVesselContacts = 0;
        _lastVesselContactOutcome = "";
    }

    private void DeclineVesselContact(string reason)
    {
        _declinedVesselContacts++;
        _lastVesselContactOutcome = _lastContactDecline = reason;
    }

    // Drawing only publishes the pose that was shown. Reading vessels, capturing and cutting happen in BeforePhysics.
    private void PublishManualPose(double3 emitter, double3 tip, float visualScale = 1f, double nominalLength = 0d) =>
        _renderedPose = new(new(_playerTime, emitter, tip), _overlayDrag.Offset, _overlayDrag.Held, visualScale, nominalLength);

    private void UpdateManualContact(bool simulationAdvancing)
    {
        ObserveSwing();
        StartCuts(simulationAdvancing);
        AdvanceCuts(simulationAdvancing);
    }

    /// <summary>Whether a moving blade may cut now, apart from which movements count.</summary>
    private bool BladeCuts => _fault == null && _owner is { IsDisposed: false } && SaberHeldForActions
        && _blade.Equipped && _blade.TargetOn && _blade.Deployment > .001f && _pose.Eligible
        && !ForceHolding && !ForcePicking && SaberLimits.SupportsSpeed(Universe.GetSimulationSpeed())
        && _pose.HasFreshBodyFrame && !Program.IsModalOpen() && !Program.HasMouseInputLatch
        && ReferenceEquals(_owner, Program.ControlledVehicle) && !_pose.ClashHeld && !_selectingSlice && !_sliceSequence.Active;

    // Takes the pose drawn last and finds what the blade went through on its way there.
    private void ObserveSwing()
    {
        _swingStep = null;
        var camera = Program.GetMainCamera();
        if (!BladeCuts || camera == null) { _swingPath.Break(); _swingCutting = SwingCutting.None; _renderedPose = null; CatchUp(camera); return; }
        if (!_freshPoseThisTick || _renderedPose is not { } rendered) return;
        _renderedPose = null;
        var cutting = rendered.Held && BFL9KUiVisible ? SwingCutting.Manual
            : !rendered.Held && _settings.PassiveContactCutsEnabled ? SwingCutting.Passive : SwingCutting.None;
        // SWING may be used while the blade is still coming out; by itself that growing is no swing.
        if (cutting != _swingCutting || cutting == SwingCutting.Passive && Math.Abs(rendered.Length - _swingLength) > .001) _swingPath.Break();
        _swingCutting = cutting; _swingLength = rendered.Length;
        if (cutting != SwingCutting.None) _lastScale = rendered.Scale;
        bool moving = cutting == SwingCutting.Passive || rendered.Drag != _swingDrag;
        _swingDrag = rendered.Drag;
        if (cutting == SwingCutting.None)
        {
            CatchUp(camera);
            if (_playerTime >= _nextSwingPreparation)
            { _nextSwingPreparation = _playerTime + .5; SwingContactDetector.Prepare(_owner!, camera, rendered.Length * 3 + 4 * rendered.Scale); }
            return;
        }
        var blade = rendered.Blade;
        _swingStep = _swingPath.Observe(blade, cutting == SwingCutting.Passive ? FixedToGround(blade) : blade, moving, rendered.Scale);
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        Contacts.Advance(_owner!, camera, _swingPath, blade, _swingStep, rendered.Scale, _vesselHits);
        _ground.Advance(_owner!, _swingPath, blade, _swingStep, rendered.Scale, _groundHits);
        if (_swingStep != null)
        {
            if (_swingCost.Count == 512) _swingCost.Dequeue();
            _swingCost.Enqueue(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        QueueContacts(blade.Base);
    }

    // SWING was let go while the first of several quick strokes was still being cut: its pieces have yet to appear, and
    // the later strokes went through them too.
    private void CatchUp(Camera? camera)
    {
        _swingPath.Forget(_playerTime);
        if (camera == null || _owner is not { IsDisposed: false } || _swingPath.Steps.Count == 0) return;
        var last = _swingPath.Steps[^1].To;
        Contacts.Advance(_owner, camera, _swingPath, last, null, _lastScale, _vesselHits);
        _groundHits.Clear();
        QueueContacts(last.Base);
    }

    private void QueueContacts(double3 hilt)
    {
        if (_vesselHits.Count + _groundHits.Count == 0) return;
        _confirmedVesselContacts += _vesselHits.Count + _groundHits.Count;
        foreach (var contact in _vesselHits) _pendingContacts.Add(new(contact, null, hilt));
        foreach (var contact in _groundHits) _pendingContacts.Add(new(null, contact, hilt));
        _pendingContacts.Sort(static (a, b) => a.Time.CompareTo(b.Time));
        _lastVesselContactOutcome = "Contact waits to be cut.";
    }

    // A walking kitten swings a blade it holds still. Near the ground its way is measured there; the body's turning
    // frame keeps the planet's rotation out of it.
    private BladePose FixedToGround(BladePose pose)
    {
        if (ClutterForceNative.OwnerBubble(_owner!) is not { } bubble || bubble.Origin.BubFrame != BubbleFrame.Ccf) return pose;
        var toCcf = _owner!.Parent.GetCci2Ccf(bubble.Origin.Time);
        var rotation = _owner.GetBody2Cci(); var position = _owner.GetPositionCci();
        return new(pose.Time, (position + pose.Base.Transform(rotation)).Transform(toCcf), (position + pose.Tip.Transform(rotation)).Transform(toCcf));
    }

    // The time between cuts counts from touch to touch, so it does not matter how long each cut took to begin.
    private bool TooSoon(double earlier, double later) => Math.Abs(later - earlier) < _settings.SliceIntervalMs * .001 - 1e-9;

    private void CountCut(double touched)
    {
        _cutTouches.RemoveAll(time => _playerTime - time > ContactPatience + 1);
        _cutTouches.Add(touched);
        _admittedVesselCuts++;
    }

    // Contacts are kept in the touched part's own frame, so a part may be separated, turn or fall while it waits.
    private void StartCuts(bool simulationAdvancing)
    {
        for (int i = 0; i < _pendingContacts.Count; i++)
        {
            var contact = _pendingContacts[i];
            string? decline = _owner == null ? "Its kitten is gone."
                : _playerTime - contact.Time > ContactPatience ? "Contact waited too long for the cuts before it."
                : contact.Ground is { } ground ? ground.Current(_owner) ? null : "The touched object is gone."
                : !contact.Vessel!.Current || !ReferenceEquals(contact.Vessel.Part.StructuralPart.Tree!.OwningVehicle!.Parent, _owner.Parent) ? "The touched part is gone." : null;
            decline ??= !_swingPath.Counts(contact.Stroke) && contact.Stroke != _swingPath.Stroke ? "Too small a movement to be a swing." : null;
            if (decline == null) continue;
            DeclineVesselContact(decline);
            _pendingContacts.RemoveAt(i--);
        }
        // Cutting changes vessels, which only a physics step may see; a paused game keeps the contacts.
        if (!simulationAdvancing || _sliceSequence.Active) return;
        for (int i = 0; i < _pendingContacts.Count && _cuts.Count < MaximumCuts; i++)
        {
            var pending = _pendingContacts[i];
            if (_cutTouches.Any(time => TooSoon(time, pending.Time)))
            {
                DeclineVesselContact($"Within {_settings.SliceIntervalMs} ms of another cut.");
                _pendingContacts.RemoveAt(i--);
                continue;
            }
            // What was touched first is cut, also when it takes longer to say how; the next one waits for that.
            if (i > 0 && TooSoon(_pendingContacts[i - 1].Time, pending.Time)) continue;
            // One cut of a thing at a time: what the next stroke went through are then the pieces (CatchUp).
            object thing = pending.Vessel != null ? pending.Vessel.Part.StructuralPart : pending.Ground!.Target.StableKey;
            if (!_swingPath.Counts(pending.Stroke) || _cuts.Any(cut => cut.Thing.Equals(thing))) continue;
            // The stroke is over, or enough of it was seen to say how the cut lies.
            bool over = pending.Stroke != _swingPath.Stroke;
            if (pending.Vessel is { } vessel)
            {
                var (way, through) = vessel.Follow();
                if (!over && !way.Enough(_playerTime, through, _lastScale)) continue;
                _pendingContacts.RemoveAt(i--);
                CutContact(vessel, way, through, pending);
            }
            else if (over || pending.Ground!.Way.Enough(_playerTime, GroundContactDetector.Thickness, _lastScale))
            {
                _pendingContacts.RemoveAt(i--);
                CutGround(pending.Ground!, pending);
            }
        }
    }

    private void CutGround(GroundContactDetector.Contact contact, PendingContact pending)
    {
        if (!contact.TryPlace(_lastScale, out var point, out var blade, out var motion))
        { DeclineVesselContact("The touched object cannot be read."); return; }
        if (!BeginGroundCut(contact.Target, point, blade, motion, contact.Stroke, pending.Found))
        { DeclineVesselContact("The cutter declined the tree or rock."); return; }
        CountCut(contact.Time); _lastVesselContactOutcome = "Tree or rock is being cut.";
        _audio.PlaySlice(_owner!, pending.Emitter, _settings.Volume);
    }

    private void CutContact(SwingContactDetector.Contact contact, SwingWay way, double through, PendingContact pending)
    {
        var part = contact.Part; var (blade, motion) = way.Cut(through, _lastScale);
        var plane = CutPlane.Through(Point(contact.PointLocal.Transform(part.MatrixAsmb2VehicleAsmb)), Point(blade), Point(motion));
        if (BeginVesselCut(part, contact.PointLocal, plane, contact.Stroke, pending.Found) is { } refusal)
        { DeclineVesselContact("The cutter declined the part: " + refusal); return; }
        TraceCut(part, plane, contact.Stroke, contact.Time);
        _renderer.AddCutSparks(part, contact.PointLocal, contact.NormalLocal, _playerTime);
        CountCut(contact.Time); _lastVesselContactOutcome = "Vessel contact is being cut.";
        _audio.PlaySlice(_owner!, pending.Emitter, _settings.Volume);
    }

    private static CutPoint Point(double3 value) => new(value.X, value.Y, value.Z);
}
