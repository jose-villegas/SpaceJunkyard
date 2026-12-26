using System;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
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
