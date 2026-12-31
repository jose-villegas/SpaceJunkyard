using System;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // Words in which some have the colour of their role: "Not enough <money>money</money>". The text only names the role. The
    // style sheet gives it its colour, as --word-money, so it can differ with the skin and the level of a message.
    //
    // A value can have the sign of its kind before it, as a letter of a font of its own: "<money><coins/>+$240</money>". Both
    // have the same colour. The gap between them is part of the letter.
    //
    // Everything else is shown as it is written, also other tags.
    [UxmlElement]
    internal partial class RoleText : Label
    {
        // Stands for a < that begins no role, whatever follows. No font and no keyboard has it.
        private const char Bracket = '\uE000';
        // More than two lines, and less than three.
        private const float MostLines = 2.5f;
        // In Signs.ttf, with the code it has at Lucide.
        internal const char Coins = '\uE097';

        // Money, money that is missing, and what else is wrong.
        internal static readonly string[] Roles = { "money", "over", "fault" };

        private static readonly CustomStyleProperty<Color>[] Colours =
            Array.ConvertAll(Roles, role => new CustomStyleProperty<Color>($"--word-{role}"));
        private static readonly Regex Tag = new($"<(/?)({string.Join("|", Roles)})>");
        private static readonly Regex Sign = new("<coins/>");
        private static readonly Regex Special = new($"{Tag}|{Sign}(?<value>[^<{Bracket}]+)|<|{Bracket}");

        private readonly Color?[] _colours = new Color?[Roles.Length];
        private string _words = "";

        // What can be read, without the roles.
        internal string Words => Bare(_words);

        public RoleText()
        {
            AddToClassList("role-text");
            RegisterCallback<CustomStyleResolvedEvent>(evt =>
            {
                for (var i = 0; i < Roles.Length; i++)
                {
                    _colours[i] = evt.customStyle.TryGetValue(Colours[i], out var colour) ? colour : null;
                }
                Paint();
            });
        }

        internal void Say(string words)
        {
            _words = words;
            Paint();
        }

        // A question about something with a name the player wrote, on two lines of this width at most, so that its answers stay on
        // a small phone. A longer name loses its end, never the question.
        internal void SayAbout(Func<string, string> words, string name, float width)
        {
            Say(words(Literal(name)));
            if (!(width > 0))
            {
                return;
            }
            var most = MostLines * SizeOf(this, "A", width).y;
            for (var length = name.Length - 1; length > 0 && SizeOf(this, text, width).y > most; length--)
            {
                // Never half a character.
                if (!char.IsHighSurrogate(name[length - 1]))
                {
                    Say(words(Literal(name[..length].TrimEnd()) + "\u2026"));
                }
            }
        }

        // For whatever shows or measures the words without colours.
        internal static string Bare(string words)
        {
            return words.IndexOf('<') < 0 && words.IndexOf(Bracket) < 0 ? words : Sign.Replace(Tag.Replace(words, ""), "").Replace(Bracket, '<');
        }

        // What a player wrote is never a role.
        internal static string Literal(string name)
        {
            return name.Replace('<', Bracket);
        }

        internal static Vector2 SizeOf(Label label, string words, float width = float.PositiveInfinity)
        {
            return float.IsPositiveInfinity(width)
                ? label.MeasureTextSize(words, 0, MeasureMode.Undefined, 0, MeasureMode.Undefined)
                : label.MeasureTextSize(words, width, MeasureMode.AtMost, 0, MeasureMode.Undefined);
        }

        internal static float WidestWord(Label label, string words)
        {
            var widest = 0f;
            var start = 0;
            for (var i = 0; i <= words.Length; i++)
            {
                if (i < words.Length && !char.IsWhiteSpace(words[i]) && words[i] is not (>= '\u3000' and <= '\u9fff'))
                {
                    continue;
                }
                if (i > start)
                {
                    widest = Mathf.Max(widest, SizeOf(label, words[start..i]).x);
                }
                if (i < words.Length && !char.IsWhiteSpace(words[i]))
                {
                    // The Japanese and Chinese line breaker can wrap between signs.
                    widest = Mathf.Max(widest, SizeOf(label, words[i..(i + 1)]).x);
                }
                start = i + 1;
            }
            return widest;
        }

        private void Paint()
        {
            var painted = Tag.IsMatch(_words);
            enableRichText = painted;
            text = painted ? Special.Replace(_words, Rich) : Words;
        }

        private string Rich(Match found)
        {
            if (found.Groups["value"] is { Success: true } value)
            {
                return $"<nobr><font=\"Signs\">{Coins}</font>{value}</nobr>";
            }
            if (!found.Groups[2].Success)
            {
                return "<noparse><</noparse>";
            }
            // Without a colour the words stay like the others.
            if (_colours[Array.IndexOf(Roles, found.Groups[2].Value)] is not { } colour)
            {
                return "";
            }
            return found.Groups[1].Length > 0 ? "</color>" : $"<color=#{ColorUtility.ToHtmlStringRGB(colour)}>";
        }
    }
}
