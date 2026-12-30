using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Presentation
{
    // A mark of clay at a point in space, as deep as its point, so whatever is solid can hide it. A dot is a square that always
    // faces the camera. A roll has a mesh of its own, in points, and takes its light from the picture of the dot.
    internal sealed class SpaceMark : IDisposable
    {
        private static readonly int Full = Shader.PropertyToID("_Full");
        private static readonly int Covered = Shader.PropertyToID("_Covered");
        private static readonly int FullPlace = Shader.PropertyToID("_FullPlace");
        private static readonly int CoveredPlace = Shader.PropertyToID("_CoveredPlace");
        private static readonly int CoveredTint = Shader.PropertyToID("_CoveredTint");
        private static readonly int Ball = Shader.PropertyToID("_Ball");
        private readonly VisualElement _owner;
        private readonly MeshRenderer _square;
        private readonly IVisualElementScheduledItem _again;
        private readonly bool _roll;
        private FacePictures.Picture _full;
        private FacePictures.Picture _covered;
        private Color _face;
        private float _size;
        private float _point;
        private float _growth;
        private bool _shown;
        private bool _dressed;

        internal SpaceMark(string name, VisualElement owner, Transform camera, Material material, int order, Mesh roll = null)
        {
            (_owner, _roll) = (owner, roll != null);
            var square = new GameObject(name);
            square.transform.SetParent(camera, false);
            square.AddComponent<MeshFilter>().sharedMesh = _roll ? roll : Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            _square = square.AddComponent<MeshRenderer>();
            _square.sharedMaterial = material;
            _square.shadowCastingMode = ShadowCastingMode.Off;
            _square.receiveShadows = false;
            _square.lightProbeUsage = LightProbeUsage.Off;
            _square.sortingOrder = order;
            _square.enabled = false;
            _again = owner.schedule.Execute(Dress).Every(0);
            _again.Pause();
            FacePictures.Dropped += Undress;
        }

        public void Dispose()
        {
            FacePictures.Dropped -= Undress;
            _again.Pause();
            if (_square != null)
            {
                Object.Destroy(_square.gameObject);
            }
        }

        internal void Hide()
        {
            _shown = false;
            _again.Pause();
            if (_square != null)
            {
                _square.enabled = false;
            }
        }

        // From the camera, right, up and forward. A point of the screen is this large there.
        internal void Show(Vector3 place, Quaternion turn, float point, float growth, Color face)
        {
            _square.transform.SetLocalPositionAndRotation(place, turn);
            _point = point;
            _shown = true;
            if (_face != face)
            {
                (_face, _dressed) = (face, false);
            }
            Grow(growth);
            Dress();
        }

        internal void Grow(float growth)
        {
            _growth = growth;
            // The camera may be gone already, and the square with it.
            if (_square == null)
            {
                return;
            }
            _square.transform.localScale = (_roll ? 1 : _size) * _point * _growth * Vector3.one;
        }

        private void Undress()
        {
            _dressed = false;
            if (_shown && _square != null)
            {
                _square.enabled = false;
                _again.Resume();
            }
        }

        private void Dress()
        {
            if (!_shown || _square == null)
            {
                _again.Pause();
                return;
            }
            if (!_dressed)
            {
                // Ask for both at once.
                var full = OrbitMarks.Find(_owner, ref _full, "dot", _face);
                if (!OrbitMarks.Find(_owner, ref _covered, "dot-ghost", _face) || !full)
                {
                    _square.enabled = false;
                    _again.Resume();
                    return;
                }
                Wear();
            }
            _again.Pause();
            _square.enabled = true;
        }

        // Shadows fall farther to one side, so the point is not in the middle of the pictures. It is in the middle of the square.
        private void Wear()
        {
            var room = _full.Room;
            _size = (_full.Layout.Wide + 2 * Mathf.Max(Mathf.Max(room.Left, room.Right), Mathf.Max(room.Top, room.Bottom))) / _full.Scale;
            var properties = new MaterialPropertyBlock();
            properties.SetTexture(Full, _full.Single);
            properties.SetTexture(Covered, _covered.Single);
            properties.SetVector(FullPlace, Place(_full));
            properties.SetVector(CoveredPlace, Place(_covered));
            properties.SetColor(CoveredTint, OrbitMarks.CoveredTint);
            // Up to just inside the edge of the dot, where its picture is still solid.
            properties.SetFloat(Ball, _roll ? (FaceRows.DotRadius - 0.3f) / _size : 0);
            _square.SetPropertyBlock(properties);
            _dressed = true;
            Grow(_growth);
        }

        private Vector4 Place(FacePictures.Picture picture)
        {
            var whole = (Vector2)picture.At.size;
            var middle = new Vector2(picture.Room.Left, picture.Room.Bottom) + (Vector2)picture.Layout.Held / 2;
            var size = _size * picture.Scale * Vector2.one;
            var from = (middle - size / 2) / whole;
            return new Vector4(size.x / whole.x, size.y / whole.y, from.x, from.y);
        }
    }
}
