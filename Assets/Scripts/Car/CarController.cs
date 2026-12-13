using System;
using UnityEngine;

namespace Drifty
{
    public enum DriftState
    {
        Grip = 0,
        Drifting = 1,
        ZeroDrift = 2
    }

    /// <summary>
    /// Force-based arcade drift car shared by the player and the bots.
    /// The car always drives forward; a driver component (PlayerDriver or BotDriver) only sets SteerInput.
    /// Hard turns break rear traction into a drift. Holding a drift charges a boost (3 tiers) that fires
    /// on release. Full-lock overload or a violent flick spins the car out (ZeroDrift) and loses the charge.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(Racer))]
    public class CarController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform visualModelRoot;

        [Header("Always-Forward Drive")]
        [SerializeField] private float cruiseSpeed = 24f;
        [SerializeField] private float maxSpeed = 32f;
        [SerializeField] private float driveForce = 30f;
        [Tooltip("Downforce keeping tires planted over hill crests.")]
        [SerializeField] private float downforce = 18f;
        [Tooltip("Deceleration when a bot lifts off (SpeedScale below 1) for a tight corner.")]
        [SerializeField] private float liftBraking = 9f;

        [Header("Steering & Yaw")]
        [SerializeField] private float normalTurnRate = 95f;
        [SerializeField] private float driftTurnRate = 135f;
        [SerializeField] private float zeroDriftSpinRate = 250f;
        [SerializeField] private float yawResponse = 8f;

        [Header("Lateral Grip")]
        [SerializeField] private float normalLateralGrip = 9.5f;
        [SerializeField] private float driftLateralGrip = 2.4f;
        [SerializeField] private float zeroDriftLateralGrip = 0.25f;
        [Range(0.2f, 0.95f)]
        [SerializeField] private float driftSteerThreshold = 0.55f;
        [SerializeField] private float minDriftSpeed = 10f;

        [Header("Zero-Drift (Spin-Out)")]
        [Range(0.75f, 1f)]
        [SerializeField] private float extremeTurnThreshold = 0.92f;
        [SerializeField] private float extremeTurnOverloadRate = 0.85f;
        [Range(0.25f, 0.9f)]
        [SerializeField] private float flickPreloadThreshold = 0.45f;
        [Range(0.55f, 1f)]
        [SerializeField] private float flickSnapThreshold = 0.78f;
        [SerializeField] private float flickTimeWindow = 0.45f;
        [SerializeField] private float flickInstabilityImpulse = 1.05f;
        [SerializeField] private float instabilityRecoveryRate = 0.9f;
        [SerializeField] private float counterSteerRecoveryBonus = 1.4f;
        [Range(0.1f, 0.8f)]
        [SerializeField] private float zeroDriftExitThreshold = 0.35f;

        [Header("Drift Boost")]
        [Tooltip("Seconds of continuous drifting needed for boost tier 1, 2 and 3.")]
        [SerializeField] private Vector3 driftTierSeconds = new Vector3(0.8f, 1.8f, 3.0f);
        [Tooltip("Boost duration granted by tier 1, 2 and 3.")]
        [SerializeField] private Vector3 driftTierBoost = new Vector3(0.8f, 1.4f, 2.2f);
        [SerializeField] private float driftBoostSpeed = 8f;

        [Header("Slipstream")]
        [SerializeField] private float draftRange = 16f;
        [SerializeField] private float draftWidth = 3f;
        [SerializeField] private float draftBonusSpeed = 2.5f;

        [Header("Feel & Haptics (player only)")]
        [SerializeField] private float maxBodyRollAngle = 8f;
        [SerializeField] private float bodyRollSmoothing = 10f;
        [SerializeField] private float minAirTimeForLandingVibration = 0.18f;
        [SerializeField] private float curbVibrationCooldown = 0.14f;
        [SerializeField] private float curbShakeAmplitude = 0.14f;
        [SerializeField] private float landingShakeAmplitude = 0.38f;

        [Header("Car Sound Profile (player only)")]
        [SerializeField] private CarSoundPreset soundPreset = CarSoundPreset.Sports;
        [SerializeField] private CarSoundProfile customSoundProfile = CarSoundProfile.FromPreset(CarSoundPreset.Sports);

