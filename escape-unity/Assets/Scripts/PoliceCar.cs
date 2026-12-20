using System;
using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>The kinds of pursuer, in the order they join the chase as the wanted level rises.</summary>
    public enum PursuitUnit { Police, Swat, Humvee, Tank, Helicopter, Boat, Juggernaut, BountyHunter }

    /// <summary>
    /// A pursuer. Ground units drive straight at the player when there is a clear line,
    /// otherwise follow an A* path around buildings and water; they wreck after enough
    /// crashes and stay on the road as burnt-out obstacles. Tanks are slow, heavy and
    /// flatten what they hit. Helicopters fly over everything and follow from above.
    /// </summary>
    public class PoliceCar : Car
    {
        const float CarCrashSpeed = 20f;     // closing speed between cars that causes damage
        const float WallCrashSpeed = 19f;    // only hard wall hits hurt pursuers
        const float StuckTime = 1f;
        const float ReverseTime = 0.8f;
        const float BlockDistance = 5f;
        const float WreckLifetime = 8f;
        const float HeliAltitude = 7f;

        struct UnitSpec
        {
            public CarKind Model;
            public float Speed, Accel, Turn, Mass, Health;
            public bool Sirens;
        }

        static UnitSpec Spec(PursuitUnit u) => u switch
        {
            PursuitUnit.Swat => new() { Model = CarKind.Swat, Speed = 32f, Accel = 28f, Turn = 2.8f, Mass = 2.2f, Health = 6f, Sirens = true },
            PursuitUnit.Humvee => new() { Model = CarKind.Humvee, Speed = 34f, Accel = 30f, Turn = 2.9f, Mass = 2.6f, Health = 8f },
            PursuitUnit.Tank => new() { Model = CarKind.Tank, Speed = 20f, Accel = 14f, Turn = 1.8f, Mass = 14f, Health = 30f },
            PursuitUnit.Boat => new() { Model = CarKind.PoliceBoat, Speed = 30f, Accel = 26f, Turn = 2.4f, Mass = 2.4f, Health = 8f, Sirens = true },
            PursuitUnit.Helicopter => new() { Model = CarKind.Helicopter, Speed = 27f, Accel = 20f, Turn = 2.5f, Mass = 1f, Health = 999f },
            PursuitUnit.BountyHunter => new() { Model = CarKind.Suv, Speed = 37f, Accel = 34f, Turn = 3.2f, Mass = 2.4f, Health = 9f },
            PursuitUnit.Juggernaut => new() { Model = CarKind.Swat, Speed = 35f, Accel = 30f, Turn = 2.6f, Mass = 9f, Health = 28f, Sirens = true },
            _ => new() { Model = CarKind.Police, Speed = 32f, Accel = 32f, Turn = 3.1f, Mass = 1f, Health = 4f, Sirens = true },
        };

        // --- Shared pursuit state: where the police think the player is ---

        /// <summary>Every active pursuer (for abilities that hit all police nearby).</summary>
        public static readonly List<PoliceCar> All = new();
        /// <summary>Whether any pursuer can currently see the player (set by the game each frame).</summary>
        public static bool PlayerSeen = true;
        /// <summary>Where the player was last seen; pursuers search there when they've lost them.</summary>
        public static Vector3 LastKnown;
        static float _blindUntil;
        /// <summary>True while nobody can spot the player (cloaked, just teleported).</summary>
        public static bool Blind => Time.time < _blindUntil;

        /// <summary>The police lose sight of the player for a while and search from lastKnown (if given).</summary>
        /// <summary>Set by LoseTrack(with a point): the game clears its seen-grace once and resets this.</summary>
        public static bool Lost;

        public static void LoseTrack(Vector3? lastKnown, float seconds)
        {
            _blindUntil = Mathf.Max(_blindUntil, Time.time + seconds);
            if (lastKnown.HasValue)
            {
                LastKnown = lastKnown.Value;
                PlayerSeen = false;
                Lost = true;                       // the game drops its "just seen" grace too
            }
        }

        public static void ResetPursuit()
        {
            _blindUntil = 0f;
            PlayerSeen = true;
            Lost = false;
        }

        public event Action<PoliceCar> Wrecked;
        public bool HasSirens { get; private set; }
        public bool IsWrecked { get; private set; }
        public PursuitUnit Unit { get; private set; }
        public bool Flies => Unit == PursuitUnit.Helicopter;
        public bool IsBoat => Unit == PursuitUnit.Boat;

        Func<Rigidbody> _target;      // whatever the player is right now: a vehicle or on foot
        World _world;
        float _health;
        List<Vector3> _path = new();
        float _pathTimer, _stuckTimer, _reverseTimer, _reverseSteer, _flashTime;
        Light _red, _blue, _searchlight;
        Transform _rotor;
        int _redSlot = -1, _blueSlot = -1;
        bool _lastRedOn;
        float _smokeTimer;
        float _stunTimer, _searchTimer, _spinSteer;
        float _empTimer;

        /// <summary>An EMP hit: the car dies for this long (it can still be rammed and wrecked).</summary>
        public void Disable(float seconds) => _empTimer = Mathf.Max(_empTimer, seconds);
        /// <summary>How far the body is held up off the road (the scrapyard magnet has it): only what is drawn moves.</summary>
        public float Lifted { get => ExtraHeight; set => ExtraHeight = value; }
        /// <summary>The scrapyard magnet has this car: nobody gets out of it.</summary>
        public bool HeldByMagnet { get; set; }
        public bool Disabled => _empTimer > 0f;
        int _flank;                   // -1 / 0 / 1: comes at the player from the left, behind or right
        bool _roadblock;
        Vector3 _searchPoint;
        AudioSource _siren;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// <summary>
        /// Spotting the player: anything close by, or further away in front of the
        /// car, with no building in between. Helicopters see everything below them.
        /// </summary>
        public bool CanSeePlayer(Vector3 p)
        {
            if (Unit == PursuitUnit.BountyHunter)
                return !IsWrecked && Vector3.Distance(transform.position, p) < 150f;   // a tracker on your car: no hiding from these
            if (IsWrecked || Blind)
                return false;
            var to = p - transform.position;
            to.y = 0f;
            float d = to.magnitude;
            // Fog and sandstorms hide you: up to half the sight range gone in the thickest haze.
            float haze = 1f - 0.5f * Mathf.Clamp01(Weather.Haze);
            if (d < 35f * Mathf.Lerp(1f, haze, 0.6f))
                return true;                      // close enough to hear the engine, walls or not
            if (Flies)
                return d < 50f * haze;
            bool inView = d < 80f * haze && Vector3.Angle(transform.forward, to) < 65f;
            return inView && !Physics.Linecast(transform.position + Vector3.up, p + Vector3.up, Layers.WallMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Thrown by a shockwave: shoved, damaged, and spun out for a moment.</summary>
        public void Knock(Vector3 velocity, float damage)
        {
            if (IsWrecked || Flies)
                return;
            Body.linearVelocity += velocity;
            _stunTimer = 1.4f;
            _spinSteer = UnityEngine.Random.value < 0.5f ? -1f : 1f;
            TakeDamage(damage);
        }

        /// <summary>Parked across the road waiting for the player; it joins the chase once they get close.</summary>
        public void MakeRoadblock() => _roadblock = true;

        /// <summary>The Police Chief's own cruiser: gold-trimmed, tougher and quicker.</summary>
        public bool Chief { get; private set; }
        /// <summary>Hooked to a tow truck (it moves the wreck now).</summary>
        public bool BeingTowed { get; set; }
        float _wreckClear = -1f;

        /// <summary>A tow truck is on its way: the wreck stays until it's hauled off (60 s at most).</summary>
        public void KeepWreck() => _wreckClear = Time.time + 60f;

        void LateUpdate()
        {
            if (_wreckClear > 0f && Time.time > _wreckClear && !BeingTowed)
                Destroy(gameObject);
        }
        public float SpawnedAt { get; private set; }

        public void MakeChief()
        {
            Chief = true;
            _health = Spec(Unit).Health * 2.5f;
            maxSpeed *= 1.15f;
            acceleration *= 1.15f;
            // The black panels of the livery turn gold; the white body and the lights stay.
            var gold = Materials.Paint(Palette.Hex("FFC83A"), PaintFinish.Gloss);
            var dark = Materials.ForVehicle(Palette.PoliceDark);
            MapBodyMaterials(m => m == dark ? gold : m);
            transform.localScale = Vector3.one * 1.08f;
        }

        /// <summary>Police stop this far from a player on foot (officers get out instead of ramming).</summary>
        public const float OnFootStopDistance = 16f;
        PoliceOfficer _officer;

        /// <summary>An officer from this car is out on foot; the car waits for them.</summary>
        public bool OfficerOut => _officer != null;
        /// <summary>Can an officer get out of this one? (Cars and vans, stopped, not wrecked.)</summary>
        public bool CanDeployOfficer => !IsWrecked && !HeldByMagnet && !Flies && !IsBoat && Unit is not (PursuitUnit.Tank or PursuitUnit.BountyHunter) && _officer == null && Speed < 3f;

        public void DeployOfficer(PoliceOfficer officer) => _officer = officer;

        /// <summary>The officer climbed back in (or was taken out): the car may drive again.</summary>
        public void OfficerBack(PoliceOfficer officer)
        {
            if (_officer == officer)
                _officer = null;
        }

        public void Setup(PursuitUnit unit, Func<Rigidbody> target, World world, float speedMultiplier)
        {
            Unit = unit;
            var spec = Spec(unit);
            // The Juggernaut boss: a black armoured truck a size up from a SWAT van.
            Build(spec.Model, unit == PursuitUnit.Juggernaut ? Palette.Hex("17181D") : unit == PursuitUnit.BountyHunter ? Palette.Hex("101114") : Palette.PoliceBody, Flies ? Layers.Flying : Layers.Police, spec.Mass);
            if (unit == PursuitUnit.Juggernaut)
                transform.localScale = Vector3.one * 1.3f;
            maxSpeed = spec.Speed * speedMultiplier;
            acceleration = spec.Accel * speedMultiplier;
            turnSpeed = spec.Turn;
            _health = spec.Health;
            _target = target;
            _world = world;
            LeavesMarks = !Flies && Unit != PursuitUnit.Boat;
            HasSirens = spec.Sirens;
            SpawnedAt = Time.time;
            _flank = UnityEngine.Random.Range(-1, 2);
            if (spec.Sirens)
            {
                // Each siren starts at a random point in its wail so a convoy doesn't sound in unison.
                _siren = Sound.AddLoop(gameObject, Sound.Siren, spatial: true);
                _siren.dopplerLevel = 0.7f;                 // the wail drops in pitch as it passes you
                if (_siren.clip != null)
                {
                    _siren.volume = 0.45f * Sound.Effects;
                    _siren.pitch = UnityEngine.Random.Range(0.93f, 1.07f);
                    _siren.time = UnityEngine.Random.Range(0f, _siren.clip.length);
                    _siren.Play();
                }
            }
            else if (Flies)
            {
                _siren = Sound.AddLoop(gameObject, Sound.Engine(EngineSound.Rotor), spatial: true);
                if (_siren.clip != null)
                {
                    _siren.volume = 0.5f * Sound.Effects;
                    _siren.pitch = 1.2f;
                    _siren.Play();
                }
            }

            if (spec.Sirens || Flies)
            {
                float top = ModelBounds.max.y + 0.3f + (Flies ? HeliAltitude : 0f);
                _red = MakeLight(Palette.SirenRed, new Vector3(0.35f * VoxelArt.VehicleScale, top, 0f));
                _blue = MakeLight(Palette.SirenBlue, new Vector3(-0.35f * VoxelArt.VehicleScale, top, 0f));
                var mats = ModelRenderer.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == Materials.ForVehicle(Palette.SirenRed)) _redSlot = i;
                    if (mats[i] == Materials.ForVehicle(Palette.SirenBlue)) _blueSlot = i;
                }
            }
            if (Flies)
            {
                Model.localPosition = Vector3.up * HeliAltitude;
                var (mesh, mats) = VoxelArt.Rotor();
                _rotor = new GameObject("Rotor").transform;
                _rotor.SetParent(Model, false);
                _rotor.localPosition = new Vector3(0f, ModelBounds.max.y + 0.05f, 0.5f);
                _rotor.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                _rotor.gameObject.AddComponent<MeshRenderer>().sharedMaterials = mats;
                // A searchlight sweeps the ground below at night.
                _searchlight = new GameObject("Searchlight").AddComponent<Light>();
                _searchlight.transform.SetParent(transform, false);
                _searchlight.transform.localPosition = Vector3.up * (HeliAltitude - 0.5f) + Vector3.forward * 1.5f;
                _searchlight.transform.localRotation = Quaternion.Euler(70f, 0f, 0f);
                _searchlight.type = LightType.Spot;
                _searchlight.spotAngle = 35f;
                _searchlight.range = 40f;
                _searchlight.color = Palette.Headlight;
                _searchlight.shadows = LightShadows.None;
                // ...with a faint visible beam down to the street.
                var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(beam.GetComponent<Collider>());
                beam.name = "Beam";
                _beam = beam.transform;
                _beam.SetParent(_searchlight.transform, false);
                var br = beam.GetComponent<MeshRenderer>();
                br.sharedMaterial = Materials.GlowShared(new Color(1f, 0.97f, 0.85f, 0.1f));
                br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                beam.SetActive(false);
            }
        }

        Light MakeLight(Color c, Vector3 pos)
        {
            var light = new GameObject("Siren").AddComponent<Light>();
            light.transform.SetParent(transform, false);
            light.transform.localPosition = pos;
            light.type = LightType.Point;
            light.color = c;
            light.range = 7f;
            light.intensity = 6f;
            light.shadows = LightShadows.None;
            return light;
        }

        protected override void Update()
        {
            if (IsBoat)
            {
                // Sits low in the water, and ducks right down to pass under a bridge (out of the way of the traffic on it).
                bool under = _world.UnderBridge(transform.position);
                ExtraHeight = Mathf.MoveTowards(ExtraHeight, under ? -1.9f : -0.7f, Time.deltaTime * 4f);
                gameObject.layer = under ? Layers.Ghost : Layers.Police;
                if (Speed > 4f && UnityEngine.Random.value < 0.5f)
                    Effects.Splash(transform.position - transform.forward * ModelBounds.extents.z + Vector3.down * 0.5f, Speed * 0.1f);
            }
            base.Update();
            if (Flies)
            {
                Model.localPosition = Vector3.up * (HeliAltitude + Mathf.Sin(Time.time * 1.7f) * 0.3f);   // hover bob
                _rotor.localRotation = Quaternion.Euler(0f, Time.time * 1400f, 0f);
                _searchlight.enabled = DayNight.Night > 0.05f;
                _searchlight.intensity = 40f * DayNight.Night;
                // Locked on to the player while they can see them; a slow search sweep otherwise.
                var tb = _target?.Invoke();
                Quaternion aim;
                if (tb != null && PlayerSeen && !Blind)
                    aim = Quaternion.LookRotation(tb.position - _searchlight.transform.position);
                else
                {
                    float t = Time.time * 0.7f + _flank;
                    var sweep = transform.position + new Vector3(Mathf.Sin(t) * 12f, 0f, Mathf.Cos(t * 1.3f) * 12f);
                    aim = Quaternion.LookRotation(sweep - _searchlight.transform.position);
                }
                _searchlight.transform.rotation = Quaternion.Slerp(_searchlight.transform.rotation, aim, Time.deltaTime * 3f);
                bool beamOn = DayNight.Night > 0.3f && !IsWrecked;
                if (_beam != null && _beam.gameObject.activeSelf != beamOn)
                    _beam.gameObject.SetActive(beamOn);
                if (beamOn && _beam != null)
                {
                    // A stretched cylinder along the light, reaching the ground.
                    float len = Mathf.Clamp(_searchlight.transform.position.y / Mathf.Max(0.2f, -_searchlight.transform.forward.y), 4f, 40f);
                    _beam.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    _beam.localPosition = new Vector3(0f, 0f, len / 2f);
                    _beam.localScale = new Vector3(1.4f + len * 0.1f, len / 2f, 1.4f + len * 0.1f);
                }
            }
            if (IsWrecked || _red == null)
                return;
            _flashTime += Time.deltaTime;
            bool redOn = _flashTime % 0.4f < 0.2f;
            _red.enabled = redOn;
            _blue.enabled = !redOn;
            if (redOn != _lastRedOn && _redSlot >= 0 && _blueSlot >= 0)
            {
                // The light bar itself glows in sync with the lights it casts.
                _lastRedOn = redOn;
                var mats = ModelRenderer.sharedMaterials;
                mats[_redSlot] = Materials.Emissive(Palette.SirenRed, redOn ? 6f : 0.3f);
                mats[_blueSlot] = Materials.Emissive(Palette.SirenBlue, redOn ? 0.3f : 6f);
                ModelRenderer.sharedMaterials = mats;
            }
            // Badly damaged vehicles smoke from the bonnet.
            if (!Flies && _health < Spec(Unit).Health * (Chief ? 2.5f : 1f) * 0.4f && (_smokeTimer -= Time.deltaTime) <= 0f)
            {
                _smokeTimer = 0.06f;
                Effects.DamageSmoke(transform.position + transform.forward * ModelBounds.extents.z * 0.6f + Vector3.up * ModelBounds.max.y);
            }
        }

        public void TakeDamage(float amount)
        {
            if (IsWrecked || Flies)
                return;
            _health -= amount;
            if (_health <= 0f)
                Wreck();
        }

        bool _pileUp;

        /// <summary>Damage from another police vehicle running into this one.</summary>
        public void PileUpHit(float amount)
        {
            _pileUp = true;
            TakeDamage(amount);
            _pileUp = false;
        }
        /// <summary>Wrecked by running into another police car.</summary>
        public bool WreckedInPileUp { get; private set; }

        void Wreck()
        {
            IsWrecked = true;
            WreckedInPileUp = _pileUp;
            Wrecked?.Invoke(this);
            if (_siren != null)
                _siren.Stop();
            if (_red != null)
                _red.enabled = _blue.enabled = false;
            if (_world.IsWater(transform.position))
            {
                Destroy(gameObject);
                return;
            }
            // Stay put as a burnt-out obstacle for a while.
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            Body.isKinematic = true;
            MapBodyMaterials(_ => Materials.For(Palette.Burnt));
            _wreckClear = Time.time + WreckLifetime;
        }

        protected override void FixedUpdate()
        {
            if (IsWrecked)
                return;
            if (Flies)
            {
                FlyTowardTarget(Time.fixedDeltaTime);
                return;
            }
            base.FixedUpdate();
            if (IsBoat)
                KeepOnWater();
            else if (_world.IsWater(transform.position))
                Wreck();
        }

        Vector3 _lastWater;
        bool _hasLastWater;

        /// <summary>Boats can't leave the water: if one ends up over land, it's put back where it last floated.</summary>
        void KeepOnWater()
        {
            if (_world.IsBoatWater(transform.position, 1f) && _world.IsBoatWater(transform.position + transform.forward * ModelBounds.extents.z * 0.8f))
            {
                _lastWater = transform.position;
                _hasLastWater = true;
            }
            else if (_hasLastWater)
            {
                Body.position = _lastWater;
                Body.linearVelocity = -Body.linearVelocity * 0.3f;
            }
        }

        /// <summary>
        /// Police boats: head for the player's predicted position across open water,
        /// steering away from the shore when it's close ahead. They ram boats and stay
        /// beside swimmers (GameManager has them open fire).
        /// </summary>
        void BoatControls(Rigidbody tb)
        {
            var aim = PlayerSeen ? tb.position + tb.linearVelocity * 0.5f : LastKnown;
            var toAim = aim - transform.position;
            toAim.y = 0f;
            float angle = Vector3.SignedAngle(transform.forward, toAim, Vector3.up) * Mathf.Deg2Rad;
            SteerInput = Mathf.Clamp(angle * 2.5f, -1f, 1f);
            Throttle = 1f;
            HandbrakeOn = false;
            // Shore ahead: turn toward whichever side still has water, and slow down.
            var ahead = transform.position + transform.forward * (ModelBounds.extents.z + 3f + Speed * 0.4f);
            if (!_world.IsBoatWater(ahead))
            {
                bool leftOpen = _world.IsBoatWater(transform.position + Quaternion.Euler(0f, -50f, 0f) * transform.forward * 8f);
                SteerInput = leftOpen ? -1f : 1f;
                Throttle = ForwardSpeed > 6f ? -0.6f : 0.3f;
            }
            // Next to a swimmer: idle alongside rather than running them over.
            if (tb.TryGetComponent<OnFootPlayer>(out _) && toAim.magnitude < 9f)
                Throttle = ForwardSpeed > 1f ? -1f : 0f;
        }

        Transform _beam;

        /// <summary>Helicopters ignore roads: they turn toward the player and close in from above.</summary>
        void FlyTowardTarget(float dt)
        {
            var tb = _target?.Invoke();
            if (tb == null)
                return;
            // Lost the player: circle over where they were last seen.
            var goal = PlayerSeen ? tb.position + tb.linearVelocity * 0.6f
                : LastKnown + Quaternion.Euler(0f, Time.time * 40f, 0f) * Vector3.forward * 18f;
            var to = goal - transform.position;
            to.y = 0f;
            var desired = Vector3.ClampMagnitude(to * 1.2f, maxSpeed);
            Body.linearVelocity = Vector3.MoveTowards(Body.linearVelocity, desired, acceleration * dt);
            if (to.sqrMagnitude > 1f)
                Body.MoveRotation(Quaternion.RotateTowards(Body.rotation, Quaternion.LookRotation(to), turnSpeed * Mathf.Rad2Deg * dt));
            Body.angularVelocity = Vector3.zero;
        }

        protected override void UpdateControls(float dt)
        {
            var tb = _target?.Invoke();
            if (tb == null)
            {
                Throttle = 0f;
                return;
            }
            // Knocked out by an EMP: engine dead, coasting to a stop, sparking.
            if (_empTimer > 0f)
            {
                _empTimer -= dt;
                Throttle = 0f;
                SteerInput = 0f;
                HandbrakeOn = true;
                if (UnityEngine.Random.value < dt * 6f)
                    Effects.Sparkle(transform.position + Vector3.up * (ModelBounds.max.y + 0.2f), Palette.NeonCyan, 2, 0.6f);
                return;
            }
            if (IsBoat)
            {
                BoatControls(tb);
                return;
            }
            // Knocked about or spinning on ice: nobody's steering.
            if (_stunTimer > 0f)
            {
                _stunTimer -= dt;
                Throttle = 0.2f;
                SteerInput = _spinSteer;
                HandbrakeOn = true;
                GripMultiplier = 1f;
                return;
            }
            // Ice and fire the player left behind.
            var hazard = Hazards.At(transform.position);
            GripMultiplier = hazard is HazardType.Ice or HazardType.Oil or HazardType.Water or HazardType.Spill ? 0.04f : 1f;
            if (hazard is HazardType.Ice or HazardType.Oil or HazardType.Water or HazardType.Spill && Speed > 6f)
            {
                _stunTimer = 1f;
                _spinSteer = UnityEngine.Random.value < 0.5f ? -1f : 1f;
            }
            else if (hazard is HazardType.Mud or HazardType.Cement)
            {
                // Bogged down (mud, or wet cement): wheels spinning, barely moving.
                GripMultiplier = 0.5f;
                var v = Body.linearVelocity;
                if (v.magnitude > MudPatches.PoliceSpeed)
                    Body.linearVelocity = Vector3.MoveTowards(v, v.normalized * MudPatches.PoliceSpeed, 45f * dt);
            }
            else if (hazard == HazardType.Fire)
            {
                TakeDamage(dt * 1.6f);
                VehicleFire.Ignite(this);                    // driving through flames sets the car alight
                if (UnityEngine.Random.value < 0.3f)
                    Effects.Fire(transform.position + Vector3.up, Velocity * 0.5f);
            }
            // A player on foot is never run over: pull up short, and (if an officer is out) wait for them.
            bool targetOnFoot = tb.TryGetComponent<OnFootPlayer>(out _);
            float toTarget = Vector3.Distance(transform.position, tb.position);
            if (_officer != null || targetOnFoot && toTarget < OnFootStopDistance)
            {
                Throttle = ForwardSpeed > 0.5f ? -1f : 0f;
                SteerInput = 0f;
                HandbrakeOn = ForwardSpeed > 2f;
                return;
            }
            // A roadblock waits until the player is close, then gives chase.
            if (_roadblock)
            {
                if (Vector3.Distance(transform.position, tb.position) > 14f)
                {
                    Throttle = 0f;
                    SteerInput = 0f;
                    HandbrakeOn = true;
                    return;
                }
                _roadblock = false;
            }
            if (_reverseTimer > 0f)
            {
                _reverseTimer -= dt;
                Throttle = -1f;
                SteerInput = -_reverseSteer;
                HandbrakeOn = false;
                return;
            }

            var aim = AimPoint(tb, dt);
            var toAim = aim - transform.position;
            toAim.y = 0f;
            // Positive angle = target is to the right (clockwise from above).
            float angle = Vector3.SignedAngle(transform.forward, toAim, Vector3.up) * Mathf.Deg2Rad;
            SteerInput = Mathf.Clamp(angle * 2.5f, -1f, 1f);
            Throttle = Mathf.Abs(angle) < 1.9f ? 1f : 0.4f;
            // Slow down for sharp corners instead of slamming into buildings.
            if (Mathf.Abs(angle) > 0.6f && ForwardSpeed > 17f)
                Throttle = -0.4f;
            HandbrakeOn = Mathf.Abs(angle) > 1.2f && ForwardSpeed > 13.5f;
            float dist = Vector3.Distance(transform.position, tb.position);
            float targetSpeed = tb.linearVelocity.magnitude;
            if (Unit != PursuitUnit.Tank)
            {
                // Ease off when closing in, to box the player in rather than pile up.
                if (ForwardSpeed > targetSpeed + 7f + dist)
                    Throttle = -0.5f;
                // Touching a slow player: stop and block instead of bulldozing them.
                if (dist < BlockDistance && targetSpeed < 9f)
                {
                    Throttle = 0f;
                    HandbrakeOn = true;
                }
            }
            // Brake hard if we're about to slide into the water.
            if (_world.IsWater(transform.position + Velocity * 0.45f))
            {
                Throttle = -1f;
                HandbrakeOn = false;
            }

            // Back up when stuck against a wall (but keep pushing when boxing in the player).
            _stuckTimer = Mathf.Abs(ForwardSpeed) < 1.8f && dist > 7f ? _stuckTimer + dt : 0f;
            if (_stuckTimer > StuckTime)
            {
                _stuckTimer = 0f;
                _reverseTimer = ReverseTime;
                _reverseSteer = SteerInput;
            }
        }

        /// <summary>
        /// Where to drive: straight at (or beside, when flanking) the player's predicted
        /// position when there's a clear line, else along an A* path. When the player
        /// has been lost, to the last place they were seen, then around the streets nearby.
        /// </summary>
        Vector3 AimPoint(Rigidbody tb, float dt)
        {
            if (!PlayerSeen)
                return SearchPoint(dt);
            _searchTimer = 0f;
            var targetPos = tb.position;
            float dist = Vector3.Distance(transform.position, targetPos);
            var predicted = targetPos + tb.linearVelocity * Mathf.Clamp(dist / 40f, 0f, 0.8f);
            // Surround: some units aim beside the player's path to cut them off from the side.
            var heading = tb.linearVelocity;
            heading.y = 0f;
            if (_flank != 0 && dist > 10f && dist < 40f && heading.magnitude > 4f)
                predicted += Vector3.Cross(Vector3.up, heading.normalized) * (_flank * 7f);
            if (CanSee(predicted))
            {
                _path.Clear();
                return predicted;
            }
            return PathTo(targetPos, predicted, dt);
        }

        Vector3 SearchPoint(float dt)
        {
            var goal = LastKnown;
            if (_searchTimer > 0f || Vector3.Distance(transform.position, LastKnown) < 10f)
            {
                if ((_searchTimer -= dt) <= 0f)
                {
                    _searchTimer = 4f;
                    _searchPoint = _world.RandomRoadPositionNear(LastKnown, 8f, 40f) ?? LastKnown;
                }
                goal = _searchPoint;
            }
            return CanSee(goal) ? goal : PathTo(goal, goal, dt);
        }

        Vector3 PathTo(Vector3 goal, Vector3 fallback, float dt)
        {
            _pathTimer -= dt;
            if (_pathTimer <= 0f || _path.Count == 0)
            {
                _pathTimer = UnityEngine.Random.Range(0.4f, 0.6f);
                _path = _world.FindPath(transform.position, goal);
            }
            while (_path.Count > 1 && Vector3.Distance(transform.position, _path[0]) < 4.5f)
                _path.RemoveAt(0);
            return _path.Count == 0 ? fallback : _path[0];
        }

        bool CanSee(Vector3 point)
        {
            var from = transform.position + Vector3.up * 0.5f;
            var to = point + Vector3.up * 0.5f;
            if (Physics.Linecast(from, to, Layers.WallMask, QueryTriggerInteraction.Ignore))
                return false;
            return !_world.SegmentCrossesWater(transform.position, point);
        }

        protected override void OnImpact(Collision collision, float impact)
        {
            if (IsWrecked)
                return;
            var other = collision.rigidbody;
            if (other != null)
            {
                // Tanks flatten other pursuers they run into.
                if (Unit == PursuitUnit.Tank && other.TryGetComponent(out PoliceCar cop) && cop.Unit is not (PursuitUnit.Tank or PursuitUnit.Juggernaut))
                    cop.PileUpHit(999f);              // a tank ploughing through a cop is a pile-up too
                // The player's own ram damage is applied by the player; pile-ups with
                // other cars are the main way pursuers get wrecked.
                else if (!other.TryGetComponent<PlayerCar>(out _) && impact > CarCrashSpeed)
                {
                    _pileUp = other.TryGetComponent<PoliceCar>(out _);     // two pursuers ploughed into each other
                    TakeDamage(impact / 30f);
                    _pileUp = false;
                }
            }
            else if (impact > WallCrashSpeed)
                TakeDamage((impact - WallCrashSpeed) / 6.8f);
        }
    }
}
