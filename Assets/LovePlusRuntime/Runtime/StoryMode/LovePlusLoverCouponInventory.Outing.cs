using System;
namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverCouponInventory
    {
        //Master+44's independent17 counters; missing legacy values stay unknown.
        public bool TryReadCouponEffect(int index, out ushort count)
        {
            if (index < 0 || index >= 17) throw new ArgumentOutOfRangeException(nameof(index));
            count = 0;
            if (!state.TryReadNativeValue(KnownKey + 0x80u + (uint)index,out var value) || (value & 0x10000) == 0) return false;
            count = (ushort)value; return true;
        }
        //3fe11c→48f3a8→48bf54. Acquisition and effect activation are separate
        //native calls; daily48e1dc only decrements Master+40's102 modifiers.
        public void AcquireAndApply(int item, DateTime clock)
        {
            Acquire(item, clock);
            ApplyEffect(item);
        }

        public void ApplyEffect(int item)
        {
            if (item < 0 || item >= 71) throw new ArgumentOutOfRangeException(nameof(item));
            if (item >= 48 && item <= 64)
            {
                state.WriteNativeValue(KnownKey + 0x80u + (uint)(item - 48), 0x10005);
                return;
            }
            var modifier = item < 23 ? item : item < 48 ? item + 48 : item + 31;
            LovePlusOriginalAbilityEffectResolver.SetModifierCount(state, modifier,
                LovePlusStoryActionContract.AbilityModifierRows[modifier * 5 + 4]);
        }
        public void ConfigureOutingCommands(NativeCommandRegistry commands, Func<DateTime> clock, byte replay = 0)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            if (clock == null) throw new ArgumentNullException(nameof(clock));
            commands.Register(320, c => ScenarioCommandResult.Completed(replay == 0 ? ReadOutingSouvenir(c) : ushort.MaxValue),
                replace: true);
            commands.Register(322, c =>
            {
                if (replay == 0 && c.Arguments.Count == 1)
                {
                    var item = unchecked((short)c.RequireLastArgument());
                    if (item >= 0 && item < 71) AcquireAndApply(item, clock());
                }
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
        }

        // 3fe198 resolves the visit counter spot, then 72dac8 selects an item.
        // The final ownership gate is independent of the rule's prerequisite.
        private uint ReadOutingSouvenir(NativeCommandContext command) => ReadOutingSouvenir(command, () => state);

        internal uint ReadOutingSouvenir(NativeCommandContext command, Func<ScenarioGameState> readMap)
        {
            if ((command.Runtime.LoverScriptProcess ?? command.Runtime.LoverDateStageContext?.Process)?.Replay != 0) return ushort.MaxValue;
            var count = command.Arguments.Count;
            var background = count == 0 ? LovePlusReviewedStateQueryCommands.EffectiveBackground(command.Runtime) : unchecked((short)command.RequireLastArgument());
            if (count == 0 && !LovePlusFriendSpotVisitCommands.IsVisitBackground(background)) return ushort.MaxValue;
            var scene = command.Runtime.SpotVisitContext;
            if (count < 2 && scene == null && (background == 54 || background == 55 || background == 100))
                throw new NotSupportedException("The souvenir programme variant requires its actual captured calendar owner.");
            var spot = count >= 2
                ? LovePlusFriendSpotVisitCommands.CounterSpot(background, command.RequireArgument(count - 2))
                : scene == null ? LovePlusFriendSpotVisitCommands.CounterSpot(background, 0)
                    : LovePlusFriendSpotVisitCommands.CounterSpot(scene, background);
            var rules = LovePlusOutingSouvenirTable.Rules;
            for (var i = 0; i < rules.Length; i += 4)
            {
                if (rules[i] != spot) continue;
                if (rules[i + 1] != 0)
                {
                    var mapState = readMap();
                    if (mapState == null || LovePlusFriendSpotCounts.Read(mapState, 0, spot) < rules[i + 1]) return ushort.MaxValue;
                }
                var prerequisite = rules[i + 2];
                if (prerequisite >= 0 && !OwnsOutingSouvenir(prerequisite)) return ushort.MaxValue;
                var item = rules[i + 3];
                return OwnsOutingSouvenir(item) ? ushort.MaxValue : (uint)item;
            }
            return ushort.MaxValue;
        }

        private bool OwnsOutingSouvenir(int item) => (ReadRequired(item) & 0x01000000u) != 0;
    }
}
