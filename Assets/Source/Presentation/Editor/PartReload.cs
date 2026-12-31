using System.Linq;
using SpaceJunkyard.Presentation.Clay;
using UnityEditor;

namespace SpaceJunkyard.Presentation.Editor
{
    // Fills the table of parts again when scripts or parts were loaded anew. In Play Mode jobs may be reading it, so there it
    // waits for the end of that.
    internal sealed class PartReload : AssetPostprocessor
    {
        private static bool _late;

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom, bool didDomainReload)
        {
            if (didDomainReload)
            {
                EditorApplication.playModeStateChanged += AfterPlaying;
            }
            if (!didDomainReload && !imported.Concat(deleted).Concat(moved).Any(IsPart))
            {
                return;
            }
            _late = EditorApplication.isPlaying;
            if (!_late)
            {
                PartLibrary.Load();
            }
        }

        private static bool IsPart(string path)
        {
            return path.EndsWith(".part") || path.EndsWith("/Resources/Modules.asset");
        }

        private static void AfterPlaying(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode && _late)
            {
                _late = false;
                PartLibrary.Load();
            }
        }
    }
}
