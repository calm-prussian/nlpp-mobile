using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverFoodManagerData
    {
        //267bdc: packed main6/side7/side7, fixed category18 and material variant0.
        public static IReadOnlyList<Dish> CreateLunchBox(uint packed, uint girl)
        {
            if (girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            var elements = new[] { ((packed & 0xfffff) >> 14) + 180, ((packed & 0x3fff) >> 7) + 199, (packed & 127) + 199 };
            var dishes = new List<Dish>();
            for (var i = 0; i < elements.Length; i++)
            {
                var element = elements[i];
                var row = element < ElementParts.Length ? (int)element : 0;
                var genre = Genres[row];
                var parts = ElementParts[row].Select(ids => new Part(ids, false)).ToList();
                if (genre != 0)
                    parts.Add(new Part(BodyModels[BodyModelIndices[(((genre < 33 ? genre : 33) * 29 + 18) * 3 + girl) * 3]], true));
                dishes.Add(new Dish
                {
                    Element = element, Metadata = Array.AsReadOnly(ElementMetadata[row]),
                    Nodes = Array.AsReadOnly(ElementNodes[row]), Parts = parts.AsReadOnly(),
                    Position = Array.AsReadOnly(new[] { 0f, 0f, i == 2 ? 3.464f : 0f }),
                    Rotation = Array.AsReadOnly(new float[3]), Scale = Array.AsReadOnly(new[] { 1f, 1f, 1f })
                });
            }
            return dishes.AsReadOnly();
        }
    }
}
