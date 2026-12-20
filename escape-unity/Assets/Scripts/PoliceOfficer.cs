using UnityEngine;

namespace Escape
{
    /// <summary>
    /// An officer who has got out of a police car to deal with a player on foot. Runs
    /// to within pistol range, stops, aims and fires every so often (GameManager
    /// decides whether a shot hits). Heads back to the car and climbs in when the
    /// player drives off. Knocked flying if the player runs them down.
    /// </summary>
    public class PoliceOfficer : MonoBehaviour
    {
        public const float Range = 14f;              // stops and shoots from about here
        const float RunSpeed = 9f;                   // much slower than the player: you can outrun them
        const float AimTime = 1.3f;                  // first shot after stopping
        const float FireInterval = 2.5f;

        public PoliceCar Car { get; private set; }
        public bool Down { get; private set; }
        /// <summary>Fired when the officer pulls the trigger (muzzle position). GameManager resolves the shot.</summary>
        public event System.Action<PoliceOfficer, Vector3> Fire;

        VoxelPerson _person;
        World _world;
        float _fireTimer = AimTime, _speed, _downTimer;
        float _stuck;
        const float ReturnGiveUp = 2.5f;          // blocked this long on the way back: just get in

        public static PoliceOfficer Spawn(PoliceCar car, Vector3 at, World world, Transform parent)
        {
            var go = new GameObject("Officer");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(at, car.transform.rotation);
            var officer = go.AddComponent<PoliceOfficer>();
            officer.Car = car;
            officer._world = world;
            officer._person = go.AddComponent<VoxelPerson>();
            var (shirt, hat, pants) = car.Unit switch
            {
                PursuitUnit.Swat => (Palette.PoliceDark, Palette.PoliceDark, Palette.PoliceDark),
                PursuitUnit.BountyHunter => (Palette.Hex("2A2C33"), Palette.Hex("101114"), Palette.Hex("3A3D45")),
                PursuitUnit.Humvee => (Palette.Army, Palette.Army, Color.Lerp(Palette.Army, Color.black, 0.3f)),
                _ => (Palette.Hex("2B4A8F"), Palette.Hex("1B2A4F"), Palette.Hex("1B2A4F")),
            };
            officer._person.Build(shirt, hat, pants, armed: true);
            // A trigger the player's car can hit (it never blocks anything).
            var trigger = go.AddComponent<CapsuleCollider>();
            trigger.isTrigger = true;
            trigger.radius = 0.5f;
            trigger.height = 1.8f;
            trigger.center = Vector3.up * 0.9f;
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            return officer;
        }

        /// <summary>
        /// One frame of behaviour. target is the player on foot to chase and shoot, or
        /// null when the player is driving (then the officer heads back to the car).
        /// Decided fresh every frame, so officers re-engage if the player gets out again.
        /// </summary>
        public void Tick(Vector3? target, float dt)
        {
            if (Down)
            {
                _person.Animate(0f, dt);
                if ((_downTimer -= dt) <= 0f)
                    Destroy(gameObject);
                return;
            }
            bool returning = target == null;
            Vector3 goal;
            float stopAt;
            if (returning)
            {
                if (Car == null || Car.IsWrecked)
                {
                    Destroy(gameObject);                 // no car to go back to: they walk off
                    return;
                }
                goal = Car.DoorStandPoint;
                stopAt = 0.6f;
            }
            else
            {
                goal = target.Value;
                stopAt = Range;
            }
            var to = goal - transform.position;
            to.y = 0f;
            float dist = to.magnitude;
            bool moving = dist > stopAt;
            var step = moving ? to.normalized * Mathf.Min(RunSpeed * dt, dist - stopAt) : Vector3.zero;
            // No running through buildings or across water: stand still if the next step is blocked.
            var ahead = transform.position + step + to.normalized * 0.4f;
            if (moving && (World.IsBlocked(ahead, 0.35f) || _world != null && _world.IsWater(ahead)))
                step = Vector3.zero;
            _stuck = moving && step.sqrMagnitude < 0.0001f ? _stuck + dt : 0f;
            transform.position += step;
            _speed = step.magnitude / Mathf.Max(dt, 0.0001f);
            if (dist > 0.1f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 720f * dt);

            if (returning)
            {
                _person.Aiming = false;
                // Back at the door, or hopelessly blocked on the way: either way, back in the car.
                if (!moving || _stuck > ReturnGiveUp)
                {
                    Car.OfficerBack(this);
                    Destroy(gameObject);
                }
            }
            else
            {
                // Blocked by a wall or the water's edge: shoot from where he stands instead.
                bool inPosition = !moving || _stuck > 0.6f;
                _person.Aiming = inPosition;
                if (!inPosition)
                    _fireTimer = Mathf.Max(_fireTimer, AimTime * 0.6f);   // has to stop and aim again
                else if ((_fireTimer -= dt) <= 0f)
                {
                    _fireTimer = FireInterval * Random.Range(0.85f, 1.15f);
                    Fire?.Invoke(this, _person.Muzzle);
                }
            }
            _person.Animate(_speed, dt);
        }

        /// <summary>Run down by the player's car: thrown aside, out of the fight.</summary>
        void OnTriggerEnter(Collider other)
        {
            var rb = other.attachedRigidbody;
            if (Down || rb == null || !rb.TryGetComponent<PlayerCar>(out var car) || !car.ControlsEnabled || car.Speed < 6f)
                return;
            Down = true;
            _downTimer = 1.6f;
            _person.Aiming = false;
            _person.KnockDown(stayDown: true);
            var away = transform.position - rb.position;
            away.y = 0f;
            transform.position += away.normalized * 1.5f;
            Sound.Play(Sfx.Thud, transform.position, 0.8f);
            Effects.Impact(transform.position + Vector3.up, away.normalized, 8f, false);
            Car?.OfficerBack(this);                          // the car can carry on without them
        }
    }
}
