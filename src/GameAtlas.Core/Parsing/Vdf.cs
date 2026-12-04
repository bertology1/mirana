using System.Text;

namespace GameAtlas.Core.Parsing;

/// <summary>
/// Minimal parser for Valve's text KeyValues format (.vdf / .acf). Keys are case-insensitive,
/// because Valve's own files are inconsistent about casing.
/// </summary>
public sealed class VdfNode
{
    private readonly Dictionary<string, VdfNode> _children = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _order = [];

    public string? Value { get; private init; }
    public IEnumerable<KeyValuePair<string, VdfNode>> Children => _order.Select(k => new KeyValuePair<string, VdfNode>(k, _children[k]));

    public VdfNode? this[string key] => _children.GetValueOrDefault(key);

    public VdfNode? Get(params string[] path)
    {
        var cur = this;
        foreach (var p in path)
        {
            cur = cur[p];
            if (cur is null) return null;
        }
        return cur;
    }

    public string? GetString(params string[] path) => Get(path)?.Value;

    private void Add(string key, VdfNode node)
    {
        if (!_children.ContainsKey(key)) _order.Add(key);
        _children[key] = node;
    }

    public static VdfNode Parse(string text)
    {
        var i = 0;
        return ParseObject(text, ref i);
    }

    private static VdfNode ParseObject(string s, ref int i)
    {
        var obj = new VdfNode();
        while (true)
        {
            SkipWhitespace(s, ref i);
            if (i >= s.Length) return obj;
            if (s[i] == '}') { i++; return obj; }
            var key = ReadToken(s, ref i);
            if (key is null) return obj;
            SkipWhitespace(s, ref i);
            if (i < s.Length && s[i] == '{')
            {
                i++;
                obj.Add(key, ParseObject(s, ref i));
            }
            else
            {
                var value = ReadToken(s, ref i);
                if (value is null) return obj;
                obj.Add(key, new VdfNode { Value = value });
            }
        }
    }

    private static void SkipWhitespace(string s, ref int i)
    {
        while (i < s.Length)
        {
            if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '/')
                while (i < s.Length && s[i] != '\n') i++;
            else if (char.IsWhiteSpace(s[i]) || s[i] == '﻿') i++;
            else break;
        }
    }

    private static string? ReadToken(string s, ref int i)
    {
        SkipWhitespace(s, ref i);
        if (i >= s.Length) return null;
        if (s[i] is '{' or '}') return s[i++].ToString();
        var sb = new StringBuilder();
        if (s[i] == '"')
        {
            i++;
            while (i < s.Length && s[i] != '"')
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    sb.Append(s[i + 1] switch { 'n' => '\n', 't' => '\t', var c => c });
                    i += 2;
                }
                else sb.Append(s[i++]);
            }
            i++; // closing quote
            return sb.ToString();
        }
        while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] is not ('{' or '}' or '"')) sb.Append(s[i++]);
        return sb.ToString();
    }
}
