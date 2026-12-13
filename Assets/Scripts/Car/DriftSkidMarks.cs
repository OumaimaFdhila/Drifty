using UnityEngine;

namespace Drifty
{
    /// <summary>
    /// Leaves crisp black tire skid marks on the road behind the rear wheels while drifting.
    /// Uses two lightweight TrailRenderers for zero-GC mobile performance on 2GB RAM phones.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CarController))]
    public class DriftSkidMarks : MonoBehaviour
    {
        [Header("Appearance")]
        [SerializeField] private Material skidMarkMaterial;
        [SerializeField] private float markWidth = 0.34f;
        [SerializeField] private float markLifetime = 3.2f;
        [SerializeField] private float minVertexDistance = 0.25f;

        [Header("Rear Wheel Offsets (Local Space)")]
        [SerializeField] private Vector3 rearWheelOffset = new Vector3(0.76f, 0.04f, -1.25f);

        private CarController _car;
        private TrailRenderer _leftTrail;
        private TrailRenderer _rightTrail;

        private void Awake()
        {
            _car = GetComponent<CarController>();
            _leftTrail = CreateWheelTrail("RearLeftSkid", new Vector3(-rearWheelOffset.x, rearWheelOffset.y, rearWheelOffset.z));
            _rightTrail = CreateWheelTrail("RearRightSkid", new Vector3(rearWheelOffset.x, rearWheelOffset.y, rearWheelOffset.z));
        }

        private void LateUpdate()
        {
            if (_car == null)
            {
                return;
            }

            bool isSliding = !_car.IsDoomed &&
                             _car.IsGrounded &&
                             (_car.CurrentDriftState == DriftState.Drifting ||
                              _car.CurrentDriftState == DriftState.ZeroDrift);

            if (!isSliding)
            {
                if (_leftTrail != null) _leftTrail.emitting = false;
                if (_rightTrail != null) _rightTrail.emitting = false;
                return;
            }

            // Each rear wheel only leaves marks while it is actually over the road deck.
            RaceTrack track = RaceTrack.Instance;
            if (_leftTrail != null) _leftTrail.emitting = IsRearWheelOnRoad(track, _leftTrail.transform.position);
            if (_rightTrail != null) _rightTrail.emitting = IsRearWheelOnRoad(track, _rightTrail.transform.position);
        }

        private bool IsRearWheelOnRoad(RaceTrack track, Vector3 wheelWorldPos)
        {
            if (track == null) return true;
            if (!track.Probe(wheelWorldPos, _car.Racer.Hint, out TrackSample s) || !s.overDeck) return false;

            // Inset by half the mark width so the black trail never hangs over the edge.
            if (Mathf.Abs(s.lateral) > s.drivableHalfWidth - markWidth * 0.55f) return false;
            return Mathf.Abs(wheelWorldPos.y - s.surfaceY) <= 0.6f;
        }

        public void ClearSkids()
        {
            if (_leftTrail != null)
            {
                _leftTrail.emitting = false;
                _leftTrail.Clear();
            }

            if (_rightTrail != null)
            {
                _rightTrail.emitting = false;
                _rightTrail.Clear();
            }
        }

        private TrailRenderer CreateWheelTrail(string trailName, Vector3 localPos)
        {
            GameObject go = new GameObject(trailName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            // Rotate +90 on X so TransformZ alignment lies flat on the road surface
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            TrailRenderer tr = go.AddComponent<TrailRenderer>();
            tr.time = markLifetime;
            tr.minVertexDistance = minVertexDistance;
            tr.startWidth = markWidth;
            tr.endWidth = markWidth * 0.92f;
            tr.alignment = LineAlignment.TransformZ;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.emitting = false;
            tr.numCornerVertices = 2;
            tr.numCapVertices = 2;

            Gradient grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.05f, 0.05f, 0.07f), 0f),
                    new GradientColorKey(new Color(0.05f, 0.05f, 0.07f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.82f, 0f),
                    new GradientAlphaKey(0.65f, 0.65f),
                    new GradientAlphaKey(0f, 1f)
                }
            );
            tr.colorGradient = grad;

            if (skidMarkMaterial != null)
            {
                tr.sharedMaterial = skidMarkMaterial;
            }

            return tr;
        }
    }
}
