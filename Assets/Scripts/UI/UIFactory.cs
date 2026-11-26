using UnityEngine;
using UnityEngine.UI;

namespace DuneDrift.UI
{
    /// <summary>Creates consistently styled uGUI elements. Used by GameUIController.BuildLayout (in the Editor).</summary>
    public static class UIFactory
    {
        public static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;   // UI
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform Stretch(string name, Transform parent)
        {
            RectTransform rt = Rect(name, parent, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        public static Image Image(RectTransform rt, Sprite sprite, Color color, bool raycast = false)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = raycast;
            if (sprite != null && sprite.border != Vector4.zero) img.type = UnityEngine.UI.Image.Type.Sliced;
            return img;
        }

        public static Text Label(RectTransform rt, Font font, string text, int size, Color color, TextAnchor align,
                                 FontStyle style = FontStyle.Normal, bool shadow = false)
        {
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = style;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = false;
            if (shadow)
            {
                var s = rt.gameObject.AddComponent<Shadow>();
                s.effectColor = UIStyle.WithAlpha(UIStyle.DeepBrown, 0.45f);
                s.effectDistance = new Vector2(2f, -3f);
            }
            return t;
        }

        public static Text Label(string name, Transform parent, Font font, string text, int size, Color color, TextAnchor align,
                                 Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 boxSize, FontStyle style = FontStyle.Normal, bool shadow = false)
        {
            RectTransform rt = Rect(name, parent, anchor, pivot, position, boxSize);
            return Label(rt, font, text, size, color, align, style, shadow);
        }

        public static Button Button(string name, Transform parent, Font font, string label, Sprite sprite, Color background,
                                    Color textColor, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, int fontSize = UIStyle.ButtonSize)
        {
            RectTransform rt = Rect(name, parent, anchor, pivot, position, size);
            Image img = Image(rt, sprite, background, raycast: true);
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = img;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1.06f, 1.06f, 1.06f, 1f);
            colors.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            colors.selectedColor = Color.white;
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            var nav = new Navigation { mode = Navigation.Mode.None };
            button.navigation = nav;
            rt.gameObject.AddComponent<UIButtonFeedback>();
            if (!string.IsNullOrEmpty(label))
            {
                RectTransform lt = Stretch("Label", rt);
                Label(lt, font, label, fontSize, textColor, TextAnchor.MiddleCenter);
            }
            return button;
        }

        /// <summary>Spaces out letters for an elegant tracked title (legacy Text has no tracking setting).</summary>
        public static string Track(string s, int spaces = 1)
        {
            var sb = new System.Text.StringBuilder(s.Length * (spaces + 1));
            for (int i = 0; i < s.Length; i++)
            {
                sb.Append(s[i]);
                if (i < s.Length - 1) sb.Append(' ', s[i] == ' ' ? spaces + 1 : spaces);
            }
            return sb.ToString();
        }
    }
}
