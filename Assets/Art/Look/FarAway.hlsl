#ifndef SPACE_JUNKYARD_FAR_AWAY
#define SPACE_JUNKYARD_FAR_AWAY

// The same place on the screen, behind everything a camera can see but not cut off by its far plane.
float4 FarAway(float4 clip)
{
    #if UNITY_REVERSED_Z
        clip.z = 0;
    #else
        clip.z = clip.w * 0.999999;
    #endif
    return clip;
}

// Moves a corner of something round on the screen, by tangents of the angle from the middle of the view. Unlike a ball it
// stays round towards the edges, where the view stretches everything.
float2 Beside(float2 tangent, float w)
{
    return tangent * UNITY_MATRIX_P._m00_m11 * w;
}
#endif
