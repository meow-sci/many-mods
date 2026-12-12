using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Ui;

namespace MeowSci.HotPursuitLib;

public sealed partial class HotPursuitSubmod
{
    private static readonly string[] Angles = { "Pitch", "Yaw", "Roll" };

    /// <summary>One camera's fold; true when it should be removed.</summary>
    private static bool RenderCamera(HotPursuitCamera entry)
    {
        ImGui.PushID(entry.Id);
        bool remove = ConsoleUi.Fold($"Camera {entry.Id}", "pursuit-camera", defaultOpen: true, note: entry.TargetDescription)
            && RenderCameraControls(entry);
        ImGui.PopID();
        return remove;
    }

    private static bool RenderCameraControls(HotPursuitCamera entry)
    {
        if (entry.Viewport != null)
        {
            if (ConsoleUi.CheckboxRow("Show its window", "pursuit-visible", ref entry.Visible))
                entry.Viewport.SetVisible(entry.Visible && entry.IsResolved);
        }
        if (entry.Viewport == null || !entry.IsResolved) ConsoleUi.Hint(entry.Status);

        var translation = float3.Pack(in entry.Translation);
        if (ConsoleUi.Drag3Row("Position", "pursuit-position", ref translation, 0f, 0f, 0.001f, 3, " m", "From where you clicked, along the part's own axes."))
            entry.Translation = double3.Unpack(in translation);
        var rotation = float3.Pack(in entry.RotationDeg);
        if (ConsoleUi.Drag3Row("Rotation", "pursuit-rotation", ref rotation, -180f, 180f, 0.25f, 1, "", "Degrees from looking straight out.", Angles))
            entry.RotationDeg = double3.Unpack(in rotation);
        ConsoleUi.DragRow("Field of view", "pursuit-fov", ref entry.FieldOfView, 15f, 120f, 0.5f, 1, " deg");

        ConsoleUi.Gap();
        ConsoleUi.DragIntRow("Picture width", "pursuit-width", ref entry.Width, 64, 2048, 1f, " px");
        ConsoleUi.DragIntRow("Picture height", "pursuit-height", ref entry.Height, 64, 2048, 1f, " px");
        ConsoleUi.Gap();
        float width = ConsoleUi.ButtonColumn(2);
        if (entry.Viewport == null)
        {
            if (ConsoleUi.Button("REOPEN WINDOW", width, id: "pursuit-reopen")) Instance?.TryOpenViewport(entry);
        }
        else if (ConsoleUi.Button("APPLY SIZE", width, id: "pursuit-resize")) ApplyResize(entry);
        ConsoleUi.SameLine();
        return ConsoleUi.Button("REMOVE", width, ConsoleButton.Danger, "pursuit-remove");
    }

    private static void ApplyResize(HotPursuitCamera entry)
    {
        if (entry.Viewport == null)
            return;
        entry.Viewport.SetResizeAllowed(true);
        entry.ResizePending = entry.Viewport.RequestResize(FitToGame(entry));
        entry.Viewport.SetResizeAllowed(false);
        if (!entry.ResizePending)
            Console.WriteLine($"hot-pursuit: resize request rejected for camera #{entry.Id}");
    }

    private static int ClampDimension(int value) => value < 64 ? 64 : value > 2048 ? 2048 : value;
}
