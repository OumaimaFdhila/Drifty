using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Drifty
{
    /// <summary>
    /// Lightweight persistent fade transition overlay between MainMenu and Gameplay scenes.
    /// Keeps memory minimal for 2GB RAM mobile devices while providing smooth scene transitions.
    /// </summary>
    [DisallowMultipleComponent]
    public class SceneTransitionManager : MonoBehaviour
    {
        public static SceneTransitionManager Instance { get; private set; }

        [SerializeField] private Color transitionColor = new Color(0.08f, 0.14f, 0.28f, 1f);
        [SerializeField] private float fadeOutDuration = 0.25f;
        [SerializeField] private float fadeInDuration = 0.30f;

        private CanvasGroup _overlayGroup;
        private bool _isTransitioning;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(transform.root.gameObject);
            BuildOverlay();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void LoadScene(string sceneName)
        {
            if (_isTransitioning || string.IsNullOrEmpty(sceneName))
            {
                return;
            }

            StartCoroutine(LoadSceneRoutine(sceneName));
        }

        private IEnumerator LoadSceneRoutine(string sceneName)
        {
            _isTransitioning = true;
            Time.timeScale = 1f;

            _overlayGroup.gameObject.SetActive(true);
            _overlayGroup.blocksRaycasts = true;

            yield return FadeOverlay(0f, 1f, fadeOutDuration);

            AsyncOperation op = SceneManager.LoadSceneAsync(sceneName);
            while (op != null && !op.isDone)
            {
                yield return null;
            }

            // Give the new scene one frame to initialize road & camera cleanly
            yield return null;

            yield return FadeOverlay(1f, 0f, fadeInDuration);

            _overlayGroup.blocksRaycasts = false;
            _overlayGroup.gameObject.SetActive(false);
            _isTransitioning = false;
        }

        private IEnumerator FadeOverlay(float from, float to, float duration)
        {
            float elapsed = 0f;
            float dur = Mathf.Max(0.05f, duration);

            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / dur);
                float ease = t * t * (3f - 2f * t);
                _overlayGroup.alpha = Mathf.Lerp(from, to, ease);
                yield return null;
            }

            _overlayGroup.alpha = to;
        }

        private void BuildOverlay()
        {
            GameObject canvasObj = new GameObject("TransitionCanvas", typeof(Canvas), typeof(CanvasGroup));
            canvasObj.transform.SetParent(transform, false);

            Canvas canvas = canvasObj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 999;

            _overlayGroup = canvasObj.GetComponent<CanvasGroup>();
            _overlayGroup.alpha = 0f;
            _overlayGroup.blocksRaycasts = false;

            GameObject imgObj = new GameObject("FadeImage", typeof(RectTransform), typeof(Image));
            imgObj.transform.SetParent(canvasObj.transform, false);
            RectTransform rt = imgObj.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image img = imgObj.GetComponent<Image>();
            img.color = transitionColor;

            canvasObj.SetActive(false);
        }
    }
}
