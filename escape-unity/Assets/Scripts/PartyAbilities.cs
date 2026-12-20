using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Disco Van: DISCO BALL. The mirror ball spins up and floods the street with party
    /// lights: every police car within 30 m is dazzled - it spins out - and the police
    /// lose track of you for a few seconds.
    /// </summary>
    public class DiscoBallAbility : VehicleAbility
    {
        public override string Name => "DISCO BALL";
        public override float Cooldown => 16f;
        public override float Duration => 4f;
        const float Range = 30f;

        static readonly Color[] Party = { Palette.Hex("FF4FE0"), Palette.Hex("4AF0FF"), Palette.Hex("FFE04A"), Palette.Hex("6BFF7A"), Palette.Hex("8E5CD8") };
        Light _light;
        float _t;

        protected override void Begin()
        {
            _t = 0f;
            _light = new GameObject("DiscoLight").AddComponent<Light>();
            _light.transform.SetParent(Car.transform, false);
            _light.transform.localPosition = Vector3.up * 3.5f;
            _light.type = LightType.Point;
            _light.range = Range;
            _light.shadows = LightShadows.None;
            Sound.Play(Sfx.Jingle, null, 0.9f, 1.25f);
            int dazzled = 0;
            foreach (var cop in PoliceCar.All.ToArray())
            {
                if (cop.IsWrecked || cop.Flies || Vector3.Distance(cop.transform.position, Car.transform.position) > Range)
                    continue;
                // A shove sideways and a spin: they can't see a thing.
                var side = Vector3.Cross(Vector3.up, (cop.transform.position - Car.transform.position).normalized);
                cop.Knock(side * Random.Range(-6f, 6f), 0f);
                Effects.Sparkle(cop.transform.position + Vector3.up * 2f, Party[dazzled % Party.Length], 12, 1.5f);
                dazzled++;
            }
            var decoy = Escape.Car.CurrentWorld != null ? Escape.Car.CurrentWorld.RandomRoadPositionNear(Car.transform.position, 25f, 60f) : null;
            PoliceCar.LoseTrack(decoy ?? Car.transform.position, Duration);
        }

        protected override void Tick(float dt)
        {
            _t += dt;
            if (_light != null)
            {
                _light.color = Party[(int)(_t * 8f) % Party.Length];
                _light.intensity = 12f + Mathf.Sin(_t * 20f) * 4f;
            }
            if (Random.value < dt * 30f)
            {
                var dir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                Effects.Sparkle(Car.transform.position + Vector3.up * 3f + dir * Random.Range(2f, 12f), Party[Random.Range(0, Party.Length)], 2, 0.6f);
            }
        }

        protected override void End(bool interrupted)
        {
            if (_light != null)
                Destroy(_light.gameObject);
        }
    }

    /// <summary>
    /// Mole Drill: BURROW. Dives underground in a spray of dirt: for 3 s the car is
    /// invisible and passes under traffic and police (just a rolling mound of earth
    /// shows where it is), and the police lose you; then it bursts back up.
    /// </summary>
    public class BurrowAbility : VehicleAbility
    {
        public override string Name => "BURROW";
        public override float Cooldown => 18f;
        public override float Duration => 3f;

        readonly List<Renderer> _hidden = new();
        static readonly Color Dirt = new(0.42f, 0.3f, 0.18f);

        protected override bool CanStart() => !Car.Flying && !Car.Hopping && !Car.IsBoatHull
                                              && (Escape.Car.CurrentWorld == null || !Escape.Car.CurrentWorld.IsWater(Car.transform.position));

        protected override void Begin()
        {
            Burst();
            Car.SetGhost(true);
            Car.Hidden = true;
            _hidden.Clear();
            foreach (var r in Car.GetComponentsInChildren<MeshRenderer>())
                if (r.enabled)
                {
                    r.enabled = false;
                    _hidden.Add(r);
                }
            PoliceCar.LoseTrack(Car.transform.position, Duration);    // they lose you right where you went down
        }

        protected override void Tick(float dt)
        {
            PoliceCar.LoseTrack(null, 0.2f);
            if (Random.value < dt * 25f)
                Effects.Debris(Car.transform.position, Dirt, 2, Vector3.up * 3f - Car.transform.forward * 2f);
        }

        protected override void End(bool interrupted)
        {
            foreach (var r in _hidden)
                if (r != null)
                    r.enabled = true;
            _hidden.Clear();
            Car.Hidden = false;
            if (interrupted || !Car.isActiveAndEnabled)
            {
                Car.SetGhost(false);          // wrecked or torn down: solid again at once (before any burnt paint goes on)
                return;
            }
            Burst();
            // Don't pop up inside another car: stay a ghost until the spot is clear (2 s at most).
            Car.StartCoroutine(Surface(Car));
        }

        static System.Collections.IEnumerator Surface(PlayerCar car)
        {
            for (float t = 0f; t < 2f && car != null; t += Time.deltaTime)
            {
                var size = car.Size;
                if (!Physics.CheckBox(car.transform.TransformPoint(size.center), size.extents, car.transform.rotation, Layers.CarMask, QueryTriggerInteraction.Ignore))
                    break;
                yield return null;
            }
            if (car != null && !car.IsDestroyed)
                car.SetGhost(false);
        }

        void Burst()
        {
            Effects.Debris(Car.transform.position + Vector3.up * 0.5f, Dirt, 24, Vector3.up * 8f);
            Effects.Dust(Car.transform.position, Vector3.up * 4f);
            Effects.Shake(0.3f);
            Sound.Play(Sfx.Stomp, null, 0.8f, 0.8f);
        }
    }
}