        [Header("Wheels")]
        [Tooltip("X = half track width, Z = front axle. Used to check if the front wheels touch the road.")]
        [SerializeField] private Vector3 frontWheelLocalOffset = new Vector3(0.76f, 0f, 1.45f);
        [SerializeField] private float frontWheelMaxHeightAboveRoad = 0.85f;

        [Header("Falling & Respawn")]
        [Tooltip("Drop below the nearest road (m) at which the car is doomed and tumbles away.")]
        [SerializeField] private float doomedDropThreshold = 2f;
        [SerializeField] private float doomedTumbleDuration = 0.85f;
        [SerializeField] private float maxDropBelowRoad = 14f;
        [SerializeField] private Vector3 doomedTumbleAngularSpeed = new Vector3(230f, 150f, 410f);
        [Tooltip("How far back along the road (m) the car respawns from where it fell.")]
        [SerializeField] private float respawnStepBack = 12f;
        [SerializeField] private float respawnLaunchRamp = 0.7f;
        [Tooltip("Seconds after a respawn during which the car passes through other cars.")]
        [SerializeField] private float respawnGhostSeconds = 1.6f;
        [SerializeField] private float stuckSeconds = 2.5f;
        [SerializeField] private float wrongWayRespawnSeconds = 4f;

        // ---- Public state -------------------------------------------------------------------

        /// <summary>Steering in [-1, 1], written every frame by the active driver.</summary>
        public float SteerInput { get; set; }

        /// <summary>Speed multiplier used by bots for skill and catch-up (1 = normal).</summary>
        public float SpeedScale { get; set; } = 1f;

        public DriftState CurrentDriftState { get; private set; } = DriftState.Grip;
        public bool IsGrounded => _isGrounded;
        public bool HasFrontWheelGrip => _hasFrontWheelGrip;
        public bool IsDoomed => _isDoomed;
        public bool IsGhost => _ghostTimer > 0f;
        public bool IsWrongWay => _wrongWayTimer > 0.8f;
        public float BoostIntensity => _boostIntensity;
        public float ForwardSpeed => _forwardSpeed;
        public float SlipAngleDegrees => _slipAngleDeg;
        public float DraftAmount => _draft;
        public float DriftTime => _driftTime;
        public int DriftTier => _driftTime >= driftTierSeconds.z ? 3 : _driftTime >= driftTierSeconds.y ? 2 : _driftTime >= driftTierSeconds.x ? 1 : 0;
        public float DriftCharge => Mathf.Clamp01(_driftTime / Mathf.Max(0.01f, driftTierSeconds.z));
        public Racer Racer => _racer;
        public Collider BodyCollider => _carCollider;

        public event Action<int> DriftBoosted;   // tier 1..3
        public event Action<float> Boosted;      // boost duration
        public event Action Respawned;

        // ---- Internals ----------------------------------------------------------------------

        private Rigidbody _rb;
        private Racer _racer;
        private Collider _carCollider;
        private Renderer[] _renderers;
        private PhysicsMaterial _zeroFrictionMaterial;
        private ArcadeDriftCamera _camera;
        private readonly RaycastHit[] _groundHits = new RaycastHit[4];

        private Vector3 _groundNormal = Vector3.up;
        private bool _hadGroundCollision;
        private bool _isGrounded;
        private bool _wasGrounded = true;
        private bool _hasFrontWheelGrip = true;
        private float _currentYawRate;
        private float _forwardSpeed;
        private float _lateralSpeed;
        private float _slipAngleDeg;
        private float _rearInstability;
        private float _spinDirection;
        private float _lastStrongSteerSign;
        private float _lastStrongSteerTime = -10f;

        private float _driftTime;
        private float _boostTimer;
        private float _boostDuration;
        private float _boostBonusSpeed;
        private float _boostIntensity;
        private float _draft;

        private float _currentBodyRoll;
        private float _airborneTime;
        private bool _wasOnCurb;
        private float _lastCurbVibrateTime = -10f;

        private bool _isDoomed;
        private float _doomedTimer;
        private float _doomedRollSign = 1f;
        private Vector3 _doomedVisualEuler;
        private float _respawnRampTimer;
        private float _lastRespawnTime = -100f;
        private int _consecutiveFalls;
        private float _ghostTimer;
        private float _stuckTimer;
        private float _wrongWayTimer;

