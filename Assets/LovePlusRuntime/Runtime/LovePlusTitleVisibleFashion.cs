namespace LovePlus.Scenario
{
    public static class LovePlusTitleVisibleFashion
    {
        //5bad7c's slot2 loader resolves4132bc(selector) independently from
        //423648(selector,variant). A missing FSP variant row does not remove
        //the main leg model: e.g. Title's478 links660/v1, whose FSP row isv0.
        public static bool TryResolveCloth(LovePlusFashionDocument database, int characterAxis,
            uint selector, uint variant, out LovePlusFashionResolution resolution)
        {
            return database.TryResolveVisibleCloth(characterAxis, selector, variant, out resolution);
        }
    }
}
