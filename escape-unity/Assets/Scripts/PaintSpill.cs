using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A paint lorry has gone over on a downtown street and left three great puddles across the lanes on
    /// its side of the road - pink, blue and yellow. Drive through one and the tyres take the colour: for
    /// a few seconds the car lays two stripes of it down the road, and the first trip through each puddle
    /// is worth a little. The lorry on its side is solid. Seeded.
    /// </summary>
    public class PaintSpill : MonoBehaviour
    {
        public const int Puddles = 3, PaintBonus = 30;
        public const float PuddleRadius = 3f, PuddleGap = 8.5f, StripeTime = 6f;

        public static readonly Color[] Colours = { Palette.Hex("FF4FC8"), Palette.Hex("3FB6FF"), Palette.Hex("FFD83A") };

        class Puddle
        {
            public Vector3 At;
            public Color Colour;
            public bool Paid;
            public float Ready;
        }

        readonly List<Puddle> _puddles = new();
        PlayerCar _painted;
        Color _colour;
        float _until;

        public bool Exists { get; private set; }
        /// <summary>The middle puddle.</summary>
        public Vector3 Position { get; private set; }
        public Vector3 PuddleAt(int i) => _puddles[i].At;
        /// <summary>The player's tyres are laying paint right now.</summary>
        public bool Painting => _painted != null && Time.time < _until;

        /// <summary>The paint is washed off the tyres (a sprinkler): no more stripes. True if there was any.</summary>
        public bool WashOff()
        {
            bool was = Painting;
            _until = 0f;
            return was;
        }
        public Color CurrentColour => _colour;
        public int Dips { get; private set; }

        /// <summary>The player has driven through a puddle (its colour, and whether this puddle pays - the first time only).</summary>
        public event System.Action<Color, bool> Dipped;

        /// <summary>
        /// Where the spill is: the middle tile of a straight downtown street (not a bridge), far from the start and
        /// everything in avoid. at: the middle of the road. side: the side the lorry and the puddles are on. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 along, out Vector3 side)
        {
            var rng = new System.Random(seed ^ 0x09A1A7ED);
            at = default;
            along = Vector3.right;
            side = Vector3.forward;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var tiles = new List<Vector2Int>();
            for (int y = 2; y < World.MapTiles - 2; y++)
                for (int x = 2; x < World.MapTiles - 2; x++)
                {
                    bool eastWest = y % World.Block == 0, northSouth = x % World.Block == 0;
                    if (eastWest == northSouth || (eastWest ? x : y) % World.Block != World.Block / 2)
                        continue;
                    var t = new Vector2Int(x, y);
                    var step = eastWest ? Vector2Int.right : Vector2Int.up;
                    if (world.TileAt(t) != Tile.Road || world.TileAt(t + step) != Tile.Road || world.TileAt(t - step) != Tile.Road
                        || world.IsBridge(t) || world.IsBridge(t + step) || world.IsBridge(t - step))
                        continue;
                    var c = World.TileCenter(t);
                    if (world.DistrictAt(c) != District.Downtown || world.NearRail(c, 16f) || world.IsWater(c, 16f) || Vector3.Distance(c, start) < 70f
                        || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 45f))
                        continue;
                    tiles.Add(t);
                }
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
            foreach (var t in tiles)
            {
                var c = World.TileCenter(t);
                bool eastWest = t.y % World.Block == 0;
                var a = eastWest ? Vector3.right : Vector3.forward;
                var s = (eastWest ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                // Room on the kerb for the lorry.
                if (World.IsBlocked(c + s * 8.6f - a * (PuddleGap + 6f), 2.6f))
                    continue;
                at = c;
                along = a;
                side = s;
                return true;
            }
            return false;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, start, avoid, out var at, out var along, out var side))
                return;
            Position = at + side * 3.6f;
            for (int i = 0; i < Puddles; i++)
            {
                var p = at + side * 3.6f + along * ((i - 1) * PuddleGap);
                var colour = Colours[i % Colours.Length];
                _puddles.Add(new Puddle { At = p, Colour = colour });
                var mat = Materials.For(colour);
                // A puddle: one big disc and two smaller ones run into it.
                Disc(p, PuddleRadius, mat, 0.05f);
                Disc(p + along * 1.9f + side * 1.1f, PuddleRadius * 0.6f, mat, 0.052f);
                Disc(p - along * 1.6f - side * 1.4f, PuddleRadius * 0.5f, mat, 0.054f);
            }
            // The lorry, on its side on the kerb just short of the first puddle (solid), tins spilling out of the back.
            var lorry = new GameObject("PaintLorry");
            lorry.transform.SetParent(transform, false);
            lorry.transform.SetPositionAndRotation(at + side * 8.6f - along * (PuddleGap + 6f) + Vector3.up * 0.12f, Quaternion.LookRotation(along));
            lorry.layer = World.WallLayer;
            var body = lorry.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, 1.1f, 0f);
            body.size = new Vector3(2.3f, 2.2f, 6.4f);
            Box(lorry.transform, new Vector3(0f, 1.1f, -0.8f), new Vector3(2.2f, 2.2f, 4.6f), Materials.For(Palette.Hex("F4F4F4")));
            Box(lorry.transform, new Vector3(0f, 1.1f, 2.5f), new Vector3(2f, 2f, 1.7f), Materials.For(Palette.Hex("2F6FD8")));
            Box(lorry.transform, new Vector3(0f, 1.6f, 3.36f), new Vector3(1.7f, 0.8f, 0.06f), Materials.For(Palette.Hex("2A2C33")));
            for (int i = 0; i < 3; i++)
                Box(lorry.transform, new Vector3(0.02f, 0.5f + i * 0.6f, -0.8f), new Vector3(2.24f, 0.28f, 4.2f), Materials.For(Colours[i]));
            foreach (float z in new[] { -2.2f, 0.6f, 2.6f })
                Part(lorry.transform, PrimitiveType.Cylinder, new Vector3(1.15f, 1.1f + (z > 2f ? 0f : 0.55f), z), new Vector3(0.9f, 0.14f, 0.9f), Materials.For(Palette.Hex("1D1F26")), Quaternion.Euler(0f, 0f, 90f));
            for (int i = 0; i < 5; i++)
                Part(lorry.transform, PrimitiveType.Cylinder, new Vector3(-0.6f + i * 0.5f - 2f * (i % 2), 0.3f, -3.6f - i * 0.5f), new Vector3(0.5f, 0.28f, 0.5f), Materials.For(Colours[i % Colours.Length]), Quaternion.Euler(i % 2 == 0 ? 90f : 0f, i * 40f, 0f));
            Exists = true;
        }

        void Disc(Vector3 at, float radius, Material mat, float y)
        {
            var t = Part(transform, PrimitiveType.Cylinder, Vector3.zero, new Vector3(radius * 2f, 0.01f, radius * 2f), mat, Quaternion.identity);
            t.position = new Vector3(at.x, y, at.z);
        }

        static Transform Box(Transform parent, Vector3 local, Vector3 size, Material mat) => Part(parent, PrimitiveType.Cube, local, size, mat, Quaternion.identity);

        static Transform Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        public void Tick(float dt, PlayerCar car)
        {
            if (!Exists)
                return;
            bool grounded = car != null && !car.Flying && !car.Hopping && !car.Hidden && !car.IsBoatHull;
            // Wet tyres: two stripes of the colour from the rear wheels, for a few seconds.
            if (_painted != null)
            {
                if (car != _painted || Time.time >= _until)
                {
                    Effects.EndPaint(_painted);
                    _painted = null;
                }
                else if (grounded && car.Speed > 1f)
                {
                    float rearZ = car.Size.extents.z * 0.6f, halfTrack = Mathf.Min(car.Size.extents.x, 1.6f) * 0.75f;
                    var back = car.transform.position - car.transform.forward * rearZ;
                    Effects.Paint(car, back - car.transform.right * halfTrack, back + car.transform.right * halfTrack, _colour);
                }
                else
                    Effects.EndPaint(_painted);             // in the air: the stripes break off and pick up again on landing
            }
            if (!grounded)
                return;
            foreach (var p in _puddles)
            {
                float dx = p.At.x - car.transform.position.x, dz = p.At.z - car.transform.position.z;
                if (dx * dx + dz * dz > PuddleRadius * PuddleRadius || Time.time < p.Ready || car.Speed < 2f)
                    continue;
                p.Ready = Time.time + 1.5f;
                if (_painted != null)
                    Effects.EndPaint(_painted);
                _painted = car;
                _colour = p.Colour;
                _until = Time.time + StripeTime;
                Dips++;
                Effects.Sparkle(car.transform.position + Vector3.up * 0.4f, p.Colour, 24, 4f, Vector3.up * 3f);
                Effects.Debris(car.transform.position + Vector3.up * 0.3f, p.Colour, 8, car.Velocity * 0.2f + Vector3.up * 4f);
                Sound.Play(Sfx.Splash, p.At, 0.7f, 1.3f);
                bool pays = !p.Paid;
                p.Paid = true;
                Dipped?.Invoke(p.Colour, pays);
            }
        }
    }
}
