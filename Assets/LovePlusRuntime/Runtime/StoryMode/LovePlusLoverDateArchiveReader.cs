using System;

namespace LovePlus.Scenario
{
    /// <summary>Read-only3a42b0 selection and3a3b38/3a49cc traversal. Each
    /// replay owns a private copy; saved writer cursors and pools never move.</summary>
    public sealed class LovePlusLoverDateArchiveReader : IDisposable
    {
        private readonly LovePlusLoverDateArchive.Snapshot archive;
        private readonly ushort[] presents = new ushort[4], secondary = new ushort[4];
        private ushort current = LovePlusLoverDateArchive.None;
        private byte recordEnabled;
        private bool disposed;
        public byte RecordEnabled { get { RequireOpen(); return recordEnabled; } }
        public ushort CurrentEvent { get { RequireOpen(); return current; } }
        public bool HasReadableWord
        {
            get
            {
                RequireOpen();
                var cursor = archive.word_cursor;
                if (current == LovePlusLoverDateArchive.None || cursor.enabled != 0 ||
                    cursor.current == LovePlusLoverDateArchive.None) return false;
                if (cursor.current >= 1024) throw new FormatException("Invalid archive word link.");
                return true;
            }
        }

        public LovePlusLoverDateArchiveReader(LovePlusLoverDateArchive source)
        {
            archive = (source ?? throw new ArgumentNullException(nameof(source))).CaptureSnapshot();
        }

        //Native selection tests ordinal, not the used byte. Corrupt links are
        //rejected when traversed; selection failure retains the previous read.
        public bool Select(uint eventIndex, byte recordEnabled)
        {
            RequireOpen();
            if (eventIndex >= 192 || archive.events[eventIndex].ordinal != 0) return false;
            current = (ushort)eventIndex;
            this.recordEnabled = recordEnabled;
            SelectWords(archive.events[current].word);
            if (recordEnabled != 0)
            {
                Prefetch(presents);
                Prefetch(secondary);
            }
            return true;
        }

        private void Prefetch(ushort[] target)
        {
            for (var i = 0; i < 4; i++)
            {
                ushort value = 0;
                target[i] = ReadWord(ref value) ? value : (ushort)0;
            }
        }

        private void SelectWords(ushort index)
        {
            //3a3940 preserves the previous cursor on an invalid root.
            if (index >= 1024 || archive.words[index].sequence != 0) return;
            archive.word_cursor.previous = LovePlusLoverDateArchive.None;
            archive.word_cursor.current = index;
            archive.word_cursor.enabled = 0;
        }

        /// <summary>The final word is written to value but returns false.
        /// This distinction is required by the native prefetch zeroing rule.</summary>
        public bool ReadWord(ref ushort value)
        {
            var cursor = archive.word_cursor;
            if (!HasReadableWord) return false;
            var word = archive.words[cursor.current];
            value = word.value;
            cursor.previous = cursor.current;
            cursor.current = word.next;
            return cursor.current != LovePlusLoverDateArchive.None;
        }

        public bool NextEvent()
        {
            RequireOpen();
            if (current == LovePlusLoverDateArchive.None) return false;
            if (current >= 192) throw new FormatException("Invalid archive event link.");
            current = archive.events[current].next;
            if (current == LovePlusLoverDateArchive.None) return false;
            if (current >= 192) throw new FormatException("Invalid archive event link.");
            SelectWords(archive.events[current].word);
            return true;
        }

        public LovePlusLoverDateArchive.Event ReadEvent()
        {
            RequireOpen();
            if (current == LovePlusLoverDateArchive.None) return null;
            var e = archive.events[current];
            return new LovePlusLoverDateArchive.Event { used = e.used, token = e.token,
                background = e.background, descriptor = e.descriptor, word = e.word,
                ordinal = e.ordinal, next = e.next, weather = e.weather, lighting = e.lighting, wind = e.wind };
        }

        public byte[] ReadDescriptor()
        {
            var entry = ReadEvent();
            return entry != null && entry.descriptor < 32
                ? (byte[])archive.descriptors[entry.descriptor].semantic.Clone() : null;
        }

        public ushort ReadPresent(uint index)
        { RequireOpen(); return index < 4 ? presents[index] : (ushort)0; }
        public ushort ReadSecondary(uint index)
        { RequireOpen(); return index < 4 ? secondary[index] : (ushort)0; }

        private void RequireOpen()
        { if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverDateArchiveReader)); }
        public void Dispose()
        {
            disposed = true;
            current = LovePlusLoverDateArchive.None;
            recordEnabled = 0;
            Array.Clear(presents, 0, presents.Length);
            Array.Clear(secondary, 0, secondary.Length);
        }
    }
}
