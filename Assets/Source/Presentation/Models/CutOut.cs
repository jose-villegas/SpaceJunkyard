using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation.Models
{
    // Photographs whatever a camera sees on a transparent background, with the post-processing it has.
    internal static class CutOut
    {
        // Less coverage than this is nothing at all in an 8-bit picture.
        internal const float Visible = 1f / 255;

        // Premultiplied linear colour and coverage, one per picture pixel.
        internal static Color[] Take(Camera camera, int pixels, int supersampling)
        {
            var size = pixels * supersampling;
            return Coverage(Shoot(camera, Color.black, size), Shoot(camera, Color.grey, size), pixels, supersampling);
        }

        // As a picture file or a texture stores it.
        internal static Color Straight(Color premultiplied)
        {
            if (premultiplied.a < Visible)
            {
                return Color.clear;
            }
            var linear = premultiplied / premultiplied.a;
            return new Color(Mathf.LinearToGammaSpace(Mathf.Clamp01(linear.r)), Mathf.LinearToGammaSpace(Mathf.Clamp01(linear.g)),
                Mathf.LinearToGammaSpace(Mathf.Clamp01(linear.b)), premultiplied.a);
        }

        private static Color[] Shoot(Camera camera, Color background, int size)
        {
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = background;
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(size, size,
                GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.D32_SFloat_S8_UInt));
            var active = RenderTexture.active;
            var image = new Texture2D(size, size, TextureFormat.RGBAFloat, false, true);
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                image.Apply();
                return image.GetPixels();
            }
            finally
            {
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                CoreUtils.Destroy(image);
            }
        }

        // The same thing in front of two backgrounds. How much of the background shows through is its transparency, and
        // whatever post-processing applies stays in the colour.
        private static Color[] Coverage(Color[] dark, Color[] grey, int pixels, int supersampling)
        {
            var size = pixels * supersampling;
            var result = new Color[pixels * pixels];
            var behind = dark[0];
            var step = grey[0] - dark[0];
            for (var y = 0; y < pixels; y++)
            {
                for (var x = 0; x < pixels; x++)
                {
                    var color = Color.clear;
                    for (var i = 0; i < supersampling * supersampling; i++)
                    {
                        var at = (y * supersampling + i / supersampling) * size + x * supersampling + i % supersampling;
                        color += Cover(dark[at], grey[at], behind, step);
                    }
                    result[y * pixels + x] = color / (supersampling * supersampling);
                }
            }
            return result;
        }

        // Premultiplied linear colour and coverage of one sample.
        private static Color Cover(Color dark, Color grey, Color behind, Color step)
        {
            var through = ((grey.r - dark.r) / step.r + (grey.g - dark.g) / step.g + (grey.b - dark.b) / step.b) / 3;
            var alpha = Mathf.Clamp01(1 - through);
            var color = dark - behind * (1 - alpha);
            return new Color(Mathf.Max(0, color.r), Mathf.Max(0, color.g), Mathf.Max(0, color.b), alpha);
        }
    }
}
