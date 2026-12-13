using System;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Original41b724/42205c display-only wardrobe and hair choices.</summary>
    public static partial class LovePlusFashionDisplayRules
    {
        private readonly struct Garment
        {
            public readonly short Selector;
            public readonly byte Variant;
            public Garment(short selector, byte variant) { Selector = selector; Variant = variant; }
        }

        private readonly struct Setter
        {
            public readonly int Girl, Slot, Selector, BodyType;
            public readonly uint[] Seen;
            public Setter(int girl, int slot, int selector, int bodyType, uint[] seen)
            { Girl = girl; Slot = slot; Selector = selector; BodyType = bodyType; Seen = seen; }
        }

        //41b724 uses no inventory or saved clothing filters. Its pool and
        //selection order differ from the ordinary Date clothing transaction.
        public static void Clothing(uint girl, DateTime clock, LovePlusShoppingSwimwear.Cache cache,
            LovePlusLoverAppearanceState appearance, Func<uint, uint> random,
            Action<int, short, byte> apply, Action schoolFallback)
        {
            if (girl >= 3 || cache == null || random == null || apply == null || schoolFallback == null)
                throw new ArgumentException("The original fashion show owner is unavailable.");
            var month = clock.Month;
            var season = month < 3 || month == 12 ? 3 : month < 6 ? 0 : month < 9 ? 1 : 2;
            var bodyType = -1;
            for (var slot = 0; slot < 4; slot++)
            {
                short selector;
                if (slot == 1 && bodyType == 0 || slot == 3) selector = -1;
                else if (slot == 2) selector = new short[] { 660, 753, 851 }[girl];
                else
                {
                    var pool = ClothingPools[(girl * 4 + season) * 2 + slot];
                    if (pool.Length == 0) { schoolFallback(); return; }
                    Garment selected;
                    do
                    {
                        selected = pool[pool.Length == 1 ? 0 : Draw(random, (uint)pool.Length)];
                    }
                    while (slot == 0 && pool.Length > 1 &&
                        cache.Read(1).Equals(new LovePlusShoppingSwimwear.Garment(selected.Selector, selected.Variant)));
                    if (slot == 0)
                        //+60/+62 is exactly the first shopping-swimwear slot,
                        //not an independent "last shown clothes" history.
                        cache.Write(0, new LovePlusShoppingSwimwear.Garment(selected.Selector, selected.Variant));
                    selector = selected.Selector;
                }
                var setter = Setters.First(value => value.Girl == girl && value.Slot == slot && value.Selector == selector);
                ObserveSeen(appearance, setter.Seen);
                //Retail records the selected variant in+62, but passes zero
                //to41d3ec here. Do not pass the cached variant to the model.
                apply(slot, selector, 0);
                if (slot == 0) bodyType = setter.BodyType;
            }
        }

        public static void Hair(uint girl, LovePlusShoppingSwimwear.Cache cache,
            LovePlusLoverAppearanceState appearance, Func<uint, uint> random,
            Action<short, int, int> apply)
        {
            if (girl >= 3 || cache == null || random == null || apply == null)
                throw new ArgumentException("The original hair show owner is unavailable.");
            var family = appearance?.hair_210 ?? LovePlusLoverClothingSelection.DefaultHair(girl);
            var current = appearance?.hair_212 ?? 0;
            if (family < 0 || family >= 3)
                throw new NotSupportedException("The actual hair show family is unknown or invalid.");
            int style, selector;
            do
            {
                style = (int)Draw(random, 24);
                if (style >= 21 && style <= 23 || style == cache.LastHairShowStyle || style == current)
                    continue;
                selector = LovePlusLoverDateHair.Selector((int)girl, family, style);
                if (selector < 0) continue;
                cache.LastHairShowStyle = (sbyte)style;
                apply((short)selector, family, style);
                return;
            }
            while (true);
        }

        private static void ObserveSeen(LovePlusLoverAppearanceState owner, uint[] masks)
        {
            if (owner == null || masks.All(value => value == 0)) return;
            if (owner.clothing_seen_298?.Length != 4)
                throw new NotSupportedException("The original fashion display seen owner is unknown.");
            for (var i = 0; i < 4; i++) owner.clothing_seen_298[i] |= masks[i];
        }

        private static uint Draw(Func<uint, uint> random, uint bound)
        {
            var value = random(bound);
            if (value >= bound) throw new InvalidOperationException("Fashion show random draw exceeded the original bound.");
            return value;
        }
    }
}
