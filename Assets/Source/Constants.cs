using System;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")]

namespace SpaceJunkyard
{
    public static class Constants
    {
        // Gravitational Constant. Units dyne-cm^2/g^2
        public const double GRAV = 6.6720e-08;

        public const double PI = Math.PI;
        public const double GAME_AU_UNIT = 149.5978707;
    }
}