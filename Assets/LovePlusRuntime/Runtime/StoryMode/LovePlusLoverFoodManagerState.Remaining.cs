using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFoodManagerState
    {
        public const uint RemainingPiecesHash = 0x846c2350;

        //25ecec/f87baa6c uses a full-width selector. OnlyFFFFFFFF selects
        //the temporary model;0000ffff is an ordinary out-of-range dish index.
        public uint ReadRemainingPieces(uint visibleIndex)
        {
            CheckAlive();
            if (visibleIndex == uint.MaxValue)
                return EvaluateRemainingPieces(temporaryPieceCount, temporaryConsumed, true);
            var dish = VisibleDish(visibleIndex);
            return dish == null ? 0 : EvaluateRemainingPieces(dish.Nodes.Count, dish.Consumed, false);
        }
        public static uint EvaluateRemainingPieces(int total, int consumed, bool temporary)
        {
            return temporary || consumed <= total ? unchecked((uint)(total - consumed)) : 0;
        }
        internal void PublishRemainingPieces(uint visibleIndex)
        {
            CheckAlive();
            PublishProcessValue(RemainingPiecesHash, ReadRemainingPieces(visibleIndex));
        }
        public void ConfigureRemainingPieces(NativeCommandRegistry commands)
        {
            commands.Register(573, context =>
            {
                var count = context.Arguments.Count;
                if (count == 1 && HasProcessKey(RemainingPiecesHash))
                    PublishProcessValue(RemainingPiecesHash, ReadRemainingPieces(context.RequireLastArgument()));
                return ScenarioCommandResult.Completed((uint)count);
            }, replace: true);
        }
    }
}
