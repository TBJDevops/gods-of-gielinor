using System;
using System.Collections.Generic;
using Pantheon.Client.Osrs;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>
    /// The OSRS interface look for UI Toolkit: stone panels with the client's border, stone buttons, its fonts and text colours.
    /// Without the exported sprites it falls back to plain brown boxes. Sizes are units of a 1920x1080 screen. Use the three
    /// text sizes below: the fonts are pixel fonts 16 units high, so other sizes look ragged (docs/10-ui.md).
    /// </summary>
    public static class Skin
    {
        public static readonly Color Orange = new Color32(0xFF, 0x98, 0x1F, 255);
        public static readonly Color Yellow = new Color32(0xFF, 0xFF, 0x00, 255);
        public static readonly Color White = Color.white;
        public static readonly Color Green = new Color32(0x1F, 0xE0, 0x1F, 255);
        public static readonly Color Red = new Color32(0xFF, 0x50, 0x40, 255);
        public static readonly Color Cyan = new Color32(0x20, 0xF0, 0xF0, 255);
        public static readonly Color Grey = new Color32(0x9F, 0x95, 0x85, 255);

        /// <summary>Plain text and labels.</summary>
        public const int Body = 24;
        /// <summary>Headings and numbers that matter at a glance.</summary>
        public const int Head = 32;
        /// <summary>Badges only: two or three characters on an icon.</summary>
        public const int Small = 16;

        public static readonly Color Dark = new Color32(0x2a, 0x24, 0x1c, 255);

        private static readonly Dictionary<string, Font> Fonts = new Dictionary<string, Font>();

        public static void Font(VisualElement e, string name)
        {
            if (!Fonts.TryGetValue(name, out var f)) Fonts[name] = f = Resources.Load<Font>("Osrs/osrs_" + name);
            if (f != null) e.style.unityFontDefinition = FontDefinition.FromFont(f);
        }

        /// <param name="thin">A lighter border and less padding, for panels that stay on screen during play.</param>
        public static VisualElement Panel(VisualElement parent, FlexDirection dir, bool thin = false)
        {
            var e = new VisualElement();
            e.style.flexDirection = dir;
            Pad(e, thin ? 10 : 18);
            var raw = OsrsFiles.Sprite("ui.background");
            var bg = OsrsFiles.Crisp("ui.background");
            if (bg != null)
            {
                bg.wrapMode = TextureWrapMode.Repeat;
                e.style.backgroundImage = bg;
                e.style.backgroundRepeat = new BackgroundRepeat(Repeat.Repeat, Repeat.Repeat);
                e.style.backgroundSize = new BackgroundSize(raw.width * 2, raw.height * 2);
            }
            else e.style.backgroundColor = (Color)new Color32(0x49, 0x40, 0x34, 255);
            // The border is drawn with the panel's own content so Clear() on a panel can't remove it.
            e.generateVisualContent += ctx => DrawFrame(ctx, thin ? 1f : 1.5f);
            parent?.Add(e);
            return e;
        }

        /// <summary>The client's window border: its corner pieces, with the straight pieces stretched between them.</summary>
        private static void DrawFrame(MeshGenerationContext ctx, float s)
        {
            var corner = OsrsFiles.Sprite("ui.border.top_left");
            float w = ctx.visualElement.layout.width, h = ctx.visualElement.layout.height;
            if (corner == null || float.IsNaN(w) || w < 10 || h < 10) return;
            var tl = OsrsFiles.Crisp("ui.border.top_left");
            var tr = OsrsFiles.Crisp("ui.border.top_right");
            var bl = OsrsFiles.Crisp("ui.border.bottom_left");
            var br = OsrsFiles.Crisp("ui.border.bottom_right");
            var hor = OsrsFiles.Crisp("ui.border.horizontal");
            var ver = OsrsFiles.Crisp("ui.border.vertical");
            float cw = Mathf.Min(corner.width * s, w / 2), ch = Mathf.Min(corner.height * s, h / 2), t = 6 * s;
            Quad(ctx, hor, new Rect(cw, 0, w - 2 * cw, t));
            Quad(ctx, hor, new Rect(cw, h - t, w - 2 * cw, t));
            Quad(ctx, ver, new Rect(0, ch, t, h - 2 * ch));
            Quad(ctx, ver, new Rect(w - t, ch, t, h - 2 * ch));
            Quad(ctx, tl, new Rect(0, 0, cw, ch));
            Quad(ctx, tr, new Rect(w - cw, 0, cw, ch));
            Quad(ctx, bl, new Rect(0, h - ch, cw, ch));
            Quad(ctx, br, new Rect(w - cw, h - ch, cw, ch));
        }

        private static void Quad(MeshGenerationContext ctx, Texture2D tex, Rect r)
        {
            if (tex == null || r.width <= 0 || r.height <= 0) return;
            var m = ctx.Allocate(4, 6, tex);
            void V(float x, float y, float u, float v) =>
                m.SetNextVertex(new Vertex { position = new Vector3(x, y, Vertex.nearZ), tint = Color.white, uv = new Vector2(u, v) });
            V(r.xMin, r.yMin, 0, 1);
            V(r.xMax, r.yMin, 1, 1);
            V(r.xMax, r.yMax, 1, 0);
            V(r.xMin, r.yMax, 0, 0);
            foreach (ushort i in new ushort[] { 0, 1, 2, 0, 2, 3 }) m.SetNextIndex(i);
        }

        public static Label Text(VisualElement parent, string text, int size, Color color, string font = null)
        {
            var l = new Label(text);
            l.style.fontSize = size;
            l.style.color = color;
            l.style.textShadow = Shadow(size);
            l.style.paddingTop = l.style.paddingBottom = 1;
            l.enableRichText = true;
            l.pickingMode = PickingMode.Ignore;
            if (font != null) Font(l, font);
            parent?.Add(l);
            return l;
        }

        private static TextShadow Shadow(int size) => new TextShadow { offset = Vector2.one * Mathf.Max(1f, size / 16f), color = Color.black };

        /// <summary>Text that wraps in the space it is given.</summary>
        public static Label Paragraph(VisualElement parent, string text, Color color, int size = Body, string font = null)
        {
            var l = Text(parent, text, size, color, font);
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.flexShrink = 1;
            return l;
        }

        /// <summary>One line that is cut off with dots when it doesn't fit.</summary>
        public static Label OneLine(Label l)
        {
            l.style.overflow = Overflow.Hidden;
            l.style.whiteSpace = WhiteSpace.NoWrap;
            l.style.flexShrink = 1;
            l.style.flexGrow = 1;
            l.style.minWidth = 0;
            // Shortened here: the OSRS fonts have an ornament where the engine expects its ellipsis.
            string full = l.text, shown = l.text;
            l.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (l.text != shown) full = l.text;
                float room = l.contentRect.width + 1;
                bool Fits(string t) => l.MeasureTextSize(t, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x <= room;
                var text = full;
                for (int n = full.Length - 1; n > 0 && !Fits(text); n--) text = full.Substring(0, n).TrimEnd() + "..";
                shown = text;
                if (l.text != text) l.text = text;
            });
            return l;
        }

        public static Button Button(VisualElement parent, string text, Action click, float width, float height, bool selected = false, Texture2D art = null, int size = 0)
        {
            var b = click != null ? new Button(click) : new Button();
            if (art == null) b.RegisterCallback<ClickEvent>(_ => Audio.Sound.Play("click", 0.4f)); // a picture has its own sound
            b.text = text;
            b.style.width = width;
            b.style.height = height;
            if (size == 0) size = height >= 58 ? Head : Body;
            b.style.fontSize = size;
            b.style.color = Orange;
            b.style.textShadow = Shadow(size);
            b.style.flexShrink = 0;
            Pad(b, 0);
            b.style.marginTop = b.style.marginBottom = b.style.marginLeft = b.style.marginRight = 4;
            Border(b, 0, Color.clear);
            Round(b, 0);
            Font(b, "b12");
            var normal = art != null ? art : Stone(selected ? "ui.stone_selected" : "ui.stone", width, height);
            if (normal != null)
            {
                b.style.backgroundColor = Color.clear;
                b.style.backgroundImage = normal;
                b.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
                b.style.transitionProperty = new List<StylePropertyName> { "scale", "-unity-background-image-tint-color" };
                b.style.transitionDuration = new List<TimeValue> { new TimeValue(90, TimeUnit.Millisecond), new TimeValue(90, TimeUnit.Millisecond) };
                b.RegisterCallback<PointerEnterEvent>(_ =>
                {
                    if (!b.enabledSelf) return;
                    b.style.unityBackgroundImageTintColor = new Color(1.0f, 0.86f, 0.6f);
                    b.style.scale = new Scale(new Vector2(1.03f, 1.03f));
                });
                // It gives way under the finger.
                b.RegisterCallback<PointerDownEvent>(e => { if (e.button == 0 && b.enabledSelf) b.style.scale = new Scale(new Vector2(0.95f, 0.95f)); }, TrickleDown.TrickleDown);
                b.RegisterCallback<PointerUpEvent>(_ => b.style.scale = new Scale(Vector2.one), TrickleDown.TrickleDown);
                b.RegisterCallback<PointerLeaveEvent>(_ =>
                {
                    b.style.unityBackgroundImageTintColor = Color.white;
                    b.style.scale = new Scale(Vector2.one);
                });
            }
            else b.style.backgroundColor = selected ? (Color)new Color32(0x8a, 0x1f, 0x1c, 255) : (Color)new Color32(0x5d, 0x53, 0x44, 255);
            parent.Add(b);
            return b;
        }

        // ---------------- layout ----------------

        public static VisualElement Row(VisualElement parent, Justify justify = Justify.FlexStart)
        {
            var e = Box(parent, FlexDirection.Row);
            e.style.alignItems = Align.Center;
            e.style.justifyContent = justify;
            return e;
        }

        public static VisualElement Column(VisualElement parent) => Box(parent, FlexDirection.Column);

        /// <summary>Children side by side, continuing on the next line.</summary>
        public static VisualElement Wrap(VisualElement parent)
        {
            var e = Box(parent, FlexDirection.Row);
            e.style.flexWrap = UnityEngine.UIElements.Wrap.Wrap;
            return e;
        }

        private static VisualElement Box(VisualElement parent, FlexDirection dir)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.flexDirection = dir;
            parent?.Add(e);
            return e;
        }

        /// <summary>A sunken, darker area to put lists and details in.</summary>
        public static VisualElement Well(VisualElement parent, float pad = 12)
        {
            var e = Box(parent, FlexDirection.Column);
            e.style.backgroundColor = new Color(0.09f, 0.075f, 0.055f, 0.62f);
            Border(e, 2, new Color(0.05f, 0.04f, 0.03f));
            e.style.borderBottomColor = e.style.borderRightColor = new Color(0.42f, 0.37f, 0.3f);
            Pad(e, pad);
            return e;
        }

        public static void Line(VisualElement parent, float margin = 8)
        {
            var e = Box(parent, FlexDirection.Column);
            e.style.height = 4;
            e.style.flexShrink = 0;
            e.style.marginTop = e.style.marginBottom = margin;
            e.style.borderTopWidth = e.style.borderBottomWidth = 2;
            e.style.borderTopColor = new Color(0.1f, 0.08f, 0.06f);
            e.style.borderBottomColor = new Color(0.42f, 0.37f, 0.3f);
        }

        public static void Gap(VisualElement parent, float size)
        {
            var e = Box(parent, FlexDirection.Column);
            e.style.width = e.style.height = size;
            e.style.flexShrink = 0;
        }

        /// <summary>A vertically scrolling area with a plain stone scroll bar.</summary>
        public static ScrollView Scroll(VisualElement parent)
        {
            var s = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden, mouseWheelScrollSize = 400 };
            s.style.flexGrow = 1;
            s.style.flexShrink = 1;
            var bar = s.verticalScroller;
            bar.style.width = 16;
            bar.style.borderLeftWidth = 0;
            bar.lowButton.style.display = bar.highButton.style.display = DisplayStyle.None;
            bar.slider.style.marginTop = bar.slider.style.marginBottom = 0;
            var track = bar.slider.Q(className: "unity-base-slider__tracker");
            if (track != null) { track.style.backgroundColor = new Color(0.09f, 0.075f, 0.055f, 0.8f); Border(track, 2, Color.black); }
            var grip = bar.slider.Q(className: "unity-base-slider__dragger");
            if (grip != null)
            {
                grip.style.backgroundColor = new Color(0.45f, 0.4f, 0.33f);
                grip.style.width = 14;
                grip.style.left = 1;
                Border(grip, 2, Color.black);
                Round(grip, 0);
            }
            parent?.Add(s);
            return s;
        }

        /// <summary>A row of small buttons of which one is chosen.</summary>
        public static VisualElement Choice(VisualElement parent, IList<string> options, int selected, Action<int> pick, float width, float height = 44)
        {
            var row = Row(parent);
            for (int i = 0; i < options.Count; i++)
            {
                int n = i;
                var b = Button(row, options[i], () => pick(n), width, height, selected: i == selected);
                b.style.marginLeft = b.style.marginRight = 2;
                if (i == selected) b.style.color = Yellow;
            }
            return row;
        }

        public static void Round(VisualElement e, float r) =>
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = r;

        // ---------------- drawn pieces ----------------

        // OSRS's stone and panel tiles are tiny. Stretching them smears, so bigger pieces are put together pixel by pixel:
        // the tile's own edges around a centre that repeats, mirrored so no seams show. One art pixel is 2 units.
        private static readonly Dictionary<string, Texture2D> Art = new Dictionary<string, Texture2D>();

        private static int Mirror(int i, int n)
        {
            i %= 2 * n;
            return i < n ? i : 2 * n - 1 - i;
        }

        private static Texture2D Stone(string sprite, float width, float height)
        {
            var src = OsrsFiles.Sprite(sprite);
            if (src == null) return null;
            int w = Mathf.RoundToInt(width / 2), h = Mathf.RoundToInt(height / 2);
            var key = sprite + w + "x" + h;
            if (Art.TryGetValue(key, out var t)) return t;
            const int edge = 8; // past the whole corner, or bits of it repeat along the border
            var from = src.GetPixels32();
            // The stone itself, without the see-through margin around it.
            int x0 = src.width, y0 = src.height, x1 = 0, y1 = 0;
            for (int i = 0; i < from.Length; i++)
            {
                if (from[i].a == 0) continue;
                int px = i % src.width, py = i / src.width;
                x0 = Mathf.Min(x0, px); x1 = Mathf.Max(x1, px + 1);
                y0 = Mathf.Min(y0, py); y1 = Mathf.Max(y1, py + 1);
            }
            var to = new Color32[w * h];
            int At(int i, int size, int full) => i < edge ? i : i >= size - edge ? full - (size - i) : edge + Mirror(i - edge, full - 2 * edge);
            for (int y = 0; y < h; y++)
            {
                float light = 0.86f + 0.26f * y / h; // lit from above
                for (int x = 0; x < w; x++)
                {
                    // The sprite is the left half of a button, open on its right side: the right half is its mirror image.
                    int sx = Mathf.Min(x, w - 1 - x);
                    var c = from[(y0 + At(y, h, y1 - y0)) * src.width + x0 + (sx < edge ? sx : edge + Mirror(sx - edge, x1 - x0 - edge))];
                    to[y * w + x] = new Color32(Scale(c.r, light), Scale(c.g, light), Scale(c.b, light), c.a);
                }
            }
            return Art[key] = OsrsFiles.Enlarge(to, w, h);
        }

        private static byte Scale(byte v, float by) => (byte)Mathf.Min(255, v * by);

        /// <summary>A card: dark stone lit from behind in a god's colour, framed in the colour of its cost, with a strip for the name.</summary>
        public static Texture2D Card(Color god, Color frame, float width, float height, float strip)
        {
            int w = Mathf.RoundToInt(width / 2), h = Mathf.RoundToInt(height / 2), name = Mathf.RoundToInt(strip / 2);
            var key = "card" + ColorUtility.ToHtmlStringRGB(god) + ColorUtility.ToHtmlStringRGB(frame) + w + "x" + h + "x" + name;
            if (Art.TryGetValue(key, out var t)) return t;
            var tile = OsrsFiles.Sprite("ui.background_dark");
            var from = tile != null ? tile.GetPixels32() : null;
            var to = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int d = Mathf.Min(Mathf.Min(x, w - 1 - x), Mathf.Min(y, h - 1 - y));
                    if (d == 0 || d == 3) { to[y * w + x] = new Color32(10, 8, 6, 255); continue; }
                    if (d < 3)
                    {
                        bool lit = y == h - 1 - d || x == d; // top and left edges catch the light
                        to[y * w + x] = frame * (lit ? 1.15f : 0.62f) + new Color(0, 0, 0, 1);
                        continue;
                    }
                    Color c = from != null ? (Color)from[Mirror(y, tile.height) * tile.width + Mirror(x, tile.width)] : new Color(0.25f, 0.22f, 0.18f);
                    if (y < name) c *= 0.42f;
                    else
                    {
                        float dx = (x - w / 2f) / (w * 0.62f), dy = (y - name - (h - name) * 0.45f) / (h * 0.62f);
                        float glow = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                        glow = Mathf.Floor(glow * 7f + ((x + y) % 2) * 0.5f) / 7f; // a few flat steps, dithered
                        c = Color.Lerp(c * 0.55f, god * 0.85f, glow * 0.75f);
                    }
                    c.a = 1;
                    to[y * w + x] = c;
                }
            return Art[key] = OsrsFiles.Enlarge(to, w, h);
        }

        /// <summary>An avatar's ground: a colour lit from the middle, dithered like the cards.</summary>
        public static Texture2D Ground(Color c, float size, float edge = 0.42f)
        {
            int n = Mathf.RoundToInt(size / 2);
            var key = "ground" + ColorUtility.ToHtmlStringRGB(c) + n + "e" + edge;
            if (Art.TryGetValue(key, out var t)) return t;
            var to = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x - n / 2f) / (n * 0.62f), dy = (y - n * 0.55f) / (n * 0.62f);
                    float glow = Mathf.Floor(Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy)) * 6f + ((x + y) % 2) * 0.5f) / 6f;
                    var o = Color.Lerp(c * edge, Color.Lerp(c, Color.white, 0.12f), glow);
                    o.a = 1;
                    to[y * n + x] = o;
                }
            return Art[key] = OsrsFiles.Enlarge(to, n, n);
        }

        /// <summary>A bar with a dark groove. Returns the part that fills it.</summary>
        public static VisualElement Bar(VisualElement parent, float height, Color fill)
        {
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.style.height = height;
            bar.style.backgroundColor = new Color(0.1f, 0.08f, 0.06f);
            Border(bar, 2, Color.black);
            parent.Add(bar);
            var f = new VisualElement { pickingMode = PickingMode.Ignore };
            f.style.height = Length.Percent(100);
            f.style.backgroundColor = fill;
            f.style.borderTopWidth = 2;
            f.style.borderTopColor = Color.Lerp(fill, Color.white, 0.35f);
            bar.Add(f);
            return f;
        }

        public static VisualElement Icon(VisualElement parent, Texture tex, float size)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.width = e.style.height = size;
            e.style.flexShrink = 0;
            e.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            e.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Center);
            e.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Center);
            e.style.backgroundRepeat = new BackgroundRepeat(Repeat.NoRepeat, Repeat.NoRepeat);
            if (tex is Texture2D t) e.style.backgroundImage = t;
            else if (tex is RenderTexture rt) e.style.backgroundImage = Background.FromRenderTexture(rt);
            parent?.Add(e);
            return e;
        }

        public static TextField Field(VisualElement parent, string label, string value, float width)
        {
            var f = new TextField(label) { value = value };
            f.style.width = width;
            f.style.fontSize = Body;
            f.style.marginLeft = f.style.marginRight = 0;
            f.labelElement.style.color = Orange;
            f.labelElement.style.minWidth = f.labelElement.style.width = string.IsNullOrEmpty(label) ? 0 : 100;
            var input = f.Q(TextField.textInputUssName);
            if (input != null)
            {
                input.style.backgroundColor = Dark;
                input.style.color = White;
                input.style.height = 44;
                input.style.paddingLeft = 10;
                Round(input, 0);
                Border(input, 2, Color.black);
                Writable(f, input);
            }
            parent.Add(f);
            return f;
        }

        private static readonly Color Rim = new Color32(0xD8, 0xA0, 0x38, 255);

        /// <summary>Shows where the typing goes: the box lights up with a gold edge and a blinking line the moment it is clicked; Tab goes to the next box.</summary>
        private static void Writable(TextField f, VisualElement input)
        {
            bool on = false;
            float since = 0;
            f.textSelection.cursorColor = Yellow;
            f.textSelection.selectionColor = new Color(0.85f, 0.6f, 0.15f, 0.55f);
            input.style.cursor = new StyleCursor(new UnityEngine.UIElements.Cursor { texture = Beam(), hotspot = new Vector2(8, 12) });
            void Look(bool hover)
            {
                Border(input, 2, on ? Rim : hover ? new Color(0.5f, 0.43f, 0.32f) : Color.black);
                input.style.backgroundColor = on ? (Color)new Color32(0x45, 0x3a, 0x2a, 255) : hover ? (Color)new Color32(0x34, 0x2c, 0x22, 255) : Dark;
            }
            Look(false);
            input.RegisterCallback<PointerEnterEvent>(_ => Look(true));
            input.RegisterCallback<PointerLeaveEvent>(_ => Look(false));
            f.RegisterCallback<FocusInEvent>(_ => { on = true; since = Time.unscaledTime; Look(false); });
            f.RegisterCallback<FocusOutEvent>(_ => { on = false; Look(false); });
            // Our own line while the box is empty: the engine draws none until something is typed.
            var line = new VisualElement { pickingMode = PickingMode.Ignore };
            Abs(line, top: 8, left: 10, bottom: 8);
            line.style.width = 2;
            line.style.backgroundColor = Yellow;
            line.style.display = DisplayStyle.None;
            input.Add(line);
            f.schedule.Execute(() =>
            {
                bool lit = on && (Time.unscaledTime - since) % 1f < 0.6f;
                f.textSelection.cursorColor = lit && f.value.Length > 0 ? Yellow : Color.clear;
                line.style.display = lit && f.value.Length == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }).Every(60);
            f.RegisterCallback<KeyDownEvent>(e =>
            {
                since = Time.unscaledTime; // it stays lit while typing
                if (e.keyCode != KeyCode.Tab && e.character != '\t') return;
                e.StopImmediatePropagation();
                f.focusController?.IgnoreEvent(e);
                if (e.keyCode != KeyCode.Tab) return;
                var all = f.panel.visualTree.Query<TextField>().Where(x => x.resolvedStyle.display != DisplayStyle.None && x.worldBound.width > 1).ToList();
                int at = all.IndexOf(f);
                if (all.Count > 1 && at >= 0) all[(at + (e.shiftKey ? all.Count - 1 : 1)) % all.Count].Focus();
            }, TrickleDown.TrickleDown);
        }

        private static Texture2D _beam;

        /// <summary>The pointer over text.</summary>
        private static Texture2D Beam()
        {
            if (_beam != null) return _beam;
            _beam = new Texture2D(32, 32, TextureFormat.RGBA32, false) { name = "text pointer" };
            var px = new Color32[32 * 32];
            bool Ink(int x, int y) => y >= 10 && y <= 28 && (x == 8 || (y == 10 || y == 28) && x >= 5 && x <= 11);
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    bool near = false;
                    for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) near |= Ink(x + i, y + j);
                    px[y * 32 + x] = Ink(x, y) ? new Color32(255, 255, 255, 255) : near ? new Color32(0, 0, 0, 255) : new Color32(0, 0, 0, 0);
                }
            _beam.SetPixels32(px);
            _beam.Apply();
            return _beam;
        }

        /// <summary>A row that lights up under the pointer, because it opens something.</summary>
        public static void Lit(VisualElement row)
        {
            row.RegisterCallback<PointerEnterEvent>(_ => row.style.backgroundColor = new Color(1f, 0.85f, 0.5f, 0.12f));
            row.RegisterCallback<PointerLeaveEvent>(_ => row.style.backgroundColor = StyleKeyword.Null);
        }

        public static void Abs(VisualElement e, float? top = null, float? left = null, float? right = null, float? bottom = null)
        {
            e.style.position = Position.Absolute;
            if (top.HasValue) e.style.top = top.Value;
            if (left.HasValue) e.style.left = left.Value;
            if (right.HasValue) e.style.right = right.Value;
            if (bottom.HasValue) e.style.bottom = bottom.Value;
        }

        public static void Pad(VisualElement e, float px)
        {
            e.style.paddingTop = e.style.paddingBottom = px;
            e.style.paddingLeft = e.style.paddingRight = px;
        }

        public static void Border(VisualElement e, float px, Color c)
        {
            e.style.borderTopWidth = e.style.borderBottomWidth = e.style.borderLeftWidth = e.style.borderRightWidth = px;
            e.style.borderTopColor = e.style.borderBottomColor = e.style.borderLeftColor = e.style.borderRightColor = c;
        }
    }
}
