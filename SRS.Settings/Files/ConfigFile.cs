using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Files;

/// <summary>
///     Reads and writes SRS's .cfg files (sections, key=value, # or ; comments).
///     <para>
///         Reads everything earlier versions wrote through SharpConfig with the same meaning, quirks included. What
///         isn't changed is written back exactly as it was: comments, order, blank lines and unknown settings.
///     </para>
///     <para>
///         Values are written the way SharpConfig did, so older versions can read them. The few it would lose (e.g.
///         surrounded by quotes) are written as \"...\" with \uXXXX escapes instead, which it never wrote itself.
///     </para>
/// </summary>
public sealed class ConfigFile
{
    private const string Escape = "\\\"";

    private readonly List<Line> _lines = new();
    private readonly List<string> _problems = new();

    /// <summary>What couldn't be understood while reading. Those lines are left out when the file is saved.</summary>
    public IReadOnlyList<string> Problems => _problems;

    public static ConfigFile Parse(string text)
    {
        var file = new ConfigFile();
        file.Read(new StringReader(text));
        return file;
    }

    /// <summary>The value as text, or null if it isn't there. The first one wins if it's there twice.</summary>
    public string Get(string section, string key)
    {
        return Find(section, key)?.Value;
    }

    /// <summary>The value as a list, or null if it isn't there or isn't one.</summary>
    public string[] GetArray(string section, string key)
    {
        var value = Find(section, key)?.Value;
        return value == null ? null : ParseArray(value);
    }

    public void Set(string section, string key, string value)
    {
        if (Get(section, key) != value) SetEncoded(section, key, value, EncodeValue(value));
    }

    public void SetArray(string section, string key, IReadOnlyList<string> values)
    {
        if (GetArray(section, key)?.SequenceEqual(values) == true) return;

        var encoded = EncodeArray(values);
        SetEncoded(section, key, encoded, encoded);
    }

    public bool HasSection(string section)
    {
        return _lines.Any(l => l.IsHeader && Same(l.Section, section));
    }

    public IEnumerable<KeyValuePair<string, string>> Settings(string section)
    {
        return FirstSection(section).Where(l => l.Key != null)
            .Select(l => new KeyValuePair<string, string>(l.Key, l.Value));
    }

    public void AddSection(string section)
    {
        if (HasSection(section)) return;
        if (_lines.Count > 0 && _lines[^1].Text.Length > 0) _lines.Add(new Line { Section = _lines[^1].Section });
        _lines.Add(new Line { Text = $"[{section}]", Section = section, IsHeader = true });
    }

    public void Remove(string section, string key)
    {
        _lines.RemoveAll(l => l.Key != null && Same(l.Section, section) && Same(l.Key, key));
    }

    public void RemoveSection(string section)
    {
        _lines.RemoveAll(l => Same(l.Section, section));
    }

    public override string ToString()
    {
        var text = new StringBuilder();
        foreach (var line in _lines) text.AppendLine(line.Text);
        return text.ToString();
    }

