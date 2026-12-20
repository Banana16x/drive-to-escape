using UnityEngine;

namespace Escape
{
    /// <summary>Fireball flash plus flying voxel debris, used when a police car is wrecked.</summary>
    public class Explosion : MonoBehaviour
    {
        const float FlashTime = 0.7f;
        const float Lifetime = 4f;
        static readonly Color[] DebrisColors =
            { Palette.PoliceDark, Palette.PoliceBody, Palette.Bumper, Palette.Fire, Palette.Tire };

        float _t;
        Transform _flash;
        Material _flashMat;
        Light _light;

        public static void Spawn(Vector3 position, Transform parent)
        {
            var go = new GameObject("Explosion");
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.AddComponent<Explosion>();
            Pedestrian.Scare(position, 30f);
        }

        void Start()
        {
            Sound.Play(Sfx.Explosion, transform.position, 1f);
            var flash = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(flash.GetComponent<Collider>());
            _flashMat = Materials.Glow(Palette.Fire);
            flash.GetComponent<MeshRenderer>().sharedMaterial = _flashMat;
            _flash = flash.transform;
            _flash.SetParent(transform, false);
            _flash.localPosition = Vector3.up;

            _light = new GameObject("Glow").AddComponent<Light>();
            _light.transform.SetParent(transform, false);
            _light.transform.localPosition = Vector3.up * 2f;
            _light.type = LightType.Point;
            _light.color = Palette.Fire;
            _light.range = 14f;
            _light.intensity = 12f;

            for (int i = 0; i < 10; i++)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = "Debris";
                cube.layer = Layers.Debris;
                cube.transform.SetParent(transform, false);
                cube.transform.localPosition = new Vector3(Random.Range(-0.5f, 0.5f), 1f, Random.Range(-0.5f, 0.5f));
                cube.transform.localScale = Vector3.one * Random.Range(0.2f, 0.45f);
                cube.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(DebrisColors[i % DebrisColors.Length]);
                var rb = cube.AddComponent<Rigidbody>();
                rb.mass = 0.1f;
                rb.linearVelocity = new Vector3(Random.Range(-5f, 5f), Random.Range(6f, 10f), Random.Range(-5f, 5f));
                rb.angularVelocity = Random.insideUnitSphere * 8f;
            }
        }

        void Update()
        {
            _t += Time.deltaTime;
            float k = Mathf.Min(_t / FlashTime, 1f);
            _flash.localScale = Vector3.one * (2f + 8f * k);
            _flash.gameObject.SetActive(k < 1f);
            var c = Palette.Fire;
            c.a = 1f - k;
            _flashMat.SetColor("_BaseColor", c);
            _light.intensity = 12f * (1f - k);
            if (_t > Lifetime)
                Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (_flashMat != null)
                Destroy(_flashMat);
        }
    }
}
