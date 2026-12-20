using System;
using System.Collections.Generic;
using System.Numerics;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>A drawn piece: one static object at one place. Yaw in radians here, degrees in the file.</summary>
public sealed record ScenePiece(
    string Object, string Zone, Vector3 Position, float Yaw, Vector3 SphereCentre, float SphereRadius, float Distance, bool Shadow,
    string? Moves, Vector3 Pivot);

/// <summary>One place of a prop: where, turned by how much (radians), how large.</summary>
public readonly record struct PropPlace(Vector3 Position, float Yaw, float Scale);

/// <summary>One static object drawn at many places. <see cref="Sphere"/>: its bounding radius at scale 1 (1 m when not given).</summary>
public sealed record ScenePropGroup(string Object, string Zone, float Distance, float Sphere, PropPlace[] Places);

public enum SceneLightKind { Point, Spot }

/// <summary>When a light shines: always (screens, signs), at night (outdoor lamps, faded by the sun's height), indoor (day and night, dimmer by day).</summary>
public enum SceneLightWhen { Always, Night, Indoor }

/// <summary>A light. <see cref="Outer"/> and <see cref="Inner"/>: full cone angles of a spot in degrees, as Blender's spot size.</summary>
public sealed record SceneLight(
    SceneLightKind Kind, Vector3 Position, Vector3 Direction, float Range, float Outer, float Inner, Vector3 Color, float Intensity, SceneLightWhen When,
    string? Moves = null, string? SwitchGroup = null);

/// <summary>Something to point at: a box or upright cylinder centred on <see cref="Position"/>, <see cref="Size"/> its full extents.</summary>
public sealed record SceneInteractable(string Id, RayShapeKind Shape, Vector3 Position, Vector3 Size, float Yaw)
{
    /// <summary>What it does when used: <c>platform</c>, <c>open-editor</c>, <c>dish</c>, <c>visit</c>, <c>sign</c>, <c>cart</c>; null: nothing yet.</summary>
    public string? Action { get; init; }

    /// <summary>The menu's title; the id when not given.</summary>
    public string? Title { get; init; }

    /// <summary>A sign's words, or a line under the menu.</summary>
    public string? Text { get; init; }

    /// <summary>A moving fixture it rides with (<c>platform</c>), as pieces' <c>moves</c>.</summary>
    public string? Moves { get; init; }

    /// <summary>For <c>visit</c>: the scene place it sends the kitten to.</summary>
    public string? Place { get; init; }

    public string Label => Title ?? Id;

    public RayShape ToRayShape() => new(Shape, Position, Size, Yaw);
}

/// <summary>A place a kitten can be put: feet on the floor at <see cref="Position"/>, facing <see cref="Yaw"/>.</summary>
/// <summary>
/// An interactable entry without a shape: sets <c>action</c>, <c>title</c>, <c>text</c>, <c>moves</c> and <c>place</c> of the
/// interactables already on the site whose id is <see cref="Id"/>, or starts with it when it ends in <c>*</c>.
/// </summary>
public sealed record SceneAmendment(string Id, string? Action, string? Title, string? Text, string? Moves, string? Place)
{
    public bool Matches(string id) => Id.EndsWith('*') ? id.StartsWith(Id[..^1], StringComparison.Ordinal) : id == Id;

    public SceneInteractable ApplyTo(SceneInteractable it) => it with
    {
        Action = Action ?? it.Action, Title = Title ?? it.Title, Text = Text ?? it.Text, Moves = Moves ?? it.Moves, Place = Place ?? it.Place,
    };
}

public sealed record ScenePlace(string Id, string Title, Vector3 Position, float Yaw);

/// <summary>
/// A parked golf cart (docs/complex/integration.md, "Carts"): the saved craft it is made from (a folder of the mod's or
/// any mod's <c>Vehicles</c>), where it stands (a bay of <c>layout.json</c> <c>parking</c> as <c>row-index</c>, or a
/// position and yaw), its colour (a word for the window and for picking the craft's body), and the props it stands in
/// for: those static objects are not drawn within a metre of it once the cart is a vehicle.
/// </summary>
public sealed record SceneCart(string Id, string Craft, string? Bay, Vector3? Position, float Yaw, string Colour, IReadOnlyList<string> Replaces);

