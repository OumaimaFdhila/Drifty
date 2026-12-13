using System.Collections.Generic;
using UnityEngine;

namespace Drifty.EditorTools
{
    /// <summary>
    /// Builds road geometry from a baked TrackPath: the sky-road deck (asphalt, red/white curbs,
    /// side walls and underside, with end caps at jump gaps) and thin decal ribbons that hug the road.
    /// UV.x encodes the surface region for the ArcadeRoad shader: 0..1 asphalt, 2 curb, 3.2 wall, 4.2 underside.
    /// </summary>
    public static class TrackMeshBuilder
    {
        public const float DeckThickness = 3.2f;
        private const float BottomWidthRatio = 0.8f;
        private const float UvTileLength = 6f;
        private const int MaxSegmentsPerChunk = 48;

        /// <summary>Contiguous solid index ranges (inclusive, may run past Count on closed paths), split into chunks.</summary>
        public static List<(int from, int to, bool capStart, bool capEnd)> Chunks(TrackPath path)
        {
            var runs = new List<(int from, int to)>();
            int n = path.Count;

            if (path.closed)
            {
                int firstGap = -1;
                for (int i = 0; i < n; i++)
                {
                    if (!path.solid[i]) { firstGap = i; break; }
                }

                if (firstGap < 0)
                {
                    runs.Add((0, n)); // full loop, index n wraps to 0
                }
                else
                {
                    int runStart = -1;
                    for (int k = 1; k <= n; k++)
                    {
                        int raw = firstGap + k;
                        bool solid = path.solid[path.Wrap(raw)];
                        if (solid && runStart < 0) runStart = raw;
                        if ((!solid || k == n) && runStart >= 0)
                        {
                            int runEnd = solid ? raw : raw - 1;
                            if (runEnd > runStart) runs.Add((runStart, runEnd));
                            runStart = -1;
                        }
                    }
                }
            }
            else
            {
                int runStart = -1;
                for (int i = 0; i <= n; i++)
                {
                    bool solid = i < n && path.solid[i];
                    if (solid && runStart < 0) runStart = i;
                    if (!solid && runStart >= 0)
                    {
                        if (i - 1 > runStart) runs.Add((runStart, i - 1));
                        runStart = -1;
                    }
                }
            }

            var chunks = new List<(int, int, bool, bool)>();
            bool fullLoop = path.closed && runs.Count == 1 && runs[0].from == 0 && runs[0].to == n;
            foreach (var run in runs)
            {
                for (int start = run.from; start < run.to; start += MaxSegmentsPerChunk)
                {
                    int end = Mathf.Min(start + MaxSegmentsPerChunk, run.to);
                    bool capStart = !fullLoop && start == run.from;
                    bool capEnd = !fullLoop && end == run.to;
                    chunks.Add((start, end, capStart, capEnd));
                }
            }
            return chunks;
        }

