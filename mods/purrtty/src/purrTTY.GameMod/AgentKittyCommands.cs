using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using purrTTY.GameMod.InWorld;
using PurrTTY.Terminal;

namespace purrTTY.GameMod;

// Test-only kitty graphics traffic for the harness (docs/game-tests.md): the bytes a program such as
// `kitten icat` writes, injected straight into a terminal's output stream, so a scenario can show,
// replace, delete and churn images in a window or an in-world panel without an image tool installed.

/// <summary>Kitty graphics commands for in-game tests, and the per-frame churn job they can start.</summary>
internal static class AgentKittyCommands
{
    private static ChurnJob? s_churn;

    [AgentCommand(
        "purrtty.kitty",
        Summary = "Writes kitty graphics commands into a terminal's output (as if a program printed them): 'show' transmits and places a generated test image, 'delete' deletes one image and frees its data, 'clear' deletes every image, 'churn' starts a job that changes images every frame for a number of frames ('update': the same id with new pixels; 'new': a new id each frame, deleting the previous one), and 'status' reports whether the job is still running. Responses are suppressed (q=2), so nothing reaches the shell.",
        Params =
        [
            "action:string! - 'show', 'delete', 'clear', 'churn' or 'status'",
            "name:string - an in-world terminal's name; otherwise a window",
            "window:number - the window's id (purrtty.state); default the focused window, else the newest",
            "id:number - image id; default 1",
            "width:number - image width in pixels; default 256",
            "height:number - image height in pixels; default 128",
            "cols:number - cells the image covers; default 32",
            "rows:number - default 8",
            "row:number - top row of the placement (1-based); default 2",
            "col:number - left column (1-based); default 4",
            "z:number - z-index (negative: under the text); default 0",
            "seed:number - varies the test pattern; default 0",
            "frames:number - churn length; default 300",
            "mode:string - churn: 'update' or 'new'; default 'update'",
        ])]
    internal static string Kitty(string parameters)
    {
        var action = AgentCommands.ReadStringParam(parameters, "action") ?? throw new ArgumentException("action is required");
        if (action == "status")
        {
            return new JsonObject { ["churning"] = s_churn != null, ["framesLeft"] = s_churn?.FramesLeft ?? 0 }.ToJsonString();
        }

        var target = ResolveTarget(parameters, out string label);
        var spec = new ImageSpec
        {
            Id = (int)(AgentCommands.ReadNumberParam(parameters, "id") ?? 1),
            Width = (int)(AgentCommands.ReadNumberParam(parameters, "width") ?? 256),
            Height = (int)(AgentCommands.ReadNumberParam(parameters, "height") ?? 128),
            Cols = (int)(AgentCommands.ReadNumberParam(parameters, "cols") ?? 32),
            Rows = (int)(AgentCommands.ReadNumberParam(parameters, "rows") ?? 8),
            Row = (int)(AgentCommands.ReadNumberParam(parameters, "row") ?? 2),
            Col = (int)(AgentCommands.ReadNumberParam(parameters, "col") ?? 4),
            Z = (int)(AgentCommands.ReadNumberParam(parameters, "z") ?? 0),
        };
        int seed = (int)(AgentCommands.ReadNumberParam(parameters, "seed") ?? 0);
        switch (action)
        {
            case "show":
                target().Write(Show(spec, seed));
                break;
            case "delete":
                target().Write(Encoding.ASCII.GetBytes($"\u001b_Ga=d,d=I,i={spec.Id},q=2\u001b\\"));
                break;
            case "clear":
                target().Write(Encoding.ASCII.GetBytes("\u001b_Ga=d,d=A,q=2\u001b\\"));
                break;
            case "churn":
                s_churn = new ChurnJob
                {
                    Target = target,
                    Spec = spec,
                    FramesLeft = Math.Max(1, (int)(AgentCommands.ReadNumberParam(parameters, "frames") ?? 300)),
                    NewIds = (AgentCommands.ReadStringParam(parameters, "mode") ?? "update") == "new",
                    Seed = seed,
                };
                break;
            default:
                throw new ArgumentException($"unknown action '{action}'");
        }

        return new JsonObject { ["target"] = label, ["action"] = action, ["id"] = spec.Id }.ToJsonString();
    }

