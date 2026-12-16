using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Pantheon.Sim.Data
{
    /// <summary>
    /// Minimal JSON reader so the sim has no package dependencies (Unity, server and tools all load it).
    /// Produces: Dictionary&lt;string, object?&gt;, List&lt;object?&gt;, string, long, bool, null.
    /// Fractional and exponent numbers are rejected on purpose: game data must be integers
    /// (see CLAUDE.md, "No floating point in game logic").
    /// The reader is recursive, so nesting is limited: too much of it would overflow the stack, which ends the whole process.
    /// </summary>
    public static class Json
    {
        public static object? Parse(string text, int maxDepth = 64)
        {
            var p = new Parser(text, maxDepth);
            p.SkipWhitespace();
            var value = p.ReadValue();
            p.SkipWhitespace();
            if (!p.AtEnd) throw p.Error("Unexpected trailing characters");
            return value;
        }

        private sealed class Parser
        {
            private readonly string _s;
            private int _i;
            /// <summary>How many more levels may be opened.</summary>
            private int _depthLeft;

            public Parser(string s, int maxDepth) { _s = s; _depthLeft = maxDepth; }

            public bool AtEnd => _i >= _s.Length;

            public FormatException Error(string message)
            {
                int line = 1, col = 1;
                for (int k = 0; k < _i && k < _s.Length; k++)
                {
                    if (_s[k] == '\n') { line++; col = 1; } else col++;
                }
                return new FormatException($"JSON error at line {line}, column {col}: {message}");
            }

            public void SkipWhitespace()
            {
                while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++;
            }

            public object? ReadValue()
            {
                if (AtEnd) throw Error("Unexpected end of input");
                char c = _s[_i];
                switch (c)
                {
                    case '{':
                    case '[':
                        if (_depthLeft-- == 0) throw Error("Nested too deeply");
                        object nested = c == '{' ? (object)ReadObject() : ReadArray();
                        _depthLeft++;
                        return nested;
                    case '"': return ReadString();
                    case 't': Expect("true"); return true;
                    case 'f': Expect("false"); return false;
                    case 'n': Expect("null"); return null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9')) return ReadNumber();
                        throw Error($"Unexpected character '{c}'");
                }
            }

            private void Expect(string word)
            {
                if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0) throw Error($"Expected '{word}'");
                _i += word.Length;
            }

            private Dictionary<string, object?> ReadObject()
            {
                var obj = new Dictionary<string, object?>(StringComparer.Ordinal);
                _i++; // {
                SkipWhitespace();
                if (!AtEnd && _s[_i] == '}') { _i++; return obj; }
                while (true)
                {
                    SkipWhitespace();
                    if (AtEnd || _s[_i] != '"') throw Error("Expected property name");
                    string key = ReadString();
                    SkipWhitespace();
                    if (AtEnd || _s[_i] != ':') throw Error("Expected ':'");
                    _i++;
                    SkipWhitespace();
                    if (obj.ContainsKey(key)) throw Error($"Duplicate key '{key}'");
                    obj[key] = ReadValue();
                    SkipWhitespace();
                    if (AtEnd) throw Error("Unterminated object");
                    if (_s[_i] == ',') { _i++; continue; }
                    if (_s[_i] == '}') { _i++; return obj; }
                    throw Error("Expected ',' or '}'");
                }
            }

            private List<object?> ReadArray()
            {
                var list = new List<object?>();
                _i++; // [
                SkipWhitespace();
                if (!AtEnd && _s[_i] == ']') { _i++; return list; }
                while (true)
                {
                    SkipWhitespace();
                    list.Add(ReadValue());
                    SkipWhitespace();
                    if (AtEnd) throw Error("Unterminated array");
                    if (_s[_i] == ',') { _i++; continue; }
                    if (_s[_i] == ']') { _i++; return list; }
                    throw Error("Expected ',' or ']'");
                }
            }

            private string ReadString()
            {
                _i++; // opening quote
                var sb = new StringBuilder();
                while (true)
                {
                    if (AtEnd) throw Error("Unterminated string");
                    char c = _s[_i++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\') { sb.Append(c); continue; }
                    if (AtEnd) throw Error("Unterminated escape");
                    char e = _s[_i++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (_i + 4 > _s.Length) throw Error("Bad \\u escape");
                            sb.Append((char)int.Parse(_s.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            _i += 4;
                            break;
                        default: throw Error($"Bad escape '\\{e}'");
                    }
                }
            }

            private long ReadNumber()
            {
                int start = _i;
                if (_s[_i] == '-') _i++;
                while (!AtEnd && _s[_i] >= '0' && _s[_i] <= '9') _i++;
                if (!AtEnd && (_s[_i] == '.' || _s[_i] == 'e' || _s[_i] == 'E'))
                    throw Error("Only integers are allowed in game data (use per-mille for fractions)");
                string token = _s.Substring(start, _i - start);
                if (token == "-" ) throw Error("Bad number");
                return long.Parse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            }
        }
    }
}
