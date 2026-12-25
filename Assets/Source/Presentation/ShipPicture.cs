using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SpaceJunkyard.Presentation
{
    // The small picture of a design, taken once as it leaves the yard, in the yard's light. The flight shows it in the fleet.
    internal static class ShipPicture
    {
        // At least twice the size of a tile's picture on most screens.
        internal const int Pixels = 128;
        private const int Supersampling = 2;
        // How much of the square the ship takes up.
        private const float Fill = 0.94f;
        // Nothing else is ever on it, so nothing else is in the picture.
        private const int Layer = 30;

        // Everything below the root as the yard shows it, except what belongs to the yard's own guides. The ship stands
        // straight for it, however the player turned it. The frame is where it lies as seen this way, from the point it is
        // measured from. Null where a camera cannot be read back.
        internal static Texture2D Take(Camera yard, Transform ship, Transform[] guides, Quaternion facing, Vector3 middle, Rect frame)
        {
            if (!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf))
            {
                return null;
            }
            var start = Time.realtimeSinceStartupAsDouble;
            var layers = new List<(GameObject Item, int Layer)>();
            var eye = new GameObject("Ship picture") { hideFlags = HideFlags.HideAndDontSave };
            ship.GetPositionAndRotation(out var place, out var turn);
            try
            {
                ship.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                foreach (var renderer in ship.GetComponentsInChildren<Renderer>())
                {
                    if (!Array.Exists(guides, renderer.transform.IsChildOf))
                    {
                        layers.Add((renderer.gameObject, renderer.gameObject.layer));
                        renderer.gameObject.layer = Layer;
                    }
                }
                return Print(CutOut.Take(Aim(eye, yard, facing, middle, frame), Pixels, Supersampling));
            }
            catch (Exception error)
            {
                // A ship never stays in the yard for want of its picture.
                Debug.LogException(error);
                return null;
            }
            finally
            {
                ship.SetPositionAndRotation(place, turn);
                foreach (var (item, layer) in layers)
                {
                    item.layer = layer;
                }
                CoreUtils.Destroy(eye);
                if (Debug.isDebugBuild && !Application.isEditor)
                {
                    Debug.Log($"Ship picture: {1000 * (Time.realtimeSinceStartupAsDouble - start):F0} ms");
                }
            }
        }

        private static Camera Aim(GameObject eye, Camera yard, Quaternion facing, Vector3 middle, Rect frame)
        {
            var camera = eye.AddComponent<Camera>();
            camera.CopyFrom(yard);
            camera.enabled = false;
            camera.cullingMask = 1 << Layer;
            camera.rect = new Rect(0, 0, 1, 1);
            camera.aspect = 1;
            camera.orthographicSize = Mathf.Max(frame.width, frame.height) / (2 * Fill);
            var place = middle + facing * new Vector3(frame.center.x, frame.center.y, -20);
            camera.transform.SetPositionAndRotation(place, facing);
            var (look, data) = (yard.GetUniversalAdditionalCameraData(), camera.GetUniversalAdditionalCameraData());
            data.renderPostProcessing = look.renderPostProcessing;
            data.volumeLayerMask = look.volumeLayerMask;
            data.volumeTrigger = look.volumeTrigger;
            data.antialiasing = AntialiasingMode.None;
            data.dithering = false;
            return camera;
        }

        private static Texture2D Print(Color[] colors)
        {
            for (var i = 0; i < colors.Length; i++)
            {
                colors[i] = CutOut.Straight(colors[i]);
            }
            // Nothing in a scene holds it, and it outlives the yard.
            var picture = new Texture2D(Pixels, Pixels, TextureFormat.RGBA32, true)
            {
                name = "Ship picture", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp
            };
            picture.SetPixels(colors);
            picture.Apply(true, true);
            return picture;
        }
    }
}
