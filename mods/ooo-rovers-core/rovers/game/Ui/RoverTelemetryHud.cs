using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using MeowSci.OutOfOptions.Rovers.Physics;
using static MeowSci.OutOfOptions.Rovers.RoverHud;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Live measurements and wheel controls for the controlled rover, drawn with the driving HUD palette.</summary>
internal static partial class RoverTelemetryHud
{
    // Keep the player's TELEM preference while another control point owns the HUD.
    private static bool _enabled;
    internal static bool Visible => _enabled && Displayed != null;
    internal static RoverInstance? Displayed { get; private set; }
    internal static Reading Forces { get; private set; }
    internal static bool GradeLimit { get; private set; }
    internal static bool ChassisContact { get; private set; }
    internal static float2 Size { get; private set; }
    internal static float2 Grip { get; private set; }
    internal static float2 ResizeGrip => _resize?.Grip ?? default;
    internal static float Scale => _resize?.Scale ?? RoverHud.TelemetryScale;
    internal static int HoveredWheel { get; private set; } = -1;
    internal static float2[] MapCentres { get; private set; } = [];
    internal static float2[] TileCentres { get; private set; } = [];
    internal static float2[] SettingsCentres { get; private set; } = [];
    internal static float[] TravelFractions { get; private set; } = [];
    private static SuspensionTravel.Range[] _travel = [];
    private static bool _travelHovered;

    private static RoverRig? _rig;
    private static int[] _order = [];
    private static (string Name, int End)[] _positions = [];
    private static readonly (float Across, float Along)[] Map = new (float, float)[RoverRig.MaxWheels];
    private static HudResize? _resize;
    private static float2? _corner;
    private static float? _lift;
    private static bool _resetPlace;
    private static long _step = -1;
    private static float _gradeTime;
    private static int _direction;
    private static readonly ImColor8 Grounded = new(127, 234, 148, 255), Partial = new(255, 171, 93, 255),
        Airborne = new(255, 112, 104, 255), LockedFill = new(255, 166, 161, 244), LockedOutline = new(65, 20, 25, 255);

    internal readonly record struct Reading(bool Available, float Push, float Gravity, float Weight);

    internal static void Toggle()
    {
        _enabled = !_enabled;
        if (!Visible) HoveredWheel = -1;
    }

    internal static void Reset()
    {
        _enabled = false;
        LimitsVisible = false;
        _resize = null;
        ResetReadings();
        _rig = null;
        _order = [];
    }

    internal static void ResetPlace()
    {
        _resetPlace = true;
        _corner = null;
        _lift = null;
    }

    internal static void ResetReadings()
    {
        Displayed = null;
        Forces = default;
        GradeLimit = ChassisContact = false;
        HoveredWheel = -1;
        _step = -1;
        _gradeTime = 0;
        _direction = 0;
    }

    internal static void UpdateFor(RoverInstance rover, RoverRig rig)
    {
        if (!ReferenceEquals(Displayed, rover) || !ReferenceEquals(_rig, rig)) ResetReadings();
        if (!ReferenceEquals(_rig, rig))
        {
            _rig = rig;
            _order = [];
        }

        RoverSnapshot? snap = rover.Latest is { Solved: true } solved ? solved : null;
        Update(snap);
        Displayed = rover;
    }