    private static bool Same(string a, string b)
    {
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A section can be in the file twice; as before, only the first one counts.</summary>
    private IEnumerable<Line> FirstSection(string section)
    {
        var start = section.Length == 0 ? 0 : _lines.FindIndex(l => l.IsHeader && Same(l.Section, section)) + 1;
        if (start == 0 && section.Length > 0) return Enumerable.Empty<Line>();
        return _lines.Skip(start).TakeWhile(l => !l.IsHeader);
    }

    private Line Find(string section, string key)
    {
        return FirstSection(section).FirstOrDefault(l => l.Key != null && Same(l.Key, key));
    }

    private void SetEncoded(string section, string key, string value, string encoded)
    {
        var line = Find(section, key);
        if (line == null)
        {
            AddSection(section);
            line = new Line { Section = section, Key = key };

            // after the section's last setting or comment, before the blank lines that separate it from the next
            var last = FirstSection(section).LastOrDefault(l => l.Text.Length > 0);
            var after = last ?? _lines.First(l => l.IsHeader && Same(l.Section, section));
            _lines.Insert(_lines.IndexOf(after) + 1, line);
        }

        line.Value = value;
        line.Text = $"{EncodeKey(line.Key)}={encoded}{(line.Comment == null ? "" : " " + line.Comment)}";
    }

    private void Read(StringReader reader)
    {
        var section = "";
        var number = 0;
        while (reader.ReadLine() is { } original)
        {
            number++;
            var text = original.Trim();
            var commentAt = FindComment(text);
            var content = commentAt < 0 ? text : text[..commentAt].Trim();
            var comment = commentAt < 0 ? null : text[commentAt..];

            if (content.Length == 0)
            {
                _lines.Add(new Line { Text = original, Section = section });
            }
            else if (content[0] == '[')
            {
                var end = content.LastIndexOf(']');
                section = (end < 0 ? content[1..] : content[1..end]).Trim();
                var intact = end == content.Length - 1;
                if (!intact) _problems.Add($"line {number}: section header isn't closed properly: {original}");
                _lines.Add(new Line
                    { Text = intact ? original : $"[{section}]", Section = section, IsHeader = true });
            }
            else if (SplitSetting(content, out var key, out var value))
            {
                var line = new Line { Text = original, Section = section, Key = key, Comment = comment };
                if (value == "[[")
                {
                    if (!ReadBlock(reader, line, ref number)) continue;
                }
                else
                {
                    line.Value = DecodeValue(value);
                }

                _lines.Add(line);
            }
            else
            {
                _problems.Add($"line {number}: not a setting: {original}");
            }
        }
    }

    /// <summary>key=[[, then any lines, then ]] on its own line.</summary>
    private bool ReadBlock(StringReader reader, Line line, ref int number)
    {
        var first = number;
        var text = new StringBuilder(line.Text);
        var value = new List<string>();
        while (reader.ReadLine() is { } next)
        {
            number++;
            text.AppendLine().Append(next);
            if (next == "]]")
            {
                line.Text = text.ToString();
                line.Value = string.Join(Environment.NewLine, value);
                return true;
            }

            value.Add(next);
        }

        _problems.Add($"line {first}: [[ without a closing ]]");
        return false;
    }

    /// <summary>The first # or ; that isn't inside quotes or after a backslash.</summary>
    private static int FindComment(string line)
    {
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var escaped = i > 0 && line[i - 1] == '\\';
            if (escaped) continue;
            if (line[i] == '"') inQuotes = !inQuotes;
            else if (line[i] is '#' or ';' && !inQuotes) return i;
        }

        return -1;
    }

    private static bool SplitSetting(string line, out string key, out string value)
    {
        key = value = null;
        int equals;
        if (line[0] == '"')
        {
            var end = 0;
            do
            {
                end = line.IndexOf('"', end + 1);
            } while (end > 0 && line[end - 1] == '\\');

            if (end < 0) return false;
            key = line[1..end];
            equals = line.IndexOf('=', end + 1);
        }
        else
        {
            equals = line.IndexOf('=');
            if (equals >= 0) key = line[..equals].Trim();
        }

        if (equals < 0 || string.IsNullOrEmpty(key)) return false;
        value = line[(equals + 1)..].Trim();
        return true;
    }

    private static string EncodeKey(string key)
    {
        return key.IndexOfAny(new[] { '=', '#', ';' }) >= 0 || key != key.Trim() || key[0] == '[' ? $"\"{key}\"" : key;
    }

    private static string DecodeValue(string text)
    {
        return IsEscaped(text) ? Unescape(text) : text.Trim('"');
    }

    private static string EncodeValue(string value)
    {
        var plain = value;
        var isList = value.StartsWith('{') && value.EndsWith('}');
        if (!isList && value.AsSpan().IndexOfAny(' ', '#', ';') >= 0) plain = $"\"{value}\"";

        return ReadsBackAs(plain, value) ? plain : EscapeText(value);
    }

