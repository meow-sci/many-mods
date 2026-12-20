using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

internal static partial class AgentCommands
{
    [AgentCommand("rover.bodies", Summary = "Inventory the loaded system's bodies and find a gently sloping dry surface for native rover launch tests.")]
    internal static string Bodies()
    {
        CelestialSystem system = Universe.CurrentSystem ?? throw new InvalidOperationException("load a system first");
        var bodies = new JsonArray();
        foreach (Astronomical item in system.All.OfType<Astronomical>())
        {
            if (item is not IParentBody parent) continue;
            var body = new JsonObject { ["id"] = item.Id, ["type"] = item.GetType().Name };
            if (item is not Celestial celestial)
                body["excluded"] = item is StellarBody ? "stellar body" : "no celestial surface";
            else
            {
                body["meanRadius"] = celestial.MeanRadius;
                body["gravity"] = parent.Mu / (celestial.MeanRadius * celestial.MeanRadius);
                body["sphereOfInfluence"] = Round(celestial.SphereOfInfluence, 4);
                body["hasHeightmap"] = celestial.HasTerrainHeightmap;
                body["heightmapCollection"] = celestial.BodyTemplate.HeightmapCollection?.Ref;
                // The stock AtmosphericBody type includes rocky worlds with atmospheres, e.g. Earth and Io.
                // Only exclude the four known stock gas/ice giants; absent heightmaps alone still have native sphere terrain.
                body["excluded"] = system.Id == "Sol" && item.Id is "Jupiter" or "Saturn" or "Uranus" or "Neptune"
                    ? "gas or ice giant" : null;
                if (body["excluded"] == null)
                {
                    JsonObject? site = GentleSurface(celestial);
                    body["site"] = site;
                    if (site != null) body["nativeLaunch"] = NativeLaunchProbe(celestial, site);
                    // The dense gas on Venus can buoy a light rover. Survey a high, gentle surface as well.
                    if (system.Id == "Sol" && item.Id == "Venus") body["highSite"] = GentleSurface(celestial, high: true);
                    // No gravitational field or sphere of influence exists for massless stock placeholders, and the
                    // native orbit initializer divides by Mu. Probe its orbit without inserting bad state into the game.
                    if (!(parent.Mu > 0)) body["excluded"] = "zero mass: no gravity or native gravitational sphere of influence";
                }
            }
            bodies.Add(body);
        }
        return new JsonObject { ["system"] = system.Id, ["bodies"] = bodies }.ToJsonString();
    }

    private static JsonObject NativeLaunchProbe(Celestial body, JsonObject site)
    {
        double radius = body.MeanRadius + site["height"]!.GetValue<double>();
        bool inside = body.SphereOfInfluence > radius;
        try
        {
            // The same native initializer as vehicle.spawn, with a finite rover-sized box. The real craft is built in
            // the scenario. This probe never adds a vehicle, including on a body's physically undefined orbit.
            var launch = Vehicle.GetInitialKinematicStateForLocation(body, Universe.GetElapsedTime(),
                site["latitude"]!.GetValue<int>(), site["longitude"]!.GetValue<int>(), new double3(-0.5, -1, -1.5),
                new double3(0.5, 1, 1.5), double3.Zero, new byte4(255, 255, 255, 255));
            Orbit orbit = launch.Orbit;
            return new JsonObject { ["insideSoi"] = inside, ["eccentricity"] = Round(orbit.Eccentricity, 8),
                ["periapsis"] = Round(orbit.Periapsis, 4), ["finiteElements"] = double.IsFinite(orbit.Eccentricity) && double.IsFinite(orbit.Periapsis) };
        }
        catch (Exception error)
        {
            return new JsonObject { ["insideSoi"] = inside, ["finiteElements"] = false, ["error"] = error.GetType().Name + ": " + error.Message };
        }
    }

    // Survey deterministic points. Score the height changes over a rover-sized neighbourhood and a short driving lane.
    // The native launch chooses the actual attitude and altitude. Flat spherical bodies need the same check as heightmaps.
    private static JsonObject? GentleSurface(Celestial body, bool high = false)
    {
        double ocean = body.GetOceanReference() is { } water ? (double)water.Level + 20 : double.NegativeInfinity;
        double best = double.PositiveInfinity;
        JsonObject? site = null;
        int latStep = high ? 5 : 20, lonStep = high ? 10 : 30;
        int limit = high ? 80 : 60;
        for (int lat = -limit; lat <= limit; lat += latStep)
        for (int lon = -180; lon < 180; lon += lonStep)
        {
            double3 up = body.GetDirCcfFromLatLon(lat, lon);
            double3 east = double3.Cross(double3.UnitZ, up).Normalized();
            double3 north = double3.Cross(up, east);
            double height = body.GetTerrainHeightFromDirCcf(up);
            if (!double.IsFinite(height) || height < ocean) continue;
            double radius = body.MeanRadius + height;
            double grade = 0;
            foreach (double metres in new[] { 2d, 12d })
            foreach (double3 direction in new[] { east, -east, north, -north })
            {
                double h = body.GetTerrainHeightFromDirCcf((up * radius + direction * metres).Normalized());
                if (!double.IsFinite(h) || h < ocean) grade = double.PositiveInfinity;
                else grade = Math.Max(grade, Math.Abs(h - height) / metres);
            }
            if (high && grade > Math.Tan(3 * Math.PI / 180)) continue;
            double score = high ? -height : grade;
            if (score >= best) continue;
            best = score;
            site = new JsonObject
            {
                ["latitude"] = lat, ["longitude"] = lon, ["height"] = height,
                ["slopeDegrees"] = Math.Atan(grade) * 180 / Math.PI,
            };
        }
        return site;
    }
}
