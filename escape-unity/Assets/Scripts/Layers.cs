using UnityEngine;

namespace Escape
{
    /// <summary>Physics layers (named in Project Settings > Tags and Layers by the scene builder).</summary>
    public static class Layers
    {
        public const int Default = 0;   // buildings and other static walls
        public const int Player = 8;
        public const int Police = 9;
        public const int Traffic = 10;
        public const int Debris = 11;
        public const int Flying = 12;   // an airborne player: collides with nothing
        public const int Ghost = 13;    // a jumping or cloaked player: hits walls, passes through cars

        public static readonly int WallMask = 1 << Default;
        public static readonly int CarMask = (1 << Player) | (1 << Police) | (1 << Traffic);

        /// <summary>Debris lands on its own invisible floor and walls, never on cars.</summary>
        public static void ConfigureCollisions()
        {
            Physics.IgnoreLayerCollision(Debris, Player);
            Physics.IgnoreLayerCollision(Debris, Police);
            Physics.IgnoreLayerCollision(Debris, Traffic);
            foreach (int other in new[] { Player, Police, Traffic, Debris, Ghost })
                Physics.IgnoreLayerCollision(Ghost, other);
            for (int layer = 0; layer < 32; layer++)
                Physics.IgnoreLayerCollision(Flying, layer);
        }
    }
}
