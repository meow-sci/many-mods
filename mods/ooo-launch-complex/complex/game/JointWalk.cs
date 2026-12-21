using System;
using System.Collections.Generic;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>
/// The fast walking test (docs/game-tests.md, complex-walk): only the joints of the routes, where a kitten can fail (a change of
/// floor height, ramp and stair ends). For each hop the kitten is put 1 m before the joint, waits until it stands (at most 3 s),
/// then walks across by real input (<see cref="KittenWalker"/>); a hop ends when it arrives, or after 2 s without headway, and the
/// next begins at once. Failures are kept with their positions. Main thread, from the site camera's frame hook.
/// </summary>
internal static class JointWalk
{
    public sealed record Failure(int Hop, double X, double Y, double Z, string What);

    private static (double X, double Y, double Z)[][] _hops = [];
    private static int _index;
    private static int _phase; // 0 place, 1 settle, 2 walk
    private static double _phaseStart;
    private static double _footOffset;
    private static bool _sprint, _tumbled;

    public static bool Running { get; private set; }
    public static bool Done { get; private set; }
    public static int HopsDone => _index;
    public static int HopCount => _hops.Length;
    public static double Seconds { get; private set; }
    public static double WorstDip { get; private set; }
    public static List<Failure> Failures { get; } = new();
    private static double _started;

    public static void Start((double X, double Y, double Z)[][] hops, double footOffset, bool sprint = false)
    {
        KittenWalker.Stop("joint walk");
        _hops = hops;
        _index = 0;
        _phase = 0;
        _footOffset = footOffset;
        _sprint = sprint;
        Failures.Clear();
        WorstDip = 0;
        Done = false;
        Running = hops.Length > 0;
        Done = !Running;
        _started = Universe.GetElapsedTime().Seconds();
    }

    public static void Stop()
    {
        if (!Running) return;
        Running = false;
        Done = true;
        KittenWalker.Stop("joint walk stopped");
    }

    public static void Fail(string message)
    {
        if (!Running) return;
        var h = _hops[_index][0];
        Next(new Failure(_index, h.X, h.Y, h.Z, message));
    }

    public static void Tick()
    {
        if (!Running) return;
        if (LaunchComplexSystem.Current is not { } system || !system.TryGetSite(out SiteFrame site)) return;
        double now = Universe.GetElapsedTime().Seconds();
        Seconds = now - _started;
        var hop = _hops[_index];
        switch (_phase)
        {
            case 0:
            {
                _tumbled = false;
                var a = hop[0];
                var b = hop[1];
                float yaw = (float)Math.Atan2(b.Y - a.Y, b.X - a.X);
                Launch.KittenVisits.Visit(system, "hop", new ScenePlace("hop", "a joint", new System.Numerics.Vector3((float)a.X, (float)a.Y, (float)a.Z), yaw));
                _phase = 1;
                _phaseStart = now;
                break;
            }
            case 1:
            {
                if (Program.ControlledVehicle is not KittenEva kitten) { Next(new Failure(_index, hop[0].X, hop[0].Y, hop[0].Z, "no kitten came")); break; }
                double waited = now - _phaseStart;
                bool standing = kitten.LocomotionState.Mode.ToString() == "Grounded" && SiteProbe.GroundVelocity(kitten, site).Length() < 0.3;
                if (waited < 0.5 || (!standing && waited < 3)) break;
                if (!standing)
                {
                    var p = SiteProbe.Position(kitten, site);
                    Next(new Failure(_index, p.X, p.Y, p.Z - _footOffset, $"did not stand ({kitten.LocomotionState.Mode})"));
                    break;
                }
                KittenWalker.Start(kitten, hop[1..], sprint: _sprint, _footOffset, stuckSeconds: 2);
                _phase = 2;
                break;
            }
            default:
                if (_sprint && Program.ControlledVehicle is KittenEva actor
                    && actor.LocomotionState.Mode is LocomotionMode.Tumbling or LocomotionMode.Rightening)
                    _tumbled = true;
                if (KittenWalker.Running) break;
                WorstDip = Math.Min(WorstDip, KittenWalker.WorstDip);
                if (_tumbled)
                    Next(new Failure(_index, hop[0].X, hop[0].Y, hop[0].Z, "tumbled while sprinting"));
                else if (KittenWalker.Outcome != "arrived")
                    Next(new Failure(_index, hop[0].X, hop[0].Y, hop[0].Z, KittenWalker.Outcome ?? "?"));
                else if (KittenWalker.WorstDip < -0.35)
                    Next(new Failure(_index, KittenWalker.WorstDipAt.X, KittenWalker.WorstDipAt.Y, KittenWalker.WorstDipAt.Z,
                        $"dipped {KittenWalker.WorstDip:F2} m under the floor"));
                else Next(null);
                break;
        }
    }

    private static void Next(Failure? failure)
    {
        if (failure != null) Failures.Add(failure);
        _index++;
        _phase = 0;
        if (_index >= _hops.Length)
        {
            Running = false;
            Done = true;
            SiteCamera.Release();
        }
    }
}
