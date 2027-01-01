using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.DancePartyLib;
using MeowSci.RadialMenu;

namespace MeowSci.DanceParty;

internal sealed class Wheel
{
    private static readonly Dictionary<string, string> DefaultAudio = Routine.BuiltIns
        .Where(r => r.AudioFile.Length > 0).ToDictionary(r => r.Name, r => r.AudioFile);
    private readonly PartySettings _data;
    public KittenEva Owner { get; }
    public RadialMenu<Assignment> Menu { get; }

    public Wheel(KittenEva owner, Party party)
    {
        Owner = owner;
        _data = party.Data;
        Menu = new("dance-party", Page("Dance Party", _data.Root))
        {
            HubLabel = "Settings",
            Submenu = b => b.Kind == ActionKind.Folder ? Page(b.Title(_data), b.Children()) : null
        };
        Menu.AnchorAtPointer();
    }

    // Rings retain hidden assignments when resized. Only present the visible slots.
    private static RadialPage<Assignment> Page(string title, Ring ring) =>
        new(title, ring.Buttons.GetRange(0, ring.Count));

    public RadialButton Describe(Assignment button, bool hovered)
    {
        if (button.Kind == ActionKind.Empty) return new("", EmptyHint: "+ Add");
        var (name, second) = button.WheelLabel(_data);
        bool paired = button.Kind == ActionKind.Dance && button.WithAudio;
        string? tooltip = null;
        if (hovered && paired)
            tooltip = $"{button.Title(_data)}  +  {_data.Label(button.File)}";
        else if (hovered && button.Kind == ActionKind.Audio)
            tooltip = $"{button.Title(_data)}  /  {button.Audio.Volume:0}%  /  {button.Audio.Speed:0}%";

        RadialIcon icon = button.Kind switch
        {
            ActionKind.Folder => FolderIcon,
            ActionKind.Dance => DanceIcon,
            _ => AudioIcon
        };
        // Keep stock captions compact. The hover hint still identifies the track.
        string subtitle = paired && second.Length == 0 && button.File != DefaultAudio.GetValueOrDefault(button.Dance)
            ? "+ " + (button.File.Length == 0 ? "Pick audio" : _data.Label(button.File)) : "";
        return new(name, icon, second, subtitle, tooltip, AutoWrap: string.IsNullOrWhiteSpace(button.LabelLine1));
    }

    private static void FolderIcon(ImDrawListPtr draw, float2 icon, float s, ImColor8 color)
    {
        draw.AddRectFilled(icon - new float2(11,7)*s, icon + new float2(11,8)*s, color, 2*s);
        draw.AddRectFilled(icon - new float2(11,10)*s, icon - new float2(1,5)*s, color, 2*s);
    }

    private static void DanceIcon(ImDrawListPtr draw, float2 icon, float s, ImColor8 color)
    {
        draw.AddCircleFilled(icon - new float2(0,8*s), 3*s, color);
        draw.AddLine(icon - new float2(0,4*s), icon + new float2(0,3*s), color, 2*s);
        for (int j = -1; j <= 1; j += 2)
        {
            draw.AddLine(icon - new float2(0,2*s), icon + new float2(10*j,4*j-2)*s, color, 2*s);
            draw.AddLine(icon + new float2(0,3*s), icon + new float2(6*j,10)*s, color, 2*s);
        }
    }

    private static void AudioIcon(ImDrawListPtr draw, float2 icon, float s, ImColor8 color)
    {
        for (int j = -2; j <= 2; j++)
        {
            float h = j switch { -1 => 9, 1 => 7, 0 => 5, _ => 3 };
            var p = icon + new float2(6*j,0)*s;
            draw.AddLine(p - new float2(0,h*s), p + new float2(0,h*s), color, 3*s);
        }
    }
}
