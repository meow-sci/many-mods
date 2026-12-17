using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using MeowSci.PreGame.Rovers.Physics;
using static MeowSci.PreGame.Rovers.RoverHud;

namespace MeowSci.PreGame.Rovers;

/// <summary>Live measurements for the controlled rover, drawn with the driving HUD palette.</summary>
internal static class RoverTelemetryHud
{
    internal static bool Visible;
    internal static RoverInstance? Displayed { get; private set; }
    internal static Reading Forces { get; private set; }
    internal static bool GradeLimit { get; private set; }
    internal static bool ChassisContact { get; private set; }
    internal static float2 Size { get; private set; }
    internal static float2 Grip { get; private set; }

    private static RoverRig? _rig;
    private static int[] _order = [];
    private static long _step = -1;
    private static float _gradeTime;
    private static int _direction;
    private static readonly ImColor8 Grounded = new(127, 234, 148, 255), Partial = new(255, 171, 93, 255),
        Airborne = new(255, 112, 104, 255);

    internal readonly record struct Reading(bool Available, float Push, float Gravity, float Weight);

    internal static void Toggle()
    {
        Visible = !Visible;
    }

    internal static void Reset()
    {
        Visible = false;
        ResetReadings();
        _rig = null;
        _order = [];
    }

    internal static void ResetReadings()
    {
        Displayed = null;
        Forces = default;
        GradeLimit = ChassisContact = false;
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
            _order = Enumerable.Range(0, rig.WheelCount).ToArray();
            Array.Sort(_order, (a, b) =>
            {
                Vector3 first = rig.Wheels[a].Hub, second = rig.Wheels[b].Hub;
                int axle = second.Z.CompareTo(first.Z);
                return axle != 0 ? axle : first.Y.CompareTo(second.Y);
            });
        }

