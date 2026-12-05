using System.IO;
using System.Text;
using Porchlight.Client.Maps;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Porchlight.Editor
{
    /// <summary>
    /// Writes a neighborhood map scene's gameplay data to maps/&lt;SceneName&gt;.json
    /// at the top of the repository, where the server reads it. Runs every
    /// time a map scene is saved, and from Porchlight > Export Neighborhood Maps.
    /// Commit the JSON with the scene.
    /// </summary>
    [InitializeOnLoad]
    static class MapExporter
    {
        static MapExporter()
        {
            EditorSceneManager.sceneSaved += scene =>
            {
                var map = NeighborhoodMap.In(scene);
                if (map != null) Export(map);
            };
        }

        /// <summary>The repository's maps/ folder.</summary>
        public static string Folder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "maps"));

        [MenuItem("Porchlight/Export Neighborhood Maps")]
        static void ExportOpen()
        {
            var any = false;
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var map = NeighborhoodMap.In(SceneManager.GetSceneAt(i));
                if (map == null) continue;
                any = true;
                Export(map);
            }
            if (!any) Debug.LogWarning("No open scene has a NeighborhoodMap to export.");
        }

        /// <summary>Exports one map. Returns false and logs why if the map has problems.</summary>
        public static bool Export(NeighborhoodMap map)
        {
            var problems = MapData.Problems(map);
            if (problems.Count > 0)
            {
                foreach (var p in problems) Debug.LogError($"Map {map.MapName}: {p}", map);
                Debug.LogError($"Map {map.MapName} was not exported. Fix the problems above and save again.", map);
                return false;
            }
            var json = MapData.ToJson(map);
            var path = Path.Combine(Folder, map.MapName + ".json");
            if (File.Exists(path) && File.ReadAllText(path).Replace("\r\n", "\n") == json) return true;
            Directory.CreateDirectory(Folder);
            File.WriteAllText(path, json, new UTF8Encoding(false));
            Debug.Log($"Exported map {map.MapName} ({map.Plots().Count} plots) to maps/{map.MapName}.json, version {MapData.Version(json)}. " +
                      "Restart the server to use it.", map);
            return true;
        }
    }
}
