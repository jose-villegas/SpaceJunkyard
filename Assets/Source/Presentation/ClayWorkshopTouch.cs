using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    internal sealed partial class ClayWorkshop
    {
        private enum TouchTool
        {
            Move,
            Booster,
            Tank,
            Remove
        }

        private VisualElement _toolbar;
        private Label _hint;
        private TouchTool _tool;
        private float _pinch;
        private bool _skipGesture;

        private void ShowTouchControls()
        {
            _hud.Q("desktop").style.display = DisplayStyle.None;
            _hud.Q("title").style.display = DisplayStyle.None;
            _status.style.fontSize = 13;
            if (_lod != null)
            {
                _lod.style.fontSize = 13;
            }
            _hint = _hud.Q<Label>("navigation");
            _hint.style.display = DisplayStyle.Flex;
            _toolbar = new VisualElement { name = "touch-controls" };
            _toolbar.style.position = Position.Absolute;
            _toolbar.style.left = _toolbar.style.right = _toolbar.style.bottom = 4;
            _toolbar.style.flexDirection = FlexDirection.Row;
            _hud.Q("safe").Add(_toolbar);
            AddButton("Booster", () => ArmTool(TouchTool.Booster));
            AddButton("Tank", () => ArmTool(TouchTool.Tank));
            AddButton("Remove", () => ArmTool(TouchTool.Remove));
            AddButton("Blend", ToggleBlend);
            AddButton("View", ToggleView);
            if (_projection != null)
            {
                AddButton("Panels", _projection.TogglePanels);
            }
            AddButton("Reset", ResetLayout);
        }

        private void AddButton(string label, Action tapped)
        {
            var button = new Button(tapped) { text = label };
            button.style.flexGrow = 1;
            button.style.height = 44;
            button.style.fontSize = 13;
            _toolbar.Add(button);
        }

        private void ArmTool(TouchTool tool)
        {
            _tool = _tool == tool ? TouchTool.Move : tool;
            _hint.text = _tool switch
            {
                TouchTool.Move => "Drag a piece or pinch to zoom",
                TouchTool.Remove => "Tap a piece to remove it",
                _ => $"Tap to place a {_tool.ToString().ToLowerInvariant()}"
            };
        }

        private void ReadTouches(Touchscreen screen)
        {
            TouchControl first = null;
            TouchControl second = null;
            if (screen != null)
            {
                foreach (var touch in screen.touches)
                {
                    if (!touch.isInProgress)
                    {
                        continue;
                    }
                    if (first == null)
                    {
                        first = touch;
                    }
                    else
                    {
                        second = touch;
                        break;
                    }
                }
            }
            if (first == null)
            {
                _held = -1;
                _pinch = 0;
                _skipGesture = false;
                return;
            }
            if (second != null)
            {
                Pinch(first.position.ReadValue(), second.position.ReadValue());
            }
            else if (!_skipGesture)
            {
                TouchPiece(first);
            }
        }

        private void Pinch(Vector2 a, Vector2 b)
        {
            _held = -1;
            // Lifting one finger after a pinch must not start a drag.
            _skipGesture = true;
            var span = Vector2.Distance(a, b);
            if (_pinch > 1 && span > 1)
            {
                _zoom = Mathf.Clamp(_zoom * _pinch / span, 0.52f, _projection == null ? 1.35f : 24);
            }
            _pinch = span;
        }

        private void TouchPiece(TouchControl touch)
        {
            var position = touch.position.ReadValue();
            var ray = _camera.ScreenPointToRay(position);
            if (touch.press.wasPressedThisFrame)
            {
                var panelPoint = new Vector2(position.x, Screen.height - position.y);
                if (_toolbar.worldBound.Contains(RuntimePanelUtils.ScreenToPanel(_toolbar.panel, panelPoint)))
                {
                    _skipGesture = true;
                    return;
                }
                if (_tool is TouchTool.Booster or TouchTool.Tank)
                {
                    Add(_tool == TouchTool.Booster ? ClayShape.Booster : ClayShape.Tank, Project(ray));
                }
                else
                {
                    Select(ray, _tool == TouchTool.Remove);
                }
                ArmTool(TouchTool.Move);
            }
            if (_held >= 0)
            {
                Move(ray, 0);
            }
        }
    }
}
