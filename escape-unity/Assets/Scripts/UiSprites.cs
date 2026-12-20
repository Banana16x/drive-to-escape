using UnityEngine;

namespace Escape
{
    /// <summary>
    /// UI sprites drawn in code: a rounded outlined box for panels, a star, a pixel
    /// heart, and plain white. White fill with a dark outline, so tinting an Image
    /// colours the fill and keeps a darker border.
    /// </summary>
    public static class UiSprites
    {
        static Sprite _box, _star, _heart, _white;

        public static void ResetCache() => _box = _star = _heart = _white = _arrow = _circle = null;

        public static Sprite White() =>
            _white ??= Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));

        /// <summary>64px rounded rectangle, 12px corners, 4px outline; 9-slice borders set.</summary>
        public static Sprite RoundedBox()
        {
            if (_box != null)
                return _box;
            const int n = 64, radius = 14, outline = 4;
            var tex = NewTexture(n);
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                // Distance outside the rounded rectangle's inner core.
                float dx = Mathf.Max(radius - x - 0.5f, x + 0.5f - (n - radius), 0f);
                float dy = Mathf.Max(radius - y - 0.5f, y + 0.5f - (n - radius), 0f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d > radius)
                    px[y * n + x] = new Color32(0, 0, 0, 0);
                else if (d > radius - outline)
                    px[y * n + x] = new Color32(26, 28, 36, 255);           // dark outline
                else if (y < outline + 3 && d <= radius - outline)
                    px[y * n + x] = new Color32(200, 200, 205, 255);         // slightly darker bottom lip
                else
                    px[y * n + x] = new Color32(255, 255, 255, 255);
            }
            tex.SetPixels32(px);
            tex.Apply();
            return _box = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(radius + 2, radius + 2, radius + 2, radius + 2));
        }

        /// <summary>A five-pointed star with a dark outline.</summary>
        public static Sprite Star()
        {
            if (_star != null)
                return _star;
            const int n = 64;
            var pts = new Vector2[10];
            for (int k = 0; k < 10; k++)
            {
                float r = k % 2 == 0 ? n * 0.48f : n * 0.21f;
                float a = Mathf.PI / 2f + k * Mathf.PI / 5f;
                pts[k] = new Vector2(n / 2f + Mathf.Cos(a) * r, n / 2f + Mathf.Sin(a) * r);
            }
            var inner = new Vector2[10];
            for (int k = 0; k < 10; k++)
                inner[k] = Vector2.Lerp(new Vector2(n / 2f, n / 2f), pts[k], 0.78f);
            var tex = NewTexture(n);
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                px[y * n + x] = Inside(p, inner) ? new Color32(255, 255, 255, 255)
                    : Inside(p, pts) ? new Color32(26, 28, 36, 255) : new Color32(0, 0, 0, 0);
            }
            tex.SetPixels32(px);
            tex.Apply();
            return _star = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        /// <summary>A chunky pixel-art heart with an outline, scaled up crisp (point filtered).</summary>
        public static Sprite Heart()
        {
            if (_heart != null)
                return _heart;
            string[] rows =
            {
                ".OO.OO.",
                "OXXOXXO",
                "OXXXXXO",
                "OXXXXXO",
                ".OXXXO.",
                "..OXO..",
                "...O...",
            };
            const int scale = 8, w = 7, h = 7;
            var tex = new Texture2D(w * scale, h * scale, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * scale * h * scale];
            for (int y = 0; y < h * scale; y++)
            for (int x = 0; x < w * scale; x++)
            {
                char c = rows[h - 1 - y / scale][x / scale];
                px[y * w * scale + x] = c == 'X' ? new Color32(255, 255, 255, 255)
                    : c == 'O' ? new Color32(26, 28, 36, 255) : new Color32(0, 0, 0, 0);
            }
            tex.SetPixels32(px);
            tex.Apply();
            return _heart = Sprite.Create(tex, new Rect(0, 0, w * scale, h * scale), new Vector2(0.5f, 0.5f));
        }

        static Sprite _arrow;

        /// <summary>An outlined arrowhead pointing up (rotate it to point anywhere).</summary>
        public static Sprite Arrow()
        {
            if (_arrow != null)
                return _arrow;
            const int n = 64;
            var outer = new[] { new Vector2(32, 62), new Vector2(60, 8), new Vector2(32, 20), new Vector2(4, 8) };
            var inner = new[] { new Vector2(32, 52), new Vector2(52, 14), new Vector2(32, 25), new Vector2(12, 14) };
            var tex = NewTexture(n);
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                px[y * n + x] = Inside(p, inner) ? new Color32(255, 255, 255, 255)
                    : Inside(p, outer) ? new Color32(26, 28, 36, 255) : new Color32(0, 0, 0, 0);
            }
            tex.SetPixels32(px);
            tex.Apply();
            return _arrow = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        static Sprite _circle;

        /// <summary>A filled white circle with a dark outline (map masks and dots).</summary>
        public static Sprite Circle()
        {
            if (_circle != null)
                return _circle;
            const int n = 64;
            var tex = NewTexture(n);
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f));
                px[y * n + x] = d > n / 2f - 0.5f ? new Color32(0, 0, 0, 0)
                    : d > n / 2f - 4f ? new Color32(26, 28, 36, 255) : new Color32(255, 255, 255, 255);
            }
            tex.SetPixels32(px);
            tex.Apply();
            return _circle = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        static Texture2D NewTexture(int n) =>
            new(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };

        static bool Inside(Vector2 p, Vector2[] poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                if ((poly[i].y > p.y) != (poly[j].y > p.y) &&
                    p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                    inside = !inside;
            return inside;
        }
    }
}
