#if UNITY_EDITOR
using System.IO;
using UnityEditor;

// Local generated resource. Regenerate when code or authored relief changes, not on every domain reload.
internal static class IslandGridBake
{
    static readonly string[] Inputs =
    {
        "Assets/Scripts/Core/IslandTerrainStreamer.cs", "Assets/Scripts/Core/River.cs",
        "Assets/Scripts/Core/GameBootstrap.cs", "Assets/Scripts/Core/ForestField.cs",
        "Assets/Scripts/Core/IslandDistrictBuilder.cs", "Assets/Resources/Real/Ranges.bytes"
    };

    internal static void Prepare(string directory)
    {
        string path=directory+"/IslandGrid.bytes";
        var stamp=new System.Text.StringBuilder(UnityEngine.Application.unityVersion);
        foreach (string input in Inputs) stamp.Append(AssetDatabase.GetAssetDependencyHash(input).ToString());
        const string marker="Library/WarZoneIslandGrid.stamp";
        string signature=stamp.ToString();
        if (File.Exists(marker) && File.Exists(path) && File.ReadAllText(marker)==signature) return;
        var bytes=WarZone.IslandTerrainStreamer.BakeHorizon();
        if (bytes==null) return;
        File.WriteAllBytes(path,bytes);
        AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
        File.WriteAllText(marker,signature);
    }
}
#endif
