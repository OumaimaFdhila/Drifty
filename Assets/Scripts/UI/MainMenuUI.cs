using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Drifty
{
    /// <summary>
    /// Main menu scene UI: title screen (PLAY + settings) and the level select grid.
    /// Built in code at Awake; only the sprites are assigned in the scene.
    /// </summary>
    [DisallowMultipleComponent]
    public class MainMenuUI : MonoBehaviour
    {
        /// <summary>Set before loading the menu to jump straight to level select (e.g. after a race).</summary>
        public static bool OpenLevelSelectOnStart;

        [Header("Arcade UI Sprites")]
        [SerializeField] private Sprite mainMenuBackground;
        [SerializeField] private Sprite logoSprite;
        [SerializeField] private Sprite playButtonSprite;
        [SerializeField] private Sprite settingsIconSprite;

        [Header("Transitions")]
        [SerializeField] private float panelSlideDuration = 0.35f;
        [SerializeField] private float launchZoomScale = 1.18f;

        private RectTransform _background;
        private CanvasGroup _titleGroup;
        private RectTransform _logo;
        private RectTransform _playButton;
        private Vector2 _logoRest;
        private Vector2 _playRest;
        private CanvasGroup _levelSelectGroup;
        private RectTransform _levelSelectContent;
        private SettingsPanel _settings;
        private bool _busy;

        private void Awake()
        {
            BuildBackground();
            BuildTitleScreen();
            BuildLevelSelect();
            _settings = SettingsPanel.Create(transform, playButtonSprite);
        }

        private void Start()
        {
            Time.timeScale = 1f;
            AudioManager.Instance?.StopVehicleLoops();

            bool showLevels = OpenLevelSelectOnStart;
            OpenLevelSelectOnStart = false;
            SetTitleVisible(!showLevels);
            SetLevelSelectVisible(showLevels);
        }

        private void Update()
        {
            if (_busy || !_titleGroup.gameObject.activeSelf) return;

            float t = Time.unscaledTime;
            _logo.anchoredPosition = _logoRest + new Vector2(0f, Mathf.Sin(t * 2.2f) * 10f);
            float pulse = 1f + Mathf.Sin(t * 3.4f) * 0.03f;
            _playButton.localScale = new Vector3(pulse, pulse, 1f);
        }

        // =====================================================================
        // Building
        // =====================================================================

        private void BuildBackground()
        {
            // Full-bleed key art. EnvelopeParent crops the extra sky on any screen aspect.
            _background = UIFactory.FullScreen("MenuBackground", transform);
            Image bg = _background.gameObject.AddComponent<Image>();
            bg.sprite = mainMenuBackground;
            bg.raycastTarget = false;
            AspectRatioFitter fitter = _background.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = 1080f / 1920f;
        }

        private void BuildTitleScreen()
        {
            RectTransform root = UIFactory.FullScreen("TitleScreen", transform);
            _titleGroup = root.gameObject.AddComponent<CanvasGroup>();
            Vector2 top = new Vector2(0.5f, 1f);

            Image logo = UIFactory.Image("DriftyLogo", root, Color.white, logoSprite);
            logo.preserveAspect = true;
            _logo = logo.rectTransform;
            _logoRest = new Vector2(0f, -290f);
            UIFactory.Place(_logo, top, _logoRest, new Vector2(780f, 225f));

            int trophies = LevelProgress.TrophyCount;
            string badge = trophies > 0 ? $"TROPHIES  {trophies}/{LevelProgress.LevelCount}" : "10 LEVELS  -  RACE TO THE TOP";
            UIFactory.Text("TrophyBadge", root, badge, 38, TextAnchor.MiddleCenter, Color.white, top, new Vector2(0f, -430f), new Vector2(800f, 64f));

            Button play = UIFactory.SpriteButton("PlayButton", root, playButtonSprite, "PLAY", 58, new Vector2(540f, 152f),
                new Vector2(0.5f, 0f), new Vector2(0f, 240f));
            _playButton = (RectTransform)play.transform;
            _playRest = _playButton.anchoredPosition;
            play.onClick.AddListener(OnPlayClicked);

            Button settings = UIFactory.IconButton("SettingsBtn", root, settingsIconSprite, new Vector2(124f, 124f), Vector2.one, new Vector2(-96f, -104f));
            settings.onClick.AddListener(() => _settings.Open());
        }

        private void BuildLevelSelect()
        {
            RectTransform root = UIFactory.FullScreen("LevelSelect", transform);
            _levelSelectGroup = root.gameObject.AddComponent<CanvasGroup>();
            Image dim = root.gameObject.AddComponent<Image>();
            dim.color = new Color(0.04f, 0.07f, 0.16f, 0.72f);

            Vector2 top = new Vector2(0.5f, 1f);
            UIFactory.Text("Title", root, "SELECT LEVEL", 72, TextAnchor.MiddleCenter, UIFactory.Gold, top, new Vector2(0f, -120f), new Vector2(900f, 100f));
            UIFactory.Text("Trophies", root, $"TROPHIES  {LevelProgress.TrophyCount}/{LevelProgress.LevelCount}   -   PODIUM UNLOCKS THE NEXT LEVEL",
                30, TextAnchor.MiddleCenter, new Color(0.8f, 0.9f, 1f), top, new Vector2(0f, -195f), new Vector2(1000f, 50f));

            Button back = UIFactory.SolidButton("BackBtn", root, "BACK", 34, UIFactory.ButtonBlue, new Vector2(180f, 84f), new Vector2(0f, 1f), new Vector2(120f, -120f));
            back.onClick.AddListener(OnBackClicked);

            Button settings = UIFactory.IconButton("SettingsBtn", root, settingsIconSprite, new Vector2(104f, 104f), Vector2.one, new Vector2(-90f, -120f));
            settings.onClick.AddListener(() => _settings.Open());

            // Scrollable grid so it fits any screen height
            RectTransform viewport = UIFactory.FullScreen("Viewport", root);
            viewport.offsetMin = new Vector2(0f, 40f);
            viewport.offsetMax = new Vector2(0f, -250f);
            viewport.gameObject.AddComponent<RectMask2D>();
            Image hit = viewport.gameObject.AddComponent<Image>();
            hit.color = Color.clear;

            _levelSelectContent = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            _levelSelectContent.SetParent(viewport, false);
            _levelSelectContent.anchorMin = new Vector2(0f, 1f);
            _levelSelectContent.anchorMax = new Vector2(1f, 1f);
            _levelSelectContent.pivot = new Vector2(0.5f, 1f);

            const float cardWidth = 470f;
            const float cardHeight = 300f;
            const float gap = 30f;
            int rows = Mathf.CeilToInt(LevelProgress.LevelCount / 2f);
            _levelSelectContent.sizeDelta = new Vector2(0f, rows * (cardHeight + gap) + gap);

            for (int i = 0; i < LevelProgress.LevelCount; i++)
            {
                int col = i % 2;
                int row = i / 2;
                Vector2 pos = new Vector2((col == 0 ? -1f : 1f) * (cardWidth + gap) * 0.5f, -gap - row * (cardHeight + gap) - cardHeight * 0.5f);
                BuildLevelCard(i, pos, new Vector2(cardWidth, cardHeight));
            }

            ScrollRect scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = _levelSelectContent;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.scrollSensitivity = 30f;
        }

        private void BuildLevelCard(int index, Vector2 position, Vector2 size)
        {
            LevelDesign level = LevelCatalog.Get(index);
            bool unlocked = LevelProgress.IsUnlocked(index);
            int best = LevelProgress.BestPosition(index);

            var go = new GameObject($"Level{index + 1:00}Card", typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
            go.transform.SetParent(_levelSelectContent, false);
            var rt = (RectTransform)go.transform;
            UIFactory.Place(rt, new Vector2(0.5f, 1f), position, size);

            Color accent = level.UiColor;
            go.GetComponent<Image>().color = Color.Lerp(accent, new Color(0.06f, 0.09f, 0.18f), 0.45f);
            var outline = go.GetComponent<Outline>();
            outline.effectColor = Color.Lerp(accent, Color.white, 0.35f);
            outline.effectDistance = new Vector2(5f, -5f);

            // Track map thumbnail baked by the level baker
            var mapGo = new GameObject("Map", typeof(RectTransform), typeof(RawImage));
            mapGo.transform.SetParent(rt, false);
            RawImage map = mapGo.GetComponent<RawImage>();
            map.texture = Resources.Load<Texture2D>("LevelMaps/" + LevelProgress.SceneName(index));
            map.raycastTarget = false;
            UIFactory.Place(map.rectTransform, new Vector2(0f, 0.5f), new Vector2(130f, 0f), new Vector2(230f, 230f));

            Vector2 right = new Vector2(1f, 1f);
            UIFactory.Text("Number", rt, $"{index + 1:00}", 76, TextAnchor.UpperRight, unlocked ? Color.white : new Color(0.6f, 0.65f, 0.75f),
                right, new Vector2(-125f, -60f), new Vector2(200f, 90f));

            Button button = go.GetComponent<Button>();
            if (unlocked)
            {
                UIFactory.Text("Name", rt, level.Name.ToUpperInvariant(), 30, TextAnchor.MiddleRight, UIFactory.Gold, right, new Vector2(-145f, -140f), new Vector2(240f, 50f));
                UIFactory.Text("Info", rt, $"{level.Laps} LAPS  -  {level.BotCount + 1} CARS", 24, TextAnchor.MiddleRight, new Color(0.82f, 0.9f, 1f), right, new Vector2(-145f, -185f), new Vector2(240f, 40f));

                string result = best > 0 ? "BEST  " + LevelProgress.Ordinal(best) : "NEW";
                Color resultColor = best > 0 ? LevelProgress.PositionColor(best) : new Color(0.6f, 1f, 0.7f);
                UIFactory.Text("Best", rt, result, 32, TextAnchor.MiddleRight, resultColor, right, new Vector2(-145f, -240f), new Vector2(240f, 50f));
                button.onClick.AddListener(() => OnLevelClicked(index));
            }
            else
            {
                // Locked: dimmed card, just the number, the map silhouette and how to unlock it.
                button.interactable = false;
                go.GetComponent<Image>().color = new Color(0.07f, 0.09f, 0.15f, 0.95f);
                map.color = new Color(1f, 1f, 1f, 0.25f);
                UIFactory.Text("LockText", rt, "LOCKED", 40, TextAnchor.MiddleRight, new Color(0.85f, 0.88f, 0.95f),
                    right, new Vector2(-145f, -160f), new Vector2(240f, 56f));
                UIFactory.Text("LockHint", rt, $"TOP 3 ON LEVEL {index:00}", 24, TextAnchor.MiddleRight, new Color(0.7f, 0.78f, 0.9f),
                    right, new Vector2(-150f, -215f), new Vector2(260f, 40f));
            }
        }

        // =====================================================================
        // Flow
        // =====================================================================

        private void OnPlayClicked()
        {
            if (_busy) return;
            AudioManager.Instance?.PlayUiClick();
            StartCoroutine(SwapPanels(toLevels: true));
        }

        private void OnBackClicked()
        {
            if (_busy) return;
            AudioManager.Instance?.PlayUiClick();
            StartCoroutine(SwapPanels(toLevels: false));
        }

        private void OnLevelClicked(int index)
        {
            if (_busy) return;
            AudioManager.Instance?.PlayUiClick();
            StartCoroutine(LaunchLevel(index));
        }

        private IEnumerator SwapPanels(bool toLevels)
        {
            _busy = true;
            CanvasGroup from = toLevels ? _titleGroup : _levelSelectGroup;
            CanvasGroup to = toLevels ? _levelSelectGroup : _titleGroup;
            from.interactable = false;

            to.gameObject.SetActive(true);
            to.alpha = 0f;
            to.interactable = false;

            float elapsed = 0f;
            while (elapsed < panelSlideDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = 1f - Mathf.Pow(1f - Mathf.Clamp01(elapsed / panelSlideDuration), 3f);
                from.alpha = 1f - t;
                to.alpha = t;
                if (toLevels)
                {
                    _logo.anchoredPosition = _logoRest + new Vector2(0f, t * 240f);
                    _playButton.anchoredPosition = _playRest - new Vector2(0f, t * 280f);
                }
                else
                {
                    _logo.anchoredPosition = _logoRest + new Vector2(0f, (1f - t) * 240f);
                    _playButton.anchoredPosition = _playRest - new Vector2(0f, (1f - t) * 280f);
                }
                yield return null;
            }

            SetTitleVisible(!toLevels);
            SetLevelSelectVisible(toLevels);
            _busy = false;
        }

        private IEnumerator LaunchLevel(int index)
        {
            _busy = true;
            _levelSelectGroup.interactable = false;

            float elapsed = 0f;
            const float duration = 0.3f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = 1f - Mathf.Pow(1f - Mathf.Clamp01(elapsed / duration), 3f);
                float s = Mathf.Lerp(1f, launchZoomScale, t);
                _background.localScale = new Vector3(s, s, 1f);
                _levelSelectGroup.alpha = 1f - t;
                yield return null;
            }

            string scene = LevelProgress.SceneName(index);
            if (SceneTransitionManager.Instance != null) SceneTransitionManager.Instance.LoadScene(scene);
            else SceneManager.LoadScene(scene);
        }

        private void SetTitleVisible(bool visible)
        {
            _titleGroup.gameObject.SetActive(visible);
            _titleGroup.alpha = visible ? 1f : 0f;
            _titleGroup.interactable = visible;
            _titleGroup.blocksRaycasts = visible;
            if (visible)
            {
                _logo.anchoredPosition = _logoRest;
                _playButton.anchoredPosition = _playRest;
            }
        }

        private void SetLevelSelectVisible(bool visible)
        {
            _levelSelectGroup.gameObject.SetActive(visible);
            _levelSelectGroup.alpha = visible ? 1f : 0f;
            _levelSelectGroup.interactable = visible;
            _levelSelectGroup.blocksRaycasts = visible;
        }
    }
}
