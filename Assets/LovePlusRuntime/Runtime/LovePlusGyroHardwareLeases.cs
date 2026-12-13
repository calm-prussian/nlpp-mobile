using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Platform sensor ownership shared by independently retiring
    /// camera, script and gallery inputs. Logical native channels stay separate.</summary>
    public sealed class LovePlusGyroHardwareLeases
    {
        private readonly Func<bool> readEnabled;
        private readonly Action<bool> writeEnabled;
        private readonly HashSet<Lease> leases = new HashSet<Lease>();
        private bool previousEnabled;
        public LovePlusGyroHardwareLeases(Func<bool> readEnabled, Action<bool> writeEnabled)
        {
            this.readEnabled = readEnabled ?? throw new ArgumentNullException(nameof(readEnabled));
            this.writeEnabled = writeEnabled ?? throw new ArgumentNullException(nameof(writeEnabled));
        }
        public IDisposable Acquire()
        {
            if (leases.Count == 0) previousEnabled = readEnabled();
            var lease = new Lease(this);
            leases.Add(lease);
            writeEnabled(true);
            return lease;
        }
        private void Release(Lease lease)
        {
            if (!leases.Remove(lease)) return;
            if (leases.Count == 0) writeEnabled(previousEnabled);
        }
        private sealed class Lease : IDisposable
        {
            private LovePlusGyroHardwareLeases owner;
            public Lease(LovePlusGyroHardwareLeases owner) => this.owner = owner;
            public void Dispose()
            {
                var current = owner;
                owner = null;
                current?.Release(this);
            }
        }
    }
}
