using System;

namespace LovePlus.Scenario
{
    /// <summary>One actual4b6658 type2/2c entry, before its task preparation.</summary>
    public sealed class LovePlusCapsuleYouthCapture : IDisposable
    {
        private readonly LovePlusCapsuleHomeGallery gallery;
        private readonly LovePlusEventState entry;
        private readonly uint? profileGirl;
        private IDisposable appearanceMode;
        private bool attempted, prepared, retired, acceptingCommands = true;
        public bool IsPrepared => prepared;
        public bool HasStartedProcess { get; private set; }
        public bool IsRetired => retired;
        public bool Matches(LovePlusEventState value) => value != null && value.Type == entry.Type &&
            value.Subtype == entry.Subtype && value.Token == entry.Token && value.NativeClock == entry.NativeClock;

        public LovePlusCapsuleYouthCapture(LovePlusCapsuleHomeGallery gallery,
            LovePlusEventState entry, uint? activeProfileGirl)
        {
            this.gallery = gallery ?? throw new ArgumentNullException(nameof(gallery));
            if (entry == null || entry.Type != 2 || entry.Subtype != 0x2c)
                throw new ArgumentException("Not an actual Home Youth descriptor.", nameof(entry));
            this.entry = entry.Copy(); profileGirl = activeProfileGirl;
        }

        public void Prepare(Func<uint, long?, IDisposable> prepareContext2,
            Func<uint, LovePlusCoordinateAppearance> captureUnfiltered)
        {
            RequireAlive();
            if (prepared) return;
            if (attempted) throw new InvalidOperationException("Failed Youth preparation cannot be run twice in one entry.");
            // Older saves can start the selected script and observe its native76
            // writes. Only the Profile-dependent Fashion/history capture is skipped.
            //423c28 rejects known no-girl before reading Event clock/Fashion.
            if (!profileGirl.HasValue || profileGirl.Value >= 3) { prepared = true; return; }
            if (prepareContext2 == null || captureUnfiltered == null) throw new ArgumentNullException();
            if (gallery.Catalog.FindIndex((int)profileGirl.Value, entry.Token) >= 0 && !entry.NativeClock.HasValue)
                throw new NotSupportedException("Youth Event clock is unknown.");
            attempted = true;
            appearanceMode = prepareContext2(profileGirl.Value, entry.NativeClock);
            var appearance = captureUnfiltered(profileGirl.Value) ?? throw new InvalidOperationException("Actual Fashion descriptor is unavailable.");
            gallery.WriteEntry(profileGirl.Value, entry, appearance);
            prepared = true;
        }

        public void MarkProcessStarted()
        { RequireAlive(); if (!prepared) throw new InvalidOperationException("Youth entry is not prepared."); HasStartedProcess = true; }

        public void RetireCommands() { acceptingCommands = false; }
        public void ValidateCommand(NativeCommandContext context)
        {
            RequireAlive();
            if (!acceptingCommands) throw new ObjectDisposedException(nameof(LovePlusCapsuleYouthCapture));
        }

        public void CompleteReturn()
        {
            RequireAlive();
            //Actual4b60e4 ready-return, including a stopped running task.
            //A task-preparation failure never takes this mode-clear branch.
            if (!HasStartedProcess) throw new InvalidOperationException("No started Youth task is returning.");
            retired = true; appearanceMode?.Dispose(); appearanceMode = null;
        }

        private void RequireAlive()
        { if (retired) throw new ObjectDisposedException(nameof(LovePlusCapsuleYouthCapture)); gallery.RequireAlive(); }

        public void Dispose()
        {
            //Prelaunch/resource failure retains Fashion+84=1 and public RAM.
            //A new mode writer/reset has its own generation and supersedes it.
            retired = true; appearanceMode = null;
        }
    }
}
