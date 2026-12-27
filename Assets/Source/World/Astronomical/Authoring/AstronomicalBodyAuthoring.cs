using System;
using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.World.Astronomical
{
    public class AstronomicalBodyAuthoring : MonoBehaviour
    {
        [SerializeField, Tooltip("Written to player saves. Never rename or reuse a name.")] private string _name = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
        [SerializeField] private float _mass = 0;
        [SerializeField, Min(0)] private float _lightRange;

        public string Name => _name;
        public float Mass => _mass;

        private class Baker : Baker<AstronomicalBodyAuthoring>
        {
            public override void Bake(AstronomicalBodyAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(entity, new AstronomicalBody(authoring.Name, authoring.Mass));
                if (authoring._lightRange > 0)
                {
                    AddComponent(entity, new Sunlight { Range = authoring._lightRange });
                }
                else
                {
                    // The unit sphere and clay replacements share a diameter of one.
                    var diameter = GetComponent<Transform>().lossyScale.x;
                    AddComponent(entity, new ShadowCaster { Radius = Mathf.Abs(diameter) * 0.5f });
                }
            }
        }
    }
}
