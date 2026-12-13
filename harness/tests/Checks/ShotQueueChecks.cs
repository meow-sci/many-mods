using System.Text.Json.Nodes;
using AgentBridge.Core;
using KsaAgent.Cli;
using KsaAgent.Commands;
using KsaAgent.Protocol;

namespace KsaAgent.Checks;

/// <summary>A scene that takes a while to come to rest after it is moved, and a camera whose files take a while to write.</summary>
internal static class FakeScene
{
    public static int Frame;
    public static string View = "none";
    public static int Moving;
    public static double Cap;
    public static readonly List<(string View, int Frame)> Moves = [];

    [AgentCommand("shotcheck.move")]
    internal static void Move(string json)
    {
        JsonNode parameters = JsonNode.Parse(json)!;
        View = (string?)parameters["view"] ?? throw new ArgumentException("'view' is required.");
        Moving = (int?)parameters["frames"] ?? 4;
        Moves.Add((View, Frame));
    }

    [AgentCommand("shotcheck.state")]
    internal static object State() => new { craft = new[] { new { stepsLeft = Moving, cells = 32 }, new { stepsLeft = 0, cells = 64 } }, drift = Frame };

    [AgentCommand("shotcheck.fail")]
    internal static void Fail() => throw new InvalidOperationException("it does not work");

    public static void NextFrame()
    {
        Frame++;
        Moving = Math.Max(0, Moving - 1);
        Cap = BridgeCommands.Pacer!.ActiveFps;
    }

    public sealed class Camera(string folder) : IPictureTaker
    {
        public const int GrabFrames = 2;
        public const int WriteFrames = 20;

        public int Unwritten;
        public bool Overlapped;
        public double CapSeen = -1;
        public readonly List<(string File, string View, int Moving, int Written)> Pictures = [];

        public string Folder => folder;

        public IPictureJob Start(string path, bool ui, bool hud, int scale, int warmFrames)
        {
            Overlapped |= Unwritten > 0;
            Unwritten++;
            CapSeen = Cap;
            return new Job(this, path);
        }

        private sealed class Job(Camera camera, string path) : IPictureJob
        {
            private readonly int _start = Frame;
            private readonly string _view = View;
            private readonly int _moving = Moving;

            public bool Grabbed => Frame >= _start + GrabFrames;

            public bool Poll()
            {
                if (Frame < _start + WriteFrames)
                {
                    return false;
                }

                File.WriteAllText(path, _view);
                camera.Pictures.Add((Path.GetFileName(path), _view, _moving, Frame));
                camera.Unwritten--;
                return true;
            }

            public JsonObject Describe() => new() { ["path"] = path, ["width"] = 8, ["height"] = 4 };
        }
    }
}

/// <summary>The shot list format and the queue that runs it, with a stand-in for the game's scene and camera.</summary>
public static class ShotQueueChecks
{
    private const string Settle = """{ "call": "shotcheck.state", "until": [ { "path": "craft[*].stepsLeft", "equals": 0 }, { "path": "craft[*].cells", "min": 1, "steady": 0 } ], "holdFrames": 2, "timeoutSeconds": 5 }""";

