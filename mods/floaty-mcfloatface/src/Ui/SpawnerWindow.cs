using System;
using System.Collections.Generic;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.FloatyMcFloatface.Core;
using MeowSci.FloatyMcFloatface.Game;
using MeowSci.KsaAbstractions;

namespace MeowSci.FloatyMcFloatface.Ui;

/// <summary>
/// The Floaty McFloatface window, in the game's console style: pick a vessel carrying a Floaty pod and a zero-g
/// indicator, release it into the cabin or clear what floats there, puff the vessel's RCS so they drift, set the cabin
/// light, put the free camera in the cabin or unlock the IVA camera, open the cabin view window
/// (<see cref="CabinViewWindow"/>), swap the flown vessel's stock Mk1 pod for a Floaty one and back, and choose which
/// cabins are drawn from outside.
/// Game thread only.
/// </summary>
internal sealed class SpawnerWindow
{
    /// <summary>The window's tag in its title strip, beside the title, as the game's own windows carry one.</summary>
    private const string Signature = "MSC-FLT";

    private static readonly string[] ActionLabels = ["RELEASE", "CLEAR ALL"];
    private static readonly string[] ActionKeys = ["Spawn", "Clear"];

    private readonly FloatyRuntime _runtime;
    private readonly List<Vehicle> _pods = new();
    private readonly List<Vehicle> _sardines = new();
    private Vehicle? _target;
    private string? _placeError;

    public SpawnerWindow(FloatyRuntime runtime) => _runtime = runtime;

    public bool Visible { get; set; }

    /// <summary>The window's top-left corner as last drawn, or null before it was (the cabin view opens beside it).</summary>
    public float2? LastPos { get; private set; }

    public void Toggle() => Visible = !Visible;

    /// <summary>The indicator the Release button lets go.</summary>
    public Indicator Indicator { get; set; } = CabinLayout.Indicators[0];

    /// <summary>
    /// Centre of each button as last drawn ("Spawn", "Clear"), in pixels from the game window's top-left corner
    /// (what the harness's <c>ui.pointer</c> takes).
    /// </summary>
    public static Dictionary<string, float2> UiPoints { get; } = new();

    /// <summary>The vessel the buttons act on: the chosen one while it still carries a pod, else the controlled
    /// vessel when it does, else the first pod in flight.</summary>
    public Vehicle? Target(List<Vehicle> pods)
    {
        if (_target is { IsDisposed: false } chosen && pods.Contains(chosen))
            return chosen;
        if (Program.ControlledVehicle is { } controlled && pods.Contains(controlled))
            return controlled;
        return pods.Count > 0 ? pods[0] : null;
    }

