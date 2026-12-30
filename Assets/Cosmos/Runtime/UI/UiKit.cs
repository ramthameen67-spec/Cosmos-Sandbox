using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Cosmos.Runtime
{
    /// <summary>Colour theme (dark glass panels, indigo accent, as in the HUD mockup).</summary>
    public static class Theme
    {
        public static readonly Color Panel = new Color(0.047f, 0.051f, 0.066f, 0.92f);
        public static readonly Color Card = new Color(0.098f, 0.104f, 0.132f, 0.95f);
        public static readonly Color Raised = new Color(0.150f, 0.158f, 0.196f, 1f);
        public static readonly Color Accent = new Color(0.270f, 0.235f, 0.760f, 1f);
        public static readonly Color Text = new Color(0.93f, 0.94f, 0.97f, 1f);
        public static readonly Color Muted = new Color(0.60f, 0.63f, 0.71f, 1f);
        public static readonly Color Line = new Color(1f, 1f, 1f, 0.07f);
        public static readonly Color Danger = new Color(0.55f, 0.16f, 0.18f, 1f);
        public static readonly Color Warning = new Color(1f, 0.72f, 0.35f, 1f);
    }

    /// <summary>Tracks whether a slider is being dragged, so live refresh does not fight the finger.</summary>
    public sealed class DragFlag : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public bool Held;
        public void OnPointerDown(PointerEventData e) { Held = true; }
        public void OnPointerUp(PointerEventData e) { Held = false; }
    }

    /// <summary>Small code-only uGUI builder. No prefabs or imported assets are required.</summary>
    public static class Ui
    {
        static Font font;
        static Sprite rounded, circle;

        public static Font Font
        {
            get
            {
                if (font == null)
                {
#if UNITY_2022_2_OR_NEWER
                    font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
#else
                    font = Resources.GetBuiltinResource<Font>("Arial.ttf");
#endif
                    if (font == null) font = Font.CreateDynamicFontFromOSFont("Arial", 16);
                }
                return font;
            }
        }

        public static Sprite Rounded { get { if (rounded == null) rounded = RoundedSprite(64, 18f); return rounded; } }
        public static Sprite Circle { get { if (circle == null) circle = RoundedSprite(128, 64f); return circle; } }

        static Sprite RoundedSprite(int size, float radius)
        {
            Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            Color32[] px = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(Mathf.Abs(x + 0.5f - half) - (half - radius), 0f);
                    float dy = Mathf.Max(Mathf.Abs(y + 0.5f - half) - (half - radius), 0f);
                    float a = Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            float b = Mathf.Min(radius + 2f, half - 1f);
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        public static RectTransform New(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static void Anchor(RectTransform rt, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = offsetMin; rt.offsetMax = offsetMax;
        }

        public static void Stretch(RectTransform rt, float pad = 0f) { Anchor(rt, Vector2.zero, Vector2.one, new Vector2(pad, pad), new Vector2(-pad, -pad)); }

        /// <summary>Fixed-size element pinned to an anchor point.</summary>
        public static void Pin(RectTransform rt, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }

        public static Image Box(string name, Transform parent, Color color, bool round = true)
        {
            RectTransform rt = New(name, parent);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            if (round) { img.sprite = Rounded; img.type = Image.Type.Sliced; }
            return img;
        }

        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            RectTransform rt = New("Label", parent);
            Text t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.fontStyle = style;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        public static Button Button(Transform parent, string name, Color color, UnityAction onClick)
        {
            Image img = Box(name, parent, color);
            Button b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            ColorBlock cb = b.colors;
            cb.highlightedColor = new Color(1.25f, 1.25f, 1.35f, 1f);
            cb.pressedColor = new Color(0.75f, 0.75f, 0.85f, 1f);
            cb.selectedColor = Color.white;
            cb.colorMultiplier = 1f;
            b.colors = cb;
            Navigation nav = b.navigation;
            nav.mode = Navigation.Mode.Automatic;
            b.navigation = nav;
            if (onClick != null) b.onClick.AddListener(onClick);
            // drop focus after a click so Space/Enter shortcuts don't press the same button again
            b.onClick.AddListener(() => { if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null); });
            return b;
        }

        public static Button TextButton(Transform parent, string label, Color color, UnityAction onClick, int size = 24, float height = 58f)
        {
            Button b = Button(parent, label, color, onClick);
            Text t = Label(b.transform, label, size, Theme.Text, TextAnchor.MiddleCenter);
            Stretch(t.rectTransform, 4f);
            Size(b, -1f, height);
            return b;
        }

        /// <summary>Icon above a caption, like the mockup's bottom action bar.</summary>
        public static Button IconButton(Transform parent, UiIcon icon, string caption, UnityAction onClick, float width = 104f, float height = 92f)
        {
            Button b = Button(parent, caption.Length > 0 ? caption : icon.ToString(), new Color(1, 1, 1, 0f), onClick);
            Image ic = Icon(b.transform, icon, Theme.Text);
            if (caption.Length > 0)
            {
                Pin(ic.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(42f, 42f));
                Text t = Label(b.transform, caption, 19, Theme.Muted, TextAnchor.LowerCenter);
                Anchor(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(0f, 8f), new Vector2(0f, -8f));
            }
            else Pin(ic.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f));
            Size(b, width, height);
            return b;
        }

        public static Image Icon(Transform parent, UiIcon icon, Color color)
        {
            RectTransform rt = New(icon.ToString(), parent);
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = UiIcons.Get(icon);
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static RawImage Picture(Transform parent, float size)
        {
            RectTransform rt = New("Picture", parent);
            RawImage r = rt.gameObject.AddComponent<RawImage>();
            r.raycastTarget = false;
            r.color = new Color(1, 1, 1, 0);
            Size(r, size, size);
            return r;
        }

        public static void Show(RawImage r, Texture t)
        {
            if (r == null || t == null) return;
            r.texture = t;
            r.color = Color.white;
        }

        public static LayoutElement Size(Component c, float width, float height)
        {
            LayoutElement le = c.gameObject.GetComponent<LayoutElement>();
            if (le == null) le = c.gameObject.AddComponent<LayoutElement>();
            if (width >= 0f) { le.preferredWidth = width; le.minWidth = width; }
            if (height >= 0f) { le.preferredHeight = height; le.minHeight = height; }
            return le;
        }

        public static RectTransform Column(Transform parent, float spacing, int pad = 0)
        {
            RectTransform rt = New("Column", parent);
            VerticalLayoutGroup g = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            g.spacing = spacing;
            g.padding = new RectOffset(pad, pad, pad, pad);
            g.childControlWidth = true; g.childControlHeight = true;
            g.childForceExpandWidth = true; g.childForceExpandHeight = false;
            return rt;
        }

        public static RectTransform Row(Transform parent, float spacing, float height, TextAnchor align = TextAnchor.MiddleLeft, bool expand = false)
        {
            RectTransform rt = New("Row", parent);
            HorizontalLayoutGroup g = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            g.spacing = spacing;
            g.childAlignment = align;
            g.childControlWidth = true; g.childControlHeight = true;
            g.childForceExpandWidth = expand; g.childForceExpandHeight = false;
            if (height >= 0f) Size(rt, -1f, height);
            return rt;
        }

        /// <summary>Vertical scroll view filling 'parent'; returns the content column.</summary>
        public static RectTransform Scroll(Transform parent, float spacing, int pad)
        {
            RectTransform view = New("Scroll", parent);
            Stretch(view);
            Image catcher = view.gameObject.AddComponent<Image>();
            catcher.color = new Color(0, 0, 0, 0.001f);
            view.gameObject.AddComponent<RectMask2D>();
            ScrollRect sr = view.gameObject.AddComponent<ScrollRect>();
            RectTransform content = Column(view, spacing, pad);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1f);
            content.offsetMin = content.offsetMax = Vector2.zero;
            ContentSizeFitter fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sr.content = content;
            sr.viewport = view;
            sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 30f;
            return content;
        }

        public static Slider Slider(Transform parent, float value, UnityAction<float> onChanged)
        {
            RectTransform root = New("Slider", parent);
            Size(root, -1f, 44f);
            Image bg = Box("Track", root, Theme.Raised);
            Anchor(bg.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, -5), new Vector2(0, 5));
            RectTransform fillArea = New("Fill Area", root);
            Anchor(fillArea, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(4, -5), new Vector2(-16, 5));
            Image fill = Box("Fill", fillArea, Theme.Accent);
            fill.rectTransform.anchorMin = new Vector2(0, 0); fill.rectTransform.anchorMax = new Vector2(0, 1);
            fill.rectTransform.sizeDelta = new Vector2(12, 0);
            RectTransform handleArea = New("Handle Area", root);
            Anchor(handleArea, Vector2.zero, Vector2.one, new Vector2(16, 0), new Vector2(-16, 0));
            Image handle = Box("Handle", handleArea, Theme.Text, false);
            handle.sprite = Circle;
            handle.rectTransform.sizeDelta = new Vector2(32, 0);
            handle.rectTransform.anchorMin = new Vector2(0, 0.5f); handle.rectTransform.anchorMax = new Vector2(0, 0.5f);
            handle.rectTransform.sizeDelta = new Vector2(32, 32);
            Slider s = root.gameObject.AddComponent<Slider>();
            s.fillRect = fill.rectTransform;
            s.handleRect = handle.rectTransform;
            s.targetGraphic = handle;
            s.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            s.minValue = 0f;
            s.maxValue = 1f;
            s.SetValueWithoutNotify(Mathf.Clamp01(value));
            root.gameObject.AddComponent<DragFlag>();
            if (onChanged != null) s.onValueChanged.AddListener(onChanged);
            return s;
        }

        public static InputField Field(Transform parent, string value, string placeholder, UnityAction<string> onChanged, float height = 56f)
        {
            Image bg = Box("Field", parent, Theme.Card);
            Size(bg, -1f, height);
            InputField f = bg.gameObject.AddComponent<InputField>();
            f.targetGraphic = bg;
            Text t = Label(bg.transform, "", 24, Theme.Text);
            t.supportRichText = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Anchor(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(16, 6), new Vector2(-16, -6));
            Text ph = Label(bg.transform, placeholder, 24, Theme.Muted);
            Anchor(ph.rectTransform, Vector2.zero, Vector2.one, new Vector2(16, 6), new Vector2(-16, -6));
            f.textComponent = t;
            f.placeholder = ph;
            f.text = value;
            if (onChanged != null) f.onValueChanged.AddListener(onChanged);
            return f;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                GameObject c = t.GetChild(i).gameObject;
                c.SetActive(false);
                Object.Destroy(c);
            }
        }

        public static void Tint(Button b, bool active)
        {
            Image img = b.targetGraphic as Image;
            if (img != null) img.color = active ? Theme.Accent : Theme.Card;
        }

        public static Canvas Canvas(string name, int order)
        {
            GameObject go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = order;
            ApplyScale(c);
            return c;
        }

        /// <summary>Reference resolution per orientation; the player's UI-scale setting enlarges everything.</summary>
        public static void ApplyScale(Canvas c)
        {
            CanvasScaler s = c.GetComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            float k = UserSettings.Current.uiScale;
            bool portrait = Screen.height > Screen.width;
            s.referenceResolution = (portrait ? new Vector2(1080, 1920) : new Vector2(1920, 1080)) / k;
            s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            s.matchWidthOrHeight = portrait ? 0f : 0.5f;
        }

        /// <summary>Keeps content clear of notches and home indicators.</summary>
        public static void FitSafeArea(RectTransform rt)
        {
            Rect a = Screen.safeArea;
            float w = Mathf.Max(Screen.width, 1), h = Mathf.Max(Screen.height, 1);
            rt.anchorMin = new Vector2(a.xMin / w, a.yMin / h);
            rt.anchorMax = new Vector2(a.xMax / w, a.yMax / h);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
