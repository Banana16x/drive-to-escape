using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The giant rubber duck: bright yellow, as tall as a house, bobbing out in the bay. Bump it with a boat
    /// and it squeaks and scoots off across the water the way it was pushed, slowing as it goes and bouncing
    /// off the shore. A police boat that meets it is bounced aside. It is moved by this script, not physics,
    /// and hurts nobody. Where it floats to begin with comes from the map seed.
    /// </summary>
    public class RubberDuck : MonoBehaviour
    {
        public const int QuackBonus = 50, BounceBonus = 40;
        public const float Reach = 4.2f, MinScoot = 8f, MaxScoot = 28f, Slows = 3f, BumpSpeed = 3f, PaysEvery = 15f;

        Vector3 _home, _pos, _dir = Vector3.forward;
        float _speed, _squash, _paid = -99f, _rearm;
        Transform _duck;
        World _world;
        readonly Dictionary<PoliceCar, float> _bounced = new();

        /// <summary>The whale that shares the bay (if there is one): the duck is shouldered off its back when it comes up.</summary>
        public Whale WhaleBelow;
        /// <summary>And the submarine, likewise.</summary>
        public Submarine SubBelow;
        int _subShoved = -1;
        int _shoved = -1;

        public bool Exists { get; private set; }
        public Vector3 Home => _home;
        public Vector3 Position => _pos;
        public float Speed => _speed;
        public int Quacks { get; private set; }

        /// <summary>The player has bumped it (true: this one pays).</summary>
        public event System.Action<bool> Quack;
        /// <summary>A police boat has been bounced off it.</summary>
        public event System.Action<PoliceCar> Bounced;

        /// <summary>How fast the duck leaves a boat going this fast.</summary>
        public static float ScootFor(float boatSpeed) => Mathf.Clamp(boatSpeed + 6f, MinScoot, MaxScoot);

        /// <summary>Where it floats: out in the open sea of the bay, well clear of the shore. Seeded.</summary>
        public static bool Place(World world, int seed, out Vector3 home)
        {
            var rng = new System.Random(seed ^ 0xD0C4);
            var spots = new List<Vector3>();
            for (int by = 0; by < World.SeaRows; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (world.IsBoatWater(c, 26f) && !world.UnderBridge(c))
                        spots.Add(c);
                }
            home = spots.Count > 0 ? spots[rng.Next(spots.Count)] : default;
            return spots.Count > 0;
        }

        public void Init(World world, int seed)
        {
            _world = world;
            if (!Place(world, seed, out _home))
                return;
            _pos = _home;
            var yellow = Materials.For(Palette.Hex("FFD21F"));
            var orange = Materials.For(Palette.Hex("FF8A1E"));
            var black = Materials.For(Palette.Hex("1D1F26"));
            _duck = new GameObject("RubberDuck").transform;
            _duck.SetParent(transform, false);
            Part(_duck, new Vector3(0f, 1.5f, 0f), new Vector3(4.4f, 3.2f, 5.4f), yellow);
            Part(_duck, new Vector3(0f, 2.4f, -2.4f), new Vector3(2.4f, 1.6f, 2f), yellow).localRotation = Quaternion.Euler(-30f, 0f, 0f);     // the tail
            Part(_duck, new Vector3(0f, 4f, 1.5f), new Vector3(2.7f, 2.6f, 2.7f), yellow);
            Part(_duck, new Vector3(0f, 3.7f, 2.9f), new Vector3(1.5f, 0.5f, 1.3f), orange);
            foreach (float x in new[] { -1f, 1f })
            {
                Part(_duck, new Vector3(x * 0.85f, 4.5f, 2.5f), new Vector3(0.42f, 0.5f, 0.42f), black);
                Part(_duck, new Vector3(x * 2.1f, 1.7f, -0.2f), new Vector3(0.8f, 1.7f, 3f), yellow).localRotation = Quaternion.Euler(0f, 0f, x * -12f);     // a wing
            }
            // (Put where it floats at once: it is only moved about while the player is near enough to see it.)
            _duck.SetPositionAndRotation(_pos + Vector3.up * (World.SeaLevel - 0.3f), Quaternion.LookRotation(_dir));
            Exists = true;
        }

        static Transform Part(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void Bump(Vector3 dir, float speed)
        {
            _dir = dir;
            _speed = speed;
            _squash = 0.3f;
            _rearm = Time.time + 0.5f;
            Sound.Play(Sfx.ClownHorn, _pos, 0.9f, 1.7f);       // a squeak
            Effects.Splash(_pos, 1.4f);
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            float away = where.HasValue ? Flat(where.Value - _pos).magnitude : float.MaxValue;
            // The submarine coming up under it: off it goes, once each time.
            if (SubBelow != null && SubBelow.Exists && SubBelow.Now is Submarine.Phase.Rising or Submarine.Phase.Up && _subShoved != SubBelow.Surfacings)
            {
                var off = Flat(_pos - SubBelow.Position);
                // (Over the hull, give or take the duck's own width - not anywhere within a hull's length of it.)
                bool over = Mathf.Abs(Vector3.Dot(off, SubBelow.Along)) < Submarine.HullLong * 0.5f + 2f
                            && Mathf.Abs(Vector3.Dot(off, Vector3.Cross(Vector3.up, SubBelow.Along))) < Submarine.HullWide * 0.5f + 2.7f;
                if (over && (_speed < 4f || Vector3.Dot(_dir, off) < 0f))
                {
                    _subShoved = SubBelow.Surfacings;
                    var across = Vector3.Cross(Vector3.up, SubBelow.Along);
                    Bump(across * (Vector3.Dot(off, across) >= 0f ? 1f : -1f), 12f);       // (off the side of the hull, not along it)
                }
            }
            // The whale coming up under it (or the duck drifting on to its back): off it goes.
            if (WhaleBelow != null && WhaleBelow.Exists && Whale.BackIsUp(WhaleBelow.Now))
            {
                var off = Flat(_pos - WhaleBelow.Spot);
                float clear = Whale.Length * 0.6f;
                // (Once each time it comes up: a duck pinned against the shore would be shoved to and fro all the while.)
                if (_shoved != WhaleBelow.Surfacings && off.sqrMagnitude < clear * clear && (_speed < 4f || Vector3.Dot(_dir, off) < 0f))
                {
                    _shoved = WhaleBelow.Surfacings;
                    Bump(off.sqrMagnitude > 0.01f ? off.normalized : Vector3.forward, 12f);
                }
            }
            // Scooting: on until it stops, off the shore if it meets it.
            if (_speed > 0f)
            {
                var next = _pos + _dir * (_speed * dt);
                if (!_world.IsBoatWater(next + _dir * 3f, 2.5f) || _world.UnderBridge(next))
                {
                    _dir = -_dir;
                    _speed *= 0.6f;
                }
                else
                    _pos = next;
                _speed = Mathf.Max(0f, _speed - Slows * dt);
                if (away < 160f && Random.value < dt * 8f)
                    Effects.Splash(_pos - _dir * 2.5f, 0.6f);
            }
            else if ((_pos - _home).sqrMagnitude > 150f * 150f && away > 160f && (!where.HasValue || Flat(where.Value - _home).sqrMagnitude > 160f * 160f))
            {
                _pos = _home;       // (drifted right away: brought back when nobody is about)
                _duck.SetPositionAndRotation(_pos + Vector3.up * (World.SeaLevel - 0.3f), Quaternion.LookRotation(_dir));
            }
            if (away < 200f)
            {
                _squash = Mathf.Max(0f, _squash - dt);
                float s = 1f + Mathf.Sin(Mathf.Clamp01(_squash / 0.3f) * Mathf.PI) * 0.18f;
                _duck.localScale = new Vector3(s, 2f - s, s);
                _duck.SetPositionAndRotation(_pos + Vector3.up * (World.SeaLevel - 0.3f + Mathf.Sin(Time.time * 1.4f) * 0.15f),
                    Quaternion.LookRotation(_dir) * Quaternion.Euler(Mathf.Sin(Time.time * 1.1f) * 4f, 0f, Mathf.Sin(Time.time * 0.9f) * 5f));
            }
            // The player's boat: a bump sends it off the way the boat is going.
            if (car != null && !car.Flying && !car.Hidden && car.Altitude < 1.5f && car.Speed >= BumpSpeed && Time.time >= _rearm && away < Reach
                && Vector3.Dot(Flat(car.Velocity), Flat(_pos - car.transform.position)) > 0f)
            {
                Bump(Flat(car.Velocity).normalized, ScootFor(car.Speed));
                Quacks++;
                bool pays = Time.time - _paid >= PaysEvery;
                if (pays)
                    _paid = Time.time;
                Quack?.Invoke(pays);
            }
            // Police boats: bounced off it.
            if (police == null || away > 200f)
                return;
            foreach (var cop in police)
            {
                if (cop == null || !cop.IsBoat || cop.IsWrecked)
                    continue;
                var rel = Flat(cop.transform.position - _pos);
                if (rel.sqrMagnitude > Reach * Reach || _speed < 4f && cop.Speed < 4f || _bounced.TryGetValue(cop, out float again) && Time.time < again)
                    continue;
                _bounced[cop] = Time.time + 4f;
                cop.Knock((rel.sqrMagnitude > 0.01f ? rel.normalized : -_dir) * 9f, 0.5f);
                _squash = 0.3f;
                Sound.Play(Sfx.ClownHorn, _pos, 0.7f, 1.4f);
                Effects.Splash(_pos, 1.2f);
                Bounced?.Invoke(cop);
            }
        }
    }
}
