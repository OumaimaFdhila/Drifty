using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Drifty.EditorTools
{
    /// <summary>
    /// Dresses a level with low-poly props for its theme (islands, canyons, city, volcano...).
    /// Props are built from a few shared meshes and one toon material per color, marked static
    /// for batching, never cast shadows, and are kept clear of every road deck and jump flight path.
    /// </summary>
    public static class EnvironmentBuilder
    {
        public static void Build(Transform root, EnvironmentTheme theme, TrackLayout layout, int seed)
        {
            var ctx = new Context(root, theme, layout, seed);
            BuildGround(ctx);
            BuildPillars(ctx);

            switch (theme.style)
            {
                case EnvironmentStyle.SkyIslands: SkyIslands(ctx); break;
                case EnvironmentStyle.SunsetCanyon: SunsetCanyon(ctx); break;
                case EnvironmentStyle.TropicalSea: TropicalSea(ctx); break;
                case EnvironmentStyle.PineForest: PineForest(ctx); break;
                case EnvironmentStyle.DesertDunes: DesertDunes(ctx); break;
                case EnvironmentStyle.SnowPeaks: SnowPeaks(ctx); break;
                case EnvironmentStyle.NeonCity: NeonCity(ctx); break;
                case EnvironmentStyle.Volcano: Volcano(ctx); break;
                case EnvironmentStyle.CandyClouds: CandyClouds(ctx); break;
                case EnvironmentStyle.Cosmos: Cosmos(ctx); break;
            }
        }

        private static bool HasGround(EnvironmentTheme theme) => theme.groundHeight > -500f;

        // =====================================================================
        // Shared world pieces
        // =====================================================================

        private static void BuildGround(Context ctx)
        {
            if (!HasGround(ctx.Theme)) return;
            float radius = ctx.Area.width * 2.2f + 1200f;
            Vector2 c = ctx.Area.center;
            ctx.Prop("Ground", ctx.Root, AssetFactory.Builtin("Cylinder"), ctx.Theme.ground,
                new Vector3(c.x, ctx.Theme.groundHeight - 1f, c.y), new Vector3(radius, 1f, radius));
        }

        /// <summary>Support columns under the main road, skipped wherever another deck passes underneath.</summary>
        private static void BuildPillars(Context ctx)
        {
            if (ctx.Theme.style == EnvironmentStyle.Cosmos) return;

            Transform group = ctx.Group("Pillars");
            TrackPath main = ctx.Layout.Main;
            Mesh mesh = AssetFactory.Frustum(10, 0.82f);
            for (int i = 0; i < main.Count; i += 28)
            {
                if (!main.solid[i] || !main.solid[main.Wrap(i + 6)] || !main.solid[main.Wrap(i - 6)]) continue;

                Vector3 top = main.points[i] - Vector3.up * (TrackMeshBuilder.DeckThickness - 0.2f);
                float bottomY = HasGround(ctx.Theme) ? ctx.Theme.groundHeight : top.y - 90f;
                if (ctx.HasDeckBelow(top, bottomY, main.halfWidth * 0.5f + 3f)) continue;

                float height = top.y - bottomY;
                float width = Mathf.Clamp(main.halfWidth * 0.55f, 4f, 7f);
                ctx.Prop("Pillar", group, mesh, ctx.Theme.pillar, new Vector3(top.x, bottomY, top.z), new Vector3(width * 1.3f, height, width * 1.3f));
            }
        }

        private static void Cloud(Context ctx, Transform parent, Vector3 pos, float size, Color color)
        {
            Mesh sphere = AssetFactory.Builtin("Sphere");
            int puffs = ctx.RangeInt(3, 6);
            for (int i = 0; i < puffs; i++)
            {
                Vector3 offset = new Vector3(ctx.Range(-0.8f, 0.8f) * size, ctx.Range(-0.1f, 0.25f) * size, ctx.Range(-0.5f, 0.5f) * size);
                float s = size * ctx.Range(0.6f, 1.05f);
                ctx.Prop("Puff", parent, sphere, color, pos + offset, new Vector3(s * 1.4f, s * 0.7f, s));
            }
        }

        private static void Tree(Context ctx, Transform parent, Vector3 basePos, float height, Color trunk, Color leaves, bool pine)
        {
            float trunkH = height * (pine ? 0.3f : 0.45f);
            ctx.Prop("Trunk", parent, AssetFactory.Frustum(6, 0.7f), trunk, basePos, new Vector3(height * 0.12f, trunkH, height * 0.12f));
            if (pine)
            {
                for (int k = 0; k < 3; k++)
                {
                    float w = height * (0.62f - k * 0.15f);
                    float y = trunkH * 0.8f + k * height * 0.22f;
                    ctx.Prop("Needles", parent, AssetFactory.Cone(7), leaves, basePos + Vector3.up * y, new Vector3(w, height * 0.42f, w));
                }
            }
            else
            {
                float s = height * 0.6f;
                ctx.Prop("Crown", parent, AssetFactory.Rock(ctx.RangeInt(0, 3)), leaves, basePos + Vector3.up * (trunkH + s * 0.3f), new Vector3(s, s * 0.9f, s));
            }
        }

        private static void Mountain(Context ctx, Transform parent, Vector3 basePos, float radius, float height, Color body, Color cap)
        {
            Quaternion rot = Quaternion.Euler(0f, ctx.Range(0f, 360f), 0f);
            ctx.Prop("Mountain", parent, AssetFactory.Cone(7), body, basePos, new Vector3(radius * 2f, height, radius * 2f), rot);
            if (cap.a > 0f)
            {
                float capH = height * 0.32f;
                ctx.Prop("Cap", parent, AssetFactory.Cone(7), cap, basePos + Vector3.up * (height - capH), new Vector3(radius * 2f * 0.33f, capH, radius * 2f * 0.33f), rot);
            }
        }

        private static void Rock(Context ctx, Transform parent, Vector3 pos, float size, Color color)
        {
            ctx.Prop("Rock", parent, AssetFactory.Rock(ctx.RangeInt(0, 4)), color, pos,
                new Vector3(size * ctx.Range(0.8f, 1.3f), size * ctx.Range(0.6f, 1f), size * ctx.Range(0.8f, 1.3f)),
                Quaternion.Euler(ctx.Range(-15f, 15f), ctx.Range(0f, 360f), ctx.Range(-15f, 15f)));
        }

        private static void Balloon(Context ctx, Transform parent, Vector3 pos, float size, Color envelope, Color stripe)
        {
            Mesh sphere = AssetFactory.Builtin("Sphere");
            ctx.Prop("Envelope", parent, sphere, envelope, pos, new Vector3(size, size * 1.15f, size));
            ctx.Prop("Stripe", parent, sphere, stripe, pos, new Vector3(size * 1.02f, size * 0.35f, size * 1.02f));
            ctx.Prop("Basket", parent, AssetFactory.Builtin("Cube"), new Color(0.55f, 0.36f, 0.2f), pos - Vector3.up * size * 0.95f, Vector3.one * size * 0.22f);
        }

        // =====================================================================
        // Themes
        // =====================================================================

        private static void SkyIslands(Context ctx)
        {
            EnvironmentTheme t = ctx.Theme;
            Transform clouds = ctx.Group("CloudSea");
            for (int i = 0; i < 70; i++)
            {
                Vector3 p = ctx.RandomInArea(0f);
                p.y = t.groundHeight + ctx.Range(-2f, 6f);
                Cloud(ctx, clouds, p, ctx.Range(30f, 70f), Color.Lerp(t.propC, t.cloudShadow, ctx.Range(0f, 0.3f)));
            }

            Transform islands = ctx.Group("FloatingIslands");
            ctx.Scatter(18, 30f, 120f, 18f, (pos, roadY) =>
            {
                float radius = ctx.Range(10f, 22f);
                Vector3 top = new Vector3(pos.x, roadY + ctx.Range(-24f, -12f), pos.z);
                if (!ctx.IsClear(top, radius, top.y - radius * 1.6f, top.y + 10f)) return false;
                ctx.Prop("Grass", islands, AssetFactory.Frustum(8, 0.92f), t.propA, top - Vector3.up * 1.5f, new Vector3(radius * 2f, 1.5f, radius * 2f));
                ctx.Prop("Rock", islands, AssetFactory.Cone(8), t.propB, top - Vector3.up * 1.5f, new Vector3(radius * 1.9f, -radius * 1.5f, radius * 1.9f));
                int trees = ctx.RangeInt(1, 4);
                for (int k = 0; k < trees; k++)
                {
                    Vector3 o = new Vector3(ctx.Range(-0.5f, 0.5f) * radius, 0f, ctx.Range(-0.5f, 0.5f) * radius);
                    Tree(ctx, islands, top + o, ctx.Range(6f, 10f), new Color(0.5f, 0.33f, 0.2f), Color.Lerp(t.propA, Color.white, 0.15f), false);
                }
                return true;
            });

            Transform sky = ctx.Group("SkyClouds");
            ctx.Scatter(30, 60f, 260f, 20f, (pos, roadY) =>
            {
                Vector3 p = new Vector3(pos.x, roadY + ctx.Range(-30f, 40f), pos.z);
                if (!ctx.IsClear(p, 25f, p.y - 10f, p.y + 10f)) return false;
                Cloud(ctx, sky, p, ctx.Range(10f, 22f), t.propC);
                return true;
            });

            Transform balloons = ctx.Group("Balloons");
            ctx.Scatter(7, 70f, 220f, 10f, (pos, roadY) =>
            {
                Vector3 p = new Vector3(pos.x, roadY + ctx.Range(15f, 45f), pos.z);
                if (!ctx.IsClear(p, 12f, p.y - 12f, p.y + 10f)) return false;
                Balloon(ctx, balloons, p, ctx.Range(7f, 11f), ctx.Pick(new Color(1f, 0.4f, 0.35f), new Color(1f, 0.8f, 0.2f), new Color(0.4f, 0.7f, 1f)), Color.white);
                return true;
            });
        }

        private static void SunsetCanyon(Context ctx)
        {
            EnvironmentTheme t = ctx.Theme;
            Transform mesas = ctx.Group("Mesas");
            ctx.Scatter(40, 25f, 260f, 30f, (pos, roadY) =>
            {
                float radius = ctx.Range(14f, 34f);
                float top = Mathf.Min(roadY - 10f, t.groundHeight + ctx.Range(30f, 90f));
                if (top - t.groundHeight < 12f) return false;
                Vector3 basePos = new Vector3(pos.x, t.groundHeight, pos.z);
                if (!ctx.IsClear(basePos, radius, t.groundHeight, top)) return false;
                float h = top - t.groundHeight;
                Quaternion rot = Quaternion.Euler(0f, ctx.Range(0f, 360f), 0f);
                ctx.Prop("MesaBase", mesas, AssetFactory.Frustum(7, 0.78f), t.propA, basePos, new Vector3(radius * 2f, h * 0.62f, radius * 2f), rot);
                ctx.Prop("MesaTop", mesas, AssetFactory.Frustum(7, 0.85f), t.propB, basePos + Vector3.up * h * 0.62f, new Vector3(radius * 1.56f, h * 0.38f, radius * 1.56f), rot);
                return true;
            });

            Transform spires = ctx.Group("Spires");
            ctx.Scatter(35, 30f, 320f, 12f, (pos, roadY) =>
            {
                float h = ctx.Range(30f, 80f);
                float w = ctx.Range(5f, 10f);
                Vector3 basePos = new Vector3(pos.x, t.groundHeight, pos.z);
                if (!ctx.IsClear(basePos, w, t.groundHeight, t.groundHeight + h)) return false;
                ctx.Prop("Spire", spires, AssetFactory.Frustum(6, 0.35f), ctx.Pick(t.propA, t.propB), basePos, new Vector3(w, h, w), Quaternion.Euler(0f, ctx.Range(0f, 360f), 0f));
                return true;
            });

            Transform rocks = ctx.Group("Boulders");
            for (int i = 0; i < 60; i++)
            {
                Vector3 p = ctx.RandomInArea(0f);
                p.y = t.groundHeight;
                Rock(ctx, rocks, p, ctx.Range(4f, 14f), ctx.Pick(t.propA, t.propC));
            }
        }

        private static void TropicalSea(Context ctx)
        {
            EnvironmentTheme t = ctx.Theme;
            Transform islands = ctx.Group("Islands");
            ctx.Scatter(22, 30f, 300f, 35f, (pos, roadY) =>
            {
                float radius = ctx.Range(18f, 40f);
                Vector3 center = new Vector3(pos.x, t.groundHeight, pos.z);
                if (!ctx.IsClear(center, radius, t.groundHeight, t.groundHeight + 22f)) return false;
                ctx.Prop("Sand", islands, AssetFactory.Builtin("Sphere"), t.propA, center, new Vector3(radius * 2f, radius * 0.35f, radius * 2f));
                int palms = ctx.RangeInt(2, 5);
                for (int k = 0; k < palms; k++)
                {
                    Vector3 o = new Vector3(ctx.Range(-0.4f, 0.4f) * radius, radius * 0.12f, ctx.Range(-0.4f, 0.4f) * radius);
                    Palm(ctx, islands, center + o, ctx.Range(10f, 16f), t);
                }
                if (ctx.Chance(0.5f)) Rock(ctx, islands, center + new Vector3(radius * 0.5f, 0f, 0f), ctx.Range(4f, 8f), t.propC);
                return true;
            });

            Transform reef = ctx.Group("Rocks");
            for (int i = 0; i < 35; i++)
            {
                Vector3 p = ctx.RandomInArea(0f);
                p.y = t.groundHeight;
                Rock(ctx, reef, p, ctx.Range(3f, 9f), t.propC);
            }

            Transform lighthouse = ctx.Group("Lighthouse");
            ctx.Scatter(1, 60f, 160f, 30f, (pos, roadY) =>
            {
                Vector3 b = new Vector3(pos.x, t.groundHeight, pos.z);
                if (!ctx.IsClear(b, 12f, t.groundHeight, t.groundHeight + 40f)) return false;
                ctx.Prop("Island", lighthouse, AssetFactory.Builtin("Sphere"), t.propA, b, new Vector3(30f, 8f, 30f));
                for (int k = 0; k < 4; k++)
                {
                    ctx.Prop("Tower", lighthouse, AssetFactory.Frustum(10, 0.92f), k % 2 == 0 ? Color.white : new Color(0.95f, 0.25f, 0.25f),
                        b + Vector3.up * (3f + k * 7f), new Vector3(7f - k * 0.5f, 7f, 7f - k * 0.5f));
                }
                ctx.Prop("Lamp", lighthouse, AssetFactory.Builtin("Sphere"), new Color(1f, 0.95f, 0.6f), b + Vector3.up * 33f, Vector3.one * 5f);
                return true;
            });
        }

        private static void Palm(Context ctx, Transform parent, Vector3 basePos, float height, EnvironmentTheme t)
        {
            float lean = ctx.Range(-14f, 14f);
            Quaternion rot = Quaternion.Euler(lean, ctx.Range(0f, 360f), 0f);
            ctx.Prop("Trunk", parent, AssetFactory.Frustum(6, 0.6f), t.propC, basePos, new Vector3(1.4f, height, 1.4f), rot);
            Vector3 top = basePos + rot * Vector3.up * height;
            for (int k = 0; k < 5; k++)
            {
                Quaternion leaf = Quaternion.Euler(0f, k * 72f, 0f);
                Vector3 offset = leaf * new Vector3(0f, 0f, height * 0.25f);
                ctx.Prop("Leaf", parent, AssetFactory.Builtin("Sphere"), t.propB, top + offset - Vector3.up * 0.6f,
                    new Vector3(height * 0.16f, height * 0.05f, height * 0.5f), leaf * Quaternion.Euler(18f, 0f, 0f));
            }
        }

        private static void PineForest(Context ctx)
        {
            EnvironmentTheme t = ctx.Theme;
            Transform hills = ctx.Group("Hills");
            for (int i = 0; i < 26; i++)
            {
                Vector3 p = ctx.RandomInArea(-50f);
                float r = ctx.Range(50f, 120f);
                float h = ctx.Range(12f, 30f);
                p.y = t.groundHeight;
                if (!ctx.IsClear(p, r * 0.6f, t.groundHeight, t.groundHeight + h * 0.5f)) continue;
                ctx.Prop("Hill", hills, AssetFactory.Builtin("Sphere"), Color.Lerp(t.ground, t.propC, ctx.Range(0f, 0.6f)), p, new Vector3(r * 2f, h, r * 2f));
            }

            Transform mountains = ctx.Group("Mountains");
            for (int i = 0; i < 10; i++)
            {
                Vector3 p = ctx.RandomOnRing(ctx.Area.width * 0.75f, ctx.Area.width * 1.1f);
                p.y = t.groundHeight;
                Mountain(ctx, mountains, p, ctx.Range(80f, 160f), ctx.Range(110f, 200f), new Color(0.42f, 0.5f, 0.55f), new Color(0.95f, 0.97f, 1f));
            }

            Transform forest = ctx.Group("Pines");
            ctx.Scatter(160, 20f, 280f, 6f, (pos, roadY) =>
            {
                float h = ctx.Range(12f, 24f);
                Vector3 b = new Vector3(pos.x, t.groundHeight, pos.z);
                if (!ctx.IsClear(b, 5f, t.groundHeight, t.groundHeight + h)) return false;
                Tree(ctx, forest, b, h, t.propB, Color.Lerp(t.propA, t.propC, ctx.Range(0f, 0.4f)), true);
                return true;
            });
        }

        private static void DesertDunes(Context ctx)
        {
            EnvironmentTheme t = ctx.Theme;
            Transform dunes = ctx.Group("Dunes");
            for (int i = 0; i < 40; i++)
            {
                Vector3 p = ctx.RandomInArea(0f);
                p.y = t.groundHeight;
                float r = ctx.Range(30f, 90f);
                float h = ctx.Range(6f, 20f);
                if (!ctx.IsClear(p, r * 0.6f, t.groundHeight, t.groundHeight + h * 0.5f)) continue;
                ctx.Prop("Dune", dunes, AssetFactory.Builtin("Sphere"), Color.Lerp(t.ground, t.propA, ctx.Range(0f, 0.7f)), p,
                    new Vector3(r * 2.4f, h, r * 1.6f), Quaternion.Euler(0f, ctx.Range(0f, 180f), 0f));
            }

            Transform pyramids = ctx.Group("Pyramids");
            int placed = 0;
            for (int attempt = 0; attempt < 40 && placed < 3; attempt++)
            {
                Vector3 p = ctx.RandomOnRing(ctx.Area.width * 0.45f, ctx.Area.width * 0.8f);
                float size = ctx.Range(70f, 120f);
                p.y = t.groundHeight;
                if (!ctx.IsClear(p, size * 0.7f, t.groundHeight, t.groundHeight + size * 0.7f)) continue;
                ctx.Prop("Pyramid", pyramids, AssetFactory.Cone(4), t.propC, p, new Vector3(size * 1.4f, size * 0.75f, size * 1.4f), Quaternion.Euler(0f, 45f + ctx.Range(-10f, 10f), 0f));
                placed++;
            }

            Transform cacti = ctx.Group("Cacti");
            ctx.Scatter(55, 18f, 220f, 4f, (pos, roadY) =>
            {
                float h = ctx.Range(6f, 13f);
                Vector3 b = new Vector3(pos.x, t.groundHeight, pos.z);
                if (!ctx.IsClear(b, 4f, t.groundHeight, t.groundHeight + h)) return false;
                Mesh cyl = AssetFactory.Frustum(8, 0.85f);
                ctx.Prop("Cactus", cacti, cyl, t.propB, b, new Vector3(1.8f, h, 1.8f));
                for (int k = 0; k < 2; k++)
                {
                    float side = k == 0 ? 1f : -1f;
                    float armY = h * ctx.Range(0.35f, 0.6f);
                    ctx.Prop("Arm", cacti, cyl, t.propB, b + new Vector3(side * 1.6f, armY, 0f), new Vector3(1.2f, h * 0.35f, 1.2f));
                    ctx.Prop("Elbow", cacti, cyl, t.propB, b + new Vector3(side * 0.6f, armY, 0f), new Vector3(1.2f, 2.2f, 1.2f), Quaternion.Euler(0f, 0f, side * -90f));
                }
                return true;
            });

            Transform rocks = ctx.Group("Rocks");
            for (int i = 0; i < 30; i++)
            {
                Vector3 p = ctx.RandomInArea(0f);
                p.y = t.groundHeight;
                Rock(ctx, rocks, p, ctx.Range(4f, 12f), new Color(0.76f, 0.47f, 0.3f));
            }
        }

        private static void SnowPeaks(Context ctx)
        {
            EnvironmentTheme t = ctx.Theme;
            Transform mountains = ctx.Group("Mountains");
            ctx.Scatter(24, 60f, 360f, 60f, (pos, roadY) =>
            {
                float r = ctx.Range(50f, 110f);
                float top = t.groundHeight + ctx.Range(80f, 170f);
                Vector3 b = new Vector3(pos.x, t.groundHeight, pos.z);
                if (!ctx.IsClear(b, r * 0.55f, t.groundHeight, top)) return false;
                Mountain(ctx, mountains, b, r, top - t.groundHeight, t.propB, t.propA);
                return true;
            });

            Transform far = ctx.Group("FarPeaks");
            for (int i = 0; i < 12; i++)
            {
                Vector3 p = ctx.RandomOnRing(ctx.Area.width * 0.85f, ctx.Area.width * 1.2f);
                p.y = t.groundHeight;
                Mountain(ctx, far, p, ctx.Range(120f, 200f), ctx.Range(180f, 280f), t.propB, t.propA);
            }

            Transform pines = ctx.Group("SnowPines");
            ctx.Scatter(90, 20f, 240f, 6f, (pos, roadY) =>
            {
                float h = ctx.Range(10f, 20f);
                Vector3 b = new Vector3(pos.x, t.groundHeight, pos.z);
                if (!ctx.IsClear(b, 5f, t.groundHeight, t.groundHeight + h)) return false;
                Tree(ctx, pines, b, h, new Color(0.4f, 0.3f, 0.25f), ctx.Chance(0.5f) ? t.propC : Color.Lerp(t.propC, Color.white, 0.55f), true);
                return true;
            });

            Transform crystals = ctx.Group("IceCrystals");
            ctx.Scatter(22, 25f, 160f, 8f, (pos, roadY) =>
            {
                float h = ctx.Range(10f, 26f);
                Vector3 b = new Vector3(pos.x, t.groundHeight, pos.z);
                if (!ctx.IsClear(b, 6f, t.groundHeight, t.groundHeight + h)) return false;
                ctx.Prop("Crystal", crystals, AssetFactory.Frustum(5, 0f), new Color(0.62f, 0.9f, 1f), b, new Vector3(5f, h, 5f), Quaternion.Euler(ctx.Range(-12f, 12f), ctx.Range(0f, 360f), ctx.Range(-12f, 12f)));
                return true;
            });
        }

        private static void NeonCity(Context ctx)
        {
            EnvironmentTheme t = ctx.Theme;
            Transform city = ctx.Group("Skyscrapers");
            Mesh cube = AssetFactory.Builtin("Cube");
            ctx.Scatter(120, 22f, 340f, 14f, (pos, roadY) =>
            {
                float w = ctx.Range(14f, 30f);
                float d = ctx.Range(14f, 30f);
                float top = t.groundHeight + ctx.Range(40f, 150f);
                Vector3 b = new Vector3(pos.x, t.groundHeight, pos.z);
                if (!ctx.IsClear(b, Mathf.Max(w, d) * 0.7f, t.groundHeight, top)) return false;
                float h = top - t.groundHeight;
                Color body = Color.Lerp(t.propA, Color.black, ctx.Range(0f, 0.4f));
                ctx.Prop("Tower", city, cube, body, b + Vector3.up * h * 0.5f, new Vector3(w, h, d));

                Color neon = ctx.Chance(0.5f) ? t.propB : t.propC;
                int bands = ctx.RangeInt(2, 6);
                for (int k = 0; k < bands; k++)
                {
                    float y = h * ctx.Range(0.25f, 0.97f);
                    ctx.Prop("Neon", city, cube, neon, b + Vector3.up * y, new Vector3(w + 0.6f, 0.8f, d + 0.6f));
                }
                if (ctx.Chance(0.35f))
                {
                    ctx.Prop("Antenna", city, cube, neon, b + Vector3.up * (h + 6f), new Vector3(1f, 12f, 1f));
                }
                return true;
            });

            Transform glow = ctx.Group("SkyLights");
            for (int i = 0; i < 40; i++)
            {
                Vector3 p = ctx.RandomInArea(0f);
                p.y = t.groundHeight + 1f;
                ctx.Prop("StreetGlow", glow, cube, ctx.Pick(t.propB, t.propC), p, new Vector3(ctx.Range(60f, 160f), 0.5f, 3f), Quaternion.Euler(0f, ctx.Pick(0f, 90f), 0f));
            }
        }

        private static void Volcano(Context ctx)
        {
            EnvironmentTheme t = ctx.Theme;
            Transform volcanoes = ctx.Group("Volcanoes");
            for (int attempt = 0, placed = 0; attempt < 60 && placed < 6; attempt++)
            {
                Vector3 p = ctx.RandomOnRing(ctx.Area.width * 0.4f, ctx.Area.width * 0.95f);
                float r = ctx.Range(80f, 150f);
                float h = ctx.Range(90f, 170f);
                p.y = t.groundHeight;
                if (!ctx.IsClear(p, r * 0.6f, t.groundHeight, t.groundHeight + h)) continue;
                ctx.Prop("Volcano", volcanoes, AssetFactory.Frustum(8, 0.22f), t.propA, p, new Vector3(r * 2f, h, r * 2f), Quaternion.Euler(0f, ctx.Range(0f, 360f), 0f));
                ctx.Prop("Crater", volcanoes, AssetFactory.Frustum(8, 0.6f), t.propB, p + Vector3.up * h, new Vector3(r * 0.44f, 3f, r * 0.44f));
                for (int k = 0; k < 3; k++)
                {
                    // Rising ash plume: puffs grow and drift as they climb.
                    float puff = r * (0.22f + k * 0.1f);
                    Vector3 drift = new Vector3(k * 6f, h + 14f + k * puff * 0.9f, k * 4f);
                    ctx.Prop("Smoke", volcanoes, AssetFactory.Builtin("Sphere"), Color.Lerp(new Color(0.35f, 0.26f, 0.25f), new Color(0.5f, 0.42f, 0.42f), k / 2f),
                        p + drift, Vector3.one * puff);
                }
                placed++;
            }

            Transform spires = ctx.Group("BasaltSpires");
            ctx.Scatter(60, 22f, 300f, 10f, (pos, roadY) =>
            {
                float h = ctx.Range(20f, 70f);
                float w = ctx.Range(6f, 16f);
                Vector3 b = new Vector3(pos.x, t.groundHeight, pos.z);
                if (!ctx.IsClear(b, w, t.groundHeight, t.groundHeight + h)) return false;
                ctx.Prop("Spire", spires, AssetFactory.Frustum(6, 0.3f), ctx.Pick(t.propA, t.propC), b, new Vector3(w, h, w), Quaternion.Euler(ctx.Range(-6f, 6f), ctx.Range(0f, 360f), 0f));
                return true;
            });

            Transform embers = ctx.Group("FloatingRocks");
            ctx.Scatter(24, 40f, 200f, 10f, (pos, roadY) =>
            {
                Vector3 p = new Vector3(pos.x, roadY + ctx.Range(-25f, 30f), pos.z);
                float s = ctx.Range(4f, 10f);
                if (!ctx.IsClear(p, s, p.y - s, p.y + s)) return false;
                Rock(ctx, embers, p, s, t.propC);
                return true;
            });
        }

        private static void CandyClouds(Context ctx)
        {
            EnvironmentTheme t = ctx.Theme;
            Transform sea = ctx.Group("CottonCandySea");
            for (int i = 0; i < 70; i++)
            {
                Vector3 p = ctx.RandomInArea(0f);
                p.y = t.groundHeight + ctx.Range(-2f, 6f);
                Cloud(ctx, sea, p, ctx.Range(30f, 70f), Color.Lerp(t.ground, t.propA, ctx.Range(0f, 0.35f)));
            }

            Transform lollipops = ctx.Group("Lollipops");
            ctx.Scatter(30, 25f, 220f, 10f, (pos, roadY) =>
            {
                float h = ctx.Range(25f, 55f);
                float r = ctx.Range(8f, 15f);
                Vector3 b = new Vector3(pos.x, t.groundHeight, pos.z);
                if (!ctx.IsClear(b, r, t.groundHeight, t.groundHeight + h + r)) return false;
                ctx.Prop("Stick", lollipops, AssetFactory.Frustum(6, 1f), Color.white, b, new Vector3(1.6f, h, 1.6f));
                Quaternion face = Quaternion.Euler(90f, ctx.Range(0f, 360f), 0f);
                ctx.Prop("Candy", lollipops, AssetFactory.Builtin("Cylinder"), ctx.Pick(t.propA, t.propB, t.propC), b + Vector3.up * h, new Vector3(r * 2f, 1.2f, r * 2f), face);
                ctx.Prop("Swirl", lollipops, AssetFactory.Builtin("Cylinder"), Color.white, b + Vector3.up * h, new Vector3(r * 1.1f, 1.3f, r * 1.1f), face);
                return true;
            });

            Transform gumdrops = ctx.Group("Gumdrops");
            ctx.Scatter(40, 20f, 260f, 10f, (pos, roadY) =>
            {
                float r = ctx.Range(6f, 14f);
                Vector3 b = new Vector3(pos.x, t.groundHeight + 2f, pos.z);
                if (!ctx.IsClear(b, r, b.y, b.y + r)) return false;
                ctx.Prop("Gumdrop", gumdrops, AssetFactory.Frustum(10, 0.45f), ctx.Pick(t.propA, t.propB, t.propC, new Color(0.6f, 0.5f, 1f)), b, new Vector3(r * 2f, r * 1.3f, r * 2f));
                return true;
            });

            Transform balloons = ctx.Group("Balloons");
            ctx.Scatter(10, 60f, 220f, 10f, (pos, roadY) =>
            {
                Vector3 p = new Vector3(pos.x, roadY + ctx.Range(15f, 40f), pos.z);
                if (!ctx.IsClear(p, 12f, p.y - 12f, p.y + 10f)) return false;
                Balloon(ctx, balloons, p, ctx.Range(6f, 10f), ctx.Pick(t.propA, t.propB, t.propC), Color.white);
                return true;
            });
        }

        private static void Cosmos(Context ctx)
        {
            EnvironmentTheme t = ctx.Theme;
            Vector2 c = ctx.Area.center;
            Mesh cube = AssetFactory.Builtin("Cube");

            Transform stars = ctx.Group("Stars");
            for (int i = 0; i < 260; i++)
            {
                Vector3 dir = ctx.RandomDirection();
                if (dir.y < -0.35f) dir.y = -dir.y;
                Vector3 p = new Vector3(c.x, 0f, c.y) + dir * ctx.Range(700f, 820f);
                float s = ctx.Range(1.5f, 4f);
                ctx.Prop("Star", stars, cube, ctx.Chance(0.15f) ? t.propB : Color.white, p, Vector3.one * s, Quaternion.Euler(45f, 45f, 0f));
            }

            Transform planets = ctx.Group("Planets");
            for (int i = 0; i < 3; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, i * 125f + ctx.Range(-20f, 20f), 0f) * Vector3.forward;
                Vector3 p = new Vector3(c.x, ctx.Range(40f, 160f), c.y) + dir * ctx.Range(520f, 650f);
                float r = ctx.Range(50f, 110f);
                Color body = i == 0 ? t.propC : i == 1 ? new Color(0.45f, 0.55f, 1f) : new Color(0.55f, 0.95f, 0.75f);
                ctx.Prop("Planet", planets, AssetFactory.Builtin("Sphere"), body, p, Vector3.one * r * 2f);
                if (i != 1)
                {
                    ctx.Prop("Ring", planets, AssetFactory.Builtin("Cylinder"), Color.Lerp(body, Color.white, 0.5f), p, new Vector3(r * 3.6f, 0.4f, r * 3.6f), Quaternion.Euler(ctx.Range(10f, 25f), 0f, ctx.Range(-20f, 20f)));
                }
            }

            Transform asteroids = ctx.Group("Asteroids");
            ctx.Scatter(70, 30f, 300f, 12f, (pos, roadY) =>
            {
                Vector3 p = new Vector3(pos.x, roadY + ctx.Range(-60f, 50f), pos.z);
                float s = ctx.Range(4f, 22f);
                if (!ctx.IsClear(p, s, p.y - s, p.y + s)) return false;
                Rock(ctx, asteroids, p, s, ctx.Pick(t.propA, Color.Lerp(t.propA, t.propC, 0.3f)));
                return true;
            });

            Transform crystals = ctx.Group("Crystals");
            ctx.Scatter(26, 30f, 200f, 8f, (pos, roadY) =>
            {
                Vector3 p = new Vector3(pos.x, roadY + ctx.Range(-40f, 30f), pos.z);
                float h = ctx.Range(6f, 16f);
                if (!ctx.IsClear(p, h, p.y - h, p.y + h)) return false;
                ctx.Prop("Crystal", crystals, AssetFactory.Frustum(5, 0f), t.propB, p, new Vector3(h * 0.5f, h, h * 0.5f), Quaternion.Euler(ctx.Range(0f, 360f), ctx.Range(0f, 360f), 0f));
                return true;
            });
        }

        // =====================================================================
        // Placement context
        // =====================================================================

        private sealed class Context
        {
            public readonly Transform Root;
            public readonly EnvironmentTheme Theme;
            public readonly TrackLayout Layout;
            public readonly Rect Area;
            private readonly System.Random _rng;
            private readonly List<Vector4> _road = new List<Vector4>(); // xyz + half width

            public Context(Transform root, EnvironmentTheme theme, TrackLayout layout, int seed)
            {
                Root = root;
                Theme = theme;
                Layout = layout;
                _rng = new System.Random(seed);
                Rect b = layout.Bounds;
                Area = new Rect(b.xMin - 220f, b.yMin - 220f, b.width + 440f, b.height + 440f);

                for (int p = 0; p <= layout.Branches.Count; p++)
                {
                    TrackPath path = layout.GetPath(p);
                    for (int i = 0; i < path.Count; i += 2)
                    {
                        Vector3 pt = path.points[i];
                        _road.Add(new Vector4(pt.x, pt.y, pt.z, path.DrivableHalfWidth));
                    }
                }
                foreach (Vector3 f in layout.JumpFlightPoints) _road.Add(new Vector4(f.x, f.y, f.z, 9f));
            }

            public float Range(float min, float max) => min + (float)_rng.NextDouble() * (max - min);
            public int RangeInt(int min, int maxExclusive) => _rng.Next(min, maxExclusive);
            public bool Chance(float p) => _rng.NextDouble() < p;
            public T Pick<T>(params T[] options) => options[_rng.Next(options.Length)];

            public Vector3 RandomDirection()
            {
                float z = Range(-1f, 1f);
                float a = Range(0f, Mathf.PI * 2f);
                float r = Mathf.Sqrt(1f - z * z);
                return new Vector3(r * Mathf.Cos(a), z, r * Mathf.Sin(a));
            }

            public Vector3 RandomInArea(float margin)
            {
                return new Vector3(Range(Area.xMin - margin, Area.xMax + margin), 0f, Range(Area.yMin - margin, Area.yMax + margin));
            }

            public Vector3 RandomOnRing(float minRadius, float maxRadius)
            {
                float a = Range(0f, Mathf.PI * 2f);
                float r = Range(minRadius, maxRadius);
                return new Vector3(Area.center.x + Mathf.Cos(a) * r, 0f, Area.center.y + Mathf.Sin(a) * r);
            }

            /// <summary>
            /// Tries to place 'count' props at a random sideways distance from random road points.
            /// The callback receives the candidate position and the road height there; return false to retry.
            /// </summary>
            public void Scatter(int count, float minOffset, float maxOffset, float extraRadius, System.Func<Vector3, float, bool> place)
            {
                TrackPath main = Layout.Main;
                int placed = 0;
                for (int attempt = 0; attempt < count * 8 && placed < count; attempt++)
                {
                    int i = _rng.Next(main.Count);
                    float side = Chance(0.5f) ? 1f : -1f;
                    float offset = main.DrivableHalfWidth + extraRadius + Range(minOffset, maxOffset);
                    Vector3 p = main.points[i] + main.rights[i] * (side * offset) + main.forwards[i] * Range(-20f, 20f);
                    if (place(new Vector3(p.x, 0f, p.z), main.points[i].y)) placed++;
                }
            }

            /// <summary>True if a prop occupying [bottomY, topY] within 'radius' stays clear of all roads and jump paths.</summary>
            public bool IsClear(Vector3 pos, float radius, float bottomY, float topY)
            {
                foreach (Vector4 r in _road)
                {
                    float dx = pos.x - r.x;
                    float dz = pos.z - r.z;
                    float reach = radius + r.w + 6f;
                    if (dx * dx + dz * dz > reach * reach) continue;
                    if (topY > r.y - 10f && bottomY < r.y + 24f) return false;
                }
                return true;
            }

            public bool HasDeckBelow(Vector3 top, float bottomY, float radius)
            {
                foreach (Vector4 r in _road)
                {
                    float dx = top.x - r.x;
                    float dz = top.z - r.z;
                    float reach = radius + r.w;
                    if (dx * dx + dz * dz > reach * reach) continue;
                    if (r.y < top.y - 3f && r.y > bottomY) return true;
                }
                return false;
            }

            public Transform Group(string name)
            {
                var go = new GameObject(name);
                go.transform.SetParent(Root, false);
                return go.transform;
            }

            public GameObject Prop(string name, Transform parent, Mesh mesh, Color color, Vector3 position, Vector3 scale, Quaternion? rotation = null)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(position, rotation ?? Quaternion.identity);
                go.transform.localScale = scale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = AssetFactory.Toon(color);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                return go;
            }
        }
    }
}
