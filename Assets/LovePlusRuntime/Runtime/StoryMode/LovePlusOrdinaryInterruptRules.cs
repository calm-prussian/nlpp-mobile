using System;

namespace LovePlus.Scenario
{
    /// <summary>3e7d88/3e7fa4 prohibition and 7c80a0 ordinary interrupt routes.
    /// Tables extracted from code.bin SHA256 6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c.</summary>
    public static class LovePlusOrdinaryInterruptRules
    {
        private static readonly int[] ProhibitedScripts = { 153, 800, 901, 912, 913, 925, 931, 933, 936,
            950, 951, 953, 954, 955, 960, 961, 962, 963, 965, 970, 971 };
        private static readonly byte[] ProhibitedLowScripts = { 1, 2, 3, 4, 5, 6, 7, 12, 13, 16, 17, 35, 36, 40, 41, 42, 44, 45, 50, 52, 56, 57, 58, 59, 60, 64, 65, 66, 67, 68, 70, 71, 72, 73, 74, 76, 77, 78, 79, 80, 84, 86, 87, 89, 90, 91, 92, 93, 98, 100, 101, 102, 106, 109, 111, 112, 113, 116, 117, 127, 128, 130, 132, 134, 135, 136, 137, 138, 141, 144, 153, 155, 156, 158, 159 };
        private static readonly uint[] ProhibitedRoutes =
        {
            0x000e000au, 0x000e000bu, 0x000f00c9u, 0x000f00cau, 0x000f00d2u, 0x000f00d3u, 0x000f00d4u, 0x000f00dcu,
            0x000f00e6u, 0x000f014au, 0x000f014bu, 0x000f014cu, 0x000f014du, 0x000f014eu, 0x000f0154u, 0x000f0155u,
            0x000f0156u, 0x000f0157u, 0x000f0158u, 0x000f015eu, 0x000f015fu, 0x000f0160u, 0x000f0161u, 0x000f0162u,
            0x000f0163u, 0x000f0164u, 0x000f0165u, 0x000f0166u, 0x000f0167u, 0x001901f4u, 0x00370064u, 0x00370065u,
            0x00370066u, 0x00370067u, 0x00370068u, 0x00370069u, 0x003d0104u, 0x003d0105u, 0x003d0106u, 0x003d0107u,
            0x003d010eu, 0x003d0118u, 0x003d0119u, 0x003d011au, 0x003d0122u, 0x003d0123u, 0x003e0000u, 0x003e0001u,
            0x003e0002u, 0x003e000au, 0x003e000bu, 0x003e000cu, 0x003e0014u, 0x003e0028u, 0x003e0029u, 0x003e002au,
            0x003e003cu, 0x003e003du, 0x003e003eu, 0x003e0046u, 0x003e0047u, 0x003e0048u, 0x003e0050u, 0x003e0051u,
            0x003e0052u, 0x003e0082u, 0x003e0083u, 0x003f001eu, 0x003f001fu, 0x003f0020u, 0x003f006eu, 0x003f006fu,
            0x003f0082u, 0x003f0083u, 0x0060000au, 0x0060000bu, 0x00680154u, 0x00680155u, 0x00680156u, 0x00680157u,
            0x00680158u, 0x00680159u, 0x0068015eu, 0x00680168u, 0x006802bcu, 0x006802bdu, 0x006802beu, 0x006802c6u,
            0x006802c7u, 0x006802c8u, 0x00680320u, 0x00680321u, 0x00680322u, 0x006b0064u, 0x006b0065u, 0x006b0066u,
            0x006b006eu, 0x006b006fu, 0x006b0070u, 0x006b0071u, 0x006b0072u, 0x006b0078u, 0x006b0079u, 0x006b007au,
            0x006b007bu, 0x006b007cu, 0x006b0082u, 0x006b0083u, 0x006b0084u, 0x006b0085u, 0x006b0086u, 0x006b0087u,
            0x006b0088u, 0x006b0089u, 0x006b008au, 0x006b008bu, 0x006b008cu, 0x006b008du, 0x006b008eu, 0x006b008fu,
            0x006b0090u, 0x006b0091u, 0x006b0092u, 0x006b0093u, 0x006b0094u, 0x006b0095u, 0x006b0096u, 0x006b0097u,
            0x006b0098u, 0x006b0099u, 0x006b009au, 0x006b009bu, 0x006b009cu, 0x006b009du, 0x006b009eu, 0x006b009fu,
            0x006b012cu, 0x006b0136u, 0x006b0137u, 0x006b0138u, 0x006b0139u, 0x006b013au, 0x006b013bu, 0x006b013cu,
            0x006b013du, 0x006b013eu, 0x006b013fu, 0x006b0140u, 0x006b0141u, 0x006b042eu, 0x006b042fu, 0x006b0430u,
            0x006b0438u, 0x006b0439u, 0x006b043au, 0x006b0456u, 0x006b0457u, 0x006b0458u, 0x006b0460u, 0x006b046au,
            0x006b046bu, 0x006b046cu, 0x006b046du, 0x006b0474u, 0x006b047eu, 0x006b0488u, 0x006b0492u, 0x006b049cu,
            0x006b04a6u, 0x006c0064u, 0x006c0065u, 0x006c0066u, 0x006c0067u, 0x006c0068u, 0x006c006eu, 0x006c006fu,
            0x006c0070u, 0x006c0071u, 0x006c0072u, 0x006c00c8u, 0x006c00c9u, 0x006c00cau, 0x006c00cbu, 0x006c00d2u,
            0x006c00d3u, 0x006c00d4u, 0x006c00d5u, 0x006c00d6u, 0x006c00d7u, 0x006c00d8u, 0x006c00d9u, 0x006c00dau,
            0x006c00dbu, 0x006c00dcu, 0x006c00ddu, 0x006c00e6u, 0x006c00e7u, 0x006c00e8u, 0x006c00e9u, 0x006c012cu,
            0x006c012du, 0x006c012eu, 0x006c012fu, 0x006c0130u, 0x006c0136u, 0x006c0137u, 0x006c0138u, 0x006c0139u,
            0x006c013au, 0x006c013bu, 0x006c013cu, 0x006c0190u, 0x006c0191u, 0x006c019au, 0x006c019bu, 0x006c019cu,
            0x006c019du, 0x006c01a4u, 0x006c01a5u, 0x006c01a6u, 0x006c01aeu, 0x006c01afu, 0x006c01b0u, 0x006c01b8u,
            0x006c01b9u, 0x006c01bau, 0x006c01bbu, 0x006c01f4u, 0x006c01feu, 0x006c01ffu, 0x006c0200u, 0x006c0201u,
            0x006c0202u, 0x006c0203u, 0x006c0208u, 0x006c0212u, 0x006c0213u, 0x006c0214u, 0x006c0215u, 0x006c0216u,
            0x006c0217u, 0x006c021cu, 0x006c0258u, 0x006c0262u, 0x006c0263u, 0x006c0264u, 0x006c0265u, 0x006c0266u,
            0x006c0267u, 0x006c0268u, 0x006c026cu, 0x006c026du, 0x006c026eu, 0x006c026fu, 0x006c0270u, 0x006c0271u,
            0x006c0272u, 0x006c0276u, 0x006c0277u, 0x006c0278u, 0x006c0279u, 0x006c027au, 0x006c027bu, 0x006c027cu,
            0x006c02bcu, 0x006c02bdu, 0x006c02beu, 0x006c02c6u, 0x006c02d0u, 0x006c02d1u, 0x006c02d2u, 0x006c02dau,
            0x006c02dbu, 0x006c02dcu, 0x006c02e4u, 0x006c02eeu, 0x006c02efu, 0x006c02f0u, 0x006c0320u, 0x006c0321u,
            0x006c032au, 0x006c0334u, 0x006c033eu, 0x006c033fu, 0x006c0340u, 0x006c0341u, 0x006c0342u, 0x006c0343u,
            0x006c0344u, 0x006c0345u, 0x006c0346u, 0x006c0347u, 0x006c0348u, 0x006c0349u, 0x006c0352u, 0x006c0353u,
            0x006c0354u, 0x006c035cu, 0x006c035du, 0x006c035eu, 0x006c0366u, 0x006c0367u, 0x006c0368u, 0x006c0370u,
            0x006c0384u, 0x006c038eu, 0x006c038fu, 0x006c03b6u, 0x006c03e8u, 0x006c03e9u, 0x006c044cu, 0x006c0456u,
            0x006c0457u, 0x006c0458u, 0x006c0459u, 0x006c045au, 0x006c0460u, 0x006c0461u, 0x006c0462u, 0x006c04b0u,
            0x006c04b1u, 0x006c04b2u, 0x006c04bau, 0x006c04bbu, 0x006c04bcu, 0x006c04c4u, 0x006c04c5u, 0x006c04ceu,
            0x006c04cfu, 0x006c0514u, 0x006c0515u, 0x006c0516u, 0x006c0517u, 0x006c0518u, 0x006c0519u, 0x006c051au,
            0x006c051bu, 0x006c051cu, 0x006c051du, 0x006c051eu, 0x006c051fu, 0x006c0520u, 0x006c0521u, 0x006c0522u,
            0x006c0523u, 0x006c0524u, 0x006c0525u, 0x006c0526u, 0x006c0527u, 0x006c0528u, 0x006c0529u, 0x006c052au,
            0x006c052bu, 0x00760064u, 0x0076012cu, 0x0076012du, 0x0076012eu, 0x0076012fu, 0x00760130u, 0x00760131u,
            0x00760132u, 0x00760133u, 0x00760134u, 0x00760135u, 0x00760198u, 0x007601f9u, 0x007601fcu, 0x0076025fu,
            0x0076026bu, 0x007602c1u, 0x007604b4u, 0x007604b8u, 0x0076051fu, 0x0076052eu, 0x0076057fu, 0x007605dcu,
            0x007606a6u, 0x007606a7u, 0x007606a8u, 0x007606a9u, 0x007606aau, 0x007606abu, 0x007606acu, 0x0076070bu,
            0x0076076fu, 0x007607d3u, 0x00760835u, 0x007a00e6u, 0x007a00e7u, 0x007a00e8u, 0x007a00e9u, 0x007a00eau,
            0x007a00ebu, 0x007a00ecu, 0x007a00edu, 0x007a00eeu, 0x007a00efu, 0x007a01f4u, 0x007a01f5u, 0x007a01f6u,
            0x007a01f7u, 0x007a01f8u, 0x007a01f9u, 0x007a01fau, 0x007a01fbu, 0x007a01fcu, 0x007a01fdu, 0x007a01feu,
            0x007a01ffu, 0x007a0200u, 0x007a0201u, 0x007a0202u, 0x007a0203u, 0x007a0204u, 0x007a0205u, 0x007a0208u,
            0x007a0209u, 0x007a020au, 0x007a0258u, 0x007a0259u, 0x007a025au, 0x007a02bcu, 0x007a02bdu, 0x007a02c6u,
            0x007a02c7u, 0x007b00c8u, 0x007b00c9u, 0x00830000u, 0x00830001u, 0x00830002u, 0x00830003u, 0x00830004u,
            0x00830005u, 0x0083000au, 0x0083000bu, 0x0083000cu, 0x00830014u, 0x00830015u, 0x00830016u, 0x00830017u,
            0x0083001eu, 0x00830028u, 0x00830032u, 0x00830033u, 0x0083003cu, 0x00830046u, 0x00830047u, 0x00830048u,
            0x00830064u, 0x00830065u, 0x0083006eu, 0x0083006fu, 0x00830070u, 0x00830071u, 0x00830078u, 0x00830082u,
            0x0083008cu, 0x0083008du, 0x0083008eu, 0x0083008fu, 0x00830096u, 0x008300c8u, 0x008300c9u, 0x008300cau,
            0x008300d2u, 0x008300d3u, 0x008300dcu, 0x008300ddu, 0x0083012cu, 0x0083012du, 0x008301f4u, 0x008301f5u,
            0x008301f6u, 0x00830258u, 0x00830262u, 0x00830263u, 0x00830264u, 0x00830265u, 0x00830266u, 0x00830267u,
            0x0083026cu, 0x0083026du, 0x00830276u, 0x00830280u, 0x00830281u, 0x00830282u, 0x008302bcu, 0x008302c6u,
            0x008302c7u, 0x008302c8u, 0x00830320u, 0x00830321u, 0x00830322u, 0x0083032au, 0x00830384u, 0x0083038eu,
            0x0083038fu, 0x00830390u, 0x008303e8u, 0x008303e9u, 0x0083044cu, 0x0083044du, 0x0083044eu, 0x00830456u,
            0x00830457u, 0x00830458u, 0x00830460u, 0x00830461u, 0x00830462u, 0x0083046au, 0x0083046bu, 0x0083046cu,
            0x00830474u, 0x00830475u, 0x00830476u, 0x0083047eu, 0x00830488u, 0x00830489u, 0x0083048au, 0x008304b0u,
            0x008304b1u, 0x008304b2u, 0x008304bau, 0x008304bbu, 0x008304bcu, 0x008304c4u, 0x008304c5u, 0x008304c6u,
            0x008304ceu, 0x008304cfu, 0x008304d8u, 0x008304d9u, 0x00830514u, 0x00830578u, 0x00830579u, 0x00830582u,
            0x00830583u, 0x00830584u, 0x008305dcu, 0x008305e6u, 0x008305e7u, 0x008305e8u, 0x00830640u, 0x0083064au,
            0x0083064bu, 0x0083064cu, 0x0083064du, 0x0083064eu, 0x00830654u, 0x008b0000u, 0x008b0001u, 0x008b0002u,
            0x008b0003u, 0x008e013cu, 0x008e013du, 0x008e013eu, 0x008e013fu, 0x008e0140u, 0x008e0141u, 0x008e0144u,
            0x008f0005u, 0x008f0006u, 0x008f0007u, 0x008f0008u, 0x008f0009u, 0x008f001eu, 0x00920028u, 0x00920032u,
            0x00920078u, 0x009200a0u, 0x009200aau, 0x009200b4u, 0x0092012cu, 0x00920131u, 0x00920136u, 0x00920140u,
            0x0092014au, 0x00920154u, 0x00920156u, 0x00920158u, 0x0092015au, 0x0092015eu, 0x00920160u, 0x00920162u,
            0x00920164u, 0x00920168u, 0x0092016au, 0x0092016cu, 0x0092016eu, 0x00920172u, 0x0092017cu, 0x00920186u,
            0x00970175u, 0x0097017cu, 0x0097017fu, 0x00970181u, 0x009801d9u, 0x009801e0u, 0x009801e3u, 0x009801e5u,
        };
        public static int ScriptNumber(ulong token)
        {
            var high = (uint)(token >> 32); var low = (uint)token;
            var number = (int)((high & 0xffffff) >> 8);
            return (high & 0xe0fc00c0u) == 0 && (low & 0xf0fc00u) == 0 &&
                (high >> 24) >= 1 && (high >> 24) <= 26 && number <= 999 ? number : -1;
        }
        public static bool Prohibited(ulong token)
        {
            var number = ScriptNumber(token);
            if (number < 0 || IsSpecialEvent(token, number)) return true;
            var high = (uint)(token >> 32); var low = (uint)token;
            if (high >> 24 == 16) return true;
            if (number >= 800) return false;
            return Array.BinarySearch(ProhibitedLowScripts, unchecked((byte)number)) >= 0 ||
                Array.BinarySearch(ProhibitedRoutes, (low >> 24) | (high << 8)) >= 0;
        }

