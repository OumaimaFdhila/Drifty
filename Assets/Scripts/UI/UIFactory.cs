using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Drifty
{
    /// <summary>
    /// Small helpers that build the arcade-styled uGUI elements in code (no prefabs or font assets needed).
    /// All sizes are in the 1080x1920 reference resolution of the canvases.
    /// </summary>
    public static class UIFactory
    {
        public static readonly Color CardColor = new Color(0.08f, 0.12f, 0.22f, 0.96f);
        public static readonly Color CardOutline = new Color(0.28f, 0.62f, 0.98f, 0.9f);
        public static readonly Color DimColor = new Color(0.03f, 0.06f, 0.12f, 0.82f);
        public static readonly Color OnColor = new Color(0.18f, 0.78f, 0.36f);
        public static readonly Color OffColor = new Color(0.45f, 0.20f, 0.24f);
        public static readonly Color ButtonBlue = new Color(0.18f, 0.28f, 0.46f);
        public static readonly Color Gold = new Color(1f, 0.85f, 0.22f);
        public static readonly Color TextOutline = new Color(0.05f, 0.08f, 0.14f, 0.92f);

        private static Font _font;
        public static Font Font => _font != null ? _font : (_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

        public static RectTransform FullScreen(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        public static void Place(RectTransform rt, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }

        public static Image Image(string name, Transform parent, Color color, Sprite sprite = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static Image Card(string name, Transform parent, Vector2 size)
        {
            Image img = Image(name, parent, CardColor);
            img.raycastTarget = true;
            Place(img.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, size);
            Outline outline = img.gameObject.AddComponent<Outline>();
            outline.effectColor = CardOutline;
            outline.effectDistance = new Vector2(6f, -6f);
            return img;
        }

        public static Text Text(string name, Transform parent, string content, int fontSize, TextAnchor alignment, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline));
            go.transform.SetParent(parent, false);
            var txt = go.GetComponent<Text>();
            txt.font = Font;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = alignment;
            txt.color = color;
            txt.raycastTarget = false;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;

            var outline = go.GetComponent<Outline>();
            outline.effectColor = TextOutline;
            outline.effectDistance = new Vector2(3f, -3f);
            return txt;
        }

        public static Text Text(string name, Transform parent, string content, int fontSize, TextAnchor alignment, Color color,
                                Vector2 anchor, Vector2 position, Vector2 size)
        {
            Text txt = Text(name, parent, content, fontSize, alignment, color);
            Place(txt.rectTransform, anchor, position, size);
            return txt;
        }

        public static Button SpriteButton(string name, Transform parent, Sprite sprite, string label, int fontSize,
                                          Vector2 size, Vector2 anchor, Vector2 position)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            Place((RectTransform)go.transform, anchor, position, size);
            go.GetComponent<Image>().sprite = sprite;

            Text txt = Text("Label", go.transform, label, fontSize, TextAnchor.MiddleCenter, Color.white);
            Stretch(txt.rectTransform, new Vector2(0f, 8f), Vector2.zero);
            return go.GetComponent<Button>();
        }

        public static Button SolidButton(string name, Transform parent, string label, int fontSize, Color color,
                                         Vector2 size, Vector2 anchor, Vector2 position)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
            go.transform.SetParent(parent, false);
            Place((RectTransform)go.transform, anchor, position, size);
            go.GetComponent<Image>().color = color;

            var outline = go.GetComponent<Outline>();
            outline.effectColor = new Color(0.04f, 0.06f, 0.12f, 0.95f);
            outline.effectDistance = new Vector2(3f, -3f);

            Text txt = Text("Label", go.transform, label, fontSize, TextAnchor.MiddleCenter, Color.white);
            Stretch(txt.rectTransform, Vector2.zero, Vector2.zero);
            return go.GetComponent<Button>();
        }

        public static Button IconButton(string name, Transform parent, Sprite sprite, Vector2 size, Vector2 anchor, Vector2 position)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            Place((RectTransform)go.transform, anchor, position, size);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            return go.GetComponent<Button>();
        }

        public static Slider Slider(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(parent, false);
            Place((RectTransform)go.transform, new Vector2(0.5f, 1f), position, size);

            Image background = Image("Background", go.transform, new Color(0.16f, 0.22f, 0.34f, 1f));
            Stretch(background.rectTransform, Vector2.zero, Vector2.zero);
            RectTransform fillArea = FullScreen("FillArea", go.transform);
            RectTransform fill = FullScreen("Fill", fillArea);
            fill.gameObject.AddComponent<Image>().color = new Color(0.22f, 0.72f, 1f, 1f);

            RectTransform handleArea = FullScreen("HandleArea", go.transform);
            Image handle = Image("Handle", handleArea, Color.white);
            handle.raycastTarget = true;
            handle.rectTransform.sizeDelta = new Vector2(56f, 56f);

            var slider = go.GetComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.fillRect = fill;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            return slider;
        }

        public static void Stretch(RectTransform rt, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        /// <summary>Unscaled-time fade, so it also works while the game is paused.</summary>
        public static IEnumerator Fade(CanvasGroup group, float from, float to, float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                group.alpha = Mathf.Lerp(from, to, 1f - Mathf.Pow(1f - t, 3f));
                yield return null;
            }
            group.alpha = to;
        }

        /// <summary>Quick scale punch for arcade emphasis (countdown numbers, banners).</summary>
        public static IEnumerator Punch(Transform target, float fromScale, float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float s = Mathf.LerpUnclamped(fromScale, 1f, 1f - Mathf.Pow(1f - t, 3f));
                target.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            target.localScale = Vector3.one;
        }
    }
}
