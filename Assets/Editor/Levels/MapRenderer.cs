using UnityEngine;

namespace Drifty.EditorTools
{
    /// <summary>
    /// Draws top-down track maps: the clean minimap used in game / level select,
    /// and a height-colored debug preview used while designing tracks.
    /// </summary>
    public static class MapRenderer
    {
        private static readonly Color Outline = new Color(0.05f, 0.07f, 0.13f, 1f);
        private static readonly Color Road = new Color(0.96f, 0.97f, 1f, 1f);
        private static readonly Color Shortcut = new Color(1f, 0.83f, 0.2f, 1f);

        public static Texture2D RenderMinimap(TrackLayout layout, int size)
        {
            var canvas = new Canvas(size, layout.Bounds, Color.clear);
            for (int p = 0; p <= layout.Branches.Count; p++)
            {
                DrawPath(canvas, layout.GetPath(p), size * 0.034f, Outline, solidOnly: true);
            }
            for (int p = 1; p <= layout.Branches.Count; p++)
            {
                DrawPath(canvas, layout.GetPath(p), size * 0.018f, Shortcut, solidOnly: true);
            }
            DrawPath(canvas, layout.Main, size * 0.02f, Road, solidOnly: true);
            DrawStartLine(canvas, layout.Main, size * 0.03f);
            return canvas.ToTexture();
        }

        /// <summary>Debug view: color = height (blue low, red high), black = gaps, green = shortcuts.</summary>
        public static Texture2D RenderDebug(TrackLayout layout, int size)
        {
            var canvas = new Canvas(size, layout.Bounds, new Color(0.12f, 0.13f, 0.16f, 1f));

            // 50 m grid
            for (float x = Mathf.Ceil(layout.Bounds.xMin / 50f) * 50f; x < layout.Bounds.xMax; x += 50f)
                canvas.Line(new Vector2(x, layout.Bounds.yMin), new Vector2(x, layout.Bounds.yMax), 0.6f, new Color(0.2f, 0.22f, 0.27f));
            for (float z = Mathf.Ceil(layout.Bounds.yMin / 50f) * 50f; z < layout.Bounds.yMax; z += 50f)
                canvas.Line(new Vector2(layout.Bounds.xMin, z), new Vector2(layout.Bounds.xMax, z), 0.6f, new Color(0.2f, 0.22f, 0.27f));

            float minY = layout.MinY;
            float maxY = Mathf.Max(layout.MaxY, minY + 1f);
            float px = size / layout.Bounds.width;

            for (int p = 0; p <= layout.Branches.Count; p++)
            {
                TrackPath path = layout.GetPath(p);
                for (int i = 0; i < path.SegmentCount; i++)
                {
                    int j = path.Wrap(i + 1);
                    float h = Mathf.InverseLerp(minY, maxY, path.points[i].y);
                    Color c = path.IsSegmentSolid(i)
                        ? (p == 0 ? Color.Lerp(new Color(0.2f, 0.45f, 1f), new Color(1f, 0.25f, 0.2f), h) : new Color(0.3f, 1f, 0.45f))
                        : new Color(0f, 0f, 0f, 1f);
                    float width = path.DrivableHalfWidth * px;
                    canvas.Line(Flat(path.points[i]), Flat(path.points[j]), width, c);
                }
            }

            // Racing line
            TrackPath main = layout.Main;
            for (int i = 0; i < main.Count; i++)
            {
                int j = main.Wrap(i + 1);
                canvas.Line(Flat(main.points[i] + main.rights[i] * main.racingLine[i]), Flat(main.points[j] + main.rights[j] * main.racingLine[j]), 1.2f, Color.white);
            }

            foreach (BoostPadInfo pad in layout.BoostPads)
            {
                canvas.Disc(Flat(main.PointAtDistance(pad.distance, pad.lateral)), 6f, Color.cyan);
            }

            // Direction markers every 100 m and the start line
            for (float d = 0f; d < main.length; d += 100f)
            {
                canvas.Disc(Flat(main.PointAtDistance(d)), d == 0f ? 9f : 4f, d == 0f ? Color.magenta : Color.yellow);
            }
            return canvas.ToTexture();
        }

