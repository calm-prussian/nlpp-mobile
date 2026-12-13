using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Original section-codec fixtures; not naturally played events or whole Gallery UI.</summary>
    public static class CapsulePrivateRelationshipSmokeTest
    {
        private static int checks;
        private const uint Names = 0x4c510161u;
        public static void RunFromCommandLine()
        {
            checks = 0;
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var native = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/capsule_private_context_native.json")));
            Need((string)native["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "locked code identity");
            foreach (var item in native["rows"])
            {
                var row = (JObject)item; var girl = (int)row["entrygirl"];
                var selected = LovePlusCapsuleHistory.CreateNativeDefaultAppearance(girl);
                selected.Color = new uint[] { (uint)(17 + girl), (uint)(29 + girl), (uint)(43 + girl) }; selected.ColorKind = 2;
                var selectedBefore = selected.ToNativeDescriptor();
                LovePlusLoverModeState original = null; ScenarioGameState originalState = null;
                string sourceBefore = null, flagsBefore = null;
                LovePlusCapsulePrivateRelationship context;
                if (row["associatedgirl"].Type == JTokenType.Null)
                    context = LovePlusCapsulePrivateRelationship.FromKnownEmptySlot(girl, selected);
                else
                {
                    original = SourceLover((JObject)row["before"]);
                    originalState = SourceState((JObject)row["before"]);
                    sourceBefore = JsonConvert.SerializeObject(original.CaptureSnapshot()); flagsBefore = JsonConvert.SerializeObject(originalState.CaptureSnapshot());
                    context = LovePlusCapsulePrivateRelationship.FromAssociatedOwners(girl, originalState, original, selected);
                }
                var expected = (JObject)row["after"]; var lover = context.Lover; var captured = lover.CaptureSnapshot();
                Need(lover.NativeMode == (int)expected["mode"] && lover.GirlId == girl && lover.IsActive, "actual selected mode2");
                var want = expected["lover"];
                Need(lover.Feeling == (int)want["feeling"] && lover.PreviousFeeling == (int)want["previous_feeling"], "effective Feeling current/previous");
                Need(lover.Friendship == (int)want["friendship"] && lover.PreviousFriendship == (int)want["previous_friendship"] &&
                    LovePlusLoverFeelingTick.FriendshipLevel((uint)lover.Friendship.Value) == (int)want["friendship_level"], "native XP level positioning");
                Need(lover.RecordByte50 == (byte)want["name_kind"] && lover.SharedByte40 == (byte)want["byte40"], "selected name and shared byte40");
                Personality(captured.shared.native_personality, want);
                for (uint axis = 0; axis < 3; axis++)
                {
                    var ordinary = context.OrdinaryRecord(axis); var expectedFriend = expected["friends"][(int)axis];
                    Need(ordinary.Feeling == (int)expectedFriend["feeling"] && ordinary.CharacterType == (int)expectedFriend["type"], "underlying ordinary bank differs from effective Lover");
                    Need(context.State.TryReadNativeValue(Names + axis, out var name) && name == (uint)expectedFriend["name_kind"], "underlying selected name stays constructor0");
                    var effectiveName = (byte)row["captured_effective_names"][(int)axis];
                    Need(LovePlusLoverHerNameSession.ReadName(context.State, lover, (int)axis) == effectiveName, "all three effective names restored");
                    Need(context.Reads.RawFeeling(axis) == (axis == girl ? 0u : 81u) && context.Reads.CharacterType(axis) ==
                        (uint)(axis == girl ? lover.CharacterType.Value : ordinary.CharacterType), "actual effective read adapter");
                }
                var expectedAppearance = NativeAppearance(Hex((string)want["appearance_hex"]));
                CompareAppearance(lover.Appearance, expectedAppearance);
                CompareFashion(lover.FashionRelationship, (JObject)want["fashion"], (string)want["flags84_hex"]);
                CompareDaily(lover.DailyRelationship, (JObject)want["daily"], (int)want["last_level440"]);
                var counter = want["base_counter_owner"];
                Need(captured.counters.SequenceEqual(Hex((string)counter["values_12_hex"])) && captured.elapsed_counter == (int)counter["current_c"], "87byte counter and independently stored current are retained");
                Need(lover.Inventory == null && lover.Wallet == null && lover.Appointments == null && lover.CurrentSleep == null, "unrelated owners are not fabricated");
                Need(lover.RelationshipStartedDate == null && lover.LastUpdateDate == null, "opaque words do not become fictitious dates");
                Need(selected.ToNativeDescriptor().SequenceEqual(selectedBefore), "frozen input owned by caller");
                if (original != null)
                {
                    Need(JsonConvert.SerializeObject(original.CaptureSnapshot()) == sourceBefore && JsonConvert.SerializeObject(originalState.CaptureSnapshot()) == flagsBefore, "associated source roots remain untouched");
                    Need(context.State.ReadNativeValue(0x4c510181) == 777 && context.State.ReadBitFlag(0x04000011) == 1 && context.State.ReadU8Flag(0x02000019) == 3 &&
                        context.State.ReadNativeValue(0xcafe1049) == 0, "private Player codes and supplied flags preserved");
                    context.Lover.Appearance.clothing_history_84[0] = 123;
                    context.State.WriteNativeValue(0x4c510181, 888);
                    Need(JsonConvert.SerializeObject(original.CaptureSnapshot()) == sourceBefore && JsonConvert.SerializeObject(originalState.CaptureSnapshot()) == flagsBefore, "later private writes cannot alias source owners");
                }
                else
                {
                    Need(LovePlusLoverPlayerNameSession.TryReadPronunciation(context.State, 0, out var code) && code == 0 && context.State.ReadU8Flag(0x02000019) == 0, "known empty slot uses actual constructor codes, not mode1 b77");
                }
            }
            FriendshipRules(root);
            UnknownInputs((JObject)native["rows"].First(row => row["associatedgirl"].Type != JTokenType.Null));
            Debug.Log("LOVEPLUS_CAPSULE_PRIVATE_RELATIONSHIP_OK: " + checks + " original section / private relationship / unknown / isolation checks");
        }

        private static LovePlusLoverModeState SourceLover(JObject before)
        {
            var row = before["lover"]; var axes = row["axes"];
            var personality = new LovePlusNativePersonalityState
            {
                first = (short)axes["01c"], previous_first = (short)axes["01e"], first_lower = (short)axes["020"], first_upper = (short)axes["022"],
                second = (short)axes["028"], previous_second = (short)axes["02a"], second_lower = (short)axes["02c"], second_upper = (short)axes["02e"],
                kind = (int)row["type"], pending = (int)row["pending_type"], change = (byte)row["change"], girl = (int)row["girl"]
            };
            return LovePlusLoverModeState.FromSnapshot(new LovePlusLoverModeSnapshot
            {
                availability = 1, native_mode = (int)before["mode"], girl_id = (int)row["girl"],
                //Explicit portable source-fixture metadata, not native444/448.
                relationship_started_date = "2027-04-09", last_update_date = "2027-04-09",
                shared = new LovePlusLoverTransitionSource { character_type = personality.kind, pending_type = personality.pending,
                    axis_1c = personality.first, axis_28 = personality.second, change_byte = personality.change,
                    byte_40 = (byte)row["byte40"], byte_50 = (byte)row["name_kind"], native_personality = personality },
                feeling = (int)row["feeling"], feeling_previous = (int)row["previous_feeling"],
                friendship = (int)row["friendship"], friendship_previous = (int)row["previous_friendship"],
                counters = Hex((string)row["base_counter_owner"]["values_12_hex"]), elapsed_counter = (int)row["base_counter_owner"]["current_c"],
                appearance = NativeAppearance(Hex((string)row["appearance_hex"])),
                fashion_relationship = Fashion((JObject)row["fashion"], (string)row["flags84_hex"]),
                daily_relationship = Daily((JObject)row["daily"], (int)row["last_level440"])
            });
        }

        private static ScenarioGameState SourceState(JObject before)
        {
            var state = new ScenarioGameState();
            LovePlusLoverPlayerNameSession.InitializeNativeConstructor(state);
            LovePlusLoverHerNameSession.InitializeNewPlayer(state);
            for (uint girl = 0; girl < 3; girl++) state.WriteNativeValue(Names + girl, (uint)before["friends"][(int)girl]["name_kind"]);
            state.WriteNativeValue(0x4c510181, 777); state.WriteBitFlag(0x04000011, 1); state.WriteU8Flag(0x02000019, 3);
            state.WriteNativeValue(0xcafe1049, 0);
            return state;
        }

        //Decode the actual native fixture into the existing annotated portable
        //fields. Padding/header bytes are intentionally not semantic data.
        private static LovePlusLoverAppearanceState NativeAppearance(byte[] bytes)
        {
            var result = LovePlusLoverAppearanceState.CreateNew();
            foreach (var field in typeof(LovePlusLoverAppearanceState).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var match = Regex.Match(field.Name, "_([0-9a-f]{2,3})$");
                if (!match.Success) throw new InvalidOperationException("Unmapped Appearance fixture field: " + field.Name);
                var offset = Convert.ToInt32(match.Groups[1].Value, 16);
                var type = Nullable.GetUnderlyingType(field.FieldType) ?? field.FieldType;
                object value;
                if (type == typeof(LovePlusCoordinateAppearance)) value = Descriptor(bytes, offset);
                else if (type == typeof(short[])) value = Enumerable.Range(0, 10).Select(i => BitConverter.ToInt16(bytes, offset + i * 2)).ToArray();
                else if (type == typeof(sbyte[])) value = bytes.Skip(offset).Take(72).Select(b => unchecked((sbyte)b)).ToArray();
                else if (type == typeof(uint[]))
                {
                    var count = field.Name.StartsWith("clothing_history_") ? 40 : field.Name == "clothing_owned_1f4" ? 6 : field.Name == "clothing_seen_298" ? 4 : field.Name == "clothing_unlock_2bc" ? 2 : 8;
                    value = Enumerable.Range(0, count).Select(i => BitConverter.ToUInt32(bytes, offset + i * 4) & (count == 40 ? 0xffffffu : uint.MaxValue)).ToArray();
                }
                else if (type == typeof(short)) value = BitConverter.ToInt16(bytes, offset);
                else if (type == typeof(uint)) value = BitConverter.ToUInt32(bytes, offset);
                else if (type == typeof(byte)) value = bytes[offset];
                else if (type == typeof(sbyte)) value = unchecked((sbyte)bytes[offset]);
                else throw new InvalidOperationException("Unhandled native field type " + type);
                field.SetValue(result, value);
            }
            return result;
        }
        private static LovePlusCoordinateAppearance Descriptor(byte[] bytes, int offset)
        {
            var value = new LovePlusCoordinateAppearance();
            for (var slot = 0; slot < 4; slot++) { value.Cloth[slot] = BitConverter.ToInt16(bytes, offset + 0xc + slot * 4); value.Variants[slot] = bytes[offset + 0xe + slot * 4]; }
            for (var slot = 0; slot < 3; slot++) value.GeneratedItems[slot] = BitConverter.ToInt16(bytes, offset + 0x1c + slot * 2);
            for (var slot = 0; slot < 7; slot++) value.Items[slot] = BitConverter.ToInt16(bytes, offset + 0x22 + slot * 2);
            value.Hair = BitConverter.ToInt16(bytes, offset + 0x30); value.HairVariant = BitConverter.ToUInt16(bytes, offset + 0x32);
            value.Color = bytes.Skip(offset + 0x34).Take(3).Select(b => (uint)b).ToArray();
            value.SuntanMode = bytes[offset + 0x37]; value.SuntanStrength = bytes[offset + 0x38]; value.ColorKind = bytes[offset + 0x39];
            return value;
        }
        private static LovePlusLoverFashionRelationship Fashion(JObject row, string flags) => new LovePlusLoverFashionRelationship
        {
            value_70 = (short)row["070"], previous_72 = (short)row["072"], lower_74 = (short)row["074"], upper_76 = (short)row["076"],
            growth_value_7c = (short)row["07c"], growth_previous_7e = (short)row["07e"], growth_lower_80 = (short)row["080"], growth_upper_82 = (short)row["082"],
            flags_84 = Hex(flags).Select(b => unchecked((sbyte)b)).ToArray()
        };
        private static LovePlusLoverRelationshipDaily Daily(JObject row, int level) => new LovePlusLoverRelationshipDaily
        {
            steady_42c = (short)row["42c"], steady_previous_42e = (short)row["42e"], steady_lower_430 = (short)row["430"], steady_upper_432 = (short)row["432"],
            high_438 = (short)row["438"], high_previous_43a = (short)row["43a"], high_lower_43c = (short)row["43c"], high_upper_43e = (short)row["43e"], last_level_440 = level
        };
        private static void CompareAppearance(LovePlusLoverAppearanceState actual, LovePlusLoverAppearanceState expected)
        {
            foreach (var field in typeof(LovePlusLoverAppearanceState).GetFields(BindingFlags.Public | BindingFlags.Instance))
                Need(JToken.DeepEquals(JToken.FromObject(field.GetValue(actual) ?? JValue.CreateNull()), JToken.FromObject(field.GetValue(expected) ?? JValue.CreateNull())), "original Appearance field " + field.Name);
        }
        private static void CompareFashion(LovePlusLoverFashionRelationship actual, JObject row, string flags) =>
            Need(JsonConvert.SerializeObject(actual) == JsonConvert.SerializeObject(Fashion(row, flags)), "exact Fashion current/previous/bounds/flags");
        private static void CompareDaily(LovePlusLoverRelationshipDaily actual, JObject row, int level) =>
            Need(JsonConvert.SerializeObject(actual) == JsonConvert.SerializeObject(Daily(row, level)), "exact daily current/previous/bounds/last level");
        private static void Personality(LovePlusNativePersonalityState actual, JToken wanted)
        {
            var axes = wanted["axes"];
            Need(actual.kind == (int)wanted["type"] && actual.pending == (int)wanted["pending_type"] && actual.change == (byte)wanted["change"] && actual.girl == (int)wanted["girl"], "native personality identity");
            Need(actual.first == (short)axes["01c"] && actual.previous_first == (short)axes["01e"] && actual.first_lower == (short)axes["020"] && actual.first_upper == (short)axes["022"] &&
                actual.second == (short)axes["028"] && actual.previous_second == (short)axes["02a"] && actual.second_lower == (short)axes["02c"] && actual.second_upper == (short)axes["02e"], "native axes and previous values");
        }
        private static void FriendshipRules(string root)
        {
            var rows = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_friendship_level_native.json")))["rows"];
            foreach (var row in rows) Need(LovePlusLoverFriendshipLevelRules.ValueForLevel((uint)row["level"], (int)row["lower"], (int)row["upper"]) == (int)row["result"], "504 original inverse XP and signed bounds");
        }
        private static void UnknownInputs(JObject row)
        {
            var source = SourceLover((JObject)row["before"]); var state = SourceState((JObject)row["before"]); var look = LovePlusCapsuleHistory.CreateNativeDefaultAppearance(0);
            var snapshot = source.CaptureSnapshot(); snapshot.shared.byte_50 = null;
            Expect<NotSupportedException>(() => LovePlusCapsulePrivateRelationship.FromAssociatedOwners(0, state, LovePlusLoverModeState.FromSnapshot(snapshot), look));
            snapshot = source.CaptureSnapshot(); snapshot.friendship = null;
            Expect<NotSupportedException>(() => LovePlusCapsulePrivateRelationship.FromAssociatedOwners(0, state, LovePlusLoverModeState.FromSnapshot(snapshot), look));
            snapshot = source.CaptureSnapshot(); snapshot.appearance = null;
            Expect<NotSupportedException>(() => LovePlusCapsulePrivateRelationship.FromAssociatedOwners(0, state, LovePlusLoverModeState.FromSnapshot(snapshot), look));
            snapshot = source.CaptureSnapshot(); snapshot.fashion_relationship.growth_upper_82 = null;
            Expect<NotSupportedException>(() => LovePlusCapsulePrivateRelationship.FromAssociatedOwners(0, state, LovePlusLoverModeState.FromSnapshot(snapshot), look));
            var missingNames = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            var s = missingNames.CaptureSnapshot(); s.native_values = s.native_values.Where(v => v.id != Names + (uint)((source.GirlId + 1) % 3)).ToArray();
            Expect<InvalidOperationException>(() => LovePlusCapsulePrivateRelationship.FromAssociatedOwners(0, ScenarioGameState.FromSnapshot(s), source, look));
            var unknownAppearance = source.CaptureSnapshot(); unknownAppearance.appearance.hair_preferences_215 = null;
            unknownAppearance.appearance.clothing_owned_1f4 = null;
            var partial = LovePlusCapsulePrivateRelationship.FromAssociatedOwners(0, state, LovePlusLoverModeState.FromSnapshot(unknownAppearance), look);
            Need(partial.Lover.Appearance.hair_preferences_215 == null && partial.Lover.Appearance.clothing_owned_1f4 == null, "unrelated partial Appearance fields remain unknown");
            var beforeFriend = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var friend = new LovePlusLoverModeState();
            var fromFriend = LovePlusCapsulePrivateRelationship.FromAssociatedOwners(0, state, friend, look);
            Need(!fromFriend.IsKnownEmptySlot && !ReferenceEquals(fromFriend.State, state) &&
                fromFriend.Lover.GirlId == 0 && fromFriend.Lover.Friendship == 0,
                "a saved Friend player starts the private replay without a previous partner");
            for (var girl = 0; girl < 3; girl++)
                Need(LovePlusLoverHerNameSession.ReadName(fromFriend.State, fromFriend.Lover, girl) ==
                    LovePlusLoverHerNameSession.ReadName(state, friend, girl), "associated Friend calling name");
            Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == beforeFriend, "private replay preserved the associated Friend state");
            var legacy = LovePlusLoverModeState.FromSnapshot(null, 0);
            Expect<NotSupportedException>(() => LovePlusCapsulePrivateRelationship.FromAssociatedOwners(0, state, legacy, look));
            Expect<ArgumentOutOfRangeException>(() => LovePlusCapsulePrivateRelationship.FromKnownEmptySlot(3, look));
        }
        private static byte[] Hex(string value) => Enumerable.Range(0, value.Length / 2).Select(i => Convert.ToByte(value.Substring(i * 2, 2), 16)).ToArray();
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException("Capsule private Relationship: " + message); }
        private static void Expect<T>(Action action) where T : Exception { checks++; try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
    }
}
