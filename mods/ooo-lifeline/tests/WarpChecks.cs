using Brutal.Numerics;
using KSA;
using OutOfOptions.Lifeline;

internal static partial class Checks
{
    private static void WarpChecks()
    {
        KinematicStates a = default, b = default;
        a.Body2Phys = doubleQuat.CreateFromAxisAngle(new double3(0,1,0),.31);
        b.Body2Phys = doubleQuat.CreateFromAxisAngle(new double3(1,0,0),-.74);
        a.PositionPhys = new double3(1,0,4);
        b.PositionPhys = new double3(-3,7,5);
        b.VelocityPhys = new double3(.04,.02,-.11);
        var p = new double3(.1,.2,.9);
        var q = new double3(-.3,.5,.4);
        double Span(KinematicStates x,KinematicStates y) =>
            (x.PositionPhys-y.PositionPhys+p.Transform(x.Body2Phys)-q.Transform(y.Body2Phys)).Length();
        var x = a;
        var y = b;
        x.VelocityPhys = new double3(.5,.7,-.8);
        y.PositionPhys = new double3(-5,9,10);
        var center = (x.PositionPhys+99*y.PositionPhys)/100;
        var velocity = (x.VelocityPhys+99*y.VelocityPhys)/100;
        var initial = Span(a,b);
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++)
        {
            Tension.Carry(ref x,ref y,in a,in b,1,99,88);
            a = x;
            b = y;
        }
        Check(GC.GetAllocatedBytesForCurrentThread() == allocated,"warp pair math allocates zero managed bytes");
        Check(Math.Abs(Span(x,y)-initial) < 1e-8,"warp preserves off-axis attachments through long rotation");
        Check(((x.PositionPhys+99*y.PositionPhys)/100-center).Length() < 1e-8 &&
            ((x.VelocityPhys+99*y.VelocityPhys)/100-velocity).Length() < 1e-8,
            "warp preserves integrated barycentre and velocity at 99:1 mass ratio");

        // With purely radial motion the rotation axis is undefined.
        b.VelocityPhys = a.VelocityPhys+(b.PositionPhys-a.PositionPhys)*.005;
        Tension.Carry(ref x,ref y,in a,in b,1,99,86400);
        Check((x.VelocityPhys-y.VelocityPhys).Length() < 1e-10 &&
            Math.Abs(Span(x,y)-initial) < 1e-8,"radial warp settles without a kick or invalid rotation");
    }
}
