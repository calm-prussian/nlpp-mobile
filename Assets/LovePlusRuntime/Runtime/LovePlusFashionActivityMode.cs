using System;

namespace LovePlus.Scenario
{
    /// <summary>Transient Fashion+84 byte, independent of lock+5a and props.
    /// A returning activity clears only the mode it still owns.</summary>
    public sealed class LovePlusFashionActivityMode
    {
        private long generation;
        public byte Value { get; private set; } //actual422470 constructor0.

        public void Set(byte value) { generation++; Value = value; }

        public IDisposable Begin(byte value)
        {
            Set(value);
            return new Lease(this, generation);
        }

        private sealed class Lease : IDisposable
        {
            private LovePlusFashionActivityMode owner;
            private readonly long generation;
            public Lease(LovePlusFashionActivityMode owner, long generation)
            { this.owner = owner; this.generation = generation; }
            public void Dispose()
            {
                var current = owner; owner = null;
                if (current != null && current.generation == generation) current.Set(0);
            }
        }
    }
}
