using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Drifty
{
    public enum RaceState
    {
        Countdown = 0,
        Racing = 1,
        Finished = 2
    }

    /// <summary>
    /// Runs one race: countdown, lap counting, live positions, finish order and the result that
    /// unlocks the next level. Also owns pause and scene navigation (retry / next / menu).
    /// </summary>
    [DefaultExecutionOrder(-90)]
    [DisallowMultipleComponent]
    public class RaceManager : MonoBehaviour
    {
        public static RaceManager Instance { get; private set; }

        [SerializeField] private int levelIndex;
        [SerializeField] private int laps = 3;
        [SerializeField] private float countdownSeconds = 3f;
        [Tooltip("Seconds after the player crosses the line before the results screen appears.")]
        [SerializeField] private float resultsDelay = 2.2f;
        [Tooltip("Testing aid: the AI drives the player's car.")]
        [SerializeField] private bool autopilotPlayer;

        private readonly List<Racer> _racers = new List<Racer>();
        private float _countdown;
        private int _lastTick = -1;
        private int _finishCount;

        public RaceState State { get; private set; } = RaceState.Countdown;
        public int LevelIndex => levelIndex;
        public int Laps => laps;
        public float RaceTime { get; private set; }
        public bool IsPaused { get; private set; }
        public bool CarsCanDrive => State != RaceState.Countdown;
        public Racer Player { get; private set; }

        /// <summary>Racers sorted by current race position (leader first).</summary>
        public IReadOnlyList<Racer> Racers => _racers;

        public bool ResultsReady { get; private set; }
        public int PlayerResultPosition { get; private set; }
        public bool UnlockedNextLevel { get; private set; }
        public bool HasNextLevel => levelIndex + 1 < LevelProgress.LevelCount;
        public bool CanPlayNextLevel => HasNextLevel && LevelProgress.IsUnlocked(levelIndex + 1);

        public event Action<RaceState> StateChanged;
        public event Action<int> CountdownTick;       // 3, 2, 1, then 0 for GO
        public event Action<Racer> RacerFinished;
        public event Action<Racer, int> RacerLapStarted;
        public event Action ResultsShown;

        public void Configure(int level, int lapCount)
        {
            levelIndex = level;
            laps = lapCount;
        }

        private void Awake()
        {
            Instance = this;
            Time.timeScale = 1f;
            _countdown = countdownSeconds;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Time.timeScale = 1f;
        }

        public void Register(Racer racer)
        {
            if (racer == null || _racers.Contains(racer)) return;

            _racers.Add(racer);
            racer.LapStarted += HandleLapStarted;
            if (racer.IsPlayer)
            {
                Player = racer;
                if (autopilotPlayer) EnableAutopilot(racer);
            }
        }

        private void Update()
        {
            switch (State)
            {
                case RaceState.Countdown:
                    _countdown -= Time.deltaTime;
                    int tick = Mathf.Max(0, Mathf.CeilToInt(_countdown));
                    if (tick != _lastTick)
                    {
                        _lastTick = tick;
                        CountdownTick?.Invoke(tick);
                    }
                    SortPositions();
                    if (_countdown <= 0f) SetState(RaceState.Racing);
                    break;

                case RaceState.Racing:
                case RaceState.Finished:
                    RaceTime += Time.deltaTime;
                    CheckFinishLine();
                    SortPositions();
                    break;
            }
        }

        private void HandleLapStarted(Racer racer, int lapIndex)
        {
            if (lapIndex >= 1 && lapIndex < laps)
            {
                RacerLapStarted?.Invoke(racer, lapIndex);
            }
        }

        private void CheckFinishLine()
        {
            RaceTrack track = RaceTrack.Instance;
            if (track == null) return;
            float raceDistance = laps * track.LapLength;

            foreach (Racer racer in _racers)
            {
                if (racer.Finished || racer.TotalProgress < raceDistance) continue;

                racer.MarkFinished(RaceTime, ++_finishCount);
                RacerFinished?.Invoke(racer);

                if (racer.IsPlayer)
                {
                    HandlePlayerFinished(racer);
                }
            }
        }

        private void HandlePlayerFinished(Racer player)
        {
            PlayerResultPosition = player.FinishOrder;
            UnlockedNextLevel = LevelProgress.RecordResult(levelIndex, PlayerResultPosition, RaceTime);
            EnableAutopilot(player);
            SetState(RaceState.Finished);
            StartCoroutine(ShowResultsAfterDelay());
        }

        private IEnumerator ShowResultsAfterDelay()
        {
            yield return new WaitForSeconds(resultsDelay);
            SortPositions();
            ResultsReady = true;
            ResultsShown?.Invoke();
        }

        private void SortPositions()
        {
            _racers.Sort(CompareRacers);
            for (int i = 0; i < _racers.Count; i++)
            {
                _racers[i].Position = i + 1;
            }
        }

        private static int CompareRacers(Racer a, Racer b)
        {
            if (a.Finished && b.Finished) return a.FinishOrder.CompareTo(b.FinishOrder);
            if (a.Finished) return -1;
            if (b.Finished) return 1;
            return b.TotalProgress.CompareTo(a.TotalProgress);
        }

        private static void EnableAutopilot(Racer racer)
        {
            if (racer.TryGetComponent(out PlayerDriver playerDriver)) playerDriver.enabled = false;
            BotDriver bot = racer.GetComponent<BotDriver>();
            if (bot == null) bot = racer.gameObject.AddComponent<BotDriver>();
            bot.Configure(0.75f, 0f, useRubberBanding: false);
            bot.enabled = true;
        }

        private void SetState(RaceState state)
        {
            if (State == state) return;
            if (state == RaceState.Racing)
            {
                foreach (Racer racer in _racers) racer.Car.RefreshCollisionRules();
            }
            State = state;
            StateChanged?.Invoke(state);
        }

        // =====================================================================
        // Pause & navigation
        // =====================================================================

        public void SetPaused(bool paused)
        {
            if (IsPaused == paused) return;
            IsPaused = paused;
            Time.timeScale = paused ? 0f : 1f;
            if (paused) AudioManager.Instance?.StopVehicleLoops();
        }

        public void Restart() => LoadScene(SceneManager.GetActiveScene().name);

        public void PlayNextLevel()
        {
            if (CanPlayNextLevel) LoadScene(LevelProgress.SceneName(levelIndex + 1));
        }

        public void QuitToMenu()
        {
            MainMenuUI.OpenLevelSelectOnStart = true;
            LoadScene(LevelProgress.MainMenuScene);
        }

        private void LoadScene(string sceneName)
        {
            Time.timeScale = 1f;
            AudioManager.Instance?.StopVehicleLoops();
            if (SceneTransitionManager.Instance != null)
            {
                SceneTransitionManager.Instance.LoadScene(sceneName);
            }
            else
            {
                SceneManager.LoadScene(sceneName);
            }
        }
    }
}
