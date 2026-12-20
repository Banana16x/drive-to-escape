using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The art is generated in code and cached in static dictionaries. This project
    /// enters Play mode without a domain reload, so those statics outlive the
    /// meshes and materials they point to (Unity destroys objects made in Play mode
    /// when it stops, and unloads unused ones when it starts). Clearing the caches
    /// at the start of every play session, and before tests, keeps them honest.
    /// </summary>
    public static class ArtCaches
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset()
        {
            Materials.ResetCaches();
            VoxelArt.ResetCache();
            VoxelProps.ResetCache();
            StreetProps.ResetCache();
            Hazards.ResetCache();
            UiSprites.ResetCache();
            PoliceCar.All.Clear();
            PoliceCar.ResetPursuit();
            PlayerCar.GodMode = false;
        }
    }
}