        private static void DrawPath(Canvas canvas, TrackPath path, float widthPx, Color color, bool solidOnly)
        {
            for (int i = 0; i < path.SegmentCount; i++)
            {
                if (solidOnly && !path.IsSegmentSolid(i)) continue;
                canvas.LinePx(Flat(path.points[i]), Flat(path.points[path.Wrap(i + 1)]), widthPx, color);
            }
        }

        private static void DrawStartLine(Canvas canvas, TrackPath main, float halfLengthPx)
        {
            Vector2 center = Flat(main.points[0]);
            Vector2 right = Flat(main.rights[0]).normalized;
            float worldHalf = halfLengthPx / canvas.PixelsPerMeter;
            canvas.LinePx(center - right * worldHalf, center + right * worldHalf, halfLengthPx * 0.45f, new Color(1f, 0.3f, 0.3f, 1f));
        }

        private static Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);

        /// <summary>Minimal software rasterizer: thick lines and discs with alpha blending.</summary>
        private sealed class Canvas
        {
            private readonly int _size;
            private readonly Rect _bounds;
            private readonly Color[] _pixels;

            public float PixelsPerMeter => _size / _bounds.width;

            public Canvas(int size, Rect bounds, Color background)
            {
                _size = size;
                _bounds = bounds;
                _pixels = new Color[size * size];
                for (int i = 0; i < _pixels.Length; i++) _pixels[i] = background;
            }

            private Vector2 ToPixel(Vector2 world) => new Vector2(
                (world.x - _bounds.xMin) / _bounds.width * _size,
                (world.y - _bounds.yMin) / _bounds.height * _size);

            public void Line(Vector2 a, Vector2 b, float widthPx, Color color) => LinePx(a, b, widthPx, color);

            public void LinePx(Vector2 worldA, Vector2 worldB, float radiusPx, Color color)
            {
                Vector2 a = ToPixel(worldA);
                Vector2 b = ToPixel(worldB);
                float length = Vector2.Distance(a, b);
                int steps = Mathf.Max(1, Mathf.CeilToInt(length / Mathf.Max(0.5f, radiusPx * 0.5f)));
                for (int s = 0; s <= steps; s++)
                {
                    StampPx(Vector2.Lerp(a, b, s / (float)steps), radiusPx, color);
                }
            }

            public void Disc(Vector2 world, float radiusPx, Color color) => StampPx(ToPixel(world), radiusPx, color);

            private void StampPx(Vector2 c, float radius, Color color)
            {
                int r = Mathf.CeilToInt(radius);
                int cx = Mathf.RoundToInt(c.x);
                int cy = Mathf.RoundToInt(c.y);
                for (int y = cy - r; y <= cy + r; y++)
                {
                    if (y < 0 || y >= _size) continue;
                    for (int x = cx - r; x <= cx + r; x++)
                    {
                        if (x < 0 || x >= _size) continue;
                        float d = Vector2.Distance(new Vector2(x, y), c);
                        float coverage = Mathf.Clamp01(radius + 0.5f - d);
                        if (coverage <= 0f) continue;
                        int idx = y * _size + x;
                        float a = color.a * coverage;
                        Color dst = _pixels[idx];
                        float outA = a + dst.a * (1f - a);
                        Color rgb = outA > 0.0001f ? (color * a + dst * dst.a * (1f - a)) / outA : Color.clear;
                        rgb.a = outA;
                        _pixels[idx] = rgb;
                    }
                }
            }

            public Texture2D ToTexture()
            {
                var tex = new Texture2D(_size, _size, TextureFormat.RGBA32, false);
                tex.SetPixels(_pixels);
                tex.Apply();
                return tex;
            }
        }
    }
}