    public void Draw()
    {
        if (!Visible)
            return;
        Pods.Collect(_pods, _sardines);
        var target = Target(_pods);

        var viewport = ImGui.GetMainViewport();
        var workSize = viewport.WorkSize;
        var em = ImGui.GetFontSize();
        // Right of centre, clear of the flight HUD's gauges on the right edge.
        ImGui.SetNextWindowPos(viewport.WorkPos + new float2(workSize.X * 0.80f, workSize.Y * 0.18f),
            ImGuiCond.FirstUseEver, new float2(1f, 0f));
        var open = Visible;
        var initial = new float2(MathF.Min(26f * em, workSize.X), MathF.Min(56f * em, workSize.Y));
        if (!ConsoleStyle.BeginWindow("floaty-mcfloatface", "FLOATY MCFLOATFACE", Signature, ref open, initial,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
            return; // it has already ended the window
        try
        {
            LastPos = ImGui.GetWindowPos();
            ConsoleStyle.BeginBody("floaty-body");
            ConsoleStyle.PushWidgetStyle();
            try
            {
                DrawSwap();
                Gap();
                DrawIndicators(target);
                Gap();
                DrawPuff(target);
                Gap();
                DrawLight();
                Gap();
                DrawCamera(target);
                Gap();
                DrawCabinView(target);
                Gap();
                DrawView();
            }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }
            ConsoleStyle.BeginFooter();
            var spawner = _runtime.Spawner;
            if (spawner.Status.Length > 0 && (spawner.Pending > 0 || Fresh(spawner.StatusTicks)))
            {
                if (spawner.StatusIsError) ConsoleStyle.FooterWarning(spawner.Status);
                else ConsoleStyle.FooterStatus(spawner.Status, pending: spawner.Pending > 0);
            }
            ConsoleStyle.EndFooter();
        }
        finally
        {
            ConsoleStyle.EndWindow();
        }
        if (!open)
            Visible = false;
    }

    private void DrawIndicators(Vehicle? target)
    {
        ConsoleWidgets.RegionHeader("Zero-G Indicators");

        ConsoleWidgets.BeginRow("Vessel");
        if (ConsoleWidgets.BeginComboControl("floaty_target", target?.Id ?? "No Floaty pod in flight", pending: false))
        {
            for (var i = 0; i < _pods.Count; i++)
            {
                ImGui.PushID(i);
                if (ImGui.Selectable(_pods[i].Id, ReferenceEquals(_pods[i], target)))
                    _target = _pods[i];
                ImGui.PopID();
            }
            ConsoleWidgets.EndComboControl();
        }
        ConsoleWidgets.EndRow();

        ConsoleWidgets.BeginRow("Indicator");
        if (ConsoleWidgets.BeginComboControl("floaty_indicator", Indicator.Name, pending: false))
        {
            foreach (var indicator in CabinLayout.Indicators)
            {
                if (ImGui.Selectable(indicator.Name, ReferenceEquals(indicator, Indicator)))
                    Indicator = indicator;
            }
            ConsoleWidgets.EndComboControl();
        }
        ConsoleWidgets.EndRow();

        // Linear 0.1 to 3; the plushies' and yarn's default size is already 1.3 times their modelled one.
        ConsoleWidgets.BeginRow("Size");
        var spawner = _runtime.Spawner;
        var sizeSlider = (float)spawner.Size;
        Span<char> sizeText = stackalloc char[16];
        ReadOnlySpan<char> sizeValue = sizeSlider.TryFormat(sizeText, out var sizeLength, "0.00'x'") ? sizeText[..sizeLength] : "?";
        if (ConsoleWidgets.SliderFloat("floaty_size", ref sizeSlider, (float)CabinLayout.MinIndicatorSize,
                (float)CabinLayout.MaxIndicatorSize, sizeValue, "0.00x", pending: false))
            spawner.Size = sizeSlider;
        ConsoleWidgets.EndRow();
        ConsoleWidgets.ItemTooltip("How big the next one is, times its usual size. Right-click to reset to 1.00x.");
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            spawner.Size = 1.0;

        ConsoleWidgets.BeginRow("Floating");
        var count = 0;
        if (target != null)
        {
            foreach (var sardine in _sardines)
            {
                if (ReferenceEquals(Pods.NearestPod(sardine, _pods, IndicatorSpawner.PodReach), target))
                    count++;
            }
        }
        Span<char> text = stackalloc char[32];
        ConsoleWidgets.ValueText(count.TryFormat(text, out var length) ? text[..length] : "?");
        ConsoleWidgets.EndRow();

        Gap();
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var width = (ConsoleStyle.ContentAvailWidth() - spacing) / 2f;
        var size = new float2(MathF.Max(1f, width), ConsoleWidgets.ButtonHeight);
        if (target == null) ImGui.BeginDisabled();
        if (Button(0, size, primary: true) && target != null)
            _runtime.Spawner.RequestSpawn(target, Indicator);
        ImGui.SameLine(0f, spacing);
        if (Button(1, size, primary: false) && target != null)
            _runtime.Spawner.RequestClear(target);
        if (target == null) ImGui.EndDisabled();
    }

    private void DrawPuff(Vehicle? target)
    {
        ConsoleWidgets.RegionHeader("RCS Puff");
        var hasRcs = target != null && RcsPuffer.HasRcs(target);
        var enabled = hasRcs && RcsPuffer.IsAvailable;
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var width = (ConsoleStyle.ContentAvailWidth() - 2f * spacing) / 3f;
        var size = new float2(MathF.Max(1f, width), ConsoleWidgets.ButtonHeight);
        if (!enabled) ImGui.BeginDisabled();
        for (var i = 0; i < Puff.ButtonOrder.Length; i++)
        {
            var direction = Puff.ButtonOrder[i];
            if (i % 3 != 0)
                ImGui.SameLine(0f, spacing);
            var key = "Puff" + direction;
            ConsoleWidgets.Button(Puff.Label(direction), key, size);
            // Fires while held, not on release: every frame the button is down keeps the puff going.
            if (ImGui.IsItemActive() && enabled && target != null)
                _runtime.Puffer.Hold(target, direction);
            UiPoints[key] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f - ImGui.GetMainViewport().Pos;
            ConsoleWidgets.ItemTooltip("Hold to push the vessel this way with its RCS, as the seated kittens face. Its RCS and thrust mode settings are put back after.");
        }
        if (!enabled) ImGui.EndDisabled();
        if (target != null && !hasRcs)
            ConsoleWidgets.ValueText("This vessel has no RCS thrusters.");
        else if (target != null && !RcsPuffer.IsAvailable)
            ConsoleWidgets.ValueText("RCS puffs are unavailable (see the log).");
    }

    private void DrawLight()
    {
        var lights = _runtime.Lights;
        ConsoleWidgets.RegionHeader("Cabin Light");

        ConsoleWidgets.BeginRow("Light");
        var on = lights.On;
        if (ConsoleWidgets.Checkbox("floaty_light_on", ref on, pending: false))
            lights.On = on;
        ConsoleWidgets.EndRow();
        ConsoleWidgets.ItemTooltip("Switch the light in every Floaty cabin on or off.");

        // The slider moves the square root of the intensity, so the dim end gets room.
        ConsoleWidgets.BeginRow("Brightness");
        var position = MathF.Sqrt(lights.Intensity / CabinLights.MaxIntensity);
        Span<char> text = stackalloc char[16];
        ReadOnlySpan<char> value = lights.Intensity.TryFormat(text, out var length, "0.00") ? text[..length] : "?";
        if (ConsoleWidgets.SliderFloat("floaty_light_brightness", ref position, 0f, 1f, value, "0.00", pending: false))
            lights.Intensity = position * position * CabinLights.MaxIntensity;
        ConsoleWidgets.EndRow();
        ConsoleWidgets.ItemTooltip("The light's intensity: the stock light is 0.05, this mod starts at 0.30.");

        ConsoleWidgets.BeginRow("Colour");
        var color = lights.Color;
        if (ConsoleWidgets.ColorEdit3("floaty_light_color", ref color, pending: false))
            lights.Color = color;
        ConsoleWidgets.EndRow();
        ConsoleWidgets.ItemTooltip("Click for a colour picker.");

        Gap();
        var size = new float2(MathF.Max(1f, ConsoleStyle.ContentAvailWidth()), ConsoleWidgets.ButtonHeight);
        if (ConsoleWidgets.Button("RESET LIGHT", "LightReset", size))
            lights.Reset();
    }

    private void DrawCamera(Vehicle? target)
    {
        ConsoleWidgets.RegionHeader("IVA Camera");
        var full = new float2(MathF.Max(1f, ConsoleStyle.ContentAvailWidth()), ConsoleWidgets.ButtonHeight);
        if (target == null) ImGui.BeginDisabled();
        if (ConsoleWidgets.PrimaryButton("PLACE CAMERA IN IVA", "PlaceCamera", full) && target != null)
            _placeError = CabinCamera.Place(target, out var placeError) ? null : placeError;
        UiPoints["PlaceCamera"] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f - ImGui.GetMainViewport().Pos;
        if (target == null) ImGui.EndDisabled();
        ConsoleWidgets.ItemTooltip("Switch to IVA in the chosen vessel's Floaty cabin, leave the seat and put the free camera by a window, looking across at the other kitten.");
        if (_placeError != null)
            ConsoleWidgets.ValueText(_placeError);
        Gap();

        var enabled = IvaCameraUnlock.Enabled;
        var canEnable = IvaCameraUnlock.CanEnable(out var reason);

        ConsoleWidgets.BeginRow("Free Camera");
        var unlock = enabled;
        if (!enabled && !canEnable) ImGui.BeginDisabled();
        if (ConsoleWidgets.Checkbox("floaty_freecam", ref unlock, pending: false))
        {
            if (unlock) IvaCameraUnlock.Enable();
            else IvaCameraUnlock.Disable();
        }
        if (!enabled && !canEnable) ImGui.EndDisabled();
        ConsoleWidgets.EndRow();
        ConsoleWidgets.ItemTooltip(enabled || canEnable
            ? "Leave the seat and fly the IVA camera around the cabin: W A S D, R and F (or Space and Ctrl) to move, right mouse to look, scroll for speed."
            : reason);

        // The slider moves the logarithm of the speed: 0.01 to 100 m/s.
        ConsoleWidgets.BeginRow("Speed");
        var range = MathF.Log((float)(IvaCameraUnlock.MaxSpeed / IvaCameraUnlock.MinSpeed));
        var position = MathF.Log((float)(IvaCameraUnlock.Speed / IvaCameraUnlock.MinSpeed)) / range;
        Span<char> text = stackalloc char[24];
        ReadOnlySpan<char> value = IvaCameraUnlock.Speed.TryFormat(text, out var length, "0.00' m/s'") ? text[..length] : "?";
        if (ConsoleWidgets.SliderFloat("floaty_freecam_speed", ref position, 0f, 1f, value, "100.00 m/s", pending: false))
            IvaCameraUnlock.Speed = IvaCameraUnlock.MinSpeed * Math.Exp(position * range);
        ConsoleWidgets.EndRow();
        ConsoleWidgets.ItemTooltip("How fast the free camera flies.");

        if (!enabled && IvaCameraUnlock.LastError is { } error)
            ConsoleWidgets.ValueText(error);

        Gap();
        var size = new float2(MathF.Max(1f, ConsoleStyle.ContentAvailWidth()), ConsoleWidgets.ButtonHeight);
        if (!enabled) ImGui.BeginDisabled();
        if (ConsoleWidgets.Button("RETURN TO SEAT", "ReturnToSeat", size))
            IvaCameraUnlock.Disable();
        if (!enabled) ImGui.EndDisabled();
    }

    private void DrawCabinView(Vehicle? target)
    {
        ConsoleWidgets.RegionHeader("Cabin View");
        var view = _runtime.CabinView;
        var enabled = CabinViewport.IsAvailable && (target != null || view.Shown);

        ConsoleWidgets.BeginRow("Cabin View");
        var shown = view.Shown;
        if (!enabled) ImGui.BeginDisabled();
        if (ConsoleWidgets.Checkbox("floaty_cabin_view", ref shown, pending: false))
        {
            if (shown && target != null) view.Show(target);
            else if (!shown) view.Hide();
        }
        UiPoints["CabinView"] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f - ImGui.GetMainViewport().Pos;
        if (!enabled) ImGui.EndDisabled();
        ConsoleWidgets.EndRow();
        ConsoleWidgets.ItemTooltip("Open a camera window looking round the chosen vessel's Floaty cabin, without leaving this view. Pick the vantage point under its picture; drag on the picture to look around.");

        if (view.Problem.Length > 0)
            ConsoleWidgets.ValueText(view.Problem);
        else if (!CabinViewport.IsAvailable)
            ConsoleWidgets.ValueText("The cabin view is unavailable (see the log).");
    }

    private void DrawSwap()
    {
        ConsoleWidgets.RegionHeader("Floaty Pod");
        var swapper = _runtime.Swapper;
        var vessel = Program.ControlledVehicle;
        var kind = PodSwapper.KindOf(vessel);

        ConsoleWidgets.BeginRow("Flying");
        ConsoleWidgets.ValueText(vessel == null ? "Nothing"
            : kind switch
            {
                PodSwapper.PodKind.Floaty => $"{vessel.Id}  (Floaty pod)",
                PodSwapper.PodKind.Stock => $"{vessel.Id}  (Mk1 pod)",
                _ => $"{vessel.Id}  (no Mk1 pod)",
            });
        ConsoleWidgets.EndRow();

        var can = PodSwapper.CanSwap(vessel, out var reason) && !swapper.Pending;
        var size = new float2(MathF.Max(1f, ConsoleStyle.ContentAvailWidth()), ConsoleWidgets.ButtonHeight);
        if (!can) ImGui.BeginDisabled();
        var pressed = kind == PodSwapper.PodKind.Floaty
            ? ConsoleWidgets.Button("SWAP BACK TO MK1 POD", "SwapPod", size)
            : ConsoleWidgets.PrimaryButton("MAKE IT A FLOATY POD", "SwapPod", size);
        UiPoints["SwapPod"] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f - ImGui.GetMainViewport().Pos;
        if (!can) ImGui.EndDisabled();
        if (pressed && can)
            swapper.Request(vessel);
        ConsoleWidgets.ItemTooltip(kind == PodSwapper.PodKind.Floaty
            ? "Rebuild the vessel you fly with the stock Mk1 Command Pod again. The kittens stay in their seats; anything floating in the cabin is cleared."
            : "Rebuild the vessel you fly with a Floaty pod in place of its Mk1 Command Pod. The kittens stay in their seats. Only while coasting.");
        if (swapper.Status.Length > 0 && vessel != null && swapper.StatusVehicle == vessel.Id
            && (swapper.Pending || Fresh(swapper.StatusTicks)))
            ConsoleWidgets.ValueText(swapper.Status);
        else if (!can && reason.Length > 0 && vessel != null)
            ConsoleWidgets.ValueText(reason);
    }

    /// <summary>How long a message stays in the footer or under the swap button.</summary>
    private const long MessageMilliseconds = 2000;

    private static bool Fresh(long ticks) => Environment.TickCount64 - ticks < MessageMilliseconds;

    private void DrawView()
    {
        ConsoleWidgets.RegionHeader("View");

        ConsoleWidgets.BeginRow("Floaty Cabins");
        var floaty = _runtime.ShowFloatyInteriors;
        if (ConsoleWidgets.Checkbox("floaty_cabins", ref floaty, pending: false))
            _runtime.ShowFloatyInteriors = floaty;
        ConsoleWidgets.EndRow();
        ConsoleWidgets.ItemTooltip("Draw the cabin of every Floaty pod from outside, through its windows.");

        ConsoleWidgets.BeginRow("Every Cabin");
        var every = _runtime.ShowEveryInterior;
        if (ConsoleWidgets.Checkbox("floaty_every", ref every, pending: false))
            _runtime.ShowEveryInterior = every;
        ConsoleWidgets.EndRow();
        ConsoleWidgets.ItemTooltip("Draw every vessel's cabin from outside, stock pods included.");

        ConsoleWidgets.BeginRow("Keep Awake");
        var awake = _runtime.Spawner.KeepAwake;
        if (ConsoleWidgets.Checkbox("floaty_awake", ref awake, pending: false))
            _runtime.Spawner.KeepAwake = awake;
        ConsoleWidgets.EndRow();
        ConsoleWidgets.ItemTooltip("Keep everything floating, and its pod, off rails at normal speed, so it keeps bouncing off the cabin instead of coasting through it.");
    }

    private static bool Button(int index, float2 size, bool primary)
    {
        var pressed = primary
            ? ConsoleWidgets.PrimaryButton(ActionLabels[index], ActionKeys[index], size)
            : ConsoleWidgets.DangerButton(ActionLabels[index], ActionKeys[index], size);
        UiPoints[ActionKeys[index]] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f - ImGui.GetMainViewport().Pos;
        return pressed;
    }

    private static void Gap() => ImGui.Dummy(new float2(0f, ConsoleStyle.ContentPaddingPx));
}
