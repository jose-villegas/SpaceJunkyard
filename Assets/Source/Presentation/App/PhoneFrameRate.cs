using UnityEngine;

namespace SpaceJunkyard.Presentation.App
{
    // Phones and tablets draw 30 frames a second unless told otherwise. Desktops and the editor keep their own pace.
    internal static class PhoneFrameRate
    {
        internal const int Frames = 60;

        // The platform that a test stands in for.
        internal static RuntimePlatform? Platform { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Begin()
        {
            // The real platform, not the Device Simulator's, which would slow the editor down.
            if ((Platform ?? Application.platform) is RuntimePlatform.Android or RuntimePlatform.IPhonePlayer)
            {
                Application.targetFrameRate = Frames;
            }
        }
    }
}