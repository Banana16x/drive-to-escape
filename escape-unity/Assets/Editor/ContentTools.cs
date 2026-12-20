using System.IO;
using UnityEditor;
using UnityEngine;

namespace Escape.EditorTools
{
    /// <summary>Editor menu: write the content catalogue asset and check it for mistakes.</summary>
    public static class ContentTools
    {
        const string AssetPath = "Assets/Resources/GameCatalog.asset";

        [MenuItem("Escape/Content/Write Catalog From Code Defaults")]
        public static void WriteCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<GameCatalog>(AssetPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<GameCatalog>();
                Directory.CreateDirectory(Path.GetDirectoryName(AssetPath));
                AssetDatabase.CreateAsset(catalog, AssetPath);
            }
            catalog.vehicles = GameData.DefaultVehicles;
            catalog.skins = GameData.DefaultSkins;
            catalog.quests = GameData.DefaultQuests;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            GameData.ReloadCatalog();
            Debug.Log($"Escape: wrote {AssetPath} ({catalog.vehicles.Length} vehicles, {catalog.skins.Length} skins, {catalog.quests.Length} quests).");
        }

        [MenuItem("Escape/Content/Validate Content")]
        public static bool Validate()
        {
            GameData.ReloadCatalog();
            var problems = GameData.Validate(GameData.Vehicles, GameData.Skins, GameData.Quests);
            problems.AddRange(GameModes.Validate());
            foreach (var p in problems)
                Debug.LogError("Escape content: " + p);
            if (problems.Count == 0)
                Debug.Log($"Escape content OK: {GameData.Vehicles.Length} vehicles, {GameData.Skins.Length} skins, {GameData.Quests.Length} quests.");
            return problems.Count == 0;
        }
    }
}
