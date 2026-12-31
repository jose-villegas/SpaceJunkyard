using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Clay
{
    // How a part stands on the clay, along its own axes.
    internal struct PartStand
    {
        // Between the pivot and an end the part leans on the corner, so points on the way there may touch as well.
        private const int Steps = 4;

        // Away from what it stands on, and where its front looks.
        internal float3 Out;
        internal float3 Front;
        // Lies level with the clay.
        internal float3 Pivot;
        // The same along x at the lower and the upper end. Zero where that end cannot touch.
        internal float2 Ends;
        internal bool Engine;
        // The centre of mass of its clay. A ring turns it about this.
        internal float3 Mass;
        // Panels that fold up belong on top.
        internal bool Rig;

        internal readonly bool Long => math.any(Ends != 0);

        // Holds the front along x, and what it stands on below z.
        internal readonly quaternion Frame => new(new float3x3(Front, math.cross(Out, Front), Out));

        // Whether the flame goes into clay that faces this way.
        internal readonly bool Burns(quaternion turn, float3 normal)
        {
            return Engine && math.dot(normal, math.rotate(turn, Front)) > 0.7071f;
        }

        // Every point that may touch, the pivot first.
        internal readonly FixedList128Bytes<float3> Feet()
        {
            var feet = new FixedList128Bytes<float3>();
            feet.Add(Pivot);
            for (var side = 0; side < 2; side++)
            {
                for (var i = 1; i <= Steps && Ends[side] != 0; i++)
                {
                    feet.Add(math.lerp(Pivot, End(side), (float)i / Steps));
                }
            }
            return feet;
        }

        internal readonly float3 End(int side)
        {
            return new float3(Ends[side], 0, 0);
        }
    }
}
