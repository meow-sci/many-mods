using MeowSci.Ui;

namespace MeowSci.RockyMcRockFaceLib;

/// <summary>What the ring panels (this one and Bloomin' Onion) say about a chosen rock mesh.</summary>
public static class RockyUi
{
    /// <summary>One line with a LOD mesh's triangle count, amber or red when it is a heavy one. An index count of 0 means
    /// the mesh was not converted yet.</summary>
    public static void MeshCost(int lod, int indexCount)
    {
        int triangles = indexCount / 3;
        if (triangles == 0) ConsoleUi.Hint($"LOD {lod}: size unknown until applied");
        else if (triangles > 10000) ConsoleUi.Error($"LOD {lod}: {triangles:N0} triangles, very heavy");
        else if (triangles > 3000) ConsoleUi.Warning($"LOD {lod}: {triangles:N0} triangles, heavy");
        else ConsoleUi.Hint($"LOD {lod}: {triangles:N0} triangles");
    }
}
