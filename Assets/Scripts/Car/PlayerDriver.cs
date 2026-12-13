using UnityEngine;
using UnityEngine.InputSystem;

namespace Drifty
{
    /// <summary>Feeds the on-screen steering wheel (or A/D, arrow keys) into the player's car.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CarController))]
    public class PlayerDriver : MonoBehaviour
    {
        private CarController _car;
        private SteeringWheelUI _wheel;

        private void Awake()
        {
            _car = GetComponent<CarController>();
        }

        private void Start()
        {
            _wheel = FindAnyObjectByType<SteeringWheelUI>();
        }

        private void Update()
        {
            _car.SteerInput = _wheel != null ? _wheel.SteeringInput : ReadKeyboard();
        }

        private static float ReadKeyboard()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return 0f;
            float steer = 0f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steer -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steer += 1f;
            return steer;
        }
    }
}
