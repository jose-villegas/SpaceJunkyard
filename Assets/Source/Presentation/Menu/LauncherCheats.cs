using SpaceJunkyard.Presentation.App;

namespace SpaceJunkyard.Presentation.Menu
{
    internal sealed partial class Launcher
    {
        partial void EnterCheats();
        partial void LeaveCheats();

#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
        [UnityEngine.SerializeField] private Shared.Cheats.CheatSkin _cheatSkin;
        private CheatScreen _cheats;

        partial void EnterCheats()
        {
            GameCheats.Mount(_cheatSkin);
            _cheats = new CheatScreen(_menu.parent) { Remember = _settingsScreen.RememberVolumes };
            GameCheats.Enter("Start", _cheats);
        }

        partial void LeaveCheats()
        {
            _cheats?.Dispose();
        }
#endif
    }
}