        // 3e7b9c uses its own low-script and route tables before calling 3e7d88.
        private static readonly byte[] CameraProhibitedLowScripts =
        {
            1, 2, 3, 4, 6, 17, 35, 36, 41, 42, 44, 45, 50, 52, 56, 57, 58, 59,
            60, 62, 64, 65, 66, 67, 70, 71, 72, 73, 74, 76, 77, 78, 79, 80,
            86, 87, 89, 90, 92, 98, 100, 101, 102, 106, 111, 112, 113, 127,
            128, 131, 134, 135, 136, 138, 141, 142, 143, 144, 155, 158, 159
        };
        private static readonly uint[] CameraProhibitedRoutes = { 0x101388, 0x150000, 0x1901f4, 0x92012c };

        public static bool AllowsStoryCamera(ulong token)
        {
            var number = ScriptNumber(token);
            if (number < 0) return false;
            var high = (uint)(token >> 32); var low = (uint)token;
            if (high >> 24 == 16) return number == 970;
            if (number < 800)
                return Array.BinarySearch(CameraProhibitedLowScripts, unchecked((byte)number)) < 0 &&
                    Array.BinarySearch(CameraProhibitedRoutes, (low >> 24) | (high << 8)) < 0;
            return number == 901 || number == 963 || number == 970 || !IsSpecialEvent(token, number);
        }

        private static bool IsSpecialEvent(ulong token, int number)
        {
            if (Array.BinarySearch(ProhibitedScripts, number) >= 0) return true;
            var high = (uint)(token >> 32); var low = (uint)token;
            var prefix = high >> 24;
            if (prefix == 1 || prefix == 11 || prefix == 20)
            {
                if (high == ((prefix << 24) | 0x38403u) &&
                    (low == 0xf2010000u || low == 0xf2020000u || low == 0xf2030000u)) return true;
                if (high == ((prefix << 24) | 0x3cd00u) && low == 0) return true;
            }
            return false;
        }
        public static ulong Route(int girl, int character)
        {
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            var script = LovePlusFriendModeNativeRules.ScriptNumberForCharacterType((uint)girl, character);
            if (script < 1 || script > 3) throw new InvalidOperationException("Ordinary interaction requires an active personality.");
            var prefix = new uint[] { 20, 11, 1 }[girl];
            return ((ulong)((prefix << 24) | 0x39007u) << 32) | 0xd0000000ul | ((ulong)script << 16);
        }
    }
}
