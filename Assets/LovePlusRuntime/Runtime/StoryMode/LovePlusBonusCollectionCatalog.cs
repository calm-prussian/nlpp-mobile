using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    public sealed class LovePlusBonusCollectionEntry
    {
        public int Index { get; }
        public int Page => Index / LovePlusBonusCollectionCatalog.ItemsPerPage;
        public int Slot => Index % LovePlusBonusCollectionCatalog.ItemsPerPage;
        public int Category { get; }
        public int CategoryItemIndex { get; }
        public string CategoryLabel { get; }
        public string ArtworkPath { get; }
        public int NameTable { get; }
        public int NameEntry { get; }
        public int DescriptionTable { get; }
        public int DescriptionEntry { get; }
        public uint IconSelector { get; }
        public string BlindResourcePath => GetBlindResourcePath(Slot);

        public string GetBlindResourcePath(int cellSlot)
        {
            var clamped = Math.Clamp(cellSlot, 0, 8);
            var blindIndex = (clamped % 3) * 3 + clamped / 3 + 1;
            return $"LovePlusDemo/UI/Gallery/Special/Manaka/Tm_Blind_Prize01_{blindIndex:00}";
        }

        public LovePlusBonusCollectionEntry(
            int index,
            int category,
            int categoryItemIndex,
            string categoryLabel,
            LovePlusInventoryPresentationCatalog.Entry presentation)
        {
            Index = index;
            Category = category;
            CategoryItemIndex = categoryItemIndex;
            CategoryLabel = categoryLabel;
            ArtworkPath = presentation.Artwork;
            NameTable = presentation.NameTable;
            NameEntry = presentation.NameEntry;
            DescriptionTable = presentation.DescriptionTable;
            DescriptionEntry = presentation.DescriptionEntry;
            IconSelector = presentation.IconSelector;
        }
    }

    /// <summary>
    /// 255-entry Bonus / Reward Collection Gallery catalog:
    /// 0..63   : Camera equipment rewards (64)
    /// 64..99  : Media collection rewards (36)
    /// 100..129: Event memorial tickets/items (30)
    /// 130..189: Heroine received gifts/accessories (60)
    /// 190..254: Towano souvenirs & symbols (65, excluding 6 transient coupons)
    /// Total   : 64 + 36 + 30 + 60 + 65 = 255 entries across 29 3x3 pages.
    /// </summary>
    public sealed class LovePlusBonusCollectionCatalog
    {
        public const int TotalCount = 255;
        public const int ItemsPerPage = 9;
        public const int PageCount = (TotalCount + ItemsPerPage - 1) / ItemsPerPage;

        private readonly LovePlusBonusCollectionEntry[] entries;
        public IReadOnlyList<LovePlusBonusCollectionEntry> AllEntries => Array.AsReadOnly(entries);

        public LovePlusBonusCollectionCatalog()
        {
            entries = new LovePlusBonusCollectionEntry[TotalCount];
            var cursor = 0;
            AddRange(0, 64, "摄影器材", ref cursor);
            AddRange(1, 36, "影音收藏", ref cursor);
            AddRange(2, 30, "活动纪念", ref cursor);
            AddRange(3, 60, "女友赠礼", ref cursor);
            AddRange(4, 65, "十羽野土产", ref cursor);
        }

        private void AddRange(int category, int count, string label, ref int cursor)
        {
            for (var item = 0; item < count; item++)
            {
                var presentation = LovePlusInventoryPresentationCatalog.Resolve(category, item);
                entries[cursor] = new LovePlusBonusCollectionEntry(cursor, category, item, label, presentation);
                cursor++;
            }
        }

        public static LovePlusBonusCollectionCatalog CreateDefault() => new LovePlusBonusCollectionCatalog();

        public LovePlusBonusCollectionEntry EntryAt(int index)
        {
            if (index < 0 || index >= entries.Length)
                throw new ArgumentOutOfRangeException(nameof(index));
            return entries[index];
        }
    }

    public sealed class LovePlusBonusCollectionProgress
    {
        [Serializable]
        private sealed class SaveDocument
        {
            public string schema = "loveplus-bonus-collection-v1";
            public int[] unlocked = Array.Empty<int>();
            public int[] read = Array.Empty<int>();
        }

        private readonly LovePlusBonusCollectionCatalog catalog;
        private readonly string filePath;
        private readonly bool[] unlocked = new bool[LovePlusBonusCollectionCatalog.TotalCount];
        private readonly bool[] read = new bool[LovePlusBonusCollectionCatalog.TotalCount];

        public LovePlusBonusCollectionProgress(LovePlusBonusCollectionCatalog catalog, string filePath = null)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.filePath = filePath;
        }

        public int UnlockedCount
        {
            get
            {
                var total = 0;
                for (var i = 0; i < unlocked.Length; i++)
                    if (unlocked[i]) total++;
                return total;
            }
        }

        public static LovePlusBonusCollectionProgress Load(LovePlusBonusCollectionCatalog catalog, string filePath)
        {
            var progress = new LovePlusBonusCollectionProgress(catalog, filePath);
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return progress;

            var doc = JsonConvert.DeserializeObject<SaveDocument>(File.ReadAllText(filePath, Encoding.UTF8));
            if (doc == null) return progress;
            if (doc.unlocked != null)
            {
                foreach (var idx in doc.unlocked)
                    if (idx >= 0 && idx < progress.unlocked.Length)
                        progress.unlocked[idx] = true;
            }
            if (doc.read != null)
            {
                foreach (var idx in doc.read)
                    if (idx >= 0 && idx < progress.read.Length)
                        progress.read[idx] = true;
            }
            return progress;
        }

        public void Save()
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;
            var unlockedIndices = new List<int>();
            var readIndices = new List<int>();
            for (var i = 0; i < unlocked.Length; i++)
            {
                if (unlocked[i]) unlockedIndices.Add(i);
                if (read[i]) readIndices.Add(i);
            }
            var doc = new SaveDocument
            {
                unlocked = unlockedIndices.ToArray(),
                read = readIndices.ToArray()
            };
            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = filePath + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(tmp, JsonConvert.SerializeObject(doc, Formatting.Indented), Encoding.UTF8);
                File.Copy(tmp, filePath, overwrite: true);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        public bool IsUnlocked(LovePlusBonusCollectionEntry entry) =>
            entry != null && entry.Index >= 0 && entry.Index < unlocked.Length && unlocked[entry.Index];

        public bool IsUnlocked(int index) =>
            index >= 0 && index < unlocked.Length && unlocked[index];

        public bool IsNew(LovePlusBonusCollectionEntry entry) =>
            entry != null && IsUnlocked(entry) && !read[entry.Index];

        public bool MarkRead(LovePlusBonusCollectionEntry entry)
        {
            if (entry == null || entry.Index < 0 || entry.Index >= read.Length || read[entry.Index])
                return false;
            read[entry.Index] = true;
            return true;
        }

        public bool Unlock(int index)
        {
            if (index < 0 || index >= unlocked.Length || unlocked[index])
                return false;
            unlocked[index] = true;
            return true;
        }

        public bool MergeFrom(ScenarioGameState state, LovePlusLoverItemInventory inventory = null)
        {
            if (state == null) return false;
            var changed = false;
            var stock = new LovePlusLoverSharedStock(state, inventory);
            var coupons = new LovePlusLoverCouponInventory(state);

            foreach (var entry in catalog.AllEntries)
            {
                if (unlocked[entry.Index]) continue;
                var isOwned = false;
                switch (entry.Category)
                {
                    case 0:
                    case 1:
                    case 2:
                        isOwned = stock.TryIsOwned(entry.Category, entry.CategoryItemIndex, out var stockOwned) && stockOwned;
                        break;
                    case 3:
                        isOwned = inventory?.specialAccessoryOwned != null &&
                                  entry.CategoryItemIndex < inventory.specialAccessoryOwned.Length &&
                                  inventory.specialAccessoryOwned[entry.CategoryItemIndex];
                        break;
                    case 4:
                        isOwned = coupons.IsKnown && coupons.IsOwned(entry.CategoryItemIndex);
                        break;
                }
                if (isOwned)
                {
                    unlocked[entry.Index] = true;
                    changed = true;
                }
            }
            return changed;
        }
    }
}
