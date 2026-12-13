using System;
using UnityEngine;

namespace Drifty
{
    /// <summary>
    /// Race identity and progress of one car (player or bot): where it is on the track,
    /// which lap it is on, and where it is safe to respawn it.
    /// </summary>
    [DisallowMultipleComponent]
    public class Racer : MonoBehaviour
    {
        [SerializeField] private string displayName = "Racer";
        [SerializeField] private bool isPlayer;

        private TrackHint _hint = TrackHint.Unknown;
        private TrackSample _sample;
        private bool _initialized;

        public string DisplayName => displayName;
        public bool IsPlayer => isPlayer;
        public CarController Car { get; private set; }

        public TrackHint Hint => _hint;
        public TrackSample Sample => _sample;
        public bool HasSample { get; private set; }

        /// <summary>-1 while behind the start line on the grid, 0 during lap 1, 1 during lap 2...</summary>
        public int LapIndex { get; private set; } = -1;
        public float LapDistance { get; private set; }
        public float SafeLapDistance { get; private set; }
        public float TotalProgress => LapIndex * LapLength + LapDistance;

        public bool Finished { get; private set; }
        public float FinishTime { get; private set; }
        public int FinishOrder { get; private set; }
        public int Position { get; set; } = 1;

        /// <summary>Raised when the car crosses the start line. Argument is the new LapIndex.</summary>
        public event Action<Racer, int> LapStarted;

        private static float LapLength => RaceTrack.Instance != null ? RaceTrack.Instance.LapLength : 1f;

        public void Configure(string racerName, bool player)
        {
            displayName = racerName;
            isPlayer = player;
        }

        private void Awake()
        {
            Car = GetComponent<CarController>();
        }

        private void Start()
        {
            RaceManager.Instance?.Register(this);
            UpdateTracking(transform.position);
        }

        /// <summary>Locates the car on the track and updates lap progress. Called by CarController each physics step.</summary>
        public void UpdateTracking(Vector3 position)
        {
            RaceTrack track = RaceTrack.Instance;
            if (track == null || !track.Locate(position, ref _hint, out TrackSample sample))
            {
                return;
            }

            _sample = sample;
            HasSample = true;
            float lapLength = track.LapLength;
            float newDistance = sample.lapDistance;

            if (!_initialized)
            {
                _initialized = true;
                LapDistance = newDistance;
                LapIndex = newDistance > lapLength * 0.5f ? -1 : 0;
                SafeLapDistance = newDistance;
                return;
            }

            float delta = newDistance - LapDistance;
            if (delta < -lapLength * 0.5f)
            {
                LapIndex++;
                LapDistance = newDistance;
                LapStarted?.Invoke(this, LapIndex);
            }
            else
            {
                if (delta > lapLength * 0.5f) LapIndex--;
                LapDistance = newDistance;
            }

            bool settledOnRoad = sample.overDeck && Mathf.Abs(position.y - sample.surfaceY) < 1.2f && Car != null && Car.IsGrounded;
            if (settledOnRoad)
            {
                // Falling off a shortcut sends you back to where the shortcut started.
                SafeLapDistance = sample.IsBranch ? track.GetBranch(sample.path - 1).joinStartDistance : sample.lapDistance;
            }
        }

        /// <summary>Re-anchors tracking after the car was teleported onto the main loop.</summary>
        public void OnRespawned(float lapDistance)
        {
            RaceTrack track = RaceTrack.Instance;
            if (track == null) return;

            _hint = new TrackHint { path = 0, index = track.Main.IndexAtDistance(lapDistance) };
            SafeLapDistance = lapDistance;
            UpdateTracking(transform.position);
        }

        public void MarkFinished(float raceTime, int finishOrder)
        {
            if (Finished) return;
            Finished = true;
            FinishTime = raceTime;
            FinishOrder = finishOrder;
        }
    }
}
