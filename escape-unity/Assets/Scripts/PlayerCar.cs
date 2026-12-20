using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The player's vehicle. It drives itself like Escape Road: always on the gas
    /// unless braking; the player steers, drifts and fires nitro. Its stats come
    /// from the equipped vehicle and skin. Flying vehicles take off while nitro is
    /// held; amphibious ones drive on water. Special vehicles carry a
    /// VehicleAbility, which works through the public hooks below (boost, hop,
    /// flight, ghost). Also plays the engine (with gear changes) and skid sounds,
    /// and shows damage: debris on every hit, smoke when hurt, fire on the last heart.
    /// </summary>
    public class PlayerCar : Car
    {
        public const float NitroDuration = 3f;   // seconds of boost from a full tank
        public const float NitroRegen = 0.04f;   // tank fraction refilled per second
        const float NitroSpeed = 1.25f;          // was 1.35: a burst, not a second engine
        public const float NitroRegenDelay = 1.5f;   // the tank only starts refilling this long after you let go
        public const float NitroMinToStart = 0.15f;  // needs this much in the tank to kick in (then it runs to empty)
        float _nitroUsedAt = -10f;
        bool _nitroNeedsRelease;
        const float NitroAccel = 2f;
        const float FlightSpeed = 1.3f;
        const float FlightAltitude = 5f;
        const float WaterSpeed = 1.3f;
        const float BoatWaterDepth = -0.7f;
        const int Gears = 5;

        public bool ControlsEnabled = true;
        public float NitroTank { get; private set; } = 1f;
        public bool NitroActive { get; private set; }
        /// <summary>For tests: behaves as if the nitro button is held down.</summary>
        public bool DebugNitro { get; set; }
        public bool Flying { get; private set; }
        public VehicleDef Vehicle { get; private set; }
        public SkinDef Skin { get; private set; }
        public Color Paint { get; private set; }
        PaintFinish _finish;
        public VehicleAbility Ability { get; private set; }
        public World World;

        // Hooks for abilities.
        public float BoostSpeed = 1f, BoostAccel = 1f;
        /// <summary>Rams wreck police outright (rocket, armour).</summary>
        public bool Wrecking;
        /// <summary>Debug menu: no vehicle takes damage.</summary>
        public static bool GodMode;
        /// <summary>Takes no damage (armour).</summary>
        public bool Invulnerable;
        float _cushionUntil;
        /// <summary>
        /// Thrown by something soft (a pinball bumper): whatever the car CRASHES into in the next moment costs it nothing.
        /// (Only knocks: a train, an explosion, a spike strip, fire or a tank still hurt - or two bumpers would make a
        /// safe room. Timed, and apart from Invulnerable, which the shield and the armour switch on and off.)
        /// </summary>
        public void Cushion(float seconds) => _cushionUntil = Mathf.Max(_cushionUntil, Time.time + seconds);
        public bool AbilityFlames;
        /// <summary>Held true by the sky car's FLY ability: take off, and land once it's released.</summary>
        public bool AbilityFlight;
        public float Altitude => ExtraHeight;
        public bool Ghost { get; private set; }
        /// <summary>Underground (Mole Drill): no flames, no headlights, no ramps, can't be boxed in.</summary>
        public bool Hidden { get; set; }
        /// <summary>The last traffic car this car touched at all (near misses check it).</summary>
        public TrafficCar LastTouched { get; set; }
        /// <summary>A jump (ramp, hover jump, stomp) just touched down.</summary>
        public event System.Action Landed;
        /// <summary>The driven car hit something hard (closing speed); ends a drift combo.</summary>
        public event System.Action<float> Crashed;
        public int Gear { get; private set; } = 1;

        float _baseMaxSpeed, _baseAcceleration, _altitude;
        float _hopT = -1f, _hopDuration, _hopHeight;
        Transform[] _flames;
        Light _headlights;
        Transform _rotor;
        AudioSource _engine, _skid, _turbo, _gravel;
        int _lastGear = 1;
        float _lastThrottle, _boost;
        float _rpm;
        float _damageFxTimer;

        public void Configure(VehicleDef vehicle, SkinDef skin, Color? paint = null, PaintFinish? finish = null)
        {
            Vehicle = vehicle;
            Skin = skin;
            // Fixed liveries (the police cruiser) paint with their own body colour; a paint-shop job wins otherwise.
            Paint = vehicle.Model == CarKind.Police ? Palette.PoliceBody : paint ?? vehicle.Paint ?? skin.Body;
            _finish = finish ?? vehicle.Finish;
            Build(vehicle.Model, Paint, Layers.Player, vehicle.Mass, _finish);
            _baseMaxSpeed = maxSpeed * vehicle.Speed * skin.Speed;
            _baseAcceleration = acceleration * vehicle.Accel;
            turnSpeed *= vehicle.Handling * skin.Handling;
            grip *= vehicle.Handling * skin.Handling;
            BuildFlames();
            Health = vehicle.Hearts;
            if (vehicle.Model == CarKind.Helicopter)
            {
                var (rotorMesh, rotorMats) = VoxelArt.Rotor();
                _rotor = new GameObject("Rotor").transform;
                _rotor.SetParent(Model, false);
                _rotor.localPosition = new Vector3(0f, ModelBounds.max.y + 0.05f, 0.5f);
                _rotor.gameObject.AddComponent<MeshFilter>().sharedMesh = rotorMesh;
                _rotor.gameObject.AddComponent<MeshRenderer>().sharedMaterials = rotorMats;
            }
            // One wide spotlight stands in for both headlights: it lights the road at night.
            _headlights = new GameObject("Headlights").AddComponent<Light>();
            _headlights.transform.SetParent(transform, false);
            _headlights.transform.localPosition = new Vector3(0f, 0.8f, ModelBounds.max.z);
            _headlights.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
            _headlights.type = LightType.Spot;
            _headlights.spotAngle = 78f;
            _headlights.innerSpotAngle = 40f;
            _headlights.range = 30f;
            _headlights.color = Palette.Headlight;
            _headlights.shadows = LightShadows.None;
            _headlights.enabled = false;

            _engine = Sound.AddLoop(gameObject, Sound.Engine(vehicle.Engine), spatial: false);
            _skid = Sound.AddLoop(gameObject, Sound.Skid, spatial: false);
            _gravel = Sound.AddLoop(gameObject, Sound.GravelSkid, spatial: false);
            if (vehicle.Engine is EngineSound.Petrol or EngineSound.Diesel)
                _turbo = Sound.AddLoop(gameObject, Sound.Turbo, spatial: false);
            Ability = VehicleAbility.Attach(this, vehicle.Ability);
        }

        public void AddNitro(float amount) => NitroTank = Mathf.Min(1f, NitroTank + amount);

        public bool Sinking { get; private set; }

        /// <summary>The car went into the water: it stops, slides under and is removed.</summary>
        public void Sink()
        {
            Sinking = true;
            Effects.Splash(transform.position, 12f);
            Sound.Play(Sfx.Splash, transform.position, 1f);
            Effects.Shake(0.6f);
            ControlsEnabled = false;
            Body.linearVelocity *= 0.3f;
            Destroy(gameObject, 2.5f);
        }

        bool OnWater => World != null && (IsBoatHull ? World.IsBoatWater(transform.position) : World.IsWater(transform.position));
        bool _underBridge;

        /// <summary>A real boat (not the hover car): it floats, and can't drive up onto land or the docks.</summary>
        public bool IsBoatHull => Vehicle != null && Vehicle.Model is CarKind.Boat or CarKind.PoliceBoat;
        Vector3 _lastWater;
        bool _hasLastWater;

        protected override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!IsBoatHull || Flying || World == null || Body.isKinematic)
                return;
            // Boats stay in the water: run aground and you're pushed back off the shore. Bow and
            // stern both have to float, so the nose can't ride up onto a bank or a dock.
            var bow = Body.position + transform.forward * ModelBounds.extents.z * 0.85f;
            var stern = Body.position - transform.forward * ModelBounds.extents.z * 0.85f;
            bool under = World.UnderBridge(Body.position);
            if (under != _underBridge)
            {
                _underBridge = under;
                UpdateLayer();                         // under a bridge: no bumping into the cars above
            }
            if (World.IsBoatWater(Body.position, 0.8f) && World.IsBoatWater(bow) && World.IsBoatWater(stern))
            {
                _lastWater = Body.position;
                _hasLastWater = true;
            }
            else if (_hasLastWater)
            {
                var back = _lastWater - Body.position;
                back.y = 0f;
                Body.position = _lastWater;
                // Keep sliding along the shore, but nothing carries on into the land.
                var v = Body.linearVelocity;
                if (back.sqrMagnitude > 0.0001f)
                    v -= Vector3.Project(v, -back.normalized) * (Vector3.Dot(v, -back) > 0f ? 1.3f : 0f);
                Body.linearVelocity = v;
            }
        }

        protected override void UpdateControls(float dt)
        {
            bool nitroHeld = false;
            if (ControlsEnabled)
                _everDriven = true;
            // Black ice (snow) makes you slide too, a bit less than the cops (they also spin out).
            // (Ice, and oil spilt from a drum: no grip. The oil you lay yourself with the power-up is only slippery for the police.)
            var underWheels = !Flying && !Hopping && !IsBoatHull ? Hazards.At(transform.position) : HazardType.None;
            if (underWheels is HazardType.Mud or HazardType.Cement && Body.linearVelocity.magnitude > MudPatches.PlayerSpeed)
                Body.linearVelocity = Vector3.MoveTowards(Body.linearVelocity, Body.linearVelocity.normalized * MudPatches.PlayerSpeed, 55f * Time.deltaTime);   // it drags, harder than the engine pulls
            GripMultiplier = underWheels == HazardType.Spill ? 0.25f : underWheels is HazardType.Mud or HazardType.Cement ? 0.35f
                : underWheels == HazardType.Ice && !(Ability is IceTrailAbility trail && (trail.Active || trail.CooldownLeft > trail.Cooldown - 8f)) ? 0.3f : 1f;   // Frostbite never slips on its own trail
            if (!ControlsEnabled)
            {
                Throttle = 0f;
                SteerInput = 0f;
                HandbrakeOn = true;
            }
            else
            {
                // Escape Road style: the car drives itself and S brakes. Manual driving (Settings): W is the gas.
                bool manual = GraphicsQuality.Settings != null && GraphicsQuality.Settings.manualDrive;
                Throttle = GameInput.Brake.IsPressed() ? -1f : !manual || GameInput.Accelerate.IsPressed() ? 1f : 0f;
                SteerInput = GameInput.Steer.ReadValue<float>();
                // Holding the left mouse button steers toward the cursor (keys win if pressed).
                if (SteerInput == 0f && GameInput.MouseTarget(out var target))
                {
                    var to = target - transform.position;
                    to.y = 0f;
                    float angle = Vector3.SignedAngle(transform.forward, to, Vector3.up) * Mathf.Deg2Rad;
                    SteerInput = Mathf.Clamp(angle * 2.2f, -1f, 1f);
                }
                HandbrakeOn = GameInput.Handbrake.IsPressed();
                nitroHeld = GameInput.Nitro.IsPressed();
            }

            if (DebugNitro)
                nitroHeld = true;                              // tests hold the nitro button this way
            UpdateFlight(nitroHeld, dt);
            // Once a boost has run out with the button still down, it takes a fresh press to fire again
            // (otherwise a held button would surge by itself every few seconds as the tank trickles back).
            if (!nitroHeld)
                _nitroNeedsRelease = false;
            bool wasActive = NitroActive;
            NitroActive = nitroHeld && !_nitroNeedsRelease && (NitroActive ? NitroTank > 0f : NitroTank >= NitroMinToStart)
                          && (Vehicle.CanFly ? Flying : !Flying);   // aircraft boost in the air
            if (wasActive && !NitroActive && nitroHeld)
                _nitroNeedsRelease = true;
            if (NitroActive)
            {
                Throttle = 1f;
                _nitroUsedAt = Time.time;
                NitroTank = Mathf.Max(0f, NitroTank - dt / (NitroDuration * Skin.NitroDuration));
            }
            else if ((!Flying || Vehicle.CanFly) && Time.time > _nitroUsedAt + NitroRegenDelay)   // aircraft refill in the air (they never land while flown)
                NitroTank = Mathf.Min(1f, NitroTank + NitroRegen * Skin.NitroRegen * dt);

            float speed = _baseMaxSpeed * BoostSpeed;
            // A boost pad and nitro don't stack: the bigger of the two wins (so nitro on a pad is never slower).
            float boost = NitroActive ? NitroSpeed : 1f;
            if (Time.time < _padBoostUntil) boost = Mathf.Max(boost, 1.3f);
            speed *= boost;
            if (Flying) speed *= FlightSpeed;
            if (Vehicle.Amphibious && OnWater) speed *= WaterSpeed;
            if (TyresFlat && !Flying)
            {
                speed *= 0.62f;                            // limping on the rims
                if (Speed > 5f && Random.value < dt * 20f)
                    Effects.Sparkle(transform.position - transform.forward * ModelBounds.extents.z * 0.6f + Vector3.up * 0.2f, Palette.Accent, 2, 0.5f, -Velocity * 0.2f);
            }
            maxSpeed = speed;
            acceleration = _baseAcceleration * BoostAccel * (NitroActive || Flying ? NitroAccel : 1f);
        }

        /// <summary>
        /// Flying vehicles: holding nitro takes off and drains the tank. They land
        /// when it's released or empty, but only once over somewhere they can land.
        /// The sky car's FLY ability does the same without using nitro.
        /// While airborne they pass over buildings, water and other cars.
        /// </summary>
        void UpdateFlight(bool nitroHeld, float dt)
        {
            // Jets, helicopters and UFOs are in the air whenever someone is flying them (like
            // Escape Road): they take off as soon as you're in and land when you get out.
            bool wantsFlight = AbilityFlight || Vehicle.CanFly && ControlsEnabled;
            if (wantsFlight && !Hopping)
                SetFlying(true);
            if (!Flying)
                return;
            if (!wantsFlight && CanLandHere())
                SetFlying(false);
            Throttle = 1f;
        }

        bool CanLandHere()
        {
            // Anywhere solid: not water (unless it floats), and not on top of a building, rock or barn.
            return (Vehicle.Amphibious || !World.IsWater(transform.position)) && !World.IsBlocked(transform.position);
        }

        void SetFlying(bool flying)
        {
            if (Flying == flying)
                return;
            Flying = flying;
            UpdateLayer();
        }

        /// <summary>
        /// The Flying layer collides with nothing: buildings, cars and walls pass beneath.
        /// Jumps and the ghost cloak use the Ghost layer: through cars, but not walls.
        /// </summary>
        void UpdateLayer() =>
            gameObject.layer = Flying || _cannon ? Layers.Flying : Hopping || Ghost || _underBridge ? Layers.Ghost : Layers.Player;

        // --- Jumps ---

        public bool Hopping => _hopT >= 0f;
        protected override bool InAir => Hopping;

        /// <summary>Leaps into the air (ramps and jump abilities), keeping its speed, and lands after duration.</summary>
        float _padBoostUntil, _alarmUntil = -10f;
        bool _everDriven;                               // a car you've taken is no longer an innocent parked car

        /// <summary>A car alarm: 5 s of honking and flashing indicators.</summary>
        System.Collections.IEnumerator Alarm()
        {
            _alarmUntil = Time.time + 5f;
            var light = new GameObject("Alarm").AddComponent<Light>();
            light.transform.SetParent(transform, false);
            light.transform.localPosition = Vector3.up * 1.4f;
            light.type = LightType.Point;
            light.range = 8f;
            light.color = Palette.Hex("FFB030");
            light.shadows = LightShadows.None;
            Pedestrian.Scare(transform.position, 10f);
            bool on = false;
            while (Time.time < _alarmUntil && !ControlsEnabled)
            {
                on = !on;
                light.intensity = on ? 6f : 0f;
                if (on)
                    Sound.Play(Sfx.Honk, transform.position, 0.7f, 1.25f);
                yield return new WaitForSeconds(0.45f);
            }
            Destroy(light.gameObject);
        }

        /// <summary>A boost pad: the top speed is lifted 30% for a moment.</summary>
        public void PadBoost(float seconds) => _padBoostUntil = Time.time + seconds;

        float _swell, _swellUntil, _swellNow;

        /// <summary>A wave under the hull: the boat is drawn this much higher for as long as this is called every frame (it is only looks).</summary>
        public void RideSwell(float height)
        {
            _swell = Mathf.Clamp(height, 0f, 1.2f);
            _swellUntil = Time.time + 0.15f;
        }

        float _launchUntil = -1f;
        Vector3 _launchVelocity;

        /// <summary>
        /// A mega-ramp launch: a long, high hop that holds this ground speed the whole way
        /// and sails over the coast railings.
        /// </summary>
        public void Launch(Vector3 velocity, float height, float duration)
        {
            Hop(height, duration);
            if (!Hopping)
                return;
            _launchVelocity = velocity;
            _launchUntil = Time.time + duration;
            if (CurrentWorld != null && !IsBoatHull)
                foreach (var c in GetComponentsInChildren<Collider>())
                    CurrentWorld.IgnoreRails(c);
        }

        bool _cannon;
        /// <summary>Fired from the circus cannon and not down yet.</summary>
        public bool InCannonFlight => _cannon && Hopping;

        /// <summary>
        /// Fired out of a cannon: a launch high over the rooftops. Unlike an ordinary jump it touches nothing at all
        /// until it lands (buildings included), so whoever fires it must aim it at open road.
        /// </summary>
        public void Cannonball(Vector3 velocity, float height, float duration)
        {
            Launch(velocity, height, duration);
            if (!Hopping)
                return;
            _cannon = true;
            UpdateLayer();
        }

        public void Hop(float height, float duration)
        {
            if (Flying)
                return;
            _hopT = 0f;
            _hopHeight = height;
            _hopDuration = duration;
            UpdateLayer();
        }

        void UpdateHop(float dt)
        {
            if (!Hopping)
                return;
            if (_launchUntil > 0f)
                Body.linearVelocity = new Vector3(_launchVelocity.x, Body.linearVelocity.y, _launchVelocity.z);
            _hopT += dt / _hopDuration;
            if (_hopT < 1f)
                return;
            _hopT = -1f;
            _cannon = false;
            if (_launchUntil > 0f)
            {
                _launchUntil = -1f;
                if (CurrentWorld != null && !IsBoatHull)
                    foreach (var c in GetComponentsInChildren<Collider>())
                        CurrentWorld.IgnoreRails(c, false);     // railings are solid again after landing
            }
            UpdateLayer();
            Bump(2.2f);
            Effects.Shockwave(transform.position, 6f, 16);
            Sound.Play(Sfx.Thud, transform.position, 0.8f);
            Effects.Shake(0.35f);
            Landed?.Invoke();
        }

        // --- Ghost ---

        /// <summary>Turns the car see-through (the Ghost Car's cloak).</summary>
        public void SetGhost(bool ghost)
        {
            if (Ghost == ghost)
                return;
            Ghost = ghost;
            MapBodyMaterials(ghost ? Materials.Faded : null);
            UpdateLayer();
        }

        // --- Per frame ---

        protected override void Update()
        {
            float dt = Time.deltaTime;
            if (ControlsEnabled && Ability != null && Time.timeScale > 0f && GameInput.Ability.WasPressedThisFrame())
                Ability.TryActivate();
            UpdateHop(dt);

            if (_rotor != null)
                _rotor.localRotation = Quaternion.Euler(0f, Time.time * (Flying ? 1400f : ControlsEnabled ? 500f : 0f), 0f);
            float beam = ControlsEnabled && !Sinking ? DayNight.Night : 0f;
            _headlights.enabled = beam > 0.02f && !Hidden;
            _headlights.intensity = 30f * beam;

            bool hover = Vehicle.Model == CarKind.HoverCar;
            float targetY = Sinking ? -3f : Flying ? FlightAltitude
                : Vehicle.Amphibious && OnWater && !hover ? (_underBridge ? -1.9f : BoatWaterDepth) : 0f;   // boats duck under bridges
            _altitude = Mathf.Lerp(_altitude, targetY, Mathf.Clamp01(dt * 3f));
            float hop = Hopping ? 4f * _hopT * (1f - _hopT) * _hopHeight : 0f;
            float bob = hover && !Sinking ? Mathf.Sin(Time.time * 3f) * 0.08f : 0f;
            // (A swell under the boat: whoever is lifting it says so every frame; left alone it settles back.)
            _swellNow = Mathf.Lerp(_swellNow, Time.time < _swellUntil ? _swell : 0f, Mathf.Clamp01(dt * 8f));
            ExtraHeight = _altitude + hop + bob + _swellNow;
            ExtraPitch = Hopping ? (0.5f - _hopT) * 22f : 0f;
            base.Update();

            // Boats throw up a wake from the stern; the hover car stirs up spray or glows.
            if (Vehicle.Amphibious && OnWater && Speed > 4f && Random.value < 0.5f)
                Effects.Splash(transform.position - transform.forward * ModelBounds.extents.z + Vector3.down * 0.5f, Speed * 0.1f);
            if (hover && ControlsEnabled && Random.value < 0.3f)
                Effects.Sparkle(transform.position + Vector3.up * (ExtraHeight + 0.2f), Palette.NeonCyan, 1, 0.4f, Vector3.down);

            bool flames = (NitroActive || Flying || AbilityFlames) && !Hidden;
            foreach (var f in _flames)
            {
                f.gameObject.SetActive(flames);
                f.localPosition = new Vector3(f.localPosition.x, 0.4f + ExtraHeight, f.localPosition.z);
                float len = AbilityFlames ? Random.Range(1.4f, 2.2f) : Random.Range(0.6f, 1.1f);
                f.localScale = new Vector3(0.3f, 0.3f, len * 1.3f);
            }
            UpdateAudio(dt);
            UpdateDamageEffects(dt);
        }

        /// <summary>
        /// Engine pitch follows a simulated rev counter through five automatic gears:
        /// it climbs as the car speeds up, drops at each shift, and the engine is
        /// louder on the throttle. Electric and jet engines just whine up with speed.
        /// </summary>
        void UpdateAudio(float dt)
        {
            bool running = ControlsEnabled && !Sinking && !IsDestroyed;
            float ratio = Mathf.Clamp(Mathf.Abs(ForwardSpeed) / Mathf.Max(1f, _baseMaxSpeed), 0f, 1.6f);
            float shift = Mathf.Min(ratio, 0.999f) * Gears;
            Gear = 1 + (int)shift;
            float inGear = shift - (Gear - 1);
            float rpm = Gear == 1 ? Mathf.Lerp(0.12f, 1f, inGear) : Mathf.Lerp(0.42f, 1f, inGear);
            if (ratio >= 1f)
                rpm = 1f + (ratio - 1f) * 0.4f;            // over the limit on nitro: screaming
            _rpm = Mathf.Lerp(_rpm, rpm, Mathf.Clamp01(dt * (rpm < _rpm ? 12f : 6f)));

            float pitch = Vehicle.Engine switch
            {
                EngineSound.Diesel => 0.65f + _rpm * 0.85f,
                EngineSound.Electric => 0.55f + ratio * 1.3f,
                EngineSound.Jet => 0.75f + ratio * 0.5f + (Flying ? 0.3f : 0f),
                EngineSound.Rotor => Flying ? 1.25f : 0.9f + ratio * 0.2f,
                _ => 0.7f + _rpm * 1.45f,
            };
            float throttle = Mathf.Abs(Throttle);
            float volume = running ? (0.22f + 0.28f * throttle + (NitroActive ? 0.1f : 0f)) * Sound.Effects : 0f;
            SetLoop(_engine, volume, pitch, dt);
            // Tyres: a squeal on tarmac, a gravelly scrabble on sand, dirt and grass.
            var surface = CurrentWorld != null ? CurrentWorld.SurfaceAt(transform.position) : Surface.Asphalt;
            bool loose = surface is Surface.Sand or Surface.Dirt or Surface.Grass;
            bool sliding = running && Sliding && !Flying;
            SetLoop(_skid, sliding && !loose ? 0.3f * Sound.Effects : 0f, 0.9f + Mathf.Clamp01(Speed / 30f) * 0.25f, dt * 2f);
            SetLoop(_gravel, sliding && loose ? 0.4f * Sound.Effects : 0f, 0.8f + Mathf.Clamp01(Speed / 30f) * 0.3f, dt * 2f);
            // Turbo: spools up with revs on the throttle; lift off at high revs and it blows off.
            _boost = Mathf.MoveTowards(_boost, running && throttle > 0.5f ? _rpm : 0f, dt * (throttle > 0.5f ? 1.2f : 4f));
            SetLoop(_turbo, running ? _boost * _boost * 0.1f * Sound.Effects : 0f, 0.6f + _boost * 0.9f, dt * 4f);
            if (running && _turbo != null && _lastThrottle > 0.5f && throttle < 0.2f && _boost > 0.55f)
                Sound.Play(Sfx.BlowOff, null, 0.35f * _boost, Random.Range(0.9f, 1.15f));
            // Petrol engines crack and pop on a hard upshift, with a lick of flame from the exhaust.
            if (running && Gear > _lastGear && Throttle > 0.6f && ForwardSpeed > 0f && Vehicle.Engine == EngineSound.Petrol && !Flying && Random.value < 0.55f)
            {
                var exhaust = transform.position - transform.forward * (Size.extents.z + 0.3f) + Vector3.up * 0.45f;
                Sound.Play(Sfx.Backfire, null, 0.45f, Random.Range(0.85f, 1.2f));
                Effects.Fire(exhaust, -transform.forward * 4f, 3, 0.45f);
            }
            _lastGear = Gear;
            _lastThrottle = throttle;
        }

        static void SetLoop(AudioSource src, float volume, float pitch, float dt)
        {
            if (src == null || src.clip == null)
                return;
            src.volume = Mathf.MoveTowards(src.volume, volume, dt * 3f);
            src.pitch = pitch;
            if (src.volume > 0.001f && !src.isPlaying)
                src.Play();
            else if (src.volume <= 0.001f && src.isPlaying)
                src.Stop();
        }

        /// <summary>
        /// Four stages of damage smoke from the bonnet, worse as health drops:
        /// 1 thin white wisps, 2 grey smoke, 3 thick black smoke, 4 black smoke and fire.
        /// </summary>
        public int DamageStage
        {
            get
            {
                if (IsDestroyed || Health >= MaxHearts - 0.05f) return 0;
                float ratio = Health / MaxHearts;
                return Health <= 1f ? 4 : ratio < 0.45f ? 3 : ratio < 0.75f ? 2 : 1;
            }
        }

        void UpdateDamageEffects(float dt)
        {
            int stage = DamageStage;
            if (stage == 0 || Sinking || (_damageFxTimer -= dt) > 0f)
                return;
            // Worse damage puffs more often.
            _damageFxTimer = stage switch { 1 => 0.25f, 2 => 0.12f, 3 => 0.06f, _ => 0.04f };
            var hood = transform.position + transform.forward * (ModelBounds.max.z * 0.6f) + Vector3.up * (ModelBounds.max.y + ExtraHeight);
            Effects.DamageSmoke(hood, stage);
        }

        protected override bool ShakesCamera => ControlsEnabled;
        protected override bool Boosting => NitroActive || AbilityFlames;
        protected override bool SmokeRibbons => ControlsEnabled;

        // --- Health ---

        /// <summary>After a hit you can't be hurt again for this long (so pinballing off a wall isn't instant death).</summary>
        const float DamageCooldown = 1.2f;

        /// <summary>Health in hearts; small knocks take part of a heart.</summary>
        public float Health { get; private set; }
        /// <summary>Hearts shown on the HUD (a partly damaged heart still counts).</summary>
        public int Hearts => Mathf.CeilToInt(Health - 0.001f);
        public int MaxHearts => Vehicle.Hearts;
        /// <summary>The vehicle ran out of hearts and exploded (the driver is thrown clear).</summary>
        public event System.Action<PlayerCar> Destroyed;
        public bool IsDestroyed { get; private set; }
        public override bool CanCatchFire => !IsDestroyed && !Sinking;
        float _lastDamageTime = -10f;

        public void Heal(float hearts)
        {
            Health = Mathf.Min(MaxHearts, Health + hearts);
            if (Health > 1f && !Ghost)
                MapBodyMaterials(null);                    // scorch marks repaired
            if (TryGetComponent<VehicleFire>(out var fire))      // any repair puts a fire out
                fire.Extinguish();                         // and the fire is out
        }

        float _flatUntil;
        /// <summary>Tyres shredded by a spike strip: slower and sparking until they "reinflate" (arcade rules).</summary>
        public bool TyresFlat => Time.time < _flatUntil;

        /// <summary>A hit from outside (a meteor): hearts of damage, through armour/god mode rules.</summary>
        public bool Hit(float hearts)
        {
            _lastDamageTime = -10f;
            return Damage(hearts);
        }

        /// <summary>Drove over a spike strip: half a heart and flat tyres for a while.</summary>
        public void PopTyres(float seconds)
        {
            _flatUntil = Time.time + seconds;
            _lastDamageTime = -10f;                       // the spikes always bite, even right after a crash
            Damage(0.5f);
            Sound.Play(Sfx.Pop, transform.position, 1f, 0.7f);
            Effects.Sparkle(transform.position + Vector3.up * 0.4f, Palette.Accent, 30, 2.5f, Velocity * 0.3f);
        }

        /// <summary>The fire burned the car out: it explodes (armour and god mode still protect it).</summary>
        public void BurnOut()
        {
            _lastDamageTime = -10f;
            Damage(Health + 1f);
        }

        /// <summary>Takes damage (in hearts). Returns false if it was ignored (cooldown, armour, god mode).</summary>
        bool Damage(float hearts)
        {
            if (IsDestroyed || Invulnerable || GodMode || hearts <= 0.01f || Time.time - _lastDamageTime < DamageCooldown)
                return false;
            _lastDamageTime = Time.time;
            bool wasAboveOne = Health > 1f;
            Health = Mathf.Max(0f, Health - hearts);
            Effects.Shake(0.3f + 0.4f * hearts);
            // Bits of bodywork break off; bigger hits throw more.
            Effects.Debris(transform.position + Vector3.up * 0.8f, Paint, 2 + Mathf.RoundToInt(hearts * 4f), Velocity);
            // Down to the last heart: the engine catches fire, and it spreads fast (see VehicleFire).
            if (wasAboveOne && Health <= 1f && Health > 0f)
                VehicleFire.Ignite(this);
            if (wasAboveOne && Health <= 1f && Health > 0f && !Ghost)
            {
                // Down to the last heart: the paint is scorched dark.
                var paint = Materials.Paint(Paint, _finish);
                var scorch = Materials.For(Color.Lerp(Paint, Palette.Burnt, 0.55f));
                MapBodyMaterials(m => m == paint ? scorch : m);
            }
            if (Health > 0f)
                return true;
            IsDestroyed = true;
            ControlsEnabled = false;
            Ability?.ForceEnd();
            MapBodyMaterials(_ => Materials.For(Palette.Burnt));
            Destroyed?.Invoke(this);
            Destroy(gameObject, 6f);
            return true;
        }

        /// <summary>
        /// How hard hits hurt. Scraping a wall or rock does nothing; a solid hit takes
        /// a quarter to half a heart; only a flat-out head-on crash takes a whole one.
        /// Police rams hurt a bit, tanks hurt a lot.
        /// </summary>
        public static float CrashDamage(float impact, float safe, float perHeart) =>
            Mathf.Clamp((impact - safe) / perHeart, 0f, 1f);

        protected override void OnImpact(Collision collision, float impact)
        {
            if (!ControlsEnabled)
            {
                // Parked vehicles neither deal nor take damage - but a parked car's alarm goes off when it's bumped.
                if (impact > 4f && Vehicle != null && Vehicle.Id == "parked" && !_everDriven && !IsDestroyed && Time.time > _alarmUntil + 2f && collision.rigidbody != null)
                    StartCoroutine(Alarm());
                return;
            }
            // (Just flung by a bumper: this knock is free - no hearts, and not a crash either: it does not shake loot off
            // the roof, wipe a drift or bring the police.)
            bool cushioned = Time.time < _cushionUntil;
            if (impact > 8f && !cushioned)
                Crashed?.Invoke(impact);
            var other = collision.rigidbody;
            if (other != null && other.TryGetComponent(out TrafficCar touched))
                LastTouched = touched;                 // even a scrape spoils a near miss on that car
            if (other != null && other.TryGetComponent(out PoliceCar cop))
            {
                // Boats ram each other with normal damage (a SWAT boat used to one-tap police boats as a "crusher").
                bool heavy = cop.Unit is PursuitUnit.Humvee or PursuitUnit.Tank or PursuitUnit.Juggernaut or PursuitUnit.BountyHunter || cop.IsBoat && IsBoatHull;
                bool boss = cop.Unit == PursuitUnit.Juggernaut;
                if (cop.Unit == PursuitUnit.Tank && !Wrecking)
                    Damage(1.5f);                   // nothing shrugs off a tank
                else if (Vehicle.Bulldozer || Wrecking && impact > 4f || Vehicle.Crusher && !heavy && impact > 6f)
                    cop.TakeDamage(boss ? 6f : 999f);   // bulldozers, rockets, armour and monster trucks flatten them (the boss just takes a big hit)
                else
                {
                    if (impact > 14f)
                        cop.TakeDamage(impact / 18f);   // hard rams hurt them...
                    if (!cushioned)
                        Damage(CrashDamage(impact, 8f, 24f));   // ...and you, a little
                }
            }
            else if (other != null)
            {
                if (Wrecking || Vehicle.Crusher)
                {
                    if (impact > 10f)
                        other.linearVelocity += Velocity.normalized * 12f;   // swatted aside
                }
                else if (!cushioned)
                    Damage(CrashDamage(impact, 12f, 30f));       // traffic
            }
            else if (!cushioned)
                Damage(CrashDamage(impact, 14f, 32f));           // walls, buildings, rocks
        }

        void BuildFlames()
        {
            var mat = Materials.Glow(Palette.NitroFlame);
            float rear = ModelBounds.min.z;
            _flames = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                var f = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(f.GetComponent<Collider>());
                f.name = "NitroFlame";
                f.GetComponent<MeshRenderer>().sharedMaterial = mat;
                f.transform.SetParent(transform, false);
                f.transform.localPosition = new Vector3((i == 0 ? -0.35f : 0.35f) * VoxelArt.VehicleScale, 0.4f, rear - 0.45f);
                f.SetActive(false);
                _flames[i] = f.transform;
            }
        }
    }
}
