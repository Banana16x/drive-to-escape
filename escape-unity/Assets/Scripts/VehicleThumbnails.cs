using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Little rendered pictures of vehicles for menus (the car crate's cards): the real
    /// voxel model, three-quarter view, on a transparent background. Rendered once each
    /// by a temporary camera far below the map, then cached.
    /// </summary>
    public static class VehicleThumbnails
    {
        const int Size = 192;
        static readonly Dictionary<string, Texture2D> Cache = new();

        public static void Reset()
        {
            foreach (var t in Cache.Values)
                if (t != null)
                    Object.Destroy(t);
            Cache.Clear();
        }

        public static Texture2D Get(VehicleDef v, Color? paint = null, PaintFinish? finish = null)
        {
            string key = v.Id + (paint is { } pc ? ColorUtility.ToHtmlStringRGB(pc) : "") + (finish is { } f ? ((int)f).ToString() : "");
            if (Cache.TryGetValue(key, out var tex) && tex != null)
                return tex;
            var model = VoxelArt.Car(v.Model, paint ?? v.Paint ?? Palette.Player, finish ?? v.Finish);
            var stage = new Vector3(0f, -3000f, 0f);
            var go = new GameObject("ThumbModel");
            go.transform.SetPositionAndRotation(stage, Quaternion.Euler(0f, 145f, 0f));
            go.AddComponent<MeshFilter>().sharedMesh = model.mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = model.materials;
            var bounds = go.GetComponent<MeshRenderer>().bounds;

            var lightGo = new GameObject("ThumbLight");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 40f;
            light.intensity = 6f;
            lightGo.transform.position = bounds.center + new Vector3(-4f, 8f, -6f);

            var camGo = new GameObject("ThumbCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            cam.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y, bounds.extents.z) * 1.15f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 100f;
            var dir = new Vector3(-1f, 0.9f, -1f).normalized;
            camGo.transform.position = bounds.center + dir * 30f;
            camGo.transform.LookAt(bounds.center);

            var rt = RenderTexture.GetTemporary(Size, Size, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = "Thumb_" + v.Id };
            tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            // Gone right now, not at the end of the frame: the next picture renders at the same spot.
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(lightGo);
            Object.DestroyImmediate(go);
            Cache[key] = tex;
            return tex;
        }
    }
}
