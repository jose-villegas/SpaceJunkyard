using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace SpaceJunkyard.Presentation.Editor
{
    // A game without one of its parts would stop at the start, so it is not built at all.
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
            foreach (var path in Directory.GetFiles("Assets", "*.part", SearchOption.AllDirectories))
            {
                if (AssetDatabase.LoadAssetAtPath<BakedPart>(path) == null)
                {
                    throw new BuildFailedException($"{path.Replace('\\', '/')} was refused. Import it again to see why.");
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
    }
}
