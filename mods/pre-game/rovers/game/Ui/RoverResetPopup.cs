using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace MeowSci.PreGame.Rovers;

internal static class RoverResetPopup
{
    internal readonly record struct Request(Vehicle Vehicle, int Forward, int Right, float Height);

    internal const float DefaultHeight = 0.5f;
    internal const float MinHeight = 0.1f;
    internal const float MaxHeight = 10f;

    private static readonly string[] Labels =
    [
        "Front left", "Front", "Front right",
        "Left", "Same spot", "Right",
        "Rear left", "Rear", "Rear right",
    ];
    private static Vehicle? _vehicle;
    private static float _height;

    internal static Request? Pending;
    internal static bool Visible;
    internal static readonly float2[] Buttons = new float2[9];
    internal static float2 HeightSlider;
    internal static float Height => _height;

    internal static void Open(Vehicle vehicle)
    {
        _vehicle = vehicle;
        _height = DefaultHeight;
        ImGui.OpenPopup("Reset rover"u8);
    }

    internal static void Draw(RoverInstance rover, ImGuiViewportPtr viewport, float2 resetCentre)
    {
        float em = ImGui.GetFontSize();
        var style = ImGui.GetStyle();
        float spacing = style.ItemSpacing.X;
        var box = new float2(6.5f * em, 2f * em);
        if (ImGui.IsPopupOpen("Reset rover"u8))
        {
            float2 anchor = resetCentre + viewport.Pos;
            float halfWidth = 1.5f * box.X + spacing + style.WindowPadding.X;
            float margin = MathF.Min(halfWidth, viewport.WorkSize.X * 0.5f);
            anchor.X = Math.Clamp(anchor.X, viewport.WorkPos.X + margin, viewport.WorkPos.X + viewport.WorkSize.X - margin);
            bool above = anchor.Y - viewport.WorkPos.Y > 11 * em;
            anchor.Y += above ? -em : em;
            ImGui.SetNextWindowPos(anchor, ImGuiCond.Appearing, new float2(0.5f, above ? 1f : 0f));
        }
        if (!ImGui.BeginPopup("Reset rover"u8)) return;
        try
        {
            if (!ReferenceEquals(_vehicle, rover.Vehicle) || !rover.Recovery.CanReset(rover))
            {
                ImGui.CloseCurrentPopup();
                return;
            }

            Visible = true;
            ImGui.Text("Drop height"u8);
            ImGui.SetNextItemWidth(3 * box.X + 2 * spacing);
            ImGui.SliderFloat("##rover-reset-height"u8, ref _height, MinHeight, MaxHeight, "%.1f m"u8, ImGuiSliderFlags.AlwaysClamp);
            HeightSlider = ItemCentre(viewport.Pos);
            ImGui.Spacing();

            for (int i = 0; i < Labels.Length; i++)
            {
                if (i % 3 != 0) ImGui.SameLine();
                bool clicked = ImGui.Button(Labels[i], box);
                Buttons[i] = ItemCentre(viewport.Pos);
                if (!clicked) continue;
                Pending = new Request(rover.Vehicle, 1 - i / 3, i % 3 - 1, _height);
                ImGui.CloseCurrentPopup();
                break;
            }
        }
        finally { ImGui.EndPopup(); }
    }

    private static float2 ItemCentre(float2 origin) => (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f - origin;
}
