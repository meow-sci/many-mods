using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using KSA.Rendering.Lighting;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>
/// The vehicle editor's room, large enough for the drum (docs/editor.md): the game draws a box 300 m wide with six lamps round the craft and lets
/// the camera back off 100 m. The numbers for both are taken from <see cref="Space"/>, which has the game's own for a craft that fits. Main thread.
/// It has a Harmony id of its own: if the editor changes, the game's room is back and the drum's physics stay.
/// </summary>
internal static class EditorRoom
{
    private const string Id = Mod.HarmonyId + ".editor";

    private static Harmony? _harmony;

    public static EditorSpace Space { get; private set; } = EditorSpace.Game;

    public static string? Problem { get; private set; }

    public static void Apply()
    {
        try
        {
            _harmony = new Harmony(Id);
            MethodInfo draw = Replace(typeof(VehicleEditor), nameof(VehicleEditor.UpdateRenderData),
                (150.0, 3, nameof(Room)), (130.0, 3, nameof(Lamp)), (-130.0, 3, nameof(Lamp)), (380f, 1, nameof(LampRange)), (10000f, 1, nameof(LampPower)));
            _harmony.Patch(draw, postfix: new HarmonyMethod(typeof(EditorRoom), nameof(AfterDraw)));
            Replace(typeof(OrbitController), nameof(OrbitController.OnCursorPos), (100.0, 1, nameof(Orbit)));
            MethodInfo scroll = Replace(typeof(OrbitController), "EditorOnScroll", (100.0, 1, nameof(Orbit)), (50.0, 1, nameof(Pan)), (-50.0, 1, nameof(Pan)));
            _harmony.Patch(scroll, new HarmonyMethod(typeof(EditorRoom), nameof(BeforeScroll)), new HarmonyMethod(typeof(EditorRoom), nameof(AfterScroll)));
            Replace(typeof(FlyController), "ClampEditorCamera", (500.0, 2, nameof(Room)));
            Replace(typeof(FlyController), nameof(FlyController.GetCurrentSpeed), (15.0, 1, nameof(Room)));
            _harmony.Patch(Find(typeof(VehicleEditor), nameof(VehicleEditor.OnFrame)), new HarmonyMethod(typeof(EditorRoom), nameof(BeforeFrame)));
        }
        catch (Exception ex)
        {
            Problem = ex.Message;
            Console.WriteLine($"home2: the editor keeps the game's room: {ex}");
            Remove();
        }
    }

    public static void Remove()
    {
        _harmony?.UnpatchAll(Id);
        _harmony = null;
        Space = EditorSpace.Game;
    }

    private static MethodInfo Find(Type type, string name) =>
        AccessTools.Method(type, name) ?? throw new MissingMethodException($"{type.Name}.{name} is gone");

    /// <summary>By method: Harmony runs a transpiler again whenever any mod patches the same method later.</summary>
    private static readonly Dictionary<MethodBase, (object Number, int Times, string By)[]> Numbers = [];
    private static int _found;

    /// <summary>Sends constants of a method, each of which must be there as often as given, through a function of this class.</summary>
    private static MethodInfo Replace(Type type, string name, params (object Number, int Times, string By)[] numbers)
    {
        MethodInfo method = Find(type, name);
        Numbers[method] = numbers;
        _found = 0;
        _harmony!.Patch(method, transpiler: new HarmonyMethod(typeof(EditorRoom), nameof(Constants)));
        int wanted = numbers.Sum(n => n.Times);
        return _found == wanted ? method : throw new InvalidOperationException($"{type.Name}.{name} has {_found} of the {wanted} numbers");
    }

    private static IEnumerable<CodeInstruction> Constants(IEnumerable<CodeInstruction> code, MethodBase original)
    {
        int found = 0;
        foreach (CodeInstruction c in code)
        {
            yield return c;
            if (c.opcode != OpCodes.Ldc_R8 && c.opcode != OpCodes.Ldc_R4) continue;
            foreach ((object number, _, string by) in Numbers[original])
            {
                if (!number.Equals(c.operand)) continue;
                _found = ++found;
                yield return CodeInstruction.Call(typeof(EditorRoom), by);
            }
        }
    }

    private static double Room(double metres) => metres * Space.RoomM / EditorSpace.Game.RoomM;

    private static double Orbit(double metres) => metres * Space.OrbitM / EditorSpace.Game.OrbitM;

    private static double Pan(double metres) => metres * Space.PanM / EditorSpace.Game.PanM;

    private static double Lamp(double metres) => metres * Space.LampM / EditorSpace.Game.LampM;

    private static float LampRange(float metres) => Space.IsGame ? metres : (float)Space.LampRangeM;

    private static float LampPower(float power) => Space.IsGame ? power : (float)Space.LampPower;

    /// <summary>The walls of a large room are too far for the lamps on its other side.</summary>
    private static void AfterDraw(ref double4x4 matrixVehicleAsmb2Ego, IViewport viewport, bool __runOriginal)
    {
        if (Space.IsGame || !__runOriginal) return;
        for (int i = 0; i < 6; i++)
        {
            double sign = i % 2 == 0 ? 1.0 : -1.0;
            double3 way = (i / 2) switch { 0 => new double3(sign, 0.0, 0.0), 1 => new double3(0.0, sign, 0.0), _ => new double3(0.0, 0.0, sign) };
            var across = new double3(way.Y, way.Z, way.X);
            double3 up = double3.Cross(way, across);
            // One is blue in the game's room too.
            float3 colour = i == 4 ? new float3(0.25f, 0.5f, 1f) : new float3(0.85f, 0.9f, 1f);
            foreach ((double a, double b) in ((double, double)[])[(1.0, 1.0), (1.0, -1.0), (-1.0, 1.0), (-1.0, -1.0)])
                Program.LightSystem.CreateLightInstance(Light.CreateSpotLight(matrixVehicleAsmb2Ego.Translation + way * Space.WallLampM + 0.5 * Space.RoomM * (a * across + b * up), way,
                    (float)(3.0 * Space.RoomM), 1.0f, 0.1f, colour, (float)Space.WallLampPower), viewport);
        }
    }

    private static void BeforeScroll(out double3 __state) => __state = Program.Editor?.CameraOffset ?? default;

    /// <summary>The wheel moves the view by a metre a notch along the craft; in a larger room by more.</summary>
    private static void AfterScroll(double3 __state)
    {
        if (!Space.IsGame && Program.Editor is { } editor) editor.CameraOffset = __state + (editor.CameraOffset - __state) * Pan(1.0);
    }

    private static void BeforeFrame(VehicleEditor __instance)
    {
        try
        {
            double reach = 0.0;
            foreach (Part part in __instance.EditingSpace.AllParts)
            {
                (double3 min, double3 max) = part.BoundingBoxVehicleAsmb;
                // Until the game has measured a part its box is inside out.
                if (!(min.X <= max.X)) continue;
                reach = Math.Max(reach, double3.Max(double3.Abs(min), double3.Abs(max)).Length());
            }
            EditorSpace was = Space;
            Space = EditorSpace.For(reach);
            OrbitView view = __instance.EditingSpace.OrbitView;
            // The camera stands 30 m from the origin of a new craft: in the dark inside the drum's spine.
            if (Space.RoomM > was.RoomM && view.DistancePower < reach) view.DistancePower = EditorSpace.StandOff * reach;
            if (Space.RoomM < was.RoomM) view.DistancePower = Math.Min(view.DistancePower, Space.OrbitM);
        }
        catch (Exception ex)
        {
            Space = EditorSpace.Game;
            Hits.Fault(ex);
        }
    }
}
