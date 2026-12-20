using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A drive-in cinema out in the desert: a giant screen playing a looping cartoon (a
    /// little car being chased by a police car, drawn into a texture every frame) over
    /// rows of parked cars. After dark, pull in among them and sit still for 2 s: the
    /// police lose you in the crowd (-1 star, once per run).
    /// </summary>
    public class DriveIn : MonoBehaviour
    {
        const int W = 96, H = 48;
        const float LotRadius = 14f;

        public Vector3? Position { get; private set; }
        public bool Used { get; private set; }

        Texture2D _tex;
        Color32[] _pixels;
        Material _screenMat;
        float _still, _frame;

        public void Init(World world, IEnumerable<Vector3> avoid)
        {
            var keepClear = new List<Vector3>(avoid);
            for (int by = 0; by < World.BlocksPerSide && Position == null; by++)
            for (int bx = 0; bx < World.BlocksPerSide && Position == null; bx++)
            {
                var c = World.BlockCenter(bx, by);
                if (world.DistrictAt(c) != District.Desert || world.IsAirport(c) || world.NearRail(c, 30f) || World.IsBlocked(c, 15f)
                    || keepClear.Exists(p => Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(c.x, 0f, c.z)) < 24f))
                    continue;                              // no ramps or stunt ramps in the lot
                Position = c;
            }
            if (Position == null)
                return;
            Build(Position.Value);
        }

        void Build(Vector3 c)
        {
            var root = new GameObject("DriveIn").transform;
            root.SetParent(transform, false);
            root.position = c + Vector3.up * 0.05f;
            // The screen: a big white frame on two legs, facing the lot (-Z side).
            var frame = Palette.Hex("D8D8D8");
            foreach (float x in new[] { -8f, 8f })
                Box(root, new Vector3(x, 4f, 12f), new Vector3(0.6f, 8f, 0.6f), Palette.Hex("6A6F7A"));
            Box(root, new Vector3(0f, 9f, 12.2f), new Vector3(18.6f, 9.6f, 0.4f), frame);
            _tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            _pixels = new Color32[W * H];
            _screenMat = new Material(Materials.Emissive(Color.white, 1.2f)) { name = "DriveInScreen" };
            _screenMat.SetTexture("_BaseMap", _tex);
            _screenMat.SetTexture("_EmissionMap", _tex);
            var screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(screen.GetComponent<Collider>());
            screen.transform.SetParent(root, false);
            screen.transform.localPosition = new Vector3(0f, 9f, 11.95f);
            // (a Unity quad already faces -Z: towards the cars and the camera)
            screen.transform.localScale = new Vector3(17.6f, 8.8f, 1f);
            screen.GetComponent<MeshRenderer>().sharedMaterial = _screenMat;
            // Two rows of parked cars facing the screen, and a little projection booth.
            int k = 0;
            foreach (float z in new[] { -2f, -8f })
                for (float x = -9f; x <= 9f; x += 4.5f)
                {
                    if (k++ % 3 == 1)
                        continue;                         // gaps to park in
                    var (mesh, mats) = VoxelArt.Car(k % 2 == 0 ? CarKind.Sedan : CarKind.Hatchback, Palette.Traffic[k % Palette.Traffic.Length]);
                    var car = new GameObject("ParkedCar");
                    car.transform.SetParent(root, false);
                    car.transform.localPosition = new Vector3(x, 0f, z);
                    car.AddComponent<MeshFilter>().sharedMesh = mesh;
                    car.AddComponent<MeshRenderer>().sharedMaterials = mats;
                }
            Box(root, new Vector3(0f, 1.5f, -14f), new Vector3(4f, 3f, 3f), Palette.Hex("C0392B"));
            Box(root, new Vector3(0f, 3.2f, -14f), new Vector3(4.4f, 0.4f, 3.4f), Palette.White);
        }

        static void Box(Transform parent, Vector3 pos, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(c);
        }

        void OnDestroy()
        {
            if (_tex != null) Destroy(_tex);
            if (_screenMat != null) Destroy(_screenMat);
        }

        /// <summary>
        /// Plays the cartoon; returns true when the player has just hidden among the cars
        /// (night, nearly stopped, 2 s, police mode, unused).
        /// </summary>
        public bool Tick(float dt, PlayerCar car, bool police, bool watched)
        {
            if (_tex == null)
                return false;
            _frame += dt;
            if (_frame >= 1f / 12f)
            {
                _frame = 0f;
                DrawCartoon(Time.time);
            }
            if (Used || !police || watched || car == null || DayNight.Night < 0.5f || Position == null)
            {
                _still = 0f;
                return false;
            }
            var d = car.transform.position - Position.Value;
            d.y = 0f;
            _still = d.magnitude < LotRadius && car.Speed < 2f ? _still + dt : 0f;
            if (_still < 2f)
                return false;
            Used = true;
            return true;
        }

        /// <summary>A tiny looping chase: a yellow car pursued by a police car over hills, under a moon.</summary>
        void DrawCartoon(float t)
        {
            var sky = new Color32(20, 24, 60, 255);
            var hill = new Color32(40, 120, 60, 255);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int ground = 12 + (int)(Mathf.Sin((x + t * 20f) * 0.12f) * 3f);
                    _pixels[y * W + x] = y < ground ? hill : sky;
                }
            Disc(80, 38, 5, new Color32(240, 240, 200, 255));                        // moon
            float loop = (t * 18f) % (W + 40) - 20;
            int hero = (int)loop, cop = (int)loop - 22;
            Car(hero, new Color32(250, 210, 40, 255), false, t);
            Car(cop, new Color32(230, 230, 240, 255), true, t);
            _tex.SetPixels32(_pixels);
            _tex.Apply(false);
        }

        void Car(int x, Color32 body, bool police, float t)
        {
            int y = 13 + (int)(Mathf.Sin((x + t * 20f) * 0.12f) * 3f);
            Rect(x, y + 2, 12, 4, body);
            Rect(x + 3, y + 6, 6, 3, body);
            Rect(x + 4, y + 7, 4, 1, new Color32(120, 200, 255, 255));            // window
            Disc(x + 3, y + 1, 2, new Color32(20, 20, 20, 255));
            Disc(x + 9, y + 1, 2, new Color32(20, 20, 20, 255));
            if (police)
                Rect(x + 5, y + 9, 2, 1, (int)(t * 6f) % 2 == 0 ? new Color32(255, 40, 40, 255) : new Color32(40, 80, 255, 255));
        }

        void Rect(int x0, int y0, int w, int h, Color32 c)
        {
            for (int y = y0; y < y0 + h; y++)
                for (int x = x0; x < x0 + w; x++)
                    if (x >= 0 && x < W && y >= 0 && y < H)
                        _pixels[y * W + x] = c;
        }

        void Disc(int cx, int cy, int r, Color32 c)
        {
            for (int y = cy - r; y <= cy + r; y++)
                for (int x = cx - r; x <= cx + r; x++)
                    if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r && x >= 0 && x < W && y >= 0 && y < H)
                        _pixels[y * W + x] = c;
        }
    }
}
