using System;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Garbage;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    internal enum HeadForm : byte
    {
        // Picture, name, and what the ship does and where.
        Large,
        // Only what it does and where, for a low screen.
        Slim,
        // On the tab above the commands: picture, name, and what it does.
        Small
    }

    // Whose panel this is: a picture, a name, and in a hollow what it is doing. A tap anywhere on it brings the view back to it, and only
    // the picture gives way. That of a station names its role, and there is nothing to tap.
    internal sealed class PanelHead : IDisposable
    {
        internal const float LeastSize = 11;
        // On the tab of the smallest screens, which a larger size of the game always enlarges.
        internal const float LeastNarrow = 9;
        private const float SizeStep = 0.5f;
        // Small letters on the tab stand closer together, by 0.2 points. Unity counts in hundredths of their size.
        private const float Closer = -1.8f;

        private readonly Button _button;
        // The picture travels with it, and a press sinks only what lies in it.
        private readonly VisualElement _seat = Part("head-seat");
        private readonly VisualElement _face = Part("head-face");
        private readonly VisualElement _picture = Part("head-picture");
        private readonly Label _name = new() { pickingMode = PickingMode.Ignore };
        private readonly VisualElement _hollow = Part("head-state");
        private readonly Label _doing = new() { pickingMode = PickingMode.Ignore };
        private HeadForm _form;
        private float _least = LeastSize;
        private string _does = "";
        private string _place = "";

        internal VisualElement Panel => _button;
        internal Label Name => _name;
        internal Label Words => _doing;
        // What beats when the player has to look here, and the layer it beats on.
        internal VisualElement State => _hollow;
        internal VisualElement Plate { get; } = Part("head-state-beat");

        internal event Action Centred;

        internal PanelHead(VisualElement host)
        {
            _button = new Button(() => Centred?.Invoke());
            _button.AddToClassList("panel-head");
            _button.AddToClassList(ButtonRole.Plain);
            _face.AddToClassList(Shared.Press.Presses.FaceClass);
            _face.Add(new Glow());
            _face.Add(_picture);
            _doing.AddToClassList("head-state-words");
            _hollow.Add(Plate);
            _hollow.Add(_doing);
            // On the tab the name lies in the hollow too.
            _button.Add(_hollow);
            _name.AddToClassList("head-title");
            _button.Add(_name);
            _seat.Add(_face);
            _button.Add(_seat);
            host.Add(_button);
            _button.RegisterCallback<GeometryChangedEvent>(Fit);
        }

        public void Dispose()
        {
            _button.UnregisterCallback<GeometryChangedEvent>(Fit);
            _button.RemoveFromHierarchy();
        }

        internal void Shape(HeadForm form, float least = LeastSize)
        {
            (_form, _least) = (form, least);
            _button.EnableInClassList("slim-head", form == HeadForm.Slim);
            _button.EnableInClassList("small-head", form == HeadForm.Small);
            // Without its picture nothing there looks like a button.
            _button.pickingMode = form == HeadForm.Slim ? PickingMode.Ignore : PickingMode.Position;
            _button.focusable = form != HeadForm.Slim;
            Say();
        }

        // On its way with the clay: how far from their places the whole and its picture are, how much of each is seen,
        // and how round the picture is. In whole points, as its clay has a picture for each.
        internal void Carry(Vector2 whole, float words, Vector2 picture, float size, float shown, float? corner)
        {
            _button.style.translate = whole == Vector2.zero ? StyleKeyword.Null : new Translate(whole.x, whole.y);
            _name.style.opacity = _hollow.style.opacity = words < 1 ? words : StyleKeyword.Null;
            _seat.style.translate = picture == Vector2.zero ? StyleKeyword.Null : new Translate(picture.x, picture.y);
            _seat.style.scale = size < 1 ? new Scale(new Vector2(size, size)) : StyleKeyword.Null;
            _seat.style.opacity = shown < 1 ? shown : StyleKeyword.Null;
            _face.style.borderTopLeftRadius = _face.style.borderTopRightRadius = _face.style.borderBottomLeftRadius = _face.style.borderBottomRightRadius
                = corner is { } round ? round : new StyleLength(StyleKeyword.Null);
        }

        // Without a picture there is the sign that the sheet has for it.
        internal void ShowName(string name, Texture2D picture, string spoken)
        {
            _name.text = name;
            _button.tooltip = spoken;
            _button.EnableInClassList("unknown", picture == null);
            _picture.style.backgroundImage = picture != null ? Background.FromTexture2D(picture) : StyleKeyword.Null;
        }

        // The sheet has a picture for each kind of station.
        internal void ShowStation(string name, OrderAction role, string words)
        {
            _name.text = name;
            _button.pickingMode = PickingMode.Ignore;
            _button.focusable = false;
            StationListRow.Mark(_picture, role);
            ShowState(words, "", false);
        }

        // The place may be empty.
        internal void ShowState(string does, string place, bool outOfEnergy)
        {
            _hollow.EnableInClassList(SalvageHud.OutOfEnergy, outOfEnergy);
            if (does == _does && place == _place)
            {
                return;
            }
            (_does, _place) = (does, place);
            Say();
        }

        private void Say()
        {
            // The place stands last, so it is what gets cut if even the smallest letters are too wide.
            _doing.text = _place.Length > 0 && _form != HeadForm.Small ? $"{_does} · {_place}" : _does;
            Fit();
        }

        private void Fit(GeometryChangedEvent evt)
        {
            Fit();
        }

        private void Fit()
        {
            var hollow = _hollow.resolvedStyle;
            // On the tab it always has one width, and elsewhere that of its words up to a limit.
            var (room, closer) = _form == HeadForm.Small ? (hollow.width, Closer) : (hollow.maxWidth.value, 0);
            FitWords(_doing, hollow.fontSize, room - hollow.paddingLeft - hollow.paddingRight, _least, closer);
        }

        // Smaller letters where the usual ones are too wide, and the smaller ones closer together. False if even the smallest are too wide.
        internal static bool FitWords(Label words, float usual, float room, float least = LeastSize, float closer = 0)
        {
            var now = words.resolvedStyle.fontSize;
            if (words.panel == null || !(now > 0) || !(usual > 0))
            {
                return true;
            }
            float width;
            var small = 0f;
            if (closer < 0)
            {
                // Unity measures the last spacing once more if nothing but that has changed, so each has a size of its own.
                width = Measure(usual, 0);
                small = width * usual > room ? Measure(LeastSize, closer) : 0;
            }
            else
            {
                width = RoleText.SizeOf(words, words.text).x / now;
            }
            var size = Size(width, usual, room, least, small);
            words.style.fontSize = size < usual ? size : StyleKeyword.Null;
            words.style.letterSpacing = small > 0 && size <= LeastSize ? closer : StyleKeyword.Null;
            return Width(width, size, small) <= room;

            // At a size of one point.
            float Measure(float size, float spacing)
            {
                (words.style.fontSize, words.style.letterSpacing) = (size, spacing);
                return RoleText.SizeOf(words, words.text).x / size;
            }
        }

        // The largest letters that fit, in steps of half a point. The width is that at a size of one point, and small that of the small
        // letters if they stand closer together.
        internal static float Size(float width, float usual, float room, float least = LeastSize, float small = 0)
        {
            var size = usual;
            while (size > least && Width(width, size, small) > room)
            {
                size = Mathf.Max(least, size - SizeStep);
            }
            return size;
        }

        private static float Width(float width, float size, float small)
        {
            return size * (small > 0 && size <= LeastSize ? small : width);
        }

        private static VisualElement Part(string name)
        {
            var part = new VisualElement { pickingMode = PickingMode.Ignore };
            part.AddToClassList(name);
            return part;
        }

        // Light behind the ship, or a dark one would not stand out. A little right of and below the middle, as the ship looks that way.
        private sealed class Glow : VisualElement
        {
            private const int Sides = 24;
            private const float Near = 0.42f;
            private const float Far = 0.84f;
            private static readonly Vector2 Middle = new(0.52f, 0.58f);

            internal Glow()
            {
                pickingMode = PickingMode.Ignore;
                AddToClassList("head-glow");
                generateVisualContent += Draw;
            }

            private void Draw(MeshGenerationContext context)
            {
                var area = contentRect;
                if (!(area.width > 0 && area.height > 0))
                {
                    return;
                }
                var middle = area.min + Vector2.Scale(Middle, area.size);
                // Past the farthest corner lies nothing, so the light is cut by the round face around it.
                var reach = Vector2.Scale(Vector2.one - Vector2.Min(Middle, Vector2.one - Middle), area.size).magnitude;
                // Its sheet gives it both: the colour of words for the middle, that of a picture for further out.
                var (bright, dim) = (resolvedStyle.color, resolvedStyle.unityBackgroundImageTintColor);
                var clear = dim;
                clear.a = 0;
                var mesh = context.Allocate(1 + 2 * Sides, 9 * Sides);
                Put(mesh, middle, bright);
                for (var i = 0; i < 2 * Sides; i++)
                {
                    var turn = 2 * Mathf.PI * (i / 2) / Sides;
                    var way = new Vector2(Mathf.Cos(turn), Mathf.Sin(turn));
                    Put(mesh, middle + (i % 2 == 0 ? Near : Far) * reach * way, i % 2 == 0 ? dim : clear);
                }
                for (var i = 0; i < Sides; i++)
                {
                    var (near, next) = (1 + 2 * i, 1 + 2 * ((i + 1) % Sides));
                    Join(mesh, 0, near, next);
                    Join(mesh, near, near + 1, next + 1);
                    Join(mesh, near, next + 1, next);
                }
            }

            private static void Put(MeshWriteData mesh, Vector2 place, Color colour)
            {
                mesh.SetNextVertex(new Vertex { position = new Vector3(place.x, place.y, Vertex.nearZ), tint = colour });
            }

            private static void Join(MeshWriteData mesh, int a, int b, int c)
            {
                mesh.SetNextIndex((ushort)a);
                mesh.SetNextIndex((ushort)b);
                mesh.SetNextIndex((ushort)c);
            }
        }
    }
}
