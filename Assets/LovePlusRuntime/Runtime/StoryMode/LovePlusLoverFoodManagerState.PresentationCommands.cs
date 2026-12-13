using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFoodManagerState
    {
        //The adapter resolves the actual Player on every zero-argument564.
        //Do not use the Manager's previously selected girl as that query.
        internal ScenarioCommandResult RequestInitialize(NativeCommandContext context, uint selectedGirl)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            ResumeValue = (uint)context.Arguments.Count;
            BeginInitialize(selectedGirl);
            return WaitForLoad(context);
        }

        //3fcb74 rejects wrong arity before any dirtying/resource request.
        //The caller's native registration still happens in the VM; that must
        //not turn malformed arguments into another FoodDraw request.
        internal ScenarioCommandResult RequestFoodset(NativeCommandContext context, uint foodset, uint effect)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (context.Arguments.Count != 1 && context.Arguments.Count != 2)
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            ResumeValue = (uint)context.Arguments.Count;
            var oldTicket = PendingTicket;
            BeginFoodset(foodset, effect);
            //A receiver in the wrong state reports2d failure without creating
            //or replacing a resource task. Its result KVS remains pending.
            if (ReferenceEquals(PendingTicket, oldTicket))
                return ScenarioCommandResult.Completed(ResumeValue);
            return WaitForLoad(context);
        }
    }
}
