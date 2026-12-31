using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Editor;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Tests.Clay
{
    // An engine, a tank and a hold that no code has ever heard of, in the catalogue and the tray until they are taken out.
    internal static class DataParts
    {
        internal const string Engine = "drive.test";
        internal const string Tank = "tank.test";
        internal const string Hold = "hold.test";
        internal const float Nozzle = 0.8f;
        private const string Ending = ".test";

        // What each is made of, and the part whose price and abilities it takes over.
        private static readonly (string Id, string Like, string Made)[] Parts =
        {
            (Engine, "drive.booster", "\"Flame\":[0.8,0,0],\"Shapes\":[{\"Shape\":\"cylinder\",\"Size\":[1.6,1.22],\"Round\":0.3}]"),
            (Tank, "tank.standard", "\"Shapes\":[{\"Shape\":\"ball\",\"Size\":[1.1]}]"),
            (Hold, "hold.standard", "\"Shapes\":[{\"Shape\":\"box\",\"Size\":[1.3,1,1.24],\"Round\":0.16}]")
        };

        private static readonly FieldInfo Modules = typeof(ShipCatalog).GetField("_modules", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly List<BakedPart> Baked = new();
        // Held here, or a change of scenes would load them anew without the parts.
        private static ShipCatalog _catalog;
        private static PartThumbnails _pictures;

        internal static IEnumerable<string> Ids => Parts.Select(part => part.Id);

        internal static void PutIn()
        {
            TakeOut();
            (_catalog, _pictures) = (ShipBlueprintTests.Catalog(), PartThumbnails.Load());
            foreach (var (id, _, made) in Parts)
            {
                var part = PartBake.Bake(PartDefinition.Read($"{{\"Version\":1,\"Id\":\"{id}\",\"Color\":\"mint\",\"Out\":[0,1,0],\"Front\":[-1,0,0],{made}}}"));
                (part.name, part.hideFlags) = (id, HideFlags.DontSave);
                Baked.Add(part);
            }
            Modules.SetValue(_catalog, _catalog.Modules.ToArray().Concat(Parts.Select(part => Module(part.Id, part.Like))).ToArray());
            _pictures.Pictures = _pictures.Pictures.Concat(Parts.Select(part => Picture(part.Id, part.Like))).ToArray();
            PartLibrary.Use(_catalog, Resources.LoadAll<BakedPart>("Parts").Concat(Baked));
        }

        // Does nothing if they are not there, so any test may call it.
        internal static void TakeOut()
        {
            if (_catalog == null)
            {
                return;
            }
            Modules.SetValue(_catalog, _catalog.Modules.ToArray().Where(module => !module.Id.EndsWith(Ending)).ToArray());
            _pictures.Pictures = _pictures.Pictures.Where(picture => !picture.Id.EndsWith(Ending)).ToArray();
            PartLibrary.Load();
            Baked.ForEach(Object.DestroyImmediate);
            Baked.Clear();
            (_catalog, _pictures) = (null, null);
        }

        private static ShipModule Module(string id, string like)
        {
            var module = _catalog.Modules.ToArray().Single(item => item.Id == like);
            module.Id = id;
            return module;
        }

        private static PartThumbnail Picture(string id, string like)
        {
            var picture = _pictures.Pictures.Single(item => item.Id == like);
            picture.Id = id;
            return picture;
        }
    }
}
