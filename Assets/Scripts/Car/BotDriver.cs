using UnityEngine;

namespace Drifty
{
    /// <summary>
    /// AI driver. It steers the same CarController the player uses, so bots drift, charge boosts,
    /// fly off jumps and fall off edges by exactly the same rules. What makes it smart:
    /// - path tracking along a baked racing line: reads the bend ahead and turns in on time,
    /// - grips by default; drifts when a corner is too tight, or on purpose to charge a boost, and catches the slide,
    /// - takes shortcuts and boost pads more often the higher its skill,
    /// - overtakes on the side with room; aggressive bots move across to block the player,
    /// - looks ahead and backs off before running wide off an edge, avoids flick spin-outs,
    /// - makes occasional human mistakes (less with skill),
    /// - adapts pace to stay close to the player (catch-up / slow-down).
    /// </summary>
    [DefaultExecutionOrder(-30)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CarController))]
    public class BotDriver : MonoBehaviour
    {
        // The car enters a drift at 0.55 steer; below that it grips (95 deg/s yaw at full grip lock).
        private const float GripSteerLimit = 0.52f;
        private const float GripTurnRate = 95f;
        private const float DriftTurnRate = 135f;

        [Header("Personality")]
        [Range(0f, 1f)] [SerializeField] private float skill = 0.6f;
        [Range(0f, 1f)] [SerializeField] private float aggression = 0.4f;
        [SerializeField] private bool rubberBanding = true;

        [Header("Path Tracking")]
        [Tooltip("Seconds of travel used to look ahead for lane choices (traffic, pads, shortcuts).")]
        [SerializeField] private float planningTime = 1.2f;
        [Tooltip("How strongly heading and sideways errors are corrected (deg/s per deg).")]
        [SerializeField] private float headingGain = 2.6f;
        [Tooltip("How strongly the bot pulls back onto its line when it is off to the side.")]
        [SerializeField] private float crossTrackGain = 1.3f;
        [SerializeField] private float laneChangeSpeed = 6f;

        private CarController _car;
        private Racer _racer;
        private Rigidbody _rb;

        private float _steer;
        private float _laneBias;        // sideways offset from the racing line (overtaking, pads, shortcuts)
        private float _noiseSeed;
        private float _lastStrongSign;
        private float _lastStrongTime = -10f;
        private float _mistakeTimer;
        private float _mistakeSteer;
        private float _runningWide;
        private float _driftCommitTimer;
        private float _driftSign;

        private int _targetBranch = -1;
        private int[] _branchDecisionLap;
        private float[] _branchSide;

        public float Skill => skill;

        public void Configure(float botSkill, float botAggression, bool useRubberBanding)
        {
            skill = Mathf.Clamp01(botSkill);
            aggression = Mathf.Clamp01(botAggression);
            rubberBanding = useRubberBanding;
        }

        private void Awake()
        {
            _car = GetComponent<CarController>();
            _racer = GetComponent<Racer>();
            _rb = GetComponent<Rigidbody>();
            _noiseSeed = Random.value * 100f;
        }

        private void FixedUpdate()
        {
            RaceTrack track = RaceTrack.Instance;
            RaceManager race = RaceManager.Instance;
            if (track == null || !_racer.HasSample) return;
            if (_branchDecisionLap == null || _branchDecisionLap.Length != track.BranchCount) CacheBranches(track);

            if (race != null && !race.CarsCanDrive)
            {
                _car.SteerInput = 0f;
                return;
            }

            float dt = Time.fixedDeltaTime;
            TrackSample s = _racer.Sample;
            Vector3 pos = _rb.position;
            Vector3 vel = _rb.linearVelocity;
            vel.y = 0f;
            float speed = vel.magnitude;

            ChooseRoute(track, s);
            GetReference(track, race, s, speed, dt, out TrackPath path, out float refDistance, out float refBias);

            bool calm = NeedsCalmLaunch(track, s);
            float bendPerMeter = SharpestBend(path, refDistance, refBias);
            bool drift = !calm && WantsDrift(path, refDistance, bendPerMeter, s, dt);

            float steer = FollowLine(path, refDistance, refBias, pos, vel, speed);
            steer += EdgeCorrection(track, pos, vel);
            steer += Humanize(dt);
            if (drift && _runningWide <= 0f && Mathf.Abs(steer) > 0.3f)
            {
                // Commit to the drift: enough lock to break the rear loose (the boost charges while sliding).
                steer = Mathf.Sign(steer) * Mathf.Max(Mathf.Abs(steer), 0.6f);
            }
            steer = CatchSlide(steer);
            steer = LimitSteer(steer, calm, drift);

            _steer = Mathf.MoveTowards(_steer, steer, Mathf.Lerp(7f, 14f, skill) * dt);
            _car.SteerInput = _steer;

            if (Mathf.Abs(_steer) > 0.45f)
            {
                _lastStrongSign = Mathf.Sign(_steer);
                _lastStrongTime = Time.time;
            }

            float lift = 1f - _runningWide * 0.4f;
            float pace = (rubberBanding ? ComputeSpeedScale(race) : 1f) * lift;
            _car.SpeedScale = drift ? pace : Mathf.Min(pace, CornerSpeedScale(bendPerMeter));
        }

        // =====================================================================
        // Route & reference line
        // =====================================================================

        private void CacheBranches(RaceTrack track)
        {
            int count = track.BranchCount;
            _branchDecisionLap = new int[count];
            _branchSide = new float[count];
            for (int b = 0; b < count; b++)
            {
                TrackPath branch = track.GetBranch(b);
                int i = track.Main.IndexAtDistance(branch.joinStartDistance);
                _branchDecisionLap[b] = int.MinValue;
                _branchSide[b] = Mathf.Sign(Vector3.Dot(branch.points[0] - track.Main.points[i], track.Main.rights[i]));
            }
        }

        /// <summary>Decides once per lap, well before each split, whether to take that shortcut.</summary>
        private void ChooseRoute(RaceTrack track, TrackSample s)
        {
            if (s.IsBranch) return;
            TrackPath main = track.Main;

            if (_targetBranch >= 0)
            {
                float toSplit = main.DeltaDistance(s.pathDistance, track.GetBranch(_targetBranch).joinStartDistance);
                if (toSplit < -12f) _targetBranch = -1; // passed it
                return;
            }

            for (int b = 0; b < track.BranchCount; b++)
            {
                float toSplit = main.DeltaDistance(s.pathDistance, track.GetBranch(b).joinStartDistance);
                if (toSplit < 40f || toSplit > 160f || _branchDecisionLap[b] == _racer.LapIndex) continue;

                _branchDecisionLap[b] = _racer.LapIndex;
                float chance = Mathf.Lerp(0.05f, 0.9f, skill * skill);
                if (Random.value < chance)
                {
                    _targetBranch = b;
                    break;
                }
            }
        }

        /// <summary>
        /// Picks the line to follow: which path, a reference distance just ahead of the car, and a sideways
        /// bias from that path's racing line (overtaking, boost pads, lining up for a shortcut).
        /// </summary>
        private void GetReference(RaceTrack track, RaceManager race, TrackSample s, float speed, float dt,
                                  out TrackPath path, out float refDistance, out float bias)
        {
            float preview = Mathf.Max(3f, speed * 0.15f);
            TrackPath main = track.Main;

            if (s.IsBranch)
            {
                path = track.GetPath(s.path);
                refDistance = s.pathDistance + preview;
                _laneBias = Mathf.MoveTowards(_laneBias, 0f, laneChangeSpeed * dt);
                bias = 0f;
                return;
            }

            if (_targetBranch >= 0)
            {
                TrackPath branch = track.GetBranch(_targetBranch);
                float toSplit = main.DeltaDistance(s.pathDistance, branch.joinStartDistance);
                if (toSplit > 0f && toSplit < 30f && race != null && IsCrowded(race, s))
                {
                    _targetBranch = -1; // two cars on a narrow shortcut knock each other off: skip it this lap
                }
                else if (toSplit > -4f && toSplit < 12f)
                {
                    // Hand over to the branch line: steer across the curbs onto the shortcut.
                    path = branch;
                    refDistance = Mathf.Max(4f, preview + 6f - Mathf.Max(0f, toSplit));
                    bias = 0f;
                    return;
                }
            }

            path = main;
            refDistance = s.pathDistance + preview;
            float plan = Mathf.Max(18f, speed * planningTime);
            float desired = DesiredLateral(track, race, s, plan);
            float lineAhead = main.racingLine[main.IndexAtDistance(s.pathDistance + plan)];
            _laneBias = Mathf.MoveTowards(_laneBias, desired - lineAhead, laneChangeSpeed * dt);
            bias = _laneBias;
        }

        private bool IsCrowded(RaceManager race, TrackSample s)
        {
            TrackPath main = RaceTrack.Instance.Main;
            foreach (Racer other in race.Racers)
            {
                if (other == _racer || !other.HasSample || other.Car.IsGhost) continue;
                float ahead = main.DeltaDistance(s.lapDistance, other.LapDistance);
                if (ahead > -8f && ahead < 14f && Mathf.Abs(other.Sample.lateral - s.lateral) < 6f) return true;
            }
            return false;
        }

        private float DesiredLateral(RaceTrack track, RaceManager race, TrackSample s, float plan)
        {
            TrackPath main = track.Main;
            float limit = main.halfWidth - 2.5f;
            float desired = main.racingLine[main.IndexAtDistance(s.pathDistance + plan)];

            if (_targetBranch >= 0)
            {
                // Line up on the shortcut's side of the road before the split.
                float toSplit = main.DeltaDistance(s.pathDistance, track.GetBranch(_targetBranch).joinStartDistance);
                if (toSplit > 0f && toSplit < 110f) desired = _branchSide[_targetBranch] * (main.halfWidth - 2.5f);
            }
            else if (TryFindWantedBoostPad(track, s, out float padLateral))
            {
                desired = padLateral;
            }

            desired = AvoidTraffic(race, s, desired, limit);
            return Mathf.Clamp(desired, -limit, limit);
        }

        private bool TryFindWantedBoostPad(RaceTrack track, TrackSample s, out float lateral)
        {
            lateral = 0f;
            float best = float.MaxValue;
            BoostPadInfo[] pads = track.BoostPads;
            for (int p = 0; p < pads.Length; p++)
            {
                float ahead = track.Main.DeltaDistance(s.pathDistance, pads[p].distance);
                if (ahead < 6f || ahead > 60f || ahead >= best) continue;
                if (Hash01(p, _racer.LapIndex) > Mathf.Lerp(0.2f, 0.95f, skill)) continue;
                best = ahead;
                lateral = pads[p].lateral;
            }
            return best < float.MaxValue;
        }

        /// <summary>Overtake on the side with more room; aggressive bots cover the player's line.</summary>
        private float AvoidTraffic(RaceManager race, TrackSample s, float desired, float limit)
        {
            if (race == null || RaceTrack.Instance == null) return desired;
            TrackPath main = RaceTrack.Instance.Main;

            foreach (Racer other in race.Racers)
            {
                if (other == _racer || !other.HasSample || other.Sample.IsBranch) continue;
                if (other.Car == null || other.Car.IsGhost || other.Car.IsDoomed) continue;

                float ahead = main.DeltaDistance(s.lapDistance, other.LapDistance);
                float otherLat = other.Sample.lateral;

                if (Mathf.Abs(ahead) <= 5.5f && Mathf.Abs(otherLat - s.lateral) < 3.6f)
                {
                    // Side by side: hold a car's width away from the other car (never push further out than that).
                    desired = otherLat + Mathf.Sign(s.lateral - otherLat + 0.01f) * 3.8f;
                }
                else if (ahead > 5.5f && ahead < 24f && Mathf.Abs(otherLat - desired) < 4f)
                {
                    float passRight = otherLat + 4.6f;
                    float passLeft = otherLat - 4.6f;
                    bool rightFits = passRight < limit;
                    bool leftFits = passLeft > -limit;
                    if (rightFits && (!leftFits || Mathf.Abs(passRight - desired) < Mathf.Abs(passLeft - desired))) desired = passRight;
                    else if (leftFits) desired = passLeft;
                }
                else if (other.IsPlayer && aggression > 0.45f && ahead < -6.5f && ahead > -18f)
                {
                    desired = Mathf.Lerp(desired, otherLat, (aggression - 0.45f) * 1.4f);
                }
            }

            return Mathf.Clamp(desired, -limit, limit);
        }

        // =====================================================================
        // Steering
        // =====================================================================

        /// <summary>
        /// Path tracking: feed-forward the turn rate the line needs a little ahead (so the bot turns in on time),
        /// plus feedback on heading error and on the sideways distance from the line.
        /// </summary>
        private float FollowLine(TrackPath path, float distance, float bias, Vector3 pos, Vector3 vel, float speed)
        {
            Vector3 p0 = LinePoint(path, distance, bias);
            Vector3 p1 = LinePoint(path, distance + 4f, bias);
            Vector3 lineDir = Flat(p1 - p0);
            Vector3 lineRight = new Vector3(lineDir.z, 0f, -lineDir.x);

            // Turn rate the line needs right here (bend measured over 12 m centered on the reference point).
            Vector3 before = Flat(LinePoint(path, distance - 2f, bias) - LinePoint(path, distance - 6f, bias));
            Vector3 after = Flat(LinePoint(path, distance + 6f, bias) - LinePoint(path, distance + 2f, bias));
            float bendPerMeter = Vector3.SignedAngle(before, after, Vector3.up) / 8f;
            float feedForward = bendPerMeter * Mathf.Max(speed, 8f);

            Vector3 forward = Flat(transform.forward);
            Vector3 heading = speed > 4f ? Flat(Vector3.Slerp(forward, vel / speed, 0.65f)) : forward;
            float headingError = Vector3.SignedAngle(heading, lineDir, Vector3.up);

            float crossTrack = Vector3.Dot(p0 - pos, lineRight); // + when the line is to our right
            float correction = Mathf.Atan(crossTrackGain * crossTrack / Mathf.Max(speed, 8f)) * Mathf.Rad2Deg;

            float yawRate = feedForward + headingGain * (headingError + correction);
            float turnRate = _car.CurrentDriftState == DriftState.Drifting ? DriftTurnRate : GripTurnRate;
            return yawRate / turnRate;
        }

        /// <summary>Point on a path's racing line (centerline on branches), shifted sideways by the lane bias.</summary>
        private static Vector3 LinePoint(TrackPath path, float distance, float bias)
        {
            if (!path.closed && distance > path.length)
            {
                // Past a ramp lip: keep going straight along the launch direction.
                int last = path.Count - 1;
                return path.points[last] + Flat(path.forwards[last]) * (distance - path.length);
            }

            float line = path.racingLine != null && path.racingLine.Length == path.Count ? path.racingLine[path.IndexAtDistance(distance)] : 0f;
            return path.PointAtDistance(distance, line + bias);
        }

        /// <summary>Sharpest bend (degrees per meter) of the line the bot is actually driving, over the next ~35 m.</summary>
        private static float SharpestBend(TrackPath path, float distance, float bias)
        {
            float sharpest = 0f;
            Vector3 previous = LinePoint(path, distance, bias);
            Vector3 previousDir = Vector3.zero;
            for (float d = 5f; d <= 40f; d += 5f)
            {
                Vector3 point = LinePoint(path, distance + d, bias);
                Vector3 dir = Flat(point - previous);
                if (previousDir != Vector3.zero) sharpest = Mathf.Max(sharpest, Mathf.Abs(Vector3.SignedAngle(previousDir, dir, Vector3.up)) / 5f);
                previousDir = dir;
                previous = point;
            }
            return sharpest;
        }

        /// <summary>
        /// Like a careful driver, lift off before a bend that is too tight to grip through at the current pace.
        /// Returns a speed multiplier (1 = no change).
        /// </summary>
        private static float CornerSpeedScale(float bendPerMeter)
        {
            if (bendPerMeter < 0.01f) return 1f;
            float maxSpeed = GripSteerLimit * GripTurnRate * 0.75f / bendPerMeter;
            return Mathf.Clamp(maxSpeed / 24f, 0.6f, 1.2f);
        }

        /// <summary>
        /// Bots grip by default. Skilled bots choose to drift long, readable corners to charge a boost,
        /// but only while they are on their line and not running wide.
        /// </summary>
        private bool WantsDrift(TrackPath path, float distance, float bendPerMeter, TrackSample s, float dt)
        {
            if (s.IsBranch || _runningWide > 0f || skill < 0.35f)
            {
                _driftCommitTimer = 0f;
                return false;
            }

            float bendHere = HeadingChange(path, distance, 10f);
            if (_driftCommitTimer > 0f)
            {
                // Hold the drift only while the corner keeps bending the same way.
                _driftCommitTimer -= dt;
                if (Mathf.Sign(bendHere) == _driftSign && Mathf.Abs(bendHere) > 6f) return true;
                _driftCommitTimer = 0f;
                return false;
            }

            float bend60 = HeadingChange(path, distance, 60f);
            float longBend = Mathf.Abs(bend60);
            bool readableCorner = longBend > 60f && bendPerMeter < 1.6f && Mathf.Sign(bendHere) == Mathf.Sign(bend60);
            // Only from the main road, on (or near) the racing line - never while switching onto a shortcut.
            bool sameRoad = path == RaceTrack.Instance.Main && !s.IsBranch;
            bool onLine = sameRoad && Mathf.Abs(s.lateral - path.racingLine[path.Wrap(s.index)]) < 3f;
            int corner = path.IndexAtDistance(distance) / 30;
            if (readableCorner && onLine && Hash01(corner + 17, _racer.LapIndex) < Mathf.Lerp(0.1f, 0.75f, skill))
            {
                _driftCommitTimer = Mathf.Lerp(0.9f, 2f, skill);
                _driftSign = Mathf.Sign(bend60);
                return true;
            }
            return false;
        }

        private static float HeadingChange(TrackPath path, float fromDistance, float length)
        {
            Vector3 a = Flat(path.forwards[path.IndexAtDistance(fromDistance)]);
            Vector3 b = Flat(path.forwards[path.IndexAtDistance(fromDistance + length)]);
            return Vector3.SignedAngle(a, b, Vector3.up);
        }

        /// <summary>
        /// Predicts where the car will be shortly and steers back if that is near the edge.
        /// Also reports how badly the car is running wide so the bot can lift off the throttle.
        /// </summary>
        private float EdgeCorrection(RaceTrack track, Vector3 pos, Vector3 vel)
        {
            _runningWide = 0f;
            if (!_car.HasFrontWheelGrip) return 0f;
            if (!track.Probe(pos + vel * 0.6f, _racer.Hint, out TrackSample predicted)) return 0f;

            float excess = Mathf.Abs(predicted.lateral) - (predicted.drivableHalfWidth - 2.8f);
            if (excess <= 0f || !predicted.overDeck && Mathf.Abs(predicted.lateral) < predicted.drivableHalfWidth) return 0f;

            _runningWide = Mathf.Clamp01(excess / 4f);
            return -Mathf.Sign(predicted.lateral) * _runningWide * Mathf.Lerp(0.4f, 0.8f, skill);
        }

        private float Humanize(float dt)
        {
            float noise = (Mathf.PerlinNoise(Time.time * 0.9f, _noiseSeed) - 0.5f) * 0.25f * (1f - skill);

            if (_mistakeTimer > 0f)
            {
                _mistakeTimer -= dt;
                return noise + _mistakeSteer;
            }

            if (Random.value < (1f - skill) * 0.06f * dt)
            {
                _mistakeTimer = Random.Range(0.3f, 0.7f);
                _mistakeSteer = Random.Range(-0.35f, 0.35f);
            }
            return noise;
        }

        /// <summary>
        /// Like a real drifter: once the nose has rotated well past the direction of travel, stop adding
        /// steering into the turn (and counter-steer if it keeps going) so the car doesn't slide off the outside.
        /// </summary>
        private float CatchSlide(float steer)
        {
            float slip = _car.SlipAngleDegrees; // + means travelling to the right of where the nose points
            float overRotation = -Mathf.Sign(steer) * slip;  // > 0 when steering further into an existing slide
            float slipLimit = Mathf.Lerp(18f, 30f, skill);
            if (overRotation <= slipLimit) return steer;

            float excess = Mathf.Clamp01((overRotation - slipLimit) / 15f);
            return Mathf.Lerp(steer, -Mathf.Sign(steer) * 0.35f, excess * Mathf.Lerp(0.6f, 1f, skill));
        }

        /// <summary>Calm, grip-only steering on a shortcut's straight run-up and before jump gaps, so the car launches straight.</summary>
        private static bool NeedsCalmLaunch(RaceTrack track, TrackSample s)
        {
            if (s.IsBranch) return track.GetPath(s.path).length - s.pathDistance < 28f;
            return track.DistanceToNextGap(0, s.pathDistance) < 30f;
        }

        /// <summary>Stays in grip unless drifting on purpose, and under the spin-out thresholds (full lock, fast flicks).</summary>
        private float LimitSteer(float steer, bool calm, bool drift)
        {
            float maxSteer = calm ? 0.45f
                : _mistakeTimer > 0f ? 1f
                : drift ? Mathf.Lerp(0.86f, 0.9f, skill)
                : _runningWide > 0f ? 0.54f // all the grip there is; drifting now would only slide further out
                : GripSteerLimit;
            steer = Mathf.Clamp(steer, -maxSteer, maxSteer);

            bool reversing = Mathf.Abs(steer) > 0.45f && Mathf.Sign(steer) != _lastStrongSign;
            if (reversing && Time.time - _lastStrongTime < 0.5f)
            {
                float flickLimit = Mathf.Lerp(0.82f, 0.72f, skill);
                steer = Mathf.Sign(steer) * Mathf.Min(Mathf.Abs(steer), flickLimit);
            }
            return steer;
        }

        // =====================================================================
        // Pace
        // =====================================================================

        private float ComputeSpeedScale(RaceManager race)
        {
            float scale = Mathf.Lerp(0.94f, 1.03f, skill);
            if (race == null || race.Player == null || race.Player == _racer || race.Player.Finished) return scale;

            float gap = _racer.TotalProgress - race.Player.TotalProgress; // + means ahead of the player
            if (gap > 40f) scale -= Mathf.Min(0.08f, (gap - 40f) / 500f);
            else if (gap < -30f) scale += Mathf.Min(0.10f, (-gap - 30f) / 400f);
            return scale;
        }

        private float Hash01(int a, int b)
        {
            float h = Mathf.Sin(a * 12.9898f + b * 78.233f + _noiseSeed) * 43758.5453f;
            return h - Mathf.Floor(h);
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
        }
    }
}
