using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace SpaceJunkyard.Tests.App
{
    // The assemblies hold the large borders. The ones inside them are held here: the usings are the list of who uses whom, as
    // long as every folder is its namespace.
    public class BordersTests
    {
        private const string Root = "SpaceJunkyard.Presentation.";

        // What each part of the presentation may use besides itself. A screen never uses another screen.
        private static readonly Dictionary<string, string> May = new()
        {
            ["App"] = "",
            ["Labels"] = "",
            ["Clay"] = "",
            ["UI"] = "App Labels",
            ["Models"] = "Clay",
            ["Flight"] = "App Labels UI Clay Models",
            ["Yard"] = "App Labels UI Clay Models",
            ["Menu"] = "App UI Clay Models",
            ["Crowd"] = "App UI Clay Models Flight Yard Menu",
            // The benches and the bakers in the editor stand above the screens.
            ["Workshop"] = "App UI Clay Models Yard",
            ["Editor"] = "Clay Models Yard"
        };

        // These share one assembly, so the compiler lets them name each other, also as Yard.X without a using.
        private static readonly string[] Together = { "Flight", "Yard", "Menu", "Workshop", "Crowd" };

        [Test]
        public void EveryFolderIsItsNamespace()
        {
            foreach (var (folder, name) in new[] { ("Assets/Source", "SpaceJunkyard"), ("Assets/Editor", "SpaceJunkyard.Tests") })
            {
                foreach (var path in Scripts(folder).Where(path => !path.EndsWith("/OutsidePreferencesTests.cs")))
                {
                    var inside = Path.GetDirectoryName(path).Replace('\\', '/').Substring(folder.Length).Replace('/', '.');
                    var said = Regex.Match(File.ReadAllText(path), @"^namespace ([\w.]+)", RegexOptions.Multiline).Groups[1].Value;
                    Assert.AreEqual(name + inside, said, path);
                }
            }
        }

        [Test]
        public void NobodyReachesPastItsBorder()
        {
            var past = new List<string>();
            const string full = @"\bPresentation\.(\w+)";
            var names = string.Join("|", Together);
            var bare = $@"(?:\bPresentation\.|(?<![\w.""])(?=(?:{names})\.[A-Z]))(\w+)";
            foreach (var path in Scripts("Assets/Source"))
            {
                var part = path.StartsWith("Assets/Source/Presentation/") ? path.Split('/')[3] : null;
                if (part != null && !May.ContainsKey(part))
                {
                    past.Add($"{path}: say in this test what {part} may use");
                    continue;
                }
                foreach (Match use in Regex.Matches(File.ReadAllText(path), Together.Contains(part) ? bare : full))
                {
                    var other = use.Groups[1].Value;
                    // The simulation knows nothing of what shows it.
                    if (May.ContainsKey(other) && other != part && (part == null || !May[part].Split(' ').Contains(other)))
                    {
                        past.Add($"{path}: {Root}{other}");
                    }
                }
            }
            CollectionAssert.IsEmpty(past);
        }

        private static IEnumerable<string> Scripts(string folder)
        {
            return Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories).Select(path => path.Replace('\\', '/'))
                .Where(path => !path.EndsWith("/AssemblyInfo.cs"));
        }
    }
}
