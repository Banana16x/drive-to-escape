using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Steam manholes on the downtown streets. Every so often one rattles, hisses for a moment and then
    /// blows: the cover flies up on a column of steam. A car that is on it when it goes is popped into
    /// the air (points for the player, a spin-out for a police car). Where they are and when they blow
    /// come from the map's seed, so a daily is the same for everyone.
    /// </summary>
    public class SteamManholes : MonoBehaviour
    {
        public const int Count = 16, PopBonus = 50;
        public const float Radius = 1.9f, Warning = 1.6f, BlowTime = 1.1f, MinGap = 13f, MaxGap = 24f, MinSpacing = 34f;
        const float HopHeight = 3.4f, HopTime = 0.95f, ShowWithin = 95f;

        enum Phase { Quiet, Rattle, Blowing }

        class Hole
        {
            public Vector3 At;
            public Transform Cover;
            public Phase Phase;
            public float Timer, Puff;
            public bool Popped;            // the player has already been thrown by this blow
            public System.Random Rng;
        }

        readonly List<Hole> _holes = new();

        public IEnumerable<Vector3> Positions
        {
            get
            {
                foreach (var h in _holes)
                    yield return h.At;
            }
        }
        public int Total => _holes.Count;
        public int Blows { get; private set; }

        /// <summary>The player's car has been popped into the air.</summary>
        public event System.Action Popped;
        /// <summary>A police car has been caught by one.</summary>
        public event System.Action<PoliceCar> CopBlown;

        /// <summary>
        /// The manholes for this map: straight downtown streets (no junctions, bridges or level crossings), one lane
        /// off the centre line, well apart from each other and from keepClearOf. Seeded.
        /// </summary>
        public static List<Vector3> Place(World world, int seed, Vector3 keepClearOf)
        {
            var rng = new System.Random(seed ^ 0x57EA11);
            var spots = new List<Vector3>();
            var tiles = new List<Vector2Int>();
            for (int y = 1; y < World.MapTiles - 1; y++)
                for (int x = 1; x < World.MapTiles - 1; x++)
                {
                    var t = new Vector2Int(x, y);
                    bool eastWest = y % World.Block == 0, northSouth = x % World.Block == 0;
                    if (eastWest == northSouth || world.TileAt(t) != Tile.Road || world.IsBridge(t))
                        continue;
                    var c = World.TileCenter(t);
                    if (world.DistrictAt(c) != District.Downtown || world.NearRail(c, 8f) || world.IsWater(c, 4f)
                        || Vector3.Distance(c, keepClearOf) < 40f)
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
                if (spots.Count >= Count)
                    break;
                bool eastWest = t.y % World.Block == 0;
                float lane = (rng.Next(2) == 0 ? -1f : 1f) * (rng.Next(2) == 0 ? 1.8f : 5.4f);
                float along = ((float)rng.NextDouble() - 0.5f) * (World.TileSize - 5f);
                var p = World.TileCenter(t) + (eastWest ? new Vector3(along, 0f, lane) : new Vector3(lane, 0f, along));
                if (spots.Exists(s => Vector3.Distance(s, p) < MinSpacing))
                    continue;
                spots.Add(p);
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 keepClearOf)
        {
            var steel = Materials.For(Palette.Hex("4A4D55"));
            var rim = Materials.For(Palette.Hex("2A2C33"));
            var mark = Materials.For(Palette.Hex("8A8F98"));
            int n = 0;
            foreach (var at in Place(world, seed, keepClearOf))
            {
                var rng = new System.Random(seed * 31 + n++);
                var root = new GameObject("Manhole").transform;
                root.SetParent(transform, false);
                root.position = at;
                Part(root, PrimitiveType.Cylinder, Vector3.up * 0.03f, new Vector3(2.3f, 0.02f, 2.3f), rim);      // the dark ring in the road
                var cover = new GameObject("Cover").transform;
                cover.SetParent(root, false);
                cover.localPosition = Vector3.up * 0.06f;
                Part(cover, PrimitiveType.Cylinder, Vector3.zero, new Vector3(1.9f, 0.04f, 1.9f), steel);
                Part(cover, PrimitiveType.Cube, Vector3.up * 0.05f, new Vector3(1.3f, 0.02f, 0.16f), mark);
                Part(cover, PrimitiveType.Cube, Vector3.up * 0.05f, new Vector3(0.16f, 0.02f, 1.3f), mark);
                _holes.Add(new Hole { At = at, Cover = cover, Rng = rng, Timer = Mathf.Lerp(4f, MaxGap, (float)rng.NextDouble()) });
            }
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static bool On(Vector3 hole, Vector3 p) => new Vector2(hole.x - p.x, hole.z - p.z).sqrMagnitude < Radius * Radius;

        /// <summary>For tests: the manhole nearest p starts rattling now. Returns where it is.</summary>
        public Vector3? DebugBlowNearest(Vector3 p)
        {
            Hole best = null;
            foreach (var h in _holes)
                if (h.Phase == Phase.Quiet && (best == null || (h.At - p).sqrMagnitude < (best.At - p).sqrMagnitude))
                    best = h;
            if (best == null)
                return null;
            best.Timer = 0f;
            return best.At;
        }

        // --- Steam: white puffs that rise, swell and thin out (a small pool of spheres sharing one material) ---

        class Puff
        {
            public Transform T;
            public float Age, Life, Rise, Size;
        }

        readonly List<Puff> _puffs = new();
        readonly Stack<Transform> _spare = new();
        Material _steam;

        void Steam(Vector3 at, float rise, float size, float life)
        {
            if (_puffs.Count >= 70)
                return;
            if (_steam == null)
                _steam = Materials.Glow(new Color(1f, 1f, 1f, 0.55f));
            Transform t;
            if (_spare.Count > 0)
            {
                t = _spare.Pop();
                t.gameObject.SetActive(true);
            }
            else
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(transform, false);
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = _steam;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                t = go.transform;
            }
            t.position = at;
            t.localScale = Vector3.one * size * 0.35f;
            _puffs.Add(new Puff { T = t, Life = life, Rise = rise, Size = size });
        }

        void UpdateSteam(float dt)
        {
            for (int i = _puffs.Count - 1; i >= 0; i--)
            {
                var p = _puffs[i];
                p.Age += dt;
                float k = p.Age / p.Life;
                if (k >= 1f)
                {
                    p.T.gameObject.SetActive(false);
                    _spare.Push(p.T);
                    _puffs.RemoveAt(i);
                    continue;
                }
                p.T.position += Vector3.up * (p.Rise * (1f - 0.6f * k) * dt);
                p.T.localScale = Vector3.one * (p.Size * (0.35f + 0.65f * k) * (k > 0.7f ? (1f - k) / 0.3f : 1f));
            }
        }

        void OnDestroy()
        {
            if (_steam != null)
                Destroy(_steam);
        }

        /// <summary>eye: where the player is (in a car or on foot) - steam and sound are only made near there.</summary>
        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3 eye)
        {
            UpdateSteam(dt);
            foreach (var h in _holes)
            {
                h.Timer -= dt;
                bool near = new Vector2(h.At.x - eye.x, h.At.z - eye.z).sqrMagnitude < ShowWithin * ShowWithin;
                switch (h.Phase)
                {
                    case Phase.Quiet:
                        if (h.Timer <= 0f)
                        {
                            h.Phase = Phase.Rattle;
                            h.Timer = Warning;
                            if (near)
                                Sound.Play(Sfx.BlowOff, h.At, 0.5f, 0.6f);
                        }
                        break;

                    case Phase.Rattle:
                        // The cover jumps about and wisps of steam leak out round it.
                        h.Cover.localPosition = Vector3.up * (0.06f + Mathf.Abs(Mathf.Sin(Time.time * 38f)) * 0.09f);
                        h.Cover.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 31f) * 5f, 0f, Mathf.Cos(Time.time * 27f) * 5f);
                        if (near && (h.Puff -= dt) <= 0f)
                        {
                            h.Puff = 0.09f;
                            Steam(h.At + new Vector3(Mathf.Sin(Time.time * 9f), 0f, Mathf.Cos(Time.time * 9f)) * 0.9f, 1.8f, 0.8f, 0.6f);
                        }
                        if (h.Timer <= 0f)
                        {
                            h.Phase = Phase.Blowing;
                            h.Timer = BlowTime;
                            h.Popped = false;
                            Blows++;
                            if (near)
                            {
                                Sound.Play(Sfx.BlowOff, h.At, 1f, 0.9f);
                                Sound.Play(Sfx.Thud, h.At, 0.8f, 1.3f);
                            }
                            // A police car sitting on it gets the lot.
                            if (police != null)
                                foreach (var cop in police)
                                    if (cop != null && !cop.IsWrecked && !cop.Flies && On(h.At, cop.transform.position))
                                    {
                                        var away = cop.transform.position - h.At;
                                        away.y = 0f;
                                        cop.Knock((away.sqrMagnitude > 0.05f ? away.normalized : cop.transform.right) * 9f, 1.5f);
                                        CopBlown?.Invoke(cop);
                                    }
                        }
                        break;

                    case Phase.Blowing:
                    {
                        // The cover rides up on the steam and drops back.
                        float k = 1f - Mathf.Clamp01(h.Timer / BlowTime);
                        h.Cover.localPosition = Vector3.up * (0.06f + 4f * k * (1f - k) * 6f);
                        h.Cover.localRotation = Quaternion.Euler(k * 540f, 0f, k * 200f);
                        if (near && (h.Puff -= dt) <= 0f && k < 0.75f)
                        {
                            h.Puff = 0.045f;
                            Steam(h.At + new Vector3(Random.Range(-0.4f, 0.4f), 0.2f, Random.Range(-0.4f, 0.4f)), Random.Range(8f, 12f), Random.Range(1.6f, 2.4f), 0.85f);
                        }
                        // The player on it during the first half of the blast is thrown up (once per blast).
                        if (!h.Popped && k < 0.5f && car != null && !car.Flying && !car.Hopping && !car.IsBoatHull && !car.Hidden && On(h.At, car.transform.position))
                        {
                            h.Popped = true;
                            car.Hop(HopHeight, HopTime);
                            Effects.Shake(0.4f);
                            Popped?.Invoke();
                        }
                        if (h.Timer <= 0f)
                        {
                            h.Phase = Phase.Quiet;
                            h.Timer = Mathf.Lerp(MinGap, MaxGap, (float)h.Rng.NextDouble());
                            h.Cover.localPosition = Vector3.up * 0.06f;
                            h.Cover.localRotation = Quaternion.identity;
                        }
                        break;
                    }
                }
            }
        }
    }
}
