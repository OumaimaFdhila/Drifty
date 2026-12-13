using UnityEngine;

namespace Drifty
{
    /// <summary>Speed boost strip on the road. Any car (player or bot) driving over it gets a boost.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public class BoostPad : MonoBehaviour
    {
        [SerializeField] private float duration = 1.3f;
        [SerializeField] private float bonusSpeed = 10f;

        private void Reset()
        {
            GetComponent<BoxCollider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            CarController car = other.GetComponentInParent<CarController>();
            if (car == null || car.IsDoomed) return;

            car.ApplySpeedBoost(duration, bonusSpeed);
            if (car.Racer != null && car.Racer.IsPlayer) HapticManager.Vibrate(30, 180);
        }
    }
}