        RoverSnapshot? snap = rover.Latest is { Solved: true } solved ? solved : null;
        Update(snap);
        Displayed = rover;
    }

    internal static void Draw(RoverInstance rover, RoverRig rig)
    {
        if (!Visible) return;
        RoverSnapshot? snap = rover.Latest is { Solved: true } solved ? solved : null;
        var view = ImGui.GetMainViewport();
        int rows = Math.Max(1, (rig.WheelCount + 1) / 2);
        float height = 3.55f + Math.Max(5.55f, rows * 2.75f);
        float em = MathF.Min(ImGui.GetFontSize(), MathF.Min(view.WorkSize.X / 24.5f, view.WorkSize.Y / (height + 1)));
        var size = new float2(24f, height) * em;
        float right = MathF.Max(size.X, view.WorkSize.X - 6.5f * em);
        var corner = view.WorkPos + new float2(right, view.WorkSize.Y * .27f);
        ImGui.SetNextWindowPos(corner, ImGuiCond.FirstUseEver, new float2(1, 0));
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Panel);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(.55f * em));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, .35f * em);
        bool shown = ImGui.Begin("##pregame_rover_telemetry"u8, ImGuiWindowFlags.NoDecoration
            | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoFocusOnAppearing);
        ImGui.PopStyleVar(3);
        ImGui.PopStyleColor();
        try
        {
            if (!shown) return;
            Size = size;
            DrawPanel(rig, snap, em, height);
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

    private static void DrawPanel(RoverRig rig, RoverSnapshot? snap, float em, float height)
    {
        var draw = ImGui.GetWindowDrawList();
        var at = ImGui.GetCursorScreenPos();
        float footer = height - 2.15f;
        float2 grip = at + new float2(22.77f * em, 0);
        DrawGrip(draw, grip, em);
        Grip = grip + new float2(-.115f, .35f) * em - ImGui.GetMainViewport().Pos;
        DrawContactCount(draw, at + new float2(2.12f, -.15f) * em, em, rig.WheelCount, snap);
        Center(draw, at + new float2(2.12f, 2.26f) * em, .56f * em, Muted, "FORWARD"u8);
        Text(draw, at + new float2(4.55f, .16f) * em, .67f * em, Muted, "WHEEL TORQUE  N·m"u8);
        Text(draw, at + new float2(17.12f, .16f) * em, .67f * em, Muted, "FORCES  N"u8);

        DrawMap(draw, at + new float2(.15f, 2.99f) * em, em, footer - 3.29f, rig, snap);
        for (int slot = 0; slot < _order.Length; slot++)
        {
            int i = _order[slot];
            var wheelAt = at + new float2(4.55f + (slot % 2) * 6.2f, 1.16f + (slot / 2) * 2.75f) * em;
            DrawWheel(draw, wheelAt, em, i, rig.Wheels[i], snap);
        }
        draw.AddLine(at + new float2(16.9f, 1.16f) * em, at + new float2(16.9f, footer - .15f) * em, Track);
        DrawForces(draw, at + new float2(17.2f, 1.24f) * em, em, 2.37f);
        Center(draw, at + new float2(19.77f, 5.46f) * em, .57f * em, Dim,
            _direction < 0 ? "IN REVERSE"u8 : "FORWARD LINE"u8);

        draw.AddLine(at + new float2(0, footer) * em, at + new float2(22.9f, footer) * em, Track);
        Lamp(draw, at + new float2(.13f, footer + .41f) * em, em, ChassisContact, "CHASSIS CONTACT"u8);
        Lamp(draw, at + new float2(8.15f, footer + .41f) * em, em, GradeLimit, "GRADE LIMIT"u8);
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

    private static void DrawMap(ImDrawListPtr draw, float2 at, float em, float height, RoverRig rig, RoverSnapshot? snap)
    {
        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity, minZ = minY, maxZ = maxY;
        foreach (ref readonly var wheel in rig.Wheels)
        {
            minY = MathF.Min(minY, wheel.Hub.Y);
            maxY = MathF.Max(maxY, wheel.Hub.Y);
            minZ = MathF.Min(minZ, wheel.Hub.Z);
            maxZ = MathF.Max(maxZ, wheel.Hub.Z);
        }
        var middle = at + new float2(1.97f, .03f) * em;
        draw.AddTriangleFilled(middle, middle + new float2(-.27f, .42f) * em,
            middle + new float2(.27f, .42f) * em, Forward);
        draw.AddLine(middle + new float2(0, .42f) * em, middle + new float2(0, .72f) * em, Forward, 1.5f);
        draw.AddRectFilled(at + new float2(1.19f, .8f) * em, at + new float2(2.75f, height) * em, ButtonFill, .22f * em);
        draw.AddLine(at + new float2(1.97f, .9f) * em, at + new float2(1.97f, height - .12f) * em, Track);
        for (int i = 0; i < rig.WheelCount; i++)
        {
            Vector3 hub = rig.Wheels[i].Hub;
            float across = maxY - minY > .01f ? (hub.Y - minY) / (maxY - minY) : .5f;
            float along = maxZ - minZ > .01f ? (maxZ - hub.Z) / (maxZ - minZ) : .5f;
            float2 p = at + new float2(.68f + across * 2.58f, 1.19f + along * (height - 1.58f)) * em;
            bool grounded = snap != null && snap.Wheels[i].Load > 1;
            draw.AddRectFilled(p - new float2(.39f, .4f) * em, p + new float2(.39f, .4f) * em, Track, .13f * em);
            Center(draw, p - new float2(0, .28f * em), .55f * em, grounded ? Forward : Ink, $"{i + 1}");
        }
    }

    private static void DrawWheel(ImDrawListPtr draw, float2 at, float em, int i, WheelMount mount, RoverSnapshot? snap)
    {
        var size = new float2(5.98f, 2.58f) * em;
        draw.AddRectFilled(at, at + size, ButtonFill, .2f * em);
        ref readonly WheelReport wheel = ref (snap == null ? ref _emptyWheel : ref snap.Wheels[i]);
        bool slip = wheel.TouchingSoil && MathF.Abs(wheel.Slip) > .35f;
        ImColor8 color = slip ? Lit : Forward;
        var label = at + new float2(.99f, .21f) * em;
        Text(draw, label, .61f * em, slip ? Lit : Muted, $"W{i + 1}  {Contact(in wheel, snap != null)}");
        if (snap != null && mount.Motor is { } motor)
        {
            Bar(draw, at + new float2(.31f, .31f) * em, new float2(.34f, 1.91f) * em,
                wheel.MotorTorque, motor.StallTorque, color, wheel.MotorTorqueLimit);
            Text(draw, label + new float2(0, .57f * em), .95f * em, Ink, $"{MathF.Abs(wheel.MotorTorque):0}");
        }
        else Text(draw, label + new float2(0, .57f * em), .95f * em, Dim, "—"u8);

        if (snap == null) return;
        float tread = MathF.Abs(snap.SpinRate[i]) * mount.Wheel.Radius;
        Text(draw, label + new float2(0, 1.55f * em), .59f * em, Muted, $"{tread:0.0} m/s   {wheel.Load:0} N");
    }

    private static readonly WheelReport _emptyWheel;
    private static string Contact(in WheelReport wheel, bool available) => !available ? "" :
        wheel.TouchingRock ? wheel.TouchingSoil ? "MIXED" : "ROCK" : wheel.TouchingSoil ? "SOIL" : "AIR";

    internal static void DrawForceSummary(ImDrawListPtr draw, float2 at, float em)
    {
        draw.AddLine(at - new float2(.225f * em, 0), at + new float2(-.225f, 4.7f) * em, Track);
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
            Bar(draw, p - new float2(barSize.X * .5f, 0), barSize, value, scale, color);
            if (Forces.Available)
                Center(draw, p + new float2(0, barHeight + .14f) * em, .82f * em, Ink,
                    $"{(MathF.Abs(value) < .5f ? 0 : value):0}");
            else Center(draw, p + new float2(0, barHeight + .14f) * em, .82f * em, Dim, "—"u8);
            Center(draw, p + new float2(0, barHeight + 1.09f) * em, .6f * em, Muted, i == 0 ? "PUSH"u8 : "GRAVITY"u8);
        }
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
