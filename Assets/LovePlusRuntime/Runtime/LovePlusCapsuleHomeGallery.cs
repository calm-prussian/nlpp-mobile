using System;

namespace LovePlus.Scenario
{
    /// <summary>The current Home manager's independent common id2 owner.
    /// It is not part of the player-slot scenario checkpoint.</summary>
    public sealed class LovePlusCapsuleHomeGallery : IDisposable
    {
        public sealed class SaveSnapshot
        {
            internal readonly LovePlusCapsuleHomeGallery Owner;
            internal readonly long Generation;
            internal readonly LovePlusCapsuleHistory History;
            internal readonly LovePlusCapsuleGalleryProgress.Snapshot Progress;
            internal SaveSnapshot(LovePlusCapsuleHomeGallery owner, long generation,
                LovePlusCapsuleHistory history, LovePlusCapsuleGalleryProgress.Snapshot progress)
            { Owner = owner; Generation = generation; History = history; Progress = progress; }
        }

        private readonly LovePlusCapsuleHistory history;
        private readonly LovePlusCapsuleGalleryProgress progress;
        private readonly bool exportHistory;
        private long generation, savedGeneration;
        private bool disposed;
        public LovePlusCapsuleGalleryCatalog Catalog { get; }
        public bool IsDisposed => disposed;
        public bool HasUnsavedChanges => generation != savedGeneration;

        //Normal Home constructs the native owners. Missing portable contents
        //stay unknown inside them; a missing JSON file does not prove unused.
        public LovePlusCapsuleHomeGallery(LovePlusCapsuleGalleryCatalog catalog,
            LovePlusCapsuleHistory history, LovePlusCapsuleGalleryProgress progress, bool exportHistory)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.history = history ?? LovePlusCapsuleHistory.CreateUnknown();
            this.progress = progress ?? LovePlusCapsuleGalleryProgress.Restore(catalog,
                new LovePlusCapsuleGalleryProgress.Snapshot { schema = LovePlusCapsuleGalleryProgress.Schema });
            this.exportHistory = exportHistory; //normal BootCheck1 sets892a00=1.
        }

        public static LovePlusCapsuleHomeGallery CreateNativeEmpty(LovePlusCapsuleGalleryCatalog catalog)
        {
            var history = LovePlusCapsuleHistory.CreateNativeConstructed();
            history.ReadEmptyExtraGalleryBlock();
            return new LovePlusCapsuleHomeGallery(catalog, history,
                LovePlusCapsuleGalleryProgress.CreateNativeConstructed(catalog), true);
        }

        public LovePlusCapsuleHistory.Snapshot CaptureHistory() { RequireAlive(); return history.Capture(); }
        public LovePlusCapsuleGalleryProgress.Snapshot CaptureProgress() { RequireAlive(); return progress.Capture(); }
        public void RequireAlive()
        { if (disposed) throw new ObjectDisposedException(nameof(LovePlusCapsuleHomeGallery)); }

        internal void WriteEntry(uint girl, LovePlusEventState entry, LovePlusCoordinateAppearance appearance)
        {
            RequireAlive();
            var index = Catalog.FindIndex((int)girl, entry.Token);
            if (index < 0) return;
            if (!entry.NativeClock.HasValue) throw new NotSupportedException("Youth Event clock is unknown.");
            //43bc2c and43bacc are independent; invalid appearance still permits
            //the actual Event clock write. Unmapped token remains native-1.
            var appearanceWritten = history.TryWriteAppearance((int)girl, index, appearance);
            var clockWritten = history.TryWriteClock((int)girl, index, entry.NativeClock.Value);
            if (appearanceWritten || clockWritten) generation++;
        }

        public SaveSnapshot FreezeForCommonSave()
        {
            RequireAlive();
            return new SaveSnapshot(this, generation, exportHistory ? LovePlusCapsuleHistory.Restore(history.Capture()) : null,
                progress.Capture());
        }

        internal void MarkSaved(SaveSnapshot snapshot)
        {
            RequireAlive();
            if (snapshot == null || !ReferenceEquals(snapshot.Owner, this)) throw new InvalidOperationException("Different Home common owner.");
            savedGeneration = snapshot.Generation;
        }

        public void BindHistoryCommand(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverScriptProcessState process, Action<NativeCommandContext> validateScene)
        {
            RequireAlive();
            if (commands == null || runtime == null || process == null || validateScene == null) throw new ArgumentNullException();
            if (process.Replay != 0 || process.HasArchiveReader || !ReferenceEquals(runtime.LoverScriptProcess, process))
                throw new InvalidOperationException("Public history observation needs this live replay0 Process.");
            if (!commands.TryGetHandler(76, out var actual)) throw new InvalidOperationException("Actual native76 handler is missing.");
            commands.Register(76, context =>
            {
                RequireAlive(); validateScene(context);
                if (!ReferenceEquals(context.Runtime, runtime) || !ReferenceEquals(runtime.LoverScriptProcess, process))
                    throw new InvalidOperationException("Public history belongs to another live Process.");
                void Observe(uint id, uint value)
                { if (progress.ObserveHistoryOccurrence(id, isReplay: false)) generation++; }
                //Observe only writes made by the actual76, including value0.
                //Constructor/reset writes and slot-load dictionaries are not events.
                context.GameState.BitFlagWritten += Observe;
                try { return actual(context); }
                finally { context.GameState.BitFlagWritten -= Observe; }
            }, replace: true);
        }

        public void Dispose() { disposed = true; } //544750 retires without an implicit save.
    }
}
