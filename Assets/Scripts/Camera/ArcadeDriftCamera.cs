using UnityEngine;

namespace Drifty
{
    /// <summary>
    /// Silky-smooth portrait-only 3D arcade chase camera designed for vertical mobile car drifting.
    /// Uses critically damped SmoothDamp springs for position, look-point, and yaw so Rigidbody
    /// motion and high-angle drifts feel buttery smooth with zero jitter.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public class ArcadeDriftCamera : MonoBehaviour
    {
        [Header("Target")]
        [SerializeField] private Transform target;
        [SerializeField] private Rigidbody targetRigidbody;

        [Header("Vertical Framing")]
        [SerializeField] private Vector3 followOffset = new Vector3(0f, 6.2f, -10.8f);
        [SerializeField] private Vector3 lookOffset = new Vector3(0f, 1.3f, 6.0f);
        [Tooltip("Extra pull-back distance while drifting so you see more of the upcoming corner.")]
        [SerializeField] private float driftPullBackDistance = 1.6f;
        [Tooltip("Reference vertical aspect ratio (9:16 = 0.5625). Keeps horizontal road framing consistent on taller phones.")]
        [SerializeField] private float referencePortraitAspect = 9f / 16f;
        [SerializeField] private bool adaptDistanceForTallPhones = true;

        [Header("Smooth Spring Damping")]
        [Tooltip("Seconds for camera position to smoothly catch up (lower = tighter, higher = floatier).")]
        [SerializeField] private float positionSmoothTime = 0.14f;
        [Tooltip("Seconds for look-at point to smoothly track ahead of the car.")]
        [SerializeField] private float lookSmoothTime = 0.12f;
        [Tooltip("Seconds for chase yaw to smoothly orbit behind drifts.")]
        [SerializeField] private float yawSmoothTime = 0.22f;
        [Range(0f, 1f)]
        [Tooltip("How much the camera aligns with velocity direction vs. car forward during a drift.")]
        [SerializeField] private float velocityYawWeight = 0.65f;
        [SerializeField] private float minSpeedForVelocityYaw = 3f;
        [Tooltip("Subtle camera roll during high-angle drifts (degrees). Set to 0 to disable.")]
        [SerializeField] private float maxDriftRollAngle = 2.8f;

        [Header("Dynamic Speed & Boost FOV")]
        [SerializeField] private float baseFov = 64f;
        [SerializeField] private float maxFov = 76f;
        [SerializeField] private float boostFovBonus = 5f;
        [SerializeField] private float maxSpeedForFov = 36f;
        [SerializeField] private float fovSmoothTime = 0.22f;

        [Header("Race Intro")]
        [Tooltip("During the countdown the camera starts high above the grid and swoops in behind the car.")]
        [SerializeField] private Vector3 introStartOffset = new Vector3(0f, 26f, -34f);
        [SerializeField] private float introSmoothTime = 0.9f;

        private Camera _camera;
        private CarController _carController;

        private float _currentYaw;
        private float _yawVelocity;
        private float _currentRoll;
        private float _currentFov;
        private float _fovVelocity;
        private float _currentDriftPullBack;
        private Vector3 _positionVelocity;
        private Vector3 _smoothedLookPoint;
        private Vector3 _lookPointVelocity;
        private Vector3 _lastTargetPosition;
        private bool _hasInitialized;

        // Micro-shake for curb bumps & jump landings
        private float _shakeTimer;
        private float _shakeDuration;
        private float _shakeAmplitude;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _currentFov = baseFov;
            if (_camera != null)
            {
                _camera.fieldOfView = baseFov;
            }
        }

        private void Start()
        {
            if (target != null)
            {
                ResolveTargetComponents();
                SnapToTarget();
                if (IsIntro)
                {
                    transform.position = target.position + Quaternion.Euler(0f, _currentYaw, 0f) * introStartOffset;
                }
            }
        }

        private static bool IsIntro => RaceManager.Instance != null && RaceManager.Instance.State == RaceState.Countdown;

