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
            _cheats = new CheatScreen(_menu.parent) { Remember = RememberVolumes };
            GameCheats.Enter("Start", _cheats);
        }

        private System.Action RememberVolumes()
        {
            var (effects, ambience) = (_effects.Value, _ambience.Value);
            return () => (_effects.Value, _ambience.Value) = (effects, ambience);
        }

        partial void LeaveCheats()
        {
            _cheats?.Dispose();
        }
#endif
    }
}
