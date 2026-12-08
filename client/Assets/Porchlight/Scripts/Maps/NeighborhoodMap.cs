using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Porchlight.Client.Maps
{
    /// <summary>
    /// Marks a scene as a neighborhood map. One per map scene, usually on
    /// its root object. The scene's name is the map's name: the server
    /// stores it for each neighborhood and tells the client which scene to
    /// load.
    ///
    /// The map holds what never changes between neighborhoods that share
    /// it: the ground, streets, scenery, lighting, and a <see cref="PlotMarker"/>
    /// for every plot. Saving the scene exports its gameplay data to
    /// maps/&lt;SceneName&gt;.json for the server (see MapExporter).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NeighborhoodMap : MonoBehaviour
    {
        [Serializable]
        public sealed class Street
        {
            [Tooltip("The street's number on this map. Plots name their street by it. Never renumber a street once players live on it.")]
            public int id = 1;
            [Tooltip("The name a new neighborhood gives this street. Each neighborhood keeps its own name, so changing this only affects new ones.")]
            public string defaultName = "Elm Street";
        }

        public List<Street> streets = new List<Street> { new Street() };

        [Header("Walkable area")]
        [Tooltip("Centre of the area players can walk in. The server keeps players inside it.")]
        public Vector3 walkableCenter;
        public Vector2 walkableSize = new Vector2(40f, 40f);

        /// <summary>The map's name: its scene's name.</summary>
        public string MapName => gameObject.scene.name;

        /// <summary>The walkable area as a world rectangle: x, z, width, depth.</summary>
        public UnityEngine.Rect Walkable => new UnityEngine.Rect(
            walkableCenter.x - walkableSize.x * 0.5f, walkableCenter.z - walkableSize.y * 0.5f, walkableSize.x, walkableSize.y);

        public List<PlotMarker> Plots() => FindAll<PlotMarker>(gameObject.scene);
        public List<ShopMarker> Shops() => FindAll<ShopMarker>(gameObject.scene);
        public List<SolidProp> Solids() => FindAll<SolidProp>(gameObject.scene);
        public List<BuildingMarker> Buildings() => FindAll<BuildingMarker>(gameObject.scene);

        /// <summary>The marker for a town building by its ID, or null.</summary>
        public BuildingMarker FindBuilding(string id)
        {
            foreach (var b in Buildings())
                if (b.buildingId == id) return b;
            return null;
        }

        /// <summary>The marker for the plot at an address, or null.</summary>
        public PlotMarker FindPlot(int street, int house)
        {
            foreach (var p in Plots())
                if (p.street == street && p.house == house) return p;
            return null;
        }

        /// <summary>The map in a scene, or null if the scene isn't a map.</summary>
        public static NeighborhoodMap In(Scene scene)
        {
            var all = FindAll<NeighborhoodMap>(scene);
            return all.Count > 0 ? all[0] : null;
        }

        /// <summary>Every component of a type in a scene, inactive ones included.</summary>
        public static List<T> FindAll<T>(Scene scene) where T : Component
        {
            var found = new List<T>();
            if (!scene.IsValid() || !scene.isLoaded) return found;
            foreach (var root in scene.GetRootGameObjects())
                found.AddRange(root.GetComponentsInChildren<T>(true));
            return found;
        }

        void OnDrawGizmos()
        {
            var r = Walkable;
            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.6f);
            Gizmos.DrawWireCube(new Vector3(r.center.x, walkableCenter.y, r.center.y), new Vector3(r.width, 0.01f, r.height));
        }
    }
}
