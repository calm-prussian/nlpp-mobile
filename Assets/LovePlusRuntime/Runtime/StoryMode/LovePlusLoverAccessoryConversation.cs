using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>ScriptProcess+170: the actual visible accessory topic owner.
    /// 3ab0bc keeps the first item in each category and orders categories0..5.</summary>
    public sealed class LovePlusLoverAccessoryConversation
    {
        private readonly short[] selectors = { -1, -1, -1, -1, -1, -1 };
        private int[] categories = Array.Empty<int>();
        private bool active;
        public IReadOnlyList<int> Categories => Array.AsReadOnly(categories);
        public ScenarioAsyncTicket PendingTicket { get; private set; }

        public static int Category(int selector)
        {
            var item = LovePlusLoverDateAccessories.GetItem(selector);
            if (item == null) return 6;
            switch (item.category)
            {
                case 1: return 5;
                case 8: return 3;
                case 2: case 3: case 4: case 6: case 7: return 6;
                default:
                    if (item.attachment >= 0 && item.attachment <= 2)
                        return item.subcategory == 8 || item.subcategory == 9 ? 4 : 3;
                    return item.attachment >= 4 && item.attachment <= 6 ? item.attachment - 4 : 6;
            }
        }

        public void Begin(LovePlusCoordinateAppearance visible)
        {
            active = true;
            //3f3634 can allocate the topic before a Studio/Fashion is present.
            //In that case it leaves both a new empty list and an existing list alone.
            if (visible == null) return;
            Array.Fill(selectors, (short)-1);
            foreach (var selector in visible.GeneratedItems)
            {
                var category = Category(selector);
                if (category < 6 && selectors[category] == -1) selectors[category] = unchecked((short)selector);
            }
            categories = Enumerable.Range(0, 6).Where(category => selectors[category] != -1).ToArray();
            PendingTicket = null;
        }

        public int GetCategory(int choice) => active && choice > 0 && choice <= categories.Length ? categories[choice - 1] : 6;
        public short GetSelector(int choice)
        {
            var category = GetCategory(choice);
            return category < 6 ? selectors[category] : (short)-1;
        }

        public bool CompleteMenu(ScenarioAsyncTicket ticket, int choice)
        {
            if (PendingTicket == null || ticket != PendingTicket || choice < 1 || choice > categories.Length) return false;
            PendingTicket = null;
            return true;
        }

        public void End()
        {
            active = false; categories = Array.Empty<int>(); PendingTicket = null;
            Array.Fill(selectors, (short)-1);
        }

        internal void RetireMenu() => PendingTicket = null;

        internal static ScenarioCommandResult WithoutTopic(NativeCommandContext context) =>
            ScenarioCommandResult.Completed(context.Operation.function_id is 933 or 935 ? 0u : (uint)context.Arguments.Count);

        public void Configure(NativeCommandRegistry commands, LovePlusLoverModeState lover,
            Func<uint, LovePlusCoordinateAppearance> visible, Action<LovePlusLoverAccessoryConversation> show, byte replay = 0,
            Action synchronize = null, Func<ScenarioAsyncTicket> createRegisteredWait = null)
        {
            RetireMenu();
            commands.Register(933, c =>
            {
                if (c.Arguments.Count == 0) return ScenarioCommandResult.Completed();
                var girl = c.RequireLastArgument();
                Begin(girl < 3 ? visible?.Invoke(girl) : null);
                return ScenarioCommandResult.Completed((uint)categories.Length);
            }, replace: true);
            commands.Register(934, c =>
            {
                var arity = (uint)c.Arguments.Count;
                c.CompleteAfterAsyncRegistration = () =>
                {
                    if (!active || categories.Length <= 1 || show == null)
                    {
                        var wait = createRegisteredWait?.Invoke();
                        return wait == null ? ScenarioCommandResult.CompletedNativeWait(arity) :
                            ScenarioCommandResult.Suspended(wait, arity, preserveNativeReturnValue: true);
                    }
                    PendingTicket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, (uint)categories.Length,
                        "lover-accessory-conversation", ScenarioResumeValueBinding.ArgumentSlot0,
                        choiceListKind: ScenarioChoiceListKind.NativeMenu);
                    try { show(this); }
                    catch { RetireMenu(); throw; }
                    return ScenarioCommandResult.Suspended(PendingTicket, arity, preserveNativeReturnValue: true);
                };
                return ScenarioCommandResult.Completed(arity);
            }, replace: true);
            commands.Register(935, c => ScenarioCommandResult.Completed(active
                ? (uint)GetCategory(c.Arguments.Count == 0 ? 1 : unchecked((int)c.RequireLastArgument())) : 0), replace: true);
            commands.Register(937, c =>
            {
                var result = WithoutTopic(c);
                if (!active || c.Arguments.Count < 2) return result;
                LovePlusRelationshipParameterCommands.TryGetBoundInputs(c.Runtime, out var inputs);
                inputs?.Validate?.Invoke();
                if (inputs?.ProcessPresent == false || inputs?.RelationshipPresent == false ||
                    (inputs?.Replay ?? replay) != 0 || (inputs?.ContextMode ?? 0) != 0) return result;
                var owner = inputs == null ? lover : inputs.Lover;
                if (owner?.HasNativeRecord != true || owner.NativeMode != 2 || (uint)owner.GirlId >= 3) return result;
                if (!ReferenceEquals(owner, lover))
                    throw new InvalidOperationException("Accessory preference belongs to a different relationship.");
                var accepted = c.RequireArgument(c.Arguments.Count - 2) != 0;
                var target = accepted ? owner.Appearance?.accessory_requested_26e : owner.Appearance?.accessory_banned_282;
                if (target?.Length != 10) throw new NotSupportedException("Original accessory preference history is unavailable.");
                target[0] = GetSelector(unchecked((int)c.RequireLastArgument()));
                synchronize?.Invoke();
                return result;
            }, replace: true);
            commands.Register(938, c => { End(); return WithoutTopic(c); }, replace: true);
        }
    }
}