        public static Mesh BuildDeck(TrackPath path, int from, int to, bool capStart, bool capEnd)
        {
            float innerHalf = path.halfWidth;
            float outerHalf = innerHalf + path.curbWidth;
            float bottomHalf = outerHalf * BottomWidthRatio;

            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            const int perSlice = 12;

            for (int raw = from; raw <= to; raw++)
            {
                int i = path.Wrap(raw);
                Vector3 c = path.points[i];
                Vector3 right = path.rights[i];
                Vector3 up = Vector3.Cross(path.forwards[i], right).normalized;
                if (up.y < 0f) up = -up;

                float distance = raw >= path.Count ? path.length + path.distances[i] : path.distances[i];
                float v = distance / UvTileLength;

                Vector3 lInner = c - right * innerHalf;
                Vector3 rInner = c + right * innerHalf;
                Vector3 lOuter = c - right * outerHalf + up * path.curbHeight;
                Vector3 rOuter = c + right * outerHalf + up * path.curbHeight;
                Vector3 lBottom = c - right * bottomHalf - up * DeckThickness;
                Vector3 rBottom = c + right * bottomHalf - up * DeckThickness;
                Vector3 lCurbN = (up + right * 0.15f).normalized;
                Vector3 rCurbN = (up - right * 0.15f).normalized;

                AddPair(verts, normals, uvs, lInner, rInner, up, up, 0f, 1f, v);          // asphalt
                AddPair(verts, normals, uvs, lOuter, lInner, lCurbN, lCurbN, 2f, 2f, v);   // left curb
                AddPair(verts, normals, uvs, rInner, rOuter, rCurbN, rCurbN, 2f, 2f, v);   // right curb
                AddPair(verts, normals, uvs, rOuter, rBottom, right, right, 3.2f, 3.2f, v); // right wall
                AddPair(verts, normals, uvs, lBottom, lOuter, -right, -right, 3.2f, 3.2f, v); // left wall
                AddPair(verts, normals, uvs, rBottom, lBottom, -up, -up, 4.2f, 4.2f, v);   // underside
            }

            int slices = to - from + 1;
            for (int s = 0; s < slices - 1; s++)
            {
                int row0 = s * perSlice;
                int row1 = row0 + perSlice;
                for (int strip = 0; strip < 6; strip++)
                {
                    int a0 = row0 + strip * 2;
                    int a1 = row1 + strip * 2;
                    tris.Add(a0); tris.Add(a1); tris.Add(a1 + 1);
                    tris.Add(a0); tris.Add(a1 + 1); tris.Add(a0 + 1);
                }
            }

            if (capStart) AddCap(path, from, verts, normals, uvs, tris, front: false, outerHalf, bottomHalf);
            if (capEnd) AddCap(path, to, verts, normals, uvs, tris, front: true, outerHalf, bottomHalf);

            var mesh = new Mesh { name = "RoadDeck" };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddPair(List<Vector3> verts, List<Vector3> normals, List<Vector2> uvs,
                                    Vector3 a, Vector3 b, Vector3 na, Vector3 nb, float ua, float ub, float v)
        {
            verts.Add(a);
            verts.Add(b);
            normals.Add(na);
            normals.Add(nb);
            uvs.Add(new Vector2(ua, v));
            uvs.Add(new Vector2(ub, v));
        }

        private static void AddCap(TrackPath path, int raw, List<Vector3> verts, List<Vector3> normals, List<Vector2> uvs, List<int> tris,
                                   bool front, float outerHalf, float bottomHalf)
        {
            int i = path.Wrap(raw);
            Vector3 c = path.points[i];
            Vector3 right = path.rights[i];
            Vector3 fwd = path.forwards[i];
            Vector3 up = Vector3.Cross(fwd, right).normalized;
            if (up.y < 0f) up = -up;
            Vector3 n = front ? fwd : -fwd;

            int start = verts.Count;
            verts.Add(c - right * outerHalf + up * path.curbHeight);
            verts.Add(c + right * outerHalf + up * path.curbHeight);
            verts.Add(c + right * bottomHalf - up * DeckThickness);
            verts.Add(c - right * bottomHalf - up * DeckThickness);
            for (int k = 0; k < 4; k++)
            {
                normals.Add(n);
                uvs.Add(new Vector2(3.2f, 0f));
            }

            // (top-left, top-right, bottom-right) faces backward, so reverse it for the forward-facing cap.
            if (front)
            {
                tris.Add(start); tris.Add(start + 2); tris.Add(start + 1);
                tris.Add(start); tris.Add(start + 3); tris.Add(start + 2);
            }
            else
            {
                tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
                tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
            }
        }

        /// <summary>Flat strip that follows the road surface between two distances (decals: start line, ramps, boost pads).</summary>
        public static Mesh BuildRibbon(TrackPath path, float fromDistance, float toDistance, float lateralMin, float lateralMax, float lift, float vTile)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            var normals = new List<Vector3>();

            float length = toDistance - fromDistance;
            int steps = Mathf.Max(1, Mathf.CeilToInt(length / 1f));
            for (int k = 0; k <= steps; k++)
            {
                float d = fromDistance + length * k / steps;
                int i = path.IndexAtDistance(d);
                Vector3 right = path.rights[i];
                Vector3 up = Vector3.Cross(path.forwards[i], right).normalized;
                if (up.y < 0f) up = -up;
                Vector3 center = path.PointAtDistance(d) + up * lift;

                verts.Add(center + right * lateralMin);
                verts.Add(center + right * lateralMax);
                normals.Add(up);
                normals.Add(up);
                float v = (d - fromDistance) / vTile;
                uvs.Add(new Vector2(0f, v));
                uvs.Add(new Vector2(1f, v));

                if (k > 0)
                {
                    int a0 = (k - 1) * 2;
                    int a1 = k * 2;
                    tris.Add(a0); tris.Add(a1); tris.Add(a1 + 1);
                    tris.Add(a0); tris.Add(a1 + 1); tris.Add(a0 + 1);
                }
            }

            var mesh = new Mesh { name = "Decal" };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
