using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Drifty.EditorTools
{
    /// <summary>Everything the baker needs to know about a generated track.</summary>
    public sealed class TrackLayout
    {
        public TrackPath Main;
        public readonly List<TrackPath> Branches = new List<TrackPath>();
        public readonly List<BoostPadInfo> BoostPads = new List<BoostPadInfo>();
        public readonly List<GapInfo> Gaps = new List<GapInfo>();
        public readonly List<Vector3> JumpFlightPoints = new List<Vector3>(); // airborne lines (keep props clear)
        public Rect Bounds;
        public float MinY;
        public float MaxY;
        public float ClosureLength;
        public int Warnings;
        public readonly StringBuilder Report = new StringBuilder();

        public TrackPath GetPath(int id) => id == 0 ? Main : Branches[id - 1];

        public void Warn(string message)
        {
            Warnings++;
            Report.AppendLine("  WARNING: " + message);
        }
    }

    /// <summary>
    /// Turns a TrackRecipe into baked TrackPaths:
    /// 1. "Drive" the recipe like a turtle (straights + constant-radius arcs).
    /// 2. Close the loop back to the start with the shortest Dubins curve.
    /// 3. Smooth heights, resample every ~2 m, add jump ramps and gaps.
    /// 4. Build shortcut branches, the AI racing line, and validate deck clearances.
    /// </summary>
    public static class TrackShapeBuilder
    {
        public const float StartLineDistance = 60f;
        public const float BranchHalfWidth = 5.5f;
        public const float KickLength = 14f;
        public const float NominalJumpSpeed = 25f;
        public const float RunUpLength = 34f;

        private const float SampleSpacing = 2f;
        private const float DenseStep = 0.5f;
        private const float ClosureRadius = 30f;
        private const float CurbWidth = 1.2f;
        private const float HeightSmoothMeters = 12f;
        private const float MinDeckClearance = 6.5f;

        private struct Turtle
        {
            public Vector2 pos;      // x, z
            public float heading;    // degrees, clockwise from +Z
            public float height;
        }

        private sealed class DenseLine
        {
            public readonly List<Vector3> points = new List<Vector3>();
            public readonly List<(int start, int end, float kick)> gaps = new List<(int, int, float)>();
            public readonly List<int> cutStarts = new List<int>();
            public readonly List<int> cutEnds = new List<int>();
            public readonly List<(int index, float lateral)> pads = new List<(int, float)>();
        }

        public static TrackLayout Build(LevelDesign design)
        {
            var layout = new TrackLayout();
            DenseLine dense = DriveRecipe(design.Track, layout);
            SmoothHeights(dense.points, closed: true);

            float[] cum = Cumulative(dense.points, closed: true);
            float loopLength = cum[cum.Length - 1];

            layout.Main = ResampleMain(dense, cum, loopLength, design.RoadWidth * 0.5f);
            TrackPath main = layout.Main;

            // Gaps + kicker ramps on the main loop
            foreach (var g in dense.gaps)
            {
                float start = ShiftToStart(cum[g.start], loopLength);
                float end = ShiftToStart(cum[g.end], loopLength);
                ApplyGap(main, 0, start, end, g.kick, layout);
                CheckLandingStraight(main, start, end, g.kick, layout);
            }

            foreach (var pad in dense.pads)
            {
                layout.BoostPads.Add(new BoostPadInfo
                {
                    distance = ShiftToStart(cum[pad.index], loopLength),
                    lateral = pad.lateral,
                    length = 10f,
                    width = 7f
                });
            }

            main.racingLine = ComputeRacingLine(main, layout.Gaps);

            // Shortcut branches (CutStart/CutEnd pairs)
            int cutCount = Mathf.Min(dense.cutStarts.Count, dense.cutEnds.Count);
            for (int c = 0; c < cutCount; c++)
            {
                float from = ShiftToStart(cum[dense.cutStarts[c]], loopLength);
                float to = ShiftToStart(cum[dense.cutEnds[c]], loopLength);
                TrackPath branch = BuildBranch(main, from, to, layout.Branches.Count + 1, layout);
                if (branch != null) layout.Branches.Add(branch);
            }

            ComputeBoundsAndHeights(layout);
            ValidateClearances(layout);

            layout.Report.Insert(0,
                $"{design.Name}: loop {main.length:0} m, closure {layout.ClosureLength:0} m, " +
                $"heights {layout.MinY:0.0}..{layout.MaxY:0.0}, {layout.Branches.Count} shortcut(s), " +
                $"{layout.Gaps.Count} gap(s), {layout.BoostPads.Count} boost pad(s)\n");
            return layout;
        }

        // =====================================================================
        // 1-2. Turtle walk + Dubins closure
        // =====================================================================

        private static DenseLine DriveRecipe(TrackRecipe recipe, TrackLayout layout)
        {
            // Dry run with the flex straights at their minimum length, then solve the extra
            // lengths (and height change) that bring the loop exactly back to the start.
            var flexHeadings = new List<float>();
            Turtle dry = Walk(recipe, new DenseLine(), null, null, flexHeadings);
            float[] extra = new float[flexHeadings.Count];
            float[] rise = new float[flexHeadings.Count];

            if (flexHeadings.Count == 2)
            {
                Vector2 d1 = Dir(flexHeadings[0]);
                Vector2 d2 = Dir(flexHeadings[1]);
                float det = d1.x * d2.y - d1.y * d2.x;
                if (Mathf.Abs(det) < 0.25f)
                {
                    layout.Warn("Flex straights point in nearly the same direction - cannot solve the loop.");
                }
                else
                {
                    Vector2 need = -dry.pos;
                    extra[0] = (need.x * d2.y - need.y * d2.x) / det;
                    extra[1] = (d1.x * need.y - d1.y * need.x) / det;
                    for (int i = 0; i < 2; i++)
                    {
                        if (extra[i] < 0f) layout.Warn($"Flex straight {i + 1} would need {extra[i]:0} m (negative) - adjust the layout.");
                        extra[i] = Mathf.Max(0f, extra[i]);
                    }
                    float total = Mathf.Max(1f, extra[0] + extra[1] + 20f);
                    rise[0] = -dry.height * (extra[0] + 10f) / total;
                    rise[1] = -dry.height * (extra[1] + 10f) / total;
                    layout.Report.AppendLine($"  flex straights: +{extra[0]:0} m, +{extra[1]:0} m");
                }
            }
            else if (flexHeadings.Count != 0)
            {
                layout.Warn("Use exactly two Flex() straights (or none).");
            }

            var dense = new DenseLine();
            dense.points.Add(Vector3.zero);
            Turtle turtle = Walk(recipe, dense, extra, rise, null);
            CloseLoop(dense, turtle, layout);
            return dense;
        }

        /// <summary>Drives the recipe pieces, emitting dense points and feature markers.</summary>
        private static Turtle Walk(TrackRecipe recipe, DenseLine dense, float[] flexExtra, float[] flexRise, List<float> flexHeadings)
        {
            var turtle = new Turtle { pos = Vector2.zero, heading = 0f, height = 0f };
            if (dense.points.Count == 0) dense.points.Add(Vector3.zero);
            int flexIndex = 0;

            foreach (TrackPiece piece in recipe.Pieces)
            {
                switch (piece.kind)
                {
                    case PieceKind.Straight:
                        EmitStraight(dense, ref turtle, piece.length, piece.rise);
                        break;
                    case PieceKind.FlexStraight:
                        flexHeadings?.Add(turtle.heading);
                        float extraLength = flexExtra != null && flexIndex < flexExtra.Length ? flexExtra[flexIndex] : 0f;
                        float extraRise = flexRise != null && flexIndex < flexRise.Length ? flexRise[flexIndex] : 0f;
                        EmitStraight(dense, ref turtle, piece.length + extraLength, extraRise);
                        flexIndex++;
                        break;
                    case PieceKind.Turn:
                        EmitTurn(dense, ref turtle, piece.angle, piece.radius, piece.rise);
                        break;
                    case PieceKind.Gap:
                        int gapStart = dense.points.Count - 1;
                        EmitStraight(dense, ref turtle, piece.length, piece.rise);
                        dense.gaps.Add((gapStart, dense.points.Count - 1, piece.extra));
                        break;
                    case PieceKind.CutStart:
                        dense.cutStarts.Add(dense.points.Count - 1);
                        break;
                    case PieceKind.CutEnd:
                        dense.cutEnds.Add(dense.points.Count - 1);
                        break;
                    case PieceKind.BoostPad:
                        dense.pads.Add((dense.points.Count - 1, piece.extra));
                        break;
                }
            }
            return turtle;
        }

        /// <summary>Closes any remaining gap with the shortest arc-straight-arc curve back to the start pose.</summary>
        private static void CloseLoop(DenseLine dense, Turtle turtle, TrackLayout layout)
        {
            int closureStart = dense.points.Count - 1;
            bool alreadyClosed = turtle.pos.magnitude < 2f && Mathf.Abs(Mathf.DeltaAngle(turtle.heading, 0f)) < 5f;
            if (!alreadyClosed)
            {
                List<TrackPiece> closure = DubinsClosure(turtle.pos, turtle.heading, Vector2.zero, 0f, ClosureRadius, -turtle.height);
                foreach (TrackPiece piece in closure)
                {
                    if (piece.kind == PieceKind.Turn) EmitTurn(dense, ref turtle, piece.angle, piece.radius, piece.rise);
                    else EmitStraight(dense, ref turtle, piece.length, piece.rise);
                }
            }

            float closureLen = 0f;
            for (int i = closureStart + 1; i < dense.points.Count; i++)
            {
                closureLen += Vector3.Distance(dense.points[i - 1], dense.points[i]);
            }
            layout.ClosureLength = closureLen;

            // Drop the duplicate end point (it sits on the start point)
            Vector3 last = dense.points[dense.points.Count - 1];
            if (Vector2.Distance(new Vector2(last.x, last.z), Vector2.zero) < 1f)
            {
                dense.points.RemoveAt(dense.points.Count - 1);
            }
            else
            {
                layout.Warn($"Loop did not close cleanly (end is {last} from start).");
            }
        }

        private static Vector2 Dir(float headingDeg)
        {
            float h = headingDeg * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(h), Mathf.Cos(h));
        }

        private static Vector2 RightNormal(float headingDeg)
        {
            float h = headingDeg * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(h), -Mathf.Sin(h));
        }

        private static void EmitStraight(DenseLine dense, ref Turtle turtle, float length, float rise)
        {
            if (length <= 0.01f) return;
            int n = Mathf.Max(1, Mathf.CeilToInt(length / DenseStep));
            Vector2 start = turtle.pos;
            Vector2 dir = Dir(turtle.heading);
            float h0 = turtle.height;
            for (int k = 1; k <= n; k++)
            {
                float f = k / (float)n;
                Vector2 p = start + dir * (length * f);
                dense.points.Add(new Vector3(p.x, h0 + rise * f, p.y));
            }
            turtle.pos = start + dir * length;
            turtle.height = h0 + rise;
        }

        private static void EmitTurn(DenseLine dense, ref Turtle turtle, float angle, float radius, float rise)
        {
            if (Mathf.Abs(angle) < 0.01f || radius <= 0.1f) return;
            float s = Mathf.Sign(angle);
            float arcLength = Mathf.Abs(angle) * Mathf.Deg2Rad * radius;
            int n = Mathf.Max(2, Mathf.CeilToInt(arcLength / DenseStep));
            Vector2 center = turtle.pos + RightNormal(turtle.heading) * (s * radius);
            float h0 = turtle.height;
            float heading0 = turtle.heading;
            for (int k = 1; k <= n; k++)
            {
                float f = k / (float)n;
                float hd = heading0 + angle * f;
                Vector2 p = center - RightNormal(hd) * (s * radius);
                dense.points.Add(new Vector3(p.x, h0 + rise * f, p.y));
            }
            turtle.heading = heading0 + angle;
            turtle.pos = center - RightNormal(turtle.heading) * (s * radius);
            turtle.height = h0 + rise;
        }

        /// <summary>
        /// Shortest Dubins CSC path (LSL, RSR, LSR, RSL) between two poses, returned as turtle pieces.
        /// Works in math angles (counter-clockwise from +X) where a left turn increases the angle.
        /// </summary>
        private static List<TrackPiece> DubinsClosure(Vector2 p0, float heading0, Vector2 p1, float heading1, float r, float totalRise)
        {
            float a0 = (90f - heading0) * Mathf.Deg2Rad;
            float a1 = (90f - heading1) * Mathf.Deg2Rad;
            float bestLength = float.MaxValue;
            float bestArc0 = 0f, bestStraight = 0f, bestArc1 = 0f;
            bool bestStartLeft = true, bestEndLeft = true;

            for (int combo = 0; combo < 4; combo++)
            {
                bool startLeft = (combo & 1) == 0;
                bool endLeft = (combo & 2) == 0;

                Vector2 c0 = p0 + r * (startLeft ? MathLeft(a0) : -MathLeft(a0));
                Vector2 c1 = p1 + r * (endLeft ? MathLeft(a1) : -MathLeft(a1));
                Vector2 d = c1 - c0;
                float dist = d.magnitude;
                float beta = Mathf.Atan2(d.y, d.x);

                float phi;
                if (startLeft == endLeft)
                {
                    phi = beta;
                }
                else
                {
                    if (dist < 2f * r) continue;
                    float off = Mathf.Asin(2f * r / dist);
                    phi = startLeft ? beta + off : beta - off;
                }

                Vector2 t0 = c0 + r * (startLeft ? -MathLeft(phi) : MathLeft(phi));
                Vector2 t1 = c1 + r * (endLeft ? -MathLeft(phi) : MathLeft(phi));
                float straight = Vector2.Dot(t1 - t0, new Vector2(Mathf.Cos(phi), Mathf.Sin(phi)));
                if (straight < -0.01f) continue;

                float arc0 = startLeft ? Mathf.Repeat(phi - a0, Mathf.PI * 2f) : Mathf.Repeat(a0 - phi, Mathf.PI * 2f);
                float arc1 = endLeft ? Mathf.Repeat(a1 - phi, Mathf.PI * 2f) : Mathf.Repeat(phi - a1, Mathf.PI * 2f);
                float total = r * (arc0 + arc1) + Mathf.Max(0f, straight);

                if (total < bestLength)
                {
                    bestLength = total;
                    bestArc0 = arc0;
                    bestArc1 = arc1;
                    bestStraight = Mathf.Max(0f, straight);
                    bestStartLeft = startLeft;
                    bestEndLeft = endLeft;
                }
            }

            var pieces = new List<TrackPiece>();
            float len0 = bestArc0 * r;
            float len1 = bestArc1 * r;
            float sum = Mathf.Max(0.01f, len0 + bestStraight + len1);

            if (bestArc0 * Mathf.Rad2Deg > 0.2f)
            {
                pieces.Add(new TrackPiece { kind = PieceKind.Turn, angle = (bestStartLeft ? -1f : 1f) * bestArc0 * Mathf.Rad2Deg, radius = r, rise = totalRise * len0 / sum });
            }
            if (bestStraight > 0.05f)
            {
                pieces.Add(new TrackPiece { kind = PieceKind.Straight, length = bestStraight, rise = totalRise * bestStraight / sum });
            }
            if (bestArc1 * Mathf.Rad2Deg > 0.2f)
            {
                pieces.Add(new TrackPiece { kind = PieceKind.Turn, angle = (bestEndLeft ? -1f : 1f) * bestArc1 * Mathf.Rad2Deg, radius = r, rise = totalRise * len1 / sum });
            }
            return pieces;
        }

        /// <summary>Left normal of a math-angle direction (counter-clockwise 90 degrees).</summary>
        private static Vector2 MathLeft(float angle) => new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle));

        // =====================================================================
        // 3. Smoothing + resampling
        // =====================================================================

        private static void SmoothHeights(List<Vector3> pts, bool closed)
        {
            int n = pts.Count;
            int half = Mathf.Max(1, Mathf.RoundToInt(HeightSmoothMeters / DenseStep));
            float[] h = new float[n];
            for (int i = 0; i < n; i++) h[i] = pts[i].y;

            for (int pass = 0; pass < 2; pass++)
            {
                float[] result = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float sum = 0f;
                    int count = 0;
                    for (int k = -half; k <= half; k++)
                    {
                        int j = i + k;
                        if (closed) j = ((j % n) + n) % n;
                        else if (j < 0 || j >= n) continue;
                        sum += h[j];
                        count++;
                    }
                    result[i] = sum / count;
                }
                h = result;
            }

            for (int i = 0; i < n; i++) pts[i] = new Vector3(pts[i].x, h[i], pts[i].z);
        }

        /// <summary>Cumulative distances. For closed lines the last entry is the full loop length.</summary>
        private static float[] Cumulative(List<Vector3> pts, bool closed)
        {
            int n = pts.Count;
            float[] cum = new float[closed ? n + 1 : n];
            for (int i = 1; i < n; i++) cum[i] = cum[i - 1] + Vector3.Distance(pts[i - 1], pts[i]);
            if (closed) cum[n] = cum[n - 1] + Vector3.Distance(pts[n - 1], pts[0]);
            return cum;
        }

        private static float ShiftToStart(float distance, float loopLength) => Mathf.Repeat(distance - StartLineDistance, loopLength);

        private static TrackPath ResampleMain(DenseLine dense, float[] cum, float loopLength, float halfWidth)
        {
            int count = Mathf.Max(8, Mathf.RoundToInt(loopLength / SampleSpacing));
            float spacing = loopLength / count;
            var points = new Vector3[count];
            int cursor = 0;
            int n = dense.points.Count;

            for (int k = 0; k < count; k++)
            {
                float d = Mathf.Repeat(StartLineDistance + k * spacing, loopLength);
                if (k == 0 || d < cum[cursor]) cursor = 0;
                while (cursor < n && cum[cursor + 1] < d) cursor++;
                float seg = cum[cursor + 1] - cum[cursor];
                float t = seg > 0.0001f ? (d - cum[cursor]) / seg : 0f;
                points[k] = Vector3.Lerp(dense.points[cursor], dense.points[(cursor + 1) % n], t);
            }

            return MakePath(points, closed: true, halfWidth);
        }

        private static TrackPath MakePath(Vector3[] points, bool closed, float halfWidth)
        {
            int n = points.Length;
            var path = new TrackPath
            {
                closed = closed,
                halfWidth = halfWidth,
                curbWidth = CurbWidth,
                curbHeight = 0.14f,
                points = points,
                forwards = new Vector3[n],
                rights = new Vector3[n],
                distances = new float[n],
                solid = new bool[n],
                racingLine = new float[n]
            };

            for (int i = 0; i < n; i++)
            {
                path.solid[i] = true;
                if (i > 0) path.distances[i] = path.distances[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            }
            path.length = path.distances[n - 1] + (closed ? Vector3.Distance(points[n - 1], points[0]) : 0f);
            RecomputeFrames(path);
            return path;
        }

        private static void RecomputeFrames(TrackPath path)
        {
            int n = path.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 prev = path.closed ? path.points[path.Wrap(i - 1)] : path.points[Mathf.Max(0, i - 1)];
                Vector3 next = path.closed ? path.points[path.Wrap(i + 1)] : path.points[Mathf.Min(n - 1, i + 1)];
                Vector3 fwd = (next - prev).normalized;
                if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
                path.forwards[i] = fwd;
                Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
                path.rights[i] = right.sqrMagnitude > 0.0001f ? right.normalized : Vector3.right;
            }
        }

        // =====================================================================
        // Jumps
        // =====================================================================

        private static void ApplyGap(TrackPath path, int pathId, float start, float end, float kick, TrackLayout layout)
        {
            for (int i = 0; i < path.Count; i++)
            {
                float d = path.distances[i];
                float before = path.closed ? path.DeltaDistance(start, d) : d - start; // negative = before the lip
                if (before > 0.01f && (path.closed ? path.DeltaDistance(end, d) : d - end) < -0.01f)
                {
                    path.solid[i] = false;
                }
                else if (before <= 0f && before > -KickLength)
                {
                    float f = (before + KickLength) / KickLength;
                    path.points[i].y += kick * f * f;
                }
            }

            RecomputeFrames(path);
            layout.Gaps.Add(new GapInfo { path = pathId, start = start, end = end });
        }

        private static float FlightDistance(float speed, float launchAngleDeg, float dropHeight)
        {
            float vy = speed * Mathf.Sin(launchAngleDeg * Mathf.Deg2Rad);
            float vx = speed * Mathf.Cos(launchAngleDeg * Mathf.Deg2Rad);
            float t = (vy + Mathf.Sqrt(vy * vy + 2f * 9.81f * Mathf.Max(0f, dropHeight))) / 9.81f;
            return vx * t;
        }

        private static float KickAngle(float kick) => Mathf.Atan2(2f * kick, KickLength) * Mathf.Rad2Deg;

        private static void CheckLandingStraight(TrackPath main, float start, float end, float kick, TrackLayout layout)
        {
            int lip = main.IndexAtDistance(start);
            int land = main.IndexAtDistance(end);
            float drop = main.points[lip].y - main.points[land].y;
            float flight = FlightDistance(NominalJumpSpeed, KickAngle(kick), drop);
            int touchdown = main.IndexAtDistance(start + flight + 15f);

            Vector3 a = main.forwards[lip]; a.y = 0f;
            Vector3 b = main.forwards[touchdown]; b.y = 0f;
            float bend = Vector3.Angle(a, b);
            layout.Report.AppendLine($"  jump @{start:0} m: gap {end - start:0} m, flight ~{flight:0} m, landing bend {bend:0} deg");
            if (bend > 22f) layout.Warn($"Jump at {start:0} m lands in a {bend:0} degree bend - add straight after it.");

            for (float d = start; d <= start + flight; d += 4f)
            {
                layout.JumpFlightPoints.Add(main.PointAtDistance(d) + Vector3.up * 3f);
            }
        }

        // =====================================================================
        // Shortcut branches
        // =====================================================================

        private static TrackPath BuildBranch(TrackPath main, float joinStart, float joinEnd, int pathId, TrackLayout layout)
        {
            const float kick = 1.6f;
            int ia = main.IndexAtDistance(joinStart);
            int ib = main.IndexAtDistance(joinEnd);

            Vector3 pA = main.points[ia];
            Vector3 fA = Flat(main.forwards[ia]);
            Vector3 rA = main.rights[ia];
            Vector3 fB = Flat(main.forwards[ib]);

            // Branch peels off on the side opposite to where the main road turns.
            Vector3 fAhead = Flat(main.forwards[main.IndexAtDistance(joinStart + 30f)]);
            float turn = Vector3.SignedAngle(fA, fAhead, Vector3.up);
            float side = Mathf.Abs(turn) > 4f ? -Mathf.Sign(turn) : Mathf.Sign(Vector3.Dot(main.points[ib] - pA, rA) + 0.001f);

            float sideOffset = main.DrivableHalfWidth + BranchHalfWidth + CurbWidth;
            Vector3 start = pA + rA * (side * sideOffset);

            // Land on the branch's own side of the road so the branch never swings back across the main corner.
            Vector3 pB = main.points[ib] + main.rights[ib] * (side * main.halfWidth * 0.3f);

            float deckY = pA.y;
            float dropHeight = deckY + kick - pB.y;
            float flight = FlightDistance(NominalJumpSpeed, KickAngle(kick), dropHeight);
            float gapLength = Mathf.Max(14f, flight - 8f); // nominal touchdown ~8 m past the landing point

            Vector3 lip = pB - fB * gapLength;
            lip.y = deckY;
            Vector3 approach = lip - fB * RunUpLength;

            layout.Report.AppendLine($"  shortcut {pathId}: {joinStart:0} m -> {joinEnd:0} m (saves {main.DeltaDistance(joinStart, joinEnd):0} m of road), drop {dropHeight:0.0} m, gap {gapLength:0} m");
            if (dropHeight < 5f) layout.Warn($"Shortcut {pathId} drop is only {dropHeight:0.0} m - landing road should be lower.");
            if (Vector3.Dot(new Vector3(approach.x - start.x, 0f, approach.z - start.z), fA) < 15f) layout.Warn($"Shortcut {pathId} approach is behind its start - move CutEnd further along.");

            // Short straight run-out alongside the main road (so the branch only bends once the main road
            // has turned away), then a Bezier onto the landing line, then a straight run-up to the lip.
            var pts = new List<Vector3>();
            float available = Vector3.Dot(new Vector3(approach.x - start.x, 0f, approach.z - start.z), fA);
            Vector3 runOutEnd = start + fA * Mathf.Clamp(available - 60f, 8f, 24f); // keep the S-bend gentle (>= 60 m)
            AddLine(pts, start, runOutEnd, deckY);

            float handle = HorizontalDistance(runOutEnd, approach) * 0.45f;
            Vector3 c1 = runOutEnd + fA * handle;
            Vector3 c2 = approach - fB * handle;
            int bezierSteps = Mathf.Max(8, Mathf.CeilToInt(HorizontalDistance(runOutEnd, approach) / DenseStep));
            for (int k = 1; k <= bezierSteps; k++)
            {
                Vector3 p = Bezier(runOutEnd, c1, c2, approach, k / (float)bezierSteps);
                p.y = deckY;
                pts.Add(p);
            }
            int straightSteps = Mathf.CeilToInt(RunUpLength / DenseStep);
            for (int k = 1; k <= straightSteps; k++)
            {
                Vector3 p = Vector3.Lerp(approach, lip, k / (float)straightSteps);
                p.y = deckY;
                pts.Add(p);
            }

            // Resample at the standard spacing
            float[] cum = Cumulative(pts, closed: false);
            float total = cum[cum.Length - 1];
            int count = Mathf.Max(4, Mathf.RoundToInt(total / SampleSpacing) + 1);
            var resampled = new Vector3[count];
            int cursor = 0;
            for (int k = 0; k < count; k++)
            {
                float d = total * k / (count - 1);
                while (cursor < pts.Count - 2 && cum[cursor + 1] < d) cursor++;
                float seg = cum[cursor + 1] - cum[cursor];
                float t = seg > 0.0001f ? Mathf.Clamp01((d - cum[cursor]) / seg) : 0f;
                resampled[k] = Vector3.Lerp(pts[cursor], pts[cursor + 1], t);
            }

            TrackPath branch = MakePath(resampled, closed: false, BranchHalfWidth);
            branch.joinStartDistance = joinStart;
            branch.joinEndDistance = joinEnd;

            // Kicker at the end of the branch
            for (int i = 0; i < branch.Count; i++)
            {
                float before = branch.distances[i] - branch.length;
                if (before > -KickLength)
                {
                    float f = (before + KickLength) / KickLength;
                    branch.points[i].y += kick * f * f;
                }
            }
            RecomputeFrames(branch);
            layout.Gaps.Add(new GapInfo { path = pathId, start = branch.length, end = branch.length + gapLength });

            Vector3 lipTop = branch.points[branch.Count - 1];
            for (float d = 0f; d <= flight; d += 4f)
            {
                float f = d / Mathf.Max(1f, flight);
                layout.JumpFlightPoints.Add(Vector3.Lerp(lipTop, pB + fB * 18f, f) + Vector3.up * 3f);
            }

            return branch;
        }

        private static void AddLine(List<Vector3> pts, Vector3 from, Vector3 to, float y)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(HorizontalDistance(from, to) / DenseStep));
            for (int k = pts.Count == 0 ? 0 : 1; k <= steps; k++)
            {
                Vector3 p = Vector3.Lerp(from, to, k / (float)steps);
                p.y = y;
                pts.Add(p);
            }
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private static Vector3 Bezier(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float u = 1f - t;
            return u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
        }

        // =====================================================================
        // AI racing line
        // =====================================================================

        /// <summary>
        /// Elastic-band smoothing of the centerline inside the road edges: the line drifts toward
        /// the inside of corners (outside-apex-outside), and stays centered over jump ramps.
        /// </summary>
        private static float[] ComputeRacingLine(TrackPath path, List<GapInfo> gaps)
        {
            int n = path.Count;
            float[] offset = new float[n];
            float[] limit = new float[n];
            float roadLimit = Mathf.Max(1f, path.halfWidth - 4.5f); // room for drift slide past the apex

            for (int i = 0; i < n; i++)
            {
                limit[i] = roadLimit;
                foreach (GapInfo gap in gaps)
                {
                    if (gap.path != 0) continue;
                    // Centered over the ramp and landing, easing back to the full road width over 30 m.
                    float rel = path.DeltaDistance(gap.start, path.distances[i]);
                    float span = gap.end - gap.start;
                    float outside = rel < -30f ? -30f - rel : rel > span + 15f ? rel - span - 15f : 0f;
                    limit[i] = Mathf.Min(limit[i], Mathf.Lerp(1.5f, roadLimit, outside / 30f));
                }
            }

            const int reach = 4;
            for (int iter = 0; iter < 500; iter++)
            {
                for (int i = 0; i < n; i++)
                {
                    int a = path.Wrap(i - reach);
                    int b = path.Wrap(i + reach);
                    Vector3 pa = path.points[a] + path.rights[a] * offset[a];
                    Vector3 pb = path.points[b] + path.rights[b] * offset[b];
                    float target = Vector3.Dot((pa + pb) * 0.5f - path.points[i], path.rights[i]);
                    offset[i] = Mathf.Clamp(Mathf.Lerp(offset[i], target, 0.6f), -limit[i], limit[i]);
                }
            }
            return offset;
        }

        // =====================================================================
        // Validation
        // =====================================================================

        private static void ComputeBoundsAndHeights(TrackLayout layout)
        {
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            layout.MinY = float.MaxValue;
            layout.MaxY = float.MinValue;

            for (int p = 0; p <= layout.Branches.Count; p++)
            {
                TrackPath path = layout.GetPath(p);
                foreach (Vector3 pt in path.points)
                {
                    minX = Mathf.Min(minX, pt.x); maxX = Mathf.Max(maxX, pt.x);
                    minZ = Mathf.Min(minZ, pt.z); maxZ = Mathf.Max(maxZ, pt.z);
                    layout.MinY = Mathf.Min(layout.MinY, pt.y);
                    layout.MaxY = Mathf.Max(layout.MaxY, pt.y);
                }
            }

            float size = Mathf.Max(maxX - minX, maxZ - minZ) * 1.12f + 40f;
            Vector2 center = new Vector2((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f);
            layout.Bounds = new Rect(center.x - size * 0.5f, center.y - size * 0.5f, size, size);
        }

        /// <summary>Flags places where two road decks overlap without enough height between them.</summary>
        private static void ValidateClearances(TrackLayout layout)
        {
            int conflicts = 0;
            float lastReported = float.MinValue;

            for (int pa = 0; pa <= layout.Branches.Count; pa++)
            {
                for (int pb = pa; pb <= layout.Branches.Count; pb++)
                {
                    TrackPath a = layout.GetPath(pa);
                    TrackPath b = layout.GetPath(pb);
                    for (int i = 0; i < a.Count; i += 2)
                    {
                        if (!a.solid[i]) continue;
                        for (int j = pa == pb ? i + 2 : 0; j < b.Count; j += 2)
                        {
                            if (!b.solid[j]) continue;
                            if (pa == pb && Mathf.Abs(a.DeltaDistance(a.distances[i], b.distances[j])) < 50f) continue;
                            if (pa == 0 && pb > 0 && IsNearJoin(layout.Main, a.distances[i], b, b.distances[j])) continue;

                            Vector3 d = a.points[i] - b.points[j];
                            float xz = new Vector2(d.x, d.z).magnitude;
                            float overlap = a.DrivableHalfWidth + b.DrivableHalfWidth - 0.5f;
                            if (xz < overlap && Mathf.Abs(d.y) < MinDeckClearance)
                            {
                                conflicts++;
                                if (pa == 0 && Mathf.Abs(a.distances[i] - lastReported) < 30f) continue;
                                lastReported = a.distances[i];
                                if (conflicts <= 12)
                                {
                                    layout.Warn($"Decks overlap: path {pa} @{a.distances[i]:0} m and path {pb} @{b.distances[j]:0} m (height gap {Mathf.Abs(d.y):0.0} m).");
                                }
                            }
                        }
                    }
                }
            }

            if (conflicts == 0) layout.Report.AppendLine("  clearance OK");
        }

        private static bool IsNearJoin(TrackPath main, float mainDistance, TrackPath branch, float branchDistance)
        {
            // Only the true junction (where the branch touches the main road's edge) is exempt.
            bool nearSplit = branchDistance < 14f && Mathf.Abs(main.DeltaDistance(branch.joinStartDistance, mainDistance)) < 18f;
            bool nearLanding = branchDistance > branch.length - 40f && Mathf.Abs(main.DeltaDistance(branch.joinEndDistance, mainDistance)) < 60f;
            return nearSplit || nearLanding;
        }
    }
}
