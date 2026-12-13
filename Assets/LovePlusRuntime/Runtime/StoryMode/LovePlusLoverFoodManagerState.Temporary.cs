using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFoodManagerState
    {
        public LovePlusLoverFoodManagerData.TemporaryFood TemporaryFood { get; private set; }
        private ScenarioAsyncTicket temporaryTicket;
        //2673a8/267428 release render resources, but retain child+78/+7c.
        //Only a valid266ca4 replacement writes a new consumed/total pair.
        private int temporaryConsumed, temporaryPieceCount;
        private bool temporaryFirstModelPresent;
        public event Action TemporaryRequested;
        public event Action TemporaryReleased;
        public void BeginTemporaryFood(bool enabled, uint visibleIndex = 0, uint field = 0)
        {
            CheckAlive();
            if (!enabled) { ReleaseTemporaryFood(); return; }
            var dish = VisibleDish(visibleIndex);
            if (dish == null) return;
            if (PendingTicket != null && !ReferenceEquals(PendingTicket, temporaryTicket))
                throw new InvalidOperationException("The original food resource request is still pending.");
            if (TemporaryRequested == null)
                throw new NotSupportedException("Original temporary-food models require a presentation host.");
            //The original reads this three-word source before releasing the old
            //models. Reject unsupported raw fields without destroying that owner.
            var descriptor = LovePlusLoverFoodManagerData.CreateTemporary(dish.Element, field);
            ReleaseTemporaryFood();
            TemporaryFood = descriptor;
            temporaryConsumed = 0; temporaryPieceCount = descriptor.Nodes.Count;
            temporaryTicket = PendingTicket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "lover-temporary-food");
            TemporaryRequested();
        }
        public bool IsTemporaryPresentationCurrent(ScenarioAsyncTicket ticket)
        {
            return HasFoodOwner && Matches(ticket) && ReferenceEquals(ticket, temporaryTicket) && TemporaryFood != null;
        }
        public bool ObserveTemporaryFirstModel(ScenarioAsyncTicket ticket)
        {
            if (!IsTemporaryPresentationCurrent(ticket) || TemporaryFood.ModelIds.Count == 0 || TemporaryFood.ModelIds[0] == 0)
                return false;
            temporaryFirstModelPresent = true;
            return true;
        }
        public bool ObserveTemporaryModelsReleased(LovePlusLoverFoodManagerData.TemporaryFood descriptor)
        {
            if (!HasFoodOwner || descriptor == null || !ReferenceEquals(TemporaryFood, descriptor)) return false;
            temporaryFirstModelPresent = false;
            descriptor.PresentationReady = false;
            return true;
        }
        public bool CompleteTemporaryPresentation(ScenarioAsyncTicket ticket)
        {
            if (!IsTemporaryPresentationCurrent(ticket)) return false;
            //The completion seam also represents a fully loaded renderer for
            //non-Unity hosts; Unity observes the first actual model earlier.
            ObserveTemporaryFirstModel(ticket);
            TemporaryFood.PresentationReady = true;
            if (TemporaryFood.PieceModelId != 0) PieceType = 0;
            PendingTicket = null; temporaryTicket = null;
            return true;
        }
        private void ConsumeTemporaryFood(uint amount)
        {
            //266a14 has no mutation at all unless the first temporary model+18 exists.
            if (TemporaryFood == null || !temporaryFirstModelPresent) return;
            //Unlike ordinary dish ffff, this branch always ADDs the unsigned16 amount.
            temporaryConsumed = EvaluateTemporaryPortion(temporaryPieceCount, temporaryConsumed, amount, true);
            TemporaryFood.Consumed = temporaryConsumed;
            PortionsChanged?.Invoke();
        }
        public static int EvaluateTemporaryPortion(int count, int initial, uint amount, bool firstModelPresent)
        {
            if (!firstModelPresent) return initial;
            return Math.Min(count, Math.Max(0, initial + (int)(amount & 0xffff)));
        }
        private void ReleaseTemporaryFood()
        {
            if (ReferenceEquals(PendingTicket, temporaryTicket)) PendingTicket = null;
            temporaryTicket = null;
            temporaryFirstModelPresent = false;
            TemporaryFood = null;
            PieceVisible = false;
            TemporaryReleased?.Invoke();
        }
        private void ConfigureTemporaryFood(NativeCommandRegistry commands)
        {
            ConfigureTemporaryPiece(commands);
            commands.Register(623, context =>
            {
                var count = context.Arguments.Count;
                if (count > 0)
                {
                    var active = context.RequireLastArgument() != 0;
                    if (!active || count == 3)
                        BeginTemporaryFood(active, count > 1 ? context.RequireArgument(count - 2) : 0,
                            count > 2 ? context.RequireArgument(count - 3) : 0);
                }
                return ScenarioCommandResult.Completed((uint)count);
            }, replace: true);
        }
    }
}
