using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Toll plazas across two long streets: a booth on each kerb, a roof over the road, and a striped
    /// barrier arm reaching in from each side. The arms lift for the traffic and for anyone who rolls up
    /// slowly - go through one at speed and it snaps off ("TOLL DODGED"), to be put back a minute later.
    /// Nothing stands in the road itself: the booths are on the pavement. Placed from the map's seed.
    /// </summary>
    public class TollBooths : MonoBehaviour
    {
        public const int Plazas = 2, DodgeBonus = 75;
        public const float SmashSpeed = 8f, ArmLength = 7.35f, PutBackAfter = 60f, MinApart = 200f;
        // The booths are slim and stand between the traffic (its outer edge is 6.75 m out) and the line people walk
        // along the pavement (9.5 m out).
        const float KerbOut = 8.2f, BoothWidth = 1.2f, ArmHeight = 1.15f, RoofHeight = 5.6f, LiftSpeed = 220f;

        enum ArmState { Down, Gone }

        class Arm
        {
            public Transform Pivot;          // on the kerb side; the arm reaches from here to the middle of the road
            public Vector3 Root, Along, Reach;      // where the pivot is, the way the road runs, and unit vector from pivot to tip
            public ArmState State;
            public float Angle, Back, LastAlong, Check;
            public bool Wanted;              // something is waiting to be let through
            public bool Tracking;
        }

        class Flying
        {
            public Transform T;
            public Vector3 Velocity, Spin;
            public float Age;
        }

        readonly List<Arm> _arms = new();
        readonly List<Flying> _flying = new();
        readonly List<Vector3> _positions = new();
        static readonly Collider[] Hits = new Collider[12];

        public IReadOnlyList<Vector3> Positions => _positions;
        public int ArmsDown { get { int n = 0; foreach (var a in _arms) if (a.State == ArmState.Down) n++; return n; } }
        public int ArmsTotal => _arms.Count;
        public int Smashes { get; private set; }

        /// <summary>The player has gone through a lowered arm at speed.</summary>
        public event System.Action Smashed;

        /// <summary>
        /// Where the plazas go: the middle tile of a straight stretch of road (not a bridge, not by the railway), far
        /// from the start, from each other and from everything in avoid. along: the way the road runs. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 along)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x70117011);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var tiles = new List<Vector2Int>();
            for (int y = 2; y < World.MapTiles - 2; y++)
                for (int x = 2; x < World.MapTiles - 2; x++)
                {
                    bool eastWest = y % World.Block == 0, northSouth = x % World.Block == 0;
                    if (eastWest == northSouth)
                        continue;
                    // The middle of the three tiles between two junctions.
                    if ((eastWest ? x : y) % World.Block != World.Block / 2)
                        continue;
                    var t = new Vector2Int(x, y);
                    var step = eastWest ? Vector2Int.right : Vector2Int.up;
                    if (world.TileAt(t) != Tile.Road || world.TileAt(t + step) != Tile.Road || world.TileAt(t - step) != Tile.Road
                        || world.IsBridge(t) || world.IsBridge(t + step) || world.IsBridge(t - step))
                        continue;
                    var c = World.TileCenter(t);
                    var district = world.DistrictAt(c);
                    if (district == District.Water || district == District.Desert || world.NearRail(c, 12f) || world.IsWater(c, 12f)
                        || Vector3.Distance(c, start) < 90f || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 90f))
                        continue;
                    // Room for a booth on each kerb.
                    var side = eastWest ? Vector3.forward : Vector3.right;
                    if (World.IsBlocked(c + side * KerbOut, 1.3f) || World.IsBlocked(c - side * KerbOut, 1.3f))
                        continue;
                    tiles.Add(t);
                }
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
            var spots = new List<(Vector3, Vector3)>();
            foreach (var t in tiles)
            {
                if (spots.Count >= Plazas)
                    break;
                var c = World.TileCenter(t);
                if (spots.Exists(s => Vector3.Distance(s.Item1, c) < MinApart))
                    continue;
                spots.Add((c, t.y % World.Block == 0 ? Vector3.right : Vector3.forward));
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            foreach (var (at, along) in Place(world, seed, start, avoid))
            {
                world.ClearScenery(at, 11f);
                Build(at, along);
                _positions.Add(at);
            }
        }

        void Build(Vector3 at, Vector3 along)
        {
            var side = Vector3.Cross(Vector3.up, along);
            var root = new GameObject("TollPlaza");
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(at, Quaternion.LookRotation(along));
            root.layer = World.WallLayer;
            var wall = Materials.For(Palette.Hex("E8E2D0"));
            var blue = Materials.For(Palette.Hex("2F6FD8"));
            var gold = Materials.For(Palette.Hex("F2C230"));
            var dark = Materials.For(Palette.Hex("2A2C33"));
            foreach (float x in new[] { -1f, 1f })
            {
                // A booth on the kerb (solid), with a window band and a pillar up to the roof.
                var local = new Vector3(x * KerbOut, 0f, 0f);
                Part(root.transform, PrimitiveType.Cube, local + Vector3.up * 1.4f, new Vector3(BoothWidth, 2.6f, 2.6f), wall, Quaternion.identity);
                Part(root.transform, PrimitiveType.Cube, local + new Vector3(-x * 0.03f, 1.9f, 0f), new Vector3(BoothWidth + 0.02f, 0.7f, 2.2f), dark, Quaternion.identity);
                Part(root.transform, PrimitiveType.Cube, local + Vector3.up * 4.1f, new Vector3(0.5f, 2.8f, 0.5f), wall, Quaternion.identity);
                var box = root.AddComponent<BoxCollider>();
                box.center = local + Vector3.up * 1.3f;
                box.size = new Vector3(BoothWidth, 2.6f, 2.6f);
            }
            // The roof over the road, with a gold edge - and TOLL written on top, the right way up for the camera.
            Part(root.transform, PrimitiveType.Cube, Vector3.up * RoofHeight, new Vector3(KerbOut * 2f + 2.4f, 0.35f, 4.6f), blue, Quaternion.identity);
            foreach (float z in new[] { -1f, 1f })
                Part(root.transform, PrimitiveType.Cube, new Vector3(0f, RoofHeight, z * 2.35f), new Vector3(KerbOut * 2f + 2.5f, 0.42f, 0.25f), gold, Quaternion.identity);
            var cam = Camera.main;
            var up = cam != null ? cam.transform.up : Vector3.forward;
            up.y = 0f;
            if (up.sqrMagnitude < 0.01f)
                up = Vector3.forward;
            var text = new GameObject("Text").AddComponent<TextMeshPro>();
            text.transform.SetParent(root.transform, false);
            text.transform.position = at + Vector3.up * (RoofHeight + 0.22f);
            text.transform.rotation = Quaternion.LookRotation(Vector3.down, up.normalized);
            if (Hud.Font != null)
                text.font = Hud.Font;
            text.text = "TOLL";
            text.fontSize = 30f;
            text.color = Palette.White;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.rectTransform.sizeDelta = new Vector2(14f, 4f);

            // The arms: one from each kerb to the middle of the road.
            foreach (float x in new[] { -1f, 1f })
            {
                var arm = new Arm
                {
                    Root = at + side * (x * (KerbOut - BoothWidth * 0.5f - 0.1f)) + Vector3.up * ArmHeight,
                    Along = along,
                    Reach = -side * x,
                };
                _arms.Add(arm);
                MakeArm(arm);
            }
        }

        /// <summary>A fresh arm on its pivot: red and white stripes, a counterweight at the kerb end.</summary>
        void MakeArm(Arm arm)
        {
            var pivot = new GameObject("TollArm").transform;
            pivot.SetParent(transform, false);
            pivot.SetPositionAndRotation(arm.Root, Quaternion.LookRotation(arm.Reach));       // local +z runs out along the arm
            var red = Materials.For(Palette.Hex("D8322A"));
            var white = Materials.For(Palette.White);
            const int stripes = 8;
            for (int i = 0; i < stripes; i++)
                Part(pivot, PrimitiveType.Cube, new Vector3(0f, 0f, (i + 0.5f) * ArmLength / stripes), new Vector3(0.22f, 0.22f, ArmLength / stripes), i % 2 == 0 ? red : white, Quaternion.identity);
            Part(pivot, PrimitiveType.Cube, new Vector3(0f, 0f, -0.45f), new Vector3(0.5f, 0.5f, 0.7f), Materials.For(Palette.Hex("2A2C33")), Quaternion.identity);
            arm.Pivot = pivot;
            arm.State = ArmState.Down;
            arm.Angle = 0f;
            arm.Tracking = false;
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, Quaternion rot)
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
        }

        /// <summary>How far p is along the road past the arm (negative before it), and how far out along the arm from its pivot.</summary>
        static void Relative(Arm arm, Vector3 p, out float along, out float out_)
        {
            var rel = p - arm.Root;
            along = Vector3.Dot(rel, arm.Along);
            out_ = Vector3.Dot(rel, arm.Reach);
        }

        public void Tick(float dt, PlayerCar car)
        {
            UpdateFlying(dt);
            var player = car != null ? car.transform.position : Vector3.positiveInfinity;
            foreach (var arm in _arms)
            {
                float far = car != null ? (new Vector2(arm.Root.x - player.x, arm.Root.z - player.z)).magnitude : 9999f;
                if (arm.State == ArmState.Gone)
                {
                    // Put back once a minute has passed and the player is not there to watch it pop into place.
                    if (Time.time >= arm.Back && far > 45f)
                        MakeArm(arm);
                    continue;
                }
                if (far > 140f)
                    continue;                                   // nobody near: leave it be

                // Does anything want letting through? Traffic and police always; the player only at a crawl.
                if ((arm.Check -= dt) <= 0f)
                {
                    arm.Check = 0.15f;
                    arm.Wanted = false;
                    var mid = arm.Root + arm.Reach * (ArmLength * 0.5f);
                    int n = Physics.OverlapSphereNonAlloc(mid, ArmLength * 0.5f + 3.5f, Hits, Layers.CarMask, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < n && !arm.Wanted; i++)
                    {
                        var body = Hits[i].attachedRigidbody;
                        if (body == null)
                            continue;
                        Relative(arm, body.position, out float along, out float reach);
                        if (reach < -0.5f || reach > ArmLength + 1f || Mathf.Abs(along) > 7.5f)
                            continue;
                        bool isPlayer = car != null && body == car.Rb;
                        arm.Wanted = !isPlayer || car.Speed < SmashSpeed;
                    }
                }
                arm.Angle = Mathf.MoveTowards(arm.Angle, arm.Wanted ? 80f : 0f, LiftSpeed * dt);
                arm.Pivot.rotation = Quaternion.AngleAxis(-arm.Angle, arm.Along * Vector3.Dot(Vector3.Cross(Vector3.up, arm.Reach), arm.Along) ) * Quaternion.LookRotation(arm.Reach);

                // The player going through it?
                if (car == null || car.Flying || car.Hidden || car.Altitude > 1.2f)
                {
                    arm.Tracking = false;
                    continue;
                }
                Relative(arm, player, out float pAlong, out float pReach);
                bool inLane = pReach > -1.2f && pReach < ArmLength + 0.8f;
                if (arm.Tracking && inLane && pAlong * arm.LastAlong <= 0f && Mathf.Abs(pAlong - arm.LastAlong) < 6f && arm.Angle < 45f && car.Speed >= SmashSpeed)
                {
                    Snap(arm, car);
                    continue;
                }
                arm.Tracking = inLane && Mathf.Abs(pAlong) < 12f;
                arm.LastAlong = pAlong;
            }
        }

        /// <summary>The arm comes off its pivot and cartwheels away down the road.</summary>
        void Snap(Arm arm, PlayerCar car)
        {
            var v = car.Velocity;
            v.y = 0f;
            _flying.Add(new Flying
            {
                T = arm.Pivot,
                Velocity = v * 0.8f + Vector3.up * 7f + arm.Reach * Random.Range(-2f, 2f),
                Spin = new Vector3(Random.Range(-400f, 400f), Random.Range(300f, 700f), Random.Range(-400f, 400f)),
            });
            arm.Pivot = null;
            arm.State = ArmState.Gone;
            arm.Back = Time.time + PutBackAfter;
            arm.Tracking = false;
            Smashes++;
            Effects.Debris(car.transform.position + Vector3.up, Palette.Hex("D8322A"), 10, v * 0.3f + Vector3.up * 4f);
            Sound.Play(Sfx.Impact, car.transform.position, 0.9f, 1.3f);
            Effects.Shake(0.25f);
            Smashed?.Invoke();
        }

        void UpdateFlying(float dt)
        {
            for (int i = _flying.Count - 1; i >= 0; i--)
            {
                var f = _flying[i];
                f.Age += dt;
                f.Velocity += Vector3.down * (18f * dt);
                f.T.position += f.Velocity * dt;
                f.T.Rotate(f.Spin * dt, Space.Self);
                if (f.T.position.y < 0.2f && f.Velocity.y < 0f)
                {
                    // It clatters along the ground and comes to rest.
                    f.Velocity = new Vector3(f.Velocity.x * 0.5f, -f.Velocity.y * 0.3f, f.Velocity.z * 0.5f);
                    f.Spin *= 0.4f;
                    var p = f.T.position;
                    p.y = 0.2f;
                    f.T.position = p;
                }
                if (f.Age > 4f)
                {
                    Destroy(f.T.gameObject);
                    _flying.RemoveAt(i);
                }
            }
        }
    }
}
