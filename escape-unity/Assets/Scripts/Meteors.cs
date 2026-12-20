using System;
using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Meteor shower: now and then the sky lights up and burning rocks rain on the
    /// streets for 25 seconds. A red ring marks each landing spot 2 s ahead, so you can
    /// dodge, or lead the police under them: a strike wrecks ordinary units outright
    /// (bosses and tanks just take a big hit), sets cars alight and leaves fire behind.
    /// </summary>
    public class Meteors : MonoBehaviour
    {
        const float Duration = 25f, Warning = 2f, FallTime = 0.6f, Radius = 7f, Cooldown = 180f;
        const int MaxKills = 6;

        public event Action Started;
        public event Action<int> Ended;

        public bool Active { get; private set; }
        public float Left => Mathf.Max(0f, _end - Time.time);

        class Strike
        {
            public Vector3 At;
            public float T;
            public GameObject Ring;
            public Transform Rock;
        }

        World _world;
        Transform _effects;
        readonly List<Strike> _strikes = new();
        float _next = -1f, _end, _strikeTimer;
        int _kills;
        Material _ringMat, _rockMat;
        (Mesh mesh, Material[] mats) _rock;

        public IEnumerable<Vector3> RingPositions
        {
            get
            {
                foreach (var s in _strikes)
                    yield return s.At;
            }
        }

        public void Init(World world, Transform effects)
        {
            _world = world;
            _effects = effects;
            _ringMat = Materials.Glow(new Color(1f, 0.15f, 0.1f, 0.6f));
            _rockMat = Materials.Emissive(Palette.Fire, 2f);
            _rock = VoxelProps.DesertRock(0);
        }

        /// <summary>One frame. firstAt: run time of the first shower (earlier in short timed modes).</summary>
        public void Tick(float dt, float runTime, Vector3 player, PlayerCar driving, OnFootPlayer walker, bool allowed, float firstAt)
        {
            if (!allowed)
                return;
            if (_next < 0f)
                _next = firstAt + UnityEngine.Random.Range(0f, 40f);
            if (!Active && runTime >= _next)
                Begin();
            if (Active)
            {
                if ((_strikeTimer -= dt) <= 0f && Time.time < _end)
                {
                    _strikeTimer = UnityEngine.Random.Range(0.8f, 1.4f);
                    Launch(player, driving, walker);
                }
                if (Time.time >= _end && _strikes.Count == 0)
                {
                    Active = false;
                    _next = runTime + Cooldown;
                    Ended?.Invoke(_kills);
                }
            }
            for (int i = _strikes.Count - 1; i >= 0; i--)
            {
                var s = _strikes[i];
                s.T += dt;
                float pulse = 1f + Mathf.Sin(s.T * 18f) * 0.06f;
                float shrink = Mathf.Lerp(1.6f, 1f, Mathf.Clamp01(s.T / Warning));
                s.Ring.transform.localScale = new Vector3(Radius * 2f * shrink * pulse, 0.03f, Radius * 2f * shrink * pulse);
                float fall = (s.T - (Warning - FallTime)) / FallTime;
                if (fall >= 0f)
                {
                    if (s.Rock == null)
                    {
                        s.Rock = MakeRock();
                        Sound.Play(Sfx.Whoosh, s.At, 1f, 0.6f);
                    }
                    var from = s.At + new Vector3(-10f, 60f, -10f);
                    var p = Vector3.Lerp(from, s.At, Mathf.Clamp01(fall));
                    s.Rock.position = p;
                    s.Rock.Rotate(300f * dt, 200f * dt, 0f);
                    Effects.Fire(p, (from - s.At).normalized * 6f, 3, 1.4f);
                }
                if (s.T >= Warning)
                {
                    Impact(s.At, driving, walker);
                    Destroy(s.Ring);
                    if (s.Rock != null)
                        Destroy(s.Rock.gameObject);
                    _strikes.RemoveAt(i);
                }
            }
        }

        void OnDestroy()
        {
            if (_ringMat != null)
                Destroy(_ringMat);
        }

        void Begin()
        {
            Active = true;
            _kills = 0;
            _end = Time.time + Duration;
            _strikeTimer = 1f;
            Started?.Invoke();
        }

        void Launch(Vector3 player, PlayerCar driving, OnFootPlayer walker)
        {
            // Half land near you, a third ahead of a pursuer (so you can lead them under), some right ahead of you.
            Vector3? target = null;
            float roll = UnityEngine.Random.value;
            if (roll < 0.35f)
            {
                var cops = PoliceCar.All.FindAll(c => !c.IsWrecked && !c.Flies && !c.IsBoat);
                if (cops.Count > 0)
                {
                    var cop = cops[UnityEngine.Random.Range(0, cops.Count)];
                    target = cop.transform.position + cop.Velocity * 1.5f;
                }
            }
            else if (roll < 0.5f && driving != null)
                target = driving.transform.position + driving.Velocity * 2f;
            if (target == null || !Ok(target.Value))
                target = _world.RandomRoadPositionNear(player, 15f, 70f);
            if (target == null || !Ok(target.Value))
                return;
            var p = target.Value;
            p.y = 0f;
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(ring.GetComponent<Collider>());
            ring.transform.SetParent(transform, false);
            ring.transform.position = p + Vector3.up * 0.07f;
            var r = ring.GetComponent<MeshRenderer>();
            r.sharedMaterial = _ringMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _strikes.Add(new Strike { At = p, Ring = ring });
            Sound.Play(Sfx.Beep, p, 0.5f, 0.6f);
        }

        bool Ok(Vector3 p) => !_world.IsWater(p) && !World.IsBlocked(p, 1f) && _world.TileAt(World.TileOf(p)) == Tile.Road
                              && !_world.IsBridge(World.TileOf(p)) && Vector3.Distance(p, _world.SpawnPosition) > 12f;

        Transform MakeRock()
        {
            var go = new GameObject("Meteor");
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * 2.2f;
            go.AddComponent<MeshFilter>().sharedMesh = _rock.mesh;
            var mats = new Material[_rock.mats.Length];
            for (int i = 0; i < mats.Length; i++)
                mats[i] = _rockMat;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            return go.transform;
        }

        void Impact(Vector3 at, PlayerCar driving, OnFootPlayer walker)
        {
            Explosion.Spawn(at, _effects);
            Effects.Shockwave(at, 18f, 24);
            Effects.Shake(0.5f);
            Hazards.Add(at, HazardType.Fire, 6f);
            foreach (var cop in PoliceCar.All.ToArray())
            {
                if (cop.IsWrecked || cop.Flies)
                    continue;
                var d = cop.transform.position - at;
                d.y = 0f;
                if (d.magnitude > Radius)
                    continue;
                bool tough = cop.Unit is PursuitUnit.Tank or PursuitUnit.Juggernaut;
                if (!tough && _kills < MaxKills)
                {
                    cop.TakeDamage(999f);
                    _kills++;
                }
                else
                    cop.Knock(d.normalized * 14f, tough ? 10f : 0f);
            }
            foreach (var hit in Physics.OverlapSphere(at, Radius, 1 << Layers.Traffic, QueryTriggerInteraction.Ignore))
                if (hit.attachedRigidbody != null && hit.attachedRigidbody.TryGetComponent<TrafficCar>(out var traffic) && traffic.CanCatchFire)
                    traffic.BurnOut();
            if (driving != null && !driving.Flying && !driving.Hopping && Vector3.Distance(driving.transform.position, at) < Radius)
            {
                driving.Hit(1f);
                var away = driving.transform.position - at;
                away.y = 0f;
                driving.Rb.linearVelocity += away.normalized * 12f;
            }
            else if (walker != null && Vector3.Distance(walker.transform.position, at) < Radius)
                walker.TakeHit(at);
        }
    }
}