    private static bool ReadsBackAs(string encoded, string value)
    {
        if (value.AsSpan().IndexOfAny('\r', '\n') >= 0) return false;

        var line = "K=" + encoded;
        return encoded == encoded.Trim() && FindComment(line) < 0 && encoded != "[[" && DecodeValue(encoded) == value;
    }

    private static string EncodeArray(IReadOnlyList<string> values)
    {
        var plain = "{" + string.Join(",", values.Select(v =>
                        v.AsSpan().IndexOfAny(' ', '#', ';') >= 0 && !(v.StartsWith('{') && v.EndsWith('}'))
                            ? $"\"{v}\""
                            : v)) +
                    "}";

        return ReadsBackAs(plain, plain) && ParseArray(plain)?.SequenceEqual(values) == true
            ? plain
            : "{" + string.Join(",", values.Select(EscapeText)) + "}";
    }

    private static bool IsEscaped(string text)
    {
        return text.Length >= 4 && text.StartsWith(Escape, StringComparison.Ordinal)
                                && text.IndexOf('"', 2) == text.Length - 1 && text[^2] == '\\';
    }

    private static string EscapeText(string value)
    {
        var text = new StringBuilder(Escape);
        foreach (var c in value)
            if (c == '\\' || "\"#;{},[]".Contains(c) || char.IsControl(c) || char.IsSurrogate(c))
                text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            else
                text.Append(c);

        return text.Append(Escape).ToString();
    }

    private static string Unescape(string text)
    {
        var value = new StringBuilder();
        for (var i = 2; i < text.Length - 2; i++)
            if (text[i] == '\\' && i + 6 <= text.Length - 2 && text[i + 1] == 'u' &&
                ushort.TryParse(text.AsSpan(i + 2, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture,
                    out var code))
            {
                value.Append((char)code);
                i += 5;
            }
            else
            {
                value.Append(text[i]);
            }

        return value.ToString();
    }

    /// <summary>{a,"b, c",{d}}: commas inside quotes or inner braces don't separate. Null if it isn't a list.</summary>
    private static string[] ParseArray(string text)
    {
        text = text.Trim(' ');
        if (text.Length < 2 || text[0] != '{' || text[^1] != '}') return null;

        var inner = text[1..^1];
        if (inner.Trim(' ').Length == 0) return Array.Empty<string>();

        var escaped = inner.Split(',');
        if (escaped.All(IsEscaped)) return escaped.Select(Unescape).ToArray();

        var items = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i <= inner.Length; i++)
        {
            var c = i < inner.Length ? inner[i] : ',';
            if (i < inner.Length && c == '"')
            {
                // jump to the closing quote
                var close = inner.IndexOf('"', i + 1);
                if (close < 0 || inner[close - 1] == '\\') return null;
                i = close;
            }
            else if (c == '{')
            {
                depth++;
            }
            else if (c == '}')
            {
                depth--;
            }
            else if (c == ',' && (depth == 0 || i == inner.Length))
            {
                var item = inner[start..i].Trim(' ');
                if (item.Length == 0) return null;
                if (item.EndsWith('"')) item = item[..^1];
                if (item.StartsWith('"')) item = item[1..];
                items.Add(item.Trim('"'));
                start = i + 1;
            }
        }

        return items.ToArray();
    }

    private sealed class Line
    {
        /// <summary>As it is in the file; several lines for a [[ ]] block.</summary>
        public string Text { get; set; } = "";

        public string Section { get; init; } = "";
        public bool IsHeader { get; init; }

        /// <summary>Null for headers, comments and blank lines.</summary>
        public string Key { get; init; }

        public string Value { get; set; }

        /// <summary>The comment after the value, with its # or ;</summary>
        public string Comment { get; init; }
    }
}