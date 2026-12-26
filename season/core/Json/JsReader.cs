using System;
using System.Collections.Generic;
using System.Text;

namespace HockeyGM.Season
{
    /// <summary>A document that isn't JSON, or isn't a league.</summary>
    public sealed class JsFormatException : Exception
    {
        public JsFormatException(string message) : base(message) { }
    }

    /// <summary>Reads JSON from front to back; the generated classes say what they expect next.</summary>
    public sealed class JsReader
    {
        private readonly string _s;
        private int _i;
        /// <summary>The same few thousand ids and keys come up over and over: one copy of each will do.</summary>
        private readonly string?[] _seen = new string?[1 << 14];
        private readonly List<string> _notes = new List<string>();

        public JsReader(string json) => _s = json;

        /// <summary>Anything about the document that wouldn't be written back as it was, or that this version doesn't know.</summary>
        public IReadOnlyList<string> Notes => _notes;

        internal void Note(string what)
        {
            if (what == "null") what = $"null where a value was optional, at {_i}";
            if (_notes.Count < 100) _notes.Add(what);
        }

        private JsFormatException Wrong(string wanted)
        {
            var from = Math.Max(0, _i - 40);
            return new JsFormatException($"Expected {wanted} at character {_i}, after: {_s.Substring(from, Math.Min(_s.Length, _i) - from)}");
        }

        internal void Missing(ulong seen, params string[] fields)
        {
            var missing = new List<string>();
            for (var i = 0; i < fields.Length; i++)
                if ((seen & (1UL << i)) == 0) missing.Add(fields[i]);
            throw Wrong("an object that also has " + string.Join(", ", missing));
        }

        /// <summary>The next character that isn't a space, still to be read; 0 at the end.</summary>
        private char Peek()
        {
            while (_i < _s.Length)
            {
                var c = _s[_i];
                if (c != ' ' && c != '\n' && c != '\r' && c != '\t') return c;
                _i++;
            }
            return '\0';
        }

        private void Take(char c)
        {
            if (Peek() != c) throw Wrong($"'{c}'");
            _i++;
        }

        private bool TakeWord(string word)
        {
            if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0) return false;
            _i += word.Length;
            return true;
        }

        public void End()
        {
            if (Peek() != '\0' || _i < _s.Length) throw Wrong("the end");
        }

        public void BeginObject() => Take('{');

        /// <summary>The next field's name, or null (and past the brace) when there are no more.</summary>
        public string? NextKey()
        {
            // The brace or value just before tells whether a comma is due.
            var c = Peek();
            if (c == '}')
            {
                _i++;
                return null;
            }
            if (!First('{')) Take(',');
            var key = String();
            Take(':');
            return key;
        }

        /// <summary>Nothing has been read since the opening bracket.</summary>
        private bool First(char open)
        {
            var i = _i - 1;
            while (_s[i] == ' ' || _s[i] == '\n' || _s[i] == '\r' || _s[i] == '\t') i--;
            return _s[i] == open;
        }

        public void BeginArray() => Take('[');

        /// <summary>On to the next item, if there is one.</summary>
        public bool NextItem()
        {
            if (Peek() == ']') return false;
            if (!First('[')) Take(',');
            return true;
        }

        public void Item()
        {
            if (!NextItem()) throw Wrong("another item");
        }

        public void EndArray() => Take(']');

        /// <summary>Whatever comes next, for small things that have no class: a dictionary, a list, a string, a number, true, false or null.</summary>
        internal object? Any()
        {
            switch (Peek())
            {
                case '{':
                    var of = new Dictionary<string, object?>();
                    BeginObject();
                    while (NextKey() is string key) of[key] = Any();
                    return of;
                case '[':
                    return List(r => r.Any());
                case '"': return String();
                case 't':
                case 'f': return Bool();
                case 'n': return Null() ? null : throw Wrong("a value");
                default: return Number();
            }
        }

        /// <summary>True, and past it, if the next value is null.</summary>
        public bool Null() => Peek() == 'n' && TakeWord("null");

