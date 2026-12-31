using System;
using System.Collections.Generic;
using SpaceJunkyard.Presentation.Yard.Checks;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Yard
{
    // Small dots on the clay around the ship, where the part in hand and its copies can stand. Those that have one are brighter.
    internal sealed class RingDots : IDisposable
    {
        // In points of the panel, like the handles.
        private const float Radius = 2.2f;
        private const float Taken = 1.8f;

        private static readonly Color Free = new(0.5f, 0.52f, 0.72f);
        private static readonly int Paint = Shader.PropertyToID("_Color");

        private readonly Material _clay;
        private readonly Mesh _dot;
        private readonly List<MeshRenderer> _dots = new();
        private readonly MaterialPropertyBlock _look = new();

        internal GameObject Root { get; }

        internal RingDots(Material clay, Transform ship)
        {
            _clay = clay;
            _dot = YardGizmo.Revolve("Yard step", YardGizmo.Arc(0, 0, Radius, -90, 90, 6), 10);
            Root = new GameObject("Yard steps");
            Root.transform.SetParent(ship, false);
            Root.SetActive(false);
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_dot);
            UnityEngine.Object.Destroy(Root);
        }

        // The ship never hides what is drawn like the handles, so those on its far side are left out.
        internal void Show(in FixedList512Bytes<float4> steps, float3 sight, float perPoint)
        {
            Root.SetActive(steps.Length > 0);
            while (_dots.Count < steps.Length)
            {
                var dot = new GameObject("Step");
                dot.transform.SetParent(Root.transform, false);
                dot.AddComponent<MeshFilter>().sharedMesh = _dot;
                _dots.Add(YardGizmo.Paintable(dot, _clay));
            }
            for (var i = 0; i < _dots.Count; i++)
            {
                var step = i < steps.Length ? steps[i] : default;
                _dots[i].enabled = i < steps.Length && math.dot(CoreLine.Ship.At(step.xyz).Off(step.xyz), sight) < 0;
                _dots[i].transform.localPosition = step.xyz;
                _dots[i].transform.localScale = Vector3.one * (perPoint * (step.w > 0 ? Taken : 1));
                _look.SetColor(Paint, step.w > 0 ? Color.white : Free);
                _dots[i].SetPropertyBlock(_look);
            }
        }
    }
}
