using Shared.Sound;
using UnityEngine;

namespace SpaceJunkyard.Presentation.App
{
    // Every sound of the game and how it plays. One without a clip is silent.
    internal sealed class SoundBook : ScriptableObject
    {
        [Header("Everywhere")]
        public Sound Ambience = new();
        public Sound Tap = new();
        public Sound Refuse = new();

        [Header("Yard")]
        public Sound Pick = new();
        public Sound Place = new();
        public Sound Remove = new();
        public Sound Launch = new();
        public Sound Refit = new();

        [Header("Flight")]
        public Sound Burn = new();
        public Sound Cell = new();
        public Sound Sale = new();
        public Sound Refuel = new();
        public Sound BatteryLow = new();
        public Sound BatteryEmpty = new();
    }
}
