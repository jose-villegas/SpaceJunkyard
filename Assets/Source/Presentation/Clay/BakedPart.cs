using System;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Clay
{
    // A part definition worked out to plain numbers, along the part's own axes. Copies lie evenly around the place that is given.
    internal sealed class BakedPart : ScriptableObject
    {
        // The one that all others hang on.
        public bool Hull;
        // Half the box around all of its clay, and the radius of a ball that holds this box.
        public float3 Size;
        public float Bound;
        // Half length and radius of a capsule along x around it.
        public float Spine;
        public float Thickness;
        // Linear pigment.
        public float3 Color;
        // Each one joins what came before it. The dents go into the first one before the next joins.
        public PartShape[] Shapes;
        public PartDent[] Dents;
        // Too fine for the clay. These only bend the light.
        public PartDent[] Grooves;
        // Later ones cover earlier ones.
        public PartMark[] Marks;
        // Convex parts that hold all of its clay, and with dents a tighter set that fills them only half.
        public SolidPart[] Solids;
        public SolidPart[] HalfFilled;
        // Where its exhaust leaves it, along x. Zero without an engine.
        public float3 Flame;
        // Away from what it stands on, and where its front looks. Zero for the hull.
        public float3 Out;
        public float3 Front;
        // Lies level with the clay it stands on.
        public float3 Pivot;
        // The centre of mass of its clay. It turns about this.
        public float3 Mass;
        // The same as the pivot along x at its lower and its upper end. Zero where that end cannot touch.
        public float2 Ends;
        // A model of the game that moves on the clay, and where it is hung up. Empty for most parts.
        public string Rig;
        public float3 RigPlace;
    }

    // A block of this inner half size with everything within a radius of it. With a disc or a ring it is round about x
    // instead: only x of the inner size counts.
    [Serializable]
    internal struct PartShape
    {
        public float3 Place;
        public float3 Inner;
        public float Round;
        // Inner radius of a cylinder.
        public float Disc;
        // Radius of the circle that a ring goes round.
        public float Ring;
        // Takes its space out of what came before.
        public bool Cuts;
        // How far the join, or the rim of a cut, is rounded. Zero is crisp.
        public float Soft;
        public float3 Step;
        public int Copies;
    }

    // Pressed in all round the long sides, across x.
    [Serializable]
    internal struct PartDent
    {
        public float Place;
        public float Step;
        public int Copies;
        // Half the width of the flat bottom, and of the slope on either side.
        public float Flat;
        public float Soft;
        public float Depth;
        // A distance may not change faster than the point moves. On the slopes it would, by up to this much.
        public float Slope;
    }

    // Paint inside a rounded block. Where a mark has no end the block goes on far past every part.
    [Serializable]
    internal struct PartMark
    {
        public float3 Place;
        public float3 Inner;
        public float Round;
        public float3 Color;
        public float3 Step;
        public int Copies;
    }
}
