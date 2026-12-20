using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A pinata in a park: a big paper donkey in bright stripes hanging on a rope from a tall frame, at
    /// bonnet height. Drive through it and it swings and sheds confetti; the third hit bursts it and
    /// (the game sees to this) cash showers out. A fresh one is hung a couple of minutes later, when
    /// nobody is looking. The posts are solid: you go between them. Seeded.
    /// </summary>
    public class Pinata : MonoBehaviour
    {
        public const int Hits = 3, Stacks = 10, BurstBonus = 100;
        public const float RehangAfter = 120f, PostGap = 6.4f, Reach = 2f, MinSpeed = 5f;
        const float BeamHeight = 7.2f, HangHeight = 1.9f;

        static readonly Color[] Paper =
        {
            Palette.Hex("FF4FE0"), Palette.Hex("4AF0FF"), Palette.Hex("FFE04A"), Palette.Hex("6BFF7A"), Palette.Hex("FF6B4A"), Palette.Hex("B58CFF"),
        };

        Vector3 _at, _facing;
        Transform _pivot, _donkey;
        int _hits;
        float _hitReady, _rehang = -1f;
        // The swing: how far it leans (radians) across and along the frame, and how fast that is changing. A hit adds
        // to whatever swing it already has, so it is never snapped from one pose to another.
        Vector2 _tilt, _tiltVel;

        public bool Exists { get; private set; }
        /// <summary>Under the donkey, on the ground.</summary>
        public Vector3 Position => _at;
        /// <summary>The way through between the posts.</summary>
        public Vector3 Facing => _facing;
        public bool Hanging => _donkey != null && _donkey.gameObject.activeSelf;
        public int HitsTaken => _hits;
        public int Bursts { get; private set; }

        /// <summary>The player has hit it (how many hits are still needed).</summary>
        public event System.Action<int> Hit;
        /// <summary>It has burst (where).</summary>
        public event System.Action<Vector3> Burst;

        /// <summary>
        /// Where it hangs: a corner of a park that has nothing from avoid in it (the middle is where the jets stand),
        /// on clear ground. facing: the way to drive through, between the posts. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 facing)
        {
            var rng = new System.Random(seed ^ 0x091AA7A5);
            at = default;
            facing = Vector3.forward;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var parks = new List<Vector3>();
            for (int by = 0; by < World.BlocksPerSide; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (world.DistrictAt(c) == District.Park)
                        parks.Add(c);
                }
            for (int i = parks.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (parks[i], parks[j]) = (parks[j], parks[i]);
            }
            foreach (var park in parks)
            {
                if (keep.Exists(p => Mathf.Abs(p.x - park.x) < World.Lot * 0.5f + 4f && Mathf.Abs(p.z - park.z) < World.Lot * 0.5f + 4f))
                    continue;                                   // something else already has this park
                int first = rng.Next(4);
                for (int k = 0; k < 4; k++)
                {
                    int corner = (first + k) % 4;
                    var c = park + new Vector3(corner % 2 == 0 ? -12f : 12f, 0f, corner / 2 == 0 ? -12f : 12f);
                    if (World.IsBlocked(c, 7f) || world.IsWater(c, 8f) || world.NearRail(c, 10f))
                        continue;
                    at = c;
                    // Through it diagonally, along the line from the park's middle out to its corner.
                    facing = (c - park).normalized;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _at, out _facing))
                return;
            world.ClearScenery(_at, 8f);
            Build();
            Exists = true;
        }

        void Build()
        {
            var root = new GameObject("PinataFrame");
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(_at + Vector3.up * 0.12f, Quaternion.LookRotation(_facing));
            root.layer = World.WallLayer;
            var wood = Materials.For(Palette.Hex("8A5A3A"));
            // Two posts (solid) and a beam, with bunting along it.
            foreach (float x in new[] { -1f, 1f })
            {
                Part(root.transform, PrimitiveType.Cube, new Vector3(x * PostGap * 0.5f, BeamHeight * 0.5f, 0f), new Vector3(0.45f, BeamHeight, 0.45f), wood, Quaternion.identity);
                var post = root.AddComponent<BoxCollider>();
                post.center = new Vector3(x * PostGap * 0.5f, 1f, 0f);
                post.size = new Vector3(0.6f, 2f, 0.6f);
            }
            Part(root.transform, PrimitiveType.Cube, new Vector3(0f, BeamHeight, 0f), new Vector3(PostGap + 0.9f, 0.4f, 0.4f), wood, Quaternion.identity);
            for (int i = 0; i < 9; i++)
                Part(root.transform, PrimitiveType.Cube, new Vector3((i - 4) * PostGap / 9f, BeamHeight - 0.45f, 0f), new Vector3(0.45f, 0.5f, 0.05f), Materials.For(Paper[i % Paper.Length]), Quaternion.Euler(0f, 0f, 45f));
            // The rope hangs from a pivot on the beam, and the donkey from the rope: the pivot is what swings.
            _pivot = new GameObject("Rope").transform;
            _pivot.SetParent(root.transform, false);
            _pivot.localPosition = new Vector3(0f, BeamHeight - 0.2f, 0f);
            float rope = BeamHeight - 0.2f - HangHeight - 0.9f;
            Part(_pivot, PrimitiveType.Cube, new Vector3(0f, -rope * 0.5f, 0f), new Vector3(0.09f, rope, 0.09f), Materials.For(Palette.Hex("D9C48A")), Quaternion.identity);
            _donkey = new GameObject("Donkey").transform;
            _donkey.SetParent(_pivot, false);
            _donkey.localPosition = new Vector3(0f, -(BeamHeight - 0.2f - HangHeight), 0f);
            // The donkey, side on to the way through: a striped barrel of a body, a neck and head, ears, four legs, a tail.
            for (int i = 0; i < 6; i++)
                Part(_donkey, PrimitiveType.Cube, new Vector3((i - 2.5f) * 0.42f, 0f, 0f), new Vector3(0.44f, 1.15f, 1.05f), Materials.For(Paper[i % Paper.Length]), Quaternion.identity);
            Part(_donkey, PrimitiveType.Cube, new Vector3(1.35f, 0.55f, 0f), new Vector3(0.5f, 1f, 0.6f), Materials.For(Paper[1]), Quaternion.Euler(0f, 0f, -28f));
            Part(_donkey, PrimitiveType.Cube, new Vector3(1.85f, 0.95f, 0f), new Vector3(0.95f, 0.6f, 0.62f), Materials.For(Paper[2]), Quaternion.Euler(0f, 0f, -12f));
            foreach (float z in new[] { -1f, 1f })
                Part(_donkey, PrimitiveType.Cube, new Vector3(1.6f, 1.5f, z * 0.2f), new Vector3(0.16f, 0.6f, 0.16f), Materials.For(Paper[0]), Quaternion.Euler(0f, 0f, 8f));
            for (int i = 0; i < 4; i++)
                Part(_donkey, PrimitiveType.Cube, new Vector3(i < 2 ? 0.85f : -0.85f, -0.95f, i % 2 == 0 ? 0.32f : -0.32f), new Vector3(0.26f, 0.85f, 0.26f), Materials.For(Paper[(i + 3) % Paper.Length]), Quaternion.identity);
            Part(_donkey, PrimitiveType.Cube, new Vector3(-1.4f, 0.1f, 0f), new Vector3(0.14f, 0.8f, 0.14f), Materials.For(Paper[4]), Quaternion.Euler(0f, 0f, 35f));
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

        void Confetti(Vector3 at, int amount, float spread)
        {
            for (int i = 0; i < Paper.Length; i++)
                Effects.Sparkle(at, Paper[i], amount, spread, Vector3.up * 3f);
        }

        public void Tick(float dt, PlayerCar car)
        {
            if (!Exists)
                return;
            if (!Hanging)
            {
                // A new one goes up after a while, when the player is not there to see it appear.
                if (Time.time >= _rehang && (car == null || Vector3.Distance(car.transform.position, _at) > 45f))
                {
                    _hits = 0;
                    _tilt = _tiltVel = Vector2.zero;
                    _pivot.localRotation = Quaternion.identity;
                    _donkey.gameObject.SetActive(true);
                }
                return;
            }
            // It swings like a pendulum and settles.
            _tiltVel += -_tilt * (9f * dt);
            _tiltVel *= Mathf.Exp(-0.9f * dt);
            _tilt += _tiltVel * dt;
            float lean = _tilt.magnitude;
            _pivot.localRotation = lean < 1e-4f
                ? Quaternion.identity
                : Quaternion.AngleAxis(lean * Mathf.Rad2Deg, Vector3.Cross(new Vector3(_tilt.x, 0f, _tilt.y) / lean, Vector3.up));    // (it hangs below the pivot: this way round it swings the way it was pushed)

            if (car == null || car.Flying || car.Hidden || car.IsBoatHull || car.Altitude > 1.6f || car.Speed < MinSpeed || Time.time < _hitReady)
                return;
            var rel = car.transform.position - _at;
            rel.y = 0f;
            if (rel.sqrMagnitude > Reach * Reach)
                return;
            _hitReady = Time.time + 0.8f;
            _hits++;
            // Knocked the way the car is going (the axis is in the frame's own space).
            var dir = _pivot.parent.InverseTransformDirection(car.Velocity.normalized);
            var push = new Vector2(dir.x, dir.z);
            if (push.sqrMagnitude < 0.01f)
                push = Vector2.up;
            _tiltVel += push.normalized * Mathf.Clamp(car.Speed * 0.22f, 1.5f, 3.5f);
            _tiltVel = Vector2.ClampMagnitude(_tiltVel, 3.5f);        // (never swung up past the beam)
            var where = _at + Vector3.up * HangHeight;
            Sound.Play(Sfx.Pop, where, 1f, 0.8f + 0.15f * _hits);
            if (_hits < Hits)
            {
                Confetti(where, 6, 3f);
                Hit?.Invoke(Hits - _hits);
                return;
            }
            // Third time: it bursts.
            Confetti(where, 22, 7f);
            Effects.Shake(0.4f);
            Sound.Play(Sfx.Jingle, null, 0.8f, 1.2f);
            _donkey.gameObject.SetActive(false);
            _rehang = Time.time + RehangAfter;
            Bursts++;
            Burst?.Invoke(_at);
        }
    }
}
