using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Drifty.EditorTools
{
    /// <summary>
    /// Creates (or reuses) the generated assets shared by all levels: toon materials per color,
    /// decal textures, and low-poly prop meshes. Everything lives under Assets/Levels/Shared.
    /// </summary>
    public static class AssetFactory
    {
        public const string LevelsFolder = "Assets/Levels";
        public const string SharedFolder = LevelsFolder + "/Shared";

        private const string ToonShader = "Drifty/ArcadeToon";
        private static readonly Dictionary<string, Material> ToonCache = new Dictionary<string, Material>();
        private static readonly Dictionary<string, Mesh> MeshCache = new Dictionary<string, Mesh>();

        public static void ClearCaches()
        {
            ToonCache.Clear();
            MeshCache.Clear();
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        /// <summary>Saves an asset, replacing any previous asset at that path.</summary>
        public static T Save<T>(T asset, string path) where T : UnityEngine.Object
        {
            EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        // =====================================================================
        // Materials
        // =====================================================================

        /// <summary>Cel-shaded material for props (outline pass disabled to keep mobile draw calls low).</summary>
        public static Material Toon(Color color)
        {
            string key = ColorUtility.ToHtmlStringRGB(color);
            if (ToonCache.TryGetValue(key, out Material cached) && cached != null) return cached;

            string path = $"{SharedFolder}/Materials/Toon_{key}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(FindToonShader()) { name = "Toon_" + key, enableInstancing = true };
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_OutlineWidth", 0f);
                mat.SetShaderPassEnabled("SRPDefaultUnlit", false);
                Save(mat, path);
            }
            ToonCache[key] = mat;
            return mat;
        }

        /// <summary>Glowing unlit material for decals (start line, boost pads, ramp stripes).</summary>
        public static Material UnlitDecal(string name, Texture2D texture)
        {
            string path = $"{SharedFolder}/Materials/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
                Save(mat, path);
            }
            mat.SetTexture("_BaseMap", texture);
            mat.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Copies a template material into a level folder (road, sky) so each level gets its own palette.</summary>
        public static Material CopyMaterial(string templatePath, string destinationPath)
        {
            Material template = AssetDatabase.LoadAssetAtPath<Material>(templatePath);
            Material mat = new Material(template) { name = Path.GetFileNameWithoutExtension(destinationPath) };
            return Save(mat, destinationPath);
        }

        private static Shader FindToonShader()
        {
            Shader shader = Shader.Find(ToonShader);
            if (shader != null) return shader;
            Material fallback = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/ArcadeToon_Default.mat");
            return fallback != null ? fallback.shader : Shader.Find("Universal Render Pipeline/Lit");
        }

        // =====================================================================
        // Textures
        // =====================================================================

        public static Texture2D Texture(string name, int width, int height, Func<int, int, Color32> pixel, FilterMode filter, TextureWrapMode wrap = TextureWrapMode.Repeat)
        {
            string path = $"{SharedFolder}/Textures/{name}.png";
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = pixel(x, y);
            tex.SetPixels32(pixels);
            tex.Apply();
            return WritePng(tex, path, filter, wrap, alpha: false);
        }

        public static Texture2D WritePng(Texture2D tex, string path, FilterMode filter, TextureWrapMode wrap, bool alpha)
        {
            EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = filter != FilterMode.Point;
            importer.filterMode = filter;
            importer.wrapMode = wrap;
            importer.alphaIsTransparency = alpha;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        public static Texture2D CheckerTexture() => Texture("Checker", 64, 16, (x, y) =>
            ((x / 8 + y / 8) % 2 == 0) ? new Color32(245, 245, 250, 255) : new Color32(24, 26, 34, 255), FilterMode.Point);

        public static Texture2D HazardTexture() => Texture("HazardStripes", 64, 64, (x, y) =>
            ((x + y) / 16 % 2 == 0) ? new Color32(255, 206, 40, 255) : new Color32(30, 30, 36, 255), FilterMode.Bilinear);

        public static Texture2D BoostTexture() => Texture("BoostChevrons", 64, 64, (x, y) =>
        {
            // Chevrons pointing toward +V (driving direction)
            float u = Mathf.Abs(x - 31.5f) / 32f;
            float v = Mathf.Repeat(y / 64f * 2f - u * 0.6f, 1f);
            bool arrow = v > 0.15f && v < 0.45f && u < 0.85f;
            return arrow ? new Color32(190, 250, 255, 255) : new Color32(20, 110, 255, 255);
        }, FilterMode.Bilinear);

        // =====================================================================
        // Meshes
        // =====================================================================

        public static Mesh Builtin(string name) => Resources.GetBuiltinResource<Mesh>(name + ".fbx");

        /// <summary>Flat-shaded cone/frustum with the base at y=0 and the top at y=1 (radius 0.5 at the base).</summary>
        public static Mesh Frustum(int segments, float topRadiusRatio)
        {
            string name = $"Frustum_{segments}_{Mathf.RoundToInt(topRadiusRatio * 100)}";
            return CachedMesh(name, () =>
            {
                var verts = new List<Vector3>();
                var tris = new List<int>();
                float r0 = 0.5f;
                float r1 = 0.5f * topRadiusRatio;
                for (int i = 0; i < segments; i++)
                {
                    float a0 = i / (float)segments * Mathf.PI * 2f;
                    float a1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                    Vector3 b0 = new Vector3(Mathf.Cos(a0) * r0, 0f, Mathf.Sin(a0) * r0);
                    Vector3 b1 = new Vector3(Mathf.Cos(a1) * r0, 0f, Mathf.Sin(a1) * r0);
                    Vector3 t0 = new Vector3(Mathf.Cos(a0) * r1, 1f, Mathf.Sin(a0) * r1);
                    Vector3 t1 = new Vector3(Mathf.Cos(a1) * r1, 1f, Mathf.Sin(a1) * r1);
                    AddQuad(verts, tris, b0, t0, t1, b1);
                    if (r1 > 0.001f) AddTri(verts, tris, new Vector3(0f, 1f, 0f), t1, t0);
                    AddTri(verts, tris, Vector3.zero, b0, b1);
                }
                return BuildFlat(verts, tris);
            });
        }

        public static Mesh Cone(int segments) => Frustum(segments, 0f);

        /// <summary>Faceted low-poly boulder (jittered octahedron subdivided once), roughly unit size.</summary>
        public static Mesh Rock(int variant)
        {
            return CachedMesh("Rock_" + variant, () =>
            {
                var rng = new System.Random(1000 + variant * 7919);
                Vector3[] baseVerts =
                {
                    Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back
                };
                int[] baseTris = { 0, 4, 3, 0, 3, 5, 0, 5, 2, 0, 2, 4, 1, 3, 4, 1, 5, 3, 1, 2, 5, 1, 4, 2 };

                var points = new List<Vector3>(baseVerts);
                var midCache = new Dictionary<long, int>();
                var tris = new List<int>();
                for (int t = 0; t < baseTris.Length; t += 3)
                {
                    int a = baseTris[t], b = baseTris[t + 1], c = baseTris[t + 2];
                    int ab = Midpoint(points, midCache, a, b);
                    int bc = Midpoint(points, midCache, b, c);
                    int ca = Midpoint(points, midCache, c, a);
                    tris.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }

                for (int i = 0; i < points.Count; i++)
                {
                    float jitter = 0.78f + (float)rng.NextDouble() * 0.42f;
                    Vector3 p = points[i].normalized * 0.5f * jitter;
                    p.y *= 0.8f;
                    points[i] = p;
                }

                var verts = new List<Vector3>();
                var flatTris = new List<int>();
                for (int t = 0; t < tris.Count; t += 3)
                {
                    AddTri(verts, flatTris, points[tris[t]], points[tris[t + 1]], points[tris[t + 2]]);
                }
                return BuildFlat(verts, flatTris);
            });
        }

        private static int Midpoint(List<Vector3> points, Dictionary<long, int> cache, int a, int b)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            if (cache.TryGetValue(key, out int index)) return index;
            points.Add(((points[a] + points[b]) * 0.5f).normalized);
            cache[key] = points.Count - 1;
            return points.Count - 1;
        }

        private static Mesh CachedMesh(string name, Func<Mesh> build)
        {
            if (MeshCache.TryGetValue(name, out Mesh cached) && cached != null) return cached;

            string path = $"{SharedFolder}/Meshes/{name}.asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = build();
                mesh.name = name;
                Save(mesh, path);
            }
            MeshCache[name] = mesh;
            return mesh;
        }

        private static void AddTri(List<Vector3> verts, List<int> tris, Vector3 a, Vector3 b, Vector3 c)
        {
            int i = verts.Count;
            verts.Add(a);
            verts.Add(b);
            verts.Add(c);
            tris.Add(i);
            tris.Add(i + 1);
            tris.Add(i + 2);
        }

        private static void AddQuad(List<Vector3> verts, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            AddTri(verts, tris, a, b, c);
            AddTri(verts, tris, a, c, d);
        }

        private static Mesh BuildFlat(List<Vector3> verts, List<int> tris)
        {
            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
