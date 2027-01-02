using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation.Yard
{
    // The light from high above the yard on the clay that its camera sees: the ship, and a part in hand. The bake wrote into the
    // dock's material how much arrives there and from where. Pictures of ships, the flight and everything else that is clay have
    // other cameras and never see it. The yard takes only a share of it, or white clay would lose its relief.
    internal sealed class YardShipLight : IDisposable
    {
        private static readonly int Light = Shader.PropertyToID("_ClayAbove");
        private static readonly int Way = Shader.PropertyToID("_ClayAboveWay");

        private readonly Camera _camera;
        private readonly Vector4 _light;
        private readonly Vector4 _way;

        internal YardShipLight(Camera camera, Material dock, Quaternion usual, float share)
        {
            _camera = camera;
            _light = share * dock.GetVector(YardDock.OverheadLightId);
            _way = YardDock.ToYard(usual) * dock.GetVector(YardDock.OverheadWayId);
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
        }

        private void Begin(ScriptableRenderContext context, Camera camera)
        {
            if (camera == _camera)
            {
                Shader.SetGlobalVector(Light, _light);
                Shader.SetGlobalVector(Way, _way);
            }
        }

        private void End(ScriptableRenderContext context, Camera camera)
        {
            if (camera == _camera)
            {
                Shader.SetGlobalVector(Light, Vector4.zero);
            }
        }
    }
}
