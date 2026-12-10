using System;
using System.Collections.Generic;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.FloatyMcFloatface.Game;

namespace MeowSci.FloatyMcFloatface.Ui;

/// <summary>
/// The Floaty McFloatface window, in the game's console style: pick a vessel carrying a Floaty pod, release
/// sardine tins into its cabin or clear them, and choose which cabins are drawn from outside. Game thread only.
/// </summary>
internal sealed class SpawnerWindow
{
    /// <summary>The window's tag in its title strip, beside the title, as the game's own windows carry one.</summary>
    private const string Signature = "MSC-FLT";

    private static readonly string[] ActionLabels = ["RELEASE SARDINES", "CLEAR SARDINES"];
    private static readonly string[] ActionKeys = ["Spawn", "Clear"];

    private readonly FloatyRuntime _runtime;
    private readonly List<Vehicle> _pods = new();
    private readonly List<Vehicle> _sardines = new();
    private Vehicle? _target;

    public SpawnerWindow(FloatyRuntime runtime) => _runtime = runtime;

    public bool Visible { get; set; }

    public void Toggle() => Visible = !Visible;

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
        var initial = new float2(MathF.Min(26f * em, workSize.X), MathF.Min(22f * em, workSize.Y));
        if (!ConsoleStyle.BeginWindow("floaty-mcfloatface", "FLOATY MCFLOATFACE", Signature, ref open, initial))
            return; // it has already ended the window
        try
        {
            ConsoleStyle.BeginBody("floaty-body");
            ConsoleStyle.PushWidgetStyle();
            try
            {
                DrawSardines(target);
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
            if (spawner.Status.Length > 0)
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

    private void DrawSardines(Vehicle? target)
    {
        ConsoleWidgets.RegionHeader("Dean's Sardines");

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

        ConsoleWidgets.BeginRow("Loose Tins");
        var count = 0;
        if (target != null)
        {
            foreach (var sardine in _sardines)
            {
                if (ReferenceEquals(Pods.NearestPod(sardine, _pods, SardineSpawner.PodReach), target))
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
            _runtime.Spawner.RequestSpawn(target);
        ImGui.SameLine(0f, spacing);
        if (Button(1, size, primary: false) && target != null)
            _runtime.Spawner.RequestClear(target);
        if (target == null) ImGui.EndDisabled();
    }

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

        ConsoleWidgets.BeginRow("Keep Tins Awake");
        var awake = _runtime.Spawner.KeepAwake;
        if (ConsoleWidgets.Checkbox("floaty_awake", ref awake, pending: false))
            _runtime.Spawner.KeepAwake = awake;
        ConsoleWidgets.EndRow();
        ConsoleWidgets.ItemTooltip("Keep loose tins and their pod off rails at normal speed, so the tins keep bouncing off the cabin instead of coasting through it.");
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
