using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;

namespace SpaceJunkyard.Presentation.Editor
{
    internal static class GeneratedFiles
    {
        private const string List = "Assets/Editor/GeneratedFiles.txt";
        private const string Instructions = "Docs/Setup/Generated.md";
        private const string CommentPrefix = "#";
        private const int Columns = 5;

        [MenuItem("SpaceJunkyard/Record generated files")]
        private static void Record()
        {
            var menu = new GenericMenu();
            foreach (var (line, entry) in Entries(File.ReadAllLines(List)))
            {
                menu.AddItem(new UnityEngine.GUIContent(entry[0]), false, () => Record(line, entry[0]));
            }
            menu.ShowAsContext();
        }

        internal static IEnumerable<string> Problems()
        {
            foreach (var (_, entry) in Entries(File.ReadAllLines(List)))
            {
                var name = entry[0];
                if (entry[1] != Digest(entry[3]))
                {
                    yield return $"{name}: sources changed. Rebuild and record the result as in {Instructions}.";
                }
                if (entry[2] != Digest(entry[4]))
                {
                    yield return $"{name}: outputs changed. Rebuild and record the result as in {Instructions}.";
                }
            }
        }

        private static void Record(int line, string group)
        {
            var lines = File.ReadAllLines(List);
            var (index, entry) = Entries(lines).Single(item => item.Entry[0] == group);
            if (index != line)
            {
                throw new InvalidOperationException("The generated files list changed. Reopen the menu.");
            }
            entry[1] = Digest(entry[3]);
            entry[2] = Digest(entry[4]);
            lines[index] = string.Join("|", entry);
            File.WriteAllText(List, string.Join("\n", lines) + "\n");
            AssetDatabase.ImportAsset(List);
        }

        private static IEnumerable<(int Index, string[] Entry)> Entries(string[] lines)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index];
                if (line.Length == 0 || line.StartsWith(CommentPrefix, StringComparison.Ordinal))
                {
                    continue;
                }
                var entry = line.Split('|');
                if (entry.Length != Columns || entry.Any(string.IsNullOrEmpty) || !names.Add(entry[0]))
                {
                    throw new InvalidDataException($"{List}:{index + 1} needs a unique group, two fingerprints, sources and outputs.");
                }
                yield return (index, entry);
            }
            if (names.Count == 0)
            {
                throw new InvalidDataException($"{List} has no generated files.");
            }
        }

        private static string Digest(string patterns)
        {
            var paths = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var pattern in patterns.Split(';'))
            {
                var matches = Directory.GetFiles(Path.GetDirectoryName(pattern), Path.GetFileName(pattern));
                if (matches.Length == 0)
                {
                    throw new FileNotFoundException($"No files match {pattern} in {List}.");
                }
                foreach (var match in matches)
                {
                    paths.Add(match.Replace('\\', '/'));
                }
            }
            var text = new StringBuilder();
            foreach (var path in paths)
            {
                text.Append(path).Append('|').Append(Fingerprint.Contents(path)).Append('\n');
            }
            return Fingerprint.Digest(Encoding.UTF8.GetBytes(text.ToString()));
        }
    }
}
