using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    internal enum HeadForm : byte
    {
        // Picture, name, and what the ship does and where.
        Large,
        // Only what it does and where, for a low screen.
        Slim,
        // Beside the commands: picture, name, and what it does.
        Small
    }

    // Whose panel this is: a picture, a name, and in a hollow what it is doing. A tap anywhere on it brings the view back to it, and only
    // the picture gives way.
    internal sealed class PanelHead : IDisposable
    {
        private const float LeastSize = 11;
        private const float SizeStep = 0.5f;
        // Between the words and the ends of the hollow.
        private const float Padding = 8;

        private readonly Button _button;
        private readonly VisualElement _picture = Part("head-picture");
        private readonly Label _name = new() { pickingMode = PickingMode.Ignore };
        private readonly VisualElement _hollow = Part("head-state");
        private readonly Label _doing = new() { pickingMode = PickingMode.Ignore };
        private HeadForm _form;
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
            var face = Part("head-face");
            face.AddToClassList(Shared.Press.Presses.FaceClass);
            face.Add(new Glow());
            face.Add(_picture);
            _button.Add(face);
            _name.AddToClassList("head-title");
            _button.Add(_name);
            _doing.AddToClassList("head-state-words");
            _hollow.Add(Plate);
            _hollow.Add(_doing);
            _button.Add(_hollow);
            host.Add(_button);
            _button.RegisterCallback<GeometryChangedEvent>(Fit);
        }

        public void Dispose()
        {
            _button.UnregisterCallback<GeometryChangedEvent>(Fit);
            _button.RemoveFromHierarchy();
        }

        internal void Shape(HeadForm form)
        {
            _form = form;
            _button.EnableInClassList("slim-head", form == HeadForm.Slim);
            _button.EnableInClassList("small-head", form == HeadForm.Small);
            // Without its picture nothing there looks like a button.
            _button.pickingMode = form == HeadForm.Slim ? PickingMode.Ignore : PickingMode.Position;
            _button.focusable = form != HeadForm.Slim;
            Say();
        }

        // Without a picture there is the sign that the sheet has for it.
        internal void ShowName(string name, Texture2D picture, string spoken)
        {
            _name.text = name;
            _button.tooltip = spoken;
            _button.EnableInClassList("unknown", picture == null);
            _picture.style.backgroundImage = picture != null ? Background.FromTexture2D(picture) : StyleKeyword.Null;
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
            var now = _doing.resolvedStyle.fontSize;
            var most = _hollow.resolvedStyle.maxWidth.value - 2 * Padding;
            if (_button.panel == null || !(now > 0) || !(most > 0))
            {
                return;
            }
            var usual = _hollow.resolvedStyle.fontSize;
            var size = Size(RoleText.SizeOf(_doing, _doing.text).x / now, usual, most);
            _doing.style.fontSize = size < usual ? size : StyleKeyword.Null;
        }

        // The largest letters that fit, in steps of half a point. The width is that at a size of one point.
        internal static float Size(float width, float usual, float room)
        {
            var size = usual;
            while (size > LeastSize && width * size > room)
            {
                size = Mathf.Max(LeastSize, size - SizeStep);
            }
            return size;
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
