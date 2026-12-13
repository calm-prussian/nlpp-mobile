using System;

namespace LovePlus.Scenario
{
    public static class LovePlusLplusSceneObjects
    {
        //1f4030/7d6390. This is a separate scene object, not an equipped item.
        public static uint Resource(uint activity)
        {
            switch(activity)
            {
                case 3: case 17: return 0x09da0014;
                case 6: case 8: case 9: case 16: case 28: return 0x09da0018;
                case 10: return 0x09da0009;
                case 12: return 0x09da000a;
                default: return 0;
            }
        }
        //1f6bfc uses a script selector distinct from the activity table.
        public static uint ScriptResource(uint selector)
        {
            switch (selector)
            {
                case 3: return 0x09da0014;
                case 8: case 9: case 10: return 0x09da0019;
                case 11: return 0x09da0003;
                case 13: return 0x09da000a;
                default: return 0;
            }
        }

        public static float[] PositionCentimeters(int girl)
        {
            if(girl<0||girl>2)throw new ArgumentOutOfRangeException(nameof(girl));
            //754d74 static constructor ->8d6aec;1f6d4c passes it to6d63c8.
            return new[]{0f,new[]{103f,99.5f,107f}[girl],20f};
        }
        public static string ModelId(uint resource)
        {
            switch(resource)
            {
                case 0: return null;
                case 0x09da0014: return "Package_02514/table_020__table_020_00";
                case 0x09da0018: return "Package_02514/table_024__table_024_00";
                case 0x09da0009: return "Package_02514/table_009__table_009_00";
                case 0x09da000a: return "Package_02514/table_010__table_010_00";
                case 0x09da0019: return "Package_02514/table_025__table_025_00";
                case 0x09da0003: return "Package_02514/table_002__table_002_00";
                default: throw new ArgumentOutOfRangeException(nameof(resource));
            }
        }
    }
}