/// <summary>A collider-only static object at one place, with the sphere that holds all its shapes.</summary>
public sealed record SceneCollider(
    string Object, string Zone, Vector3 Position, float Yaw, Vector3 SphereCentre, float SphereRadius, string? Moves, Vector3 Pivot);

/// <summary>
/// Reader of <c>complex/game/Content/scene.json</c>, written by the art export (<c>art/complex/export.py</c>); the
/// format is fixed in docs/complex/integration.md "scene.json". Site frame throughout (metres, x east, y north, z up),
/// yaw in degrees counter-clockwise about z in the file. Lists may be left out; any bad value throws
/// <see cref="SiteDataException"/> naming its path (<c>pieces[3].pos</c>). Load time only.
/// </summary>
public sealed class SceneFile
{
    public const int Schema = 1;
    private const string File = "scene.json";

    private SceneFile() { }

    public IReadOnlyList<ScenePiece> Pieces { get; private init; } = [];
    public IReadOnlyList<ScenePropGroup> Props { get; private init; } = [];
    public IReadOnlyList<SceneLight> Lights { get; private init; } = [];
    public IReadOnlyList<SceneInteractable> Interactables { get; private init; } = [];
    public IReadOnlyList<ScenePlace> Places { get; private init; } = [];
    public IReadOnlyList<SceneCollider> Colliders { get; private init; } = [];
    public IReadOnlyList<SceneAmendment> Amendments { get; private init; } = [];
    public IReadOnlyList<SceneCart> Carts { get; private init; } = [];