    public static void Run(CheckRunner checks)
    {
        string root = Path.Combine(Path.GetTempPath(), "ksa agent shots " + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(root);
        try
        {
            Paths(checks);
            Format(checks);
            Queue(checks, root);
        }
        finally
        {
            ShotQueue.Taker = null;
            Directory.Delete(root, recursive: true);
        }

        CommandLine(checks);
    }

    private static void Paths(CheckRunner checks)
    {
        checks.Group("shot list: paths into a result");
        JsonNode result = JsonNode.Parse("""{ "craft": [ { "gas": { "cells": 3 } }, { "gas": { "cells": 5 } } ], "none": [] }""")!;
        double?[] Find(string path) => [.. ShotPath.TryParse(path)!.Find(result).Select(ShotPath.Number)];
        checks.Check(Find("craft[1].gas.cells") is [5.0], "one item of an array");
        checks.Check(Find("craft[*].gas.cells") is [3.0, 5.0], "every item of an array");
        checks.Check(Find("craft[2].gas.cells").Length == 0 && Find("craft[*].gas.nope").Length == 0 && Find("none[*].x").Length == 0,
            "what is not there gives no values");
        checks.Check(ShotPath.TryParse("craft[].x") is null && ShotPath.TryParse("a..b") is null && ShotPath.TryParse("") is null, "a malformed path is refused");
    }

    private static void Format(CheckRunner checks)
    {
        checks.Group("shot list: format");
        ShotList? Parse(string json, out List<string> problems) => ShotList.TryParse(JsonNode.Parse(json)!.AsObject(), "list", out problems);
        ShotList? good = Parse($$"""
            { "defaults": { "settle": {{Settle}}, "warmFrames": 7 }, "shots": [
              { "name": "scene", "picture": false, "calls": [ { "call": "shotcheck.move", "params": { "view": "a" } } ] },
              { "name": "a" }, { "name": "b", "settle": null, "warmFrames": 1 } ] }
            """, out List<string> problems);
        checks.Check(good is { Name: "list", Shots.Count: 3 } && problems.Count == 0, "a list is read", string.Join("; ", problems));
        checks.Check(good!.Shots[1] is { Settle.HoldFrames: 2, WarmFrames: 7 }, "a picture takes what it does not say from the defaults");
        checks.Check(good.Shots[2] is { Settle: null, WarmFrames: 1 }, "its own value wins, and null switches a default off");
        checks.Check(good.Shots[0] is { Settle: null, WarmFrames: 0 }, "an entry without a picture does not take the pictures' defaults");
        checks.Check(good.Methods.SequenceEqual(["shotcheck.move", "shotcheck.state"]), "the commands a list uses are known beforehand");

        checks.Check(Parse("""
            { "fps": -1, "shots": [ { "name": "a", "calls": [ { "cal": "x" } ] }, { "name": "A" }, { "name": "a/b" }, { "name": "c", "settle": { "call": "x", "until": [ { "path": "a" } ] } } ] }
            """, out problems) is null && problems.Count >= 6
            && problems.Any(p => p.Contains("'fps'")) && problems.Any(p => p.Contains("unknown key 'cal'")) && problems.Any(p => p.Contains("same name"))
            && problems.Any(p => p.Contains("shots[2]") && p.Contains("file name")) && problems.Any(p => p.Contains("equals, min, max, steady")),
            "every problem of a list is reported at once, with its place", string.Join("; ", problems));
        checks.Check(Parse("""{ "shots": [] }""", out problems) is null && problems.Count == 1, "an empty list is refused");
    }

    private static void Queue(CheckRunner checks, string root)
    {
        var registry = new CommandRegistry();
        var dispatcher = new Dispatcher();
        BridgeCommands.Registry = registry;
        BridgeCommands.Pacer = new FramePacer { ActiveFps = 24 };
        registry.AddBuiltIns(typeof(BridgeServer).Assembly);
        registry.AddExtensions(AppDomain.CurrentDomain.GetAssemblies(), bridge: typeof(string).Assembly);
        registry.TryGet("capture.shots", out CommandInfo info);

        // Submits from another thread, as a connection does, and lets frames pass here until the list has ended.
        (Outcome Outcome, FakeScene.Camera Camera) Take(string json, string name, double timeoutSeconds = 20)
        {
            string folder = Path.Combine(root, name);
            var camera = new FakeScene.Camera(root);
            ShotQueue.Taker = camera;
            FakeScene.Moves.Clear();
            JsonObject list = JsonNode.Parse(json)!.AsObject();
            list["folder"] = folder;
            Task<Outcome> reply = Task.Run(() => dispatcher.Submit(info, new CommandContext("capture.shots", list), TimeSpan.FromSeconds(timeoutSeconds)));
            while (!reply.IsCompleted || dispatcher.Busy)
            {
                FakeScene.NextFrame();
                dispatcher.Pump();
                Thread.Sleep(1);
            }

            return (reply.Result, camera);
        }

        static string Move(string view, string extra = "") =>
            $$"""{ "name": "{{view}}", "calls": [ { "call": "shotcheck.move", "params": { "view": "{{view}}" } } ]{{extra}} }""";

        checks.Group("shot queue");
        (Outcome outcome, FakeScene.Camera camera) = Take($$"""
            { "name": "three", "fps": 0, "defaults": { "settle": {{Settle}}, "record": { "state": { "call": "shotcheck.state" } } },
              "shots": [ {{Move("one")}}, {{Move("two")}}, {{Move("three")}} ] }
            """, "three");
        JsonNode? result = outcome.Result;
        checks.Check(outcome.Ok && (int?)result?["pictures"] == 3 && (int?)result["failed"] == 0 && (int?)result["skipped"] == 0, "one call takes the whole list", result?.ToJsonString() ?? outcome.ErrorMessage);
        checks.Check(camera.Pictures.Select(p => p.View).SequenceEqual(["one", "two", "three"]) && camera.Pictures.All(p => p.File == p.View + ".png"), "each picture shows its own scene");
        checks.Check(camera.Pictures.All(p => p.Moving == 0), "no picture is taken before the scene has settled");
        checks.Check(FakeScene.Moves[1].Frame < camera.Pictures[0].Written, "the next scene is set while the last picture is still being written");
        checks.Check(!camera.Overlapped, "but no picture is asked for before the last one is on disk");
        checks.Check((int?)result?["shots"]?[0]?["record"]?["state"]?["craft"]?[1]?["cells"] == 64 && (int?)result["shots"]?[0]?["width"] == 8, "what was recorded is kept beside the picture");
        checks.Check(File.ReadAllText(Path.Combine(root, "three", "two.png")) == "two" && (string?)JsonNode.Parse(File.ReadAllText(Path.Combine(root, "three", "shots.json")))?["name"] == "three",
            "the pictures and the manifest are in the folder");
        checks.Check(camera.CapSeen == 0 && BridgeCommands.Pacer.ActiveFps == 24, "the list's frame cap applies while it runs and is put back");

        checks.Group("shot queue: failures");
        string never = """{ "call": "shotcheck.state", "until": [ { "path": "drift", "steady": 1 } ], "holdFrames": 5, "timeoutSeconds": 0.2 }""";
        (outcome, camera) = Take($$"""{ "defaults": { "settle": {{Settle}} }, "shots": [ {{Move("restless", ", \"settle\": " + never)}}, {{Move("after")}} ] }""", "restless");
        result = outcome.Result;
        checks.Check((int?)result?["failed"] == 1 && ((string?)result["shots"]?[0]?["error"])!.Contains("did not settle within 0.2 s: drift still moves") && camera.Pictures.Count == 2,
            "a scene that never settles is reported, photographed all the same, and the list goes on", result?.ToJsonString());

        string broken = """{ "name": "broken", "calls": [ { "call": "shotcheck.fail" } ] }""";
        (outcome, camera) = Take($$"""{ "shots": [ {{broken}}, {{Move("next")}} ] }""", "broken");
        checks.Check((string?)outcome.Result?["shots"]?[0]?["error"] == "shotcheck.fail: InvalidOperationException: it does not work" && camera.Pictures is [{ View: "next" }],
            "a picture whose scene cannot be set is left out, and the list goes on", outcome.Result?.ToJsonString());
        (outcome, camera) = Take($$"""{ "stopOnError": true, "shots": [ {{broken}}, {{Move("next")}} ] }""", "stop");
        checks.Check((string?)outcome.Result?["endedAt"] == "broken" && (int?)outcome.Result["skipped"] == 1 && camera.Pictures.Count == 0, "unless the list says to stop");
        (outcome, camera) = Take($$"""{ "shots": [ {{broken.Replace("\"calls\"", "\"picture\": false, \"calls\"")}}, {{Move("next")}} ] }""", "scene");
        checks.Check((string?)outcome.Result?["endedAt"] == "broken" && camera.Pictures.Count == 0, "a scene the rest depends on always ends it");
        (outcome, camera) = Take($$"""{ "shots": [ {{broken.Replace("\"shotcheck.fail\"", "\"shotcheck.fail\", \"optional\": true")}} ] }""", "optional");
        checks.Check((int?)outcome.Result?["failed"] == 0 && camera.Pictures.Count == 1, "an optional call may fail");

        (outcome, camera) = Take($$"""{ "shots": [ {{Move("a")}}, { "name": "b", "calls": [ { "call": "no.such" }, { "call": "capture.shots" } ] } ] }""", "unknown");
        checks.Check(outcome.ErrorCode == BridgeProtocol.Errors.InvalidParams && outcome.ErrorMessage!.Contains("'no.such'") && outcome.ErrorMessage.Contains("inside a list") && FakeScene.Moves.Count == 0,
            "a command that does not exist is found before anything runs", outcome.ErrorMessage);

        (outcome, _) = Take($$"""{ "fps": 500, "shots": [ {{Move("slow", ", \"warmFrames\": 10000")}} ] }""", "slow", timeoutSeconds: 0.3);
        checks.Check(outcome.ErrorCode == BridgeProtocol.Errors.Timeout && BridgeCommands.Pacer.ActiveFps == 24 && File.Exists(Path.Combine(root, "slow", "shots.json")),
            "when the caller gives up, the frame cap goes back and the manifest says how far it came");
    }

    private static void CommandLine(CheckRunner checks)
    {
        checks.Group("shots command");
        using var project = new TestProject();
        project.WriteFile("list.json", $$"""{ "defaults": { "settle": {{Settle}} }, "shots": [ { "name": "scene", "picture": false }, { "name": "a" } ] }""");
        (int exit, string output, _) = McpChecks.Cli(project, "shots", "list.json", "--check");
        JsonObject checkedList = JsonNode.Parse(output)!.AsObject();
        checks.Check(exit == CliApp.ExitOk && (int?)checkedList["pictures"] == 1 && (int?)checkedList["scenes"] == 1 && (string?)checkedList["name"] == "list", "shots --check: a valid list is summarised without a game", output);
        project.WriteFile("bad.json", """{ "shots": [ { "nam": "a" } ] }""");
        (exit, output, _) = McpChecks.Cli(project, "shots", "bad.json", "--check");
        checks.Check(exit == CliApp.ExitFailed && (string?)JsonNode.Parse(output)?["error"]?["code"] == ErrorCodes.ShotsInvalid, "shots --check: an invalid list fails", output);
    }
}
