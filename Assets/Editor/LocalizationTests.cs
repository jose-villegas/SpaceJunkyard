using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    public class LocalizationTests
    {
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
                    Assert.IsTrue(language.Table.TryGet(key, out var value));
                    Assert.IsNotEmpty(value, $"{language.Code}: {key}");
                    text += value;
                }
                var missing = text.Distinct().Where(c => !font.HasCharacter(c));
                CollectionAssert.IsEmpty(missing, language.Code);
            }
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