    internal static void Draw(RoverInstance rover, RoverRig rig)
    {
        HoveredWheel = -1;
        _travelHovered = false;
        if (!Visible) return;
        RoverSnapshot? snap = rover.Latest is { Solved: true } solved ? solved : null;
        var view = ImGui.GetMainViewport();
        var resize = _resize ??= new(RoverHud.TelemetryScale);
        int rows = Math.Max(1, (rig.WheelCount + 1) / 2);
        float height = 3.55f + Math.Max(5.55f, rows * 2.75f);
        float extra = LimitsVisible ? LimitsHeight(rig.WheelCount) : 0;
        float em = MathF.Min(ImGui.GetFontSize() * resize.Scale,
            MathF.Min(view.WorkSize.X / 24.5f, view.WorkSize.Y / (height + extra + 1)));
        if (em < 1) return;
        float expansion = MathF.Round(extra * em);
        var size = new float2(24f * em, height * em + expansion);
        // A saved window on a different monitor may be almost entirely outside the current work area.
        var end = view.WorkPos + view.WorkSize;
        float2 previousCentre = _corner.GetValueOrDefault() + Size * .5f;
        if (_corner is { } corner && previousCentre.X >= view.WorkPos.X && previousCentre.X <= end.X
            && previousCentre.Y >= view.WorkPos.Y && previousCentre.Y <= end.Y)
        {
            // Lift the top only when opening SETTINGS. Resizing grows from the top left.
            var pos = corner;
            if (LimitsVisible && !_lift.HasValue) pos.Y -= expansion;
            if (!LimitsVisible) pos.Y += _lift ?? 0;
            float2 last = end - size;
            pos.X = Math.Clamp(pos.X, view.WorkPos.X, last.X);
            pos.Y = Math.Clamp(pos.Y, view.WorkPos.Y, last.Y);
            if (pos != corner) ImGui.SetNextWindowPos(pos, ImGuiCond.Always);
        }
        else
        {
            // An explicit top left avoids a deferred pivot position being clamped on the second frame.
            float left = MathF.Max(0, view.WorkSize.X - 6.5f * em - size.X);
            float top = Math.Clamp(view.WorkSize.Y * .75f - .6f * em - size.Y, 0, view.WorkSize.Y - size.Y);
            ImGui.SetNextWindowPos(view.WorkPos + new float2(left, top), _corner.HasValue || _resetPlace ? ImGuiCond.Always : ImGuiCond.FirstUseEver);
            if (_resetPlace && LimitsVisible) _lift = expansion;
            _resetPlace = false;
        }
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Panel);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(.55f * em));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, .35f * em);
        bool shown = ImGui.Begin("##ooo-rovers-core_rover_telemetry"u8, ImGuiWindowFlags.NoDecoration
            | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoFocusOnAppearing);
        ImGui.PopStyleVar(3);
        ImGui.PopStyleColor();
        try
        {
            if (!shown) return;
            if (_order.Length != rig.WheelCount) PrepareWheels(rig);
            // Restore even a position with too little space above, unless the player moved or resized it.
            var current = ImGui.GetWindowPos();
            if (!LimitsVisible) _lift = null;
            else if (!_lift.HasValue && _corner is { } old) _lift = old.Y - current.Y;
            else if (_corner?.Y != current.Y || Size != size) _lift = expansion;
            Size = size;
            _corner = current;
            var draw = ImGui.GetWindowDrawList();
            var at = ImGui.GetCursorScreenPos();
            var panelAt = at + new float2(0, expansion);
            FindHoveredWheel(at, panelAt, em, height, view.Pos);
            var grip = at + new float2(22.77f * em, 0);
            DrawGrip(draw, grip, em);
            Grip = grip + new float2(-.115f, .35f) * em - view.Pos;
            if (LimitsVisible)
            {
                bool canEdit = rover.Vehicle.IsControllable;
                if (!canEdit) Text(draw, at + new float2(10.7f, LimitsHeaderY + .2f) * em, .67f * em, Dim, "READ ONLY"u8);
                ImGui.BeginDisabled(!canEdit);
                try { DrawLimits(draw, at, em, expansion, view.Pos, rover, rig, snap); }
                finally { ImGui.EndDisabled(); }
            }
            DrawPanel(draw, panelAt, rover, rig, snap, em, height);
            if (HoveredWheel >= 0 && !_travelHovered && !ImGui.IsAnyItemHovered() && !ImGui.IsAnyItemActive())
                ImGui.SetTooltip(WheelName(HoveredWheel));
            // Keep the legend's help outside the editable controls, including when the panel is read-only.
            if (LimitsVisible && expansion > 0)
            {
                var lamp = at + new float2(17.2f, LimitsHeaderY) * em;
                var hit = new float2(5.5f, .95f) * em;
                TorqueCapCentre = lamp + hit * .5f - view.Pos;
                ReadoutHelp(lamp, hit,
                    "Gold means at least one motor has a torque cap below 100 percent.\nRight-click its slider for full torque."u8);
            }
            if (resize.Draw(draw, em, view.Pos)) RoverHud.SaveTelemetryScale(resize.Scale);
        }
        finally { ImGui.End(); }
    }

    private static void Update(RoverSnapshot? snap)
    {
        if (snap == null)
        {
            ResetReadings();
            return;
        }
        if (snap.Step == _step) return;
        _step = snap.Step;
        float dt = Math.Clamp(ImGui.GetIO().DeltaTime, 0, .1f);
        ChassisContact = snap.ChassisContact;

        Vector3 normal = default;
        float motorTorque = 0;
        foreach (ref readonly var wheel in snap.Wheels.AsSpan())
        {
            normal += wheel.ContactNormal * wheel.Load;
            motorTorque += MathF.Abs(wheel.MotorTorque);
        }
        int direction = snap.DriveDemand < 0 ? -1 : 1;
        if (snap.HasForces && normal.LengthSquared() > 1 && snap.Weight > 0)
        {
            normal = Vector3.Normalize(normal);
            Vector3 tangent = snap.Forward - Vector3.Dot(snap.Forward, normal) * normal;
            if (tangent.LengthSquared() > .01f)
            {
                tangent = Vector3.Normalize(tangent) * direction;
                float push = Vector3.Dot(snap.WheelForce, tangent);
                float gravity = -Vector3.Dot(snap.Gravity, tangent);
                if (float.IsFinite(push) && float.IsFinite(gravity))
                {
                    float blend = Forces.Available && direction == _direction ? 1 - MathF.Exp(-dt / .12f) : 1;
                    Forces = new Reading(true, Forces.Push + (push - Forces.Push) * blend,
                        Forces.Gravity + (gravity - Forces.Gravity) * blend, snap.Weight);
                    if (direction != _direction) _gradeTime = 0;
                    _direction = direction;
                    bool limited = !ChassisContact && MathF.Abs(snap.DriveDemand) > .1f && motorTorque > 1
                        && MathF.Abs(snap.ForwardSpeed) < .65f && Forces.Gravity > .05f * Forces.Weight
                        && Forces.Push <= Forces.Gravity * 1.06f;
                    _gradeTime = limited ? MathF.Min(.5f, _gradeTime + dt) : MathF.Max(0, _gradeTime - 2 * dt);
                    GradeLimit = !ChassisContact && _gradeTime >= (GradeLimit ? .12f : .26f);
                    return;
                }
            }
        }
        Forces = default;
        _gradeTime = 0;
        GradeLimit = false;
    }

    private static void DrawPanel(ImDrawListPtr draw, float2 at, RoverInstance rover, RoverRig rig, RoverSnapshot? snap, float em, float height)
    {
        float footer = height - 2.15f;
        Center(draw, at + new float2(2.12f, .16f) * em, .56f * em, Muted, "FORWARD"u8);
        Text(draw, at + new float2(4.55f, .16f) * em, .67f * em, Muted, "WHEEL TORQUE  N·m"u8);
        Text(draw, at + new float2(17.12f, .16f) * em, .67f * em, Muted, "FORCES  N"u8);

        DrawMap(draw, at + new float2(.15f, .82f) * em, em, footer - 3.29f, rover, rig, snap);
        DrawContactCount(draw, at + new float2(2.12f, footer - 2.29f) * em, em, rig.WheelCount, snap);
        for (int slot = 0; slot < _order.Length; slot++)
        {
            int i = _order[slot];
            var wheelAt = TileAt(at, slot, em);
            DrawWheel(draw, wheelAt, em, i, rig, rover.GetEffectiveMotor(i), snap);
        }
        draw.AddLine(at + new float2(16.9f, 1.16f) * em, at + new float2(16.9f, footer - .15f) * em, Track);
        DrawForces(draw, at + new float2(17.2f, 1.24f) * em, em, 2.37f);
        Center(draw, at + new float2(19.77f, 5.46f) * em, .57f * em, Dim,
            _direction < 0 ? "IN REVERSE"u8 : "FORWARD LINE"u8);

        draw.AddLine(at + new float2(0, footer) * em, at + new float2(22.9f, footer) * em, Track);
        Lamp(draw, at + new float2(.13f, footer + .41f) * em, em, ChassisContact, "CHASSIS CONTACT"u8);
        ReadoutHelp(at + new float2(.13f, footer + .25f) * em, new float2(7.6f, 1.1f) * em,
            "The body of the rover is contacting terrain. If stuck, try backing away\nor use RESET to drop the rover onto its wheels."u8);
        Lamp(draw, at + new float2(8.15f, footer + .41f) * em, em, GradeLimit, "GRADE LIMIT"u8);
        ReadoutHelp(at + new float2(8.15f, footer + .25f) * em, new float2(7.6f, 1.1f) * em,
            "The rover is trying to climb, but wheel push is barely matching or below gravity.\nCheck wheel contact, Drive mode and torque caps. Try a gentler route uphill."u8);
        ImGui.SetCursorScreenPos(at + new float2(16.25f, footer + .15f) * em);
        if (ActionButton(draw, ImGui.GetMainViewport().Pos, new float2(5.7f, 1.25f) * em, .8f * em, LimitsVisible,
                "##limits"u8, "SETTINGS"u8, "Show or hide wheel mode, steering, torque and steering-rate settings"u8, out LimitsCentre))
            LimitsVisible = !LimitsVisible;
    }

    private static void DrawContactCount(ImDrawListPtr draw, float2 at, float em, int total, RoverSnapshot? snap)
    {
        if (snap == null) Center(draw, at, 1.65f * em, Ink, "—"u8);
        else
        {
            int touching = snap.WheelsTouching;
            ImColor8 color = touching == 0 ? Airborne : touching == total ? Grounded : Partial;
            Center(draw, at, 1.65f * em, color, $"{touching}");
        }
        Center(draw, at + new float2(0, 1.55f * em), .64f * em, Muted, "CONTACT"u8);
    }

    // Use the same contacts as the solver's WheelsTouching count. A light load or no sample is not an AIR report.
    internal static bool IsAirborne(RoverSnapshot? snap, int i) =>
        snap is { Solved: true } && !snap.Wheels[i].TouchingSoil && !snap.Wheels[i].TouchingRock;

    // Rest hubs are immutable for the life of a rig. Keep the sort's capture off the per-frame path.
    private static void PrepareWheels(RoverRig rig)
    {
        _order = Enumerable.Range(0, rig.WheelCount).ToArray();
        _positions = InspectionView.WheelPositions(rig);
        _travel = SuspensionTravel.Build(rig);
        TravelFractions = new float[rig.WheelCount];
        Array.Fill(TravelFractions, float.NaN);
        MapCentres = new float2[rig.WheelCount];
        TileCentres = new float2[rig.WheelCount];
        SettingsCentres = new float2[rig.WheelCount];
        Array.Sort(_order, (a, b) =>
        {
            Vector3 first = rig.Wheels[a].Hub, second = rig.Wheels[b].Hub;
            int axle = second.Z.CompareTo(first.Z);
            return axle != 0 ? axle : first.Y.CompareTo(second.Y);
        });
        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity, minZ = minY, maxZ = maxY;
        foreach (ref readonly var wheel in rig.Wheels)
        {
            minY = MathF.Min(minY, wheel.Hub.Y);
            maxY = MathF.Max(maxY, wheel.Hub.Y);
            minZ = MathF.Min(minZ, wheel.Hub.Z);
            maxZ = MathF.Max(maxZ, wheel.Hub.Z);
        }
        for (int i = 0; i < rig.WheelCount; i++)
        {
            Vector3 hub = rig.Wheels[i].Hub;
            Map[i] = (maxY - minY > .01f ? (hub.Y - minY) / (maxY - minY) : .5f,
                maxZ - minZ > .01f ? (maxZ - hub.Z) / (maxZ - minZ) : .5f);
        }
    }

    internal static string PositionName(int i) => _positions[i].Name;
    private static ImString WheelName(int i) => $"W{i + 1} · {PositionName(i)}";

    private static float2 TileAt(float2 at, int slot, float em) =>
        at + new float2(4.55f + (slot % 2) * 6.2f, 1.16f + (slot / 2) * 2.75f) * em;

    private static float2 MapCentre(float2 at, float em, float height, int i)
    {
        var (across, along) = Map[i];
        return at + new float2(.68f + across * 2.58f, 1.19f + along * (height - 1.58f)) * em;
    }

    // All three hover surfaces are resolved before drawing so the same wheel is outlined on the same frame.
    private static void FindHoveredWheel(float2 at, float2 panelAt, float em, float height, float2 viewport)
    {
        var mapAt = panelAt + new float2(.15f, .82f) * em;
        var tileSize = new float2(5.98f, 2.58f) * em;
        var mapHalf = new float2(.63f) * em;
        for (int slot = 0; slot < _order.Length; slot++)
        {
            int i = _order[slot];
            var tile = TileAt(panelAt, slot, em);
            var map = MapCentre(mapAt, em, height - 2.15f - 3.29f, i);
            MapCentres[i] = map - viewport;
            TileCentres[i] = tile + tileSize * .5f - viewport;
            if (ReadoutHovered(map - mapHalf, 2 * mapHalf) || ReadoutHovered(tile, tileSize)) HoveredWheel = i;
            SettingsCentres[i] = new float2(float.NaN);
            if (LimitsVisible)
            {
                var settings = SettingsAt(at, slot, _order.Length, em);
                var size = new float2(SettingsWidth(em), SettingsTileHeight * em);
                SettingsCentres[i] = settings + new float2(size.X * .5f, .4f * em) - viewport;
                if (ReadoutHovered(settings, size)) HoveredWheel = i;
            }
        }
    }

    private static void DrawMap(ImDrawListPtr draw, float2 at, float em, float height, RoverInstance rover,
        RoverRig rig, RoverSnapshot? snap)
    {
        var font = ImGui.GetFont();
        var middle = at + new float2(1.97f, .03f) * em;
        draw.AddTriangleFilled(middle, middle + new float2(-.27f, .42f) * em,
            middle + new float2(.27f, .42f) * em, Forward);
        draw.AddLine(middle + new float2(0, .42f) * em, middle + new float2(0, .72f) * em, Forward, 1.5f);
        draw.AddRectFilled(at + new float2(1.19f, .8f) * em, at + new float2(2.75f, height) * em, ButtonFill, .22f * em);
        draw.AddLine(at + new float2(1.97f, .9f) * em, at + new float2(1.97f, height - .12f) * em, Track);
        for (int i = 0; i < rig.WheelCount; i++)
        {
            var (across, along) = Map[i];
            float2 p = MapCentre(at, em, height, i);
            var setting = rover.GetWheelControl(i);
            ImColor8 fill = setting.Mode switch
            {
                WheelMode.Drive => ActiveFill,
                WheelMode.Locked => LockedFill,
                _ => Track,
            };
            bool airborne = IsAirborne(snap, i);
            var half = new float2(.39f, .4f) * em;
            draw.AddRectFilled(p - half, p + half, fill, .13f * em);
            if (airborne) draw.AddRect(p - half, p + half, Airborne, .13f * em);
            if (HoveredWheel == i)
                draw.AddRect(p - half - new float2(.09f * em), p + half + new float2(.09f * em), Ink,
                    .13f * em, ImDrawFlags.None, MathF.Max(1, .07f * em));
            ImColor8 ink = snap == null ? Ink : airborne ? Airborne : Grounded;
            var label = p - new float2(0, .28f * em);
            float size = .55f * em;
            ImString number = $"{i + 1}";
            var centre = new float2(font.CalcTextSizeA(size, float.MaxValue, 0, number).X * .5f, 0);
            if (setting.Mode == WheelMode.Locked)
            {
                // A dark contour keeps both contact colors readable against the light locked fill.
                float edge = MathF.Max(1, .055f * em);
                draw.AddText(font, size, label - new float2(edge, 0) - centre, LockedOutline, number);
                draw.AddText(font, size, label + new float2(edge, 0) - centre, LockedOutline, number);
                draw.AddText(font, size, label - new float2(0, edge) - centre, LockedOutline, number);
                draw.AddText(font, size, label + new float2(0, edge) - centre, LockedOutline, number);
            }
            draw.AddText(font, size, label - centre, ink, number);
            DrawSteeringArc(draw, p, em, across, along, setting.Steering ? Lit : Dim);
        }
    }

    private static void DrawSteeringArc(ImDrawListPtr draw, float2 wheel, float em, float across, float along, ImColor8 ink)
    {
        const float quarter = MathF.PI * .25f;
        float side = across < .5f ? -1 : 1;
        float end = along < .1f ? -1 : along > .9f ? 1 : 0;
        float middle = (side < 0 ? MathF.PI : 0) + side * end * quarter;
        float start = middle - quarter, finish = middle + quarter, radius = .62f * em;
        float stroke = MathF.Max(1, .058f * em);
        draw.PathArcTo(wheel, radius, start, finish, 8);
        draw.PathStroke(ink, ImDrawFlags.None, stroke);
        Arrow(start, 1);
        Arrow(finish, -1);

        void Arrow(float angle, float inward)
        {
            var (sin, cos) = MathF.SinCos(angle);
            var radial = new float2(cos, sin);
            var tip = wheel + radial * radius;
            var wings = tip + new float2(-sin, cos) * (.14f * em * inward);
            var half = radial * (.074f * em);
            Span<float2> points = stackalloc float2[] { wings - half, tip, wings + half };
            draw.AddPolyline(points, ink, ImDrawFlags.None, stroke);
        }
    }

    private static void DrawWheel(ImDrawListPtr draw, float2 at, float em, int i, RoverRig rig, MotorSpec? motor, RoverSnapshot? snap)
    {
        ref readonly var mount = ref rig.Wheels[i];
        var size = new float2(5.98f, 2.58f) * em;
        draw.AddRectFilled(at, at + size, ButtonFill, .2f * em);
        if (HoveredWheel == i) draw.AddRect(at, at + size, Ink, .2f * em, ImDrawFlags.None, MathF.Max(1, .07f * em));
        ref readonly WheelReport wheel = ref (snap == null ? ref _emptyWheel : ref snap.Wheels[i]);
        bool slip = wheel.TouchingSoil && MathF.Abs(wheel.Slip) > .35f;
        ImColor8 color = slip ? Lit : Forward;
        var label = at + new float2(.99f, .21f) * em;
        Text(draw, label, .61f * em, IsAirborne(snap, i) ? Airborne : slip ? Lit : Muted,
            $"W{i + 1}  {Contact(in wheel, snap != null)}");
        if (snap != null && motor != null)
        {
            Bar(draw, at + new float2(.31f, .31f) * em, new float2(.34f, 1.91f) * em,
                wheel.MotorTorque, motor.StallTorque, color, wheel.MotorTorqueLimit);
            Text(draw, label + new float2(0, .57f * em), .95f * em, Ink, $"{MathF.Abs(wheel.MotorTorque):0}");
        }
        else Text(draw, label + new float2(0, .57f * em), .95f * em, Dim, "—"u8);

        DrawTravel(draw, at, em, i, rig, snap);
        if (snap == null) return;
        float tread = MathF.Abs(snap.SpinRate[i]) * mount.Wheel.Radius;
        ImString load = $"{tread:0.0} m/s  {wheel.Load:0} N";
        float font = .59f * em;
        float width = ImGui.GetFont().CalcTextSizeA(font, float.MaxValue, 0, load).X;
        font *= MathF.Min(1, 4.1f * em / MathF.Max(width, 1));
        Text(draw, label + new float2(0, 1.55f * em), font, Muted, load);
    }

    private static void DrawTravel(ImDrawListPtr draw, float2 at, float em, int i, RoverRig rig, RoverSnapshot? snap)
    {
        var range = _travel[i];
        float fraction = snap == null || !range.Available ? float.NaN : range.Fraction(SuspensionTravel.Height(rig, i, snap.Q));
        TravelFractions[i] = fraction;
        var top = at + new float2(5.51f, .34f) * em;
        float length = 1.90f * em;
        var bottom = top + new float2(0, length);
        float stroke = MathF.Max(1, .105f * em);
        if (range.Available)
        {
            draw.AddLine(top, bottom, Track, stroke);
            float y = top.Y + length * .5f;
            draw.AddLine(new float2(top.X - .10f * em, y), new float2(top.X + .10f * em, y), Dim);
            if (float.IsFinite(fraction))
            {
                y = bottom.Y - fraction * length;
                var ink = fraction < .04f || fraction > .96f ? Lit : Forward;
                draw.AddLine(new float2(top.X - .23f * em, y), new float2(top.X + .23f * em, y), ink, MathF.Max(1, .095f * em));
            }
        }
        else
        {
            var mid = (top + bottom) * .5f;
            draw.AddLine(mid - new float2(.18f * em, 0), mid + new float2(.18f * em, 0), Dim);
        }
        if (ReadoutHovered(top - new float2(.36f, .12f) * em, new float2(.72f, 2.14f) * em) && !ImGui.IsAnyItemActive())
        {
            _travelHovered = true;
            if (!range.Available) ShowReadoutHelp("Rigid wheel mount — no suspension travel."u8);
            else if (!float.IsFinite(fraction)) ShowReadoutHelp("Suspension travel — waiting for physics."u8);
            else ShowReadoutHelp($"Suspension travel: {fraction * 100:0.#}% of {(range.Bump - range.Droop) * 100:0.#} cm\nTop: compressed • Bottom: extended");
        }
    }

    private static readonly WheelReport _emptyWheel;
    private static ReadOnlySpan<byte> Contact(in WheelReport wheel, bool available) => !available ? ""u8 :
        wheel.TouchingRock ? wheel.TouchingSoil ? "MIXED"u8 : "ROCK"u8 : wheel.TouchingSoil ? "SOIL"u8 : "AIR"u8;

    internal static void DrawForceSummary(ImDrawListPtr draw, float2 at, float em)
    {
        Center(draw, at + new float2(2.57f * em, 0), .68f * em, Muted,
            _direction < 0 ? "FORCES N · REVERSE"u8 : "FORCES N"u8);
        DrawForces(draw, at + new float2(0, .96f * em), em, 2.05f);
    }

    private static void DrawForces(ImDrawListPtr draw, float2 at, float em, float barHeight)
    {
        var barSize = new float2(.59f, barHeight) * em;
        float scale = MathF.Max(Forces.Weight * .5f, MathF.Max(MathF.Abs(Forces.Push), MathF.Abs(Forces.Gravity)));
        for (int i = 0; i < 2; i++)
        {
            float2 p = at + new float2(1.24f + i * 2.66f, 0) * em;
            float value = i == 0 ? Forces.Push : Forces.Gravity;
            ImColor8 color = i == 0 ? Forward : Lit;
            SignedBar(draw, p - new float2(barSize.X * .5f, 0), barSize, value, scale, color);
            if (Forces.Available)
                Center(draw, p + new float2(0, barHeight + .14f) * em, .82f * em, Ink,
                    $"{(MathF.Abs(value) < .5f ? 0 : value):+0;-0;0}");
            else Center(draw, p + new float2(0, barHeight + .14f) * em, .82f * em, Dim, "—"u8);
            Center(draw, p + new float2(0, barHeight + 1.09f) * em, .6f * em, Muted, i == 0 ? "PUSH"u8 : "GRAVITY"u8);
            if (ReadoutHovered(p - new float2(1.2f * em, 0), new float2(2.4f, barHeight + 1.75f) * em)
                && !ImGui.IsAnyItemActive())
            {
                ImString direction = _direction < 0 ? "Reverse line"u8 : "Forward line"u8;
                ImString explanation = i == 0
                    ? "Net wheel force along the surface. + pushes in this direction; − resists it."u8
                    : "Gravity along the surface. + opposes this direction; − assists it."u8;
                ImGui.SetTooltip($"{direction}\n{explanation}\nBoth bars share a scale in N. Above the middle is +, below is −.");
            }
        }
    }

    private static void SignedBar(ImDrawListPtr draw, float2 at, float2 size, float value, float scale, ImColor8 color)
    {
        draw.AddRectFilled(at, at + size, Track, 2);
        float zero = at.Y + size.Y * .5f;
        if (Forces.Available && scale > 0 && float.IsFinite(value))
        {
            float tip = zero - size.Y * .5f * Math.Clamp(value / scale, -1, 1);
            if (MathF.Abs(tip - zero) > .4f)
                draw.AddRectFilled(new float2(at.X, MathF.Min(zero, tip)), new float2(at.X + size.X, MathF.Max(zero, tip)), color, 2);
        }
        draw.AddLine(new float2(at.X - 1, zero), new float2(at.X + size.X + 1, zero), Muted);
    }

    private static void Bar(ImDrawListPtr draw, float2 at, float2 size, float value, float scale, ImColor8 color, float tick = 0)
    {
        draw.AddRectFilled(at, at + size, Track, 2);
        if (!(scale > 0) || !float.IsFinite(value)) return;
        float fill = size.Y * Math.Clamp(MathF.Abs(value) / scale, 0, 1);
        if (fill > .4f) draw.AddRectFilled(at + new float2(0, size.Y - fill), at + size, color, 2);
        if (tick > 0)
        {
            float y = at.Y + size.Y * (1 - Math.Clamp(tick / scale, 0, 1));
            draw.AddLine(new float2(at.X - 2, y), new float2(at.X + size.X + 2, y), Ink);
        }
    }

    private static void Lamp(ImDrawListPtr draw, float2 at, float em, bool active, ImString label)
    {
        ImColor8 color = active ? Lit : Dim;
        draw.AddCircleFilled(at + new float2(.18f, .34f) * em, .125f * em, color);
        Text(draw, at + new float2(.47f, 0) * em, .67f * em, color, label);
    }

    private static void Text(ImDrawListPtr draw, float2 at, float size, ImColor8 color, ImString value) =>
        draw.AddText(ImGui.GetFont(), size, at, color, value);

    private static void Center(ImDrawListPtr draw, float2 at, float size, ImColor8 color, ImString value)
    {
        var font = ImGui.GetFont();
        at.X -= font.CalcTextSizeA(size, float.MaxValue, 0, value).X * .5f;
        draw.AddText(font, size, at, color, value);
    }
}
