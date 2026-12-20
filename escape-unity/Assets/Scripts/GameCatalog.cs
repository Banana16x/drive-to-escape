using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The game's editable content as one asset (Resources/GameCatalog): every
    /// vehicle, skin and quest template. Edit it in the Inspector to rebalance
    /// prices and stats without touching code. "Escape > Content > Write Catalog
    /// From Code Defaults" creates or resets it; if it's missing, the game uses
    /// the defaults in GameData.
    /// </summary>
    [CreateAssetMenu(fileName = "GameCatalog", menuName = "Escape/Game Catalog")]
    public class GameCatalog : ScriptableObject
    {
        public const string ResourcePath = "GameCatalog";

        public VehicleDef[] vehicles = System.Array.Empty<VehicleDef>();
        public SkinDef[] skins = System.Array.Empty<SkinDef>();
        public QuestDef[] quests = System.Array.Empty<QuestDef>();

        public bool IsUsable => vehicles is { Length: > 0 } && skins is { Length: > 0 } && quests is { Length: >= Progress.ActiveQuests };
    }
}
