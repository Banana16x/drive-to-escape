using System;
using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Tornado: now and then a twister touches down a block or two away and wanders
    /// after the player for 30 s. Anything near it is dragged in, spun round and
    /// thrown out: police cars get wrecked (bosses and tanks just get thrown), traffic
    /// goes flying, and the player gets tossed and loses a heart. You can outrun it,
    /// or lead the police into it.
    /// </summary>
    public class Tornado : MonoBehaviour
    {
        const float Duration = 30f, Cooldown = 240f, Speed = 8.5f, CoreRadius = 7f, PullRadius = 26f;
        const int Layers_ = 11, PerLayer = 9, MaxKills = 6;

        public event Action Started;
        public event Action<int> Ended;
        /// <summary>A police car was wrecked by the twister.</summary>
        public event Action CopWrecked;

        public bool Active { get; private set; }
        public float Left => Mathf.Max(0f, _end - Time.time);
        public Vector3 Position => _root != null ? _root.position : Vector3.zero;

        World _world;
        Transform _root;
        readonly List<Transform> _rings = new();
        AudioSource _wind;
        float _next = -1f, _end, _fade, _playerHitCooldown, _wanderAngle;
        int _kills;
        readonly HashSet<Car> _thrown = new();

        public void Init(World world) => _world = world;

        /// <summary>The run ended: no wind roaring over the results screen.</summary>
        public void Silence()
        {
            if (_wind != null)
                _wind.Stop();
        }

        /// <summary>One frame. Only touches down when allowed and nothing else is going on.</summary>
        public void Tick(float dt, float runTime, Vector3 player, PlayerCar driving, OnFootPlayer walker, bool allowed, bool otherEventActive)
        {
            if (_next < 0f)
                _next = 150f + UnityEngine.Random.Range(0f, 90f);
            if (!Active)
            {
                if (allowed && !otherEventActive && runTime >= _next && TouchDown(player))
                    Started?.Invoke();
                return;
            }
            bool ending = Time.time >= _end;
            _fade = Mathf.MoveTowards(_fade, ending ? 0f : 1f, dt / (ending ? 3f : 1.5f));
            if (ending && _fade <= 0f)
            {
                Lift(runTime);
                return;
            }
            // Wander towards the player with a lazy sideways sway, staying out of the sea.
            _wanderAngle += UnityEngine.Random.Range(-1f, 1f) * dt * 2f;
            var to = player - _root.position;
            to.y = 0f;
            var dir = Quaternion.Euler(0f, Mathf.Sin(_wanderAngle) * 50f, 0f) * (to.sqrMagnitude > 1f ? to.normalized : Vector3.forward);
            var step = _root.position + dir * Speed * dt;
            if (!_world.IsWater(step))
                _root.position = step;
            Animate(dt);
            if (_wind != null)
                _wind.volume = _fade * Mathf.Clamp01(1f - to.magnitude / 90f) * 0.9f;
            if (_fade > 0.5f)
                Affect(dt, driving, walker);
            _playerHitCooldown -= dt;
        }

        bool TouchDown(Vector3 player)
        {
            var spot = _world.RandomRoadPositionNear(player, 55f, 85f);
            if (spot == null || _world.IsWater(spot.Value))
                return false;
            Active = true;
            _kills = 0;
            _fade = 0f;
            _end = Time.time + Duration;
            _thrown.Clear();
            _wanderAngle = UnityEngine.Random.Range(0f, 6f);
            Build(spot.Value);
            return true;
        }

        void Lift(float runTime)
        {
            Active = false;
            _next = runTime + Cooldown;
            if (_root != null)
                Destroy(_root.gameObject);
            _root = null;
            _rings.Clear();
            _wind = null;
            Ended?.Invoke(_kills);
        }

        void Build(Vector3 at)
        {
            _root = new GameObject("Tornado").transform;
            _root.SetParent(transform, false);
            _root.position = new Vector3(at.x, 0f, at.z);
            var colours = new[] { Palette.Hex("8C8A86"), Palette.Hex("A6A39D"), Palette.Hex("6F6C67"), Palette.Hex("BDB9B1") };
            for (int l = 0; l < Layers_; l++)
            {
                // A funnel: narrow at the ground, wide at the top.
                float t = l / (float)(Layers_ - 1);
                var ring = new GameObject("Ring").transform;
                ring.SetParent(_root, false);
                ring.localPosition = Vector3.up * (0.6f + l * 2.1f);
                float radius = Mathf.Lerp(1.4f, 10f, t * t);
                for (int i = 0; i < PerLayer; i++)
                {
                    float a = (i + (l % 2) * 0.5f) / PerLayer * Mathf.PI * 2f;
                    var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(cube.GetComponent<Collider>());
                    cube.transform.SetParent(ring, false);
                    cube.transform.localPosition = new Vector3(Mathf.Cos(a) * radius, UnityEngine.Random.Range(-0.4f, 0.4f), Mathf.Sin(a) * radius);
                    cube.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                    cube.transform.localScale = new Vector3(1f + radius * 0.35f, 1.6f, 1.2f);
                    var r = cube.GetComponent<MeshRenderer>();
                    r.sharedMaterial = Materials.For(colours[(i + l) % colours.Length]);
                    r.shadowCastingMode = l % 3 == 0 ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                _rings.Add(ring);
            }
            if (Sound.WindLoop != null)
            {
                _wind = _root.gameObject.AddComponent<AudioSource>();
                _wind.clip = Sound.WindLoop;
                _wind.loop = true;
                _wind.pitch = 0.7f;
                _wind.volume = 0f;
                _wind.spatialBlend = 0f;
                _wind.Play();
            }
        }

        void Animate(float dt)
        {
            for (int l = 0; l < _rings.Count; l++)
            {
                var ring = _rings[l];
                ring.Rotate(0f, (420f - l * 18f) * dt, 0f);
                // The funnel snakes: each ring trails the one below a little.
                float sway = Mathf.Sin(Time.time * 1.3f + l * 0.35f) * l * 0.28f;
                ring.localPosition = new Vector3(sway, 0.6f + l * 2.1f, Mathf.Cos(Time.time * 1.1f + l * 0.3f) * l * 0.2f);
                ring.localScale = Vector3.one * _fade;
            }
            if (UnityEngine.Random.value < dt * 14f)
                Effects.Debris(_root.position + Vector3.up * 0.5f, Palette.Hex("7A6A55"), 3,
                    Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f) * Vector3.forward * 8f + Vector3.up * 9f);
        }

        static readonly Collider[] Hits = new Collider[64];

        void Affect(float dt, PlayerCar driving, OnFootPlayer walker)
        {
            var centre = _root.position;
            int n = Physics.OverlapSphereNonAlloc(centre, PullRadius, Hits, Escape.Layers.CarMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var rb = Hits[i].attachedRigidbody;
                if (rb == null || rb.isKinematic || !rb.TryGetComponent<Car>(out var car))
                    continue;
                if (car is PlayerCar pc && (pc.Flying || pc.Hopping))
                    continue;
                if (car is PoliceCar flyer && flyer.Flies)
                    continue;
                var d = rb.position - centre;
                d.y = 0f;
                float dist = d.magnitude;
                var inward = dist > 0.1f ? -d / dist : Vector3.forward;
                var swirl = Vector3.Cross(Vector3.up, inward);
                // Dragged in and round, harder the closer you are.
                float pull = Mathf.Lerp(16f, 3f, dist / PullRadius);
                rb.linearVelocity += (inward * pull + swirl * pull * 0.8f) * dt;
                if (dist > CoreRadius || !_thrown.Add(car))
                    continue;
                // In the core: thrown up and out.
                var fling = swirl * 16f - inward * 8f + Vector3.up * 12f;
                switch (car)
                {
                    case PoliceCar cop:
                        bool tough = cop.Unit is PursuitUnit.Tank or PursuitUnit.Juggernaut;
                        bool was = cop.IsWrecked;
                        cop.Knock(fling, tough || _kills >= MaxKills ? 0f : 999f);     // the boss, tanks and any past the cap are only thrown
                        if (!was && cop.IsWrecked)
                        {
                            _kills++;
                            CopWrecked?.Invoke();
                        }
                        break;
                    case TrafficCar traffic:
                        traffic.Rb.linearVelocity = fling;
                        break;
                    case PlayerCar player when player == driving:
                        if (_playerHitCooldown <= 0f)
                        {
                            _playerHitCooldown = 2.5f;
                            player.Hit(1f);
                            player.Rb.linearVelocity = fling * 0.8f;
                            player.Hop(3f, 1.1f);                // cars can't really leave the ground: a scripted toss
                            Effects.Shake(0.6f);
                        }
                        _thrown.Remove(car);          // it can catch you again on a later pass
                        break;
                    default:
                        rb.linearVelocity = fling * 0.6f;   // empty parked vehicles get shoved
                        break;
                }
                Sound.Play(Sfx.Whoosh, rb.position, 1f, 0.7f);
            }
            if (walker != null)
            {
                var d = walker.transform.position - centre;
                d.y = 0f;
                if (d.magnitude < CoreRadius * 0.7f && _playerHitCooldown <= 0f)
                {
                    _playerHitCooldown = 2.5f;
                    walker.TakeHit(centre);
                }
            }
            // Cars thrown more than 5 s ago can be caught again.
            if (UnityEngine.Random.value < dt * 0.2f)
                _thrown.Clear();
        }
    }
}
