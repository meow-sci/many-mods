using System.Text.Json;
using System.Text.Json.Serialization;

namespace MeowSci.DancePartyLib;

public enum ActionKind { Empty, Dance, Audio, Folder }
public enum RepeatMode { Once, Repeat, Loop }

public sealed class AudioOptions
{
    public float Volume = 100;
    public float Speed = 100;
    public RepeatMode Repeat;
    public int Times = 1;
    public float InitialDelay;
    public float Delay;

    public AudioOptions Snapshot() => (AudioOptions)MemberwiseClone();

    public void Normalize()
    {
        Volume = Math.Clamp(Volume, 0, 200);
        Speed = Math.Clamp(Speed, 0, 200);
        Times = Math.Clamp(Times, 0, 10);
        InitialDelay = Math.Clamp(InitialDelay, 0, 5);
        Delay = Math.Clamp(Delay, 0, 5);
        if (!Enum.IsDefined(Repeat)) Repeat = RepeatMode.Once;
    }

    public bool RepeatAfter(int plays) => Repeat == RepeatMode.Loop ||
        (Repeat == RepeatMode.Repeat && plays <= Times);
}

public sealed class Assignment
{
    public ActionKind Kind;
    public string Dance = Routine.WindmillFloss;
    public bool Loop = true;
    public const int MaxPlays = 10;
    private int? _playCount;
    public int PlayCount
    {
        get => _playCount ?? (Dance == Routine.Moonwalk ? 4 : 1);
        set => _playCount = Math.Clamp(value, 1, MaxPlays);
    }

    public string File = "";
    public string FolderName = "New folder";
    public string LabelLine1 = "";
    public string LabelLine2 = "";
    public bool WithAudio;
    public AudioOptions Audio = new();
    public Ring? Folder;

    public (string First, string Second) WheelLabel(PartySettings settings)
    {
        if (!string.IsNullOrWhiteSpace(LabelLine1) || !string.IsNullOrWhiteSpace(LabelLine2))
            return (string.IsNullOrWhiteSpace(LabelLine1) ? Title(settings) : LabelLine1.Trim(), LabelLine2.Trim());

        return Kind == ActionKind.Dance ? Dance switch
        {
            Routine.WindmillFloss => ("Windmill", "Floss"),
            Routine.YouCantCMe => ("You can’t", "C me"),
            Routine.RunningMan => ("Running", "Man"),
            Routine.RogerRabbit => ("Roger", "Rabbit"),
            _ => (Dance, "")
        } : (Title(settings), "");
    }

    public void SelectDance(string name)
    {
        if (Dance == name) return;
        if (name == Routine.Moonwalk || Dance == Routine.Moonwalk)
            Loop = name != Routine.Moonwalk;
        Dance = name;
        _playCount = null;
    }

    public Ring Children() => Folder ??= new Ring(8);
    public string Title(PartySettings settings) => Kind switch
    {
        ActionKind.Dance => Dance,
        ActionKind.Audio => File.Length == 0 ? "Pick audio" : settings.Label(File),
        ActionKind.Folder => string.IsNullOrWhiteSpace(FolderName) ? "Folder" : FolderName.Trim(),
        _ => "Empty"
    };
}

public sealed class Ring
{
    public const int MaxButtons = 12;
    public int Count;
    // Keep hidden assignments when the player tries a smaller wheel.
    public List<Assignment> Buttons = new();

    public Ring() : this(6) { }
    public Ring(int count) => Resize(count);

    public void Resize(int count)
    {
        Count = Math.Clamp(count, 1, MaxButtons);
        while (Buttons.Count < Count) Buttons.Add(new Assignment());
    }

    internal void Normalize()
    {
        if (Buttons == null || Buttons.Count > MaxButtons) throw new InvalidDataException("Invalid wheel.");
        Resize(Count);
        foreach (var b in Buttons)
        {
            if (b == null || !Enum.IsDefined(b.Kind) || b.File == null || b.FolderName == null ||
                b.LabelLine1 == null || b.LabelLine2 == null || b.Dance == null || b.Audio == null) throw new InvalidDataException("Invalid button.");
            b.Audio.Normalize();
            b.Folder?.Normalize();
        }
    }
}

public sealed class PartySettings
{
    public const int MaxDepth = 10;
    public Ring Root = new(Routine.BuiltIns.Length + 1);
    public Dictionary<string, string> Labels = new();

    public PartySettings()
    {
        // Music stays in slot two. Populate every other slot in the built-in dance order.
        Root.Buttons[1] = new() { Kind = ActionKind.Folder, FolderName = "Music", Folder = new Ring(8) };
        for (int i = 0; i < Routine.BuiltIns.Length; i++)
        {
            var routine = Routine.BuiltIns[i];
            var button = Root.Buttons[i == 0 ? 0 : i + 1];
            button.Kind = ActionKind.Dance;
            button.SelectDance(routine.Name);
            if (routine.AudioFile.Length == 0) continue;
            button.WithAudio = true;
            button.File = routine.AudioFile;
            button.Audio.Repeat = RepeatMode.Loop;
            button.Audio.Delay = routine.RepeatDelay;
        }
    }

    public string Label(string file) => Labels.TryGetValue(file, out var label) &&
        !string.IsNullOrWhiteSpace(label) ? label : Path.GetFileName(file);

    public void SetLabel(string file, string label)
    {
        if (string.IsNullOrWhiteSpace(label)) Labels.Remove(file);
        else Labels[file] = label.Trim();
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        IncludeFields = true, WriteIndented = true, MaxDepth = 64,
        Converters = { new JsonStringEnumConverter() }
    };

    public static PartySettings Load(string path)
    {
        if (!File.Exists(path)) return new();
        var data = JsonSerializer.Deserialize<PartySettings>(File.ReadAllText(path), Json);
        if (data?.Root == null || data.Labels == null) throw new InvalidDataException("Invalid settings.");
        data.Root.Normalize();
        return data;
    }

    public void Save(string path)
    {
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(this, Json));
        File.Move(path + ".tmp", path, overwrite: true);
    }
}
