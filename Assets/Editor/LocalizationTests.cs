using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace SpaceJunkyard.Tests
{
    public class LocalizationTests
    {
        // What is left of letters after a tool wrote them in a character set without them. Every font has a question mark,
        // so the glyphs alone do not tell. A question at the end of a sentence is fine, also after a name filled in.
        private static readonly Regex Damage = new(@"\?\s*\?|\?\w|\{[a-z](:[^}]*)?\}\s*\?|\uFFFD");

        // The texts that only messages show, and the state of the ship, which leaves the roles out.
        private static readonly Regex Marked = new(@"^(tip\..+|hud\.(no(Buyer|FuelRoute|Energy)|cannotSave))$");

        [Test]
        public void ShippedLanguages_HaveCompleteTablesAndGlyphs()
        {
            var settings = Resources.Load<LocalizationSettings>("GameLanguages");
            var languages = LanguageSet.Load(settings);
            Assert.AreEqual("en", languages.Source.Code);
            Assert.AreEqual(19, languages.All.Count);
            CollectionAssert.IsEmpty(StringTableAudit.Problems(languages));
            foreach (var language in languages.All)
            {
                var font = settings.Fonts.Single(face => face.Id == language.Fonts.Single()).Font;
                var text = language.Name + "$0123456789×-:.,%";
                foreach (var key in language.Table.Keys)
                {
                    Assert.IsTrue(language.Table.TryGet(key, out var written));
                    var value = RoleText.Bare(written);
                    Assert.IsNotEmpty(value, $"{language.Code}: {key}");
                    Assert.IsFalse(Damage.IsMatch(value), $"{language.Code}: {key} has lost letters: {value}");
                    // A word that lost only its last letter looks like a question, but English does not ask one there.
                    Assert.IsTrue(languages.Source.Table.TryGet(key, out var english));
                    Assert.AreEqual(Roles(english), Roles(written), $"{language.Code}: {key} colours other things than English does");
                    Assert.IsTrue(written == value || Marked.IsMatch(key), $"{language.Code}: {key} has a role, but no RoleText shows it");
                    Assert.IsFalse(Regex.IsMatch(value, "<[/a-z]"), $"{language.Code}: {key} has a tag that is no role: {value}");
                    Assert.LessOrEqual(value.Count(c => c == '?'), english.Count(c => c == '?'), $"{language.Code}: {key} has lost letters: {value}");
                    text += value;
                }
                // Asked for a character, the font itself also answers with the fonts of this computer.
                Assert.AreEqual(FontEngineError.Success, FontEngine.LoadFontFace(File.ReadAllBytes(AssetDatabase.GetAssetPath(font))), font.name);
                var missing = text.Distinct().Where(c => !FontEngine.TryGetGlyphIndex(c, out var glyph) || glyph == 0);
                CollectionAssert.IsEmpty(missing, language.Code);
            }
        }

        // The roles in a text, in the order of the alphabet, as languages differ in theirs. Each has to end before the next one begins.
        private static string Roles(string written)
        {
            var roles = Regex.Matches(written, @"<(\w+)>[^<>]+</\1>").Select(match => match.Groups[1].Value).ToList();
            Assert.AreEqual(2 * roles.Count, Regex.Matches(written, "<[/a-z]").Count, $"A role without its end: {written}");
            return string.Join(" ", roles.OrderBy(role => role, System.StringComparer.Ordinal));
        }

        [TestCase("Fl?ge, voll beladen", true)]
        [TestCase("Paino t?ynn?", true)]
        [TestCase("????????", true)]
        [TestCase("?? ??", true)]
        [TestCase("? ? ?", true)]
        [TestCase("?tat", true)]
        [TestCase("{n} ?", true)]
        [TestCase("{s:00}?", true)]
        [TestCase("Fl\uFFFDge", true)]
        [TestCase("Reset the design?", false)]
        [TestCase("Delete {name}?", false)]
        [TestCase("Supprimer {name} ?", false)]
        [TestCase("\u00BFEliminar {name}?", false)]
        [TestCase("Sure? It cannot be undone.", false)]
        public void LostLettersAreToldFromQuestions(string text, bool damaged)
        {
            Assert.AreEqual(damaged, Damage.IsMatch(text));
        }

        [TestCase("es-MX", "es-419")]
        [TestCase("es-ES", "es")]
        [TestCase("pt-BR", "pt-BR")]
        [TestCase("pt", "pt-PT")]
        [TestCase("zh-CN", "zh-Hans")]
        [TestCase("zh-HK", "zh-Hant")]
        public void ShippedLanguages_MatchRegionalLocales(string device, string expected)
        {
            var languages = LanguageSet.Load(Resources.Load<LocalizationSettings>("GameLanguages"));
            Assert.AreEqual(expected, languages.Match(device).Code);
        }
    }
}