        private bool IsPlayer => _racer != null && _racer.IsPlayer;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            _rb.maxDepenetrationVelocity = 2f; // car-to-car bumps nudge instead of launching each other off the road
            _rb.isKinematic = true;

            _racer = GetComponent<Racer>();
            _carCollider = GetComponent<Collider>();
            _zeroFrictionMaterial = new PhysicsMaterial("CarZeroFriction")
            {
                dynamicFriction = 0f,
                staticFriction = 0f,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
            if (_carCollider != null) _carCollider.sharedMaterial = _zeroFrictionMaterial;

            _renderers = visualModelRoot != null
                ? visualModelRoot.GetComponentsInChildren<Renderer>()
                : GetComponentsInChildren<Renderer>();
        }

        private void Start()
        {
            if (IsPlayer)
            {
                _camera = Camera.main != null ? Camera.main.GetComponent<ArcadeDriftCamera>() : null;
                ApplySoundProfile();
            }
        }

        private void OnDestroy()
        {
            if (_zeroFrictionMaterial != null) Destroy(_zeroFrictionMaterial);
        }

        // =====================================================================
        // Frame update: visuals, audio, doomed tumble
        // =====================================================================

        private void Update()
        {
            float dt = Time.deltaTime;

            if (_boostTimer > 0f)
            {
                _boostTimer = Mathf.Max(0f, _boostTimer - dt);
                _boostIntensity = _boostDuration > 0.01f ? Mathf.Clamp01(_boostTimer / _boostDuration) : 0f;
            }
            else
            {
                _boostIntensity = Mathf.MoveTowards(_boostIntensity, 0f, dt * 4f);
            }

            if (_respawnRampTimer > 0f) _respawnRampTimer = Mathf.Max(0f, _respawnRampTimer - dt);

            UpdateGhost(dt);
            UpdateVisualBodyRoll(dt);
            if (IsPlayer) UpdateAudio();

            if (_isDoomed)
            {
                _doomedTimer += dt;
                float drop = _racer.HasSample ? _racer.Sample.surfaceY - transform.position.y : 0f;
                if (_doomedTimer >= doomedTumbleDuration || drop > maxDropBelowRoad)
                {
                    Respawn();
                }
            }
        }

        // =====================================================================
        // Physics
        // =====================================================================

        private void FixedUpdate()
        {
            bool canDrive = RaceManager.Instance == null || RaceManager.Instance.CarsCanDrive;
            if (!canDrive)
            {
                if (!_rb.isKinematic) _rb.isKinematic = true;
                _racer.UpdateTracking(_rb.position);
                return;
            }

            if (_rb.isKinematic) _rb.isKinematic = false;

            _racer.UpdateTracking(_rb.position);
            if (_isDoomed) return; // tumbling freely into the void

            float dt = Time.fixedDeltaTime;
            CheckGrounded();
            EnforceRoadSurfaceSupport();
            UpdateFrontWheelGrip();
            if (IsPlayer) UpdateHapticFeedback(dt);
            UpdateDraft(dt);

            // Steering is disabled while both front wheels are off the road (edge overhang or airborne)
            float activeSteer = _hasFrontWheelGrip ? Mathf.Clamp(SteerInput, -1f, 1f) : 0f;

            Vector3 velocity = _rb.linearVelocity;
            Vector3 flatForward = Flat(transform.forward);
            Vector3 flatRight = Flat(transform.right);
            _forwardSpeed = Vector3.Dot(velocity, flatForward);
            _lateralSpeed = Vector3.Dot(velocity, flatRight);

            Vector3 flatVel = new Vector3(velocity.x, 0f, velocity.z);
            float horizontalSpeed = flatVel.magnitude;
            _slipAngleDeg = horizontalSpeed > 1.5f ? Vector3.SignedAngle(flatForward, flatVel / horizontalSpeed, Vector3.up) : 0f;

            ApplyDriveForce(flatForward, flatRight, flatVel, horizontalSpeed, velocity);
            UpdateTraction(dt, horizontalSpeed, activeSteer);
            ApplyYaw(dt, horizontalSpeed, activeSteer);
            ApplyLateralGrip(flatRight);
            UpdateDriftBoost(dt);

            CheckFall();
            CheckStuckOrWrongWay(dt, horizontalSpeed, flatForward);
        }

