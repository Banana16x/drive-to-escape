using Unity.Cinemachine;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Shared, pooled visual effects. Each effect is ONE world-space ParticleSystem
    /// that callers Emit() into, so nothing is instantiated per event. Square
    /// particles match the voxel style. Also owns skid marks and camera shake.
    /// </summary>
    public class Effects : MonoBehaviour
    {
        public static Effects Instance { get; private set; }

        ParticleSystem _smoke, _sparks, _dust, _darkSmoke, _splash, _fire, _glow;
        CinemachineImpulseSource _impulse;
        SkidMarks _skids;

        public static void Create(Transform parent)
        {
            if (Instance != null)
                Destroy(Instance.gameObject);
            Instance = new GameObject("Effects").AddComponent<Effects>();
            Instance.transform.SetParent(parent, false);
        }

        void Awake()
        {
            _smoke = System("TireSmoke", Palette.Smoke, size: 0.9f, life: 1.1f, gravity: -0.05f, max: 400);
            _sparks = System("Sparks", Palette.Spark, size: 0.12f, life: 0.35f, gravity: 1.5f, max: 300);
            _dust = System("Dust", Palette.Dust, size: 0.6f, life: 0.8f, gravity: -0.02f, max: 300);
            _darkSmoke = System("DamageSmoke", Palette.Shadow, size: 0.8f, life: 1.6f, gravity: -0.15f, max: 300);
            _splash = System("Splash", Palette.Foam, size: 0.3f, life: 0.6f, gravity: 1.2f, max: 400);
            _fire = System("Fire", Palette.Fire, size: 0.7f, life: 0.75f, gravity: -0.4f, max: 3000);
            StyleFire(_fire);
            _glow = System("Glow", Color.white, size: 0.35f, life: 0.8f, gravity: -0.05f, max: 600);

            _impulse = gameObject.AddComponent<CinemachineImpulseSource>();
            _impulse.ImpulseDefinition.ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Bump;
            _impulse.ImpulseDefinition.ImpulseDuration = 0.25f;
            _skids = gameObject.AddComponent<SkidMarks>();
        }

        ParticleSystem System(string name, Color color, float size, float life, float gravity, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = life;
            main.startSize = size;
            main.startColor = color;
            main.gravityModifier = gravity;
            main.maxParticles = Mathf.Max(16, Mathf.RoundToInt(max * GraphicsQuality.ParticleDensity));
            main.playOnAwake = false;
            var emission = ps.emission;
            emission.enabled = false;            // we Emit() by hand
            var shape = ps.shape;
            shape.enabled = false;
            // Shrink and fade to nothing, so nothing pops out of existence.
            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
            var colorOverLife = ps.colorOverLifetime;
            colorOverLife.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            colorOverLife.color = g;
            var rotation = ps.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-2f, 2f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Materials.SoftParticle();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            ps.Play();
            return ps;
        }

        /// <summary>
        /// Fire that looks like fire: additive (glows and blooms), white-hot at the base,
        /// through yellow and orange to deep red, swelling then licking away to nothing,
        /// with turbulence so the flames flicker.
        /// </summary>
        static void StyleFire(ParticleSystem ps)
        {
            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = Materials.FireParticle();
            var col = ps.colorOverLifetime;
            var g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.97f, 0.8f), 0f),
                    new GradientColorKey(new Color(1f, 0.78f, 0.25f), 0.2f),
                    new GradientColorKey(new Color(1f, 0.42f, 0.08f), 0.5f),
                    new GradientColorKey(new Color(0.55f, 0.1f, 0.03f), 1f),
                },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.08f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.25f, 1.1f), new Keyframe(1f, 0.15f)));
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 1.4f;
            noise.frequency = 1.6f;
            noise.scrollSpeed = 2f;
            noise.quality = ParticleSystemNoiseQuality.Medium;
        }

        static void Emit(ParticleSystem ps, Vector3 pos, Vector3 velocity, float spread, int count, Color? tint = null)
        {
            count = Mathf.Max(1, Mathf.RoundToInt(count * GraphicsQuality.ParticleDensity));
            var p = new ParticleSystem.EmitParams();
            if (tint is { } c)
                p.startColor = c;
            for (int i = 0; i < count; i++)
            {
                p.position = pos + Random.insideUnitSphere * 0.3f;
                p.velocity = velocity + Random.insideUnitSphere * spread;
                ps.Emit(p, 1);
            }
        }

        // --- Public effects ---

        public static void TireSmoke(Vector3 pos, Vector3 carVelocity, Color? tint = null)
        {
            if (Instance == null || Instance._smoke == null)
                return;
            Emit(Instance._smoke, pos + Vector3.up * 0.3f, -carVelocity * 0.1f + Vector3.up * 0.8f, 0.8f, 1, tint);
        }

        public static void Dust(Vector3 pos, Vector3 carVelocity) =>
            Instance?.EmitSafe(Instance._dust, pos + Vector3.up * 0.2f, -carVelocity * 0.05f + Vector3.up * 0.6f, 0.6f, 1);

        /// <summary>
        /// Smoke from a damaged engine. stage 1 = thin white wisps, 2 = grey, 3 = thick
        /// black, 4 = black billowing (with fire added by the caller).
        /// </summary>
        public static void DamageSmoke(Vector3 pos, int stage = 3)
        {
            if (Instance == null || Instance._darkSmoke == null)
                return;
            var (color, size, rise) = stage switch
            {
                1 => (new Color(0.92f, 0.92f, 0.95f, 0.45f), 0.5f, 1.5f),
                2 => (new Color(0.55f, 0.56f, 0.6f, 0.7f), 0.75f, 2f),
                3 => (new Color(0.16f, 0.16f, 0.18f, 0.85f), 1f, 2.4f),
                _ => (new Color(0.08f, 0.08f, 0.09f, 0.95f), 1.3f, 3f),
            };
            var p = new ParticleSystem.EmitParams
            {
                position = pos + Random.insideUnitSphere * 0.2f,
                velocity = Vector3.up * rise + Random.insideUnitSphere * 0.4f,
                startColor = color,
                startSize = size * Random.Range(0.8f, 1.2f),
            };
            Instance._darkSmoke.Emit(p, 1);
        }

        public static void Splash(Vector3 pos, float strength) =>
            Instance?.EmitSafe(Instance._splash, pos, Vector3.up * (2f + strength * 0.15f), 2.5f, Mathf.RoundToInt(6 + strength));

        /// <summary>A crash: sparks scaled by impact strength, and a camera kick if the player was in it.</summary>
        public static void Impact(Vector3 point, Vector3 normal, float strength, bool shakeCamera)
        {
            if (Instance == null)
                return;
            int sparks = Mathf.Clamp(Mathf.RoundToInt(strength * 1.2f), 4, 40);
            Instance.EmitSafe(Instance._sparks, point + Vector3.up * 0.4f, normal * 5f + Vector3.up * 3f, 4f, sparks);
            if (strength > 12f)
                Instance.EmitSafe(Instance._smoke, point + Vector3.up * 0.4f, Vector3.up, 1.5f, Mathf.RoundToInt(strength * 0.3f));
            if (shakeCamera)
                Shake(Mathf.Clamp(strength / 25f, 0.15f, 1.2f));
        }

        /// <summary>Flames licking upward (burning wrecks, fire trails, rocket exhaust).</summary>
        public static void Fire(Vector3 pos, Vector3 velocity, int count = 1, float size = 0.7f)
        {
            if (Instance == null || Instance._fire == null)
                return;
            count = Mathf.Max(1, Mathf.RoundToInt(count * GraphicsQuality.ParticleDensity));
            var p = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                p.position = pos + Random.insideUnitSphere * 0.3f * size;
                p.velocity = velocity + Vector3.up * (3f + size * 1.5f) + Random.insideUnitSphere * 0.9f;
                p.startSize = size * Random.Range(0.8f, 1.25f);
                // Hotter yellow core in small flames, deeper orange in big ones.
                p.startColor = Color.white;                 // the colour comes from the fire gradient over its life
                Instance._fire.Emit(p, 1);
            }
        }

        /// <summary>Glowing coloured motes: portals, teleports, ability energy.</summary>
        public static void Sparkle(Vector3 pos, Color color, int count, float spread = 3f, Vector3 velocity = default)
        {
            if (Instance == null || Instance._glow == null)
                return;
            count = Mathf.Max(1, Mathf.RoundToInt(count * GraphicsQuality.ParticleDensity));
            var p = new ParticleSystem.EmitParams { startColor = color };
            for (int i = 0; i < count; i++)
            {
                p.position = pos + Random.insideUnitSphere * 0.5f;
                p.velocity = velocity + Random.insideUnitSphere * spread;
                Instance._glow.Emit(p, 1);
            }
        }

        /// <summary>A ring of dust and sparks blasting outward along the ground (shockwaves, landings).</summary>
        public static void Shockwave(Vector3 center, float speed, int count)
        {
            if (Instance == null)
                return;
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2f / count;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Instance.EmitSafe(Instance._dust, center + dir * 1.5f + Vector3.up * 0.3f, dir * speed + Vector3.up, 0.5f, 1);
            }
        }

        /// <summary>
        /// Chunks of a vehicle breaking off: small physics cubes in its colours that
        /// bounce on the debris floor and vanish after a few seconds.
        /// </summary>
        public static void Debris(Vector3 pos, Color color, int count, Vector3 velocity)
        {
            if (Instance == null)
                return;
            for (int i = 0; i < count; i++)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = "Debris";
                cube.layer = Layers.Debris;
                cube.transform.SetParent(Instance.transform, false);
                cube.transform.position = pos + Random.insideUnitSphere * 0.4f;
                cube.transform.localScale = new Vector3(Random.Range(0.15f, 0.4f), Random.Range(0.1f, 0.25f), Random.Range(0.15f, 0.5f));
                cube.GetComponent<MeshRenderer>().sharedMaterial = Materials.ForVehicle(i % 3 == 2 ? Palette.Bumper : color);
                var rb = cube.AddComponent<Rigidbody>();
                rb.mass = 0.1f;
                rb.linearVelocity = velocity * 0.6f + new Vector3(Random.Range(-4f, 4f), Random.Range(4f, 8f), Random.Range(-4f, 4f));
                rb.angularVelocity = Random.insideUnitSphere * 10f;
                Destroy(cube, Random.Range(3f, 5f));
            }
        }

        public static void Shake(float force) =>
            Instance?._impulse.GenerateImpulseWithForce(force);

        public static void Skid(Car car, Vector3 left, Vector3 right) =>
            Instance?._skids.AddMarks(car, left, right);

        public static void EndSkid(Car car) => Instance?._skids.EndMarks(car);

        /// <summary>Wet paint off a car's rear tyres: two coloured stripes on the road.</summary>
        public static void Paint(Car car, Vector3 left, Vector3 right, Color colour, int channel = 0) =>
            Instance?._skids.AddPaint(car, left, right, colour, channel);

        public static void EndPaint(Car car, int channel = 0) => Instance?._skids.EndPaint(car, channel);

        void EmitSafe(ParticleSystem ps, Vector3 pos, Vector3 velocity, float spread, int count)
        {
            if (ps != null)
                Emit(ps, pos, velocity, spread, count);
        }
    }
}
