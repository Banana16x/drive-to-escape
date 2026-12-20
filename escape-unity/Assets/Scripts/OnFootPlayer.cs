using System;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The player out of a vehicle. WASD / arrows / stick run that way on screen; with
    /// nothing pressed they keep running the way they face (auto-run); Ctrl stops, Shift
    /// sprints, holding the left mouse button runs toward the cursor. Three hits from
    /// police gunfire and they're down; a car
    /// running into them only shoves them aside. GameManager can also drive them
    /// through scripted moves (walking to a car door, climbing in, stepping out) with
    /// input switched off. The body is a VoxelPerson.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class OnFootPlayer : MonoBehaviour
    {
        public const float RunSpeed = 15f;           // world units (≈ metres) per second
        public const float SprintSpeed = 21f;
        public const int MaxHealth = 3;               // police shots before you go down
        const float Acceleration = 70f;
        const float Deceleration = 90f;
        const float TurnRate = 900f;                  // degrees per second turning to face where you run
        const float SwimFactor = 0.45f;
        const float HitCooldown = 0.35f;
        const float ShoveSpeed = 4f;                  // a car moving faster than this knocks you aside (running into a parked one doesn't)

        /// <summary>Hit by a bullet (from where). GameManager flashes the screen and checks for death.</summary>
        public event Action<Vector3> Shot;
        public bool ControlsEnabled = true;
        /// <summary>Don't auto-run until a direction is pressed (set after stepping off a boat).</summary>
        public bool WaitForInput;
        public bool Swimming { get; private set; }
        public Rigidbody Body { get; private set; }
        public float Speed => _scripted ? _scriptSpeed : Body.linearVelocity.magnitude;
        /// <summary>True while GameManager is moving the character (getting in or out of a car).</summary>
        public bool Scripted => _scripted;
        public int Health { get; private set; } = MaxHealth;
        public bool IsDown => Health <= 0;
        /// <summary>Chest height, for aiming at.</summary>
        public Vector3 Chest => transform.position + Vector3.up * VoxelPerson.HipHeight * 1.6f;

        World _world;
        SkinDef _skin;
        VoxelPerson _person;
        CapsuleCollider _capsule;
        bool _scripted;
        float _scriptSpeed, _lastHit = -10f, _stunned;

        public void Build(SkinDef skin, World world)
        {
            _skin = skin;
            _world = world;
            gameObject.layer = Layers.Player;

            Body = GetComponent<Rigidbody>();
            Body.mass = 0.4f;
            Body.useGravity = false;
            Body.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            _capsule = gameObject.AddComponent<CapsuleCollider>();
            _capsule.radius = 0.36f;
            _capsule.height = 1.8f;
            _capsule.center = new Vector3(0f, 0.9f, 0f);

            _person = gameObject.AddComponent<VoxelPerson>();
            _person.Build(skin.Body, look: skin.Look);
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            Body.position = position;
            Body.rotation = rotation;
            Body.linearVelocity = Vector3.zero;
        }

        // --- Damage ---

        /// <summary>A bullet hit. Returns true if it counted (not during the short flinch after the last one).</summary>
        public bool TakeHit(Vector3 from)
        {
            if (IsDown || _scripted || Time.time - _lastHit < HitCooldown)
                return false;
            if (_shieldTime > 0f)
            {
                // Bounces off the shield.
                _lastHit = Time.time;
                Sound.Play(Sfx.Ricochet, Chest, 0.8f);
                Effects.Sparkle(Chest, Palette.NeonCyan, 8, 1f);
                return false;
            }
            _lastHit = Time.time;
            Health--;
            _dashTime = 0f;
            var away = transform.position - from;
            away.y = 0f;
            Body.linearVelocity = away.normalized * 6f;         // the hit knocks you back a step
            _stunned = 0.25f;
            if (IsDown)
            {
                ControlsEnabled = false;
                _person.KnockDown(stayDown: true);      // down for good: WASTED
            }
            Shot?.Invoke(from);
            return true;
        }

        // --- Scripted movement (getting in and out of vehicles) ---

        /// <summary>
        /// Hands the character to a script: no input, no collisions (so it can step
        /// through the car's door gap), moved only by ScriptStep.
        /// </summary>
        public void SetScripted(bool scripted)
        {
            _scripted = scripted;
            Body.isKinematic = scripted;
            _capsule.enabled = !scripted;
            if (!scripted)
                Body.linearVelocity = Vector3.zero;
            _scriptSpeed = 0f;
        }

        /// <summary>One scripted frame: put the character here, facing there, moving at speed (for the leg animation).</summary>
        public void ScriptStep(Vector3 position, Vector3 facing, float speed)
        {
            _scriptSpeed = speed;
            facing.y = 0f;
            var rot = facing.sqrMagnitude > 0.001f ? Quaternion.LookRotation(facing) : transform.rotation;
            transform.SetPositionAndRotation(position, rot);
            Body.position = position;
            Body.rotation = rot;
        }

        public void SetCrouch(float amount) => _person.Crouch = amount;
        public void SetVisible(bool visible) => _person.SetVisible(visible);

        // --- On-foot power (from the skin, key E) ---

        public FootPower Power => _skin != null ? _skin.Power : FootPower.None;
        public bool Shielded => _shieldTime > 0f;
        public bool Disguised => _disguiseTime > 0f;
        float _powerCooldown, _dashTime, _shieldTime, _disguiseTime, _sparkleTimer;
        const float DisguiseTime = 10f;
        /// <summary>Raised with the cooldown when the power is used (GameManager carries it over to the next walker).</summary>
        public event Action<float> PowerUsed;
        public void SetPowerCooldown(float seconds) => _powerCooldown = seconds;

        static float CooldownOf(FootPower p) => p switch
        {
            FootPower.Dash => 2.5f,
            FootPower.SmokeBomb => 18f,
            FootPower.Shield => 16f,
            FootPower.Disguise => 25f,
            _ => 0f,
        };

        /// <summary>Name for the HUD (null = no power).</summary>
        public string PowerName => Power switch
        {
            FootPower.Dash => "DASH",
            FootPower.SmokeBomb => "SMOKE BOMB",
            FootPower.Shield => "SHIELD",
            FootPower.Magnet => "CASH MAGNET",
            FootPower.Disguise => "DISGUISE",
            _ => null,
        };
        /// <summary>The magnet is always on; the others are used with E.</summary>
        public bool PowerPassive => Power == FootPower.Magnet;
        public bool PowerReady => !PowerPassive && Power != FootPower.None && _powerCooldown <= 0f;
        public bool PowerActive => PowerPassive || _dashTime > 0f || _shieldTime > 0f || _disguiseTime > 0f;
        public float PowerCharge => CooldownOf(Power) > 0f ? 1f - _powerCooldown / CooldownOf(Power) : 1f;
        public float PowerCooldownLeft => _powerCooldown;

        static readonly Color[] DisguiseShirts =
        {
            Palette.Hex("E0503C"), Palette.Hex("3C7FE0"), Palette.Hex("F2C230"), Palette.Hex("4FB35A"), Palette.Hex("9A5BD1"),
        };

        void UpdatePower(float dt)
        {
            _powerCooldown = Mathf.Max(0f, _powerCooldown - dt);
            _dashTime = Mathf.Max(0f, _dashTime - dt);
            if (_shieldTime > 0f)
            {
                _shieldTime -= dt;
                // A ring of cyan sparkles round the body while the shield is up.
                if ((_sparkleTimer -= dt) <= 0f)
                {
                    _sparkleTimer = 0.06f;
                    var p = Chest + UnityEngine.Random.onUnitSphere * 1.1f;
                    Effects.Sparkle(p, Palette.NeonCyan, 1, 0.2f);
                }
            }
            if (_disguiseTime > 0f && (_disguiseTime -= dt) <= 0f)
            {
                _person.Restyle(_skin.Body, _skin.Look);              // the disguise comes off
                Effects.Sparkle(Chest, Color.white, 12, 1.5f);
            }
            if (ControlsEnabled && !_scripted && !IsDown && PowerReady && Time.timeScale > 0f && GameInput.Ability.WasPressedThisFrame())
                UsePower();
        }

        void UsePower()
        {
            var pos = transform.position;
            switch (Power)
            {
                case FootPower.Dash:
                    _dashTime = 0.4f;
                    Sound.Play(Sfx.Whoosh, pos, 0.8f, 1.3f);
                    Effects.Dust(pos, -transform.forward * 6f);
                    break;
                case FootPower.SmokeBomb:
                    // A thick cloud: police lose sight of you and people nearby scatter.
                    for (int i = 0; i < 24; i++)
                    {
                        var r = UnityEngine.Random.insideUnitCircle * 3f;
                        Effects.DamageSmoke(pos + new Vector3(r.x, 0.4f + UnityEngine.Random.value, r.y), 3);
                    }
                    PoliceCar.LoseTrack(pos, 6f);
                    Pedestrian.Scare(pos, 12f);
                    Sound.Play(Sfx.Pop, pos, 1f, 0.6f);
                    break;
                case FootPower.Shield:
                    _shieldTime = 6f;
                    Sound.Play(Sfx.Zap, pos, 0.8f);
                    break;
                case FootPower.Disguise:
                    // New clothes in a puff: the police lose you while it lasts.
                    _disguiseTime = DisguiseTime;
                    var look = new CharacterLook { Hat = (HatKind)UnityEngine.Random.Range(0, 3), HatColor = DisguiseShirts[UnityEngine.Random.Range(0, DisguiseShirts.Length)], Glasses = UnityEngine.Random.value < 0.5f };
                    _person.Restyle(DisguiseShirts[UnityEngine.Random.Range(0, DisguiseShirts.Length)], look, Palette.Hex("8C6A44"));
                    Effects.Sparkle(Chest, Color.white, 20, 1.5f);
                    PoliceCar.LoseTrack(pos, DisguiseTime);   // blind for as long as it lasts
                    Sound.Play(Sfx.Cloak, pos, 0.8f);
                    break;
            }
            _powerCooldown = CooldownOf(Power);
            PowerUsed?.Invoke(_powerCooldown);
        }

        // --- Running ---

        void FixedUpdate()
        {
            if (_scripted)
                return;
            float dt = Time.fixedDeltaTime;
            _stunned = Mathf.Max(0f, _stunned - dt);
            bool control = ControlsEnabled && _stunned <= 0f;

            // WASD / arrows / stick: run that way on screen (W = up the screen, away from the camera).
            // Nothing pressed: keep running the way you're facing (auto-run). Holding the left
            // mouse button runs toward the cursor. Ctrl stops.
            var input = control ? GameInput.Move.ReadValue<Vector2>() : Vector2.zero;
            Vector3 dir = Vector3.zero;
            if (input.sqrMagnitude > 0.04f)
            {
                var cam = Camera.main != null ? Camera.main.transform : transform;
                var camFwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
                var camRight = Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized;
                dir = Vector3.ClampMagnitude(camRight * input.x + camFwd * input.y, 1f).normalized;
            }
            else if (control && GameInput.MouseTarget(out var target))
            {
                var to = target - transform.position;
                to.y = 0f;
                if (to.magnitude > 0.6f)
                    dir = to.normalized;
            }
            float yaw = 0f;
            if (dir.sqrMagnitude > 0.01f)
            {
                // Turn quickly to face the chosen direction.
                float angle = Vector3.SignedAngle(transform.forward, dir, Vector3.up);
                yaw = Mathf.Clamp(angle, -TurnRate * dt, TurnRate * dt);
                Body.MoveRotation(Body.rotation * Quaternion.Euler(0f, yaw, 0f));
            }

            bool stop = !control || GameInput.Handbrake.IsPressed();
            if (WaitForInput)
            {
                // Just stepped off a boat onto a dock: stand still until a direction is pressed.
                if (dir.sqrMagnitude > 0.01f) WaitForInput = false;
                else stop = true;
            }
            bool sprint = control && GameInput.Nitro.IsPressed() && !Swimming;
            float top = stop ? 0f : (sprint ? SprintSpeed : RunSpeed) * _skin.Run * (Swimming ? SwimFactor : 1f);
            if (_dashTime > 0f && control && !Swimming)
                top = SprintSpeed * 1.8f * _skin.Run;                  // dash: a burst well past a sprint
            var forward = Quaternion.Euler(0f, yaw, 0f) * transform.forward;
            var current = Body.linearVelocity;
            current.y = 0f;
            var wanted = forward * top;
            // Snappy: speed up hard, stop even harder; while flinching, the knock-back carries you.
            float rate = _stunned > 0f ? 10f : wanted.sqrMagnitude > current.sqrMagnitude ? Acceleration : Deceleration;
            if (_dashTime > 0f && control)
                rate = Acceleration * 4f;
            Body.linearVelocity = Vector3.MoveTowards(current, wanted, rate * dt);
            Body.angularVelocity = Vector3.zero;
        }

        void Update()
        {
            Swimming = !_scripted && _world != null && _world.IsWater(transform.position, 0.3f);
            _person.Swimming = Swimming;
            _person.Animate(Speed, Time.deltaTime);
            UpdatePower(Time.deltaTime);
        }

        /// <summary>
        /// A car driving into you shoves you aside (no damage): you're never simply run
        /// over. Only a car that is itself being driven at you counts: running into a
        /// parked or stopped car (and pushing it) never knocks you down.
        /// </summary>
        void OnCollisionEnter(Collision collision)
        {
            var rb = collision.rigidbody;
            if (rb == null || !rb.TryGetComponent<Car>(out var car) || !IsDriven(car))
                return;
            var away = transform.position - rb.position;
            away.y = 0f;
            // Its own speed toward you (a car you pushed moves away, so it doesn't count).
            float closing = Vector3.Dot(rb.linearVelocity, away.normalized);
            if (closing < ShoveSpeed || rb.linearVelocity.magnitude < ShoveSpeed)
                return;
            var side = Vector3.Cross(Vector3.up, rb.linearVelocity).normalized;
            if (Vector3.Dot(side, away) < 0f)
                side = -side;                                    // thrown to whichever side you were on
            Body.linearVelocity = side * 9f + away.normalized * 3f;
            _dashTime = 0f;
            _stunned = 0.6f;
            _person.KnockDown();
            Sound.Play(Sfx.Thud, transform.position, 0.6f);
        }

        /// <summary>Is someone driving it? (Traffic and police yes, unless wrecked; your own cars only while you're in them.)</summary>
        static bool IsDriven(Car car) => car switch
        {
            PlayerCar p => p.ControlsEnabled,
            PoliceCar c => !c.IsWrecked,
            TrafficCar t => t.CanCatchFire,
            _ => false,
        };
    }
}
