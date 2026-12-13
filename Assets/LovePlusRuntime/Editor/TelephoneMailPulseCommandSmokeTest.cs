using System;
using System.Reflection;
using LovePlus.Scenario;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Phone parameter work accepts an independently published,
    /// ordered MailHost journal without replacing the working Relationship.</summary>
    public static class TelephoneMailPulseCommandSmokeTest
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly Type WriteKind = typeof(ScenarioGameState).GetNestedType("MailParameterKind", BindingFlags.NonPublic);

        public static void RunFromCommandLine() => UnityEngine.Debug.Log(RunChecks());

        public static string RunChecks()
        {
            var checks = 0;
            for (var girl = 0; girl < 3; girl++)
            foreach (var commit in new[] { false, true })
            {
                var source = NewSource(girl, 255);
                var state = new ScenarioGameState();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands);
                var phone = LovePlusLoverTelephoneManagerSession.For(state).BeginOutgoing(state, 2,
                    new DateTime(2026, 11, 18), 0x1403bb000a030000);
                LovePlusTelephoneQueryCommands.ConfigureTransaction(commands, runtime, phone, source.LoverMode,
                    () => 3, () => uint.MaxValue, () => true);
                var work = new LovePlusRelationshipParameterTransaction(source);
                var owner = work.Lover;
                LovePlusRelationshipParameterCommands.Configure(commands, runtime, work.CreateInputs(state, 0, 0));
                Need(Execute(runtime, Call(89, unchecked((uint)-84), (uint)girl)) == 2 &&
                    work.Lover.Feeling == 171 && Execute(runtime, Call(110)) == 2 && source.LoverMode.Feeling == 255,
                    "89 did not remain private before concurrent mail."); checks++;
                var pulse = Prepare(source, (girl, 1));
                work.ValidateMailPulse(pulse.Prepared);
                Publish(source, pulse.After);
                Need(source.LoverMode.Feeling == 255, "The live receipt did not exercise the saturated +1 boundary."); checks++;
                work.AcceptMailPulse(pulse.Prepared);
                Need(ReferenceEquals(owner, work.Lover) && work.Lover.Feeling == 172 &&
                    Execute(runtime, Call(110)) == 3 && work.Lover.PreviousFeeling == 171,
                    "Mail net-difference or clone replacement lost89 or the actual +1 setter."); checks++;
                Need(Reject(() => work.AcceptMailPulse(pulse.Prepared)), "The same pulse was accepted twice."); checks++;
                if (commit)
                {
                    work.ValidateCommit(); work.Commit();
                    Need(source.LoverMode.Feeling == 172 && source.LoverMode.PreviousFeeling == 171,
                        "Final publication lost the interleaved89/mail value."); checks++;
                }
                else
                {
                    LovePlusTelephoneQueryCommands.Retire(runtime);
                    Need(source.LoverMode.Feeling == 255 && Reject(() => Execute(runtime, Call(110))),
                        "Abandoning the phone published89 or retired the shared mail receipt."); checks++;
                }
            }
            //Multiple delivery setters preserve order, including a clamp.
            {
                var source = NewSource(0, 255);
                var work = new LovePlusRelationshipParameterTransaction(source);
                work.Lover.ApplyDateFeelingDelta(-5);
                var pulse = Prepare(source, (0, 10), (0, -1), (1, 1));
                work.ValidateMailPulse(pulse.Prepared); Publish(source, pulse.After); work.AcceptMailPulse(pulse.Prepared);
                Need(work.Lover.Feeling == 254 && work.Lover.PreviousFeeling == 255 &&
                    work.Friends(1).Feeling == source.Relationship(1).Feeling,
                    "Mail setter order, Friend recipient, or saturation was replaced by a net delta."); checks++;
                work.ValidateCommit(); work.Commit();
            }
            //Both live setters can saturate without changing current or previous.
            {
                var source = NewSource(0, 255);
                source.LoverMode.ApplyDateFeelingDelta(0); //Same previous/current before and after +1 at255.
                Invoke(source.FriendMode.MailCallbacks, "Restore", 0, 0, (int?)0, (int?)0);
                var work = new LovePlusRelationshipParameterTransaction(source);
                work.Lover.ApplyDateFeelingDelta(-84); work.PlayerAxes.Add10(5);
                var pulse = Prepare(source, (0, 1));
                work.ValidateMailPulse(pulse.Prepared); Publish(source, pulse.After); work.AcceptMailPulse(pulse.Prepared);
                Need(source.LoverMode.Feeling == 255 && source.FriendMode.MailCallbacks.Value10 == 0 &&
                    work.Lover.Feeling == 172 && work.PlayerAxes.Value10 == 4 &&
                    Reject(() => work.ValidateMailPulse(pulse.Prepared)) &&
                    work.Lover.Feeling == 172 && work.PlayerAxes.Value10 == 4,
                    "A saturated same-value pulse was reapplied to private parameter work."); checks++;
            }
            //The early U8-only pulse never invokes the progression publisher.
            {
                var source = NewSource(0, 171);
                var work = new LovePlusRelationshipParameterTransaction(source);
                var prepared = new ScenarioGameState();
                Invoke(prepared, "BeginMailPulse", Capture(source));
                Invoke(prepared, "SealMailPulse", Capture(source), false);
                work.ValidateMailPulse(prepared); work.AcceptMailPulse(prepared); work.ValidateCommit(); work.Commit();
                Need(source.LoverMode.Feeling == 171, "An early U8 pulse fabricated a parameter setter."); checks++;
            }
            //Mail can return a private write to its original value in all three owners.
            {
                var source = NewSource(0, 100);
                Invoke(source.FriendMode.MailCallbacks, "Restore", 127, 127, (int?)127, (int?)127);
                source.Relationship(1).AddFeeling(100 - source.Relationship(1).Feeling);
                var work = new LovePlusRelationshipParameterTransaction(source);
                work.Lover.ApplyDateFeelingDelta(-1); work.Friends(1).AddFeeling(-1); work.PlayerAxes.Add10(2);
                var pulse = Prepare(source, (0, 1), (1, 1));
                work.ValidateMailPulse(pulse.Prepared); Publish(source, pulse.After); work.AcceptMailPulse(pulse.Prepared);
                work.ValidateCommit(); work.Commit();
                Need(source.LoverMode.Feeling == 100 && source.Relationship(1).Feeling == 100 &&
                    source.FriendMode.MailCallbacks.Value10 == 127,
                    "A write returning to the initial Lover/Friend/callback value was lost after mail: " + source.LoverMode.Feeling + "/" + source.Relationship(1).Feeling + "/" + source.FriendMode.MailCallbacks.Value10); checks++;
            }
            {
                var source = NewSource(0, 100);
                var startupLover = LovePlusLoverModeState.FromSnapshot(source.LoverMode.CaptureSnapshot());
                startupLover.ApplyDateFeelingDelta(8);
                var work = new LovePlusRelationshipParameterTransaction(source, startupLover);
                work.Lover.ApplyDateFeelingDelta(-1);
                var pulse = Prepare(source, (0, 1));
                work.ValidateMailPulse(pulse.Prepared); Publish(source, pulse.After); work.AcceptMailPulse(pulse.Prepared);
                work.ValidateCommit();
                source.LoverMode.ApplyDateFeelingDelta(8); //The enclosing invitation's normal startup journal.
                work.Commit();
                Need(source.LoverMode.Feeling == 108, "Mail rebasing erased the separate invitation startup baseline."); checks++;
            }
            {
                var source = NewSource(0, 100);
                source.Relationship(1).AddFeeling(100 - source.Relationship(1).Feeling);
                source.Relationship(1).AddFeeling(27); //Unrelated RAM previous100/current127.
                var work = new LovePlusRelationshipParameterTransaction(source);
                foreach (var recipient in new[] { 0, 2 })
                {
                    var pulse = Prepare(source, (recipient, 1));
                    work.ValidateMailPulse(pulse.Prepared); Publish(source, pulse.After); work.AcceptMailPulse(pulse.Prepared);
                }
                work.ValidateCommit(); work.Commit();
                Need(source.Relationship(1).Feeling == 127 && source.Relationship(1).PreviousFeeling == 127,
                    "A second pulse lost an untouched Friend RAM baseline and published stale previous: " + source.Relationship(1).Feeling + "/" + source.Relationship(1).PreviousFeeling + "/workPrevious=" + work.Friends(1).PreviousFeeling); checks++;
            }
            //A real pulse cannot authorize an unrelated live parameter edit.
            {
                var source = NewSource(0, 171);
                var work = new LovePlusRelationshipParameterTransaction(source);
                var pulse = Prepare(source, (0, 1));
                work.ValidateMailPulse(pulse.Prepared); Publish(source, pulse.After);
                source.LoverMode.ApplyDateFeelingDelta(5);
                Need(Reject(() => work.AcceptMailPulse(pulse.Prepared)) && work.Lover.Feeling == 171,
                    "The mail acceptance gate rebased an unrelated live mutation."); checks++;
            }
            return "LOVEPLUS_TELEPHONE_MAIL_PULSE_COMMANDS_OK checks=" + checks +
                " ordered-setters/saturation/89/current110/commit/abandon/Friend/early/strict-source";
        }

        private static LovePlusProgressionState NewSource(int girl, int feeling)
        {
            var source = new LovePlusProgressionState();
            source.Relationship((uint)girl).SetCharacterType(0);
            source.LoverMode.CompleteConfession(girl, source.Relationship((uint)girl), source.Calendar.OriginalDate);
            source.LoverMode.ApplyClockFeeling(feeling);
            return source;
        }
        private static (ScenarioGameState Prepared, LovePlusProgressionState After) Prepare(
            LovePlusProgressionState source, params (int Girl, int Delta)[] setters)
        {
            var before = Capture(source);
            var after = (LovePlusProgressionState)typeof(LovePlusProgressionState).GetMethod("FromSnapshot",
                BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { before });
            var prepared = new ScenarioGameState(); Invoke(prepared, "BeginMailPulse", before);
            foreach (var setter in setters)
            {
                var lover = setter.Girl == after.LoverMode.GirlId;
                if (lover) after.LoverMode.ApplyDateFeelingDelta(setter.Delta);
                else after.Relationship((uint)setter.Girl).AddFeeling(setter.Delta);
                Invoke(prepared, "RecordMailParameterWrite", Enum.Parse(WriteKind, lover ? "LoverFeeling" : "FriendFeeling"), (uint)setter.Girl, setter.Delta);
                after.FriendMode.MailCallbacks.Add10(-1);
                Invoke(prepared, "RecordMailParameterWrite", Enum.Parse(WriteKind, "Callback10"), (uint)setter.Girl, -1);
            }
            Invoke(prepared, "SealMailPulse", Capture(after), true);
            return (prepared, after);
        }
        private static void Publish(LovePlusProgressionState source, LovePlusProgressionState after)
        {
            Invoke(source.LoverMode, "ApplyMailPulse", after.LoverMode);
            var axes = after.FriendMode.MailCallbacks;
            Invoke(source.FriendMode.MailCallbacks, "Restore", axes.Value10, axes.Value1C, axes.Previous10, axes.Previous1C);
            for (uint girl = 0; girl < 3; girl++)
                source.Relationship(girl).AddFeeling(after.Relationship(girl).Feeling - source.Relationship(girl).Feeling);
        }
        private static LovePlusProgressionSnapshot Capture(LovePlusProgressionState source) =>
            (LovePlusProgressionSnapshot)Invoke(source, "CaptureMailPulseSnapshot");
        private static object Invoke(object owner, string name, params object[] args) =>
            owner.GetType().GetMethod(name, Hidden).Invoke(owner, args);
        private static bool Reject(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return true; }
            return false;
        }
        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
