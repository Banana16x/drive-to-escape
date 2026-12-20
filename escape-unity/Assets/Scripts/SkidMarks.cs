using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Escape
{
    /// <summary>
    /// Tyre marks on the road, drawn into one mesh used as a ring buffer: the oldest
    /// segments are overwritten, so the cost never grows. Each car leaves two strips
    /// (left and right rear wheel) while it slides.
    /// </summary>
    public class SkidMarks : MonoBehaviour
    {
        const int MaxSegments = 1600;
        const float Width = 0.28f;
        const float Height = 0.025f;            // just above the road surface
        const float MinSegmentLength = 0.35f;

        readonly Vector3[] _verts = new Vector3[MaxSegments * 4];
        readonly Color[] _colors = new Color[MaxSegments * 4];
        int[] _tris;
        Mesh _mesh;
        int _next;
        bool _dirty;
        readonly Dictionary<Car, (Vector3 left, Vector3 right)> _last = new();

        void Awake()
        {
            _mesh = new Mesh { name = "SkidMarks", indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _tris = new int[MaxSegments * 6];
            for (int i = 0; i < MaxSegments; i++)
            {
                int v = i * 4, t = i * 6;
                _tris[t] = v; _tris[t + 1] = v + 2; _tris[t + 2] = v + 1;
                _tris[t + 3] = v + 1; _tris[t + 4] = v + 2; _tris[t + 5] = v + 3;
            }
            _mesh.vertices = _verts;
            _mesh.colors = _colors;
            _mesh.triangles = _tris;
            _mesh.bounds = new Bounds(Vector3.one * World.MapSize / 2f, Vector3.one * World.MapSize * 2f);
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var r = gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = Materials.VertexColorTransparent();
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Extends this car's two strips to the given rear-wheel contact points.</summary>
        public void AddMarks(Car car, Vector3 left, Vector3 right)
        {
            left.y = right.y = Height;
            if (!_last.TryGetValue(car, out var last))
            {
                _last[car] = (left, right);
                return;
            }
            if ((left - last.left).sqrMagnitude < MinSegmentLength * MinSegmentLength)
                return;
            Segment(last.left, left, Palette.SkidMark, Width);
            Segment(last.right, right, Palette.SkidMark, Width);
            _last[car] = (left, right);
        }

        // Paint off wet tyres: the same strips, in colour, a little wider - kept apart from the car's skid marks so the
        // two do not break each other off.
        // (One strip per car per channel: paint off a puddle and cement off a spill are laid side by side, and neither
        // breaks the other off.)
        readonly Dictionary<(Car, int), (Vector3 left, Vector3 right)> _lastPaint = new();
        // (Long segments: paint shares the skid marks' 1600-segment ring, and a car at full speed must not use it all up.)
        const float PaintSegmentLength = 1.2f, PaintWidth = 0.8f;      // (broad: they have to read as paint from the camera height)

        public void AddPaint(Car car, Vector3 left, Vector3 right, Color colour, int channel = 0)
        {
            left.y = right.y = Height + 0.004f + channel * 0.002f;
            var key = (car, channel);
            if (!_lastPaint.TryGetValue(key, out var last))
            {
                _lastPaint[key] = (left, right);
                return;
            }
            float moved = (left - last.left).sqrMagnitude;
            if (moved < PaintSegmentLength * PaintSegmentLength)
                return;
            if (moved < 6f * 6f)                    // (a jump in position - a teleport - starts a fresh strip instead of a streak across the map)
            {
                Segment(last.left, left, colour, PaintWidth);
                Segment(last.right, right, colour, PaintWidth);
            }
            _lastPaint[key] = (left, right);
        }

        public void EndPaint(Car car, int channel = 0) => _lastPaint.Remove((car, channel));

        /// <summary>The car stopped sliding: the next mark starts a new strip.</summary>
        public void EndMarks(Car car) => _last.Remove(car);

        void Segment(Vector3 from, Vector3 to, Color c, float width)
        {
            var side = Vector3.Cross(Vector3.up, (to - from).normalized) * (width / 2f);
            int v = _next * 4;
            _verts[v] = from - side;
            _verts[v + 1] = from + side;
            _verts[v + 2] = to - side;
            _verts[v + 3] = to + side;
            _colors[v] = _colors[v + 1] = _colors[v + 2] = _colors[v + 3] = c;
            _next = (_next + 1) % MaxSegments;
            _dirty = true;
        }

        void LateUpdate()
        {
            if (!_dirty)
                return;
            _mesh.vertices = _verts;
            _mesh.colors = _colors;
            _dirty = false;
        }
    }
}
