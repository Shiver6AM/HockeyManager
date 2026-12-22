using System;
using System.Collections.Generic;
using System.Text;

namespace HockeyGM.Season
{
    /// <summary>Writes JSON the way JSON.stringify does: no spaces, and the same text for the same number or string.</summary>
    public sealed class JsWriter
    {
        private readonly StringBuilder _sb = new StringBuilder(1 << 16);
        /// <summary>Something came before at this level, so a comma is due.</summary>
        private bool _comma;

        public override string ToString() => _sb.ToString();

        public void BeginObject()
        {
            _sb.Append('{');
            _comma = false;
        }

        public void EndObject()
        {
            _sb.Append('}');
            _comma = true;
        }

        public void BeginArray()
        {
            _sb.Append('[');
            _comma = false;
        }

        public void EndArray()
        {
            _sb.Append(']');
            _comma = true;
        }

        /// <summary>Before each item of an array.</summary>
        public void Item()
        {
            if (_comma) _sb.Append(',');
            _comma = false;
        }

        public void Key(string key)
        {
            Item();
            Quote(key);
            _sb.Append(':');
        }

        public void Null() => Raw("null");

        public void Raw(string json)
        {
            _sb.Append(json);
            _comma = true;
        }

        public void Value(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) _sb.Append("null");
            else JsNumber.Append(_sb, x);
            _comma = true;
        }

        public void Value(bool x) => Raw(x ? "true" : "false");

        public void Value(string x)
        {
            Quote(x);
            _comma = true;
        }

        public void List<T>(List<T> list, Action<JsWriter, T> item)
        {
            BeginArray();
            foreach (var x in list)
            {
                Item();
                item(this, x);
            }
            EndArray();
        }

        public void Map<T>(JsMap<T> map, Action<JsWriter, T> value)
        {
            BeginObject();
            foreach (var x in map.Entries())
            {
                Key(x.Key);
                value(this, x.Value);
            }
            EndObject();
        }

        private void Quote(string s)
        {
            _sb.Append('"');
            var from = 0;
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                if (c >= ' ' && c != '"' && c != '\\' && (c < 0xd800 || c > 0xdfff)) continue;
                if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    i++;
                    continue;
                }
                _sb.Append(s, from, i - from);
                from = i + 1;
                switch (c)
                {
                    case '"': _sb.Append("\\\""); break;
                    case '\\': _sb.Append("\\\\"); break;
                    case '\b': _sb.Append("\\b"); break;
                    case '\f': _sb.Append("\\f"); break;
                    case '\n': _sb.Append("\\n"); break;
                    case '\r': _sb.Append("\\r"); break;
                    case '\t': _sb.Append("\\t"); break;
                    default: _sb.Append("\\u").Append(((int)c).ToString("x4")); break;
                }
            }
            _sb.Append(s, from, s.Length - from).Append('"');
        }
    }
}
