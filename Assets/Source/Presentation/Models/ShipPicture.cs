using System;
using System.Collections.Generic;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SpaceJunkyard.Presentation.Models
{
    // The small picture of a design, taken once as it leaves the yard, in the yard's light, and again on the start screen for
    // the ships of a stored game. The flight shows it in the fleet.
    internal static class ShipPicture
    {
        // At least twice the size of a tile's picture on most screens.
        internal const int Pixels = 128;
        private const int Supersampling = 2;
        // How much of the square the ship takes up.
        private const float Fill = 0.94f;
        // Nothing else is ever on it, so nothing else is in the picture.
        private const int Layer = 30;
        // The ship turns around this point in the yard.
        internal static readonly Vector3 Middle = Vector3.up * 0.26f;
        // The way the yard's camera looks.
        internal static readonly Quaternion Facing = new(0.32885814f, 0.18877406f, -0.0672682f, 0.9228714f);

        // A ship that stands nowhere, built for its picture only. The scene needs the light of the yard, as the start screen has.
        // The fittings are what every ship has besides its clay.
        internal static Texture2D Take(Camera camera, ShipBlueprint design, Mesh mesh, Material clay, GameObject wing,
            GameObject[] fittings)
        {
            var ship = new GameObject("Ship for its picture") { hideFlags = HideFlags.HideAndDontSave };
            var brushes = ClayBrushes.Create();
            try
            {
                ClayBrushes.Write(brushes, ShipClay.Build(design));
                var paint = new MaterialPropertyBlock();
                paint.SetTexture(ClayBrushes.Property, brushes);
                ship.AddComponent<MeshFilter>().sharedMesh = mesh;
                var shell = ship.AddComponent<MeshRenderer>();
                shell.sharedMaterial = clay;
                shell.SetPropertyBlock(paint);
                foreach (var fitting in fittings)
                {
                    UnityEngine.Object.Instantiate(fitting, ship.transform, false);
                }
                foreach (var part in design.Parts)
                {
                    if (ShipClay.TryMount(part, out var mast))
                    {
                        ShipClay.Hang(UnityEngine.Object.Instantiate(wing, ship.transform).transform, mast);
                    }
                }
                return Take(camera, ship.transform, Array.Empty<Transform>(), Facing, Middle,
                    PartsInView(design, Facing, true));
            }
            finally
            {
                // It goes at the end of the frame, and the screen must not show it until then.
                ship.SetActive(false);
                CoreUtils.Destroy(ship);
                CoreUtils.Destroy(brushes);
            }
        }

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

        // The box around all parts as an eye turned this way sees them, from the middle. Of the hull only the
        // antenna can come close to the edge of a view, seen from the side, so the rest counts only if asked for. Soft parts melt
        // into seams that swell past them.
        internal static Rect PartsInView(ShipBlueprint blueprint, Quaternion rotation, bool hull = false)
        {
            var (right, up) = (rotation * Vector3.right, rotation * Vector3.up);
            var soft = 0;
            foreach (var part in blueprint.Parts)
            {
                soft += Melts(part) ? 1 : 0;
            }
            // The hull melts first.
            var seam = Swell(soft + 1, blueprint.Blend);
            var antenna = ShipSolid.AntennaBounds;
            var tip = (Vector3)antenna.Piece.Center - Middle;
            var thick = (Vector3)antenna.Block.xyz + Vector3.one * antenna.Block.w;
            var top = new float2(Vector3.Dot(tip, right), Vector3.Dot(tip, up));
            var around = new float2(Vector3.Dot(thick, Abs(right)), Vector3.Dot(thick, Abs(up)));
            var low = math.min(float2.zero, top - around);
            var high = math.max(float2.zero, top + around);
            foreach (var part in blueprint.Parts)
            {
                if (hull || part.Id != ShipClay.Hull)
                {
                    var swell = Melts(part) || part.Id == ShipClay.Hull ? seam : 0;
                    var across = ShipClay.Span(part, right, swell) - Vector3.Dot(Middle, right);
                    var along = ShipClay.Span(part, up, swell) - Vector3.Dot(Middle, up);
                    low = math.min(low, new float2(across.x, along.x));
                    high = math.max(high, new float2(across.y, along.y));
                }
            }
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }

        private static bool Melts(ShipPart part)
        {
            return part.Id != ShipClay.Hull && part.Join == ClayJoin.Soft;
        }

        // How far this many soft pieces, melted one after another, swell past the nearest of them at most. That is when
        // they all lie in one place, each melt adding less than the one before, and it never reaches the blend.
        internal static float Swell(int soft, float blend)
        {
            var swell = 0f;
            for (var i = 1; i < soft && blend > 0; i++)
            {
                var left = 1 - swell / blend;
                swell += left * left * blend / 4;
            }
            return swell;
        }

        internal static Vector3 Abs(Vector3 v)
        {
            return new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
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
