using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A special vehicle's power, used with the ability key. Each ability is its own
    /// component on the vehicle with a duration (0 = instant), a cooldown, and
    /// Begin / Tick / End steps, so new powers never touch the driving code. The
    /// HUD reads Name, Charge and Ready. Abilities only act through PlayerCar's
    /// public hooks (boost, hop, flight, ghost, teleport).
    /// </summary>
    public abstract class VehicleAbility : MonoBehaviour
    {
        protected PlayerCar Car;

        public abstract string Name { get; }
        public abstract float Cooldown { get; }
        public virtual float Duration => 0f;
        /// <summary>Game speed this ability wants while active (the time machine slows time).</summary>
        public virtual float TimeScale => 1f;

        public float CooldownLeft { get; private set; }
        public float ActiveLeft { get; private set; }
        public bool Active => ActiveLeft > 0f;
        public bool Ready => !Active && CooldownLeft <= 0f;
        /// <summary>For the HUD: time left while active, else how recharged (1 = ready).</summary>
        public float Charge => Active ? ActiveLeft / Duration : 1f - Mathf.Clamp01(CooldownLeft / Cooldown);

        /// <summary>The component that implements each ability (null for None).</summary>
        public static System.Type TypeFor(AbilityType type) => type switch
        {
            AbilityType.Rocket => typeof(RocketAbility),
            AbilityType.TimeJump => typeof(TimeJumpAbility),
            AbilityType.HoverJump => typeof(HoverJumpAbility),
            AbilityType.Stomp => typeof(StompAbility),
            AbilityType.Cloak => typeof(CloakAbility),
            AbilityType.IceTrail => typeof(IceTrailAbility),
            AbilityType.FlameTrail => typeof(FlameTrailAbility),
            AbilityType.Blink => typeof(BlinkAbility),
            AbilityType.ArmorUp => typeof(ArmorUpAbility),
            AbilityType.Fly => typeof(FlyAbility),
            AbilityType.Balloons => typeof(BalloonAbility),
            AbilityType.DonutDecoy => typeof(DonutDecoyAbility),
            AbilityType.TowFlail => typeof(TowFlailAbility),
            AbilityType.ChainLightning => typeof(ChainLightningAbility),
            AbilityType.ShrinkRay => typeof(ShrinkRayAbility),
            AbilityType.DiscoBall => typeof(DiscoBallAbility),
            AbilityType.Burrow => typeof(BurrowAbility),
            AbilityType.Hydraulics => typeof(HydraulicsAbility),
            _ => null,
        };

        public static VehicleAbility Attach(PlayerCar car, AbilityType type)
        {
            var componentType = TypeFor(type);
            if (componentType == null)
                return null;
            var a = (VehicleAbility)car.gameObject.AddComponent(componentType);
            a.Car = car;
            a.Setup();
            return a;
        }

        /// <summary>Uses the ability if it's ready. Returns false (with a "not yet" beep) otherwise.</summary>
        public bool TryActivate()
        {
            if (!Ready || !CanStart())
            {
                Sound.Play(Sfx.Beep, null, 0.5f, 0.7f);
                return false;
            }
            Begin();
            if (Duration > 0f)
                ActiveLeft = Duration;
            else
                CooldownLeft = Cooldown;
            return true;
        }

        /// <summary>Debug menu: ready to use again right now.</summary>
        public void DebugRecharge() => CooldownLeft = 0f;

        /// <summary>Cuts the ability short (the driver got out, or the car blew up).</summary>
        public void ForceEnd()
        {
            if (!Active)
                return;
            ActiveLeft = 0f;
            End(interrupted: true);
            CooldownLeft = Cooldown;
        }

        protected virtual void Setup() { }
        protected virtual bool CanStart() => true;
        protected abstract void Begin();
        protected virtual void Tick(float dt) { }
        protected virtual void End(bool interrupted) { }

        protected virtual void Update()
        {
            float dt = Time.deltaTime;
            if (Active)
            {
                Tick(dt);
                if (!Active)
                    return;                                // Tick ended it early (ForceEnd already ran End)
                ActiveLeft -= dt;
                if (ActiveLeft <= 0f)
                {
                    ActiveLeft = 0f;
                    End(interrupted: false);
                    CooldownLeft = Cooldown;
                }
            }
            else if (CooldownLeft > 0f)
                CooldownLeft -= dt;
        }

        void OnDisable() => ForceEnd();

        protected Vector3 Rear => Car.transform.position - Car.transform.forward * (Car.Size.extents.z + 0.6f);
    }

    /// <summary>Rocket Car: a huge burst of speed with roaring exhaust. Anything it rams is wrecked.</summary>
    public class RocketAbility : VehicleAbility
    {
        public override string Name => "ROCKET";
        public override float Cooldown => 9f;
        public override float Duration => 1.8f;

        protected override void Begin()
        {
            Car.BoostSpeed = 1.9f;
            Car.BoostAccel = 4f;
            Car.Wrecking = true;
            Car.AbilityFlames = true;
            Sound.Play(Sfx.Rocket, null, 1f);
            Effects.Shake(0.6f);
        }

        protected override void Tick(float dt)
        {
            var back = Rear + Vector3.up * 0.7f;
            Effects.Fire(back - Car.transform.right * 0.5f, -Car.transform.forward * 6f, 2);
            Effects.Fire(back + Car.transform.right * 0.5f, -Car.transform.forward * 6f, 2);
        }

        protected override void End(bool interrupted)
        {
            Car.BoostSpeed = Car.BoostAccel = 1f;
            Car.Wrecking = false;
            Car.AbilityFlames = false;
        }
    }

    /// <summary>
    /// Time Machine: time slows while the coils charge and a portal opens ahead; then
    /// the car jumps back to where it was about ten seconds ago. Police lose track
    /// for a few seconds and go looking where you jumped from.
    /// </summary>
    public class TimeJumpAbility : VehicleAbility
    {
        const float RecordInterval = 0.25f;
        const int HistoryLength = 60;          // 15 seconds of positions
        const float JumpBack = 10f;
        const float MinJumpBack = 5f;

        public override string Name => "TIME JUMP";
        public override float Cooldown => 20f;
        public override float Duration => 0.5f;     // in game time, which is slowed: about 1.4 real seconds
        public override float TimeScale => Active ? 0.35f : 1f;

        readonly List<(Vector3 pos, Quaternion rot, float time)> _history = new();
        float _recordTimer;
        (Vector3 pos, Quaternion rot)? _target;
        Transform _portal;

        protected override void Update()
        {
            base.Update();
            if (Active || !Car.ControlsEnabled)
                return;
            // Keep a trail of where the car has been (only safe, on-ground spots).
            if ((_recordTimer -= Time.deltaTime) > 0f)
                return;
            _recordTimer = RecordInterval;
            if (!Car.Flying && !Car.Hopping)
            {
                _history.Add((Car.transform.position, Car.transform.rotation, Time.time));
                if (_history.Count > HistoryLength)
                    _history.RemoveAt(0);
            }
        }

        protected override bool CanStart()
        {
            _target = null;
            if (Car.Flying || Car.Hopping)
                return false;                        // not mid-jump (a mega-ramp launch would carry on from the new spot)
            // The spot closest to ten seconds ago that is still dry and clear.
            float best = float.MaxValue;
            foreach (var h in _history)
            {
                float age = Time.time - h.time;
                if (age < MinJumpBack || Car.World.IsWater(h.pos) || World.IsBlocked(h.pos, 1.3f))
                    continue;
                float score = Mathf.Abs(age - JumpBack);
                if (score < best)
                {
                    best = score;
                    _target = (h.pos, h.rot);
                }
            }
            return _target != null;
        }

        protected override void Begin()
        {
            Sound.Play(Sfx.Portal, null, 1f);
            _portal = SpawnPortal(Car.transform.position + Car.transform.forward * 7f, Car.transform.rotation);
        }

        protected override void Tick(float dt)
        {
            float k = 1f - ActiveLeft / Duration;
            if (_portal != null)
            {
                _portal.position = Car.transform.position + Car.transform.forward * 7f;
                _portal.rotation = Car.transform.rotation * Quaternion.Euler(0f, 0f, Time.time * 200f);
                _portal.localScale = Vector3.one * Mathf.SmoothStep(0.1f, 1f, k);
            }
            GraphicsQuality.SetTimeWarp(k);
            // Energy crackles off the coils and streams into the portal.
            Effects.Sparkle(Car.transform.position + Vector3.up, Palette.TimeGlow, 3, 2f, Car.transform.forward * 8f);
        }

        protected override void End(bool interrupted)
        {
            GraphicsQuality.SetTimeWarp(0f);
            if (_portal != null)
                Destroy(_portal.gameObject, interrupted ? 0f : 0.6f);
            if (interrupted || _target == null)
                return;
            var from = Car.transform.position;
            float speed = Mathf.Max(Car.ForwardSpeed, 10f);
            var (pos, rot) = _target.Value;
            Car.Teleport(pos, rot);
            Car.Rb.linearVelocity = rot * Vector3.forward * speed;
            var exit = SpawnPortal(pos + rot * Vector3.forward * 1.5f, rot);
            Destroy(exit.gameObject, 0.8f);
            Effects.Sparkle(from + Vector3.up, Palette.TimeGlow, 40, 6f);
            Effects.Sparkle(pos + Vector3.up, Palette.NeonCyan, 40, 6f);
            Sound.Play(Sfx.Zap, null, 1f, 0.7f);
            Effects.Shake(0.8f);
            PoliceCar.LoseTrack(from, 4f);
            _history.Clear();
        }

        static Transform SpawnPortal(Vector3 pos, Quaternion rot)
        {
            var (mesh, mats) = VoxelArt.PortalRing();
            var go = new GameObject("Portal");
            go.transform.SetParent(Effects.Instance != null ? Effects.Instance.transform : null, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var light = new GameObject("PortalLight").AddComponent<Light>();
            light.transform.SetParent(go.transform, false);
            light.transform.localPosition = Vector3.up * 2.4f;
            light.type = LightType.Point;
            light.color = Palette.TimeGlow;
            light.range = 14f;
            light.intensity = 10f;
            light.shadows = LightShadows.None;
            return go.transform;
        }
    }

    /// <summary>Hover Car: leaps high over traffic, roadblocks and low walls.</summary>
    public class HoverJumpAbility : VehicleAbility
    {
        public override string Name => "HOVER JUMP";
        public override float Cooldown => 5f;
        protected override bool CanStart() => !Car.Hopping && !Car.Flying;

        protected override void Begin()
        {
            Car.Hop(4.5f, 1.3f);
            Sound.Play(Sfx.Whoosh, null, 1f, 1.3f);
            Effects.Sparkle(Car.transform.position, Palette.NeonCyan, 30, 4f, Vector3.down * 3f);
        }
    }

    /// <summary>Monster Truck: jumps and slams down, blasting nearby police and traffic away.</summary>
    public class StompAbility : VehicleAbility
    {
        const float Range = 16f;

        public override string Name => "STOMP";
        public override float Cooldown => 9f;
        bool _armed;

        protected override void Setup() => Car.Landed += OnLanded;
        protected override bool CanStart() => !Car.Hopping && !Car.Flying;

        protected override void Begin()
        {
            _armed = true;
            Car.Hop(2.4f, 0.75f);
            Sound.Play(Sfx.Whoosh, null, 0.7f, 0.7f);
        }

        void OnLanded()
        {
            if (!_armed)
                return;
            _armed = false;
            var center = Car.transform.position;
            Sound.Play(Sfx.Stomp, null, 1f);
            Effects.Shake(1.2f);
            Effects.Shockwave(center, 22f, 48);
            foreach (var cop in PoliceCar.All.ToArray())
            {
                var away = cop.transform.position - center;
                away.y = 0f;
                if (away.magnitude < Range && !cop.Flies)
                    cop.Knock(away.normalized * Mathf.Lerp(30f, 12f, away.magnitude / Range), 3f);
            }
            foreach (var hit in Physics.OverlapSphere(center, Range, 1 << Layers.Traffic))
                if (hit.attachedRigidbody != null)
                {
                    var away = hit.attachedRigidbody.position - center;
                    away.y = 0f;
                    hit.attachedRigidbody.linearVelocity += away.normalized * 20f;
                }
        }

    }

    /// <summary>Ghost Car: turns see-through, drives through other cars, and police can't see it.</summary>
    public class CloakAbility : VehicleAbility
    {
        public override string Name => "CLOAK";
        public override float Cooldown => 18f;
        public override float Duration => 5f;

        protected override void Begin()
        {
            Car.SetGhost(true);
            Sound.Play(Sfx.Cloak, null, 1f);
            Effects.Sparkle(Car.transform.position + Vector3.up, Palette.NeonMagenta, 30, 4f);
            PoliceCar.LoseTrack(Car.transform.position, Duration);
        }

        protected override void Tick(float dt)
        {
            PoliceCar.LoseTrack(null, 0.2f);
            if (Random.value < 0.3f)
                Effects.Sparkle(Car.transform.position + Vector3.up, Palette.NeonMagenta, 1, 1f);
        }

        protected override void End(bool interrupted)
        {
            Car.SetGhost(false);
            Sound.Play(Sfx.Cloak, null, 0.6f, 1.4f);
        }
    }

    /// <summary>Lays a trail of patches behind the car (ice or fire) while active.</summary>
    public abstract class TrailAbility : VehicleAbility
    {
        protected abstract HazardType Kind { get; }
        protected abstract float PatchLife { get; }
        Vector3 _last;

        public override float Cooldown => 12f;
        public override float Duration => 5f;

        protected override void Begin()
        {
            _last = Vector3.positiveInfinity;
            Sound.Play(Kind == HazardType.Ice ? Sfx.Ice : Sfx.Rocket, null, 0.9f, Kind == HazardType.Ice ? 1f : 1.3f);
        }

        protected override void Tick(float dt)
        {
            var p = Rear;
            if ((p - _last).sqrMagnitude > 2.2f * 2.2f && !Car.Flying && !Car.Hopping)
            {
                Hazards.Add(p, Kind, PatchLife);
                _last = p;
            }
        }
    }

    public class IceTrailAbility : TrailAbility
    {
        public override string Name => "ICE TRAIL";
        protected override HazardType Kind => HazardType.Ice;
        protected override float PatchLife => 8f;
    }

    public class FlameTrailAbility : TrailAbility
    {
        public override string Name => "FLAME TRAIL";
        protected override HazardType Kind => HazardType.Fire;
        protected override float PatchLife => 6f;
    }

    /// <summary>Blinker: vanishes and reappears up to a block ahead, at the furthest clear spot.</summary>
    public class BlinkAbility : VehicleAbility
    {
        public override string Name => "BLINK";
        public override float Cooldown => 5f;
        Vector3 _dest;

        protected override bool CanStart()
        {
            if (Car.Flying || Car.Hopping)
                return false;
            var fwd = Car.transform.forward;
            for (float d = 32f; d >= 12f; d -= 2f)
            {
                var p = Car.transform.position + fwd * d;
                if (p.x < 2f || p.z < 2f || p.x > World.MapSize - 2f || p.z > World.MapSize - 2f)
                    continue;
                if (!Car.World.IsWater(p) && !World.IsBlocked(p, 1.5f))
                {
                    _dest = p;
                    return true;
                }
            }
            return false;
        }

        protected override void Begin()
        {
            var from = Car.transform.position;
            var v = Car.Rb.linearVelocity;
            Effects.Sparkle(from + Vector3.up, Palette.NeonMagenta, 40, 5f);
            Car.Teleport(_dest, Car.transform.rotation);
            Car.Rb.linearVelocity = v;
            Effects.Sparkle(_dest + Vector3.up, Palette.NeonMagenta, 40, 5f);
            Sound.Play(Sfx.Zap, null, 1f);
            PoliceCar.LoseTrack(from, 1f);
        }
    }

    /// <summary>
    /// Transformer: armour plates slide out of the body and a ram drops over the
    /// nose. While armoured the car takes no damage and wrecks police it hits.
    /// </summary>
    public class ArmorUpAbility : VehicleAbility
    {
        const float DeployTime = 0.6f;

        public override string Name => "ARMOR UP";
        public override float Cooldown => 16f;
        public override float Duration => 8f;

        Transform _left, _right, _ram;
        float _deploy, _target;
        Vector3 _sideOut, _ramOut;

        protected override void Setup()
        {
            var (side, ram) = VoxelArt.Armor();
            var b = Car.Size;
            _sideOut = new Vector3(b.extents.x + 0.15f, 0.15f, 0f);
            _ramOut = new Vector3(0f, 0.1f, b.max.z + 0.1f);
            _left = Part(side, "ArmorLeft");
            _right = Part(side, "ArmorRight");
            _right.localRotation = Quaternion.Euler(0f, 180f, 0f);   // turned round so the spikes face outward
            _ram = Part(ram, "Ram");
            Apply();
        }

        Transform Part((Mesh mesh, Material[] mats) model, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Car.ModelTransform, false);
            go.AddComponent<MeshFilter>().sharedMesh = model.mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = model.mats;
            return go.transform;
        }

        protected override void Begin()
        {
            _target = 1f;
            Car.Wrecking = true;
            Car.Invulnerable = true;
            Car.BoostSpeed = 0.95f;
            Sound.Play(Sfx.Door, null, 1f, 0.6f);
            Sound.Play(Sfx.Stomp, null, 0.6f, 1.6f);
        }

        protected override void End(bool interrupted)
        {
            _target = 0f;
            Car.Wrecking = false;
            Car.Invulnerable = false;
            Car.BoostSpeed = 1f;
            Sound.Play(Sfx.Door, null, 1f, 0.8f);
        }

        protected override void Update()
        {
            base.Update();
            if (Mathf.Approximately(_deploy, _target))
                return;
            _deploy = Mathf.MoveTowards(_deploy, _target, Time.deltaTime / DeployTime);
            Apply();
            // Sparks fly from the seams while the panels move.
            if (Random.value < 0.5f)
                Effects.Impact(Car.transform.position + Car.transform.right * (Random.value < 0.5f ? -1f : 1f) + Vector3.up * 0.6f,
                    Vector3.up, 7f, false);
            if (_deploy >= 1f && _target >= 1f)
            {
                Effects.Shake(0.5f);
                Effects.Sparkle(Car.transform.position + Vector3.up, Palette.NeonCyan, 25, 4f);
            }
        }

        /// <summary>Slides the plates between tucked inside the body (0) and bolted on outside (1).</summary>
        void Apply()
        {
            float k = Mathf.SmoothStep(0f, 1f, _deploy);
            bool shown = k > 0.01f;
            _left.gameObject.SetActive(shown);
            _right.gameObject.SetActive(shown);
            _ram.gameObject.SetActive(shown);
            _left.localPosition = Vector3.Lerp(new Vector3(-0.2f, 0.2f, 0f), new Vector3(-_sideOut.x, _sideOut.y, 0f), k);
            _right.localPosition = Vector3.Lerp(new Vector3(0.2f, 0.2f, 0f), new Vector3(_sideOut.x, _sideOut.y, 0f), k);
            _left.localScale = _right.localScale = new Vector3(1f, Mathf.Lerp(0.2f, 1f, k), Mathf.Lerp(0.5f, 1f, k));
            _ram.localPosition = Vector3.Lerp(new Vector3(0f, 0.6f, _ramOut.z - 1f), _ramOut, k);
            _ram.localScale = new Vector3(Mathf.Lerp(0.3f, 1f, k), 1f, 1f);
        }
    }

    /// <summary>Sky Car: its fins swing down into wings, the wheels fold flat and it flies for a while.</summary>
    public class FlyAbility : VehicleAbility
    {
        public override string Name => "FLY";
        public override float Cooldown => 12f;
        public override float Duration => 6f;

        Transform _left, _right;
        float _unfold;

        protected override void Setup()
        {
            var (mesh, mats) = VoxelArt.Wing(Car.Paint);
            float x = Car.Size.extents.x - 0.05f;
            _left = Wing(mesh, mats, new Vector3(-x, 0.55f, 0.1f), 180f);
            _right = Wing(mesh, mats, new Vector3(x, 0.55f, 0.1f), 0f);
        }

        Transform Wing(Mesh mesh, Material[] mats, Vector3 pos, float yaw)
        {
            // The pivot sits at the wing root, so it swings like a hinge.
            var pivot = new GameObject("WingPivot").transform;
            pivot.SetParent(Car.ModelTransform, false);
            pivot.localPosition = pos;
            pivot.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var wing = new GameObject("Wing");
            wing.transform.SetParent(pivot, false);
            wing.transform.localPosition = new Vector3(mesh.bounds.extents.x, 0f, 0f);
            wing.AddComponent<MeshFilter>().sharedMesh = mesh;
            wing.AddComponent<MeshRenderer>().sharedMaterials = mats;
            return pivot;
        }

        protected override bool CanStart() => !Car.Hopping;

        protected override void Begin()
        {
            Car.AbilityFlight = true;
            Car.AbilityFlames = true;
            Sound.Play(Sfx.Whoosh, null, 1f, 0.8f);
            Sound.Play(Sfx.Door, null, 0.8f, 0.7f);
        }

        protected override void Tick(float dt) =>
            Effects.Sparkle(Rear + Vector3.up * (0.6f + Car.Altitude), Palette.NeonCyan, 1, 0.6f, -Car.transform.forward * 4f);

        protected override void End(bool interrupted)
        {
            Car.AbilityFlight = false;
            Car.AbilityFlames = false;
        }

        protected override void Update()
        {
            base.Update();
            // Wings stay out until the car has actually landed.
            _unfold = Mathf.MoveTowards(_unfold, Car.Flying ? 1f : 0f, Time.deltaTime * 1.8f);
            float k = Mathf.SmoothStep(0f, 1f, _unfold);
            // Folded, the wings stand up like fins; unfolded, they're level.
            _left.localRotation = Quaternion.Euler(0f, 180f, Mathf.Lerp(80f, 0f, k));
            _right.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(80f, 0f, k));
            Car.SetWheelFold(k);
        }
    }
}
