using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A banger in the demolition derby: a rusty car that only knows one thing - find you and ram
    /// you. It stays inside the ring, backs off when it's stuck, and falls apart after a few good
    /// hits (from you, the wall or the other bangers).
    /// </summary>
    public class DerbyCar : Car
    {
        static readonly CarKind[] Kinds = { CarKind.Sedan, CarKind.Muscle, CarKind.Hatchback, CarKind.Pickup };
        static readonly string[] Paints = { "8A3A2A", "5A6A3A", "3A5F8A", "8A6A2A", "6A3A6A", "4A4A4A" };

        public bool Wrecked { get; private set; }
        public float Health { get; private set; } = 4f;
        /// <summary>This banger has just been wrecked.</summary>
        public event System.Action<DerbyCar> Died;

        System.Func<Transform> _target;
        Vector3 _centre;
        float _radius, _reverse, _reverseSteer, _stuck, _smoke;

        public void Setup(Vector3 pos, Quaternion rot, Vector3 centre, float radius, System.Func<Transform> target)
        {
            _centre = centre;
            _radius = radius;
            _target = target;
            var paint = Color.Lerp(Palette.Hex(Paints[Random.Range(0, Paints.Length)]), Palette.Hex("6B4A2E"), Random.Range(0.1f, 0.4f));   // a bit of rust
            Build(Kinds[Random.Range(0, Kinds.Length)], paint, Layers.Traffic, mass: 0.9f);
            LeavesMarks = false;
            maxSpeed = 19f;
            acceleration = 26f;
            Teleport(pos, rot);
        }

        protected override void UpdateControls(float dt)
        {
            if (Wrecked)
            {
                Throttle = 0f;
                SteerInput = 0f;
                HandbrakeOn = true;
                return;
            }
            HandbrakeOn = false;
            if (_reverse > 0f)
            {
                // Backing out of a tangle.
                _reverse -= dt;
                Throttle = -1f;
                SteerInput = _reverseSteer;
                return;
            }
            var target = _target != null ? _target() : null;
            var goal = target != null ? target.position : _centre;
            // Near the wall: turn back in rather than grinding along it.
            var fromCentre = transform.position - _centre;
            fromCentre.y = 0f;
            if (fromCentre.magnitude > _radius - 3.5f && Vector3.Dot(transform.forward, fromCentre) > 0f)
                goal = _centre;
            var to = goal - transform.position;
            to.y = 0f;
            float angle = Vector3.SignedAngle(transform.forward, to, Vector3.up);
            SteerInput = Mathf.Clamp(angle / 35f, -1f, 1f);
            Throttle = Mathf.Abs(angle) > 110f ? 0.45f : 1f;
            _stuck = Speed < 1.2f ? _stuck + dt : 0f;
            if (_stuck > 0.9f)
            {
                _stuck = 0f;
                _reverse = 1f;
                _reverseSteer = Random.value < 0.5f ? -1f : 1f;
            }
        }

        protected override void OnImpact(Collision collision, float impact)
        {
            if (Wrecked || impact < 7f)
                return;
            // Only the player's car really breaks a banger, and only with a hit in its side or tail: taking it on
            // the nose means the banger was doing the ramming. Bangers piling into each other or the wall just
            // get scuffed - otherwise they wreck themselves in seconds and the prize money is free.
            bool player = collision.rigidbody != null && collision.rigidbody.GetComponent<PlayerCar>() != null;
            bool nose = collision.contactCount > 0
                        && Vector3.Dot(collision.GetContact(0).point - transform.position, transform.forward) > ModelBounds.extents.z * 0.55f;
            Health -= impact / (!player ? 60f : nose ? 30f : 9f);
            if (Health > 0f)
                return;
            Wrecked = true;
            MapBodyMaterials(_ => Materials.For(Palette.Burnt));
            Effects.Debris(transform.position + Vector3.up, Palette.Hex("6B4A2E"), 16, Vector3.up * 5f);
            Sound.Play(Sfx.ImpactHeavy, transform.position, 1f, 0.7f);
            Died?.Invoke(this);
        }

        protected override void Update()
        {
            base.Update();
            if ((Wrecked || Health < 1.5f) && (_smoke -= Time.deltaTime) <= 0f)
            {
                _smoke = Wrecked ? 0.12f : 0.3f;
                Effects.DamageSmoke(transform.position + transform.forward * ModelBounds.extents.z * 0.6f + Vector3.up * ModelBounds.max.y, Wrecked ? 3 : 1);
            }
        }
    }
}