        private void LateUpdate()
        {
            if (target == null)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            if (!_hasInitialized)
            {
                ResolveTargetComponents();
                SnapToTarget();
                return;
            }

            // When the car is declared doomed and tumbling, hold camera position high and look down at it rolling away!
            if (_carController != null && _carController.IsDoomed)
            {
                Vector3 fallLookDir = target.position - transform.position;
                if (fallLookDir.sqrMagnitude > 0.001f)
                {
                    Quaternion watchRot = Quaternion.LookRotation(fallLookDir.normalized, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, watchRot, 1f - Mathf.Exp(-8f * dt));
                }

                if (_shakeTimer > 0f)
                {
                    _shakeTimer = Mathf.Max(0f, _shakeTimer - dt);
                }
                return;
            }

            Vector3 velocity = GetTargetVelocity(dt);
            Vector3 horizontalVelocity = new Vector3(velocity.x, 0f, velocity.z);
            float speed = horizontalVelocity.magnitude;

            Vector3 flatForward = new Vector3(target.forward.x, 0f, target.forward.z);
            if (flatForward.sqrMagnitude < 0.0001f)
            {
                flatForward = Vector3.forward;
            }
            flatForward.Normalize();

            float carYaw = Mathf.Atan2(flatForward.x, flatForward.z) * Mathf.Rad2Deg;
            float desiredYaw = carYaw;
            float signedSlipAngle = 0f;

            // Blend toward travel direction during forward motion & drifts so upcoming corners stay centered
            bool movingForward = Vector3.Dot(horizontalVelocity, flatForward) > 0.5f;
            if (speed >= minSpeedForVelocityYaw && movingForward)
            {
                Vector3 velDir = horizontalVelocity / speed;
                float velocityYaw = Mathf.Atan2(velDir.x, velDir.z) * Mathf.Rad2Deg;
                float speedFactor = Mathf.Clamp01((speed - minSpeedForVelocityYaw) / 8f);
                desiredYaw = Mathf.LerpAngle(carYaw, velocityYaw, velocityYawWeight * speedFactor);
                signedSlipAngle = Vector3.SignedAngle(flatForward, velDir, Vector3.up);
            }
            else if (_carController != null && _carController.CurrentDriftState == DriftState.ZeroDrift && speed >= minSpeedForVelocityYaw)
            {
                // During a 360/zero-drift spin-out, keep camera looking along travel direction instead of spinning wildly!
                Vector3 velDir = horizontalVelocity / speed;
                desiredYaw = Mathf.Atan2(velDir.x, velDir.z) * Mathf.Rad2Deg;
            }

            _currentYaw = Mathf.SmoothDampAngle(_currentYaw, desiredYaw, ref _yawVelocity, yawSmoothTime, Mathf.Infinity, dt);
            Quaternion yawRotation = Quaternion.Euler(0f, _currentYaw, 0f);

            // Smoothly pull back slightly during drifts for better corner visibility
            bool isDrifting = _carController != null && _carController.CurrentDriftState != DriftState.Grip;
            float targetPullBack = isDrifting ? driftPullBackDistance : 0f;
            _currentDriftPullBack = Mathf.Lerp(_currentDriftPullBack, targetPullBack, 1f - Mathf.Exp(-5f * dt));

            Vector3 effectiveOffset = GetEffectiveFollowOffset();
            effectiveOffset.z -= _currentDriftPullBack;
            effectiveOffset.y += _currentDriftPullBack * 0.25f;

            Vector3 desiredPosition = target.position + yawRotation * effectiveOffset;
            float smoothTime = IsIntro ? introSmoothTime : positionSmoothTime;
            Vector3 smoothPos = Vector3.SmoothDamp(transform.position, desiredPosition, ref _positionVelocity, smoothTime, Mathf.Infinity, dt);

            if (_shakeTimer > 0f)
            {
                _shakeTimer = Mathf.Max(0f, _shakeTimer - dt);
                float falloff = _shakeDuration > 0.001f ? (_shakeTimer / _shakeDuration) : 0f;
                float amp = _shakeAmplitude * falloff * falloff;
                float t = Time.unscaledTime * 55f;
                Vector3 shakeOffset = new Vector3(
                    Mathf.Sin(t * 1.13f) * amp,
                    Mathf.Cos(t * 1.71f) * amp,
                    0f
                );
                smoothPos += transform.TransformDirection(shakeOffset);
            }

            transform.position = smoothPos;

            Vector3 desiredLookPoint = target.position + yawRotation * lookOffset;
            _smoothedLookPoint = Vector3.SmoothDamp(_smoothedLookPoint, desiredLookPoint, ref _lookPointVelocity, lookSmoothTime, Mathf.Infinity, dt);

            Vector3 lookDir = _smoothedLookPoint - transform.position;
            if (lookDir.sqrMagnitude > 0.0001f)
            {
                float targetRoll = Mathf.Clamp(-signedSlipAngle / 45f, -1f, 1f) * maxDriftRollAngle;
                _currentRoll = Mathf.Lerp(_currentRoll, targetRoll, 1f - Mathf.Exp(-7f * dt));

                Quaternion baseLook = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                transform.rotation = baseLook * Quaternion.Euler(0f, 0f, _currentRoll);
            }

            if (_camera != null)
            {
                float speedT = maxSpeedForFov > 0.01f ? Mathf.Clamp01(speed / maxSpeedForFov) : 0f;
                float boostAdd = _carController != null ? _carController.BoostIntensity * boostFovBonus : 0f;
                float targetFov = Mathf.Lerp(baseFov, maxFov, speedT) + boostAdd;
                _currentFov = Mathf.SmoothDamp(_currentFov, targetFov, ref _fovVelocity, fovSmoothTime, Mathf.Infinity, dt);
                _camera.fieldOfView = _currentFov;
            }

            _lastTargetPosition = target.position;
        }

