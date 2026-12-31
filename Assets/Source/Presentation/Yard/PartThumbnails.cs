using System;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Yard
{
    [Serializable]
    internal struct PartThumbnail
    {
        public string Id;
        // Room for resizable parts. 1 is the part as the catalog lists it.
        [Min(0)] public float Size;
        public Sprite Picture;
        [Tooltip("A hash of everything the picture was rendered from. Written by the bake, compared by a test.")]
        public string Source;
        [Tooltip("The file the bake wrote the picture to.")]
        public string PicturePath;
        [Tooltip("A hash of that file as the bake wrote it.")]
        public string Output;
    }

    // Pictures of the parts for the tray, baked in the editor from the clay, paint and light of the yard.
    internal sealed class PartThumbnails : ScriptableObject
    {
        internal const string ResourceName = "PartThumbnails";

        [SerializeField] private PartThumbnail[] _pictures = Array.Empty<PartThumbnail>();

        internal PartThumbnail[] Pictures
        {
            get => _pictures;
            set => _pictures = value;
        }

        internal static PartThumbnails Load()
        {
            return Resources.Load<PartThumbnails>(ResourceName);
        }

        internal Sprite Find(string id, float size = 1)
        {
            foreach (var picture in _pictures)
            {
                if (picture.Id == id && Mathf.Approximately(picture.Size, size))
                {
                    return picture.Picture;
                }
            }
            return null;
        }
    }
}
