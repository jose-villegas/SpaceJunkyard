using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // The whole place of a button that is drawn small on its way in. A finger finds it there from the first frame, and as it lies in
    // the button, a tap, a slide and a cancel are the button's own.
    internal sealed class FingerArea : VisualElement
    {
        internal FingerArea(Button button)
        {
            style.position = Position.Absolute;
            style.left = style.top = style.right = style.bottom = 0;
            Release();
            button.Add(this);
        }

        // Undoes the size of what grows around it, and from which point of this element that grows.
        internal void Hold(float size, Vector2 from)
        {
            pickingMode = PickingMode.Position;
            style.transformOrigin = new TransformOrigin(from.x, from.y);
            style.scale = new Scale(Vector2.one / size);
        }

        // The button is as large as its place, or cannot be pressed.
        internal void Release()
        {
            pickingMode = PickingMode.Ignore;
            style.scale = StyleKeyword.Null;
        }
    }
}
