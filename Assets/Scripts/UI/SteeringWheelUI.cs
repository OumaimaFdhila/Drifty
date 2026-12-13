using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Drifty
{
    /// <summary>
    /// Bottom-center mobile arcade steering wheel UI control.
    /// Dragging left/right turns the wheel and outputs SteeringInput in [-1, 1].
    /// Also supports A/D and Left/Right arrow keys in the Editor for quick testing.
    /// </summary>
    [DisallowMultipleComponent]
    public class SteeringWheelUI : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        [Header("References")]
        [SerializeField] private RectTransform wheelGraphic;

        [Header("Touch Feel")]
        [Tooltip("Horizontal drag distance (in reference pixels) for full steering lock.")]
        [SerializeField] private float maxDragDistance = 150f;
        [Tooltip("Maximum visual rotation of the steering wheel icon (degrees).")]
        [SerializeField] private float maxVisualAngle = 135f;
        [SerializeField] private float steerSmoothing = 18f;
        [SerializeField] private float returnToCenterSpeed = 12f;

        [Header("Editor Testing")]
        [SerializeField] private bool allowKeyboardInput = true;

        /// <summary>
        /// Normalized steering input: -1 = full left, 0 = straight, +1 = full right.
        /// </summary>
        public float SteeringInput { get; private set; }
        public bool IsHolding { get; private set; }

        private Vector2 _pointerDownPos;
        private float _targetTouchSteer;
        private float _visualAngle;
        private Canvas _parentCanvas;

        private void Awake()
        {
            if (wheelGraphic == null)
            {
                wheelGraphic = GetComponent<RectTransform>();
            }

            _parentCanvas = GetComponentInParent<Canvas>();
        }

        private void Update()
        {
            float targetInput = 0f;

            if (IsHolding)
            {
                targetInput = _targetTouchSteer;
            }
            else if (allowKeyboardInput && Keyboard.current != null)
            {
                float kb = 0f;
                if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed)
                {
                    kb -= 1f;
                }
                if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed)
                {
                    kb += 1f;
                }
                targetInput = kb;
            }

            float dt = Time.unscaledDeltaTime;
            float speed = Mathf.Abs(targetInput) > 0.001f ? steerSmoothing : returnToCenterSpeed;
            float factor = 1f - Mathf.Exp(-speed * dt);

            SteeringInput = Mathf.Lerp(SteeringInput, targetInput, factor);
            if (!IsHolding && Mathf.Abs(SteeringInput) < 0.005f)
            {
                SteeringInput = 0f;
            }

            if (wheelGraphic != null)
            {
                _visualAngle = -SteeringInput * maxVisualAngle;
                wheelGraphic.localRotation = Quaternion.Euler(0f, 0f, _visualAngle);
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            IsHolding = true;
            _pointerDownPos = eventData.position;
            UpdateTouchSteer(eventData.position);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!IsHolding)
            {
                return;
            }

            UpdateTouchSteer(eventData.position);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            IsHolding = false;
            _targetTouchSteer = 0f;
        }

        private void UpdateTouchSteer(Vector2 screenPosition)
        {
            float scale = (_parentCanvas != null && _parentCanvas.scaleFactor > 0.01f)
                ? _parentCanvas.scaleFactor
                : 1f;

            float deltaX = (screenPosition.x - _pointerDownPos.x) / scale;
            _targetTouchSteer = Mathf.Clamp(deltaX / Mathf.Max(20f, maxDragDistance), -1f, 1f);
        }
    }
}
