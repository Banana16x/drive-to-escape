using UnityEngine;

namespace Escape
{
    /// <summary>A spinning, bobbing gold diamond above an empty vehicle you can take.</summary>
    public class VehicleMarker : MonoBehaviour
    {
        Transform _gem;
        float _height;

        public static VehicleMarker Attach(Transform vehicle, float height)
        {
            var marker = new GameObject("Marker").AddComponent<VehicleMarker>();
            marker.transform.SetParent(vehicle, false);
            marker._height = height;
            var gem = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(gem.GetComponent<Collider>());
            gem.name = "Gem";
            gem.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.Accent);
            gem.transform.SetParent(marker.transform, false);
            gem.transform.localScale = Vector3.one * 0.6f;
            marker._gem = gem.transform;
            return marker;
        }

        void Update()
        {
            float t = Time.time;
            _gem.localPosition = Vector3.up * (_height + Mathf.Sin(t * 3f) * 0.25f);
            _gem.rotation = Quaternion.Euler(45f, t * 120f, 45f);
        }
    }
}
