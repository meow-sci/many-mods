using System.Numerics;
using System.Xml.Serialization;
using Brutal.Numerics;
using OutOfOptions.Lifeline;
using Scene = OutOfOptions.Lifeline.Contacts;

internal static partial class Checks
{
    private static void HardwareChecks()
    {
        var line = new Line(default,default,12);
        line.PayOut(57.5f);
        Check(Line.Reel(line.Length,line.Target,.1f,line.MaxPaid) == 57.5f &&
              Line.Reel(line.Length,45,.1f,line.MaxPaid) < line.Length, "extended recast holds until explicitly reeled");

        // Exercise our extension in isolation. XmlHelper itself scans the entire
        // game assembly and is exercised by the native save/load scenarios.
        var mapping = new XmlAttributeOverrides();
        mapping.Add(typeof(KSA.PartInstance),nameof(KSA.PartInstance.Components),new XmlAttributes());
        TetherSaves.Register(mapping);
        TetherSaves.Register(mapping);
        var serializer = new XmlSerializer(typeof(KSA.PartInstance),mapping);
        var root = new KSA.PartInstance();
        root.Components.Add(new TetherData { FromPart=31, To="Tug & Truss", ToPart=54,
            Slide=.12f, FromSlide=-.245f, Length=7, Target=12, Progress=1 });
        using var stream = new MemoryStream();
        serializer.Serialize(stream,root);
        stream.Position = 0;
        var result = (KSA.PartInstance)serializer.Deserialize(stream)!;
        var edge = (TetherData)result.Components.Single();
        Check(edge.Sane && edge.To=="Tug & Truss" && edge.ToPart==54 && edge.FromPart==31 &&
              edge.Slide==.12f && edge.FromSlide==-.245f && edge.Length==7 && edge.Target==12,
              "native XML preserves two clip positions, both IDs and reel intent");
        edge.Target = float.NaN;
        Check(!edge.Sane,"nonfinite reel rejected");

        // Stock KittenBackPackCapsuleCollider in EVA assembly axes, centred
        // relative to the ring. Exercise a taut line running across the suit.
        var scene = new Scene();
        var capsule = new HullIndex.Solid(new Vector3(0,0,-.59f),new Vector3(.35f,.575f,.35f),
            HullIndex.Solid.Round(.35f,.225f,true),Quaternion.CreateFromAxisAngle(Vector3.UnitX,-MathF.PI/2));
        var pin = Lifelines.Harness;
        scene.Include(new HullIndex([capsule]),new Vector3((float)pin.X,0,(float)pin.Z),Quaternion.Identity,null,0);
        var cable = new Cable();
        var end = new float3(3,.1f,-.12f);
        cable.Step(end,3,.02f,scene);
        Check(cable.Route.Count > 2 && !cable.Route.Blocked, "taut cable bends around the EVA capsule");
        for (int i=0; i<Cable.N; i++)
            if (scene.Cast(cable.Nodes[i],cable.Nodes[i+1],.012f,out _))
                throw new Exception("cable cut through EVA");
        Check(cable.Nodes[0]==default,"ring stays pinned during capsule avoidance");
    }
}
