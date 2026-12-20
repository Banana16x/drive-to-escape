using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Stunt hoops: a big steel ring on two posts just past some of the jump ramps, right where a
    /// jump carries you. Fly through it for a bonus. After dark the rings are set alight - rings of
    /// fire - and are worth more than double.
    /// </summary>
    public class FireRings : MonoBehaviour
    {
        const int Count = 8, Segments = 18;
        const float Along = 11f, Height = 3.9f, Radius = 2.6f, Rearm = 4f;
        public const int DayBonus = 100, NightBonus = 250;

        class Ring
        {
            public Vector3 Centre, Dir;
            public float LastAlong = -1f, Ready;
            public MeshRenderer[] Hoop;
        }

        readonly List<Ring> _rings = new();
        Material _steel, _hot;
        bool _lit;

        public int RingCount => _rings.Count;
        public bool Lit => _lit;
        public Vector3 Centre(int i) => _rings[i].Centre;
        public Vector3 Direction(int i) => _rings[i].Dir;
        /// <summary>Where each hoop stands on the ground (so nothing else is built there).</summary>
        public IEnumerable<Vector3> Feet { get { foreach (var r in _rings) yield return new Vector3(r.Centre.x, 0f, r.Centre.z); } }
        /// <summary>How far past the ramp the ring stands, and how high its middle is.</summary>
        public static float Distance => Along;
        public static float MiddleHeight => Height;

        /// <summary>ramps: every jump ramp with its launch direction. taken: spots that already have something floating there (sky cash).</summary>
        public void Init(IReadOnlyList<(Vector3 pos, Vector3 dir)> ramps, IEnumerable<Vector3> taken, World world, int seed)
        {
            _steel = Materials.For(Palette.Hex("8A8F98"));
            _hot = Materials.Emissive(Palette.Hex("FF7A1A"), 2.6f);
            var busy = new List<Vector3>();
            if (taken != null)
                busy.AddRange(taken);
            var rng = new System.Random(seed ^ 0xF1AE);
            var order = new List<(Vector3 pos, Vector3 dir)>(ramps);
            for (int i = order.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            foreach (var (pos, dir) in order)
            {
                if (_rings.Count >= Count)
                    break;
                var foot = new Vector3(pos.x, 0f, pos.z) + dir * Along;
                // On the lot, clear of the road: a ramp near the edge would put the posts in a traffic lane.
                var across = Vector3.Cross(Vector3.up, dir);
                bool InLot(Vector3 p) => world.TileAt(World.TileOf(p)) == Tile.Lot;
                if (!InLot(foot + dir * 2f) || !InLot(foot - across * (Radius + 0.5f)) || !InLot(foot + across * (Radius + 0.5f)))
                    continue;
                if (World.IsBlocked(foot, 3.2f) || world.IsWater(foot) || world.NearRail(foot, 6f) || world.NearScenery(foot, Radius + 0.5f)
                    || busy.Exists(b => Vector3.Distance(new Vector3(b.x, 0f, b.z), foot) < 6f)
                    || _rings.Exists(r => Vector3.Distance(r.Centre, foot) < 120f))
                    continue;
                _rings.Add(Build(foot, dir));
            }
        }

        Ring Build(Vector3 foot, Vector3 dir)
        {
            var ring = new Ring { Centre = foot + Vector3.up * Height, Dir = dir, Hoop = new MeshRenderer[Segments] };
            var root = new GameObject("StuntRing").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(ring.Centre, Quaternion.LookRotation(dir));
            float seg = 2f * Mathf.PI * Radius / Segments;
            for (int i = 0; i < Segments; i++)
            {
                float a = i * Mathf.PI * 2f / Segments;
                var go = Part(root, new Vector3(Mathf.Cos(a) * Radius, Mathf.Sin(a) * Radius, 0f), new Vector3(seg + 0.06f, 0.34f, 0.34f), _steel);
                go.transform.localRotation = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg + 90f);
                ring.Hoop[i] = go.GetComponent<MeshRenderer>();
            }
            // Two posts up to the sides of the hoop.
            foreach (float x in new[] { -Radius, Radius })
                Part(root, new Vector3(x, -Height * 0.5f, 0f), new Vector3(0.3f, Height, 0.3f), _steel);
            return ring;
        }

        static GameObject Part(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        /// <summary>One frame. Returns how many rings the car has just flown through (see Lit for which bonus).</summary>
        public int Tick(float dt, PlayerCar car)
        {
            // Lit at nightfall, put out in the morning.
            bool lit = DayNight.Night > 0.5f;
            if (lit != _lit)
            {
                _lit = lit;
                foreach (var r in _rings)
                    foreach (var h in r.Hoop)
                        h.sharedMaterial = lit ? _hot : _steel;
            }
            int through = 0;
            Vector3 player = car != null ? car.transform.position : Vector3.zero;
            foreach (var r in _rings)
            {
                if (car == null)
                    continue;
                var rel = player - r.Centre;
                float along = Vector3.Dot(rel, r.Dir);
                if (_lit && rel.sqrMagnitude < 90f * 90f && Random.value < dt * 26f)
                {
                    // Flames licking round the hoop (only the ones near enough to see).
                    float a = Random.Range(0f, Mathf.PI * 2f);
                    var side = Vector3.Cross(Vector3.up, r.Dir);
                    Effects.Fire(r.Centre + (side * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a)) * Radius, Vector3.up * 1.5f, 1, 0.9f);
                }
                // Through the hoop: in the air, crossing its plane the right way, inside the ring.
                if (car.Hopping && r.LastAlong < 0f && along >= 0f && along - r.LastAlong < 6f && Time.time > r.Ready)
                {
                    float across = Vector3.Dot(rel, Vector3.Cross(Vector3.up, r.Dir));
                    float up = car.Altitude + 0.8f - Height;              // the middle of the car against the middle of the ring
                    if (across * across + up * up < (Radius - 0.5f) * (Radius - 0.5f))
                    {
                        r.Ready = Time.time + Rearm;
                        Effects.Sparkle(r.Centre, _lit ? Palette.Hex("FF7A1A") : Palette.Accent, 40, 3f, r.Dir * 6f);
                        through++;
                    }
                }
                r.LastAlong = along;
            }
            return through;
        }
    }
}
