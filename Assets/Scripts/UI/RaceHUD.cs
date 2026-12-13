using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Drifty
{
    /// <summary>
    /// In-race UI: position, lap and time, countdown, banners (lap / boost / finish), drift charge bar,
    /// live minimap, pause (settings) and the results screen. Built in code at Awake.
    /// </summary>
    [DisallowMultipleComponent]
    public class RaceHUD : MonoBehaviour
    {
        private static readonly Color[] BotColors =
        {
            new Color(1f, 0.32f, 0.28f), new Color(1f, 0.62f, 0.16f), new Color(0.98f, 0.9f, 0.2f),
            new Color(0.35f, 0.9f, 0.4f), new Color(0.3f, 0.82f, 1f), new Color(0.72f, 0.45f, 1f), new Color(1f, 0.45f, 0.8f)
        };

        private static readonly Color[] TierColors =
        {
            new Color(0.55f, 0.75f, 1f), new Color(0.3f, 0.7f, 1f), new Color(1f, 0.58f, 0.15f), new Color(0.86f, 0.4f, 1f)
        };

        [SerializeField] private Sprite buttonSprite;
        [SerializeField] private Sprite pauseIconSprite;
        [SerializeField] private GameObject steeringWheel;

        private RaceManager _race;
        private CarController _playerCar;

        private CanvasGroup _hud;
        private Text _position;
        private Text _positionOf;
        private Text _lap;
        private Text _time;
        private Text _countdown;
        private Text _banner;
        private Text _wrongWay;
        private RectTransform _driftBar;
        private Image _driftFill;
        private Text _driftLabel;
        private RectTransform _minimapArea;
        private readonly List<(Racer racer, RectTransform dot)> _dots = new List<(Racer, RectTransform)>();
        private SettingsPanel _settings;
        private Coroutine _bannerRoutine;
        private readonly List<(Racer racer, Text position, Text time)> _resultRows = new List<(Racer, Text, Text)>();

        public void Configure(Sprite button, Sprite pauseIcon, GameObject wheel)
        {
            buttonSprite = button;
            pauseIconSprite = pauseIcon;
            steeringWheel = wheel;
        }

        private void Awake()
        {
            BuildHud();
            _settings = SettingsPanel.Create(transform, buttonSprite, "MAIN MENU");
            _settings.Closed += () => _race?.SetPaused(false);
            _settings.QuitRequested += () => _race?.QuitToMenu();
        }

        private void Start()
        {
            _race = RaceManager.Instance;
            if (_race != null)
            {
                _race.CountdownTick += OnCountdownTick;
                _race.RacerLapStarted += OnLapStarted;
                _race.RacerFinished += OnRacerFinished;
                _race.ResultsShown += ShowResults;
            }
        }

        private void OnDestroy()
        {
            if (_race != null)
            {
                _race.CountdownTick -= OnCountdownTick;
                _race.RacerLapStarted -= OnLapStarted;
                _race.RacerFinished -= OnRacerFinished;
                _race.ResultsShown -= ShowResults;
            }
            if (_playerCar != null) _playerCar.DriftBoosted -= OnDriftBoosted;
        }

        private void Update()
        {
            if (_race == null) return;

            if (_playerCar == null && _race.Player != null)
            {
                _playerCar = _race.Player.Car;
                _playerCar.DriftBoosted += OnDriftBoosted;
                BuildMinimapDots();
            }

            RefreshStats();
            RefreshDriftBar();
            RefreshMinimap();
            RefreshResults();
        }

        /// <summary>Bots keep racing behind the results screen; fill in their times as they cross the line.</summary>
        private void RefreshResults()
        {
            foreach (var row in _resultRows)
            {
                row.position.text = LevelProgress.Ordinal(row.racer.Position);
                row.position.color = LevelProgress.PositionColor(row.racer.Position);
                row.time.text = row.racer.Finished ? FormatTime(row.racer.FinishTime) : "RACING";
            }
        }

        // =====================================================================
        // Building
        // =====================================================================

        private void BuildHud()
        {
            RectTransform root = UIFactory.FullScreen("HUD", transform);
            root.SetAsFirstSibling();
            _hud = root.gameObject.AddComponent<CanvasGroup>();
            _hud.blocksRaycasts = false;

            Vector2 topLeft = new Vector2(0f, 1f);
            Vector2 top = new Vector2(0.5f, 1f);
            Vector2 center = new Vector2(0.5f, 0.5f);

            _position = UIFactory.Text("Position", root, "-", 104, TextAnchor.MiddleCenter, Color.white, topLeft, new Vector2(170f, -110f), new Vector2(300f, 120f));
            _positionOf = UIFactory.Text("PositionOf", root, "", 34, TextAnchor.MiddleCenter, new Color(0.85f, 0.92f, 1f), topLeft, new Vector2(170f, -185f), new Vector2(300f, 50f));
            _lap = UIFactory.Text("Lap", root, "LAP 1/3", 54, TextAnchor.MiddleCenter, Color.white, top, new Vector2(0f, -95f), new Vector2(500f, 70f));
            _time = UIFactory.Text("Time", root, "0:00.00", 40, TextAnchor.MiddleCenter, new Color(0.85f, 0.92f, 1f), top, new Vector2(0f, -155f), new Vector2(500f, 56f));

            _countdown = UIFactory.Text("Countdown", root, "", 260, TextAnchor.MiddleCenter, UIFactory.Gold, center, new Vector2(0f, 220f), new Vector2(900f, 320f));
            _banner = UIFactory.Text("Banner", root, "", 72, TextAnchor.MiddleCenter, Color.white, center, new Vector2(0f, 430f), new Vector2(1000f, 110f));
            _banner.gameObject.SetActive(false);
            _wrongWay = UIFactory.Text("WrongWay", root, "WRONG WAY!", 70, TextAnchor.MiddleCenter, new Color(1f, 0.3f, 0.25f), center, new Vector2(0f, 560f), new Vector2(900f, 100f));
            _wrongWay.gameObject.SetActive(false);

            // Drift charge bar above the steering wheel
            Image barBg = UIFactory.Image("DriftBar", root, new Color(0.05f, 0.08f, 0.16f, 0.75f));
            _driftBar = barBg.rectTransform;
            UIFactory.Place(_driftBar, new Vector2(0.5f, 0f), new Vector2(0f, 430f), new Vector2(440f, 28f));
            _driftFill = UIFactory.Image("Fill", _driftBar, TierColors[1]);
            _driftFill.rectTransform.anchorMin = Vector2.zero;
            _driftFill.rectTransform.anchorMax = new Vector2(0f, 1f);
            _driftFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            _driftFill.rectTransform.offsetMin = Vector2.zero;
            _driftFill.rectTransform.offsetMax = Vector2.zero;
            for (int i = 1; i <= 2; i++)
            {
                Image tick = UIFactory.Image("Tick" + i, _driftBar, new Color(1f, 1f, 1f, 0.7f));
                tick.rectTransform.anchorMin = tick.rectTransform.anchorMax = new Vector2(i / 3f, 0.5f);
                tick.rectTransform.sizeDelta = new Vector2(4f, 28f);
            }
            _driftLabel = UIFactory.Text("Label", _driftBar, "DRIFT", 32, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 1f), new Vector2(0f, 30f), new Vector2(440f, 44f));
            _driftBar.gameObject.SetActive(false);

            // Minimap under the pause button
            Image mapBg = UIFactory.Image("Minimap", root, new Color(0.04f, 0.07f, 0.15f, 0.55f));
            UIFactory.Place(mapBg.rectTransform, Vector2.one, new Vector2(-165f, -345f), new Vector2(280f, 280f));
            var mapGo = new GameObject("Map", typeof(RectTransform), typeof(RawImage));
            mapGo.transform.SetParent(mapBg.transform, false);
            RawImage map = mapGo.GetComponent<RawImage>();
            map.raycastTarget = false;
            map.texture = RaceTrack.Instance != null ? RaceTrack.Instance.MapTexture : null;
            _minimapArea = map.rectTransform;
            UIFactory.Stretch(_minimapArea, new Vector2(10f, 10f), new Vector2(-10f, -10f));

            Button pause = UIFactory.IconButton("PauseBtn", transform, pauseIconSprite, new Vector2(104f, 104f), Vector2.one, new Vector2(-84f, -92f));
            pause.onClick.AddListener(OnPauseClicked);
        }

        private void BuildMinimapDots()
        {
            int botIndex = 0;
            foreach (Racer racer in _race.Racers)
            {
                bool player = racer.IsPlayer;
                Color color = player ? Color.white : BotColors[botIndex++ % BotColors.Length];
                Image dot = UIFactory.Image(racer.DisplayName + "Dot", _minimapArea, color);
                dot.rectTransform.sizeDelta = player ? new Vector2(30f, 30f) : new Vector2(20f, 20f);
                Outline outline = dot.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0.05f, 0.08f, 0.14f, 1f);
                outline.effectDistance = new Vector2(2f, -2f);
                _dots.Add((racer, dot.rectTransform));
            }
            foreach (var entry in _dots)
            {
                if (entry.racer.IsPlayer) entry.dot.SetAsLastSibling();
            }
        }

        // =====================================================================
        // Live refresh
        // =====================================================================

        private void RefreshStats()
        {
            Racer player = _race.Player;
            if (player == null) return;

            int position = player.Position;
            _position.text = LevelProgress.Ordinal(position);
            _position.color = LevelProgress.PositionColor(position);
            _positionOf.text = "OF " + _race.Racers.Count;

            int lap = Mathf.Clamp(player.LapIndex + 1, 1, _race.Laps);
            _lap.text = $"LAP {lap}/{_race.Laps}";
            _time.text = FormatTime(player.Finished ? player.FinishTime : _race.RaceTime);

            bool wrongWay = _playerCar != null && _playerCar.IsWrongWay && _race.State == RaceState.Racing;
            _wrongWay.gameObject.SetActive(wrongWay && Mathf.Repeat(Time.unscaledTime, 0.6f) < 0.4f);
        }

        private void RefreshDriftBar()
        {
            bool show = _playerCar != null && _playerCar.DriftTime > 0.15f && _race.State == RaceState.Racing;
            if (_driftBar.gameObject.activeSelf != show) _driftBar.gameObject.SetActive(show);
            if (!show) return;

            int tier = _playerCar.DriftTier;
            _driftFill.rectTransform.anchorMax = new Vector2(_playerCar.DriftCharge, 1f);
            _driftFill.color = TierColors[tier];
            _driftLabel.text = tier == 0 ? "DRIFT" : tier == 1 ? "DRIFT  -  BOOST" : tier == 2 ? "DRIFT  -  SUPER" : "DRIFT  -  ULTRA!";
            _driftLabel.color = TierColors[tier];
        }

        private void RefreshMinimap()
        {
            RaceTrack track = RaceTrack.Instance;
            if (track == null) return;

            Vector2 size = _minimapArea.rect.size;
            foreach (var entry in _dots)
            {
                if (entry.racer == null) continue;
                Vector2 uv = track.WorldToMap(entry.racer.transform.position);
                entry.dot.anchorMin = entry.dot.anchorMax = Vector2.zero;
                entry.dot.anchoredPosition = new Vector2(uv.x * size.x, uv.y * size.y);
            }
        }

        // =====================================================================
        // Events
        // =====================================================================

        private void OnCountdownTick(int secondsLeft)
        {
            _countdown.gameObject.SetActive(true);
            _countdown.text = secondsLeft > 0 ? secondsLeft.ToString() : "GO!";
            _countdown.color = secondsLeft > 0 ? UIFactory.Gold : new Color(0.4f, 1f, 0.5f);
            StartCoroutine(UIFactory.Punch(_countdown.transform, 1.8f, 0.35f));
            AudioManager.Instance?.PlayUiClick();
            HapticManager.Vibrate(secondsLeft > 0 ? 20 : 60, secondsLeft > 0 ? 90 : 200);
            if (secondsLeft == 0) StartCoroutine(HideAfter(_countdown.gameObject, 0.8f));
        }

        private void OnLapStarted(Racer racer, int lapIndex)
        {
            if (!racer.IsPlayer) return;
            bool final = lapIndex == _race.Laps - 1;
            ShowBanner(final ? "FINAL LAP!" : $"LAP {lapIndex + 1}/{_race.Laps}", final ? new Color(1f, 0.45f, 0.3f) : Color.white);
        }

        private void OnRacerFinished(Racer racer)
        {
            if (!racer.IsPlayer) return;
            ShowBanner($"FINISH!  {LevelProgress.Ordinal(racer.FinishOrder)}", LevelProgress.PositionColor(racer.FinishOrder), 2f);
            if (steeringWheel != null) steeringWheel.SetActive(false);
            _driftBar.gameObject.SetActive(false);
        }

        private void OnDriftBoosted(int tier)
        {
            string label = tier >= 3 ? "ULTRA BOOST!" : tier == 2 ? "SUPER BOOST!" : "BOOST!";
            ShowBanner(label, TierColors[Mathf.Clamp(tier, 0, 3)], 0.9f);
        }

        private void OnPauseClicked()
        {
            if (_race == null || _race.ResultsReady || _settings.IsOpen) return;
            _race.SetPaused(true);
            _settings.Open();
        }

        private void ShowBanner(string text, Color color, float duration = 1.3f)
        {
            if (_bannerRoutine != null) StopCoroutine(_bannerRoutine);
            _bannerRoutine = StartCoroutine(BannerRoutine(text, color, duration));
        }

        private IEnumerator BannerRoutine(string text, Color color, float duration)
        {
            _banner.gameObject.SetActive(true);
            _banner.text = text;
            _banner.color = color;
            StartCoroutine(UIFactory.Punch(_banner.transform, 1.5f, 0.3f));
            yield return new WaitForSecondsRealtime(duration);

            float elapsed = 0f;
            while (elapsed < 0.25f)
            {
                elapsed += Time.unscaledDeltaTime;
                Color c = color;
                c.a = 1f - elapsed / 0.25f;
                _banner.color = c;
                yield return null;
            }
            _banner.gameObject.SetActive(false);
        }

        private static IEnumerator HideAfter(GameObject go, float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            go.SetActive(false);
        }

        // =====================================================================
        // Results
        // =====================================================================

        private void ShowResults()
        {
            _hud.alpha = 0.35f;
            if (steeringWheel != null) steeringWheel.SetActive(false);

            RectTransform root = UIFactory.FullScreen("Results", transform);
            CanvasGroup group = root.gameObject.AddComponent<CanvasGroup>();
            root.gameObject.AddComponent<Image>().color = new Color(0.03f, 0.06f, 0.12f, 0.8f);

            float cardHeight = 300f + _race.Racers.Count * 98f + 470f;
            RectTransform card = UIFactory.Card("ResultsCard", root, new Vector2(900f, cardHeight)).rectTransform;
            Vector2 top = new Vector2(0.5f, 1f);
            Vector2 bottom = new Vector2(0.5f, 0f);

            int position = _race.PlayerResultPosition;
            bool podium = position <= LevelProgress.PodiumPositions;
            string title = position == 1 ? "YOU WIN!" : podium ? LevelProgress.Ordinal(position) + " PLACE!" : "FINISHED " + LevelProgress.Ordinal(position);
            UIFactory.Text("Title", card, title, 86, TextAnchor.MiddleCenter, LevelProgress.PositionColor(position), top, new Vector2(0f, -100f), new Vector2(820f, 110f));

            string subtitle;
            if (_race.UnlockedNextLevel) subtitle = $"LEVEL {_race.LevelIndex + 2:00} UNLOCKED!";
            else if (!podium) subtitle = "FINISH TOP 3 TO UNLOCK THE NEXT LEVEL";
            else if (!_race.HasNextLevel) subtitle = "YOU BEAT THE FINAL LEVEL!";
            else subtitle = "TIME  " + FormatTime(_race.Player.FinishTime);
            UIFactory.Text("Subtitle", card, subtitle, 34, TextAnchor.MiddleCenter, podium ? new Color(0.5f, 1f, 0.6f) : new Color(1f, 0.7f, 0.5f),
                top, new Vector2(0f, -185f), new Vector2(820f, 50f));

            // Standings
            float y = -280f;
            foreach (Racer racer in _race.Racers)
            {
                Color rowColor = racer.IsPlayer ? new Color(1f, 0.85f, 0.25f, 0.28f) : new Color(1f, 1f, 1f, 0.06f);
                Image row = UIFactory.Image("Row_" + racer.DisplayName, card, rowColor);
                UIFactory.Place(row.rectTransform, top, new Vector2(0f, y), new Vector2(780f, 86f));

                Color textColor = racer.IsPlayer ? UIFactory.Gold : Color.white;
                Text positionText = UIFactory.Text("Pos", row.transform, LevelProgress.Ordinal(racer.Position), 40, TextAnchor.MiddleLeft, LevelProgress.PositionColor(racer.Position),
                    new Vector2(0f, 0.5f), new Vector2(90f, 0f), new Vector2(140f, 70f));
                UIFactory.Text("Name", row.transform, racer.IsPlayer ? "YOU" : racer.DisplayName.ToUpperInvariant(), 40, TextAnchor.MiddleLeft, textColor,
                    new Vector2(0f, 0.5f), new Vector2(340f, 0f), new Vector2(320f, 70f));
                Text timeText = UIFactory.Text("Time", row.transform, "", 36, TextAnchor.MiddleRight, textColor,
                    new Vector2(1f, 0.5f), new Vector2(-130f, 0f), new Vector2(220f, 70f));
                _resultRows.Add((racer, positionText, timeText));
                y -= 98f;
            }

            // Buttons
            float buttonY = 330f;
            if (_race.CanPlayNextLevel)
            {
                Button next = UIFactory.SpriteButton("NextBtn", card, buttonSprite, "NEXT LEVEL", 48, new Vector2(560f, 140f), bottom, new Vector2(0f, buttonY));
                next.onClick.AddListener(() => { AudioManager.Instance?.PlayUiClick(); _race.PlayNextLevel(); });
                buttonY -= 150f;
            }

            Button retry = UIFactory.SolidButton("RetryBtn", card, "RETRY", 42, new Color(0.95f, 0.45f, 0.18f),
                new Vector2(460f, 110f), bottom, new Vector2(0f, buttonY));
            retry.onClick.AddListener(() => { AudioManager.Instance?.PlayUiClick(); _race.Restart(); });

            Button menu = UIFactory.SolidButton("MenuBtn", card, "LEVELS", 36, UIFactory.ButtonBlue, new Vector2(360f, 90f), bottom, new Vector2(0f, buttonY - 125f));
            menu.onClick.AddListener(() => { AudioManager.Instance?.PlayUiClick(); _race.QuitToMenu(); });

            StartCoroutine(UIFactory.Fade(group, 0f, 1f, 0.35f));
            StartCoroutine(UIFactory.Punch(card, 0.85f, 0.35f));
        }

        private static string FormatTime(float seconds)
        {
            int minutes = Mathf.FloorToInt(seconds / 60f);
            float rest = seconds - minutes * 60f;
            return $"{minutes}:{rest:00.00}";
        }
    }
}
