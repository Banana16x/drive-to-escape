using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Speed zones: a few marked stretches of straight road. Two glowing lines across the road time
    /// you between them, and the faster your average speed the better the medal - bronze, silver or
    /// gold. Either direction counts; each zone needs 20 s to reset.
    /// </summary>
    public class SpeedZones : MonoBehaviour
    {
        const int Count = 4;
        const float Length = 40f, HalfRoad = 8f, Reset = 20f;
        public const float KmhPerUnit = 5.5f;                       // the same scale as the speedometer
        public const int BronzeKmh = 150, SilverKmh = 185, GoldKmh = 220;
        public static readonly int[] Bonus = { 0, 100, 200, 400 };
        public static readonly string[] MedalNames = { "", "BRONZE", "SILVER", "GOLD" };

        /// <summary>0 none, 1 bronze, 2 silver, 3 gold.</summary>
        public static int Medal(float kmh) => kmh >= GoldKmh ? 3 : kmh >= SilverKmh ? 2 : kmh >= BronzeKmh ? 1 : 0;

        /// <summary>The average speed for a zone crossed in this many seconds.</summary>
        public static float AverageKmh(float seconds) => seconds <= 0f ? 0f : Length / seconds * KmhPerUnit;

        class Zone
        {
            public Vector3 Mid, Dir;
            public int EnteredFrom;          // -1 / +1: which end the timed run came in at (0 = no run on)
            public float EnteredAt, ReadyAt, LastAlong;
            public bool WasInside, WasOnRoad;
            public TextMeshPro[] Boards;
            public Transform[] BoardRoots;
            public Material Line;
        }

        readonly List<Zone> _zones = new();
        public int ZoneCount => _zones.Count;
        public IEnumerable<Vector3> Positions { get { foreach (var z in _zones) yield return z.Mid; } }
        public Vector3 Mid(int i) => _zones[i].Mid;
        public Vector3 Direction(int i) => _zones[i].Dir;
        public static float ZoneLength => Length;

        /// <summary>The player has just finished a timed run: average km/h and the medal (0-3).</summary>
        public event System.Action<int, int> Clocked;

        /// <summary>Seeded from the world, so a daily challenge's map always has the same zones.</summary>
        public void Init(World world, int seed, Vector3 keepClearOf)
        {
            var rng = new System.Random(seed ^ 0x5EED20);
            for (int tries = 0; tries < 600 && _zones.Count < Count; tries++)
            {
                int bx = rng.Next(1, World.BlocksPerSide), by = rng.Next(1, World.BlocksPerSide);
                bool alongX = rng.Next(2) == 0;
                var first = alongX ? new Vector2Int(bx * World.Block + 1, by * World.Block) : new Vector2Int(bx * World.Block, by * World.Block + 1);
                var step = alongX ? Vector2Int.right : Vector2Int.up;
                bool ok = true;
                for (int k = 0; k < World.Block - 1 && ok; k++)
                {
                    var t = first + step * k;
                    ok = world.TileAt(t) == Tile.Road && !world.IsBridge(t) && !world.NearRail(World.TileCenter(t), 12f);
                }
                if (!ok)
                    continue;
                var mid = World.TileCenter(first + step);                      // the middle tile of the three
                mid.y = 0f;
                if (world.DistrictAt(mid) == District.Water || Vector3.Distance(mid, keepClearOf) < 80f
                    || _zones.Exists(z => Vector3.Distance(z.Mid, mid) < 250f))
                    continue;
                bool roadworks = false;
                foreach (var site in Steamrollers.Centres)
                    roadworks |= Vector3.Distance(new Vector3(site.x, 0f, site.z), mid) < 60f;
                if (roadworks)
                    continue;                                                  // not down a coned-off street
                _zones.Add(Build(mid, new Vector3(step.x, 0f, step.y)));
            }
        }

        Zone Build(Vector3 mid, Vector3 dir)
        {
            var zone = new Zone { Mid = mid, Dir = dir, Boards = new TextMeshPro[2], BoardRoots = new Transform[2] };
            var side = Vector3.Cross(Vector3.up, dir);
            zone.Line = Materials.Glow(new Color(0.2f, 0.95f, 1f, 0.85f));
            var post = Materials.Emissive(Palette.NeonCyan, 2f);
            var dark = Materials.For(Palette.Hex("15161C"));
            for (int e = 0; e < 2; e++)
            {
                float sign = e == 0 ? -1f : 1f;
                var at = mid + dir * (sign * Length * 0.5f);
                // The timing line across the road, a chequered edge and a glowing post either side.
                Part(at + Vector3.up * 0.04f, new Vector3(0.7f, 0.03f, HalfRoad * 2f), zone.Line, Quaternion.LookRotation(side));
                for (int c = -7; c <= 7; c += 2)
                    Part(at + dir * (sign * 0.75f) + side * (c + 0.5f) + Vector3.up * 0.04f, new Vector3(1f, 0.03f, 0.5f), Materials.For(Palette.White), Quaternion.LookRotation(dir));
                foreach (float s in new[] { -1f, 1f })
                    Part(at + side * (s * (HalfRoad + 0.8f)) + Vector3.up * 1.6f, new Vector3(0.3f, 3.2f, 0.3f), post, Quaternion.identity);
                // A sign beside the road showing the targets, then your speed.
                var root = new GameObject("SpeedBoard").transform;
                root.SetParent(transform, false);
                root.position = at + side * (HalfRoad + 2.4f) * (e == 0 ? 1f : -1f) + Vector3.up * 5.8f;
                var back = Part(Vector3.zero, new Vector3(11.4f, 4.4f, 0.2f), dark, Quaternion.identity);
                back.transform.SetParent(root, false);
                back.transform.localPosition = Vector3.zero;
                Part(root.position + Vector3.down * 4f, new Vector3(0.3f, 3.6f, 0.3f), dark, Quaternion.identity);
                var text = new GameObject("Text").AddComponent<TextMeshPro>();
                text.transform.SetParent(root, false);
                text.transform.localPosition = new Vector3(0f, 0f, -0.14f);
                if (Hud.Font != null)
                    text.font = Hud.Font;
                text.fontSize = 13f;
                text.alignment = TextAlignmentOptions.Center;
                text.textWrappingMode = TextWrappingModes.NoWrap;
                text.overflowMode = TextOverflowModes.Overflow;
                text.rectTransform.sizeDelta = new Vector2(11.2f, 4.2f);
                text.color = Palette.NeonCyan;
                zone.Boards[e] = text;
                zone.BoardRoots[e] = root;
            }
            Show(zone, Idle);
            return zone;
        }

        static readonly string Idle = $"SPEED ZONE\n<size=70%>{BronzeKmh} / {SilverKmh} / {GoldKmh} KM/H</size>";

        static void Show(Zone z, string text)
        {
            foreach (var b in z.Boards)
                b.text = text;
        }

        GameObject Part(Vector3 pos, Vector3 size, Material mat, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        void OnDestroy()
        {
            foreach (var z in _zones)
                if (z.Line != null)
                    Destroy(z.Line);
        }

        void LateUpdate()
        {
            // The signs always face the camera, so the numbers read straight.
            var cam = Camera.main;
            if (cam == null)
                return;
            var rot = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
            foreach (var z in _zones)
                foreach (var r in z.BoardRoots)
                    r.rotation = rot;
        }

        PlayerCar _lastCar;
        int _lastTeleports;

        public void Tick(PlayerCar car)
        {
            float now = Time.time;
            // A different car, or one that has just teleported (blink, time jump, respawn): no timed run survives
            // that, and its first frame can't count as crossing a line.
            bool jumped = car != _lastCar || car != null && car.TeleportCount != _lastTeleports;
            _lastCar = car;
            _lastTeleports = car != null ? car.TeleportCount : 0;
            foreach (var z in _zones)
            {
                // Ready again: the board goes back to the targets and the lines glow.
                bool ready = now >= z.ReadyAt;
                var c = z.Line.color;
                c.a = ready ? 0.6f + 0.25f * Mathf.Sin(now * 5f) : 0.15f;
                z.Line.color = c;
                if (ready && z.ReadyAt > 0f && z.EnteredFrom == 0)
                {
                    z.ReadyAt = 0f;
                    Show(z, Idle);
                }
                if (car == null || car.Flying)
                {
                    if (z.EnteredFrom != 0)
                        Show(z, Idle);                          // got out or took off mid-run: it's off
                    z.EnteredFrom = 0;
                    z.WasInside = z.WasOnRoad = false;
                    z.LastAlong = 0f;
                    continue;
                }
                var rel = car.transform.position - z.Mid;
                float along = Vector3.Dot(rel, z.Dir), across = Vector3.Dot(rel, Vector3.Cross(Vector3.up, z.Dir));
                bool onRoad = Mathf.Abs(across) < HalfRoad + 1f;
                bool inside = onRoad && Mathf.Abs(along) < Length * 0.5f;
                if (jumped)
                {
                    if (z.EnteredFrom != 0)
                        Show(z, Idle);
                    z.EnteredFrom = 0;
                    z.WasInside = inside;
                    z.WasOnRoad = onRoad;
                    z.LastAlong = along;
                    continue;
                }
                if (inside && !z.WasInside && ready)
                {
                    // Over a line and into the zone: the clock starts (only if it was the line, not the kerb).
                    int from = along < 0f ? -1 : 1;
                    if (z.WasOnRoad && Mathf.Abs(z.LastAlong) >= Length * 0.5f && Mathf.Sign(z.LastAlong) == from)
                    {
                        z.EnteredFrom = from;
                        z.EnteredAt = now;
                        Show(z, "GO!");
                    }
                }
                else if (!inside && z.WasInside && z.EnteredFrom != 0)
                {
                    // Out again: over the far line it counts, anywhere else the run is off.
                    bool farLine = onRoad && Mathf.Sign(along) == -z.EnteredFrom;
                    if (farLine)
                    {
                        int kmh = Mathf.RoundToInt(AverageKmh(now - z.EnteredAt));
                        int medal = Medal(kmh);
                        Show(z, medal > 0 ? $"{kmh} KM/H\n<size=70%>{MedalNames[medal]}!</size>" : $"{kmh} KM/H\n<size=70%>TOO SLOW</size>");
                        z.ReadyAt = now + Reset;
                        Clocked?.Invoke(kmh, medal);
                    }
                    else
                        Show(z, Idle);
                    z.EnteredFrom = 0;
                }
                z.WasInside = inside;
                z.WasOnRoad = onRoad;
                z.LastAlong = along;
            }
        }
    }
}
