using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client
{
    /// <summary>
    /// A mouse pointer for -autoplay-video, drawn in the interface (the screen's own pointer isn't filmed). It glides like a hand
    /// does, a little curved, slow at both ends, and sends the interface the same pointer events a mouse would, so buttons
    /// light up, cards open and clicks land. Coordinates are those of the panel.
    /// </summary>
    public sealed class Hand
    {
        private const float W = 26, H = 39;
        private readonly VisualElement _root, _pointer;
        private VisualElement _over;
        private Vector2 _at;
        private float _still;

        public Vector2 At => _at;

        public Hand(VisualElement root, Vector2 start)
        {
            _root = root;
            _pointer = new Image { image = Arrow(), pickingMode = PickingMode.Ignore };
            _pointer.style.position = Position.Absolute;
            _pointer.style.width = W;
            _pointer.style.height = H;
            root.Add(_pointer);
            Set(start);
        }

        private void Set(Vector2 p)
        {
            _at = p;
            _pointer.style.left = p.x - 1;
            _pointer.style.top = p.y - 1;
            _pointer.BringToFront();
            _pointer.style.opacity = 1;
            _still = 0;
        }

        /// <summary>Call every frame: a pointer left alone fades during fights.</summary>
        public void Tick(bool fade)
        {
            _still += Time.deltaTime;
            _pointer.BringToFront();
            _pointer.style.opacity = fade ? Mathf.Clamp01(1f - (_still - 1.6f) / 0.5f) : 1f;
        }

        /// <summary>Moves to a point. <paramref name="each"/> is told every point on the way (for carrying a unit).</summary>
        public IEnumerator Move(Vector2 to, float speed = 1f, Action<Vector2> each = null)
        {
            var from = _at;
            float d = Vector2.Distance(from, to);
            if (d < 2f) { Set(to); Hover(); yield break; }
            float seconds = Mathf.Clamp(0.16f + d / 2300f, 0.2f, 0.7f) / speed * AutoPilot.Roll(0.9f, 1.12f);
            var side = new Vector2(-(to - from).y, (to - from).x).normalized;
            var bend = (from + to) * 0.5f + side * (d * AutoPilot.Roll(-0.13f, 0.13f));
            // a hand lands a few pixels off and corrects
            var miss = to + new Vector2(AutoPilot.Roll(-0.7f, 0.7f), AutoPilot.Roll(-0.7f, 0.7f)) * Mathf.Min(6f, d * 0.02f);
            for (float t = 0; t < 1f; t += Time.deltaTime / seconds)
            {
                float e = t < 0.5f ? 4 * t * t * t : 1 - Mathf.Pow(-2 * t + 2, 3) / 2;
                var p = (1 - e) * (1 - e) * from + 2 * (1 - e) * e * bend + e * e * miss;
                Set(p);
                each?.Invoke(p);
                Hover();
                yield return null;
            }
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.08f)
            {
                var p = Vector2.Lerp(miss, to, t);
                Set(p);
                each?.Invoke(p);
                yield return null;
            }
            Set(to);
            each?.Invoke(to);
            Hover();
        }

        public IEnumerator MoveTo(VisualElement e, float speed = 1f)
        {
            if (e == null) yield break;
            var b = e.worldBound;
            yield return Move(new Vector2(b.center.x + AutoPilot.Roll(-0.18f, 0.18f) * b.width, b.center.y + AutoPilot.Roll(-0.15f, 0.15f) * b.height), speed);
        }

        /// <summary>A left click (or right click) where the pointer is: the element below gets down and up.</summary>
        public IEnumerator Click(int button = 0)
        {
            var target = Below();
            Send(target, EventType.MouseDown, button);
            Ripple(button == 0 ? new Color(1f, 0.86f, 0.3f) : new Color(0.6f, 0.85f, 1f));
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.09f) { _pointer.style.scale = new Scale(Vector2.one * Mathf.Lerp(1f, 0.84f, t)); yield return null; }
            Send(target, EventType.MouseUp, button);
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.1f) { _pointer.style.scale = new Scale(Vector2.one * Mathf.Lerp(0.84f, 1f, t)); yield return null; }
            _pointer.style.scale = new Scale(Vector2.one);
        }

        /// <summary>Only the look of a click, for actions the game takes by other means (dragging units).</summary>
        public IEnumerator Press(bool down)
        {
            if (down) Ripple(new Color(1f, 0.86f, 0.3f));
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.08f) { _pointer.style.scale = new Scale(Vector2.one * Mathf.Lerp(down ? 1f : 0.86f, down ? 0.86f : 1f, t)); yield return null; }
        }

        private VisualElement Below() => _root.panel?.Pick(_at);

        /// <summary>Pointer in and out, as the mouse gives them: buttons light up and tooltips appear.</summary>
        private void Hover()
        {
            var now = Below();
            if (now == _over) { Send(now, EventType.MouseMove, 0); return; }
            if (_over != null) Send(_over, EventType.MouseMove, 0, leave: true);
            _over = now;
            if (now != null) Send(now, EventType.MouseMove, 0, enter: true);
        }

        private void Send(VisualElement target, EventType type, int button, bool enter = false, bool leave = false)
        {
            if (target == null) return;
            var e = new Event { type = type, mousePosition = _at, button = button, clickCount = 1 };
            if (leave)
            {
                for (var t = target; t != null; t = t.parent)
                    using (var p = PointerLeaveEvent.GetPooled(e)) { p.target = t; t.SendEvent(p); }
                return;
            }
            if (enter)
                for (var t = target; t != null; t = t.parent)
                    using (var p = PointerEnterEvent.GetPooled(e)) { p.target = t; t.SendEvent(p); }
            using (EventBase p = type == EventType.MouseDown ? PointerDownEvent.GetPooled(e) : type == EventType.MouseUp ? PointerUpEvent.GetPooled(e) : (EventBase)PointerMoveEvent.GetPooled(e))
            {
                p.target = target;
                target.SendEvent(p);
            }
        }

        private void Ripple(Color c)
        {
            var ring = new VisualElement { pickingMode = PickingMode.Ignore };
            ring.style.position = Position.Absolute;
            float r = 6;
            ring.style.borderTopWidth = ring.style.borderBottomWidth = ring.style.borderLeftWidth = ring.style.borderRightWidth = 2;
            ring.style.borderTopColor = ring.style.borderBottomColor = ring.style.borderLeftColor = ring.style.borderRightColor = c;
            _root.Add(ring);
            var at = _at;
            float start = Time.time;
            ring.schedule.Execute(() =>
            {
                float t = (Time.time - start) / 0.35f;
                float size = r + 22f * Mathf.Sqrt(Mathf.Clamp01(t));
                ring.style.left = at.x - size; ring.style.top = at.y - size;
                ring.style.width = ring.style.height = size * 2;
                ring.style.borderTopLeftRadius = ring.style.borderTopRightRadius = ring.style.borderBottomLeftRadius = ring.style.borderBottomRightRadius = size;
                ring.style.opacity = 1f - Mathf.Clamp01(t);
                if (t >= 1f) ring.RemoveFromHierarchy();
            }).Every(0).Until(() => ring.parent == null);
        }

        /// <summary>The usual arrow: white with a black edge and a soft shadow, drawn twice as fine as shown.</summary>
        private static Texture2D Arrow()
        {
            const int s = 2;
            int w = (int)W * s, h = (int)H * s;
            Vector2[] poly = { new Vector2(1, 1), new Vector2(1, 26), new Vector2(6.6f, 20.6f), new Vector2(10.6f, 30), new Vector2(14.4f, 28.4f), new Vector2(10.6f, 19.4f), new Vector2(18.6f, 19.4f) };
            for (int i = 0; i < poly.Length; i++) poly[i] *= s;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = Edge(poly, p); // < 0 inside
                    var shadowAt = p - new Vector2(1.6f, 2.2f) * s;
                    float sh = Mathf.Clamp01(1f - (Edge(poly, shadowAt) + 1.5f * s) / (3f * s)) * 0.35f;
                    Color c = new Color(0, 0, 0, sh);
                    float inner = Mathf.Clamp01(0.5f - (d + 1.6f * s)); // white inside the edge
                    float outer = Mathf.Clamp01(0.5f - d);             // black edge
                    c = Color.Lerp(c, new Color(0.05f, 0.04f, 0.03f, 1), outer);
                    c = Color.Lerp(c, new Color(1f, 1f, 0.97f, 1), inner);
                    px[(h - 1 - y) * w + x] = c;
                }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        /// <summary>Signed distance to the polygon's edge, negative inside.</summary>
        private static float Edge(Vector2[] poly, Vector2 p)
        {
            float best = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                Vector2 a = poly[j], b = poly[i];
                if ((b.y > p.y) != (a.y > p.y) && p.x < (a.x - b.x) * (p.y - b.y) / (a.y - b.y) + b.x) inside = !inside;
                var ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
            }
            return inside ? -best : best;
        }
    }
}