        /// <summary>
        /// Triggers a brief tactile camera micro-shake (e.g. curb rumble bump or jump landing thud).
        /// </summary>
        public void TriggerShake(float amplitude, float duration)
        {
            if (amplitude >= _shakeAmplitude * (_shakeDuration > 0.001f ? _shakeTimer / _shakeDuration : 0f))
            {
                _shakeAmplitude = Mathf.Clamp(amplitude, 0f, 0.8f);
                _shakeDuration = Mathf.Max(0.05f, duration);
                _shakeTimer = _shakeDuration;
            }
        }

        public void SetTarget(Transform newTarget, bool snapImmediately = true)
        {
            target = newTarget;
            targetRigidbody = null;
            _carController = null;
            _hasInitialized = false;

            if (target != null)
            {
                ResolveTargetComponents();
                if (snapImmediately)
                {
                    SnapToTarget();
                }
            }
        }

        public void SnapToTarget()
        {
            if (target == null)
            {
                return;
            }

            Vector3 flatForward = new Vector3(target.forward.x, 0f, target.forward.z);
            if (flatForward.sqrMagnitude < 0.0001f)
            {
                flatForward = Vector3.forward;
            }

            _currentYaw = Mathf.Atan2(flatForward.x, flatForward.z) * Mathf.Rad2Deg;
            _yawVelocity = 0f;
            _currentRoll = 0f;
            _currentDriftPullBack = 0f;
            _positionVelocity = Vector3.zero;
            _lookPointVelocity = Vector3.zero;
            _fovVelocity = 0f;
            _currentFov = baseFov;
            _lastTargetPosition = target.position;
            _hasInitialized = true;

            Quaternion yawRotation = Quaternion.Euler(0f, _currentYaw, 0f);
            transform.position = target.position + yawRotation * GetEffectiveFollowOffset();
            _smoothedLookPoint = target.position + yawRotation * lookOffset;

            Vector3 lookDir = _smoothedLookPoint - transform.position;
            if (lookDir.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
            }

            if (_camera != null)
            {
                _camera.fieldOfView = baseFov;
            }
        }

        private void ResolveTargetComponents()
        {
            if (target == null)
            {
                return;
            }

            if (targetRigidbody == null)
            {
                targetRigidbody = target.GetComponent<Rigidbody>();
            }

            if (_carController == null)
            {
                _carController = target.GetComponent<CarController>();
            }
        }

        private Vector3 GetTargetVelocity(float dt)
        {
            if (targetRigidbody != null)
            {
                return targetRigidbody.linearVelocity;
            }

            return (target.position - _lastTargetPosition) / dt;
        }

        private Vector3 GetEffectiveFollowOffset()
        {
            if (adaptDistanceForTallPhones && _camera != null && _camera.aspect > 0.01f && _camera.aspect < referencePortraitAspect)
            {
                float ratio = Mathf.Clamp(referencePortraitAspect / _camera.aspect, 1f, 1.35f);
                return new Vector3(
                    followOffset.x,
                    followOffset.y * Mathf.Lerp(1f, ratio, 0.5f),
                    followOffset.z * ratio
                );
            }

            return followOffset;
        }
    }
}
