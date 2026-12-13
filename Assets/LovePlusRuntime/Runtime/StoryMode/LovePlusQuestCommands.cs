using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>The original quest message callbacks, Player points and automatic ToDo rewards.</summary>
    public static class LovePlusQuestCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public byte Replay;
            // The manager and its record listener have separate lifetimes.
            public bool QuestManagerPresent = true;
            public ScenarioGameState QuestState, PlayerState, U8State, SpecialItemState;
            public Func<uint?> ProgressDay;
            public int ProgressDayOffset;
            public Func<DateTime?> Clock;
            public Func<DateTime, bool> SchoolHoliday;
            public bool? OrdinaryFriend, Retrospect;
            // 6ca800 reads the global retained relationship, independently of the Process.
            public int? GlobalGirl;
            public Action Validate;
            public Action<string> Report;

            internal Inputs Copy() => (Inputs)MemberwiseClone();
        }

        private sealed class Binding
        {
            public Inputs Inputs;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public bool Retired;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> Bindings = new();
        private static readonly uint[] Ids = { 576, 577, 578, 598, 599, 615, 749 };
        public static IReadOnlyList<int> RewardThresholds { get; } =
            Array.AsReadOnly(new[] { 25, 50, 100, 200, 400, 500 });
        // 3c4210 looks up 7c7254 after mapping the retained girl's aliases.
        private static readonly uint[] NoticeIds =
        {
            1, 2, 3, 4, 5, 13, 14, 15, 16, 17, 18, 19, 116, 117, 118, 119, 135, 136, 137, 138
        };
        private const uint NoticeFlagStart = 0x04000821;
        private const uint PendingRewardKey = 0xa5f2d000;
        private static readonly uint RewardMask = (1u << RewardThresholds.Count) - 1;
        public const uint FirstRewardItem = 68;

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var id in Ids) commands.Register(id, Execute, replace: true);
        }

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            Bindings.Remove(runtime);
            Bindings.Add(runtime, new Binding
            {
                Inputs = inputs.Copy(), State = runtime.GameState,
                Process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process,
                Stage = runtime.LoverDateStageContext
            });
        }

        public static void Retire(ScenarioRuntime runtime)
        {
            if (runtime != null && Bindings.TryGetValue(runtime, out var binding)) binding.Retired = true;
        }

        public static ScenarioCommandResult Execute(NativeCommandContext command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (!HasArguments(command)) return Arity(command);
            if (Bindings.TryGetValue(command.Runtime, out var binding))
            {
                if (binding.Retired || !ReferenceEquals(binding.State, command.GameState) ||
                    !ReferenceEquals(binding.Process, command.Runtime.LoverScriptProcess ?? command.Runtime.LoverDateStageContext?.Process) ||
                    !ReferenceEquals(binding.Stage, command.Runtime.LoverDateStageContext) ||
                    binding.Stage?.IsDisposed == true)
                    throw new InvalidOperationException("The quest Process has retired or been replaced.");
                return Execute(command, binding.Inputs);
            }

            // Legacy standalone VM callers supply their world through GameState.
            // The scheduled gameplay hosts bind independently observed owners.
            var state = command.GameState;
            var process = command.Runtime.LoverScriptProcess ?? command.Runtime.LoverDateStageContext?.Process;
            var retrospect = new LovePlusRetrospectProgress(state).TryRead(out var active, out _) && active != 0;
            return Execute(command, new Inputs
            {
                Replay = process?.Replay ?? 0, QuestState = state, PlayerState = state, U8State = state,
                SpecialItemState = new LovePlusLoverSpecialItemState(state).IsAvailable ? state : null,
                Clock = () => command.Runtime.QuestCompletionDate ?? command.Runtime.ScriptInputClock,
                OrdinaryFriend = true, Retrospect = retrospect, GlobalGirl = -1
            });
        }

        public static ScenarioCommandResult Execute(NativeCommandContext command, Inputs inputs)
        {
            if (command == null || inputs == null) throw new ArgumentNullException();
            if (!HasArguments(command)) return Arity(command);
            inputs.Validate?.Invoke();
            var id = command.Operation.function_id;
            var argument = command.RequireLastArgument();
            var quest = argument < LovePlusFriendQuestNativeTable.RecordCount ? (int)argument : 0;
            var records = inputs.QuestManagerPresent ? inputs.QuestState : null;
            if (id == 615)
            {
                var count = records == null ? 0 : LovePlusFriendQuestState.ReadActionCount(records, quest);
                return ScenarioCommandResult.Completed((uint)count);
            }
            if (!inputs.ProcessPresent || inputs.Replay != 0) return Arity(command);

            switch (id)
            {
                case 576:
                    Start(inputs, records, argument, quest);
                    break;
                case 577:
                    // The task listener and the subsequent automatic reward check are
                    // separate in 3fe3f8. Even an inactive record reaches the check.
                    if (inputs.PlayerState == null)
                        throw new NotSupportedException("Original 577 requires the actual Player points owner.");
                    if (records != null)
                        LovePlusFriendQuestState.CompleteFromScenario(records, quest, inputs.Clock?.Invoke(),
                            inputs.ProgressDay?.Invoke());
                    WriteNotice(inputs, argument, 4);
                    AcquireRewards(inputs);
                    break;
                case 578:
                    if (records != null) LovePlusFriendQuestState.FailFromScenario(records, quest);
                    WriteNotice(inputs, argument, 0);
                    break;
                case 598:
                    if (records != null)
                        LovePlusFriendQuestState.CancelFromScenario(records, quest, inputs.Clock?.Invoke(),
                            inputs.ProgressDay?.Invoke());
                    WriteNotice(inputs, argument, 0);
                    break;
                case 599:
                    if (records != null)
                    {
                        var delta = command.Arguments.Count >= 2
                            ? command.RequireArgument(command.Arguments.Count - 2) : 1u;
                        var key = LovePlusFriendQuestState.ActionCountKey((uint)quest);
                        records.WriteNativeValue(key, unchecked(records.ReadNativeValue(key) + delta) & 0xffffu);
                    }
                    break;
                case 749:
                    if (inputs.PlayerState != null)
                    {
                        var delta = unchecked((int)argument);
                        var usesSharedMode = delta > 0 && inputs.U8State != null;
                        new LovePlusPlayerEventCounterState(inputs.PlayerState).AddOriginal(
                            delta, !usesSharedMode || RequiredMode(inputs.OrdinaryFriend),
                            usesSharedMode && RequiredMode(inputs.Retrospect), inputs.U8State);
                    }
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(command));
            }
            return Arity(command);
        }

        private static bool HasArguments(NativeCommandContext command) =>
            command.Operation.function_id is 576 or 577 or 578 or 598
                ? command.Arguments.Count == 1 : command.Arguments.Count != 0;

        private static ScenarioCommandResult Arity(NativeCommandContext command) =>
            ScenarioCommandResult.Completed((uint)command.Arguments.Count);

        private static bool RequiredMode(bool? value) =>
            value ?? throw new NotSupportedException("The original global quest mode is unavailable.");

        // For 135..138,155..158,175..178 the 3c40a8 heroine filter must
        // run before 3c4210 aliases the corresponding notice byte.
        private static bool IsNoticeMember(uint id, int girl)
        {
            if (id is >= 1 and <= 5 or >= 13 and <= 19 or >= 116 and <= 119) return true;
            if (id is >= 135 and <= 138) return girl is -1 or 0;
            if (id is >= 155 and <= 158) return girl is -1 or 1;
            if (id is >= 175 and <= 178) return girl is -1 or 2;
            return false;
        }

        private static uint? NoticeFlag(uint id, int girl)
        {
            if (girl is < 0 or > 2 || !IsNoticeMember(id, girl)) return null;
            if (id >= 135) id -= (uint)(girl * 20);
            var index = Array.IndexOf(NoticeIds, id);
            return index < 0 ? null : NoticeFlagStart + (uint)index;
        }

        private static void WriteNotice(Inputs inputs, uint id, uint value)
        {
            if (!inputs.QuestManagerPresent || inputs.U8State == null || !inputs.GlobalGirl.HasValue) return;
            if (NoticeFlag(id, inputs.GlobalGirl.Value) is uint key)
                inputs.U8State.WriteU8Flag(key, value);
        }

        private static void Start(Inputs inputs, ScenarioGameState records, uint rawQuest, int quest)
        {
            var ordinaryFriend = RequiredMode(inputs.OrdinaryFriend);
            var globalGirl = inputs.GlobalGirl ?? throw new NotSupportedException("The global quest heroine is unavailable.");
            if (!ordinaryFriend && IsNoticeMember(rawQuest, globalGirl))
            {
                var key = NoticeFlag(rawQuest, globalGirl);
                var notice = key.HasValue && inputs.U8State != null ? inputs.U8State.ReadU8Flag(key.Value) : 0u;
                if (notice != 2)
                {
                    if (key.HasValue) inputs.U8State?.WriteU8Flag(key.Value, 0);
                    return;
                }
            }
            if (!inputs.QuestManagerPresent) return;

            if (records != null)
            {
                // The scheduler's captured day, if present, is already in the
                // legacy UI's day coordinates. StartFromScenario keeps it.
                int? day = null;
                DateTime? dueDate = null;
                var extension = 0;
                if (!LovePlusFriendQuestState.IsActive(records, quest))
                {
                    LovePlusFriendQuestNativeTable.ReadDeadlineEntry(quest, out var mode, out var delay);
                    if (inputs.ProgressDay?.Invoke() is uint progressDay)
                        day = Math.Max(0, checked((int)progressDay - inputs.ProgressDayOffset));
                    if (inputs.Clock?.Invoke() is DateTime clock)
                    {
                        dueDate = clock.Date.AddDays(delay);
                        // 3c56a8 only uses the school calendar for non-Friend
                        // QDAT type4. A missing provider takes 3c5908.
                        if (!ordinaryFriend && (mode & 15) == 4 && delay > 0 && inputs.SchoolHoliday != null)
                        {
                            var first = dueDate.Value;
                            for (var offset = 0; offset < 366; offset++)
                            {
                                var candidate = first.AddDays(offset);
                                if (candidate.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ||
                                    inputs.SchoolHoliday(candidate)) continue;
                                dueDate = candidate;
                                extension = offset;
                                break;
                            }
                        }
                    }
                }
                LovePlusFriendQuestState.StartFromScenario(records, quest, day, dueDate, extension);
            }
            WriteNotice(inputs, rawQuest, 3);
        }

        private static void AcquireRewards(Inputs inputs)
        {
            var state = inputs.SpecialItemState;
            if (state == null) return;
            var points = new LovePlusPlayerEventCounterState(inputs.PlayerState);
            if (!points.TryRead(out var total))
            {
                inputs.Report?.Invoke("ToDo reward awaits a known Player points record.");
                return;
            }
            if (total < RewardThresholds[0]) return;
            var items = new LovePlusLoverSpecialItemState(state);
            if (!items.TryOwns(FirstRewardItem + 5, out var lastOwned))
            {
                inputs.Report?.Invoke("ToDo reward awaits the original SpecialItem acquired bank.");
                return;
            }
            if (lastOwned) return; // 4bbe28's last-item early exit.

            uint added = 0;
            try
            {
                for (var i = 0; i < RewardThresholds.Count && total >= RewardThresholds[i]; i++)
                {
                    var item = FirstRewardItem + (uint)i;
                    items.RequireCanAcquire(item);
                    if (items.TryOwns(item, out var owned) && !owned) added |= 1u << i;
                }
            }
            catch (NotSupportedException)
            {
                inputs.Report?.Invoke("ToDo reward awaits complete original SpecialItem records.");
                return;
            }
            if (added == 0) return;

            var pending = PendingRewardMask(state);
            for (var i = 0; i < RewardThresholds.Count; i++)
                if ((added & (1u << i)) != 0) items.Acquire(FirstRewardItem + (uint)i);
            SetPendingRewardMask(state, pending | added);
        }

        public static uint PendingRewardMask(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var mask = state.ReadNativeValue(PendingRewardKey);
            if ((mask & ~RewardMask) != 0) throw new FormatException("Invalid ToDo reward notice mask.");
            return mask;
        }

        public static void SetPendingRewardMask(ScenarioGameState state, uint mask)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if ((mask & ~RewardMask) != 0) throw new ArgumentOutOfRangeException(nameof(mask));
            state.WriteNativeValue(PendingRewardKey, mask);
        }
    }
}
