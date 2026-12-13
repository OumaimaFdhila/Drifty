using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Drifty
{
    /// <summary>
    /// Settings modal shared by the main menu and the race pause screen:
    /// music, SFX, vibration and graphics quality (all persisted by their managers).
    /// </summary>
    public class SettingsPanel : MonoBehaviour
    {
        private static readonly string[] QualityLabels = { "AUTO", "LOW", "MED", "HIGH" };

        private CanvasGroup _group;
        private RectTransform _card;
        private Button _musicToggle;
        private Slider _musicSlider;
        private Button _sfxToggle;
        private Slider _sfxSlider;
        private Button _vibrationToggle;
        private Button[] _qualityButtons;

        public bool IsOpen => gameObject.activeSelf;

        public event Action Closed;
        public event Action QuitRequested;

        /// <summary>Builds the modal under a canvas. 'quitLabel' adds a second button (e.g. "MAIN MENU") when not null.</summary>
        public static SettingsPanel Create(Transform canvas, Sprite buttonSprite, string quitLabel = null)
        {
            RectTransform root = UIFactory.FullScreen("SettingsModal", canvas);
            SettingsPanel panel = root.gameObject.AddComponent<SettingsPanel>();
            panel.Build(buttonSprite, quitLabel);
            root.gameObject.SetActive(false);
            return panel;
        }

        private void Build(Sprite buttonSprite, string quitLabel)
        {
            _group = gameObject.AddComponent<CanvasGroup>();
            Image dim = gameObject.AddComponent<Image>();
            dim.color = UIFactory.DimColor;

            _card = UIFactory.Card("SettingsCard", transform, new Vector2(880f, 1140f)).rectTransform;
            Vector2 top = new Vector2(0.5f, 1f);

            UIFactory.Text("Title", _card, "SETTINGS", 64, TextAnchor.MiddleCenter, UIFactory.Gold, top, new Vector2(0f, -86f), new Vector2(740f, 90f));

            _musicToggle = ToggleRow("MUSIC", -210f, () => AudioManager.Instance?.ToggleMusic());
            _musicSlider = UIFactory.Slider("MusicSlider", _card, new Vector2(0f, -295f), new Vector2(700f, 44f));
            _musicSlider.onValueChanged.AddListener(v => AudioManager.Instance?.SetMusicVolume(v));

            _sfxToggle = ToggleRow("SFX & ENGINE", -415f, () => AudioManager.Instance?.ToggleSfx());
            _sfxSlider = UIFactory.Slider("SfxSlider", _card, new Vector2(0f, -500f), new Vector2(700f, 44f));
            _sfxSlider.onValueChanged.AddListener(v => AudioManager.Instance?.SetSfxVolume(v));

            _vibrationToggle = ToggleRow("VIBRATION", -595f, () =>
            {
                HapticManager.Toggle();
                if (HapticManager.IsEnabled) HapticManager.VibrateCurbBump();
            });

            UIFactory.Text("GfxLbl", _card, "GRAPHICS QUALITY", 38, TextAnchor.MiddleCenter, Color.white, top, new Vector2(0f, -705f), new Vector2(700f, 60f));
            _qualityButtons = new Button[QualityLabels.Length];
            for (int i = 0; i < QualityLabels.Length; i++)
            {
                int tier = i;
                Button b = UIFactory.SolidButton("Quality_" + QualityLabels[i], _card, QualityLabels[i], 30, UIFactory.ButtonBlue,
                    new Vector2(162f, 84f), top, new Vector2(-270f + i * 180f, -798f));
                b.onClick.AddListener(() =>
                {
                    AudioManager.Instance?.PlayUiClick();
                    MobileQualityManager.Instance?.ApplyQualityTier((MobileQualityTier)tier);
                    Refresh();
                });
                _qualityButtons[i] = b;
            }

            bool hasQuit = !string.IsNullOrEmpty(quitLabel);
            Button done = UIFactory.SpriteButton("DoneBtn", _card, buttonSprite, "DONE", 44, new Vector2(460f, 124f),
                new Vector2(0.5f, 0f), new Vector2(0f, hasQuit ? 160f : 105f));
            done.onClick.AddListener(Close);

            if (hasQuit)
            {
                Button quit = UIFactory.SolidButton("QuitBtn", _card, quitLabel, 32, UIFactory.ButtonBlue, new Vector2(360f, 76f),
                    new Vector2(0.5f, 0f), new Vector2(0f, 54f));
                quit.onClick.AddListener(() =>
                {
                    AudioManager.Instance?.PlayUiClick();
                    QuitRequested?.Invoke();
                });
            }
        }

        private Button ToggleRow(string label, float y, Action onToggle)
        {
            Vector2 top = new Vector2(0.5f, 1f);
            UIFactory.Text(label + "Lbl", _card, label, 38, TextAnchor.MiddleLeft, Color.white, top, new Vector2(-170f, y), new Vector2(360f, 60f));
            Button toggle = UIFactory.SolidButton(label + "Toggle", _card, "ON", 34, UIFactory.OnColor, new Vector2(180f, 70f), top, new Vector2(240f, y));
            toggle.onClick.AddListener(() =>
            {
                onToggle();
                AudioManager.Instance?.PlayUiClick();
                Refresh();
            });
            return toggle;
        }

        public void Open()
        {
            AudioManager.Instance?.PlayUiClick();
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            Refresh();
            StopAllCoroutines();
            StartCoroutine(Animate(true));
        }

        public void Close()
        {
            if (!IsOpen) return;
            AudioManager.Instance?.PlayUiClick();
            StopAllCoroutines();
            StartCoroutine(Animate(false));
        }

        private IEnumerator Animate(bool opening)
        {
            float elapsed = 0f;
            const float duration = 0.2f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = 1f - Mathf.Pow(1f - Mathf.Clamp01(elapsed / duration), 3f);
                float v = opening ? t : 1f - t;
                _group.alpha = v;
                float s = Mathf.Lerp(0.88f, 1f, v);
                _card.localScale = new Vector3(s, s, 1f);
                yield return null;
            }

            if (!opening)
            {
                gameObject.SetActive(false);
                Closed?.Invoke();
            }
        }

        private void Refresh()
        {
            AudioManager audio = AudioManager.Instance;
            if (audio != null)
            {
                SetToggle(_musicToggle, !audio.IsMusicMuted);
                SetToggle(_sfxToggle, !audio.IsSfxMuted);
                _musicSlider.SetValueWithoutNotify(audio.MusicVolume);
                _sfxSlider.SetValueWithoutNotify(audio.SfxVolume);
            }
            SetToggle(_vibrationToggle, HapticManager.IsEnabled);

            MobileQualityTier selected = MobileQualityManager.Instance != null ? MobileQualityManager.Instance.SelectedTier : MobileQualityTier.Auto;
            for (int i = 0; i < _qualityButtons.Length; i++)
            {
                bool active = i == (int)selected;
                _qualityButtons[i].image.color = active ? new Color(1f, 0.56f, 0.12f) : new Color(0.16f, 0.22f, 0.36f);
                _qualityButtons[i].GetComponentInChildren<Text>().color = active ? Color.white : new Color(0.76f, 0.84f, 0.96f);
            }
        }

        private static void SetToggle(Button button, bool on)
        {
            button.image.color = on ? UIFactory.OnColor : UIFactory.OffColor;
            button.GetComponentInChildren<Text>().text = on ? "ON" : "OFF";
        }
    }
}