    /// <summary>
    /// This scene with another file's added (docs/complex/integration.md, "Extending with data"): its pieces, props, lights,
    /// colliders, interactables and places after ours, and its amendments applied to every interactable. An id the site has
    /// already is an error of the other file (named <paramref name="file"/>), and nothing of it is taken.
    /// </summary>
    public SceneFile Merge(SceneFile other, string file)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var it in Interactables) ids.Add(it.Id);
        for (int i = 0; i < other.Interactables.Count; i++)
            if (!ids.Add(other.Interactables[i].Id))
                throw new SiteDataException(file, $"interactables[{i}].id", $"\"{other.Interactables[i].Id}\" is on the site already");
        var places = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in Places) places.Add(p.Id);
        for (int i = 0; i < other.Places.Count; i++)
            if (!places.Add(other.Places[i].Id))
                throw new SiteDataException(file, $"places[{i}].id", $"\"{other.Places[i].Id}\" is on the site already");
        var carts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in Carts) carts.Add(c.Id);
        for (int i = 0; i < other.Carts.Count; i++)
            if (!carts.Add(other.Carts[i].Id))
                throw new SiteDataException(file, $"carts[{i}].id", $"\"{other.Carts[i].Id}\" is on the site already");
        var interactables = new List<SceneInteractable>(Interactables);
        interactables.AddRange(other.Interactables);
        return new SceneFile
        {
            Pieces = [.. Pieces, .. other.Pieces],
            Props = [.. Props, .. other.Props],
            Lights = [.. Lights, .. other.Lights],
            Interactables = Amend(interactables, other.Amendments),
            Places = [.. Places, .. other.Places],
            Colliders = [.. Colliders, .. other.Colliders],
            Amendments = [.. Amendments, .. other.Amendments],
            Carts = [.. Carts, .. other.Carts],
        };
    }

    private static List<SceneInteractable> Amend(List<SceneInteractable> items, IReadOnlyList<SceneAmendment> amendments)
    {
        foreach (var a in amendments)
            for (int i = 0; i < items.Count; i++)
                if (a.Matches(items[i].Id)) items[i] = a.ApplyTo(items[i]);
        return items;
    }

    public static SceneFile Load(string json, string file = File)
    {
        var root = JsonFields.Root(file, json, out var document);
        using (document)
        {
            double schema = root.Number("schema");
            if (schema != Schema) throw root.Bad("schema", $"this build reads schema {Schema}, the file has {JsonFields.Format(schema)}");
            return new SceneFile
            {
                Pieces = root.Objects("pieces", optional: true).ConvertAll(ReadPiece),
                Props = root.Objects("props", optional: true).ConvertAll(ReadProps),
                Lights = root.Objects("lights", optional: true).ConvertAll(ReadLight),
                Interactables = Amend(Unique(Shaped(root, true).ConvertAll(ReadInteractable), i => i.Id, "interactables", file), Amends(root)),
                Amendments = Amends(root),
                Places = Unique(root.Objects("places", optional: true).ConvertAll(ReadPlace), p => p.Id, "places", file),
                Colliders = root.Objects("colliders", optional: true).ConvertAll(ReadCollider),
                Carts = Unique(root.Objects("carts", optional: true).ConvertAll(ReadCart), c => c.Id, "carts", file),
            };
        }
    }

    private static ScenePiece ReadPiece(JsonFields f)
    {
        var position = f.Vector("pos");
        var (centre, radius) = ReadSphere(f, position);
        var (moves, pivot) = ReadMoves(f);
        return new ScenePiece(f.Text("object"), f.Text("zone"), position, Yaw(f), centre, radius, (float)f.Positive("distance"),
            f.Flag("shadow", false), moves, pivot);
    }

    private static ScenePropGroup ReadProps(JsonFields f)
    {
        double[] numbers = f.Numbers("places");
        if (numbers.Length % 5 != 0)
            throw f.Bad("places", $"{numbers.Length} numbers is not a multiple of 5 (x, y, z, yaw, scale for each place)");
        var places = new PropPlace[numbers.Length / 5];
        for (int i = 0; i < places.Length; i++)
        {
            double scale = numbers[i * 5 + 4];
            if (!(scale > 0)) throw f.Bad("places", $"place {i} has scale {JsonFields.Format(scale)}; it must be above 0");
            places[i] = new PropPlace(new Vector3((float)numbers[i * 5], (float)numbers[i * 5 + 1], (float)numbers[i * 5 + 2]),
                (float)(numbers[i * 5 + 3] * Math.PI / 180), (float)scale);
        }
        return new ScenePropGroup(f.Text("object"), f.Text("zone"), (float)f.Positive("distance"), (float)f.Positive("sphere", 1), places);
    }

    private static SceneLight ReadLight(JsonFields f)
    {
        string kindText = f.Text("kind");
        var kind = kindText switch
        {
            "point" => SceneLightKind.Point,
            "spot" => SceneLightKind.Spot,
            _ => throw f.Bad("kind", $"\"{kindText}\" is not a light kind: point or spot"),
        };
        string whenText = f.Text("when");
        var when = whenText switch
        {
            "always" => SceneLightWhen.Always,
            "night" => SceneLightWhen.Night,
            "indoor" => SceneLightWhen.Indoor,
            _ => throw f.Bad("when", $"\"{whenText}\" is not one of always, night, indoor"),
        };
        var direction = Vector3.Zero;
        float outer = 0, inner = 0;
        if (kind == SceneLightKind.Spot)
        {
            direction = f.Vector("dir");
            if (direction.Length() < 1e-6f) throw f.Bad("dir", "a spot's direction must not be zero");
            direction = Vector3.Normalize(direction);
            outer = (float)f.Between("outer", 0.1, 180);
            inner = f.Has("inner") ? (float)f.Between("inner", 0, outer) : outer;
        }
        var color = f.Vector("color");
        if (color.X < 0 || color.Y < 0 || color.Z < 0) throw f.Bad("color", "red, green and blue must be 0 or more");
        return new SceneLight(kind, f.Vector("pos"), direction, (float)f.Positive("range"), outer, inner, color, (float)f.NotNegative("intensity"), when,
            f.OptionalText("moves"), f.OptionalText("switchGroup"));
    }

    private static List<JsonFields> Shaped(JsonFields root, bool shaped) =>
        root.Objects("interactables", optional: true).FindAll(f => f.Has("shape") == shaped);

    private static List<SceneAmendment> Amends(JsonFields root) =>
        Shaped(root, false).ConvertAll(f => new SceneAmendment(f.Text("id"), f.OptionalText("action"), f.OptionalText("title"),
            f.OptionalText("text"), f.OptionalText("moves"), f.OptionalText("place")));

    private static SceneInteractable ReadInteractable(JsonFields f)
    {
        string shapeText = f.Text("shape");
        var shape = shapeText switch
        {
            "box" => RayShapeKind.Box,
            "cylinder" => RayShapeKind.Cylinder,
            _ => throw f.Bad("shape", $"\"{shapeText}\" is not a shape: box or cylinder"),
        };
        var size = f.Vector("size");
        if (!(size.X > 0 && size.Y > 0 && size.Z > 0)) throw f.Bad("size", "every extent must be above 0");
        if (shape == RayShapeKind.Cylinder && Math.Abs(size.X - size.Y) > 0.001f)
            throw f.Bad("size", "a cylinder's size is [diameter, diameter, height]");
        return new SceneInteractable(f.Text("id"), shape, f.Vector("pos"), size, Yaw(f))
        {
            Action = f.OptionalText("action"), Title = f.OptionalText("title"), Text = f.OptionalText("text"),
            Moves = f.OptionalText("moves"), Place = f.OptionalText("place"),
        };
    }

    private static SceneCart ReadCart(JsonFields f)
    {
        string? bay = f.OptionalText("bay");
        Vector3? position = f.Has("pos") ? f.Vector("pos") : null;
        if ((bay == null) == (position == null)) throw f.Bad("bay", "a cart stands either in a bay (\"row-index\") or at a position (pos and yaw)");
        var replaces = new List<string>();
        if (f.Has("replaces"))
            foreach (var item in f.Array("replaces").EnumerateArray())
            {
                if (item.ValueKind != System.Text.Json.JsonValueKind.String) throw f.Bad("replaces", "a list of static object ids");
                replaces.Add(item.GetString()!);
            }
        return new SceneCart(f.Text("id"), f.Text("craft"), bay, position, position == null ? 0 : Yaw(f), f.OptionalText("colour") ?? "white", replaces);
    }

    private static ScenePlace ReadPlace(JsonFields f) => new(f.Text("id"), f.Text("title"), f.Vector("pos"), Yaw(f));

    private static SceneCollider ReadCollider(JsonFields f)
    {
        var position = f.Vector("pos");
        var (centre, radius) = ReadSphere(f, position);
        var (moves, pivot) = ReadMoves(f);
        return new SceneCollider(f.Text("object"), f.Text("zone"), position, Yaw(f), centre, radius, moves, pivot);
    }

    private static float Yaw(JsonFields f) => (float)(f.Number("yaw") * Math.PI / 180);

    /// <summary>"sphere": a radius around pos, or [x, y, z, radius].</summary>
    private static (Vector3 Centre, float Radius) ReadSphere(JsonFields f, Vector3 position)
    {
        var value = f.Get("sphere");
        if (value.ValueKind == System.Text.Json.JsonValueKind.Number) return (position, (float)f.Positive("sphere"));
        if (value.ValueKind != System.Text.Json.JsonValueKind.Array || value.GetArrayLength() != 4)
            throw f.Bad("sphere", "expected a radius or [x, y, z, radius], got " + JsonFields.Describe(value));
        double[] sphere = f.Numbers("sphere", 4);
        if (!(sphere[3] > 0)) throw f.Bad("sphere", "the radius must be above 0");
        return (new Vector3((float)sphere[0], (float)sphere[1], (float)sphere[2]), (float)sphere[3]);
    }

    private static (string? Moves, Vector3 Pivot) ReadMoves(JsonFields f)
    {
        string? moves = f.OptionalText("moves");
        return moves == null ? (null, Vector3.Zero) : (moves, f.Vector("pivot"));
    }

    private static List<T> Unique<T>(List<T> items, Func<T, string> id, string list, string file)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < items.Count; i++)
            if (!seen.Add(id(items[i])))
                throw new SiteDataException(file, $"{list}[{i}].id", $"\"{id(items[i])}\" is used twice");
        return items;
    }
}