        private void ApplyDriveForce(Vector3 flatForward, Vector3 flatRight, Vector3 flatVel, float horizontalSpeed, Vector3 velocity)
        {
            if (!_isGrounded) return;

            // Project onto the hill pitch only so the road never pulls the car sideways.
            Vector3 pitchNormal = Vector3.ProjectOnPlane(_groundNormal, flatRight).normalized;
            if (pitchNormal.sqrMagnitude < 0.01f) pitchNormal = Vector3.up;
            Vector3 slopeForward = Vector3.ProjectOnPlane(flatForward, pitchNormal).normalized;

            float boostAdd = _boostBonusSpeed * _boostIntensity + draftBonusSpeed * _draft;
            float ramp = respawnLaunchRamp > 0.01f && _respawnRampTimer > 0f
                ? Mathf.Lerp(1f, 0.45f, _respawnRampTimer / respawnLaunchRamp)
                : 1f;
            float cruise = CurrentDriftState == DriftState.ZeroDrift ? cruiseSpeed * 0.8f : cruiseSpeed;
            float targetSpeed = (cruise * ramp + boostAdd) * SpeedScale;
            float speedCap = (maxSpeed + boostAdd) * SpeedScale;

            if (_forwardSpeed < targetSpeed)
            {
                _rb.AddForce(slopeForward * (driveForce * (1f + _boostIntensity * 0.65f)), ForceMode.Acceleration);
            }
            else if (SpeedScale < 0.999f && _forwardSpeed > targetSpeed + 0.5f)
            {
                // Bots lifting off for a tight corner: scrub speed like engine braking.
                _rb.AddForce(-slopeForward * liftBraking, ForceMode.Acceleration);
            }
            else if (horizontalSpeed > speedCap)
            {
                Vector3 clamped = flatVel.normalized * speedCap;
                _rb.linearVelocity = new Vector3(clamped.x, velocity.y, clamped.z);
            }

            if (_rb.linearVelocity.y > 0.25f)
            {
                _rb.AddForce(Vector3.down * downforce, ForceMode.Acceleration);
            }
        }

        private void ApplyYaw(float dt, float horizontalSpeed, float activeSteer)
        {
            float speedFactor = Mathf.Clamp01(horizontalSpeed / 8f);
            float targetYawRate = 0f;

            if (_hasFrontWheelGrip)
            {
                switch (CurrentDriftState)
                {
                    case DriftState.ZeroDrift:
                        targetYawRate = (_spinDirection * zeroDriftSpinRate + activeSteer * normalTurnRate * 0.45f) * speedFactor;
                        break;
                    case DriftState.Drifting:
                        targetYawRate = activeSteer * driftTurnRate * speedFactor;
                        break;
                    default:
                        targetYawRate = activeSteer * normalTurnRate * speedFactor;
                        break;
                }
            }

            _currentYawRate = Mathf.Lerp(_currentYawRate, targetYawRate, 1f - Mathf.Exp(-yawResponse * dt));
            _rb.MoveRotation(_rb.rotation * Quaternion.Euler(0f, _currentYawRate * dt, 0f));
        }

        private void ApplyLateralGrip(Vector3 flatRight)
        {
            if (!_isGrounded) return;

            float grip = CurrentDriftState switch
            {
                DriftState.ZeroDrift => zeroDriftLateralGrip,
                DriftState.Drifting => driftLateralGrip,
                _ => normalLateralGrip
            };
            _rb.AddForce(-flatRight * (_lateralSpeed * grip), ForceMode.Acceleration);
        }

