using KSA;
using MeowSci.DancePartyLib;
using MeowSci.ModData;
using MeowSci.KsaAbstractions;

namespace MeowSci.DanceParty;

internal sealed class Party
{
    private readonly string _path;
    private long? _saveAt;
    private readonly bool _readOnly;
    private KittenEva? _owner;
    private bool _paired;
    public SharedFileLibrary Library { get; }
    public PartySettings Data { get; }
    public string[] Files { get; private set; } = [];
    public AudioTrack? Track { get; private set; }
    public string? Error { get; set; }
    public bool Preview => Track != null && _owner == null;

    public Party(ModDataDirectory root)
    {
        _path = root.FilePath("settings.json");
        Library = root.Library("audio", "Dance Party", [".wav", ".mp3", ".ogg", ".flac"]);
        Scan();
        try { Data = PartySettings.Load(_path); }
        catch (Exception ex)
        {
            Data = new();
            Error = "Could not read settings. " + ex.Message;
            try { File.Move(_path, _path + $".bad-{DateTime.UtcNow.Ticks}"); }
            catch (Exception backup)
            {
                _readOnly = true;
                Error = "Settings are read-only. " + backup.Message;
            }
        }
    }

    public void Scan()
    {
        try
        {
            Library.EnsureDir();
            Files = Library.Scan();
            Error = null;
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public void Changed()
    {
        if (!_readOnly) _saveAt = Environment.TickCount64 + 300;
        else Error = "Settings are read-only.";
    }

    public void Flush()
    {
        if (_saveAt == null || _readOnly) return;
        _saveAt = null;
        try { Library.EnsureDir(); Data.Save(_path); }
        catch (Exception ex) { Error = "Save failed. " + ex.Message; }
    }

    public void EndDance()
    {
        if (_paired) StopAudio();
    }

    public void Play(string file, AudioOptions options, KittenEva? kitten, bool paired = false)
    {
        if (!Library.Supports(file)) throw new IOException("Select an audio file first.");
        var next = new AudioTrack(Library.FullPath(file), options);
        StopAudio();
        Track = next;
        _owner = kitten;
        _paired = paired;
        Error = null;
    }

    public void StopAudio()
    {
        Track?.Dispose();
        Track = null;
        _owner = null;
        _paired = false;
    }

    public void Update(KittenEva? controlled)
    {
        if (_saveAt <= Environment.TickCount64) Flush();
        if (Track == null) return;
        try
        {
            if ((_owner != null && _owner != controlled) || !Track.Update()) StopAudio();
        }
        catch (Exception e)
        {
            Error = e.Message;
            Console.WriteLine($"dance-party: {Track?.FileName}: {Error}");
            StopAudio();
        }
    }
}
