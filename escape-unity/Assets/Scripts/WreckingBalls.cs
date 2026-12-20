using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Demolition cranes in the industrial zone, each with a wrecking ball hanging over the
    /// road. Drive underneath and you knock it swinging along the street - it misses you but
    /// flattens whatever police car is right behind. Settles down after a while.
    /// </summary>
    public class WreckingBalls : MonoBehaviour
    {
        const int Count = 4;
        const float Height = 15f, Rope = 13.2f, Reeled = 8.5f, Omega = 1.7f, Amplitude = 55f, Decay = 7f, HitRadius = 2.8f;

        class Crane
        {
            public Vector3 Pivot, Along;
            public Transform Ball, Chain;
            public float Swing = -1f;       // seconds since set swinging (-1 = hanging still)
            public float Rearm;
            public bool Reeling;
            public float RopeLen = Reeled;    // reeled up high at rest; let out when it swings
        }

        readonly List<Crane> _cranes = new();
        public int CraneCount => _cranes.Count;

        public void Init(World world)
        {
            for (int tries = 0; tries < 400 && _cranes.Count < Count; tries++)
            {
                int bx = Random.Range(0, World.BlocksPerSide), by = Random.Range(0, World.BlocksPerSide);
                if (world.DistrictAt(World.BlockCenter(bx, by)) != District.Industrial)
                    continue;
                var tile = new Vector2Int(bx * World.Block + 2, by * World.Block);     // the middle of a straight stretch (road along x)
                var road = World.TileCenter(tile);
                road.y = 0f;
                var side = Random.value < 0.5f ? Vector3.forward : Vector3.back;
                var foot = road + side * 10.5f;
                if (world.TileAt(tile) != Tile.Road || world.IsBridge(tile) || World.IsBlocked(foot, 1.5f) || world.IsWater(foot)
                    || world.NearRail(road, 10f) || _cranes.Exists(c => Vector3.Distance(c.Pivot, road) < 80f))
                    continue;
                _cranes.Add(Build(road, foot, Vector3.right));
            }
        }

        Crane Build(Vector3 road, Vector3 foot, Vector3 along)
        {
            var crane = new Crane { Pivot = road + Vector3.up * Height, Along = along };
            var yellow = Palette.Hex("F2B230");
            var dir = (road - foot).normalized;
            // Mast, cab, jib out over the road and a counterweight behind.
            Part(PrimitiveType.Cube, foot + Vector3.up * (Height + 1f) * 0.5f, new Vector3(1f, Height + 1f, 1f), yellow);
            Part(PrimitiveType.Cube, foot + Vector3.up * (Height - 1f) - dir * 0.2f, new Vector3(1.6f, 1.4f, 1.6f), Palette.Hex("3A3D45"));
            var jibMid = (foot + road) * 0.5f + Vector3.up * (Height + 0.6f);
            Part(PrimitiveType.Cube, jibMid, new Vector3(0.7f, 0.7f, 0.7f) + Abs(dir) * (Vector3.Distance(foot, road) + 1.5f), yellow);
            Part(PrimitiveType.Cube, foot - dir * 2.5f + Vector3.up * (Height + 0.6f), new Vector3(1.8f, 1.2f, 1.8f), Palette.Hex("6E7076"));
            crane.Chain = Part(PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.12f, 1f, 0.12f), Palette.Hex("2A2C33")).transform;
            crane.Ball = Part(PrimitiveType.Sphere, Vector3.zero, Vector3.one * 2.4f, Palette.Hex("2A2C33")).transform;
            Place(crane, 0f);
            return crane;
        }

        GameObject Part(PrimitiveType type, Vector3 pos, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(c);
            return go;
        }

        static Vector3 Abs(Vector3 v) => new(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        static void Place(Crane c, float angleDeg)
        {
            float a = angleDeg * Mathf.Deg2Rad;
            var ball = c.Pivot + (c.Along * Mathf.Sin(a) - Vector3.up * Mathf.Cos(a)) * c.RopeLen;
            c.Ball.position = ball;
            c.Chain.position = (c.Pivot + ball) * 0.5f;
            c.Chain.rotation = Quaternion.FromToRotation(Vector3.up, c.Pivot - ball);
            c.Chain.localScale = new Vector3(0.12f, c.RopeLen * 0.5f, 0.12f);
        }

        /// <summary>One frame. Returns the police cars the ball has just smashed.</summary>
        public int Tick(float dt, PlayerCar car, IEnumerable<PoliceCar> police)
        {
            int smashed = 0;
            foreach (var c in _cranes)
            {
                c.Rearm -= dt;
                if (c.Reeling)
                {
                    // Winding the chain back up after a swing.
                    c.RopeLen = Mathf.MoveTowards(c.RopeLen, Reeled, 5f * dt);
                    Place(c, 0f);
                    if (c.RopeLen <= Reeled)
                    {
                        c.Reeling = false;
                        c.Rearm = 3f;
                    }
                    continue;
                }
                if (c.Swing < 0f)
                {
                    // Waiting: the car passing right under it knocks it swinging away from you.
                    if (car == null || car.Flying || car.Speed < 10f || c.Rearm > 0f)
                        continue;
                    var d = car.transform.position - c.Pivot;
                    d.y = 0f;
                    if (d.magnitude > 4f || Vector3.Dot(d, car.Velocity) <= 0f)
                        continue;                                 // only once you're through, so it swings into the space behind you
                    c.Swing = 0f;
                    c.Along = Vector3.Dot(car.Velocity, Vector3.right) >= 0f ? Vector3.left : Vector3.right;   // back towards whoever's following
                    Sound.Play(Sfx.ImpactHeavy, c.Ball.position, 0.7f, 0.5f);
                    continue;
                }
                c.Swing += dt;
                c.RopeLen = Mathf.MoveTowards(c.RopeLen, Rope, 18f * dt);   // drops down into its swing
                float amp = Amplitude * Mathf.Exp(-c.Swing / Decay);
                Place(c, amp * Mathf.Sin(c.Swing * Omega));
                if (amp < 3f)
                {
                    Place(c, 0f);
                    c.Swing = -1f;
                    c.Reeling = true;
                    continue;
                }
                if (c.Ball.position.y > 3.5f)
                    continue;
                foreach (var cop in police)
                {
                    if (cop == null || cop.IsWrecked || cop.Flies || cop.IsBoat)
                        continue;
                    var gap = cop.transform.position - c.Ball.position;
                    gap.y = 0f;
                    if (gap.magnitude > HitRadius)
                        continue;
                    var swingDir = c.Along * Mathf.Sign(Mathf.Cos(c.Swing * Omega));
                    cop.Knock(swingDir * 18f + Vector3.up * 2f, 999f);
                    Effects.Debris(cop.transform.position + Vector3.up, Palette.Hex("6E7076"), 16, swingDir * 8f + Vector3.up * 4f);
                    Sound.Play(Sfx.Explosion, cop.transform.position, 0.8f, 0.8f);
                    smashed++;
                }
            }
            return smashed;
        }
    }
}
