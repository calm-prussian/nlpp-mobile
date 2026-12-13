using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverFoodManagerData
    {
        public sealed class Part
        {
            public uint ModelId { get; }
            public uint MetadataId { get; }
            public uint TextureId { get; }
            public bool IsBody { get; }
            internal Part(uint[] ids, bool body)
            { ModelId = ids[0]; MetadataId = ids[1]; TextureId = ids[2]; IsBody = body; }
        }
        public sealed class Dish
        {
            public uint Element { get; internal set; }
            public IReadOnlyList<uint> Metadata { get; internal set; }
            public IReadOnlyList<uint> Nodes { get; internal set; }
            public IReadOnlyList<float> Position { get; internal set; }
            public IReadOnlyList<float> Rotation { get; internal set; }
            public IReadOnlyList<float> Scale { get; internal set; }
            public IReadOnlyList<Part> Parts { get; internal set; }
            public int Consumed { get; internal set; }
            public bool PresentationReady { get; internal set; }
            public bool FoodPartsVisible { get; internal set; } = true;
            public int ParentBone { get; internal set; } = -1;
            public BodyCloneSnapshot BodyClone { get; internal set; }
            public bool HasBodyClone => BodyClone != null;
            //2659b4: the saved transform starts at identity independently of live TRS.
            internal float[] SavedPosition = new float[3];
            internal float[] SavedRotation = new float[3];
            internal float[] SavedScale = { 1f, 1f, 1f };
            public bool IsVisible => Nodes.Count > 0;
        }
        //2655b0 copies resources and the nine current TRS words. The clone
        //wrapper may exist before264d28 can attach a live transform to it.
        public sealed class BodyCloneSnapshot
        {
            public Part Body { get; }
            public IReadOnlyList<float> Position { get; }
            public IReadOnlyList<float> Rotation { get; }
            public IReadOnlyList<float> Scale { get; }
            public bool ParentPresent { get; }
            internal BodyCloneSnapshot(Part body, Dish dish, bool parentPresent)
            {
                Body = body;
                Position = Array.AsReadOnly(dish.Position.ToArray());
                Rotation = Array.AsReadOnly(dish.Rotation.ToArray());
                Scale = Array.AsReadOnly(dish.Scale.ToArray());
                ParentPresent = parentPresent;
            }
        }
        public static IReadOnlyList<uint> InitialResources => Array.AsReadOnly(InitialResourceIds);
        public static IReadOnlyList<Dish> Create(uint foodset, uint girl, LovePlusLoverItemInventory inventory)
        {
            if (girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            var index = foodset < SetElements.Length ? (int)foodset : 0;
            var category = Categories[index];
            var result = new List<Dish>();
            for (var i = 0; i < SetElements[index].Length; i++)
            {
                var element = SetElements[index][i];
                var genre = Genres[element];
                var parts = ElementParts[element].Select(ids => new Part(ids, false)).ToList();
                if (genre != 0)
                {
                    var variant = ResolveMaterialVariant(foodset, genre, inventory);
                    parts.Add(new Part(BodyModels[BodyModelIndices[(((genre < 33 ? genre : 33) * 29 + category) * 3 + girl) * 3 + variant]], true));
                }
                result.Add(new Dish
                {
                    Element = element, Metadata = Array.AsReadOnly(ElementMetadata[element]),
                    Nodes = Array.AsReadOnly(ElementNodes[element]), Parts = parts.AsReadOnly(),
                    Position = Array.AsReadOnly(SetTransforms[index][i].Take(3).ToArray()),
                    Rotation = Array.AsReadOnly(SetTransforms[index][i].Skip(3).Take(3).ToArray()),
                    Scale = Array.AsReadOnly(SetTransforms[index][i].Skip(6).Take(3).ToArray())
                });
            }
            return result.AsReadOnly();
        }
        public static uint ResolveMaterialVariant(uint food, uint genre, LovePlusLoverItemInventory inventory)
        {
            //264998: a genuinely absent ItemMaster returns0. Caller must not use
            //null to represent an existing legacy master whose contents are unknown.
            if (inventory == null) return 0;
            var acquired = genre == 13 && inventory.ReadDateAccessoryOwnership(12);
            var genres = new uint[] { 2, 3, 5, 8, 9, 11, 13, 24, 25, 27, 28, 29 };
            var item = Array.IndexOf(genres, genre);
            if (item >= 0)
            {
                var status = inventory.GetStatus((uint)(418 + item));
                if (status >= 6 && status <= 12 || status >= 17 && status <= 21) return 2;
            }
            var specialFood = food >= 1 && food <= 106 || food >= 213 && food <= 235;
            return acquired && !specialFood ? 1u : 0u;
        }
    }
}
