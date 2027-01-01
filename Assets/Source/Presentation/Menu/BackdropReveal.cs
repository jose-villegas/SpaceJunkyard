using SpaceJunkyard.Presentation.UI.Controls;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Menu
{
    // Keeps the plain camera colour over the first frames of the 3D picture, behind the menu.
    internal sealed class BackdropReveal
    {
        private readonly VisualElement _veil;
        private GlideValue _fade;

        internal BackdropReveal(VisualElement veil, Color sky)
        {
            _veil = veil;
            _veil.pickingMode = PickingMode.Ignore;
            _veil.style.backgroundColor = sky;
            Draw();
        }

        internal void Reveal()
        {
            if (!UiMotion.Reduced)
            {
                _fade.Stay(1);
                _fade.Go(0, UiMotion.Long);
                Draw();
            }
        }

        internal void Step(float seconds)
        {
            if (!_fade.Running)
            {
                return;
            }
            if (UiMotion.Reduced)
            {
                _fade.Stay(0);
            }
            else
            {
                _fade.Pass(seconds);
            }
            Draw();
        }

        private void Draw()
        {
            _veil.style.opacity = _fade.At;
            _veil.style.display = _fade.Running ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
