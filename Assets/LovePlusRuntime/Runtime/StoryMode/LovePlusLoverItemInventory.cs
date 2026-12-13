using System;
using System.Runtime.Serialization;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    // Category 6 child of the original 48c090 inventory. Missing legacy owners
    // must remain null; construct only with a newly created inventory.
    [Serializable]
    public sealed class LovePlusLoverItemInventory
    {
        [JsonProperty("owned")] private bool[] ownershipRecords = new bool[513];
        [JsonIgnore] public bool[] owned { get => Required(ownershipRecords, "持有"); set => ownershipRecords = value; }
        // 72e4f0 reads category6 bitbase +513 +id; purchases set only the
        // first bank. Missing legacy data must not manufacture an empty bank.
        public bool[] secondaryOwned;
        //Null known-mask with an existing bank means every imported bit is
        //known. When a legacy bank is absent, an observed gift establishes only
        //that item, not all512 unrelated ownership records.
        public bool[] secondaryOwnedKnown;
        public byte[] givenRecord;
        public bool[] givenRecordKnown;
        //Inventory master+18 is category3, a separate60-bit ownership bank.
        //414234 queries it for FSP flags1 accessories; it is not the191-item
        //special-content unlock owner or the38 clothing-unlock flags.
        public bool[] specialAccessoryOwned;
        //48c090 master+10/48ef30: distinct category1 owner,30 DVDs and6 games.
        //The category6 item IDs in its descriptor are metadata, not its bit bank.
        public bool[] mediaOwned;
        // Original ItemMaster+2c NEW bank, separate from ownership/status/receipt history.
        // Nullable entries preserve unavailable legacy history until acquisition or viewing is observed.
        public bool?[] newGiftItems;
        public bool?[] newReceivedItems;

        public static LovePlusLoverItemInventory CreateNew() =>
            new LovePlusLoverItemInventory { secondaryOwned = new bool[513], givenRecord = new byte[513 * 3],
                specialAccessoryOwned = new bool[60], mediaOwned = new bool[36],
                newGiftItems = Array.ConvertAll(new bool[513], value => (bool?)value),
                newReceivedItems = Array.ConvertAll(new bool[60], value => (bool?)value) };

        public bool ReadDateAccessoryOwnership(int id)
        {
            if (id < 0 || id >= 60) throw new ArgumentOutOfRangeException(nameof(id));
            if (specialAccessoryOwned == null)
                throw new NotSupportedException("Original category3 accessory ownership is unavailable in this save.");
            if (specialAccessoryOwned.Length != 60) throw new FormatException("Invalid category3 accessory ownership bank.");
            return specialAccessoryOwned[id];
        }

        public bool TryReadSecondaryOwned(int id, out bool value)
        {
            value = false;
            if (id < 0 || id >= 513) return true;
            if (secondaryOwned == null) return false;
            if (secondaryOwnedKnown != null && !secondaryOwnedKnown[id]) return false;
            value = secondaryOwned[id];
            return true;
        }

        [JsonProperty("status")] private byte[] statusRecords = new byte[513];
        [JsonIgnore] public byte[] status { get => Required(statusRecords, "状态"); set => statusRecords = value; }
        [JsonProperty("purchaseRecord")] private byte[] purchaseRecords = new byte[513 * 3];
        [JsonIgnore] public byte[] purchaseRecord { get => Required(purchaseRecords, "购入日期"); set => purchaseRecords = value; }

        private static T[] Required<T>(T[] records, string name)
        {
            if (records == null) throw new NotSupportedException("此存档缺少物品" + name + "记录。");
            return records;
        }

        [OnDeserializing]
        private void BeginRestore(StreamingContext context)
        {
            //JSON presence establishes knowledge. Field initializers are only
            //the explicit new-inventory constructor, never legacy migration.
            ownershipRecords = null; statusRecords = null; purchaseRecords = null;
        }

        internal void CopyPrimaryRecordsTo(LovePlusLoverItemInventory target)
        {
            target.ownershipRecords = ownershipRecords == null ? null : (bool[])ownershipRecords.Clone();
            target.statusRecords = statusRecords == null ? null : (byte[])statusRecords.Clone();
            target.purchaseRecords = purchaseRecords == null ? null : (byte[])purchaseRecords.Clone();
            target.newGiftItems = newGiftItems == null ? null : (bool?[])newGiftItems.Clone();
            target.newReceivedItems = newReceivedItems == null ? null : (bool?[])newReceivedItems.Clone();
        }

        public bool TryReadOwned(int item, out bool value)
        {
            if (item < 0 || item >= 513) throw new ArgumentOutOfRangeException(nameof(item));
            value = ownershipRecords != null && ownershipRecords[item];
            return ownershipRecords != null;
        }

        public bool TryReadStatus(int item, out byte value)
        {
            if (item < 0 || item >= 513) throw new ArgumentOutOfRangeException(nameof(item));
            value = statusRecords == null ? (byte)0 : statusRecords[item];
            return statusRecords != null;
        }

        public bool TryReadPurchaseRecord(int item, out byte year, out byte month, out byte day)
        {
            if (item < 0 || item >= 513) throw new ArgumentOutOfRangeException(nameof(item));
            year = month = day = 0;
            if (purchaseRecords == null) return false;
            year = purchaseRecords[item * 3]; month = purchaseRecords[item * 3 + 1]; day = purchaseRecords[item * 3 + 2];
            return true;
        }
        public int selected2 = -1;
        public int selected3 = -1;
        public int selected5 = -1;
        public int selected7 = -1;

        public LovePlusLoverItemInventory Copy()
        {
            var result = (LovePlusLoverItemInventory)MemberwiseClone();
            CopyPrimaryRecordsTo(result);
            result.secondaryOwned = secondaryOwned == null ? null : (bool[])secondaryOwned.Clone();
            result.secondaryOwnedKnown = secondaryOwnedKnown == null ? null : (bool[])secondaryOwnedKnown.Clone();
            result.givenRecord = givenRecord == null ? null : (byte[])givenRecord.Clone();
            result.givenRecordKnown = givenRecordKnown == null ? null : (bool[])givenRecordKnown.Clone();
            result.specialAccessoryOwned = specialAccessoryOwned == null ? null : (bool[])specialAccessoryOwned.Clone();
            result.mediaOwned = mediaOwned == null ? null : (bool[])mediaOwned.Clone();
            return result;
        }

        public void Validate()
        {
            ValidateSavedShape();
            Required(ownershipRecords, "持有"); Required(statusRecords, "状态"); Required(purchaseRecords, "购入日期");
        }

        public void ValidateSavedShape()
        {
            if (ownershipRecords != null && ownershipRecords.Length != 513 || statusRecords != null && statusRecords.Length != 513 ||
                purchaseRecords != null && purchaseRecords.Length != 1539)
                throw new FormatException("Invalid native item inventory arrays.");
            if (secondaryOwned != null && secondaryOwned.Length != 513)
                throw new FormatException("Invalid secondary native item ownership bank.");
            if (secondaryOwnedKnown != null && (secondaryOwned == null || secondaryOwnedKnown.Length != 513))
                throw new FormatException("Invalid secondary ownership availability.");
            if (givenRecord != null && givenRecord.Length != 1539)
                throw new FormatException("Invalid given gift date bank.");
            if (givenRecordKnown != null && (givenRecord == null || givenRecordKnown.Length != 513))
                throw new FormatException("Invalid given gift date availability.");
            if (specialAccessoryOwned != null && specialAccessoryOwned.Length != 60)
                throw new FormatException("Invalid category3 accessory ownership bank.");
            if (mediaOwned != null && mediaOwned.Length != 36) throw new FormatException("Invalid category1 media ownership bank.");
            if (newGiftItems != null && newGiftItems.Length != 513 || newReceivedItems != null && newReceivedItems.Length != 60)
                throw new FormatException("Invalid inventory NEW bank.");
            foreach (var slot in new[] { selected2, selected3, selected5, selected7 })
                if (slot < -1 || slot >= 513) throw new FormatException("Invalid selected inventory item.");
        }

        // 72e2e8 counts distinct owned records with the requested status.
        public int CountStatus(uint value)
        {
            var count = 0;
            for (var i = 0; i < 513; i++) if (owned[i] && status[i] == value) count++;
            return count;
        }

        public int CountOwned()
        {
            var count = 0;
            foreach (var present in owned) if (present) count++;
            return count;
        }

        public int GetStatus(uint id) => id < 513 ? status[id] : 33;
        public bool HasPurchaseRecord(int id) => id >= 0 && id < 513 && purchaseRecord[id * 3 + 1] != 0;

        //48fa8c: this is the inventory portion of sendPresent. The script host
        //also owns appearance/quest/statistics effects and must invoke those.
        //Gift status is unchanged here; only its original script changes status.
        public void RecordGiven(uint id, DateTime date, bool consume)
        {
            if (id > 512) return;
            ValidateSavedShape();
            var primary = consume ? owned : null;
            if (secondaryOwned == null)
            {
                secondaryOwned = new bool[513];
                secondaryOwnedKnown = new bool[513];
            }
            secondaryOwned[id] = true;
            if (secondaryOwnedKnown != null) secondaryOwnedKnown[id] = true;
            if (givenRecord == null)
            {
                givenRecord = new byte[1539];
                givenRecordKnown = new bool[513];
            }
            givenRecord[id * 3] = unchecked((byte)(date.Year - 2000));
            givenRecord[id * 3 + 1] = (byte)date.Month;
            givenRecord[id * 3 + 2] = (byte)date.Day;
            if (givenRecordKnown != null) givenRecordKnown[id] = true;
            if (!consume) return;
            primary[id] = false;
            if (selected2 == id) selected2 = -1;
            if (selected3 == id) selected3 = -1;
            if (selected5 == id) selected5 = -1;
            if (selected7 == id) selected7 = -1;
        }

        public bool TryReadGivenDate(int id, out DateTime? date)
        {
            if (id < 0 || id > 512) throw new ArgumentOutOfRangeException(nameof(id));
            date = null;
            if (givenRecord == null || (givenRecordKnown != null && !givenRecordKnown[id])) return false;
            var month = givenRecord[id * 3 + 1];
            if (month == 0) return true;
            try { date = new DateTime(2000 + givenRecord[id * 3], month, givenRecord[id * 3 + 2]); }
            catch (ArgumentOutOfRangeException error) { throw new FormatException("Invalid given gift date.", error); }
            return true;
        }

        // 48ff44 followed by 490058(...,1), as 4cb318 commits a category 6 purchase.
        // Original source is three bytes: year+48 (byte truncation), month, day.
        public void RecordPurchase(int id, int year, int month, int day)
        {
            if (id < 0 || id >= 513) throw new ArgumentOutOfRangeException(nameof(id));
            Validate();
            RecordAcquisition(id, year, month, day);
            SetStatus((uint)id, 1);
        }

        //Category6 virtual+18,48ff44. This receipt primitive does NOT assign
        //status1; only the shop commit performs the separate490058 call.
        public void RecordAcquisition(int id, int year, int month, int day)
        {
            if (id < 0 || id >= 513) throw new ArgumentOutOfRangeException(nameof(id));
            ValidateSavedShape();
            Required(ownershipRecords, "持有"); Required(purchaseRecords, "购入日期");
            // Preserve the native first-receipt NEW rule and nullable old banks.
            if (purchaseRecord[id * 3 + 1] == 0)
            {
                newGiftItems ??= new bool?[513];
                newGiftItems[id] = true;
            }
            owned[id] = true;
            purchaseRecord[id * 3] = unchecked((byte)(year + 48));
            purchaseRecord[id * 3 + 1] = unchecked((byte)month);
            purchaseRecord[id * 3 + 2] = unchecked((byte)day);
        }

        public bool IsGiftNew(int item) => newGiftItems != null && newGiftItems[item] == true;
        public bool IsReceivedNew(int item) => newReceivedItems != null && newReceivedItems[item] == true;
        public void MarkReceivedNew(int item)
        {
            ReadDateAccessoryOwnership(item);
            newReceivedItems ??= new bool?[60];
            newReceivedItems[item] = true;
        }
        // 6cabf0 -> 4901a4 clears the selected item's NEW bit, not its status/date.
        public void MarkViewed(int item, bool received)
        {
            if (received)
            {
                ReadDateAccessoryOwnership(item);
                newReceivedItems ??= new bool?[60]; newReceivedItems[item] = false;
            }
            else
            {
                if (item < 0 || item > 512) throw new ArgumentOutOfRangeException(nameof(item));
                newGiftItems ??= new bool?[513]; newGiftItems[item] = false;
            }
        }

        // Exact 490058 status transition, including its equipped-slot side effects.
        public void SetStatus(uint id, int value)
        {
            if (id > 512) return;
            var old = status[id];
            status[id] = unchecked((byte)value);
            switch (value)
            {
                case 2: selected2 = (int)id; break;
                case 3: selected3 = (int)id; break;
                case 5: selected5 = (int)id; break;
                case 7: selected7 = (int)id; break;
                case 8: case 14: selected3 = -1; break;
                case 10: case 16: selected5 = -1; break;
                case 13: selected2 = -1; break;
                case 29: if (old >= 6 && old <= 12) status[id] = old; break;
            }
        }
    }
}
