using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // The clay of one element. Its sheet names the kind, the tone and the colour of the face, and leaves its own background clear, so
    // that each pixel is drawn once. Without a kind it draws nothing.
    internal sealed class ClayFace
    {
        // The outermost pixels of clay are half clear. What ends this far inside, in points, does not shine through them.
        internal const float Inset = 1;
        // Between the clay and the frame of what the keys are on, in points.
        private const float FrameGap = 2;

        private static readonly CustomStyleProperty<string> KindName = new("--kind");
        private static readonly CustomStyleProperty<string> ToneName = new("--tone");
        private static readonly CustomStyleProperty<Color> FaceName = new("--face");

        // What it draws besides its face. Unity itself fades and moves the whole of it.
        private static readonly StylePropertyName[] Drawn =
        {
            new("color"), new("-unity-background-image-tint-color"), new("border-left-color"), new("border-left-width")
        };

        private readonly VisualElement _element;
        private readonly Action<MeshGenerationContext> _draw;
        private readonly Action<MeshGenerationContext> _tint;
        private FaceKind _kind;
        private FaceTone? _tone;
        private Color _face;
        private bool _pressed;
        private IVisualElementScheduledItem _follow;
        private IVisualElementScheduledItem _again;
        private IVisualElementScheduledItem _later;
        private Vector2 _stretch = Vector2.one;
        private FacePictures.Album _album;
        // The frame from which on it shows its plain colour.
        private int? _flatSince;
        // The frame from which on it has a face and no size.
        private int? _sizelessSince;

        internal static SkinLight Skin { get; set; }
        internal Color? Colour => _kind != null ? _face : null;
        // There is a picture that it can be drawn with at once, its own or one that stands in.
        internal bool Ready => !HasFace(out _, out _) || Album is { } album && FacePictures.Has(album, _kind, _tone, _element.scaledPixelsPerPoint);

        internal bool Flat => _flatSince != null;
        // Its scene has no room for its picture. It is drawn anew once pictures are dropped.
        internal bool Refused { get; private set; }
        // There is room again, or no face any more. Told once, and maybe while it is drawn.
        internal event Action Served;
        internal bool Follows => _follow is { isActive: true };
        private FacePictures.Album Album => _album is { Closed: false } ? _album : _album = ClayFaces.AlbumOf(_element);

        internal ClayFace(VisualElement element)
        {
            _element = element;
            _draw = Draw;
            _tint = _ => ClayTouch.Tint(_element);
            element.RegisterCallback<CustomStyleResolvedEvent>(_ => Read());
            element.RegisterCallback<GeometryChangedEvent>(_ => Prepare());
            // Unity does not draw anew for a colour on its way, and the sign would keep one from the middle of it.
            element.RegisterCallback<TransitionRunEvent>(Follow);
            element.RegisterCallback<TransitionEndEvent>(Follow);
            element.RegisterCallback<TransitionCancelEvent>(Follow);
            element.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                Rest();
                _album = null;
            });
            Read();
        }

        // A press puts its hollow before all that the element draws, which would be under the clay.
        internal void Press(bool pressed)
        {
            if (pressed == _pressed)
            {
                return;
            }
            _element.generateVisualContent -= _tint;
            if (pressed)
            {
                if (_kind != null)
                {
                    GoFirst();
                }
                _element.generateVisualContent = _tint + _element.generateVisualContent;
            }
            _pressed = pressed;
        }

        private void Follow(EventBase evt)
        {
            if (evt.target != _element || _kind == null || evt is not ITransitionEvent change || !Array.Exists(Drawn, change.stylePropertyNames.Contains))
            {
                return;
            }
            var running = evt is TransitionRunEvent;
            _follow ??= _element.schedule.Execute(_element.MarkDirtyRepaint).Every(0);
            if (running)
            {
                _follow.Resume();
            }
            else
            {
                _follow.Pause();
                _element.MarkDirtyRepaint();
            }
        }

        // Without a face, or off the screen, no colour is on its way, and nobody may tell when one would have ended.
        private void Rest()
        {
            _follow?.Pause();
            _again?.Pause();
            _flatSince = null;
            Refuse(false);
        }

        private void Refuse(bool refused)
        {
            Refused = refused;
            if (!refused)
            {
                var served = Served;
                Served = null;
                served?.Invoke();
            }
        }

        internal void Stretch(Vector2 scale)
        {
            if (_stretch != scale)
            {
                _stretch = scale;
                _element.MarkDirtyRepaint();
            }
        }

        // Lays a piece of this clay over what lies on it. Null without a picture, false for one that stands in.
        internal bool? Cover(MeshGenerationContext context, Vector2 place, in FadeStrip strip)
        {
            return HasFace(out var size, out var corners) && Album is { } album
                ? FacePictures.Cover(context, album, _kind, _tone, _face, _element.resolvedStyle.borderTopColor, size, corners, _element.scaledPixelsPerPoint, place, strip)
                : null;
        }

        // How round a piece of this clay has to be at each corner, so that it nowhere reaches past the curve. A piece that ends
        // by the inset inside keeps it all along the curve.
        internal Vector4 Round(Rect piece)
        {
            HasFace(out var size, out var corners);
            var (left, top, right, bottom) = (piece.xMin, piece.yMin, size.x - piece.xMax, size.y - piece.yMax);
            var inside = new Vector4(Mathf.Max(left, top), Mathf.Max(right, top), Mathf.Max(right, bottom), Mathf.Max(left, bottom));
            return Vector4.Max(Vector4.zero, corners - Vector4.Max(Vector4.zero, inside - Inset * Vector4.one));
        }

        // Its picture is gone. One in a folded panel is made again before the panel opens.
        internal void Renew()
        {
            Prepare();
            _element.MarkDirtyRepaint();
        }

        private void Read()
        {
            var style = _element.customStyle;
            var face = default(Color);
            var kind = style.TryGetValue(KindName, out var kindName) && style.TryGetValue(FaceName, out face) ? Skin.Find(kindName) : null;
            var tone = kind != null && style.TryGetValue(ToneName, out var toneName) ? Skin.Tone(toneName) : null;
            if (kind == _kind && tone?.Name == _tone?.Name && face == _face)
            {
                return;
            }
            var before = _kind;
            (_kind, _tone, _face) = (kind, tone, face);
            if (kind == null)
            {
                _element.generateVisualContent -= _draw;
                Rest();
            }
            else if (before == null)
            {
                GoFirst();
            }
            Prepare();
            _element.MarkDirtyRepaint();
        }

        private bool HasFace(out Vector2 size, out Vector4 corners)
        {
            size = _element.layout.size;
            var style = _element.resolvedStyle;
            corners = new Vector4(style.borderTopLeftRadius, style.borderTopRightRadius, style.borderBottomRightRadius, style.borderBottomLeftRadius);
            if (size.x > 0 && size.y > 0)
            {
                corners = Vector4.Min(Vector4.one * (Mathf.Min(size.x, size.y) / 2), corners);
            }
            // A sign on a face has none of its own.
            return _kind != null && _face.a > 0;
        }

        private void Prepare()
        {
            var has = HasFace(out var size, out var corners);
            _sizelessSince = !has || size.x > 0 && size.y > 0 ? null : _sizelessSince ?? Time.frameCount;
            // What has just come gets its size with the next layout, and would be painted twice. What is folded has none for longer.
            var soon = Time.frameCount - _sizelessSince < 2;
            if (_element.panel == null || !has || Album is not { } album ||
                !soon && FacePictures.Prepare(album, _kind, _tone, _face, _element.resolvedStyle.borderTopColor, size, corners, _element.scaledPixelsPerPoint))
            {
                _later?.Pause();
                return;
            }
            // It is too early, or this frame has no time for it, so it asks in each of the next until one has. It repeats, as Unity forgets what runs only
            // once right after it ran, even if it has just asked for another time.
            _later ??= _element.schedule.Execute(Prepare).Every(0);
            _later.Resume();
        }

        // Words are drawn the same way, after it.
        private void GoFirst()
        {
            _element.generateVisualContent -= _draw;
            _element.generateVisualContent = _draw + _element.generateVisualContent;
        }

        private void Draw(MeshGenerationContext context)
        {
            var size = _element.layout.size;
            if (!(size.x > 0 && size.y > 0))
            {
                return;
            }
            var style = _element.resolvedStyle;
            // The one place that decides how a face is drawn.
            if (HasFace(out _, out var corners))
            {
                DrawFace(context, size, corners, style);
            }
            DrawSign(context, size, style, _kind.Broad > 0);
            DrawEdge(context, size, corners, style);
        }

        private void DrawFace(MeshGenerationContext context, Vector2 size, Vector4 corners, IResolvedStyle style)
        {
            var album = Album;
            var flat = _flatSince is { } since ? Time.frameCount - since : 0;
            var refused = false;
            var drawn = album == null ? null
                : FacePictures.Draw(context, album, _kind, _tone, _face, style.borderTopColor, size, corners, _element.scaledPixelsPerPoint, _stretch, flat, out refused);
            Refuse(refused);
            if (drawn == null)
            {
                _flatSince ??= Time.frameCount;
                var painter = context.painter2D;
                painter.fillColor = _face;
                Outline(painter, 0, size, corners);
                painter.Fill();
            }
            else
            {
                _flatSince = null;
            }
            if (drawn != true && album != null && !refused)
            {
                _again ??= _element.schedule.Execute(_element.MarkDirtyRepaint);
                _again.ExecuteLater(0);
            }
        }

        // Unity draws an element's own picture with its background, so below the clay. It comes once more on top. On what is raised it
        // is pressed in: below a light sign lies its shade, below a dark one its light.
        private static void DrawSign(MeshGenerationContext context, Vector2 size, IResolvedStyle style, bool pressedIn)
        {
            var background = style.backgroundImage;
            var picture = background.texture != null ? background.texture : background.sprite != null ? background.sprite.texture : null;
            if (picture == null || style.unityBackgroundImageTintColor.a <= 0)
            {
                return;
            }
            var wanted = style.backgroundSize;
            var fixedSize = wanted.sizeType == BackgroundSizeType.Length && wanted.x.unit == LengthUnit.Pixel && wanted.x.value > 0;
            var side = fixedSize ? wanted.x.value : Mathf.Min(size.x, size.y);
            var extent = new Vector2(picture.width, picture.height) * (side / Mathf.Max(picture.width, picture.height));
            var room = size - extent;
            var at = new Vector2(Place(style.backgroundPositionX, room.x), Place(style.backgroundPositionY, room.y));
            var ink = style.unityBackgroundImageTintColor;
            var whole = new Rect(0, 0, 1, 1);
            if (pressedIn)
            {
                var light = ink.grayscale > 0.4f;
                var under = light ? new Color(0.03f, 0.03f, 0.16f, 0.5f * ink.a) : new Color(1, 1, 1, 0.4f * ink.a);
                FacePictures.Stamp(context, picture, new Rect(at + (light ? new Vector2(0.6f, 1.6f) : new Vector2(0, 1)), extent), whole, under);
            }
            FacePictures.Stamp(context, picture, new Rect(at, extent), whole, ink);
        }

        // Its edge is the frame of what the keys are on, and lies around the clay, where it shows on every colour.
        private static void DrawEdge(MeshGenerationContext context, Vector2 size, Vector4 corners, IResolvedStyle style)
        {
            var width = style.borderLeftWidth;
            if (width <= 0 || style.borderLeftColor.a <= 0)
            {
                return;
            }
            var away = FrameGap + width / 2;
            var painter = context.painter2D;
            painter.lineWidth = width;
            painter.strokeColor = style.borderLeftColor;
            Outline(painter, away, size, corners);
            painter.Stroke();
        }

        private static void Outline(Painter2D painter, float away, Vector2 size, Vector4 corners)
        {
            var (left, top, right, bottom) = (-away, -away, size.x + away, size.y + away);
            var round = corners + Vector4.one * away;
            painter.BeginPath();
            painter.MoveTo(new Vector2(left + round.x, top));
            painter.ArcTo(new Vector2(right, top), new Vector2(right, bottom), round.y);
            painter.ArcTo(new Vector2(right, bottom), new Vector2(left, bottom), round.z);
            painter.ArcTo(new Vector2(left, bottom), new Vector2(left, top), round.w);
            painter.ArcTo(new Vector2(left, top), new Vector2(right, top), round.x);
            painter.ClosePath();
        }

        private static float Place(BackgroundPosition position, float room)
        {
            return position.keyword switch
            {
                BackgroundPositionKeyword.Left or BackgroundPositionKeyword.Top => position.offset.value,
                BackgroundPositionKeyword.Right or BackgroundPositionKeyword.Bottom => room - position.offset.value,
                _ => room / 2
            };
        }
    }
}