        private void UpdateTraction(float dt, float horizontalSpeed, float activeSteer)
        {
            float absSteer = Mathf.Abs(activeSteer);
            float steerSign = absSteer > 0.1f ? Mathf.Sign(activeSteer) : 0f;
            float speedRatio = Mathf.Clamp01(horizontalSpeed / Mathf.Max(1f, cruiseSpeed));

            // Scandinavian flick: hold one way, then snap hard the other way
            if (absSteer >= flickPreloadThreshold && steerSign != 0f)
            {
                bool reversed = _lastStrongSteerSign != 0f && !Mathf.Approximately(steerSign, _lastStrongSteerSign);
                bool inWindow = Time.time - _lastStrongSteerTime <= flickTimeWindow;

                if (reversed && inWindow && absSteer >= flickSnapThreshold && horizontalSpeed >= minDriftSpeed)
                {
                    _rearInstability = Mathf.Clamp01(_rearInstability + flickInstabilityImpulse * speedRatio);
                    _spinDirection = steerSign;
                    _lastStrongSteerTime = -10f;
                }
                else
                {
                    _lastStrongSteerSign = steerSign;
                    _lastStrongSteerTime = Time.time;
                }
            }

            // Sustained full lock overloads the rear tires
            if (absSteer >= extremeTurnThreshold && horizontalSpeed >= minDriftSpeed)
            {
                _rearInstability = Mathf.Clamp01(_rearInstability + extremeTurnOverloadRate * speedRatio * dt);
                if (Mathf.Approximately(_spinDirection, 0f)) _spinDirection = steerSign;
            }
            else
            {
                bool counterSteering = steerSign != 0f && Mathf.Approximately(steerSign, Mathf.Sign(_slipAngleDeg));
                float recovery = instabilityRecoveryRate + (counterSteering ? counterSteerRecoveryBonus : 0f);
                _rearInstability = Mathf.Max(0f, _rearInstability - recovery * dt);
            }

            if (CurrentDriftState == DriftState.ZeroDrift)
            {
                if (_rearInstability <= zeroDriftExitThreshold || horizontalSpeed < minDriftSpeed * 0.5f)
                {
                    CurrentDriftState = absSteer >= driftSteerThreshold ? DriftState.Drifting : DriftState.Grip;
                    _spinDirection = 0f;
                }
            }
            else if (_rearInstability >= 1f && horizontalSpeed >= minDriftSpeed)
            {
                CurrentDriftState = DriftState.ZeroDrift;
                if (Mathf.Approximately(_spinDirection, 0f)) _spinDirection = steerSign != 0f ? steerSign : 1f;
            }
            else if (horizontalSpeed >= minDriftSpeed && (absSteer >= driftSteerThreshold || Mathf.Abs(_slipAngleDeg) >= 14f))
            {
                CurrentDriftState = DriftState.Drifting;
            }
            else
            {
                CurrentDriftState = DriftState.Grip;
            }
        }

        /// <summary>Charges while drifting, fires a boost when the drift ends. Spinning out loses the charge.</summary>
        private void UpdateDriftBoost(float dt)
        {
            if (CurrentDriftState == DriftState.ZeroDrift)
            {
                _driftTime = 0f;
                return;
            }

            if (CurrentDriftState == DriftState.Drifting)
            {
                if (_isGrounded) _driftTime += dt;
                return;
            }

            if (_driftTime <= 0f) return;

            int tier = DriftTier;
            _driftTime = 0f;
            if (tier <= 0) return;

            float duration = tier == 3 ? driftTierBoost.z : tier == 2 ? driftTierBoost.y : driftTierBoost.x;
            ApplySpeedBoost(duration, driftBoostSpeed);
            DriftBoosted?.Invoke(tier);
            if (IsPlayer) HapticManager.Vibrate(18 + tier * 8, 120 + tier * 40);
        }

        private void UpdateDraft(float dt)
        {
            float target = 0f;
            RaceManager race = RaceManager.Instance;
            if (race != null && _isGrounded)
            {
                Vector3 fwd = Flat(transform.forward);
                Vector3 right = Flat(transform.right);
                Vector3 pos = transform.position;
                foreach (Racer other in race.Racers)
                {
                    if (other == _racer) continue;
                    Vector3 rel = other.transform.position - pos;
                    float ahead = Vector3.Dot(rel, fwd);
                    if (ahead < 3f || ahead > draftRange || Mathf.Abs(rel.y) > 3f) continue;
                    if (Mathf.Abs(Vector3.Dot(rel, right)) > draftWidth) continue;
                    target = Mathf.Max(target, 1f - ahead / draftRange);
                }
            }
            _draft = Mathf.MoveTowards(_draft, target, dt * 2f);
        }

        /// <summary>Temporary speed boost (drift release, boost pad).</summary>
        public void ApplySpeedBoost(float duration = 2f, float bonusSpeed = 10f)
        {
            _boostDuration = Mathf.Max(0.2f, duration);
            _boostTimer = _boostDuration;
            _boostBonusSpeed = Mathf.Max(_boostIntensity > 0.05f ? _boostBonusSpeed : 0f, bonusSpeed);
            _boostIntensity = 1f;
            Boosted?.Invoke(_boostDuration);
        }

