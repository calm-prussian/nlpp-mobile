using System;

namespace LovePlus.Scenario
{
    /// <summary>ItemHome footer text dispatch. Date metadata is not a separate visible footer.</summary>
    public static partial class LovePlusInventoryDetailRules
    {
        public static int GiftFooter(byte status) => GiftFooters[status];
        public static int ReceivedFooter(byte status) => ReceivedFooters[status];
        public static int SharedFooter(int category, int item)
        {
            if (category < 0 || category > 2 || item < 0 || item >= LovePlusLoverSharedStock.Capacity(category))
                throw new ArgumentOutOfRangeException(nameof(item));
            // 4902f8 is the empty-text vtable implementation for camera and media.
            return category == 2 ? EventFooters[item] : -1;
        }
        public static bool HasFoodSteam(uint element) => element < FoodSteam.Length ? FoodSteam[element] :
            throw new ArgumentOutOfRangeException(nameof(element));
        public static uint FoodEffect(uint element) => element < FoodEffects.Length ? FoodEffects[element] :
            throw new ArgumentOutOfRangeException(nameof(element));
    }
}
