using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace SpaceJunkyard.Presentation.Editor
{
    // Reads JSON to dictionaries, lists, numbers and strings, the same in every language. JsonUtility would skip fields it
    // does not know and read a slip as zero. Knows only what definitions need: no escapes, no true, false or null.
    internal sealed class DefinitionText
    {
        // The numbers of a shape in the list of a definition. More would only tie up the stack.
        private const int Deepest = 4;
        private static readonly Regex Space = new(@"\G[ \t\r\n]*");
        private static readonly Regex Number = new(@"\G-?(0|[1-9][0-9]*)(\.[0-9]+)?([eE][+-]?[0-9]+)?");
        private static readonly Regex Word = new("\\G\"([^\"\\\\\\x00-\\x1f]*)\"");

        private readonly string _text;
        private int _at;

        private DefinitionText(string text)
        {
            _text = text;
        }

        internal static object Read(string text)
        {
            var reader = new DefinitionText(text);
            var value = reader.Value(0);
            return reader._at == text.Length ? value : throw reader.Wrong("the end");
        }

        private object Value(int depth)
        {
            if (depth > Deepest)
            {
                throw Wrong("fewer lists inside each other");
            }
            Take(Space);
            object value;
            if (Skip('{'))
            {
                var fields = new Dictionary<string, object>();
                List('}', () => Field(fields, depth));
                value = fields;
            }
            else if (Skip('['))
            {
                var items = new List<object>();
                List(']', () => items.Add(Value(depth + 1)));
                value = items;
            }
            else
            {
                value = Single();
            }
            Take(Space);
            return value;
        }

        private void List(char end, Action entry)
        {
            Take(Space);
            if (Skip(end))
            {
                return;
            }
            do
            {
                entry();
            }
            while (Skip(','));
            Expect(end);
        }

        private void Field(Dictionary<string, object> fields, int depth)
        {
            Take(Space);
            var name = Take(Word) ?? throw Wrong("a field name in quotes");
            Take(Space);
            Expect(':');
            if (!fields.TryAdd(name[1..^1], Value(depth + 1)))
            {
                throw new FormatException($"The field {name} is there twice.");
            }
        }

        private object Single()
        {
            if (Take(Word) is { } word)
            {
                return word[1..^1];
            }
            var number = Take(Number) ?? throw Wrong("a number, a text in quotes or a list");
            // Whole only as it is written: 1.0000000000000001 would round to 1.
            if (int.TryParse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whole))
            {
                return whole;
            }
            return double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value
                : throw Wrong("a smaller number");
        }

        // Null if the text goes on with something else.
        private string Take(Regex what)
        {
            var match = what.Match(_text, _at);
            _at += match.Length;
            return match.Success ? match.Value : null;
        }

        private bool Skip(char what)
        {
            var there = _at < _text.Length && _text[_at] == what;
            _at += there ? 1 : 0;
            return there;
        }

        private void Expect(char what)
        {
            if (!Skip(what))
            {
                throw Wrong(what.ToString());
            }
        }

        private FormatException Wrong(string expected)
        {
            return new FormatException($"Line {_text.Take(_at).Count(letter => letter == '\n') + 1}: expected {expected}.");
        }
    }
}