        public void ApplySoundProfile()
        {
            if (AudioManager.Instance == null) return;
            CarSoundProfile profile = soundPreset == CarSoundPreset.Custom ? customSoundProfile : CarSoundProfile.FromPreset(soundPreset);
            AudioManager.Instance.ApplyCarSoundProfile(profile);
        }

        // =====================================================================
        // Road contact
        // =====================================================================

        private void OnCollisionStay(Collision collision)
        {
            if (collision.rigidbody != null) return; // other cars are not ground

            for (int i = 0; i < collision.contactCount; i++)
            {
                Vector3 normal = collision.GetContact(i).normal;
                if (normal.y > 0.5f)
                {
                    _hadGroundCollision = true;
                    _groundNormal = normal;
                    break;
                }
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!IsPlayer || collision.rigidbody == null) return;
            if (collision.relativeVelocity.magnitude > 3f)
            {
                HapticManager.VibrateCurbBump();
                _camera?.TriggerShake(0.22f, 0.14f);
            }
        }

        private void CheckGrounded()
        {
            bool rayGrounded = false;
            Vector3 origin = transform.position + Vector3.up * 0.5f;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, _groundHits, 1.3f, ~0, QueryTriggerInteraction.Ignore);
            float closest = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                Collider hit = _groundHits[i].collider;
                if (hit == null || hit == _carCollider || hit.attachedRigidbody != null) continue;
                if (_groundHits[i].distance < closest)
                {
                    closest = _groundHits[i].distance;
                    _groundNormal = _groundHits[i].normal;
                    rayGrounded = true;
                }
            }

            _isGrounded = rayGrounded || _hadGroundCollision;
            if (!_isGrounded) _groundNormal = Vector3.up;
            _hadGroundCollision = false;
        }

        /// <summary>
        /// Stops high-speed box-collider corners from tunneling into the hollow road mesh,
        /// while still letting the car fly off ramps and fall off the edges.
        /// </summary>
        private void EnforceRoadSurfaceSupport()
        {
            if (!_racer.HasSample) return;
            TrackSample s = _racer.Sample;
            if (!s.overDeck) return;

            Vector3 pos = _rb.position;
            if (pos.y > s.surfaceY + 0.4f) return; // airborne above the road

            if (pos.y < s.surfaceY + 0.02f && pos.y >= s.surfaceY - 2f)
            {
                pos.y = s.surfaceY + 0.02f;
                _rb.position = pos;
                Vector3 vel = _rb.linearVelocity;
                if (vel.y < 0f)
                {
                    vel.y = 0f;
                    _rb.linearVelocity = vel;
                }
                _isGrounded = true;
                _groundNormal = Vector3.Cross(s.forward, s.right).normalized;
                if (_groundNormal.y < 0f) _groundNormal = -_groundNormal;
            }
            else if (pos.y >= s.surfaceY)
            {
                _isGrounded = true;
            }
        }

        private void UpdateFrontWheelGrip()
        {
            RaceTrack track = RaceTrack.Instance;
            if (track == null)
            {
                _hasFrontWheelGrip = _isGrounded;
                return;
            }

            Vector3 fl = transform.TransformPoint(new Vector3(-frontWheelLocalOffset.x, frontWheelLocalOffset.y, frontWheelLocalOffset.z));
            Vector3 fr = transform.TransformPoint(frontWheelLocalOffset);
            _hasFrontWheelGrip = IsWheelOnRoad(track, fl) || IsWheelOnRoad(track, fr);
        }

        private bool IsWheelOnRoad(RaceTrack track, Vector3 wheel)
        {
            if (!track.Probe(wheel, _racer.Hint, out TrackSample s) || !s.overDeck) return false;
            float height = wheel.y - s.surfaceY;
            return height >= -0.6f && height <= frontWheelMaxHeightAboveRoad;
        }

        // =====================================================================
        // Falling, stuck and wrong-way recovery
        // =====================================================================

        private void CheckFall()
        {
            if (!_racer.HasSample) return;
            TrackSample s = _racer.Sample;
            float drop = s.surfaceY - transform.position.y;
            if (drop <= doomedDropThreshold) return;

            _isDoomed = true;
            _doomedTimer = 0f;
            _doomedVisualEuler = visualModelRoot != null ? visualModelRoot.localEulerAngles : Vector3.zero;
            _doomedRollSign = s.lateral >= 0f ? -1f : 1f;
            _hasFrontWheelGrip = false;
            _driftTime = 0f;

            if (IsPlayer)
            {
                AudioManager.Instance?.StopVehicleLoops();
                AudioManager.Instance?.PlayCrash();
                HapticManager.Vibrate(50, 200);
                _camera?.TriggerShake(0.30f, 0.22f);
            }
        }

        private void CheckStuckOrWrongWay(float dt, float horizontalSpeed, Vector3 flatForward)
        {
            _stuckTimer = horizontalSpeed < 2.5f ? _stuckTimer + dt : 0f;

            bool wrongWay = false;
            if (_racer.HasSample && horizontalSpeed > 3f)
            {
                wrongWay = Vector3.Dot(flatForward, Flat(_racer.Sample.forward)) < -0.35f;
            }
            _wrongWayTimer = wrongWay ? _wrongWayTimer + dt : 0f;

            if (_stuckTimer > stuckSeconds || _wrongWayTimer > wrongWayRespawnSeconds)
            {
                Respawn();
            }
        }

        /// <summary>Puts the car back on the road center, stepped back from where it fell, aimed down the road.</summary>
        public void Respawn()
        {
            float now = Time.time;
            _consecutiveFalls = now - _lastRespawnTime < 4f ? Mathf.Min(_consecutiveFalls + 1, 4) : 0;
            _lastRespawnTime = now;

            Vector3 position = transform.position;
            Quaternion rotation = transform.rotation;
            float lapDistance = _racer.SafeLapDistance;

            RaceTrack track = RaceTrack.Instance;
            if (track != null)
            {
                float stepBack = respawnStepBack + _consecutiveFalls * 10f;
                lapDistance = track.SafeRespawnDistance(lapDistance - stepBack);
                track.GetPose(lapDistance, 0f, out position, out rotation);
                position += Vector3.up * 0.3f;
            }

            _rb.isKinematic = false;
            _rb.position = position;
            _rb.rotation = rotation;
            _rb.linearVelocity = rotation * Vector3.forward * (cruiseSpeed * 0.45f);
            _rb.angularVelocity = Vector3.zero;
            transform.SetPositionAndRotation(position, rotation);
            Physics.SyncTransforms();

            _racer.OnRespawned(lapDistance);

            _currentYawRate = 0f;
            _rearInstability = 0f;
            _spinDirection = 0f;
            _slipAngleDeg = 0f;
            _driftTime = 0f;
            _boostTimer = 0f;
            _boostIntensity = 0f;
            _hasFrontWheelGrip = true;
            _wasGrounded = true;
            _airborneTime = 0f;
            _wasOnCurb = false;
            _isDoomed = false;
            _doomedTimer = 0f;
            _stuckTimer = 0f;
            _wrongWayTimer = 0f;
            _respawnRampTimer = respawnLaunchRamp;
            CurrentDriftState = DriftState.Grip;
            if (visualModelRoot != null) visualModelRoot.localRotation = Quaternion.identity;

            SetGhost(respawnGhostSeconds);
            GetComponent<DriftSkidMarks>()?.ClearSkids();
            if (IsPlayer) _camera?.SnapToTarget();
            Respawned?.Invoke();
        }

        private void SetGhost(float seconds)
        {
            _ghostTimer = seconds;
            UpdateGhostCollisions();
        }

        private void UpdateGhost(float dt)
        {
            if (_ghostTimer <= 0f) return;

            _ghostTimer -= dt;
            bool visible = _ghostTimer <= 0f || Mathf.Repeat(_ghostTimer, 0.16f) > 0.06f;
            foreach (Renderer r in _renderers)
            {
                if (r != null) r.enabled = visible;
            }

            if (_ghostTimer <= 0f) UpdateGhostCollisions();
        }

        /// <summary>Bots pass through each other (no AI pile-ups on a wall-less sky road); the player collides with everyone.</summary>
        public void RefreshCollisionRules() => UpdateGhostCollisions();

        private void UpdateGhostCollisions()
        {
            RaceManager race = RaceManager.Instance;
            if (race == null || _carCollider == null) return;

            foreach (Racer other in race.Racers)
            {
                if (other == _racer || other.Car == null || other.Car.BodyCollider == null) continue;
                bool botPair = !_racer.IsPlayer && !other.IsPlayer;
                Physics.IgnoreCollision(_carCollider, other.Car.BodyCollider, botPair || IsGhost || other.Car.IsGhost);
            }
        }

        // =====================================================================
        // Player feedback: haptics, audio, body roll
        // =====================================================================

        /// <summary>Vibration + camera thud on curb enter/exit and on landing after a jump.</summary>
        private void UpdateHapticFeedback(float dt)
        {
            if (!_isGrounded)
            {
                _airborneTime += dt;
            }
            else
            {
                if (!_wasGrounded && _airborneTime >= minAirTimeForLandingVibration)
                {
                    HapticManager.VibrateLanding(_airborneTime);
                    float airScale = Mathf.Clamp01((_airborneTime - minAirTimeForLandingVibration) / 0.8f);
                    _camera?.TriggerShake(Mathf.Lerp(landingShakeAmplitude * 0.65f, landingShakeAmplitude * 1.35f, airScale), 0.18f);
                }
                _airborneTime = 0f;
            }
            _wasGrounded = _isGrounded;

            bool onCurb = false;
            if (_isGrounded && _racer.HasSample)
            {
                TrackSample s = _racer.Sample;
                float outerWheel = Mathf.Abs(s.lateral) + frontWheelLocalOffset.x;
                onCurb = outerWheel >= s.halfWidth && Mathf.Abs(s.lateral) <= s.drivableHalfWidth + 0.15f;
            }

            if (onCurb != _wasOnCurb)
            {
                if (Time.time - _lastCurbVibrateTime >= curbVibrationCooldown)
                {
                    HapticManager.VibrateCurbBump();
                    _camera?.TriggerShake(curbShakeAmplitude, 0.10f);
                    _lastCurbVibrateTime = Time.time;
                }
                _wasOnCurb = onCurb;
            }
        }

        private void UpdateAudio()
        {
            AudioManager audio = AudioManager.Instance;
            if (audio == null) return;

            RaceManager race = RaceManager.Instance;
            if (race != null && race.IsPaused) return;

            if (_isDoomed)
            {
                audio.StopVehicleLoops();
                return;
            }

            bool racing = race == null || race.CarsCanDrive;
            float speedNorm = racing ? Mathf.Clamp01(_forwardSpeed / Mathf.Max(1f, maxSpeed)) : 0.12f;
            audio.UpdateEngineSound(speedNorm, _boostIntensity, true);

            bool sliding = racing && _isGrounded && CurrentDriftState != DriftState.Grip;
            float driftIntensity = sliding ? Mathf.Clamp01(Mathf.Abs(_slipAngleDeg) / 38f + 0.25f) : 0f;
            audio.UpdateDriftSound(driftIntensity, CurrentDriftState == DriftState.ZeroDrift);
        }

        private void UpdateVisualBodyRoll(float dt)
        {
            if (visualModelRoot == null) return;

            if (_isDoomed)
            {
                float accel = 1f + _doomedTimer * 1.15f;
                _doomedVisualEuler.x += doomedTumbleAngularSpeed.x * accel * dt;
                _doomedVisualEuler.y += doomedTumbleAngularSpeed.y * _doomedRollSign * accel * dt;
                _doomedVisualEuler.z += doomedTumbleAngularSpeed.z * _doomedRollSign * accel * dt;
                visualModelRoot.localRotation = Quaternion.Euler(_doomedVisualEuler);
                return;
            }

            float slipFactor = Mathf.Clamp(_lateralSpeed / 12f, -1f, 1f);
            float targetRoll = (SteerInput * 0.5f + slipFactor * 0.5f) * maxBodyRollAngle;
            _currentBodyRoll = Mathf.Lerp(_currentBodyRoll, targetRoll, 1f - Mathf.Exp(-bodyRollSmoothing * dt));
            visualModelRoot.localRotation = Quaternion.Euler(0f, 0f, _currentBodyRoll);
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
        }
    }
}
