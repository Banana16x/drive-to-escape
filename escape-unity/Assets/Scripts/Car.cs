using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Shared arcade car physics on the ground plane. Each physics step reads the
    /// Rigidbody's velocity (so crashes and pushes from the physics engine carry
    /// through), applies steering, throttle and tyre grip, and writes it back.
    /// Subclasses set Throttle / SteerInput / HandbrakeOn in UpdateControls().
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public abstract class Car : MonoBehaviour
    {
        public float maxSpeed = 36f;
        public float maxReverseSpeed = 11f;
        public float acceleration = 34f;
        public float brakeForce = 60f;
        public float turnSpeed = 3.4f;       // radians/sec at full steer and speed
        public float grip = 11f;             // how fast sideways sliding is cancelled
        public float driftGrip = 2f;         // grip while the handbrake is held
        public float drag = 0.6f;

        // Controls, each step: throttle -1..1, steer -1 (left)..1 (right).
        protected float Throttle;
        protected float SteerInput;
        protected bool HandbrakeOn;

        /// <summary>Tyre grip scale: ice patches drop it close to zero.</summary>
        public float GripMultiplier = 1f;

        protected Rigidbody Body;
        protected Transform Model;
        protected MeshRenderer ModelRenderer;
        protected Bounds ModelBounds;
        /// <summary>Height of the whole vehicle above the road (jumps, flight, floating on water).</summary>
        protected float ExtraHeight;
        /// <summary>Extra nose-up tilt in degrees (taking off from a ramp).</summary>
        protected float ExtraPitch;
        float _roll, _pitch, _lastForwardSpeed, _wheelSpin, _rideHeight, _wheelScale = 1f;
        float _suspY, _suspV, _wheelFold;      // body bounce on its springs; wheels folded flat (0..1)
        Transform _wheelRoot;
        Transform[] _wheels = System.Array.Empty<Transform>();
        bool[] _frontWheel;
        int _tailIndex = -1, _reverseIndex = -1;
        Material _tailNormal, _reverseNormal;
        bool _sliding, _lightsBraking, _lightsReversing;
        TrailRenderer[] _trails;

        /// <summary>Set by the game so cars can tell what surface they're on (dust on grass).</summary>
        public static World CurrentWorld;
        /// <summary>Cars that leave skid marks and tyre smoke (player and police).</summary>
        protected bool LeavesMarks = true;

        static PhysicsMaterial _slick;

        public Rigidbody Rb => Body;
        public Vector3 Velocity => Body.linearVelocity;
        public float Speed => Body.linearVelocity.magnitude;
        public float ForwardSpeed => Vector3.Dot(Body.linearVelocity, transform.forward);
        public Transform ModelTransform => Model;
        public MeshRenderer BodyRenderer => ModelRenderer;
        public Bounds Size => ModelBounds;
        public CarKind Kind { get; private set; }
        /// <summary>The colour the car was built in (for stealing it: the stolen copy looks the same).</summary>
        public Color BodyColor { get; private set; }

        /// <summary>Gives the car its voxel model, collider and Rigidbody.</summary>
        protected void Build(CarKind kind, Color color, int layer, float mass, PaintFinish finish = PaintFinish.Gloss)
        {
            BodyColor = color;
            Kind = kind;
            var (mesh, mats) = VoxelArt.Car(kind, color, finish);
            ModelBounds = mesh.bounds;
            Model = new GameObject("Model").transform;
            Model.SetParent(transform, false);
            _rideHeight = VoxelArt.RideHeight(kind);
            Model.localPosition = Vector3.up * _rideHeight;
            Model.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            ModelRenderer = Model.gameObject.AddComponent<MeshRenderer>();
            ModelRenderer.sharedMaterials = mats;
            FindLightSlots(mats);
            BuildDoor(kind, color, finish);
            BuildWheels(kind, color);

            if (_slick == null)
                _slick = new PhysicsMaterial("CarSlick")
                {
                    dynamicFriction = 0f, staticFriction = 0f, bounciness = 0.15f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounceCombine = PhysicsMaterialCombine.Average,
                };
            var box = gameObject.AddComponent<BoxCollider>();
            // Capped to car size, so wings and blades don't make a huge hitbox.
            box.center = new Vector3(0f, 0.55f * VoxelArt.VehicleScale, 0f);
            float s = VoxelArt.VehicleScale;
            box.size = new Vector3(Mathf.Min(ModelBounds.size.x, 2f * s) * 0.9f, 1f * s, Mathf.Min(ModelBounds.size.z, 5.6f * s) * 0.95f);
            box.sharedMaterial = _slick;
            if (kind is CarKind.Boat or CarKind.PoliceBoat && CurrentWorld != null)
                CurrentWorld.IgnoreRails(box);                   // boats slip under the bridges

            Body = GetComponent<Rigidbody>();
            Body.mass = mass;
            Body.useGravity = false;
            Body.linearDamping = 0f;
            Body.angularDamping = 0f;
            Body.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            gameObject.layer = layer;
        }

        /// <summary>
        /// Moves the car instantly. With interpolation on, setting only the Transform
        /// is overwritten by the Rigidbody, so both are set.
        /// </summary>
        /// <summary>How many times this car has been teleported (blink, time jump, respawn...): timed things use it to spot a jump.</summary>
        public int TeleportCount { get; private set; }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            TeleportCount++;
            transform.SetPositionAndRotation(position, rotation);
            Body.position = position;
            Body.rotation = rotation;
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
        }

        protected abstract void UpdateControls(float dt);

        /// <summary>Called on every collision with the closing speed along the contact normal.</summary>
        protected virtual void OnImpact(Collision collision, float impact) { }

        protected virtual void FixedUpdate()
        {
            if (Body.isKinematic)
                return;
            float dt = Time.fixedDeltaTime;
            UpdateControls(dt);

            var v = Body.linearVelocity;
            v.y = 0f;
            if (InAir)
            {
                // Airborne: momentum carries on, with only a little steering and no grip or brakes.
                Body.angularVelocity = new Vector3(0f, SteerInput * turnSpeed * 0.3f, 0f);
                Body.linearVelocity = v;
                return;
            }
            var fwd = transform.forward;
            float speed = Vector3.Dot(v, fwd);

            // Steering only works while moving, and reverses when driving backwards.
            float steerStrength = Mathf.Clamp01(Mathf.Abs(speed) / 6f);
            float turn = SteerInput * turnSpeed * steerStrength * (speed >= 0f ? 1f : -1f);
            if (HandbrakeOn)
                turn *= 1.4f;
            Body.angularVelocity = new Vector3(0f, turn, 0f);
            fwd = Quaternion.Euler(0f, turn * dt * Mathf.Rad2Deg, 0f) * fwd;   // heading after this step
            speed = Vector3.Dot(v, fwd);

            if (Throttle > 0f)
            {
                // The engine only pushes up to top speed; anything above that (after nitro) eases off below.
                if (speed < maxSpeed)
                    v += fwd * Mathf.Min(acceleration * Throttle * dt, maxSpeed - speed);
            }
            else if (Throttle < 0f)
                v += fwd * ((speed > 0.5f ? brakeForce : acceleration * 0.6f) * Throttle * dt);

            var forwardPart = fwd * Vector3.Dot(v, fwd);
            var sidePart = v - forwardPart;
            sidePart = Vector3.Lerp(sidePart, Vector3.zero, Mathf.Clamp01((HandbrakeOn ? driftGrip : grip) * GripMultiplier * Weather.Grip * dt));
            float d = drag + (HandbrakeOn ? 1.2f : 0f) + (Throttle == 0f ? 0.8f : 0f);
            forwardPart *= Mathf.Max(0f, 1f - d * dt);
            v = forwardPart + sidePart;

            float fs = Vector3.Dot(v, fwd);
            if (fs > maxSpeed)
                v -= fwd * ((fs - maxSpeed) * Mathf.Clamp01(4f * dt));   // ease down, e.g. when nitro ends
            else if (fs < -maxReverseSpeed)
                v -= fwd * (fs + maxReverseSpeed);
            Body.linearVelocity = Vector3.ClampMagnitude(v, maxSpeed * 1.5f);
        }


        // --- Driver's door and body materials ---

        Transform _doorPivot;
        Vector3 _hinge;                      // door hinge in the car's own space
        MeshRenderer _doorRenderer;
        Material[] _bodyMaterials, _doorMaterials;

        /// <summary>Template cars have a driver's door that can swing open (entering and leaving).</summary>
        public bool HasDoor => _doorPivot != null;

        void BuildDoor(CarKind kind, Color color, PaintFinish finish)
        {
            _bodyMaterials = ModelRenderer.sharedMaterials;
            var door = VoxelArt.Door(kind, color, finish);
            if (door == null)
                return;
            var (mesh, mats, hinge) = door.Value;
            _hinge = hinge;
            _doorPivot = new GameObject("DriverDoor").transform;
            _doorPivot.SetParent(Model, false);
            _doorPivot.localPosition = hinge;
            var panel = new GameObject("Panel");
            panel.transform.SetParent(_doorPivot, false);
            panel.transform.localPosition = -hinge;
            panel.AddComponent<MeshFilter>().sharedMesh = mesh;
            _doorRenderer = panel.AddComponent<MeshRenderer>();
            _doorRenderer.sharedMaterials = mats;
            _doorMaterials = mats;
        }

        /// <summary>Swings the driver's door: 0 = shut, 1 = wide open (75°, hinged at its front edge).</summary>
        public void SetDoorOpen(float open)
        {
            if (_doorPivot != null)
                _doorPivot.localRotation = Quaternion.Euler(0f, 75f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(open)), 0f);
        }

        /// <summary>Where someone stands to get in or out on the driver's side (world space).</summary>
        public Vector3 DoorStandPoint => transform.TransformPoint(HasDoor
            ? new Vector3(_hinge.x - 1.1f, 0f, _hinge.z - 0.55f)
            : new Vector3(-ModelBounds.extents.x - 1.1f, 0f, ModelBounds.extents.z * 0.25f));

        /// <summary>The driver's seat (world space, at ground level).</summary>
        public Vector3 SeatPoint => transform.TransformPoint(HasDoor
            ? new Vector3(_hinge.x + 0.6f, 0f, _hinge.z - 0.7f)
            : Kind == CarKind.Motorbike ? new Vector3(0f, 0f, -ModelBounds.extents.z * 0.25f)     // the saddle is behind the middle
            : new Vector3(-ModelBounds.extents.x * 0.4f, 0f, ModelBounds.extents.z * 0.25f));

        /// <summary>
        /// Recolours the whole vehicle, door included: map turns each original material
        /// into the one to show (ghost, scorched, burnt); null puts the originals back.
        /// </summary>
        System.Func<Material, Material> _materialMap;

        /// <summary>Hides the voxel body (and its door): for vehicles that are dressed up entirely in their own parts.</summary>
        protected void HideBody()
        {
            ModelRenderer.enabled = false;
            if (_doorRenderer != null)
                _doorRenderer.enabled = false;
        }

        protected void MapBodyMaterials(System.Func<Material, Material> map)
        {
            _materialMap = map;
            ModelRenderer.sharedMaterials = Mapped(_bodyMaterials, map);
            if (_doorRenderer != null)
                _doorRenderer.sharedMaterials = Mapped(_doorMaterials, map);
            _lightsBraking = _lightsReversing = false;     // brake lights re-applied through the new map
        }

        static Material[] Mapped(Material[] source, System.Func<Material, Material> map)
        {
            var result = (Material[])source.Clone();
            if (map != null)
                for (int i = 0; i < result.Length; i++)
                    result[i] = map(result[i]);
            return result;
        }
        /// <summary>Can this vehicle be set on fire? (Not once it is a wreck or already burnt out.)</summary>
        public virtual bool CanCatchFire => !Body.isKinematic;

        /// <summary>True while the vehicle is off the ground (a jump): no grip, little steering.</summary>
        protected virtual bool InAir => false;

        // --- Visuals: wheels, suspension, lights, tyre marks ---

        /// <summary>Kicks the body down on its springs (landings, kerbs, crashes).</summary>
        public void Bump(float strength) => _suspV -= strength;

        /// <summary>Folds the wheels flat under the car (0 = driving, 1 = flat, for flight).</summary>
        public void SetWheelFold(float fold) => _wheelFold = Mathf.Clamp01(fold);

        void BuildWheels(CarKind kind, Color color)
        {
            _wheelRoot = new GameObject("Wheels").transform;
            _wheelRoot.SetParent(transform, false);
            var layout = VoxelArt.WheelLayout(kind, color);
            if (layout.Length == 0)
                return;
            var (mesh, mats) = VoxelArt.Wheel();
            _wheelScale = VoxelArt.WheelScale(kind);
            _wheels = new Transform[layout.Length];
            _frontWheel = new bool[layout.Length];
            for (int i = 0; i < layout.Length; i++)
            {
                // Pivot at the axle; the mesh is offset so it spins around its centre.
                var pivot = new GameObject("Wheel").transform;
                pivot.SetParent(_wheelRoot, false);
                pivot.localPosition = layout[i].pos;
                pivot.localScale = Vector3.one * _wheelScale;
                var wheel = new GameObject("Tire");
                wheel.transform.SetParent(pivot, false);
                wheel.transform.localPosition = new Vector3(0f, -VoxelArt.WheelRadius, 0f);
                bool left = layout[i].pos.x < 0f;
                if (left)
                    wheel.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // rim faces outward
                wheel.AddComponent<MeshFilter>().sharedMesh = mesh;
                wheel.AddComponent<MeshRenderer>().sharedMaterials = mats;
                _wheels[i] = pivot;
                _frontWheel[i] = layout[i].front;
            }
        }

        /// <summary>Remembers which sub-meshes are the tail and reverse lights, to light them up.</summary>
        void FindLightSlots(Material[] mats)
        {
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == Materials.ForVehicle(Palette.Taillight)) { _tailIndex = i; _tailNormal = mats[i]; }
                if (mats[i] == Materials.ForVehicle(Palette.ReverseLight)) { _reverseIndex = i; _reverseNormal = mats[i]; }
            }
        }

        protected virtual void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;
            float fwdSpeed = ForwardSpeed;

            // Body: lean outward in turns, squat under acceleration, dive under braking.
            float accel = (fwdSpeed - _lastForwardSpeed) / dt;
            _lastForwardSpeed = fwdSpeed;
            // Cars lean out a little in turns; a motorbike leans well INTO them.
            float rollTarget = SteerInput * Mathf.Clamp01(Mathf.Abs(fwdSpeed) / maxSpeed) * (Kind == CarKind.Motorbike ? -28f : 4f);
            float pitchTarget = Mathf.Clamp(-accel * 0.09f, -3.5f, 3.5f);
            _roll = Mathf.Lerp(_roll, rollTarget, Mathf.Clamp01(dt * 6f));
            _pitch = Mathf.Lerp(_pitch, pitchTarget, Mathf.Clamp01(dt * 5f));
            Model.localRotation = Quaternion.Euler(_pitch - ExtraPitch, 0f, _roll);

            // Suspension: a damped spring the body bounces on. Rough ground (sand, dirt,
            // grass) keeps jiggling it; landings and crashes kick it with Bump().
            if (!InAir && CurrentWorld != null && Speed > 4f && Random.value < dt * 8f)
            {
                var surface = CurrentWorld.SurfaceAt(transform.position);
                if (surface is Surface.Sand or Surface.Dirt or Surface.Grass)
                    _suspV -= Random.Range(0.3f, 0.9f) * Mathf.Clamp01(Speed / 20f);
            }
            _suspV += (-_suspY * 140f - _suspV * 11f) * dt;
            _suspY = Mathf.Clamp(_suspY + _suspV * dt, -0.18f, 0.12f);
            Model.localPosition = Vector3.up * (_rideHeight + ExtraHeight + _suspY);
            _wheelRoot.localPosition = Vector3.up * ExtraHeight;

            // Wheels: roll with speed, front wheels steer, and fold flat for flight.
            _wheelSpin = (_wheelSpin + fwdSpeed * dt / (VoxelArt.WheelRadius * _wheelScale) * Mathf.Rad2Deg) % 360f;
            for (int i = 0; i < _wheels.Length; i++)
            {
                float fold = _wheelFold * (_wheels[i].localPosition.x < 0f ? 90f : -90f);
                _wheels[i].localRotation = Quaternion.Euler(0f, _frontWheel[i] ? SteerInput * 28f : 0f, fold)
                                           * Quaternion.Euler(_wheelFold > 0.5f ? 0f : _wheelSpin, 0f, 0f);
            }

            UpdateLights(fwdSpeed);
            // Wet roads: spray off the tyres.
            if (LeavesMarks && Weather.Wetness > 0.3f && !InAir && Speed > 8f && Random.value < 0.35f)
                Effects.Splash(transform.position - transform.forward * ModelBounds.extents.z * 0.7f, Weather.Wetness * 2f);
            if (LeavesMarks && !Body.isKinematic && !InAir && ExtraHeight < 0.3f)
                UpdateTyreMarks(fwdSpeed);
            else
                SetSmokeTrails(false);       // wrecked or parked: stop trailing smoke
        }

        Material Map(Material m) => _materialMap != null ? _materialMap(m) : m;

        void UpdateLights(float fwdSpeed)
        {
            if (_tailIndex < 0 && _reverseIndex < 0 || Body.isKinematic)
                return;
            bool braking = Throttle < 0f && fwdSpeed > 0.5f || HandbrakeOn && fwdSpeed > 1f;
            bool reversing = Throttle < 0f && fwdSpeed <= 0.5f;
            if (braking == _lightsBraking && reversing == _lightsReversing)
                return;                              // only touch materials when the state changes
            _lightsBraking = braking;
            _lightsReversing = reversing;
            var mats = ModelRenderer.sharedMaterials;
            if (_tailIndex >= 0)
                mats[_tailIndex] = Map(braking ? Materials.Emissive(Palette.Taillight, 4f) : _tailNormal);
            if (_reverseIndex >= 0)
                mats[_reverseIndex] = Map(reversing ? Materials.Emissive(Palette.ReverseLight, 3f) : _reverseNormal);
            ModelRenderer.sharedMaterials = mats;
        }

        /// <summary>Sliding, drifting or braking hard leaves marks and tyre smoke; grass kicks up dust.</summary>
        void UpdateTyreMarks(float fwdSpeed)
        {
            var v = Body.linearVelocity;
            float slip = Mathf.Abs(Vector3.Dot(v, transform.right));
            bool hardBrake = Throttle < 0f && fwdSpeed > 12f;
            bool sliding = slip > 4f || HandbrakeOn && v.magnitude > 6f || hardBrake;
            // Rear tyres: scaled to the car, so buses and sports cars both mark from their own wheels.
            float rearZ = ModelBounds.extents.z * 0.6f, halfTrack = Mathf.Min(ModelBounds.extents.x, 1.6f) * 0.75f;
            var back = transform.position - transform.forward * rearZ;
            var left = back - transform.right * halfTrack;
            var right = back + transform.right * halfTrack;

            // Hard surfaces take skid marks and tyre smoke; loose ground (sand, dirt, grass) kicks up dust.
            var surface = CurrentWorld != null ? CurrentWorld.SurfaceAt(transform.position) : Surface.Asphalt;
            bool hard = surface is Surface.Asphalt or Surface.Pavement;
            bool onGrass = !hard;
            // White smoke ribbons stream from the rear tyres, like Escape Road.
            // Only the player trails long smoke ribbons; a dozen cops all doing it is a mess.
            SetSmokeTrails((sliding && !onGrass || Boosting) && SmokeRibbons);
            if (sliding && !onGrass)
            {
                Effects.Skid(this, left, right);
                if (Random.value < (SmokeRibbons ? 0.25f : 0.07f))
                    Effects.TireSmoke(Random.value < 0.5f ? left : right, v, SmokeTint);
            }
            else if (_sliding)
                Effects.EndSkid(this);
            _sliding = sliding && !onGrass;

            if (onGrass && surface != Surface.Water && v.magnitude > 6f && Random.value < (surface == Surface.Grass ? 0.3f : 0.7f))
                Effects.Dust(Random.value < 0.5f ? left : right, v);
        }

        /// <summary>True while the tyres are sliding on a hard surface (drift, skid, hard braking).</summary>
        protected bool Sliding => _sliding;

        /// <summary>Whether this car trails white smoke ribbons when sliding (the player only).</summary>
        protected virtual bool SmokeRibbons => false;

        /// <summary>Whether the car is boosting (nitro), which also trails smoke.</summary>
        protected virtual bool Boosting => false;

        /// <summary>Coloured tyre smoke (bought in the paint shop); null = plain white.</summary>
        public Color? SmokeTint { get; set; }

        void SetSmokeTrails(bool on)
        {
            if (_trails == null)
            {
                if (!on)
                    return;
                _trails = new TrailRenderer[2];
                var fade = new Gradient();
                var smoke = SmokeTint ?? Palette.Smoke;
                fade.SetKeys(new[] { new GradientColorKey(smoke, 0f), new GradientColorKey(smoke, 1f) },
                             new[] { new GradientAlphaKey(0.8f, 0f), new GradientAlphaKey(0f, 1f) });
                for (int i = 0; i < 2; i++)
                {
                    var t = new GameObject("SmokeTrail").AddComponent<TrailRenderer>();
                    t.transform.SetParent(transform, false);
                    float halfTrack = Mathf.Min(ModelBounds.extents.x, 1.6f) * 0.75f;
                    t.transform.localPosition = new Vector3(i == 0 ? -halfTrack : halfTrack, 0.3f, -ModelBounds.extents.z * 0.6f);
                    t.time = 1.1f;
                    t.minVertexDistance = 0.3f;
                    t.widthCurve = new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(1f, 1.3f));   // spreads as it drifts
                    t.colorGradient = fade;
                    t.sharedMaterial = Materials.Particle();
                    t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    t.numCapVertices = 2;
                    t.emitting = false;
                    _trails[i] = t;
                }
            }
            foreach (var t in _trails)
                t.emitting = on;
        }

        protected virtual void OnDestroy() => Effects.EndSkid(this);

        void OnCollisionEnter(Collision collision)
        {
            if (collision.contactCount == 0)
                return;
            var contact = collision.GetContact(0);
            float impact = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            if (impact > 6f)
            {
                Effects.Impact(contact.point, contact.normal, impact, ShakesCamera);
                Sound.Play(impact > 16f ? Sfx.ImpactHeavy : Sfx.Impact, contact.point, Mathf.Clamp01(impact / 20f));
                Bump(Mathf.Min(impact * 0.06f, 1.5f));
            }
            OnImpact(collision, impact);
        }

        /// <summary>Whether this car's crashes shake the camera (the player's vehicle).</summary>
        protected virtual bool ShakesCamera => false;
    }
}
