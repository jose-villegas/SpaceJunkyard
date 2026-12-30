using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Presentation.Editor
{
    // A game without one of its parts would stop at the start, and one without its planet has nothing to orbit, so neither is built.
    internal sealed class PartBuildCheck : IPreprocessBuildWithReport
    {
        private const string Folder = "Assets";
        private const string Parts = "*.part";
        private const string Planets = "*.planet";
        private const string Yards = "*.yard";

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            Check();
        }

        // Names the file or the part that is wrong.
        internal static void Check()
        {
            ExpectImported<BakedPart>(Parts);
            ExpectImported<BakedPlanet>(Planets);
            ExpectImported<TextAsset>(Yards);
            ExpectEachIdOnce();
            var parts = YardCheck.AllParts();
            foreach (var path in Files(Yards))
            {
                var yard = YardDefinition.Read(File.ReadAllText(path));
                var problems = YardCheck.Problems(yard, parts);
                if (problems.Count != 0)
                {
                    throw new BuildFailedException($"{path}: {string.Join(Environment.NewLine, problems)}");
                }
            }
            try
            {
                PartLibrary.Load();
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException)
            {
                throw new BuildFailedException($"The parts in Resources/Parts do not fit the catalogue. {e.Message}");
            }
        }

        private static void ExpectImported<T>(string files) where T : Object
        {
            foreach (var path in Files(files))
            {
                if (AssetDatabase.LoadAssetAtPath<T>(path) == null)
                {
                    throw new BuildFailedException($"{path.Replace('\\', '/')} was refused. Import it again to see why.");
                }
            }
        }

        // Ships, yards and stations name parts by their Id, and a part of the kit may be sold one day. So an Id belongs to one
        // part, in whatever folder it lies.
        private static void ExpectEachIdOnce()
        {
            foreach (var files in Files(Parts).GroupBy(Path.GetFileNameWithoutExtension).Where(files => files.Count() > 1))
            {
                throw new BuildFailedException($"Two parts have the Id {files.Key}: {string.Join(" and ", files).Replace('\\', '/')}.");
            }
        }

        private static string[] Files(string files)
        {
            return Directory.GetFiles(Folder, files, SearchOption.AllDirectories);
        }
    }
}
