using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class EventGalleryPlaybackContextSmokeTest
    {
        private static int checks;
        private static void Need(bool value, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }
        private static void Reject(Action action, string message)
        {
            var rejected = false;
            try { action(); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected, message);
        }

        public static void RunFromCommandLine()
        {
            checks = 0;
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/gallery_fashion_display_native.json")));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c" &&
                (bool)proof["assertions_pass"] && proof["rows"].Count() == 9, "Unverified Gallery private-owner proof.");
            var catalog = LovePlusEventGalleryCatalog.LoadResource();
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            foreach (var row in proof["catalog_contexts"])
            {
                var entry = catalog.RequireEntry((string)row["id"]);
                using (var context = new LovePlusEventGalleryPlaybackContext(entry, new DateTime(2026, 7, 15), null, text))
                {
                    Need(context.IsFriendMode == ((int)row["context98"] != 0) && context.CurrentGirl == (uint)row["current_girl"],
                        "Formal Gallery entry selected a different Relationship mode: " + entry.Id);
                    for (uint girl = 0; girl < 3; girl++)
                        Need(context.CharacterType(girl) == (uint)row["friend_types"][(int)girl],
                            "Formal Gallery personality table differs: " + entry.Id);
                    Need(context.IsFriendMode || context.Lover.Appearance.hair_210 == -1,
                        "Formal MiniDrama eagerly projected a Capsule descriptor.");
                }
            }
            foreach (var row in proof["rows"])
            {
                var girl = (int)row["girl"]; var index = (int)row["index"];
                var category = (int)row["directory_mode"] == 0 ? "memory" : "minidrama";
                var entry = catalog.RequireEntry($"{category}:{girl}:{index}");
                Need(entry.Token == ulong.Parse((string)row["token"], NumberStyles.HexNumber), "Fixture token differs from the formal Gallery catalog.");
                using (var context = new LovePlusEventGalleryPlaybackContext(entry,
                    row.Value<DateTime>("clock_input"), null, text))
                {
                    VerifyDefaults(context, row["defaults"], row);
                    VerifyBinding(context, row);
                }
            }
            VerifyFreshLifetime(catalog.RequireEntry("minidrama:0:1"), text);
            VerifySharedRandom(catalog.RequireEntry("minidrama:0:1"), text);
            Debug.Log("LOVEPLUS_EVENT_GALLERY_PRIVATE_CONTEXT_PASS checks=" + checks +
                " original9/defaults/Appearance/Player/Profile/clock/relationship/private-manager/VM/retired; full_scene=0 pixels=0 device=0");
        }

        private static void VerifyDefaults(LovePlusEventGalleryPlaybackContext context, JToken expected, JToken row)
        {
            var girl = context.Entry.Girl;
            Need(context.IsFriendMode == (bool)row["friend_context"] && context.Lover.NativeMode == (int)expected["mode"] &&
                context.CurrentGirl == (uint)row["current_girl"], "Gallery's private Relationship selection differs from43e050.");
            Need(context.Profile.FamilyName == LovePlusFriendMailTextCatalog.LoadFromResources().Resolve(0x718a, 2) &&
                context.Profile.BirthMonth == 1 && context.Profile.BirthDay == 1 &&
                context.ProfileGirl == (uint)expected["profile_girl"] &&
                NativeDate((string)expected["profile_birthday_raw"]) == new DateTime(2011, 1, 1) &&
                //The older fashion component fixture omits date static
                //initializers. Its raw0 is2000; actual fresh Profile is1900.
                context.ProfileDate == (context.IsFriendMode ? new DateTime(1900, 1, 1) :
                    NativeDate((string)expected["profile_date_raw"])), "Unassociated private Profile was borrowed or projected incorrectly.");
            Need(context.Process.Replay == (byte)row["process_replay"] && context.Process.ContextClockMode == 0 &&
                context.Process.LaunchResourceSelector == (byte)row["launch_selector"] &&
                context.Clock.Hour == 12 && context.Clock.Minute == 27 && context.Clock.Second == 36 && context.Clock.Millisecond == 789,
                "Gallery Process and captured noon clock differ: clock=" + context.Clock.ToString("O") +
                " replay=" + context.Process.Replay + " clockMode=" + context.Process.ContextClockMode +
                " launchSelector=" + context.Process.LaunchResourceSelector);
            var abilities = new LovePlusPlayerAbilityState(context.State);
            for (var axis = 0; axis < 4; axis++)
                Need(abilities.Get(axis) == (int)expected["player_axes"][axis][0], "Private Player+18 ability differs.");
            foreach (var friend in expected["friends"])
            {
                var selector = (uint)friend["girl"];
                var actual = context.OrdinaryRecord(selector);
                Need(actual.CharacterType == (int)friend["type"] && actual.Feeling == (int)friend["feeling"] &&
                    new[] { actual.NativePersonality.first, actual.NativePersonality.previous_first,
                        actual.NativePersonality.second, actual.NativePersonality.previous_second }
                        .Select(value => (int)value).SequenceEqual(friend["axes"].Values<int>()), "Gallery's private ordinary relationship differs.");
                Need(LovePlusLoverHerNameSession.ReadName(context.State, context.Lover, (int)selector) == (byte)friend["name_kind"],
                    "Gallery inherited a live heroine calling name.");
            }
            var lover = context.Lover;
            Need(lover.Inventory == null && lover.Wallet == null && lover.Appointments == null &&
                !lover.RelationshipStartedDate.HasValue && !lover.LastUpdateDate.HasValue, "Gallery manufactured gameplay inventory or relationship dates.");
            if (context.IsFriendMode)
            {
                Need(!lover.HasNativeRecord && !lover.IsActive && lover.GirlId == -1 && context.AcquireAppearance((uint)girl) == null,
                    "Memory or MiniDrama0 exposed an active Lover Appearance.");
                return;
            }
            var native = expected["lover"];
            Need(lover.IsActive && lover.GirlId == (int)native["girl"] && lover.CharacterType == (int)native["type"] &&
                lover.PendingCharacterType == (int)native["pending_type"] && lover.RecordByte50 == (byte)native["name_kind"] &&
                lover.Feeling == (int)native["feeling"] && lover.PreviousFeeling == (int)native["previous_feeling"] &&
                lover.Friendship == (int)native["friendship"] && lover.PreviousFriendship == (int)native["previous_friendship"] &&
                LovePlusLoverFeelingTick.FriendshipLevel((uint)lover.Friendship.Value) == (int)native["friendship_level"],
                "MiniDrama private Lover reset differs from268e74/43e050.");
            VerifyFields(lover.FashionRelationship, native["fashion"], "FashionRelationship");
            VerifyFields(lover.DailyRelationship, native["daily"], "DailyRelationship", "last_level_440");
            Need(lover.DailyRelationship.last_level_440 == (int)native["last_level440"] &&
                lover.FashionRelationship.flags_84.Select(value => unchecked((byte)value)).SequenceEqual(Hex((string)native["flags84_hex"])),
                "MiniDrama private relationship flags or last level differ.");
            VerifyAppearance(lover.Appearance, Hex((string)native["appearance_hex"]));
            var before = JsonConvert.SerializeObject(lover.Appearance);
            Need(context.AcquireAppearance((uint)((girl + 1) % 3)) == null &&
                JsonConvert.SerializeObject(lover.Appearance) == before, "Non-partner acquisition initialized another Appearance.");
        }

        private static void VerifyFields(object actual, JToken native, string label, string skip = null)
        {
            foreach (var field in actual.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (field.Name == skip || field.FieldType.IsArray) continue;
                var suffix = field.Name.Substring(field.Name.LastIndexOf('_') + 1);
                var key = int.Parse(suffix, NumberStyles.HexNumber).ToString("x3");
                Need(field.GetValue(actual) != null && Convert.ToInt32(field.GetValue(actual)) == (int)native[key],
                    label + " native field differs: " + suffix);
            }
        }

        //Compare every represented Appearance field with original bytes. Object
        //headers, native pointers and descriptor/history padding are not state.
        private static void VerifyAppearance(LovePlusLoverAppearanceState actual, byte[] raw)
        {
            Need(raw.Length == 0x334, "Wrong original Appearance extent.");
            foreach (var field in typeof(LovePlusLoverAppearanceState).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var offset = int.Parse(field.Name.Substring(field.Name.LastIndexOf('_') + 1), NumberStyles.HexNumber);
                var value = field.GetValue(actual);
                Need(value != null, "Fresh private Appearance field is unknown: " + field.Name);
                if (value is LovePlusCoordinateAppearance descriptor)
                {
                    var bytes = descriptor.ToNativeDescriptor();
                    for (var i = 12; i < 58; i++)
                        if (i >= 28 || (i - 12) % 4 != 3)
                            Need(bytes[i] == raw[offset + i], "Private descriptor semantic byte differs: " + field.Name + "/" + i);
                }
                else if (value is Array values)
                {
                    var type = values.GetType().GetElementType(); var width = type == typeof(uint) ? 4 : type == typeof(short) ? 2 : 1;
                    for (var i = 0; i < values.Length; i++)
                    {
                        var expected = ReadScalar(raw, offset + i * width, type);
                        var observed = Convert.ToInt64(values.GetValue(i));
                        if (field.Name.StartsWith("clothing_history_", StringComparison.Ordinal))
                        { expected &= 0xffffff; observed &= 0xffffff; }
                        Need(observed == expected, "Private Appearance array differs: " + field.Name + "/" + i);
                    }
                }
                else Need(Convert.ToInt64(value) == ReadScalar(raw, offset, Nullable.GetUnderlyingType(field.FieldType) ?? field.FieldType),
                    "Private Appearance scalar differs: " + field.Name);
            }
        }

        private static long ReadScalar(byte[] raw, int offset, Type type) => type == typeof(uint) ? (long)BitConverter.ToUInt32(raw, offset) :
            type == typeof(short) ? BitConverter.ToInt16(raw, offset) : type == typeof(sbyte) ? unchecked((sbyte)raw[offset]) : raw[offset];
        private static byte[] Hex(string value) => Enumerable.Range(0, value.Length / 2)
            .Select(i => byte.Parse(value.Substring(i * 2, 2), NumberStyles.HexNumber)).ToArray();
        private static DateTime NativeDate(string raw) => new DateTime(2000, 1, 1).AddMilliseconds(BitConverter.ToInt64(Hex(raw), 0));

        private static void VerifyBinding(LovePlusEventGalleryPlaybackContext context, JToken row)
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            LovePlusEventGalleryReplayContext.ConfigureCommands(commands, context.Entry);
            var wrong = new ScenarioRuntime(new ScenarioGameState(), commands);
            Reject(() => context.BindRuntime(wrong, commands), "Gallery bound a VM with another State.");
            var runtime = new ScenarioRuntime(context.State, commands) { RejectGenericPortableCommands = true };
            context.BindRuntime(runtime, commands);
            Need(ReferenceEquals(runtime.LoverScriptProcess, context.Process) && runtime.ScriptInputClock == context.Clock &&
                runtime.UniqueRandomSeed().BirthMonth == context.Profile.BirthMonth && runtime.UniqueRandomSeed().BirthDay == context.Profile.BirthDay, "Gallery did not bind its actual Process and Profile.");
            Reject(() => context.BindRuntime(runtime, commands), "Gallery bound a second VM.");
            var stateBefore = JsonConvert.SerializeObject(context.State.CaptureSnapshot());
            var loverBefore = JsonConvert.SerializeObject(context.Lover.CaptureSnapshot());
            Need(Execute(runtime, Call(3)) == 1 && Execute(runtime, Call(4)) == 1 &&
                Execute(runtime, Call(90)) == (uint)row["current_girl"], "Actual Gallery query binding differs.");
            for (uint axis = 0; axis < 4; axis++)
                Need(Execute(runtime, Call(671, axis)) == (uint)LovePlusLoverBiorhythm.Grade(
                    LovePlusLoverBiorhythm.Value(context.Profile.BirthMonth, context.Profile.BirthDay,
                        context.ProfileDate, context.Clock, (int)axis)),
                    "Gallery671 did not use its private Profile and captured Process clock.");
            foreach (uint girl in new uint[] { 0, 1, 2, 3, uint.MaxValue })
            {
                var expectedFeeling = girl >= 3 ? 0u : !context.IsFriendMode && girl == context.Entry.Girl ?
                    (uint)row["defaults"]["lover"]["feeling"] : (uint)row["defaults"]["friends"][(int)girl]["feeling"];
                Need(Execute(runtime, Call(88, girl)) == expectedFeeling && Execute(runtime, Call(91, girl)) == context.CharacterType(girl),
                    "Gallery relationship query read another owner.");
            }
            var selected = (uint)context.Entry.Girl;
            Need(Execute(runtime, Call(293, selected)) == (context.IsFriendMode ? 0u : 3u) &&
                Execute(runtime, Call(294, selected)) == 0 &&
                Execute(runtime, Call(299, selected)) == (context.IsFriendMode ?
                    (uint)LovePlusFriendModeNativeRules.NaturalCharacterType(selected) : 4u),
                "Gallery Friend queries did not bind the private Relationship/Bit.");
            Need(Execute(runtime, Call(295, 8, selected)) == 2 && Execute(runtime, Call(302, selected)) == 1,
                "Gallery replay writers did not retain argc.");
            Need(JsonConvert.SerializeObject(context.State.CaptureSnapshot()) == stateBefore &&
                JsonConvert.SerializeObject(context.Lover.CaptureSnapshot()) == loverBefore, "Read-only Gallery queries changed Appearance, flags or RNG.");
            Reject(() => Execute(wrong, Call(90)), "Gallery commands accepted a different VM.");
            context.Retire();
            Need(runtime.LoverScriptProcess == null && context.IsRetired, "Gallery did not retire its Process.");
            Reject(() => Execute(runtime, Call(90)), "Retired Gallery accepted an old command.");
            Reject(() => Execute(runtime, Call(671, 0)), "Retired Gallery accepted an old rhythm query.");
        }

        private static void VerifySharedRandom(LovePlusEventGalleryEntry entry, LovePlusFriendMailTextCatalog text)
        {
            var processRandom = new ScenarioRandomStream(1234);
            var live = new ScenarioGameState(); live.BindRandomStream(processRandom);
            var control = new ScenarioGameState(); control.BindRandomStream(new ScenarioRandomStream(1234));
            using (var context = new LovePlusEventGalleryPlaybackContext(entry, new DateTime(2026, 7, 15), null, text, processRandom))
            {
                Need(context.UsesSharedProcessRandom && live.CaptureRandomState().SequenceEqual(context.State.CaptureRandomState()),
                    "Gallery did not share the actual process RNG.");
                Need(context.State.NextRandom(1000) == control.NextRandom(1000) &&
                    live.CaptureRandomState().SequenceEqual(control.CaptureRandomState()), "Gallery draw did not advance the live process stream.");
                context.Retire();
                Need(live.NextRandom(1000) == control.NextRandom(1000), "Gallery retirement rolled back the shared RNG.");
            }
        }

        private static void VerifyFreshLifetime(LovePlusEventGalleryEntry entry, LovePlusFriendMailTextCatalog text)
        {
            using (var first = new LovePlusEventGalleryPlaybackContext(entry, new DateTime(2026, 7, 15), null, text))
            using (var second = new LovePlusEventGalleryPlaybackContext(entry, new DateTime(2026, 7, 15), null, text))
            {
                Need(!ReferenceEquals(first.State, second.State) && !ReferenceEquals(first.Profile, second.Profile) &&
                    !ReferenceEquals(first.Lover.Appearance, second.Lover.Appearance) &&
                    !ReferenceEquals(first.FashionManagerOwner, second.FashionManagerOwner), "Separate Gallery plays shared a private root or manager cache.");
                var original = JsonConvert.SerializeObject(second.Lover.Appearance);
                first.AcquireAppearance((uint)entry.Girl);
                Need(first.Lover.Appearance.hair_210 != -1 && second.Lover.Appearance.hair_210 == -1 &&
                    JsonConvert.SerializeObject(second.Lover.Appearance) == original, "Private Gallery laziness leaked to another play.");
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(first.State, commands);
                first.BindRuntime(runtime, commands);
                var replacement = new LovePlusLoverScriptProcessState(0);
                runtime.LoverScriptProcess = replacement;
                first.Retire();
                Need(ReferenceEquals(runtime.LoverScriptProcess, replacement), "Old Gallery retirement removed a later Process.");
                Reject(() => first.AcquireAppearance((uint)entry.Girl), "Retired Gallery exposed Appearance acquisition.");
            }
        }
    }
}
