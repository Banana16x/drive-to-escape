using System;
using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Giant roadside donut signs on poles. Ram a pole at speed and the 12 m donut
    /// breaks loose and rolls down the street the way you were going, flattening the
    /// police (and anything else) in its path until it hits a building or the water.
    /// Each sign works once per run.
    /// </summary>
    public class Mascots : MonoBehaviour
    {
        const float SnapSpeed = 12f, SnapReach = 3.5f, Radius = 6f, PoleHeight = 10f;
        const float StartSpeed = 30f, EndSpeed = 18f, MaxRoll = 10f;

        /// <summary>A sign was knocked loose.</summary>
        public event Action Rolled;
        /// <summary>A roll ended, with how many police it flattened.</summary>
        public event Action<int> Crushed;

        class Sign
        {
            public Vector3 Base;
            public GameObject Root;
            public Transform Donut;
            public bool Used;
        }

        class Roller
        {
            public Transform Root, Model;
            public Vector3 Dir;
            public float T, Spin;
            public int Kills;
            public float Speed;
            public bool HitPlayer;
            public readonly HashSet<Car> Hit = new();
        }

        World _world;
        readonly List<Sign> _signs = new();
        readonly List<Roller> _rollers = new();

        public IEnumerable<Vector3> Positions
        {
            get
            {
                foreach (var s in _signs)
                    if (!s.Used)
                        yield return s.Base;
            }
        }

        public void Init(World world, int seed)
        {
            _world = world;
            var rng = new System.Random(seed ^ 0x5D0A);
            var candidates = new List<Vector3>();
            for (int by = 0; by < World.BlocksPerSide; by++)
            for (int bx = 0; bx < World.BlocksPerSide; bx++)
            {
                var c = World.BlockCenter(bx, by);
                if (world.DistrictAt(c) is not (District.Downtown or District.Suburb))
                    continue;
                float e = World.Lot / 2f - 2f;
                candidates.Add(c + new Vector3(rng.Next(2) == 0 ? -e : e, 0f, rng.Next(2) == 0 ? -e : e));
            }
            // Shuffle, then keep spots well apart and away from the start.
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }
            int want = 4 + rng.Next(3);
            foreach (var p in candidates)
            {
                if (_signs.Count >= want)
                    break;
                if (Vector3.Distance(p, world.SpawnPosition) < 60f || World.IsBlocked(p, 1f))
                    continue;
                bool farEnough = true;
                foreach (var s in _signs)
                    if (Vector3.Distance(s.Base, p) < 300f)
                        farEnough = false;
                if (farEnough)
                    _signs.Add(Build(p, rng));
            }
        }

        Sign Build(Vector3 at, System.Random rng)
        {
            var root = new GameObject("DonutSign");
            root.transform.SetParent(transform, false);
            root.transform.position = at;
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(pole.GetComponent<Collider>());              // the snap is a distance check, so the car isn't stopped dead
            pole.transform.SetParent(root.transform, false);
            pole.transform.localPosition = Vector3.up * PoleHeight / 2f;
            pole.transform.localScale = new Vector3(0.6f, PoleHeight, 0.6f);
            pole.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.Hex("8A8F98"));
            var donut = new GameObject("Donut").transform;
            donut.SetParent(root.transform, false);
            donut.localPosition = Vector3.up * (PoleHeight + Radius);
            donut.localRotation = Quaternion.Euler(0f, rng.Next(4) * 90f + 45f, 0f);
            var model = new GameObject("Model");
            model.transform.SetParent(donut, false);
            model.transform.localPosition = Vector3.down * Radius;   // the mesh sits on its bottom; the parent is its centre
            var m = VoxelProps.GiantDonut();
            model.AddComponent<MeshFilter>().sharedMesh = m.Item1;
            model.AddComponent<MeshRenderer>().sharedMaterials = m.Item2;
            return new Sign { Base = at, Root = root, Donut = donut };
        }

        public void Tick(float dt, PlayerCar driving, OnFootPlayer walker)
        {
            // Wobble the signs a little so they catch the eye.
            foreach (var s in _signs)
                if (!s.Used)
                    s.Donut.localRotation *= Quaternion.Euler(0f, 20f * dt, 0f);
            if (driving != null && !driving.Flying && driving.Speed >= SnapSpeed)
                foreach (var s in _signs)
                {
                    if (s.Used)
                        continue;
                    var d = driving.transform.position - s.Base;
                    d.y = 0f;
                    if (d.magnitude < SnapReach)
                        Snap(s, driving.Velocity);
                }
            for (int i = _rollers.Count - 1; i >= 0; i--)
                if (!Roll(_rollers[i], dt, driving, walker))
                {
                    Crushed?.Invoke(_rollers[i].Kills);
                    Destroy(_rollers[i].Root.gameObject);
                    _rollers.RemoveAt(i);
                }
        }

        void Snap(Sign s, Vector3 velocity)
        {
            s.Used = true;
            // Rolls along the street the car was heading down (the nearer world axis).
            var dir = Mathf.Abs(velocity.x) > Mathf.Abs(velocity.z) ? new Vector3(Mathf.Sign(velocity.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(velocity.z));
            var r = new Roller { Root = s.Donut, Model = s.Donut, Dir = dir, Speed = Mathf.Max(StartSpeed, velocity.magnitude + 8f) };
            s.Donut.SetParent(transform, true);
            var axle = Vector3.Cross(Vector3.up, dir);
            s.Donut.rotation = Quaternion.LookRotation(axle);         // standing on edge, like a wheel
            s.Donut.position = s.Base + dir * (Radius + SnapReach + 3f) + Vector3.up * Radius;   // well ahead of the car that knocked it loose
            Destroy(s.Root);
            _rollers.Add(r);
            Effects.Shake(0.6f);
            Sound.Play(Sfx.ImpactHeavy, s.Base, 1f, 0.6f);
            Effects.Debris(s.Base + Vector3.up * 5f, Palette.Hex("8A8F98"), 10, Vector3.up * 4f);
            Rolled?.Invoke();
        }

        /// <summary>One frame of a rolling donut. False when it's done (hit a wall, the water, or ran out of puff).</summary>
        bool Roll(Roller r, float dt, PlayerCar driving, OnFootPlayer walker)
        {
            r.T += dt;
            float speed = Mathf.Lerp(r.Speed, EndSpeed, Mathf.Clamp01(r.T / 1.5f));
            var next = r.Root.position + r.Dir * speed * dt;
            var ahead = next + r.Dir * Radius * 0.6f;
            ahead.y = 0f;
            if (_world.IsWater(ahead))
            {
                Effects.Splash(ahead, 3f);
                Sound.Play(Sfx.Splash, ahead);
                return false;
            }
            if (_world.TileAt(World.TileOf(ahead)) != Tile.Road && World.IsBlocked(ahead, 2f) || r.T > MaxRoll)
            {
                Effects.Debris(r.Root.position, Palette.Hex("FF6FB5"), 20, Vector3.up * 6f);
                Effects.Sparkle(r.Root.position, Palette.Accent, 30, 4f);
                Sound.Play(Sfx.ImpactHeavy, r.Root.position, 1f, 0.8f);
                return false;
            }
            r.Root.position = next;
            r.Spin += speed / Radius * Mathf.Rad2Deg * dt;
            r.Root.rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.up, r.Dir)) * Quaternion.Euler(0f, 0f, r.Spin);   // top rolls forward
            if (UnityEngine.Random.value < dt * 20f)
                Effects.Dust(new Vector3(next.x, 0.2f, next.z), -r.Dir * 4f);
            var flat = new Vector3(next.x, 0f, next.z);
            foreach (var cop in PoliceCar.All.ToArray())
            {
                if (cop.IsWrecked || cop.Flies || r.Hit.Contains(cop))
                    continue;
                var d = cop.transform.position - flat;
                d.y = 0f;
                if (d.magnitude > Radius)
                    continue;
                r.Hit.Add(cop);
                if (cop.Unit is PursuitUnit.Humvee or PursuitUnit.Tank or PursuitUnit.Juggernaut)
                    cop.Knock(d.normalized * 18f + r.Dir * 10f, 6f);
                else
                {
                    cop.TakeDamage(999f);
                    r.Kills++;
                }
                Sound.Play(Sfx.Thud, cop.transform.position);
            }
            foreach (var hit in Physics.OverlapSphere(flat + Vector3.up, Radius, 1 << Layers.Traffic, QueryTriggerInteraction.Ignore))
                if (hit.attachedRigidbody != null && hit.attachedRigidbody.TryGetComponent<TrafficCar>(out var t) && r.Hit.Add(t))
                {
                    if (t.CanCatchFire)
                        t.BurnOut();
                    t.Rb.linearVelocity += r.Dir * 14f;
                }
            // Only someone it rolls INTO (ahead of it), never the driver chasing it down the street.
            if (!r.HitPlayer && driving != null && !driving.Flying && Vector3.Distance(driving.transform.position, flat) < Radius
                && Vector3.Dot(driving.transform.position - flat, r.Dir) > 0f)
            {
                r.HitPlayer = true;                                    // one heart, and a shove: never an instant kill
                driving.Hit(1f);
                driving.Rb.linearVelocity += Vector3.Cross(Vector3.up, r.Dir) * 12f;
            }
            else if (!r.HitPlayer && walker != null && Vector3.Distance(walker.transform.position, flat) < Radius)
            {
                r.HitPlayer = true;
                walker.TakeHit(flat);
            }
            return true;
        }
    }
}
