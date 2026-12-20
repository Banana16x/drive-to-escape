using System;
using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// In a thunderstorm, lightning comes down around the chase every 7-14 s: a white
    /// warning glow on the ground for a second, then the bolt. Police cars caught under
    /// it are wrecked (bosses and tanks just jolted), traffic catches fire, and the
    /// player loses a heart if they're standing in the glow.
    /// </summary>
    public class LightningStrikes : MonoBehaviour
    {
        const float Warning = 1f, Radius = 5f;

        public event Action<int> CopsStruck;

        class Strike
        {
            public Vector3 At;
            public float T;
            public GameObject Glow;
        }

        readonly List<Strike> _strikes = new();
        float _timer = 6f;
        Transform _effects;
        Material _glowMat;

        public void Init(Transform effects)
        {
            _effects = effects;
            _glowMat = Materials.Glow(new Color(0.85f, 0.95f, 1f, 0.45f));
        }

        void OnDestroy()
        {
            if (_glowMat != null)
                Destroy(_glowMat);
        }

        /// <summary>The run ended: pending strikes vanish.</summary>
        public void Clear()
        {
            foreach (var s in _strikes)
                if (s.Glow != null)
                    Destroy(s.Glow);
            _strikes.Clear();
        }

        public IEnumerable<Vector3> Warnings
        {
            get
            {
                foreach (var s in _strikes)
                    yield return s.At;
            }
        }

        public void Tick(float dt, World world, Vector3 player, PlayerCar driving, OnFootPlayer walker, bool allowed)
        {
            if (allowed && Weather.Current == WeatherKind.Storm && (_timer -= dt) <= 0f)
            {
                _timer = UnityEngine.Random.Range(7f, 14f);
                Aim(world, player);
            }
            for (int i = _strikes.Count - 1; i >= 0; i--)
            {
                var s = _strikes[i];
                s.T += dt;
                float k = Mathf.Clamp01(s.T / Warning);
                s.Glow.transform.localScale = new Vector3(Radius * 2f * (1.3f - 0.3f * k), 0.03f, Radius * 2f * (1.3f - 0.3f * k));
                if (s.T < Warning)
                    continue;
                // Out of the list before the hit: the hit can end the run, which clears the list.
                _strikes.RemoveAt(i);
                Destroy(s.Glow);
                Hit(s.At, driving, walker);
                if (i > _strikes.Count)
                    i = _strikes.Count;
            }
        }

        void Aim(World world, Vector3 player)
        {
            // Mostly at the police (lead them into a storm!), sometimes just near you.
            Vector3? at = null;
            if (UnityEngine.Random.value < 0.6f)
            {
                var cops = PoliceCar.All.FindAll(c => !c.IsWrecked && !c.Flies && !c.IsBoat && Vector3.Distance(c.transform.position, player) < 70f);
                if (cops.Count > 0)
                {
                    var cop = cops[UnityEngine.Random.Range(0, cops.Count)];
                    at = cop.transform.position + cop.Velocity * Warning * 0.8f;
                }
            }
            at ??= world.RandomRoadPositionNear(player, 12f, 55f);
            if (at == null || world.IsWater(at.Value))
                return;
            var p = new Vector3(at.Value.x, 0f, at.Value.z);
            var glow = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(glow.GetComponent<Collider>());
            glow.transform.SetParent(transform, false);
            glow.transform.position = p + Vector3.up * 0.08f;
            var r = glow.GetComponent<MeshRenderer>();
            r.sharedMaterial = _glowMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _strikes.Add(new Strike { At = p, Glow = glow });
        }

        void Hit(Vector3 at, PlayerCar driving, OnFootPlayer walker)
        {
            // A jagged bolt from the clouds in a few segments, a flash and a crack of thunder.
            var top = at + new Vector3(UnityEngine.Random.Range(-6f, 6f), 60f, UnityEngine.Random.Range(-6f, 6f));
            var mid = Vector3.Lerp(top, at, 0.5f) + new Vector3(UnityEngine.Random.Range(-4f, 4f), 0f, UnityEngine.Random.Range(-4f, 4f));
            Beams.Bolt(top, mid, Color.white, 0.3f);
            Beams.Bolt(mid, at, Palette.NeonCyan, 0.3f);
            Effects.Sparkle(at + Vector3.up, Color.white, 40, 4f);
            Effects.Shockwave(at, 10f, 16);
            Effects.Shake(0.5f);
            Sound.Play(Sfx.Thunder, at, 1f, 1.2f);
            Hazards.Add(at, HazardType.Fire, 4f);
            int struck = 0;
            foreach (var cop in PoliceCar.All.ToArray())
            {
                if (cop.IsWrecked || cop.Flies)
                    continue;
                var d = cop.transform.position - at;
                d.y = 0f;
                if (d.magnitude > Radius)
                    continue;
                bool tough = cop.Unit is PursuitUnit.Tank or PursuitUnit.Juggernaut;
                cop.Knock(d.normalized * 6f, tough ? 4f : 999f);
                if (cop.IsWrecked)
                    struck++;
            }
            foreach (var hit in Physics.OverlapSphere(at, Radius, 1 << Layers.Traffic, QueryTriggerInteraction.Ignore))
                if (hit.attachedRigidbody != null && hit.attachedRigidbody.TryGetComponent<TrafficCar>(out var traffic) && traffic.CanCatchFire)
                    traffic.BurnOut();
            if (driving != null && !driving.Flying && !driving.Hopping && Vector3.Distance(Flat(driving.transform.position), at) < Radius * 0.8f)
                driving.Hit(1f);
            else if (walker != null && Vector3.Distance(Flat(walker.transform.position), at) < Radius * 0.8f)
                walker.TakeHit(at);
            if (struck > 0)
                CopsStruck?.Invoke(struck);
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
