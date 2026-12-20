using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Clown Car: honk honk, and three balloons float out of the back. They hang in
    /// the air on their strings; any police vehicle (or traffic) that comes near pops
    /// one, and it goes off with a bang and a burst of confetti that wrecks police
    /// cars and SWAT vans and throws heavier units aside.
    /// </summary>
    public class BalloonAbility : VehicleAbility
    {
        public override string Name => "BALLOON BOMBS";
        public override float Cooldown => 7f;

        protected override void Setup() => Balloon.TieTo(Car, 3);

        protected override void Begin()
        {
            Sound.Play(Sfx.Honk, null, 1f);
            var back = Car.transform.position - Car.transform.forward * (Car.Size.extents.z + 1.5f);
            for (int i = 0; i < 3; i++)
            {
                var spread = Car.transform.right * (i - 1) * 2.2f - Car.transform.forward * (i == 1 ? 1.2f : 0f);
                Balloon.SpawnMine(back + spread, i);
            }
        }
    }

    /// <summary>A balloon on a string: tied to the clown car for show, or left floating as a mine.</summary>
    public class Balloon : MonoBehaviour
    {
        const float TriggerRadius = 4f;
        const float BlastRadius = 7f;
        const float Lifetime = 14f;
        static readonly Color[] Colors =
        {
            Palette.Hex("E8323C"), Palette.Hex("2F8FD8"), Palette.Accent, Palette.Hex("2FBF71"), Palette.Hex("FF4FE0"),
        };

        static Material _stringMaterial;
        Transform _ball;
        LineRenderer _string;
        Transform _anchor;          // tied to a car (decoration); null for a mine
        Vector3 _anchorOffset, _home;
        float _phase, _age;
        bool _mine;

        /// <summary>Ties a bunch of balloons to the back of a car, bobbing behind it.</summary>
        public static void TieTo(Car car, int count, float life = 0f)
        {
            for (int i = 0; i < count; i++)
            {
                var b = Make("TiedBalloon", i, 0.7f);
                b.transform.SetParent(car.transform, false);
                b._anchor = car.ModelTransform;
                b._anchorOffset = new Vector3((i - 1) * 0.35f, car.Size.max.y * 0.8f, car.Size.min.z + 0.5f);
                b._phase = i * 2.1f;
                b._tiedFor = life > 0f ? life + i * 0.7f : 0f;      // (caught on the car for a while: they go one by one)
            }
        }

        float _tiedFor;

        /// <summary>Leaves a floating balloon mine here.</summary>
        public static void SpawnMine(Vector3 at, int index)
        {
            var b = Make("BalloonMine", index, 1.3f);
            if (Effects.Instance != null)
                b.transform.SetParent(Effects.Instance.transform, true);
            b._mine = true;
            at.y = 0f;
            b._home = at;
            b._phase = index * 1.7f;
            b.transform.position = at;
        }

        static Balloon Make(string name, int index, float size)
        {
            var go = new GameObject(name);
            var b = go.AddComponent<Balloon>();
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(ball.GetComponent<Collider>());
            ball.transform.SetParent(go.transform, false);
            ball.transform.localScale = new Vector3(size, size * 1.15f, size);
            ball.GetComponent<MeshRenderer>().sharedMaterial = Materials.Paint(Colors[index % Colors.Length], PaintFinish.Gloss);
            b._ball = ball.transform;
            b._string = go.AddComponent<LineRenderer>();
            b._string.positionCount = 2;
            b._string.startWidth = b._string.endWidth = 0.04f;
            b._string.sharedMaterial = _stringMaterial != null ? _stringMaterial : _stringMaterial = Materials.Glow(new Color(0.95f, 0.95f, 0.95f, 0.9f));
            b._string.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return b;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            _phase += dt;
            Vector3 knot;
            if (_mine)
            {
                // Floating at about head height over the spot, bobbing and swaying.
                knot = _home;
                _ball.position = _home + new Vector3(Mathf.Sin(_phase * 1.3f) * 0.3f, 2.4f + Mathf.Sin(_phase * 2f) * 0.25f, Mathf.Cos(_phase) * 0.3f);
                _age += dt;
                if (_age > Lifetime || Triggered())
                {
                    Pop();
                    return;
                }
            }
            else
            {
                if (_anchor == null)
                {
                    Destroy(gameObject);
                    return;
                }
                if (_tiedFor > 0f && (_tiedFor -= dt) <= 0f)
                {
                    Sound.Play(Sfx.Pop, _ball.position, 0.4f, 1.5f);
                    Effects.Sparkle(_ball.position, Palette.White, 5, 2f, Vector3.up * 2f);
                    Destroy(gameObject);
                    return;
                }
                // Tied on: trail behind and above the car, swinging as it moves.
                knot = _anchor.TransformPoint(_anchorOffset);
                var back = -_anchor.forward * 0.9f;
                _ball.position = knot + back + new Vector3(Mathf.Sin(_phase * 2.2f) * 0.25f, 1.6f + Mathf.Sin(_phase * 3f) * 0.12f, 0f);
            }
            _string.SetPosition(0, knot);
            _string.SetPosition(1, _ball.position - Vector3.up * _ball.localScale.y * 0.5f);
        }

        bool Triggered()
        {
            foreach (var cop in PoliceCar.All)
                if (!cop.IsWrecked && !cop.Flies && Flat(cop.transform.position - _home).magnitude < TriggerRadius)
                    return true;
            foreach (var hit in Physics.OverlapSphere(_home + Vector3.up, TriggerRadius * 0.7f, 1 << Layers.Traffic, QueryTriggerInteraction.Ignore))
                if (hit.attachedRigidbody != null && hit.attachedRigidbody.TryGetComponent<TrafficCar>(out var tc) && !tc.Wrecked)
                    return true;                       // (not the concrete barriers on that layer)
            return false;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }

        /// <summary>Bang: confetti, a fireball, and every cop car nearby blown away.</summary>
        void Pop()
        {
            var at = _ball.position;
            Sound.Play(Sfx.Pop, at, 1f);
            Effects.Shake(0.4f);
            foreach (var c in Colors)
                Effects.Sparkle(at, c, 12, 7f, Vector3.up * 2f);
            Explosion.Spawn(_home, Effects.Instance != null ? Effects.Instance.transform : null);
            foreach (var cop in PoliceCar.All.ToArray())
            {
                var away = Flat(cop.transform.position - _home);
                if (cop.IsWrecked || cop.Flies || away.magnitude > BlastRadius)
                    continue;
                cop.Knock(away.normalized * 18f, 6f);       // wrecks police cars and SWAT vans; heavier units get thrown
            }
            foreach (var hit in Physics.OverlapSphere(_home, BlastRadius, 1 << Layers.Traffic, QueryTriggerInteraction.Ignore))
                if (hit.attachedRigidbody != null)
                    hit.attachedRigidbody.linearVelocity += Flat(hit.attachedRigidbody.position - _home).normalized * 14f;
            Destroy(gameObject);
        }
    }
}
