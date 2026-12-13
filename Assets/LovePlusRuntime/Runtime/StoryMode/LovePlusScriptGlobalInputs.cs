using System;

namespace LovePlus.Scenario
{
    /// <summary>Actual fresh SystemRoot/code-image observations. Independent
    /// of player saves, Home context, ScriptProcess and the food renderer.</summary>
    public sealed class LovePlusScriptGlobalInputs
    {
        public bool? DatePresent { get; private set; } = false;
        public byte? StandbyPhotography { get; private set; } = 0;
        private DateLease date;
        private long generation;

        public IDisposable ObserveDateCreated(object owner, Func<int?> hunger = null, Action<short> addHunger = null,
            Func<uint> cinemaSelection = null, LovePlusLoverDateStateCommands.Inputs state = null)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (date != null)
            {
                if (!ReferenceEquals(date.Owner, owner))
                    throw new InvalidOperationException("Another native Date singleton owner is still active.");
                date.ObserveFields(hunger, addHunger, cinemaSelection, state);
                return date;
            }
            DatePresent = true;
            return date = new DateLease(this, owner, ++generation, hunger, addHunger, cinemaSelection, state);
        }
        //3ac7b4's global Date pointer is independent of the querying Process.
        //A present owner without its observed field must not become hunger0.
        public int? ReadDateHunger() => DatePresent == false ? -1 :
            DatePresent == true ? date?.ReadHunger() : null;
        internal uint ReadDateHungerPoint() => DatePresent == false ? 0u :
            unchecked((uint)(ReadDateHunger() ?? throw new NotSupportedException("Date hunger has no observed value.")));

        internal void AddDateHunger(short delta)
        {
            if (DatePresent == false) return;
            if (date == null) throw new NotSupportedException("Date hunger has no observed owner.");
            date.AddHunger(delta);
        }

        internal uint ReadDateCinemaSelection() => DatePresent == false ? 1u :
            date?.ReadCinemaSelection() ?? throw new NotSupportedException("The actual Date cinema selection is unknown.");

        internal LovePlusLoverDateStateCommands.Inputs ReadDateState() => DatePresent == false ? null :
            date?.State ?? throw new NotSupportedException("The actual Date state has not been observed.");

        public void InvalidateDateOwner() { generation++; date = null; DatePresent = null; }
        public void InvalidateStandbyPhotography() => StandbyPhotography = null;
        public void ObserveStandbyScriptPublished() => StandbyPhotography = 1; //4a1590
        public void ObserveStandbyReadyExit() => StandbyPhotography = 0; //4a1750

        private sealed class DateLease : IDisposable
        {
            private LovePlusScriptGlobalInputs globals;
            private readonly long generation;
            private Func<int?> hunger;
            private Action<short> addHunger;
            private Func<uint> cinemaSelection;
            public object Owner { get; }
            public LovePlusLoverDateStateCommands.Inputs State { get; private set; }
            public DateLease(LovePlusScriptGlobalInputs globals, object owner, long generation,
                Func<int?> hunger, Action<short> addHunger, Func<uint> cinemaSelection, LovePlusLoverDateStateCommands.Inputs state)
            {
                this.globals = globals;
                Owner = owner;
                this.generation = generation;
                ObserveFields(hunger, addHunger, cinemaSelection, state);
            }
            public void ObserveFields(Func<int?> read, Action<short> write, Func<uint> cinema, LovePlusLoverDateStateCommands.Inputs state)
            {
                hunger ??= read;
                addHunger ??= write;
                cinemaSelection ??= cinema;
                State ??= state;
            }
            public uint? ReadCinemaSelection() => cinemaSelection?.Invoke();
            public int? ReadHunger() => hunger?.Invoke();
            public void AddHunger(short delta) => (addHunger ??
                throw new NotSupportedException("The active Date has no observed hunger writer."))(delta);
            public void Dispose()
            {
                var old = globals; globals = null;
                if (old == null || old.generation != generation || !ReferenceEquals(old.date, this)) return;
                old.date = null; old.DatePresent = false;
            }
        }
    }
}
