using SpaceJunkyard.Presentation.App;

namespace SpaceJunkyard.Presentation.Flight
{
    // The system may end an app that is out of sight without another word.
    internal sealed partial class SalvageHud
    {
        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                SaveNow();
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
            {
                SaveNow();
            }
        }

        private void OnApplicationQuit()
        {
            SaveNow();
        }

        private static void SaveNow()
        {
            Unity.Entities.World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<AutoSaveSystem>()?.SaveNow();
        }
    }
}
