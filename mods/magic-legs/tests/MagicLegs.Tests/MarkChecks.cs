using System.Numerics;
using System.Runtime.CompilerServices;
using MeowSci.SurfaceMarks;

internal static class MarkChecks
{
    private static void Check(bool ok, [CallerArgumentExpression(nameof(ok))] string? test = null)
    {
        if (!ok) throw new InvalidOperationException(test);
    }

    public static void Run()
    {
        Check(ContactPolicy.Owner(true,false) == MarkOwner.Eva);
        Check(ContactPolicy.Owner(true,true) == MarkOwner.Eva);
        Check(ContactPolicy.Owner(false,true) == MarkOwner.Wheels);
        Check(ContactPolicy.Owner(false,false) == MarkOwner.Vehicle);
        Check(ContactPolicy.IsWheel("OutOfOptionsWheel") && !ContactPolicy.IsWheel("OutOfOptionsCore"));
        var SaveFile = new MarkArchive(MarkOwner.Vehicle, Style.Mask);
        var bodies = new Dictionary<string,string> { ["Luna"]="Luna", ["Mars"]="Mars" };
        // Support, contact separation, sliding direction, normal speed, and marks on a different body.
        var contact = new ContactTrail();
        Point landingSite = new(1737400.01,0,0);
        Vector3 up = Vector3.UnitX;
        Check(contact.Sample("Luna",landingSite,up,-2*up,true,1,65000,1,out var pad));
        Check(pad.Tile is >=30 and <36 && pad.AtlasTile == pad.Tile && Math.Abs(pad.Size.X-.768f)<.001);
        for (int i=0; i<256; i++)
            Check(!contact.Sample("Luna",landingSite,up,Vector3.Zero,true,1,4000,1+i*.01,out _));
        Check(!contact.Sample("Luna",landingSite,up,Vector3.Zero,true,1,4000,8,out _)); // wake
        Check(contact.Sample("Luna",landingSite with {Y=.28},up,Vector3.UnitY,true,1,4000,8.01,out var dragged));
        Check(dragged.Tile is >= ContactTrail.Chain && dragged.Forward == Vector3.UnitY && Math.Abs(dragged.Centre.Y-.14)<.001);
        Check(contact.Sample("Luna",landingSite with {Y=.65},up,Vector3.UnitY,true,1,4000,8.08,out var nextDrag));
        Check(((dragged.Tile%6) ^ (nextDrag.Tile%6))==1 && dragged.Size.X == nextDrag.Size.X);
        Check(Math.Abs(nextDrag.Centre.Y-dragged.Centre.Y-(dragged.Size.Y+nextDrag.Size.Y)*.5+ContactTrail.Overlap)<.004);
        Wear joinWear = default;
        joinWear.Press(dragged,nextDrag,nextDrag.Centre.RelativeTo(dragged.Centre),Style.Mask);
        Check(joinWear.Equals(default(Wear)));
        joinWear.Press(dragged,nextDrag with {Forward=Vector3.UnitZ},Vector3.Zero,Style.Mask);
        Check(!joinWear.Equals(default(Wear)));
        Check(contact.Sample("Luna",landingSite,up,-7*up,true,1,125000,9,out var secondPad));
        Check(secondPad.Force > pad.Force);
        Check(contact.Sample("Mars",landingSite,up,-7*up,false,1,0,9.01,out var dent));
        Check(dent.Tile is >=36 and <42 && dent.AtlasTile == dent.Tile);
        Check(contact.Sample("Mars",landingSite,up,new(-2,0,-7),false,1,0,10,out var scrape));
        Check(scrape.Tile is >=42 and <=47 && scrape.Forward == -Vector3.UnitZ);
        Check(!contact.Sample("Mars",landingSite,Vector3.Zero,Vector3.Zero,false,1,0,11,out _));
        Check(!(pad with { Slip=0 }).Valid);
        var contacts = new Trail(Style.Mask);
        contacts.Resize(38);
        contacts.Add(pad);
        contacts.Add(scrape);
        for (int tile=30; tile<=ContactTrail.Last; tile++)
        {
            var mask = Style.Mask(tile);
            Check(mask.ContainsAnyExcept(0u));
            for (int earlier=30; earlier<tile; earlier++)
                Check(!mask.SequenceEqual(Style.Mask(earlier)));
            contacts.Add(pad with {Tile=(sbyte)tile});
        }
        Check(!contacts.WearAt(0).Equals(default(Wear)));
        using var contactSave = new MemoryStream();
        SaveFile.Write(contactSave,contacts,38);
        Check(contactSave.Length > 0);
        contactSave.Position = 0;
        var restoredContacts = SaveFile.Read(contactSave,38,bodies);
        Check(restoredContacts.Count == contacts.Count);
        for (int i=0;i<contacts.Count;i++)
            Check(restoredContacts[i]==contacts[i] && restoredContacts.WearAt(i).Equals(contacts.WearAt(i)));
        for (int round=0;round<2;round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i=0;i<10000;i++)
            {
                if (contact.Sample("Mars",landingSite with {Y=.2*i},up,Vector3.UnitY,false,1,0,12+i*.01,out var moving))
                    contacts.Add(moving);
            }
            if (round > 0) Check(GC.GetAllocatedBytesForCurrentThread()==before);
        }
        Console.WriteLine("Passed vehicle contact, 36 texture masks, vehicle v1 replay and steady-state allocation checks.");
    }
}