    /// <summary>Advances the churn job one frame (called every game frame; nothing to do without a job).</summary>
    internal static void Tick()
    {
        var job = s_churn;
        if (job == null)
        {
            return;
        }

        try
        {
            var surface = job.Target();
            var spec = job.Spec;
            job.Seed++;
            if (job.NewIds)
            {
                int previous = spec.Id + job.Step;
                job.Step++;
                var next = spec with { Id = spec.Id + job.Step };
                surface.Write(Show(next, job.Seed));
                surface.Write(Encoding.ASCII.GetBytes($"\u001b_Ga=d,d=I,i={previous},q=2\u001b\\"));
            }
            else
            {
                surface.Write(Show(spec, job.Seed));
            }
        }
        catch (Exception)
        {
            s_churn = null; // the target went away
            return;
        }

        if (--job.FramesLeft <= 0)
        {
            s_churn = null;
        }
    }

    private static Func<ITerminalSurface> ResolveTarget(string parameters, out string label)
    {
        if (AgentCommands.ReadStringParam(parameters, "name") is { } name)
        {
            label = $"world:{name}";
            return () =>
            {
                var manager = InWorldTerminalManager.Instance ?? throw new InvalidOperationException("the in-world terminal manager is not running");
                var instance = manager.Instances.FirstOrDefault(i => i.Name == name) ?? throw new ArgumentException($"no in-world terminal named '{name}'");
                return (instance.Content.ActiveSession ?? throw new InvalidOperationException("the in-world terminal has no session yet")).Surface;
            };
        }

        var session = AgentCommands.ActiveSessionFor(parameters, out var window);
        int id = window.Id;
        label = $"window:{id}";
        return () => AgentCommands.ActiveSessionFor($"{{\"window\":{id}}}", out _).Surface;
    }

    /// <summary>
    /// Save the cursor, move to the placement cell, transmit and place the image (zlib-compressed raw
    /// RGBA in 4096-byte base64 chunks, cursor not moved), restore the cursor.
    /// </summary>
    private static byte[] Show(in ImageSpec spec, int seed)
    {
        var rgba = new byte[spec.Width * spec.Height * 4];
        for (int y = 0; y < spec.Height; y++)
        {
            for (int x = 0; x < spec.Width; x++)
            {
                int i = (y * spec.Width + x) * 4;
                bool check = ((x / 16) + (y / 16) + seed) % 2 == 0;
                rgba[i] = (byte)(x * 255 / Math.Max(1, spec.Width - 1));
                rgba[i + 1] = (byte)(y * 255 / Math.Max(1, spec.Height - 1));
                rgba[i + 2] = (byte)(check ? 255 : (seed * 37) & 0xFF);
                rgba[i + 3] = 255;
            }
        }

        byte[] compressed;
        using (var ms = new MemoryStream())
        {
            using (var z = new ZLibStream(ms, CompressionLevel.Fastest, leaveOpen: true))
            {
                z.Write(rgba);
            }

            compressed = ms.ToArray();
        }

        string payload = Convert.ToBase64String(compressed);
        var sb = new StringBuilder(payload.Length + 256);
        sb.Append("\u001b7").Append($"\u001b[{spec.Row};{spec.Col}H");
        const int Chunk = 4096;
        for (int at = 0; at < payload.Length || at == 0; at += Chunk)
        {
            bool first = at == 0;
            bool more = at + Chunk < payload.Length;
            sb.Append("\u001b_G");
            if (first)
            {
                sb.Append($"a=T,f=32,o=z,s={spec.Width},v={spec.Height},i={spec.Id},c={spec.Cols},r={spec.Rows},z={spec.Z},C=1,q=2,");
            }

            sb.Append(more ? "m=1" : "m=0").Append(';');
            sb.Append(payload, at, Math.Min(Chunk, payload.Length - at));
            sb.Append("\u001b\\");
            if (payload.Length == 0)
            {
                break;
            }
        }

        sb.Append("\u001b8");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    private readonly record struct ImageSpec(int Id, int Width, int Height, int Cols, int Rows, int Row, int Col, int Z);

    private sealed class ChurnJob
    {
        public required Func<ITerminalSurface> Target;
        public ImageSpec Spec;
        public int FramesLeft;
        public bool NewIds;
        public int Seed;
        public int Step;
    }
}
