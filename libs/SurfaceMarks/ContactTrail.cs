using System.Numerics;

namespace MeowSci.SurfaceMarks;

// Vehicle records reuse the two impact bytes for relief and size. The long
// dimension is quantised in 6 mm increments, independent of the baked normal.
public struct ContactTrail
{
    public const int Pad = 30, Gouge = 36, Scrape = 42, Chain = 48, Last = 65;
    public const float Overlap = .168f;
    private int _track;
    private Point _anchor;
    private string? _body;
    private double _last;
    private int _variant = -1;
    public ContactTrail() { }

    public static int Profile(int tile) => tile >= 60 ? 1 : (tile-Chain)%6/2;

    public static Vector2 Size(int tile, byte length)
    {
        float metres = length * .006f;
        if (tile >= Chain) return new Vector2(Profile(tile) switch
        {
            0 => .62f, 1 => .84f, _ => 1.0f
        },metres);
        return tile >= Scrape ? new Vector2(.48f + metres*.15f, metres) : new Vector2(metres);
    }

    // Called once per supporting part per step, after reducing duplicate manifolds.
    // A small gap tolerates solver chatter. A real bounce arms another impression.
    public bool Sample(string body, Point point, Vector3 normal, Vector3 velocity,
        bool pad, float scale, float load, double time, out Print mark)
    {
        mark = default;
        if (!(normal.LengthSquared() is > .95f and < 1.05f && float.IsFinite(velocity.LengthSquared())
            && scale > 0 && double.IsFinite(time))) return false;
        normal = Vector3.Normalize(normal);
        float speed = Vector3.Dot(velocity, normal);
        float down = Math.Max(0,-speed);
        Vector3 tangent = velocity - normal*speed;
        float slip = tangent.Length();
        bool first = _body != body || time < _last || time-_last > .18;
        _last = time;
        Vector3 moved = point.RelativeTo(_anchor);
        // Waking under the same load does not count as another touchdown.
        if (first && _body == body && down < .15f && moved.LengthSquared() < .08f*.08f) return false;
        // Never bridge a teleport or jump between disconnected contact patches.
        if (!first && moved.LengthSquared() > 1.36f*1.36f) first = true;
        if (!first)
        {
            // Travel along the actual surface, ignoring penetration and piston motion.
            moved -= normal*Vector3.Dot(moved,normal);
            if (moved.LengthSquared() < .18f*.18f || slip < .025f || Vector3.Dot(tangent,moved) <= 0) return false;
        }
        bool slide = !first || (!pad && slip > .65f && slip > down*.48f);
        float length = pad ? .768f*scale : .42f*scale + .095f*down;
        if (slide) length = first ? .48f + slip*.07f : moved.Length()+Overlap;
        byte extent = (byte)Math.Clamp(MathF.Round(length/.006f), !first ? 58 : slide ? 72 : 25, 255);
        int tile;
        if (first)
        {
            int roll = (int)(ContactPolicy.Variation(point.X,point.Y,point.Z) % (_variant < 0 ? 6u : 5u));
            if (_variant >= 0 && roll >= _variant) roll++;
            _variant = roll;
            tile = (slide ? Scrape : pad ? Pad : Gouge) + roll;
            // Keep the same tool width and grooves until separation. A foot
            // drags the widest profile. Narrower edges cut a smaller furrow.
            _track = Chain + 2*(pad ? 2 : roll%3);
        }
        else
        {
            _track ^= 1;
            uint pattern = ContactPolicy.Variation(point.X,point.Y,point.Z);
            // The medium profile has six extra broken-soil variants (60-65).
            int wear = (int)(pattern % (Profile(_track) == 1 ? 5u : 2u));
            tile = wear < 2 ? _track + 6*wear : 60 + 2*(wear-2) + (_track & 1);
        }
        float depth = (slide ? .5f : .36f) + .40f*down/(down+2) + .22f*slip/(slip+3) + .27f*load/(load+40000);
        Point current = point;
        Vector3 forward;
        if (slide)
        {
            forward = Vector3.Normalize(first ? tangent : moved);
            // Join consecutive contact points, including turns. Do not project a
            // long predicted trail ahead of a craft that may stop or lift off.
            Vector3 shift = first ? default : moved * -.5f;
            point = new Point(point.X+shift.X,point.Y+shift.Y,point.Z+shift.Z);
        }
        else
        {
            Vector3 axis = Math.Abs(normal.X)<.85f ? Vector3.UnitX : Vector3.UnitY;
            Vector3 side = Vector3.Normalize(Vector3.Cross(normal,axis));
            var (sin,cos) = MathF.SinCos(Random.Shared.NextSingle()*MathF.Tau);
            forward = slip > .25f ? tangent/slip : side*cos + Vector3.Cross(normal,side)*sin;
        }
        mark = new Print(body, point, forward, normal, (sbyte)tile,
            (byte)Math.Clamp(MathF.Round(255*depth),1,255),extent);
        if (!mark.Valid) return false;
        _body = body;
        _anchor = current;
        return true;
    }
}
