using UnityEngine;

namespace Drifty
{
    /// <summary>
    /// Baked race track: the closed main loop, shortcut branches, jump gaps and boost pads.
    /// Answers "where on the track is this position?" for cars, bots, respawns and the minimap.
    /// Searches stay local to the caller's last known position (TrackHint), which keeps them cheap
    /// and stops a car from snapping onto a different deck that passes above or below it.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public class RaceTrack : MonoBehaviour
    {
        private const int SearchBehind = 12;
        private const int SearchAhead = 30;
        private const float RespawnClearanceBeforeGap = 45f;

        public static RaceTrack Instance { get; private set; }

        [SerializeField] private TrackPath main = new TrackPath();
        [SerializeField] private TrackPath[] branches = new TrackPath[0];
        [SerializeField] private BoostPadInfo[] boostPads = new BoostPadInfo[0];
        [SerializeField] private GapInfo[] gaps = new GapInfo[0];

        [Header("Minimap")]
        [SerializeField] private Texture2D mapTexture;
        [SerializeField] private Rect mapBounds = new Rect(-200f, -200f, 400f, 400f);

        private int[] _branchStartIndex = new int[0];
        private int[] _branchEndIndex = new int[0];

        private struct Candidate
        {
            public int path;
            public int index;
            public float t;
            public float overshoot;
            public float score;
        }

        public TrackPath Main => main;
        public int BranchCount => branches.Length;
        public float LapLength => main.length;
        public BoostPadInfo[] BoostPads => boostPads;
        public Texture2D MapTexture => mapTexture;
        public Rect MapBounds => mapBounds;

        public TrackPath GetPath(int pathId) => pathId <= 0 ? main : branches[pathId - 1];
        public TrackPath GetBranch(int branchIndex) => branches[branchIndex];
        public int BranchStartIndex(int branchIndex) => _branchStartIndex[branchIndex];

        private void Awake()
        {
            Instance = this;
            CacheBranchJoins();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Called by the level baker to store the generated track data.</summary>
        public void Bake(TrackPath mainPath, TrackPath[] branchPaths, BoostPadInfo[] pads, GapInfo[] gapList, Texture2D map, Rect bounds)
        {
            main = mainPath;
            branches = branchPaths ?? new TrackPath[0];
            boostPads = pads ?? new BoostPadInfo[0];
            gaps = gapList ?? new GapInfo[0];
            mapTexture = map;
            mapBounds = bounds;
            CacheBranchJoins();
        }

        private void CacheBranchJoins()
        {
            _branchStartIndex = new int[branches.Length];
            _branchEndIndex = new int[branches.Length];
            if (main == null || main.Count == 0) return;

            for (int b = 0; b < branches.Length; b++)
            {
                _branchStartIndex[b] = main.IndexAtDistance(branches[b].joinStartDistance);
                _branchEndIndex[b] = main.IndexAtDistance(branches[b].joinEndDistance);
            }
        }

        // =====================================================================
        // Locating
        // =====================================================================

        /// <summary>
        /// Finds the road nearest to a world position. Updates the hint so the next search stays local.
        /// Pass TrackHint.Unknown for a full search (spawn, teleport).
        /// </summary>
        public bool Locate(Vector3 position, ref TrackHint hint, out TrackSample sample)
        {
            Candidate best = new Candidate { score = float.MaxValue, index = -1 };

            if (hint.index < 0 || hint.path > branches.Length)
            {
                SearchPath(0, 0, main.SegmentCount - 1, position, ref best);
                for (int b = 0; b < branches.Length; b++)
                {
                    SearchPath(b + 1, 0, branches[b].SegmentCount - 1, position, ref best);
                }
            }
            else if (hint.path == 0)
            {
                SearchPath(0, hint.index - SearchBehind, hint.index + SearchAhead, position, ref best);

                // Shortcut entrances just ahead of us
                for (int b = 0; b < branches.Length; b++)
                {
                    int ahead = WrappedIndexDelta(hint.index, _branchStartIndex[b]);
                    if (ahead >= -8 && ahead <= SearchAhead)
                    {
                        SearchPath(b + 1, 0, 18, position, ref best);
                    }
                }
            }
            else
            {
                int b = hint.path - 1;
                TrackPath branch = branches[b];
                SearchPath(hint.path, hint.index - SearchBehind, hint.index + SearchAhead, position, ref best);

                // Drifted back onto the main road right at the split
                if (hint.index < 20)
                {
                    SearchPath(0, _branchStartIndex[b] - 6, _branchStartIndex[b] + 24, position, ref best);
                }

                // Flying off the shortcut ramp toward the landing zone
                if (hint.index >= branch.Count - 30)
                {
                    SearchPath(0, _branchEndIndex[b] - 12, _branchEndIndex[b] + 50, position, ref best);
                }
            }

            if (best.index < 0)
            {
                sample = default;
                return false;
            }

            sample = BuildSample(best, position);
            hint.path = best.path;
            hint.index = best.index;
            return true;
        }

        /// <summary>Surface query that does not move the caller's hint (wheels, skid marks).</summary>
        public bool Probe(Vector3 position, TrackHint hint, out TrackSample sample)
        {
            return Locate(position, ref hint, out sample);
        }

        private void SearchPath(int pathId, int from, int to, Vector3 pos, ref Candidate best)
        {
            TrackPath path = GetPath(pathId);
            int segCount = path.SegmentCount;
            if (segCount <= 0) return;

            for (int raw = from; raw <= to; raw++)
            {
                int i;
                if (path.closed)
                {
                    i = path.Wrap(raw);
                }
                else
                {
                    if (raw < 0 || raw >= segCount) continue;
                    i = raw;
                }

                if (!path.IsSegmentSolid(i)) continue;

                Vector3 a = path.points[i];
                Vector3 b = path.points[path.Wrap(i + 1)];
                float abx = b.x - a.x;
                float abz = b.z - a.z;
                float abSqr = abx * abx + abz * abz;
                float t = abSqr > 0.0001f ? ((pos.x - a.x) * abx + (pos.z - a.z) * abz) / abSqr : 0f;
                float tc = Mathf.Clamp01(t);

                float px = a.x + abx * tc;
                float py = a.y + (b.y - a.y) * tc;
                float pz = a.z + abz * tc;
                float dx = pos.x - px;
                float dz = pos.z - pz;
                float dy = pos.y - py;

                // Decks above the car are heavily penalized so falling under a bridge picks the lower road.
                float verticalPenalty = dy < -2.2f ? dy * dy * 4.5f : dy * dy * 0.35f;
                float score = dx * dx + dz * dz + verticalPenalty;
                if (score >= best.score) continue;

                // Longitudinal overshoot past the end of a road piece (ramp lip, branch end)
                float overshoot = 0f;
                float segLen = Mathf.Sqrt(abSqr);
                if (t < 0f && !HasSolidSegment(path, i - 1)) overshoot = -t * segLen;
                else if (t > 1f && !HasSolidSegment(path, i + 1)) overshoot = (t - 1f) * segLen;

                best = new Candidate { path = pathId, index = i, t = tc, overshoot = overshoot, score = score };
            }
        }

        private static bool HasSolidSegment(TrackPath path, int index)
        {
            if (!path.closed && (index < 0 || index >= path.SegmentCount)) return false;
            return path.IsSegmentSolid(path.Wrap(index));
        }

        private TrackSample BuildSample(Candidate c, Vector3 pos)
        {
            TrackPath path = GetPath(c.path);
            int i = c.index;
            int j = path.Wrap(i + 1);

            Vector3 center = Vector3.Lerp(path.points[i], path.points[j], c.t);
            Vector3 right = Vector3.Lerp(path.rights[i], path.rights[j], c.t).normalized;
            Vector3 forward = Vector3.Lerp(path.forwards[i], path.forwards[j], c.t).normalized;

            float lateral = Vector3.Dot(pos - center, right);
            float absLat = Mathf.Abs(lateral);
            float curbT = path.curbWidth > 0.01f ? Mathf.Clamp01((absLat - path.halfWidth) / path.curbWidth) : 0f;
            float pathDistance = path.distances[i] + path.SegmentLength(i) * c.t;

            return new TrackSample
            {
                path = c.path,
                index = i,
                t = c.t,
                center = center,
                forward = forward,
                right = right,
                lateral = lateral,
                surfaceY = center.y + curbT * path.curbHeight,
                overDeck = absLat <= path.DrivableHalfWidth && c.overshoot <= 0.35f,
                onCurb = absLat > path.halfWidth && absLat <= path.DrivableHalfWidth,
                pathDistance = pathDistance,
                lapDistance = ToLapDistance(c.path, pathDistance),
                halfWidth = path.halfWidth,
                drivableHalfWidth = path.DrivableHalfWidth
            };
        }

        /// <summary>Maps a distance on any path to the equivalent main-loop distance (used for race progress).</summary>
        public float ToLapDistance(int pathId, float pathDistance)
        {
            if (pathId <= 0) return pathDistance;

            TrackPath branch = branches[pathId - 1];
            float span = main.DeltaDistance(branch.joinStartDistance, branch.joinEndDistance);
            if (span < 0f) span += main.length;
            float f = branch.length > 0.01f ? Mathf.Clamp01(pathDistance / branch.length) : 0f;
            return Mathf.Repeat(branch.joinStartDistance + span * f, main.length);
        }

        private int WrappedIndexDelta(int from, int to)
        {
            int n = main.Count;
            int d = to - from;
            if (d > n / 2) d -= n;
            else if (d < -n / 2) d += n;
            return d;
        }

        // =====================================================================
        // Respawn, AI and minimap helpers
        // =====================================================================

        /// <summary>Moves a main-loop distance back so a respawned car never lands on, or just before, a jump gap.</summary>
        public float SafeRespawnDistance(float lapDistance)
        {
            for (int pass = 0; pass < 3; pass++)
            {
                bool moved = false;
                foreach (GapInfo gap in gaps)
                {
                    if (gap.path != 0) continue;
                    float rel = main.DeltaDistance(gap.start, lapDistance);
                    if (rel > -RespawnClearanceBeforeGap && rel < gap.end - gap.start + 2f)
                    {
                        lapDistance = gap.start - RespawnClearanceBeforeGap;
                        moved = true;
                    }
                }
                if (!moved) break;
            }
            return Mathf.Repeat(lapDistance, main.length);
        }

        /// <summary>World pose on the main loop at a distance and sideways offset, facing along the road.</summary>
        public void GetPose(float lapDistance, float lateral, out Vector3 position, out Quaternion rotation)
        {
            int i = main.IndexAtDistance(lapDistance);
            position = main.PointAtDistance(lapDistance, lateral);
            Vector3 fwd = main.forwards[i];
            fwd.y = 0f;
            rotation = Quaternion.LookRotation(fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward, Vector3.up);
        }

        /// <summary>Distance from a path position to the next jump gap on that path (or float.MaxValue).</summary>
        public float DistanceToNextGap(int pathId, float pathDistance)
        {
            TrackPath path = GetPath(pathId);
            float best = float.MaxValue;
            foreach (GapInfo gap in gaps)
            {
                if (gap.path != pathId) continue;
                float ahead = path.closed ? Mathf.Repeat(gap.start - pathDistance, path.length) : gap.start - pathDistance;
                if (ahead >= 0f && ahead < best) best = ahead;
            }
            return best;
        }

        /// <summary>Normalized (0..1) minimap coordinate of a world position.</summary>
        public Vector2 WorldToMap(Vector3 world)
        {
            return new Vector2(
                Mathf.InverseLerp(mapBounds.xMin, mapBounds.xMax, world.x),
                Mathf.InverseLerp(mapBounds.yMin, mapBounds.yMax, world.z));
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            DrawPathGizmo(main, new Color(1f, 0.85f, 0.2f));
            foreach (TrackPath b in branches) DrawPathGizmo(b, new Color(0.3f, 1f, 0.6f));
        }

        private static void DrawPathGizmo(TrackPath path, Color color)
        {
            if (path == null || path.Count < 2) return;
            for (int i = 0; i < path.SegmentCount; i++)
            {
                int j = path.Wrap(i + 1);
                Gizmos.color = path.IsSegmentSolid(i) ? color : Color.red;
                Gizmos.DrawLine(path.points[i] + Vector3.up * 0.3f, path.points[j] + Vector3.up * 0.3f);
                if (path.racingLine != null && path.racingLine.Length == path.Count)
                {
                    Gizmos.color = Color.cyan;
                    Gizmos.DrawLine(path.points[i] + path.rights[i] * path.racingLine[i] + Vector3.up * 0.4f,
                                    path.points[j] + path.rights[j] * path.racingLine[j] + Vector3.up * 0.4f);
                }
            }
        }
#endif
    }
}
