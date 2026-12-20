using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A vehicle on fire. It grows fast through three levels: 1 flames licking out
    /// of the bonnet, 2 the engine bay ablaze and the cabin catching, 3 the whole car
    /// engulfed. A fully engulfed car sets any vehicle touching it alight, then burns
    /// out and explodes a few seconds later. Repairs or water put it out. Works on
    /// any Car: the player's, police and traffic.
    /// </summary>
    public class VehicleFire : MonoBehaviour
    {
        public const float SpreadTime = 1.6f;          // seconds per level: fire spreads quickly
        public const float BurnOutTime = 3f;           // engulfed this long, then it explodes
        const float SpreadRadius = 4.5f;

        public int Level { get; private set; }
        /// <summary>Any burning car burned out: time to explode it (GameManager handles every kind). Raised once per car.</summary>
        public static event System.Action<Car> BurnedOut;

        Car _car;
        float _timer, _emit, _spreadCheck;
        Light _glow;
        AudioSource _crackle;

        /// <summary>Sets a car alight (or makes an existing fire at least this big).</summary>
        public static VehicleFire Ignite(Car car, int level = 1)
        {
            if (car == null || !car.CanCatchFire)
                return null;                             // wrecks and burnt-out shells don't burn twice
            // TryGetComponent, not ?? : Unity's "missing component" placeholder isn't C# null.
            if (!car.TryGetComponent(out VehicleFire fire))
                fire = car.gameObject.AddComponent<VehicleFire>();
            fire._car = car;
            if (fire.Level < level)
            {
                fire.Level = level;
                fire._timer = 0f;
            }
            return fire;
        }

        public static bool IsBurning(Car car) => car != null && car.TryGetComponent<VehicleFire>(out var f) && f.Level > 0;

        /// <summary>Puts the fire out (repair shop, water). The component stays, idle, ready to burn again.</summary>
        public void Extinguish()
        {
            if (Level > 0 && _car != null)
                Effects.Splash(_car.transform.position + Vector3.up, 6f);
            StopBurning();
        }

        void StopBurning()
        {
            Level = 0;
            _timer = 0f;
            if (_glow != null) _glow.enabled = false;
            if (_crackle != null) _crackle.Stop();
        }

        void Start()
        {
            _glow = new GameObject("FireGlow").AddComponent<Light>();
            _glow.transform.SetParent(transform, false);
            _glow.transform.localPosition = Vector3.up * 2f;
            _glow.type = LightType.Point;
            _glow.color = Palette.Fire;
            _glow.shadows = LightShadows.None;
            _glow.enabled = false;
            _crackle = Sound.AddLoop(gameObject, Sound.FireLoop, spatial: true);
        }

        void Update()
        {
            if (_car == null || Level <= 0)
                return;
            float dt = Time.deltaTime;
            _timer += dt;
            if (Level < 3 && _timer >= SpreadTime)
            {
                Level++;
                _timer = 0f;
                Sound.Play(Sfx.Whoosh, _car.transform.position, 0.6f, 0.6f);   // whump as it flares up
            }
            else if (Level == 3 && _timer >= BurnOutTime)
            {
                BurnedOut?.Invoke(_car);
                if (_car == null)
                    return;
                if (Survived(_car))
                    _timer = 0f;              // armour or god mode held: keep burning, try again later
                else
                {
                    StopBurning();            // burned out: what's left is a smoking wreck, not a spreading fire
                    return;
                }
            }

            // Put out by water.
            if (Car.CurrentWorld != null && Car.CurrentWorld.IsWater(_car.transform.position))
            {
                Extinguish();
                return;
            }

            // Flicker and roar louder with each level.
            float strength = Level / 3f;
            _glow.enabled = true;
            _glow.range = 6f + 8f * strength;
            _glow.intensity = (2f + 6f * strength) * Random.Range(0.75f, 1.15f);
            if (_crackle != null && _crackle.clip != null)
            {
                _crackle.volume = (0.25f + 0.5f * strength) * Sound.Effects;
                if (!_crackle.isPlaying) _crackle.Play();
            }
            EmitFlames(dt);

            // Engulfed cars light up anything touching them.
            if (Level == 3 && (_spreadCheck -= dt) <= 0f)
            {
                _spreadCheck = 0.4f;
                foreach (var hit in Physics.OverlapSphere(_car.transform.position, SpreadRadius, Layers.CarMask, QueryTriggerInteraction.Ignore))
                    if (hit.attachedRigidbody != null && hit.attachedRigidbody.TryGetComponent<Car>(out var other)
                        && other != _car && !IsBurning(other))
                        Ignite(other);
            }
        }

        /// <summary>
        /// Flames from more places, bigger, the further the fire has spread: the bonnet
        /// at level 1; the engine bay and front wheels at 2; the whole body at 3.
        /// </summary>
        void EmitFlames(float dt)
        {
            _emit -= dt;
            if (_emit > 0f)
                return;
            _emit = Level switch { 1 => 0.06f, 2 => 0.035f, _ => 0.02f };
            var b = _car.Size;
            var t = _car.transform;
            Vector3 local = Level switch
            {
                1 => new Vector3(Random.Range(-0.3f, 0.3f), b.max.y * 0.7f, b.max.z * 0.65f),
                2 => new Vector3(Random.Range(-b.extents.x, b.extents.x) * 0.8f, b.max.y * Random.Range(0.6f, 1f), Random.Range(0.1f, 1f) * b.max.z),
                _ => new Vector3(Random.Range(-b.extents.x, b.extents.x), b.max.y * Random.Range(0.5f, 1.1f), Random.Range(b.min.z, b.max.z) * 0.9f),
            };
            var pos = t.TransformPoint(local);
            // Bigger, denser flames the further it has spread, a column of dark smoke above, and embers.
            Effects.Fire(pos, Vector3.zero, 1 + Level, 0.8f + 0.45f * Level);
            if (Random.value < 0.35f + 0.2f * Level)
                Effects.DamageSmoke(pos + Vector3.up * (1.2f + 0.4f * Level), 4);
            if (Random.value < 0.15f * Level)
                Effects.Sparkle(pos + Vector3.up * 0.5f, Palette.FlameYellow, 2, 1.2f, Vector3.up * 4f);   // embers
        }

        /// <summary>Did the car come through its burn-out (armour, god mode)? Wrecks and exploded cars didn't.</summary>
        static bool Survived(Car car) => car switch
        {
            PlayerCar p => !p.IsDestroyed,
            PoliceCar c => !c.IsWrecked,
            _ => false,
        };

        void OnDestroy()
        {
            if (_glow != null)
                Destroy(_glow.gameObject);
            if (_crackle != null)
                Destroy(_crackle);
        }
    }
}
