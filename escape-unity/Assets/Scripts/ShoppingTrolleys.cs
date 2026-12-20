using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Runaway shopping trolleys downtown: wire trolleys that have got away from somebody and are rolling
    /// along the gutter, wobbling. Drive through one and it goes flying in bits (a few points and a tick
    /// on the combo); a police car scatters them too. They only exist near the player, on straight
    /// downtown streets, and are gone at the next corner.
    /// </summary>
    public class ShoppingTrolleys : MonoBehaviour
    {
        public const int Max = 6, Bonus = 10;
        const float SpawnEvery = 1.4f, FarAway = 115f, Lifetime = 26f, GutterOut = 7.5f;

        class Trolley
        {
            public Transform T;
            public Vector3 Along;
            public float Speed, Age, Phase;
        }

        World _world;
        readonly List<Trolley> _trolleys = new();
        float _spawn;

        public int Count => _trolleys.Count;
        public int Smashes { get; private set; }

        /// <summary>The player has driven through one (where).</summary>
        public event System.Action<Vector3> Smashed;

        public void Init(World world) => _world = world;

        /// <summary>A straight stretch of downtown street (no junction, no bridge).</summary>
        bool Straight(Vector3 p, out Vector3 along)
        {
            var t = World.TileOf(p);
            bool eastWest = t.y % World.Block == 0, northSouth = t.x % World.Block == 0;
            along = eastWest ? Vector3.right : Vector3.forward;
            return eastWest != northSouth && _world.TileAt(t) == Tile.Road && !_world.IsBridge(t) && _world.DistrictAt(p) == District.Downtown
                   && !_world.NearRail(p, 6f);
        }

        /// <summary>For tests: one appears in the gutter beside this spot on a road (if it is a straight downtown street).</summary>
        public bool DebugSpawnAt(Vector3 road, float side = 1f, float direction = 1f)
        {
            if (!Straight(road, out var along))
                return false;
            Add(Gutter(road, along, side), along * direction);
            return true;
        }

        static Vector3 Gutter(Vector3 road, Vector3 along, float side)
        {
            var centre = World.TileCenter(World.TileOf(road));
            var across = Vector3.Cross(Vector3.up, along);
            // Keep where it is along the street, snap it out to the kerb.
            return centre + along * Vector3.Dot(road - centre, along) + across * (side * GutterOut);
        }

        void Add(Vector3 at, Vector3 along)
        {
            var root = new GameObject("Trolley").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(new Vector3(at.x, 0.15f, at.z), Quaternion.LookRotation(along));
            root.localScale = Vector3.one * 1.6f;                // (drawn large - a real trolley is a speck from up here)
            var wire = Materials.For(Palette.Hex("C9D1DB"));
            var red = Materials.For(Palette.Hex("D8322A"));
            var dark = Materials.For(Palette.Hex("2A2C33"));
            // A wire basket (its four sides and floor as thin slabs), a red handle, four little wheels, something in it.
            Part(root, new Vector3(0f, 0.45f, 0f), new Vector3(0.75f, 0.06f, 1.2f), wire);
            foreach (float x in new[] { -1f, 1f })
                Part(root, new Vector3(x * 0.37f, 0.8f, 0f), new Vector3(0.05f, 0.7f, 1.2f), wire);
            Part(root, new Vector3(0f, 0.8f, 0.6f), new Vector3(0.75f, 0.7f, 0.05f), wire);
            Part(root, new Vector3(0f, 0.8f, -0.6f), new Vector3(0.75f, 0.7f, 0.05f), wire);
            Part(root, new Vector3(0f, 1.25f, -0.75f), new Vector3(0.85f, 0.09f, 0.09f), red);
            foreach (float x in new[] { -1f, 1f })
                foreach (float z in new[] { -1f, 1f })
                    Part(root, new Vector3(x * 0.32f, 0.12f, z * 0.5f), new Vector3(0.1f, 0.22f, 0.22f), dark);
            var goods = new[] { Palette.Hex("F2A230"), Palette.Hex("6BFF7A"), Palette.Hex("4AA8FF"), Palette.Hex("FF6B4A") };
            Part(root, new Vector3(Random.Range(-0.12f, 0.12f), 0.72f, Random.Range(-0.3f, 0.3f)), new Vector3(0.45f, 0.45f, 0.5f), Materials.For(goods[Random.Range(0, goods.Length)]));
            _trolleys.Add(new Trolley { T = root, Along = along, Speed = Random.Range(3f, 6.5f), Phase = Random.Range(0f, 6f) });
        }

        static void Part(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void Remove(int i, bool smashed, Vector3 push)
        {
            var t = _trolleys[i];
            if (smashed)
            {
                Effects.Debris(t.T.position + Vector3.up * 0.8f, Palette.Hex("C9D1DB"), 10, push * 0.5f + Vector3.up * 5f);
                Effects.Sparkle(t.T.position + Vector3.up, Palette.Hex("F2A230"), 6, 2f, Vector3.up * 3f);
                Sound.Play(Sfx.Impact, t.T.position, 0.6f, 1.6f);
            }
            Destroy(t.T.gameObject);
            _trolleys.RemoveAt(i);
        }

        static bool Touching(Vector3 a, Vector3 b, float r)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return dx * dx + dz * dz < r * r;
        }

        public void Tick(float dt, PlayerCar car, Vector3 player, IReadOnlyList<PoliceCar> police)
        {
            // New ones turn up in the gutter of a street near the player - downtown only.
            if ((_spawn -= dt) <= 0f)
            {
                _spawn = SpawnEvery;
                if (_trolleys.Count < Max && _world.DistrictAt(player) == District.Downtown)
                {
                    var road = _world.RandomRoadPositionNear(player, 38f, 85f);
                    if (road != null && Straight(road.Value, out var along))
                    {
                        float side = Random.value < 0.5f ? -1f : 1f;
                        var at = Gutter(road.Value, along, side);
                        // It rolls away from the nearer corner, so it has most of the street ahead of it (one that set
                        // off towards a corner a few metres away was gone a second after it appeared).
                        var tile = World.TileOf(at);
                        int inBlock = (tile.y % World.Block == 0 ? tile.x : tile.y) % World.Block;
                        float way = inBlock == 1 ? 1f : inBlock == World.Block - 1 ? -1f : Random.value < 0.5f ? -1f : 1f;
                        if (!World.IsBlocked(at, 0.7f) && !_trolleys.Exists(t => Touching(t.T.position, at, 9f)))
                            Add(at, along * way);
                    }
                }
            }
            for (int i = _trolleys.Count - 1; i >= 0; i--)
            {
                var t = _trolleys[i];
                t.Age += dt;
                // Rolling along the gutter with a wobble, one wheel fluttering.
                var p = t.T.position + t.Along * (t.Speed * dt);
                t.T.position = p;
                t.T.rotation = Quaternion.LookRotation(t.Along) * Quaternion.Euler(0f, Mathf.Sin(t.Age * 5f + t.Phase) * 7f, Mathf.Sin(t.Age * 11f + t.Phase) * 2f);
                // At the corner, off downtown, into something solid, or just too far off: gone.
                if (t.Age > Lifetime || !Touching(p, player, FarAway))
                {
                    Remove(i, false, Vector3.zero);             // (out of sight: it just goes)
                    continue;
                }
                if (!Straight(p, out _) || World.IsBlocked(p + t.Along * 0.8f, 0.5f))
                {
                    Remove(i, true, t.Along * t.Speed);         // into the kerb at the corner, or into something solid: it comes apart
                    continue;
                }
                if (car != null && !car.Flying && !car.Hidden && car.Altitude < 1.2f && car.Speed > 2f && Touching(p, car.transform.position, 1.9f))
                {
                    Smashes++;
                    var at = new Vector3(p.x, 0f, p.z);
                    Remove(i, true, car.Velocity);
                    Smashed?.Invoke(at);
                    continue;
                }
                if (police != null)
                    foreach (var cop in police)
                        if (cop != null && !cop.Flies && cop.Speed > 2f && Touching(p, cop.transform.position, 1.9f))
                        {
                            Remove(i, true, cop.Velocity);
                            break;
                        }
            }
        }
    }
}
