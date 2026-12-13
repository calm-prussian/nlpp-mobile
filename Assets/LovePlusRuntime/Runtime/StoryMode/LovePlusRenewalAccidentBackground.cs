using System;

namespace LovePlus.Scenario
{
    /// <summary>578280 loads resource169e0001;5781d8 searches its ushort background IDs.
    /// Source Package05679/skinship_accident.sab SHA256 d330c0d2739c5af4ef7dbef4579f33d536917dd5a45c50fe8eb3776c6cf1feb7.</summary>
    public static class LovePlusRenewalAccidentBackground
    {
        private static readonly ushort[] Values = { 0, 1, 2, 3, 4, 5, 6, 8, 9, 15, 16, 17, 18, 19, 20, 23, 26, 27, 29, 30, 31, 32, 36, 40, 43, 47, 48, 50, 54, 56, 61, 63, 64, 66, 68, 70, 72, 73, 75, 76, 77, 78, 79, 80, 85, 86, 87, 91, 94, 95, 97, 98, 100, 101, 105, 106, 107, 108, 109, 110, 112, 113, 114, 115, 116, 117, 119, 121, 123, 125, 127, 128, 129, 130, 131, 165, 166, 214, 215, 229, 230, 231, 232, 258, 259, 260, 264, 265, 271, 273, 274, 275, 276, 285, 287, 288, 289, 290, 293, 294, 295, 296, 297, 298, 299, 300, 319, 320, 322, 324, 326, 328, 333, 334, 335, 336, 337, 338, 339, 340, 369, 371, 372, 373, 374, 375, 376, 377, 378, 408, 409, 412, 418, 425, 427, 431, 435, 437, 439, 445, 446, 447, 448, 449, 450, 451, 452 };
        public static bool Contains(int background) => Array.BinarySearch(Values, unchecked((ushort)background)) >= 0;
    }
}