        public bool Bool()
        {
            Peek();
            if (TakeWord("true")) return true;
            if (TakeWord("false")) return false;
            throw Wrong("true or false");
        }

        public double Number()
        {
            Peek();
            var start = _i;
            if (_i < _s.Length && _s[_i] == '-') _i++;
            var whole = Digits();
            if (whole == 0 || whole > 1 && _s[_i - whole] == '0') throw Wrong("a number");
            if (_i < _s.Length && _s[_i] == '.')
            {
                _i++;
                if (Digits() == 0) throw Wrong("a number");
            }
            if (_i < _s.Length && (_s[_i] == 'e' || _s[_i] == 'E'))
            {
                _i++;
                if (_i < _s.Length && (_s[_i] == '+' || _s[_i] == '-')) _i++;
                var n = Digits();
                if (n == 0 || n > 8) throw Wrong("a number");
            }
            return JsNumber.Parse(_s.AsSpan(start, _i - start));
        }

        private int Digits()
        {
            var start = _i;
            while (_i < _s.Length && _s[_i] >= '0' && _s[_i] <= '9') _i++;
            return _i - start;
        }

        public string String()
        {
            Take('"');
            var start = _i;
            var hash = 0u;
            for (; _i < _s.Length; _i++)
            {
                var c = _s[_i];
                if (c == '"') return Shared(start, _i++ - start, hash);
                if (c == '\\') return Escaped(start);
                if (c < ' ') throw Wrong("a string without line breaks");
                hash = unchecked(hash * 31 + c);
            }
            throw Wrong("the end of a string");
        }

        private string Shared(int start, int length, uint hash)
        {
            if (length == 0) return "";
            if (length > 24) return _s.Substring(start, length);
            ref var slot = ref _seen[(hash ^ (hash >> 14)) & (_seen.Length - 1)];
            if (slot != null && slot.Length == length && string.CompareOrdinal(slot, 0, _s, start, length) == 0) return slot;
            return slot = _s.Substring(start, length);
        }

        private string Escaped(int start)
        {
            var sb = new StringBuilder();
            sb.Append(_s, start, _i - start);
            while (_i < _s.Length)
            {
                var c = _s[_i++];
                if (c == '"') return sb.ToString();
                if (c < ' ') break;
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }
                c = _i < _s.Length ? _s[_i++] : '\0';
                switch (c)
                {
                    case '"': case '\\': case '/': sb.Append(c); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        var n = 0;
                        for (var k = 0; k < 4; k++)
                        {
                            var d = _i < _s.Length ? Uri.IsHexDigit(_s[_i]) ? Uri.FromHex(_s[_i]) : -1 : -1;
                            if (d < 0) throw Wrong("four hex digits");
                            n = n * 16 + d;
                            _i++;
                        }
                        sb.Append((char)n);
                        break;
                    default: throw Wrong("an escape");
                }
            }
            throw Wrong("the end of a string");
        }

        public List<T> List<T>(Func<JsReader, T> item)
        {
            var list = new List<T>();
            BeginArray();
            while (NextItem()) list.Add(item(this));
            EndArray();
            return list;
        }

        public JsMap<T> Map<T>(Func<JsReader, T> value)
        {
            var map = new JsMap<T>();
            BeginObject();
            while (NextKey() is string key) map[key] = value(this);
            return map;
        }

        /// <summary>Any value, as the text it was written as.</summary>
        public string Raw()
        {
            Peek();
            var start = _i;
            Skip();
            return _s.Substring(start, _i - start);
        }

        private void Skip()
        {
            switch (Peek())
            {
                case '{':
                    BeginObject();
                    while (NextKey() != null) Skip();
                    break;
                case '[':
                    BeginArray();
                    while (NextItem()) Skip();
                    EndArray();
                    break;
                case '"': String(); break;
                case 't': case 'f': Bool(); break;
                case 'n':
                    if (!Null()) throw Wrong("a value");
                    break;
                default: Number(); break;
            }
        }
    }
}
