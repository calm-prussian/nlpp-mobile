using System;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;

public static class FriendSchedulePreviewMarkerHarness
{
    private const string Question = "Scd_TimeLine_FaceIcon_Q";
    private static readonly uint[] Flags = { 0x94000002u, 0x8b000002u, 0x81000002u };
    private static readonly ulong[] Tokens = { 0x1400010000040000ul, 0x0b00010000040000ul, 0x0100010000040000ul };
    private static readonly string[] Faces = { "Scd_TimeLine_FaceIcon_M", "Scd_TimeLine_FaceIcon_R", "Scd_TimeLine_FaceIcon_N" };

    public static void Main(string[] args)
    {
        if (args.Length > 1)
        {
            var bytes = File.ReadAllBytes(args[1]);
            var saved = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(System.Text.Encoding.UTF8.GetString(bytes)));
            var candidate = saved.StoryMode.CurrentDaySchedule.Slots[2].Candidates.Single(c => c.Action.Category == 0x0d);
            Require(candidate.EventState.Token == 0x10000000d3000000ul && candidate.EventState.HeroineIndex == 1 &&
                Face(candidate.EventState) == Question, "captured third-day introduction must keep its real heroine/token with Q preview");
            Require(bytes.SequenceEqual(File.ReadAllBytes(args[1])), "captured save changed");
            Console.WriteLine("LOVEPLUS_FRIEND_SCHEDULE_MARKER_CAPTURE_OK");
            return;
        }

        var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(args[0]));
        var resolver = new LovePlusFriendScheduleEventResolver(database);
        for (var girl = 0; girl < 3; girl++)
        {
            var progression = new LovePlusProgressionState();
            var state = new ScenarioGameState();
            for (var other = 0; other < 3; other++) if (other != girl) state.WriteBitFlag(Flags[other], 1);
            var before = state.CaptureSnapshot().random_state_words;
            var ev = resolver.ResolveBeforeActionEvent(progression, state, new LovePlusPlayerAbilityState(state),
                1, 2, new LovePlusScheduleAction((byte)(12 + girl)));
            Require(ev != null && ev.HeroineIndex == girl && ev.SchedulePreviewMarker == 3 && Face(ev) == Question,
                "real appearance query must produce Q independently of actual heroine " + girl);
            Require(before.SequenceEqual(state.CaptureSnapshot().random_state_words), "preview mapping must not draw RNG");
            var copy = ev.Copy().WithNativeClock(0);
            Require(copy.SchedulePreviewMarker == 3 && copy.HeroineIndex == girl && copy.Token == ev.Token,
                "copy/clock binding must retain separate display and script identities");

            var story = new LovePlusStoryModeState();
            story.BeginOpening(); story.CompleteOpening();
            story.SetSchedule(new LovePlusDaySchedule(0, 1, 1, Enumerable.Range(0, 4).Select(slot =>
                new LovePlusScheduleSlot(slot, new[] { new LovePlusScheduleCandidate(LovePlusScheduleCandidateSource.Normal,
                    new LovePlusScheduleAction(12), ev) }))));
            var json = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 1, storyMode: story));
            Require(Face(ReadFirst(json)) == Question, "new save must roundtrip the native marker");
            var legacy = JObject.Parse(json);
            foreach (var property in legacy.Descendants().OfType<JProperty>().Where(p => p.Name == "schedule_preview_marker").ToArray())
                property.Remove();
            var loaded = ReadFirst(legacy.ToString());
            Require(loaded.Token == ev.Token && loaded.HeroineIndex == girl && Face(loaded) == Question,
                "old save must recover the selecting owner's fixed Q without changing its event");
            var explicitNone = JObject.Parse(json);
            explicitNone["story_mode"]["current_day_schedule"]["slots"][0]["candidates"][0]
                ["event_state"]["schedule_preview_marker"] = -1;
            Require(Face(ReadFirst(explicitNone.ToString())) == null,
                "an explicitly saved no-marker value must not fall back to Q or a token-bank face");

            var ordinary = new LovePlusEventState(3, 0, Tokens[girl], heroineIndex: (girl + 1) % 3);
            Require(Face(ordinary) == Faces[girl], "ordinary marker must use original token bank, not query heroine");
            var crossOver = new LovePlusEventState(3, 0, Tokens[girl], heroineIndex: girl,
                stableEventId: "fixture:already-known-cross-over", schedulePreviewMarker: 3);
            Require(Face(crossOver) == Question, "the original cross-over owner's Q must survive a known heroine token");
        }
        Require(Face(new LovePlusEventState(3, 0, 0x10000b008c000000ul)) == null,
            "an unrecognized bank must remain native -1, not an invented Q");
        foreach (var category in new byte[] { 0x22, 0x23, 0x24, 0x25 })
        {
            var candidate = new LovePlusScheduleCandidate(LovePlusScheduleCandidateSource.PartQuest,
                new LovePlusScheduleAction(category), new LovePlusEventState(2, 0x20, Tokens[2], heroineIndex: 2,
                    schedulePreviewMarker: 3));
            Require(LovePlusStoryScheduleIconPlayer.EventFaceResourceFor(candidate) ==
                (category == 0x22 ? null : Faces[category - 0x23]), "part-quest category override");
        }
        var fifth = new ScenarioGameState(); fifth.WriteBitFlag(Flags[0], 1); fifth.WriteBitFlag(Flags[2], 1);
        var dayFive = new LovePlusScheduleCandidateBuilder(LovePlusStoryModeDemoContent.Create(), resolver)
            .Build(new LovePlusProgressionState(day: 4), fifth, 5, 1);
        var restaurant = dayFive.Slots[2].Candidates.Single(c => c.Action.Category == 0x0e);
        Require(restaurant.EventState.Token == 0x10000000d3000000ul && Face(restaurant.EventState) == Question,
            "day-five compensation candidate must retain its original Q");
        Console.WriteLine("LOVEPLUS_FRIEND_SCHEDULE_MARKER_RULES_OK");
    }

    private static LovePlusEventState ReadFirst(string json) => LovePlusSaveCodec.Restore(
        LovePlusSaveCodec.Deserialize(json)).StoryMode.CurrentDaySchedule.Slots[0].Candidates[0].EventState;
    private static string Face(LovePlusEventState ev) => LovePlusStoryScheduleIconPlayer.EventFaceResourceFor(
        new LovePlusScheduleCandidate(LovePlusScheduleCandidateSource.Normal, new LovePlusScheduleAction(0x0d), ev));
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
