using System;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverFoodManagerData
    {
        // 2619b4: any dish whose inventory-backed material variant is2.
        public static bool HasUpgradedDish(uint foodset, LovePlusLoverItemInventory inventory,
            Action<int> requireCategory = null)
        {
            if (inventory == null) return false;
            var index = foodset < SetElements.Length ? (int)foodset : 0;
            foreach (var element in SetElements[index])
            {
                var genre = Genres[element];
                //264998 reads category3 first, but only for tea-cup genre13.
                //Unrelated dishes do not require either inventory child.
                if (genre == 13) requireCategory?.Invoke(3);
                if (genre == 2 || genre == 3 || genre == 5 || genre == 8 || genre == 9 || genre == 11 ||
                    genre == 13 || genre == 24 || genre == 25 || genre == 27 || genre == 28 || genre == 29)
                    requireCategory?.Invoke(6);
                if (ResolveMaterialVariant(foodset, genre, inventory) == 2) return true;
            }
            return false;
        }
    }
}
