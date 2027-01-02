using System;
using System.Collections.Generic;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation.Yard
{
    // The dock behind the ship: one view, sharpest around the platform, with the light of its lamps in it. Only the ship
    // moves, and only its shadow is worked out here. The ship keeps its place on the screen and the dock sinks below it, so
    // that nothing of the ship reaches the platform. Places are in the dock's own space: up is up, and the ship turns above
    // the middle of the platform.
    internal sealed class YardDock : IDisposable
    {
        // The dock is seen from this far above and around. The ship stands level on it when seen from there too.
        internal const float Pitch = 29;
        internal const float Yaw = 31.8f;
        // The flat top of the platform, and the room left between it and the ship.
        internal const float Top = -2.78f;
        internal const float Room = 0.35f;
        // How long the dock takes to its new height after the ship has changed.
        internal const float SettleSeconds = 0.4f;
        // How far from its middle the top can be in shadow.
        private const float Rim = 4.1f;
        // Turns of the ship that are looked at for its lowest point.
        private const int Turns = 24;
        // How high the middle of the picture is.
        internal const float MiddleHeight = 0.1f;
        // Behind everything a ship can have, and before the sky.
        private const float Behind = 15;
        // Half the lamp's view for each unit of the way, which holds the platform and no more, and how near and far it sees.
        private const float LampReach = 0.36f;
        private const float LampNear = 1;
        private const float LampFar = 24;
        private const float WideLampFar = 42;
        private const int LampPixels = 1024;
        // The shadow on the top, seen from above, and how wide a square it covers.
        private const int ShadePixels = 256;
        private const float ShadeWide = 8.4f;
        // How wide a square of the ship is seen from above and from how high over the top, which holds all that can throw a
        // shadow on it.
        private const int AbovePixels = 256;
        private const float AboveWide = 12;
        private const float AboveDeep = 30;
        // How far from the middle of the top the soft spot can go.
        private const float SpotReach = 6;
        // How far from the middle of the platform the spot may lie, of its own size.
        private const float SpotOff = 0.7f;
        // The passes of the shader after the one that draws the picture.
        private const int ShipPass = 1;
        private const int ShadePass = 2;
        private const int SpotPass = 3;
        // The group of textures that the picture is in, whose size can be limited.
        private const string PictureGroup = "Dock";

        // What the picture shows, in units of the yard.
        internal static readonly Vector2 Size = new(32, 14.4f);
        internal static readonly int BoundsId = Shader.PropertyToID("_AroundBounds");
        internal static readonly int AroundId = Shader.PropertyToID("_Around");
        internal static readonly int LampShareId = Shader.PropertyToID("_LampShare");
        internal static readonly int OverheadShareId = Shader.PropertyToID("_OverheadShare");
        internal static readonly int OverheadLightId = Shader.PropertyToID("_OverheadLight");
        internal static readonly int OverheadWayId = Shader.PropertyToID("_OverheadWay");
        private static readonly int MiddleUv = Shader.PropertyToID("_MiddleUV");
        // The lamp of the picture that throws the ship's shadow. In the file of the yard it says Key.
        private static readonly Vector3 OriginalLamp = new(-6.6493f, 8.7724f, 0.8751f);
        internal static readonly Vector3 Lamp = new(-16.3027f, 21.6533f, 2.1455f);
        private static readonly Quaternion Facing = Quaternion.Euler(Pitch, Yaw, 0);
        private static readonly int ToLamp = Shader.PropertyToID("_DockToLamp");
        private static readonly int ShipDepth = Shader.PropertyToID("_DockShip");
        private static readonly int LampDepth = Shader.PropertyToID("_DockLampDepth");
        private static readonly int ShipAbove = Shader.PropertyToID("_DockShipAbove");
        private static readonly int Above = Shader.PropertyToID("_DockAbove");
        private static readonly int OverSpot = Shader.PropertyToID("_DockOverSpot");
        private static readonly int Flat = Shader.PropertyToID("_DockFlat");
        private static readonly int Spot = Shader.PropertyToID("_DockSpot");
        private static readonly int Shadow = Shader.PropertyToID("_Shadow");
        private static readonly int TopFrom = Shader.PropertyToID("_TopFrom");
        private static readonly int TopAlong = Shader.PropertyToID("_TopAlong");
        private static readonly int[] Pictures = { Shader.PropertyToID("_BaseMap"), LampShareId, OverheadShareId, AroundId };

        private readonly Transform _picture;
        private readonly Material _look;
        private readonly Quaternion _camera;
        private readonly Vector2 _offset;
        private readonly RenderTexture _ship;
        private readonly RenderTexture _above;
        // Red by the lamp, green from above.
        private readonly RenderTexture _shade;
        private readonly CommandBuffer _commands = new() { name = "Shadow on the dock" };
        private readonly List<MeshFilter> _shapes = new();
        // From the dock to the lamp's view as a picture is read, and as this device draws one.
        private readonly Matrix4x4 _seen;
        private readonly Matrix4x4 _drawn;
        private readonly Vector4 _depth;
        private readonly Vector3 _lamp;
        // The same from above, and how the depth there becomes height over the top.
        private readonly Matrix4x4 _drawnAbove;
        private readonly Vector2 _heightAbove;
        // How far sideways the light from above goes for each unit down, and how far it spreads. 0: there is none.
        private readonly Vector2 _slope;
        private readonly float _spread;
        // Docks that are there. The next yard may open before the last one is gone.
        private static int _docks;
        // The ship and tilt that the reach below its middle was measured for.
        private (int Revision, float Pitch) _measuredFor = (-1, 0);
        private float _below;
        // What was left of the way to a new height when the ship changed, and how long ago that was.
        private int _revision = -1;
        private float _left;
        private float _since;
        private (float Height, Vector2 View, int Revision, int Clay, bool Ship) _shownFor;

        // How high the middle of the ship is above the dock's own.
        internal float Height { get; private set; }
        // How often the shadow was drawn. At rest it is not.
        internal int Drawings { get; private set; }
        internal RenderTexture Shade => _shade;

        // The picture always faces the yard's camera, which never turns.
        internal YardDock(MeshRenderer picture, Quaternion camera)
        {
            (_picture, _look, _camera) = (picture.transform, picture.sharedMaterial, camera);
            _picture.rotation = camera;
            var bounds = _look.GetVector(BoundsId);
            var wide = bounds.z > 0 && _look.GetTexture(AroundId) != null;
            if (!wide)
            {
                bounds = new Vector4(0, 0, Size.x, Size.y);
            }
            _offset = new Vector2(bounds.x, bounds.y);
            _picture.localScale = new Vector3(bounds.z, bounds.w, 1);
            _ship = new RenderTexture(new RenderTextureDescriptor(LampPixels, LampPixels, GraphicsFormat.None, GraphicsFormat.D16_UNorm))
            {
                name = "Ship from the lamp", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point
            };
            _above = new RenderTexture(new RenderTextureDescriptor(AbovePixels, AbovePixels, GraphicsFormat.None, GraphicsFormat.D16_UNorm))
            {
                name = "Ship from above", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point
            };
            _shade = new RenderTexture(ShadePixels, ShadePixels, GraphicsFormat.R8G8_UNorm, GraphicsFormat.None)
            {
                name = "Shadow on the dock", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp
            };
            _lamp = wide ? Lamp : OriginalLamp;
            var way = Vector3.up * Top - _lamp;
            var view = Matrix4x4.TRS(_lamp, Quaternion.LookRotation(way, Vector3.up), new Vector3(1, 1, -1)).inverse;
            var lens = Matrix4x4.Perspective(2 * Mathf.Atan(LampReach) * Mathf.Rad2Deg, 1, LampNear, wide ? WideLampFar : LampFar);
            var device = GL.GetGPUProjectionMatrix(lens, true);
            (_seen, _drawn) = (lens * view, device * view);
            _depth = DepthOf(device);
            var above = _look.GetVector(OverheadWayId);
            if (above.y > 0)
            {
                (_slope, _spread) = (new Vector2(above.x, above.z) / above.y, above.w);
                var deep = GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-AboveWide / 2, AboveWide / 2, -AboveWide / 2, AboveWide / 2, 0, AboveDeep), true);
                (_drawnAbove, _heightAbove) = (deep * FromAbove(_slope), HeightOf(deep));
            }
            picture.SetPropertyBlock(Place(_shade, bounds));
            _docks++;
        }

        public void Dispose()
        {
            _commands.Dispose();
            foreach (var picture in new[] { _ship, _above, _shade })
            {
                picture.Release();
                CoreUtils.Destroy(picture);
            }
            _docks--;
            if (_docks == 0)
            {
                try
                {
                    Unload();
                }
                finally
                {
                    // Not before, or the pictures would load once more in full.
                    PictureQuality.Halve(PictureGroup, 0);
                }
            }
        }

        // Puts the dock below the ship. While a part is held it stands still, or everything would move under the finger, and
        // any other change of the ship takes it to its new height within moments.
        internal void Follow(in ClayField field, ShipBlueprint design, int revision, float pitch, bool held, float seconds)
        {
            if (!held)
            {
                if (_measuredFor != (revision, pitch))
                {
                    _measuredFor = (revision, pitch);
                    _below = Below(field, design, pitch);
                }
                var goal = Top + Room + _below;
                if (_revision != revision)
                {
                    _left = _revision < 0 ? 0 : Height - goal;
                    (_revision, _since) = (revision, 0);
                }
                _since += seconds;
                Height = goal + _left * (1 - Mathf.SmoothStep(0, 1, _since / SettleSeconds));
            }
            var up = (MiddleHeight - Height) * Mathf.Cos(Pitch * Mathf.Deg2Rad);
            _picture.position = Shipyard.Middle + _camera * new Vector3(_offset.x, up + _offset.y, Behind);
        }

        // Draws the shadow again if anything about the ship is new: how high and how turned it is, its parts, or the clay
        // that shows. The yard's guides throw none.
        internal void Cast(Transform ship, Transform[] guides, ShipBlueprint design, Vector2 view, int revision, int clay)
        {
            var quality = DockQuality.Current;
            PictureQuality.Halve(PictureGroup, quality.Halvings);
            var now = (Height, view, revision, clay, quality.ShipShadow);
            if (now == _shownFor && _shade.IsCreated() && _ship.IsCreated() == quality.ShipShadow)
            {
                return;
            }
            _shownFor = now;
            Drawings++;
            _commands.Clear();
            _commands.SetGlobalVector(Flat, new Vector4(Top, ShadeWide, ShadePixels, LampPixels));
            if (quality.ShipShadow)
            {
                DrawShip(ship, guides);
            }
            else
            {
                _ship.Release();
                _above.Release();
                var outline = Outline(design, view);
                _commands.SetGlobalVector(Spot, SpotUnder(outline));
                _commands.SetGlobalVector(OverSpot, SpotStraightUnder(outline));
            }
            _commands.SetRenderTarget(_shade, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
            _commands.DrawProcedural(Matrix4x4.identity, _look, quality.ShipShadow ? ShadePass : SpotPass, MeshTopology.Triangles, 3);
            Graphics.ExecuteCommandBuffer(_commands);
        }

        // How far the ship reaches below its middle at this tilt, whichever way it is turned. So turning alone never moves
        // the dock.
        internal static float Below(in ClayField field, ShipBlueprint design, float pitch)
        {
            using var below = new NativeReference<float>(Allocator.TempJob);
            new Lowest
            {
                Field = field, Wings = ShipClay.Masts(design), Middle = Shipyard.Middle, Tilt = math.radians(pitch - Pitch),
                Swell = Swell(field), Below = below
            }.Run();
            return below.Value;
        }

        // Scale and offset from the whole hall to the sharp picture, both measured from their centres.
        internal static Vector4 Mapping(Vector4 bounds)
        {
            return new Vector4(bounds.z / Size.x, bounds.w / Size.y, bounds.x / Size.x, bounds.y / Size.y);
        }

        private void DrawShip(Transform ship, Transform[] guides)
        {
            ship.GetComponentsInChildren(false, _shapes);
            DrawShapes(_ship, _drawn * FromYard(), guides);
            if (_spread > 0)
            {
                DrawShapes(_above, _drawnAbove * FromYard(), guides);
                _commands.SetGlobalTexture(ShipAbove, _above, RenderTextureSubElement.Depth);
            }
            _commands.SetGlobalVector(Above, new Vector4(_heightAbove.x, _heightAbove.y, 1 / AboveWide, _spread * (Height - Top) / AboveWide));
            _commands.SetGlobalMatrix(ToLamp, _seen);
            _commands.SetGlobalVector(LampDepth, _depth);
            _commands.SetGlobalTexture(ShipDepth, _ship, RenderTextureSubElement.Depth);
        }

        private void DrawShapes(RenderTexture picture, Matrix4x4 toLight, Transform[] guides)
        {
            _commands.SetRenderTarget(picture, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.DontCare,
                RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
            _commands.ClearRenderTarget(true, false, Color.clear);
            foreach (var shape in _shapes)
            {
                if (Shows(shape, guides))
                {
                    _commands.SetGlobalMatrix(ToLamp, toLight * shape.transform.localToWorldMatrix);
                    for (var part = 0; part < shape.sharedMesh.subMeshCount; part++)
                    {
                        _commands.DrawMesh(shape.sharedMesh, Matrix4x4.identity, _look, part, ShipPass);
                    }
                }
            }
        }

        // A refit closes over a flight that goes on, and closing a scene leaves its pictures in memory. The material goes with
        // them, so that the next yard loads both anew.
        private void Unload()
        {
            var pictures = Array.ConvertAll(Pictures, _look.GetTexture);
            Resources.UnloadAsset(_look);
            foreach (var picture in pictures)
            {
                if (picture != null)
                {
                    Resources.UnloadAsset(picture);
                }
            }
        }

        // Turns a way in the dock's own space into the yard, whose camera looks this way.
        internal static Quaternion ToYard(Quaternion camera) => camera * Quaternion.Inverse(Facing);

        // From where things are in the yard to where that is in the dock.
        private Matrix4x4 FromYard()
        {
            return Matrix4x4.Translate(Vector3.up * Height) * Matrix4x4.Rotate(Facing * Quaternion.Inverse(_camera)) *
                Matrix4x4.Translate(-Shipyard.Middle);
        }

        // Middle and half size of the spot that stands for the shadow: the ship's outline from above, as the lamp throws it
        // from the ship's lowest point and from its middle. The lamp is off to one side, so these lie apart.
        internal Vector4 SpotUnder(Rect outline)
        {
            var (low, high) = (Thrown(outline, Top + Room), Thrown(outline, Height));
            // What is thrown far beyond the platform would leave the middle of the spot there too.
            var from = Vector2.Max(Vector2.Min(low.min, high.min), Vector2.one * -SpotReach);
            var to = Vector2.Min(Vector2.Max(low.max, high.max), Vector2.one * SpotReach);
            var spot = Rect.MinMaxRect(from.x, from.y, to.x, to.y);
            // From high up the shadow would fall beside the platform. Some of it stays below the ship, or the ship seems lost.
            var (middle, half) = (spot.center, Vector2.Max(spot.size / 2, Vector2.one * Mathf.Epsilon));
            middle /= Mathf.Max(1, new Vector2(middle.x / half.x, middle.y / half.y).magnitude / SpotOff);
            return new Vector4(middle.x, middle.y, half.x, half.y);
        }

        // The ship as the dock sees it from straight above.
        internal static Rect Outline(ShipBlueprint design, Vector2 view)
        {
            var fromDock = Quaternion.Euler(view.x, view.y, 0) * Quaternion.Inverse(Facing);
            return ShipPicture.PartsInView(design, fromDock * Quaternion.LookRotation(Vector3.down, Vector3.forward), true);
        }

        // The same for the light from above, which throws the outline as large as it is.
        private Vector4 SpotStraightUnder(Rect outline)
        {
            var height = Height - Top;
            var middle = outline.center - _slope * height;
            var half = _spread > 0 ? outline.size / 2 + Vector2.one * (_spread * height / 2) : Vector2.zero;
            return new Vector4(middle.x, middle.y, half.x, half.y);
        }

        private Rect Thrown(Rect outline, float height)
        {
            var lamp = new Vector2(_lamp.x, _lamp.z);
            // A large ship on its side has its middle above the lamp.
            var farther = (_lamp.y - Top) / Mathf.Max(_lamp.y - height, LampNear);
            return new Rect(lamp + (outline.min - lamp) * farther, outline.size * farther);
        }

        private static float Swell(in ClayField field)
        {
            // The hull melts first.
            var soft = 1;
            foreach (var piece in field.Pieces)
            {
                soft += piece.Hard ? 0 : 1;
            }
            return ShipPicture.Swell(soft, field.Blend);
        }

        // The way to the platform as the ship has it, tilted and then turned.
        private static float3 Down(float tilt, int turn)
        {
            math.sincos(tilt, out var over, out var up);
            math.sincos(2 * math.PI * turn / Turns, out var across, out var along);
            return -new float3(across * over, up, along * over);
        }

        private static bool Shows(MeshFilter shape, Transform[] guides)
        {
            foreach (var guide in guides)
            {
                if (shape.transform.IsChildOf(guide))
                {
                    return false;
                }
            }
            return shape.sharedMesh != null && shape.TryGetComponent<MeshRenderer>(out var renderer) && renderer.enabled &&
                !renderer.forceRenderingOff;
        }

        // How the way from the lamp becomes depth, and half the lamp's view.
        private static Vector4 DepthOf(Matrix4x4 device)
        {
            var (from, over) = (device.m22, device.m23);
            // OpenGL counts from -1 at the lamp and keeps it from 0. All others count down to 0, which turns the sign.
            return from > 0
                ? new Vector4(from, over, LampReach)
                : new Vector4((from - 1) / 2, over / 2, LampReach);
        }

        // Looks straight down, but moves every point to where the light from above throws it on the top.
        private static Matrix4x4 FromAbove(Vector2 slope)
        {
            var view = Matrix4x4.identity;
            view.SetRow(0, new Vector4(1, -slope.x, 0, slope.x * Top));
            view.SetRow(1, new Vector4(0, -slope.y, 1, slope.y * Top));
            view.SetRow(2, new Vector4(0, 1, 0, -Top - AboveDeep));
            return view;
        }

        private static Vector2 HeightOf(Matrix4x4 device)
        {
            var (from, over) = (device.m22, device.m23);
            // As in DepthOf. OpenGL puts -1 at 0 and 1 at 1.
            return SystemInfo.usesReversedZBuffer
                ? new Vector2(AboveDeep - over / from, 1 / from)
                : new Vector2(AboveDeep - (1 + over) / from, 2 / from);
        }

        // Which point of the platform's top each point of the picture shows. The view is parallel and the top is flat, so
        // two directions are enough.
        private static MaterialPropertyBlock Place(Texture shadow, Vector4 bounds)
        {
            var (from, along, up) = (OnTop(0, 0), OnTop(1, 0), OnTop(0, 1));
            var block = new MaterialPropertyBlock();
            block.SetTexture(Shadow, shadow);
            block.SetVector(BoundsId, bounds.z == Size.x && bounds.w == Size.y ? Vector4.zero : bounds);
            block.SetVector(MiddleUv, Mapping(bounds));
            block.SetVector(TopFrom, new Vector4(from.x, from.y, Rim, 1 / ShadeWide));
            block.SetVector(TopAlong, new Vector4(along.x - from.x, along.y - from.y, up.x - from.x, up.y - from.y));
            return block;
        }

        private static Vector2 OnTop(float u, float v)
        {
            var place = Vector3.up * MiddleHeight + Facing * new Vector3((u - 0.5f) * Size.x, (v - 0.5f) * Size.y);
            var forward = Facing * Vector3.forward;
            place += forward * ((Top - place.y) / forward.y);
            return new Vector2(place.x, place.z);
        }

        [BurstCompile]
        private struct Lowest : IJob
        {
            [ReadOnly] internal ClayField Field;
            internal FixedList4096Bytes<SolarMast> Wings;
            internal float3 Middle;
            internal float Tilt;
            internal float Swell;
            [WriteOnly] internal NativeReference<float> Below;

            public void Execute()
            {
                var below = 0f;
                for (var turn = 0; turn < Turns; turn++)
                {
                    var down = Down(Tilt, turn);
                    var reach = PartTable.Extent(PartTable.Hull, down) + Swell;
                    reach = math.max(reach, ShipSolid.DeckBounds.Extent(down));
                    reach = math.max(reach, ShipSolid.FinBounds.Extent(down));
                    reach = math.max(reach, ShipSolid.AntennaBounds.Extent(down));
                    for (var i = 0; i < Field.Pieces.Length; i++)
                    {
                        ref var piece = ref Field.Pieces.ElementAt(i);
                        reach = math.max(reach, math.dot(piece.Center, down) + piece.Extent(down) + (piece.Hard ? 0 : Swell));
                    }
                    for (var i = 0; i < Wings.Length; i++)
                    {
                        reach = math.max(reach, ShipClay.WingSpan(Wings[i], down).y);
                    }
                    below = math.max(below, reach - math.dot(Middle, down));
                }
                Below.Value = below;
            }
        }
    }
}
