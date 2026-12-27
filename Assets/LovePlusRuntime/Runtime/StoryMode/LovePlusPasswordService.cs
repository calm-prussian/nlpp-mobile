using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public enum LovePlusPasswordStatus { Success, Duplicate, Invalid, LegacyRequiresUi }
    public enum LovePlusPasswordRewardKind { Gift, Money, LegacyLinkage }

    public sealed class LovePlusPasswordResult
    {
        public LovePlusPasswordStatus Status { get; }
        public int ClaimIndex { get; }
        public int Girl { get; }
        public LovePlusPasswordRewardKind RewardKind { get; }
        public int LegacyVoiceCode { get; }
        internal LovePlusPasswordResult(LovePlusPasswordStatus status, int index = -1,
            LovePlusPasswordRewardKind? explicitKind = null, int legacyVoiceCode = -1)
        {
            Status = status;
            ClaimIndex = index;
            Girl = index >= 0 && index < 12 ? index % 3 : index >= 20 && index <= 22 ? index - 20 : -1;
            RewardKind = explicitKind ?? (index >= 0 && LovePlusPasswordData.Rewards[index] == -1
                ? LovePlusPasswordRewardKind.Money : LovePlusPasswordRewardKind.Gift);
            LegacyVoiceCode = legacyVoiceCode;
        }
    }

    /// <summary>Title password submission. Claims belong to the common save;
    /// actual item receipts are applied when the corresponding Lover Home loads.</summary>
    public sealed class LovePlusPasswordService
    {
        private readonly LovePlusJsonSaveStore store;
        private static readonly HashSet<string> Special = new HashSet<string>(LovePlusPasswordData.SpecialPasswords, StringComparer.Ordinal);
        private static readonly Dictionary<string, int> LegacyIndices = BuildLegacyIndexMap();

        // Verified 549 (LegacyPasswords index, EVSDB raw voice ID) pairs from Package_04074/EVSDB.evsvbin (535 unique overrides).
        // Must be declared BEFORE LegacyEvsRawVoices = BuildLegacyEvsMap() due to C# textual static initializer order.
        private static readonly int[] LegacyEvsPairs =
        {
            2, 61131, 5, 4717, 7, 59926, 9, 565, 20, 4722, 24, 2880, 25, 32413, 90, 61145, 212, 4731, 214, 32979, 217, 32980, 218, 4734,
            221, 61158, 223, 61162, 504, 32984, 505, 32985, 523, 32988, 526, 32989, 551, 2596, 554, 32993, 562, 32996, 563, 61179, 564, 32998, 693, 61182,
            694, 61185, 697, 4755, 700, 32131, 702, 4761, 705, 4764, 706, 4766, 707, 61196, 711, 61200, 712, 33013, 713, 33014, 715, 4773, 718, 33018,
            729, 61224, 732, 33035, 734, 4799, 735, 57826, 737, 33045, 738, 33047, 741, 61239, 742, 33054, 745, 61246, 749, 60010, 751, 4818, 752, 33068,
            755, 4819, 759, 4827, 760, 3363, 763, 4829, 764, 33073, 767, 33079, 769, 4832, 770, 4833, 771, 61269, 777, 32586, 779, 61273, 780, 4844,
            781, 61276, 784, 33099, 793, 33102, 796, 33105, 1274, 33108, 1277, 33111, 6017, 4716, 6022, 61133, 6031, 32971, 6035, 61137, 6117, 61142, 6123, 61146,
            6128, 32977, 6229, 61153, 6231, 56867, 6236, 61155, 6238, 61160, 6504, 4738, 6507, 28719, 6515, 4739, 6523, 32987, 6552, 61173, 6588, 56870, 6589, 4749,
            6687, 59613, 6688, 4757, 6691, 61193, 6692, 4765, 6698, 4771, 6699, 33011, 6702, 33016, 6703, 61208, 6706, 33020, 6708, 33022, 6710, 4783, 6711, 30668,
            6712, 61219, 6713, 4785, 6715, 33027, 6716, 30732, 6717, 4786, 6718, 4787, 6719, 3572, 6723, 61223, 6724, 33034, 6725, 61227, 6726, 61230, 6731, 61234,
            6734, 61235, 6737, 61238, 6740, 4803, 6741, 61242, 6745, 56970, 6748, 33060, 6750, 4810, 6751, 61250, 6755, 4815, 6756, 33065, 6757, 61256, 6758, 33066,
            6764, 61261, 6765, 4821, 6766, 4823, 6768, 33071, 6769, 4078, 6773, 32828, 6776, 4834, 6778, 4837, 6779, 61270, 6780, 33086, 6781, 33087, 6788, 4841,
            6789, 61274, 6790, 3666, 6792, 4843, 6798, 33100, 6802, 61278, 6804, 33104, 6806, 4847, 6807, 4848, 7262, 61283, 11844, 61136, 11845, 4721, 11924, 4726,
            11934, 61150, 12044, 4736, 12051, 59242, 12274, 1402, 12280, 1422, 12281, 4740, 12284, 32986, 12296, 4743, 12297, 32990, 12319, 58998, 12320, 61176, 12424, 33001,
            12425, 58638, 12427, 4758, 12429, 61189, 12431, 4759, 12432, 61190, 12436, 33006, 12437, 4767, 12439, 4775, 12441, 4776, 12446, 61210, 12448, 33023, 12449, 61214,
            12451, 61220, 12452, 61221, 12453, 4790, 12454, 61228, 12455, 4795, 12456, 29664, 12457, 61231, 12458, 59645, 12459, 33039, 12460, 4800, 12462, 61240, 12463, 4804,
            12464, 61243, 12468, 61245, 12469, 33056, 12472, 32781, 12474, 61257, 12475, 920, 12478, 33069, 12481, 33072, 12484, 4830, 12485, 4831, 12489, 33076, 12490, 61267,
            12492, 33078, 12493, 925, 12494, 1422, 12497, 33091, 12498, 61272, 12502, 33097, 12505, 33098, 12509, 61280, 12865, 33112, 16485, 4715, 16486, 32965, 16492, 61135,
            16496, 60238, 16588, 61147, 16591, 61149, 16692, 61156, 16929, 836, 16930, 32983, 16966, 28700, 16973, 398, 16992, 4747, 17085, 61188, 17088, 58815, 17089, 61081,
            17090, 4762, 17091, 31743, 17093, 4531, 17094, 61195, 17096, 61199, 17097, 4772, 17099, 32586, 17104, 59660, 17106, 4782, 17109, 33024, 17110, 61218, 17111, 2491,
            17115, 32586, 17116, 61226, 17118, 4794, 17122, 33036, 17123, 61232, 17124, 33038, 17126, 61233, 17127, 33040, 17128, 4801, 17129, 33044, 17131, 56915, 17133, 57375,
            17136, 58671, 17139, 61248, 17142, 33063, 17143, 3363, 17144, 4813, 17145, 61254, 17148, 61255, 17150, 61260, 17153, 61263, 17157, 33077, 17159, 33085, 17160, 4839,
            17161, 3546, 17162, 4840, 17163, 33089, 17165, 61271, 17177, 60225, 17539, 33107, 17558, 33113, 21351, 61132, 21352, 32966, 21353, 58814, 21355, 1332, 21357, 32973,
            21360, 61139, 21430, 59029, 21432, 32976, 21433, 4727, 21532, 4735, 21535, 32981, 21540, 32982, 21748, 61166, 21758, 4742, 21784, 61171, 21799, 32995, 21802, 4748,
            21907, 4753, 21908, 61183, 21910, 4756, 21911, 61187, 21914, 33003, 21915, 4760, 21916, 59733, 21918, 61192, 21919, 4763, 21920, 33007, 21921, 61194, 21924, 33010,
            21925, 57164, 21926, 4774, 21931, 61209, 21932, 4780, 21935, 61216, 21939, 4789, 21940, 33029, 21944, 33043, 21946, 61236, 21954, 61249, 21956, 33061, 21958, 61252,
            21961, 4814, 21964, 4820, 21965, 4822, 21970, 61265, 21974, 61268, 21979, 33083, 21991, 58866, 26139, 2596, 26143, 32972, 26144, 61138, 26148, 4723, 26149, 4724,
            26328, 4732, 26331, 61154, 26333, 61030, 26557, 61170, 26577, 32991, 26584, 29007, 26586, 4746, 26589, 61175, 26603, 4750, 26690, 2613, 26691, 750, 26697, 61202,
            26698, 61203, 26700, 4778, 26702, 33021, 26705, 61213, 26706, 714, 26707, 1415, 26710, 61225, 26714, 4798, 26715, 33037, 26719, 33042, 26722, 633, 26723, 61244,
            26725, 4807, 26726, 33057, 26727, 4808, 26736, 61258, 26741, 4825, 26742, 4826, 26746, 33074, 26748, 33075, 26750, 4836, 26757, 61275, 26759, 56830, 26766, 2424,
            26767, 61281, 27148, 61284, 30918, 32964, 30921, 32967, 30927, 32969, 30928, 61134, 30929, 566, 30940, 871, 30989, 61141, 30992, 59947, 30999, 4725, 31126, 32978,
            31129, 61159, 31131, 61161, 31336, 843, 31364, 61172, 31365, 31743, 31373, 32992, 31378, 61174, 31386, 32997, 31492, 4752, 31494, 2613, 31496, 4754, 31497, 33002,
            31499, 33004, 31501, 61191, 31502, 31446, 31506, 33008, 31507, 4770, 31513, 61207, 31515, 33017, 31516, 4777, 31525, 4784, 31527, 4791, 31530, 33033, 31531, 61229,
            31532, 4797, 31533, 60210, 31537, 33046, 31541, 61241, 31542, 33055, 31545, 61247, 31548, 33062, 31550, 4816, 31552, 33067, 31557, 4828, 31560, 33080, 31565, 33084,
            31567, 33092, 31571, 32511, 31572, 56999, 31953, 33110, 35750, 32970, 35830, 4729, 35929, 61151, 35937, 4737, 35939, 61163, 36193, 61168, 36243, 1435, 36352, 57258,
            36357, 4769, 36359, 33012, 36360, 818, 36361, 61201, 36366, 61205, 36367, 2826, 36372, 4781, 36374, 2751, 36375, 61215, 36376, 61217, 36379, 33028, 36380, 57357,
            36383, 4792, 36386, 57165, 36387, 33049, 36388, 33050, 36390, 4351, 36392, 33052, 36393, 33053, 36394, 4806, 36395, 60388, 36399, 33058, 36401, 4809, 36406, 60936,
            36408, 371, 36409, 4812, 36410, 61251, 36411, 61253, 36417, 61262, 36421, 3594, 36423, 57258, 36430, 33088, 36434, 4842, 36439, 61279, 36440, 33103, 36442, 4846,
            36444, 33106, 36445, 4849, 36783, 31591, 36785, 61282, 40491, 32968, 40492, 4720, 40502, 61140, 40507, 32974, 40568, 61143, 40570, 61144, 40586, 4728, 40686, 61152,
            40689, 4733, 40940, 61169, 40971, 61178, 40974, 32999, 40984, 61180, 41069, 61181, 41071, 61186, 41074, 33005, 41076, 4768, 41079, 61204, 41080, 33015, 41085, 4779,
            41087, 33025, 41089, 33026, 41092, 57375, 41095, 33030, 41097, 33032, 41098, 57350, 41100, 57165, 41103, 32851, 41105, 61237, 41106, 4805, 41108, 32505, 41117, 33064,
            41119, 4817, 41120, 61259, 41123, 4824, 41130, 61264, 41132, 61266, 41134, 32919, 41135, 60438, 41139, 33082, 41141, 33090, 41143, 33093, 41146, 33095, 41150, 61277,
            41153, 4346, 41156, 59252, 41537, 33109, 41538, 4850, 41539, 32901, 45296, 56948, 45302, 31591, 45303, 4718, 45304, 4719, 45307, 32131, 45379, 1431, 45383, 32975,
            45385, 61148, 45388, 4730, 45490, 61157, 45497, 61164, 45699, 61165, 45717, 4741, 45719, 61167, 45736, 4744, 45739, 4745, 45743, 32994, 45747, 61177, 45757, 33000,
            45758, 4751, 45845, 61184, 45847, 816, 45850, 61197, 45851, 61198, 45852, 33009, 45853, 57165, 45854, 669, 45856, 61206, 45858, 33019, 45859, 2596, 45862, 61211,
            45864, 61212, 45868, 4788, 45869, 61222, 45870, 33031, 45871, 4793, 45872, 4796, 45875, 33041, 45877, 4802, 45879, 33048, 45880, 33051, 45891, 33059, 45892, 4811,
            45898, 33070, 45901, 33081, 45902, 4835, 45903, 4838, 45905, 4542, 45906, 33094, 45909, 33096, 45911, 4845, 45913, 33101
        };

        private static readonly Dictionary<int, int> LegacyEvsRawVoices = BuildLegacyEvsMap();

        private static Dictionary<string, int> BuildLegacyIndexMap()
        {
            var map = new Dictionary<string, int>(LovePlusPasswordData.LegacyPasswords.Length, StringComparer.Ordinal);
            for (var i = 0; i < LovePlusPasswordData.LegacyPasswords.Length; i++)
                map[LovePlusPasswordData.LegacyPasswords[i]] = i;
            return map;
        }

        private static Dictionary<int, int> BuildLegacyEvsMap()
        {
            var map = new Dictionary<int, int>(LegacyEvsPairs.Length / 2);
            for (var i = 0; i + 1 < LegacyEvsPairs.Length; i += 2)
                map[LegacyEvsPairs[i]] = LegacyEvsPairs[i + 1];
            return map;
        }

        public LovePlusPasswordService(LovePlusJsonSaveStore store)
        { this.store = store ?? throw new ArgumentNullException(nameof(store)); }

        public LovePlusPasswordResult Redeem(string input)
        {
            var text = Normalize(input);
            if (text == null) return new LovePlusPasswordResult(LovePlusPasswordStatus.Invalid);
            if (text.Length == 10 && text.StartsWith("LV", StringComparison.Ordinal) &&
                LegacyIndices.TryGetValue(text.Substring(3), out var legacyIndex))
            {
                var legacyVoiceCode = LegacyEvsRawVoices.TryGetValue(legacyIndex, out var rawEvsId)
                    ? LovePlusNativeNameVoice.MapLegacyEvsVoiceToOverrideCode(rawEvsId)
                    : -1;
                store.ClaimLegacyPassword(legacyVoiceCode);
                ApplyLegacyPasswordToExistingStorySlots(legacyVoiceCode);
                return new LovePlusPasswordResult(LovePlusPasswordStatus.Success, 24,
                    LovePlusPasswordRewardKind.LegacyLinkage, legacyVoiceCode);
            }
            var index = Special.Contains(text) ? 27 : Array.IndexOf(LovePlusPasswordData.Passwords, text);
            if (index < 0) return new LovePlusPasswordResult(LovePlusPasswordStatus.Invalid);
            return new LovePlusPasswordResult(store.TryClaimPassword(index)
                ? LovePlusPasswordStatus.Success : LovePlusPasswordStatus.Duplicate, index);
        }

        // Original 003db1e0: immediately updates Player+3c custom_28..2d and BIT 0x04000636
        // on any existing save slots (Lover Home load 004b82e0 also reconciles on load).
        private void ApplyLegacyPasswordToExistingStorySlots(int legacyVoiceCode)
        {
            for (var i = 1; i <= LovePlusJsonSaveStore.StorySlotCount; i++)
            {
                var slot = $"save{i:00}";
                if (!store.TryLoad(slot, out var doc) || doc?.scenario_state == null) continue;
                var state = ScenarioGameState.FromSnapshot(doc.scenario_state);
                if (LovePlusLoverPlayerNameSession.ApplyLegacyLinkageClaim(state, legacyVoiceCode, clear0639: false))
                {
                    doc.scenario_state = state.CaptureSnapshot();
                    store.Save(slot, doc);
                }
            }
        }

        public static string Normalize(string input)
        {
            if (string.IsNullOrEmpty(input) || input.Length > 10) return null;
            var characters = input.ToCharArray();
            for (var i = 0; i < characters.Length; i++)
            {
                var value = characters[i];
                if (value == '\u3000')
                    value = ' ';
                else if (value >= '\uff01' && value <= '\uff5e')
                    value = (char)(value - 0xfee0);
                var legacySeparator = characters.Length == 10 && i == 2 &&
                    characters[0] == 'L' && characters[1] == 'V' &&
                    value >= 32 && value <= 126;
                if (!legacySeparator && !(value >= '0' && value <= '9' || value >= 'A' && value <= 'Z' || value >= 'a' && value <= 'z'))
                    return null;
                characters[i] = value;
            }
            return new string(characters);
        }
    }
}
