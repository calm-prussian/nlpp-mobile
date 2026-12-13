namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverFoodMenuCatalog
    {
        //260cf0 reads the food row price; selection only admits catalogued IDs.
        public static int BasePrice(int food)
        {
            if (food < 0 || food >= Prices.Length) throw new System.ArgumentOutOfRangeException(nameof(food));
            return Prices[food];
        }
        public static bool CanOpen(int category)
        {
            for (var i = 0; i < ShopCategories.GetLength(0); i++)
                if (ShopCategories[i, 0] == category) return ShopCategories[i, 1] != 0;
            return false;
        }
        public static int CouponItem(int category)
        {
            for (var i = 0; i < CouponMap.GetLength(0); i++)
                if (CouponMap[i, 0] == category) return CouponMap[i, 1];
            return -1; //72dac8 audited across the complete signed16 domain.
        }
    }
}
