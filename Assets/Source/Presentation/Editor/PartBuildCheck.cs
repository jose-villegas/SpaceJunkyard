using System;
using System.IO;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Models;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace SpaceJunkyard.Presentation.Editor
{
    // A game without one of its parts would stop at the start, and one without its planet has nothing to orbit, so neither is built.
    internal sealed class PartBuildCheck : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            Check();
        }

        // Names the file or the part that is wrong.
        internal static void Check()
        {
            ExpectImported<BakedPart>("*.part");
            ExpectImported<BakedPlanet>("*.planet");
            try
            {
                PartLibrary.Load();
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException)
            {
                throw new BuildFailedException($"The parts in Resources/Parts do not fit the catalogue. {e.Message}");
            }
        }

        private static void ExpectImported<T>(string files) where T : UnityEngine.Object
        {
            foreach (var path in Directory.GetFiles("Assets", files, SearchOption.AllDirectories))
            {
                if (AssetDatabase.LoadAssetAtPath<T>(path) == null)
                {
                    throw new BuildFailedException($"{path.Replace('\\', '/')} was refused. Import it again to see why.");
                }
            }
        }
    }
}
