using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Pantheon.Sim.Data
{
    /// <summary>
    /// Small streaming JSON writer (no dependencies, integers only). Used for network messages.
    /// Usage: new JsonWriter().Obj().Prop("type", "ack").Prop("seq", 3).End().ToString()
    /// </summary>
    public sealed class JsonWriter
    {
        private readonly StringBuilder _sb = new StringBuilder(256);
        // Per open container: has it written an element yet?
        private readonly Stack<bool> _hasItems = new Stack<bool>();
        private readonly Stack<char> _closers = new Stack<char>();

        public JsonWriter Obj() { Separator(); return Open('{', '}'); }
        public JsonWriter Arr() { Separator(); return Open('[', ']'); }
        public JsonWriter Obj(string name) { Key(name); return Open('{', '}'); }
        public JsonWriter Arr(string name) { Key(name); return Open('[', ']'); }

        /// <summary>Closes the innermost object or array.</summary>
        public JsonWriter End()
        {
            _sb.Append(_closers.Pop());
            _hasItems.Pop();
            return this;
        }

        private JsonWriter Open(char open, char close)
        {
            _sb.Append(open);
            _closers.Push(close);
            _hasItems.Push(false);
            return this;
        }

        public JsonWriter Prop(string name, int value) { Key(name); _sb.Append(value.ToString(CultureInfo.InvariantCulture)); return this; }
        public JsonWriter Prop(string name, long value) { Key(name); _sb.Append(value.ToString(CultureInfo.InvariantCulture)); return this; }
        public JsonWriter Prop(string name, bool value) { Key(name); _sb.Append(value ? "true" : "false"); return this; }
        public JsonWriter Prop(string name, string? value) { Key(name); WriteString(value); return this; }
        public JsonWriter PropNull(string name) { Key(name); _sb.Append("null"); return this; }
        /// <summary>Writes already-encoded JSON as a property value.</summary>
        public JsonWriter PropRaw(string name, string json) { Key(name); _sb.Append(json); return this; }

        public JsonWriter Value(int value) { Separator(); _sb.Append(value.ToString(CultureInfo.InvariantCulture)); return this; }
        public JsonWriter Value(string? value) { Separator(); WriteString(value); return this; }
        public JsonWriter Raw(string json) { Separator(); _sb.Append(json); return this; }

        public override string ToString() => _sb.ToString();

        private void Key(string name)
        {
            Separator();
            WriteString(name);
            _sb.Append(':');
        }

        private void Separator()
        {
            if (_hasItems.Count == 0) return;
            if (_hasItems.Peek()) _sb.Append(',');
            _hasItems.Pop();
            _hasItems.Push(true);
        }

        private void WriteString(string? s)
        {
            if (s == null) { _sb.Append("null"); return; }
            _sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': _sb.Append("\\\""); break;
                    case '\\': _sb.Append("\\\\"); break;
                    case '\n': _sb.Append("\\n"); break;
                    case '\r': _sb.Append("\\r"); break;
                    case '\t': _sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) _sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else _sb.Append(c);
                        break;
                }
            }
            _sb.Append('"');
        }
    }
}
