using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusMeishiPlacedSticker
    {
        public int SealKey;
        public float PosX;          // -180..+180 on 400x400 card coordinate space
        public float PosY;          // -180..+180 on 400x400 card coordinate space
        public int ScalePercent = 75; // 50, 75, or 100

        public LovePlusMeishiPlacedSticker Clone() => new LovePlusMeishiPlacedSticker
        {
            SealKey = SealKey,
            PosX = Math.Clamp(PosX, -195f, 195f),
            PosY = Math.Clamp(PosY, -195f, 195f),
            ScalePercent = Math.Clamp(ScalePercent, 25, 100),
        };
    }

    [Serializable]
    public sealed class LovePlusMeishiCard
    {
        public string CardUid = Guid.NewGuid().ToString("N");
        public int NativeCardId = 1;
        public string UpdatedAtUtc = DateTime.UtcNow.ToString("O");
        public bool UseHandleName;
        public string FamilyName = "高嶺";
        public string GivenName = "カレシ";
        public string HandleName = "カレシ";
        public int GirlId;              // 0 = Manaka, 1 = Rinko, 2 = Nene
        public byte BloodType;          // 0 = A, 1 = B, 2 = O, 3 = AB
        public byte BirthMonth = 4;
        public byte BirthDay = 1;
        public byte PrefectureIndex = 12; // 0..46 (default 12 = 東京都)
        public byte TitleRank = 1;
        public uint RelationshipDays = 1;
        public ushort MountNumber = 1;  // 1..161 / 156 / 158
        public bool HasAttachedPhoto;
        public string AttachedPhotoFileName = string.Empty;
        public string SelfIntroduction = "よろしくお願いします！";
        public uint[] BackStats = new uint[4];
        public bool IsLocked;
        public List<LovePlusMeishiPlacedSticker> PlacedStickers = new List<LovePlusMeishiPlacedSticker>();

        // Populated only in portable .lpcard / LPC1 share payloads.
        public string InlinePhotoBase64;

        public string DisplayOwnerName =>
            UseHandleName && !string.IsNullOrWhiteSpace(HandleName)
                ? HandleName
                : $"{FamilyName} {GivenName}".Trim();

        public LovePlusMeishiCard Clone() => new LovePlusMeishiCard
        {
            CardUid = string.IsNullOrWhiteSpace(CardUid) ? Guid.NewGuid().ToString("N") : CardUid,
            NativeCardId = NativeCardId,
            UpdatedAtUtc = UpdatedAtUtc ?? DateTime.UtcNow.ToString("O"),
            UseHandleName = UseHandleName,
            FamilyName = FamilyName ?? string.Empty,
            GivenName = GivenName ?? string.Empty,
            HandleName = HandleName ?? string.Empty,
            GirlId = Math.Clamp(GirlId, 0, 2),
            BloodType = (byte)Math.Clamp((int)BloodType, 0, 3),
            BirthMonth = (byte)Math.Clamp((int)BirthMonth, 1, 12),
            BirthDay = (byte)Math.Clamp((int)BirthDay, 1, 31),
            PrefectureIndex = (byte)Math.Clamp((int)PrefectureIndex, 0, 46),
            TitleRank = TitleRank,
            RelationshipDays = RelationshipDays,
            MountNumber = (ushort)Math.Clamp((int)MountNumber, 1, LovePlusMeishiCatalog.GetTotalMountCount(Math.Clamp(GirlId, 0, 2))),
            HasAttachedPhoto = HasAttachedPhoto,
            AttachedPhotoFileName = AttachedPhotoFileName ?? string.Empty,
            SelfIntroduction = SelfIntroduction ?? string.Empty,
            BackStats = BackStats != null && BackStats.Length == 4 ? (uint[])BackStats.Clone() : new uint[4],
            IsLocked = IsLocked,
            PlacedStickers = (PlacedStickers ?? new List<LovePlusMeishiPlacedSticker>())
                .Take(LovePlusMeishiStore.MaxStickersPerCard)
                .Select(s => s.Clone())
                .ToList(),
            InlinePhotoBase64 = InlinePhotoBase64,
        };
    }

    /// <summary>
    /// Persistent Meishi (名刺) store matching original 3DS LP_NET_MY_CARD + LP_NET_CARD + LP_NET:
    /// - Per-slot self card (save01..save06) with up to 25 placed stickers & optional favorite photo
    /// - Global 200-card Friend Binder (up to 100 locked)
    /// - 47 Prefectures collection bitmask (0..46) & exchange counter syncing SpecialItem 82..132
    /// - Portable .lpcard / LPC1:... Base64 share codes & read-only 3DS ExtData binary importer.
    /// </summary>
    public sealed class LovePlusMeishiStore
    {
        public const int MaxStickersPerCard = 25;
        public const int MaxBinderCards = 200;
        public const int MaxLockedBinderCards = 100;
        public const int PrefectureCount = 47;
        public const ulong All47PrefecturesMask = (1UL << PrefectureCount) - 1UL;
        public const string ShareCodePrefix = "LPC1:";

        // Native 3DS ExtData constants (FUN_004896d0 / FUN_0048a71c / FUN_00493430)
        public const int NativeCardRecordBytes = 0x1EE;        // 494 bytes
        public const int NativeMyCardFileBytes = 0x7000;       // 28,672 bytes
        public const int NativeMyCardPhotoOffset = 0x1000;
        public const int NativeBinderPhotoRegionOffset = 0x19000;
        public const int NativePhotoSlotStride = 0x6000;
        public const int NativePhotoMaxJpegBytes = 0x5000;

        [Serializable]
        private sealed class StoreManifest
        {
            public int Version = 1;
            public ulong CollectedPrefectureMask;
            public int ExchangeCount;
            public Dictionary<string, LovePlusMeishiCard> SelfCards = new Dictionary<string, LovePlusMeishiCard>(StringComparer.Ordinal);
            public List<LovePlusMeishiCard> FriendBinder = new List<LovePlusMeishiCard>();
        }

        private readonly string rootDirectory;
        private readonly string photoDirectory;
        private readonly string manifestPath;
        private StoreManifest manifest;

        public LovePlusMeishiStore(string persistentDataRoot)
        {
            if (string.IsNullOrWhiteSpace(persistentDataRoot))
                throw new ArgumentException("Persistent root is empty.", nameof(persistentDataRoot));
            rootDirectory = Path.Combine(persistentDataRoot, "meishi");
            photoDirectory = Path.Combine(rootDirectory, "photos");
            manifestPath = Path.Combine(rootDirectory, "meishi-binder.json");
            LoadOrCreateManifest();
        }

        public string RootDirectory => rootDirectory;
        public ulong CollectedPrefectureMask => manifest.CollectedPrefectureMask & All47PrefecturesMask;
        public int ExchangeCount => manifest.ExchangeCount;

        public int CollectedPrefectureCount
        {
            get
            {
                var mask = CollectedPrefectureMask;
                var count = 0;
                for (var i = 0; i < PrefectureCount; i++)
                    if (((mask >> i) & 1UL) != 0) count++;
                return count;
            }
        }

        public bool IsPrefectureCollected(int prefectureIndex) =>
            prefectureIndex >= 0 && prefectureIndex < PrefectureCount &&
            ((CollectedPrefectureMask >> prefectureIndex) & 1UL) != 0;

        public LovePlusMeishiCard GetSelfCard(string slotId)
        {
            if (string.IsNullOrWhiteSpace(slotId)) return null;
            return manifest.SelfCards.TryGetValue(slotId, out var card) ? card?.Clone() : null;
        }

        public IReadOnlyList<LovePlusMeishiCard> GetFriendBinder() =>
            manifest.FriendBinder.Select(c => c.Clone()).ToArray();

        public LovePlusMeishiCard SaveSelfCard(string slotId, LovePlusMeishiCard card, byte[] attachedPhotoBytes = null)
        {
            if (string.IsNullOrWhiteSpace(slotId))
                throw new ArgumentException("Slot ID is required.", nameof(slotId));
            if (card == null)
                throw new ArgumentNullException(nameof(card));

            var normalized = card.Clone();
            normalized.UpdatedAtUtc = DateTime.UtcNow.ToString("O");
            if (attachedPhotoBytes != null && attachedPhotoBytes.Length > 0)
            {
                Directory.CreateDirectory(photoDirectory);
                var ext = attachedPhotoBytes.Length >= 4 && attachedPhotoBytes[0] == 0x89 ? ".png" : ".jpg";
                normalized.AttachedPhotoFileName = $"self_{slotId}{ext}";
                File.WriteAllBytes(Path.Combine(photoDirectory, normalized.AttachedPhotoFileName), attachedPhotoBytes);
                normalized.HasAttachedPhoto = true;
            }
            else if (!normalized.HasAttachedPhoto)
            {
                TryDeletePhoto(normalized.AttachedPhotoFileName);
                normalized.AttachedPhotoFileName = string.Empty;
            }
            normalized.InlinePhotoBase64 = null;
            manifest.SelfCards[slotId] = normalized;
            SaveManifest();
            return normalized.Clone();
        }

        public LovePlusMeishiCard AddOrReceiveFriendCard(
            LovePlusMeishiCard card,
            byte[] attachedPhotoBytes = null,
            bool incrementExchangeCount = true)
        {
            if (card == null) throw new ArgumentNullException(nameof(card));
            var normalized = card.Clone();
            if (string.IsNullOrWhiteSpace(normalized.CardUid))
                normalized.CardUid = Guid.NewGuid().ToString("N");

            // Enforce 200-card binder cap by evicting oldest unlocked card when full (matching original LP_NET_CARD).
            var existingIdx = manifest.FriendBinder.FindIndex(c =>
                string.Equals(c.CardUid, normalized.CardUid, StringComparison.Ordinal));
            if (existingIdx < 0 && manifest.FriendBinder.Count >= MaxBinderCards)
            {
                var unlockedIdx = manifest.FriendBinder.FindIndex(c => !c.IsLocked);
                if (unlockedIdx < 0)
                    throw new InvalidOperationException($"名片夹已满（{MaxBinderCards} 张）且无未锁定名片可替换。");
                TryDeletePhoto(manifest.FriendBinder[unlockedIdx].AttachedPhotoFileName);
                manifest.FriendBinder.RemoveAt(unlockedIdx);
            }

            if (attachedPhotoBytes != null && attachedPhotoBytes.Length > 0)
            {
                Directory.CreateDirectory(photoDirectory);
                var ext = attachedPhotoBytes.Length >= 4 && attachedPhotoBytes[0] == 0x89 ? ".png" : ".jpg";
                normalized.AttachedPhotoFileName = $"friend_{normalized.CardUid}{ext}";
                File.WriteAllBytes(Path.Combine(photoDirectory, normalized.AttachedPhotoFileName), attachedPhotoBytes);
                normalized.HasAttachedPhoto = true;
            }
            normalized.InlinePhotoBase64 = null;

            if (existingIdx >= 0)
                manifest.FriendBinder[existingIdx] = normalized;
            else
                manifest.FriendBinder.Add(normalized);

            // Credit friend card's prefecture toward 47-prefecture collection (FUN_004ac898)
            if (normalized.PrefectureIndex < PrefectureCount)
                manifest.CollectedPrefectureMask |= 1UL << normalized.PrefectureIndex;
            if (incrementExchangeCount)
                manifest.ExchangeCount++;

            SaveManifest();
            return normalized.Clone();
        }

        public bool ToggleFriendCardLock(string cardUid, out bool newLockedState)
        {
            newLockedState = false;
            var card = manifest.FriendBinder.FirstOrDefault(c =>
                string.Equals(c.CardUid, cardUid, StringComparison.Ordinal));
            if (card == null) return false;
            if (!card.IsLocked && manifest.FriendBinder.Count(c => c.IsLocked) >= MaxLockedBinderCards)
                throw new InvalidOperationException($"最多只能锁定 {MaxLockedBinderCards} 张好友名片。");
            card.IsLocked = !card.IsLocked;
            newLockedState = card.IsLocked;
            SaveManifest();
            return true;
        }

        public bool DeleteFriendCard(string cardUid)
        {
            var card = manifest.FriendBinder.FirstOrDefault(c =>
                string.Equals(c.CardUid, cardUid, StringComparison.Ordinal));
            if (card == null || card.IsLocked)
                return false;
            manifest.FriendBinder.Remove(card);
            TryDeletePhoto(card.AttachedPhotoFileName);
            SaveManifest();
            return true;
        }

        public byte[] ReadAttachedPhotoBytes(LovePlusMeishiCard card)
        {
            if (card == null || !card.HasAttachedPhoto) return null;
            if (!string.IsNullOrWhiteSpace(card.InlinePhotoBase64))
                return Convert.FromBase64String(card.InlinePhotoBase64);
            if (string.IsNullOrWhiteSpace(card.AttachedPhotoFileName)) return null;
            var path = Path.Combine(photoDirectory, Path.GetFileName(card.AttachedPhotoFileName));
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        /// <summary>
        /// Synchronizes collected prefectures & exchange milestones into a slot's ScenarioGameState SpecialItem bank:
        /// - SpecialItem 82..128: each of the 47 prefectures (FUN_004ac898)
        /// - SpecialItem 129: all 47 prefectures ("I Love 日本！", FUN_004ac898)
        /// - SpecialItem 130..132: 100 / 200 / 300 card exchanges (FUN_004addc4).
        /// </summary>
        public int[] SyncSpecialItems(ScenarioGameState state)
        {
            if (state == null) return Array.Empty<int>();
            var special = new LovePlusLoverSpecialItemState(state);
            if (!special.IsAvailable) return Array.Empty<int>();

            var granted = new List<int>();
            void TryGrant(uint item)
            {
                if (special.TryOwns(item, out var owned) && !owned)
                {
                    special.Acquire(item);
                    granted.Add((int)item);
                }
            }

            var mask = CollectedPrefectureMask;
            for (var pref = 0; pref < PrefectureCount; pref++)
            {
                if (((mask >> pref) & 1UL) != 0)
                    TryGrant(LovePlusMeishiCatalog.FirstPrefectureSpecialItem + (uint)pref);
            }
            if (mask == All47PrefecturesMask)
                TryGrant(LovePlusMeishiCatalog.AllPrefecturesSpecialItem);

            if (manifest.ExchangeCount >= 100) TryGrant(LovePlusMeishiCatalog.StreetPass100SpecialItem);
            if (manifest.ExchangeCount >= 200) TryGrant(LovePlusMeishiCatalog.StreetPass200SpecialItem);
            if (manifest.ExchangeCount >= 300) TryGrant(LovePlusMeishiCatalog.StreetPass300SpecialItem);

            return granted.ToArray();
        }

        public byte[] ExportCardPackageBytes(LovePlusMeishiCard card, bool includeAttachedPhoto = true)
        {
            if (card == null) throw new ArgumentNullException(nameof(card));
            var clone = card.Clone();
            if (includeAttachedPhoto && clone.HasAttachedPhoto)
            {
                var photo = ReadAttachedPhotoBytes(clone);
                if (photo != null && photo.Length > 0)
                    clone.InlinePhotoBase64 = Convert.ToBase64String(photo);
            }
            else
            {
                clone.InlinePhotoBase64 = null;
                if (!includeAttachedPhoto) clone.HasAttachedPhoto = false;
            }
            var utf8 = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(clone));
            using var output = new MemoryStream();
            using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
                gzip.Write(utf8, 0, utf8.Length);
            return output.ToArray();
        }

        public string ExportShareCode(LovePlusMeishiCard card) =>
            ShareCodePrefix + Convert.ToBase64String(ExportCardPackageBytes(card, includeAttachedPhoto: false));

        public LovePlusMeishiCard ImportCardFromShareCode(string shareCode)
        {
            if (string.IsNullOrWhiteSpace(shareCode))
                throw new ArgumentException("名片分享码为空。", nameof(shareCode));
            var trimmed = shareCode.Trim();
            if (trimmed.StartsWith(ShareCodePrefix, StringComparison.OrdinalIgnoreCase))
                trimmed = trimmed.Substring(ShareCodePrefix.Length).Trim();
            var bytes = Convert.FromBase64String(trimmed);
            return ImportCardFromPackageBytes(bytes);
        }

        public LovePlusMeishiCard ImportCardFromPackageBytes(byte[] packageBytes)
        {
            if (packageBytes == null || packageBytes.Length == 0)
                throw new ArgumentException("名片文件为空。", nameof(packageBytes));
            string json;
            if (packageBytes.Length >= 2 && packageBytes[0] == 0x1F && packageBytes[1] == 0x8B)
            {
                using var ms = new MemoryStream(packageBytes);
                using var gz = new GZipStream(ms, CompressionMode.Decompress);
                using var sr = new StreamReader(gz, Encoding.UTF8);
                json = sr.ReadToEnd();
            }
            else
            {
                json = Encoding.UTF8.GetString(packageBytes);
            }

            var parsed = JsonConvert.DeserializeObject<LovePlusMeishiCard>(json) ??
                throw new FormatException("名片数据解析失败。");
            byte[] photoBytes = null;
            if (!string.IsNullOrWhiteSpace(parsed.InlinePhotoBase64))
                photoBytes = Convert.FromBase64String(parsed.InlinePhotoBase64);
            parsed.InlinePhotoBase64 = null;
            if (string.IsNullOrWhiteSpace(parsed.CardUid))
                parsed.CardUid = Guid.NewGuid().ToString("N");
            return AddOrReceiveFriendCard(parsed, photoBytes, incrementExchangeCount: true);
        }

        /// <summary>
        /// Read-only importer for 3DS SD ExtData Meishi files:
        /// - LP_NET_MY_CARD / NLPPARC_02_03_00..02 (0x7000 B: 0x1EE self card + 0x1000 photo)
        /// - LP_NET_CARD / NLPPARC_01_04_00 (0x4C9000 B: 200 x 0x1EE friend cards + 200 x 0x6000 photos).
        /// </summary>
        public bool TryImport3dsExtData(
            string sourcePath,
            string targetSelfSlotId,
            out int importedSelfCards,
            out int importedFriendCards,
            out string message)
        {
            importedSelfCards = 0;
            importedFriendCards = 0;
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                message = "未指定 3DS ExtData 路径。";
                return false;
            }

            var files = File.Exists(sourcePath)
                ? new[] { sourcePath }
                : Directory.Exists(sourcePath)
                    ? Directory.GetFiles(sourcePath, "*", SearchOption.AllDirectories)
                    : Array.Empty<string>();
            if (files.Length == 0)
            {
                message = "指定的 3DS ExtData 路径不存在。";
                return false;
            }

            foreach (var file in files)
            {
                var upper = file.Replace('\\', '/').ToUpperInvariant();
                var len = new FileInfo(file).Length;
                if (upper.Contains("LP_NET_MY_CARD") || len == NativeMyCardFileBytes)
                {
                    var bytes = File.ReadAllBytes(file);
                    if (bytes.Length >= 4 + NativeCardRecordBytes && BitConverter.ToUInt32(bytes, 0) == 1)
                    {
                        var card = ParseNativeCardRecord(bytes, 4, ReadNativePhotoSlot(bytes, NativeMyCardPhotoOffset), out var photo);
                        if (card != null)
                        {
                            var slot = !string.IsNullOrWhiteSpace(targetSelfSlotId)
                                ? targetSelfSlotId
                                : ResolveMyCardSlotName(file, importedSelfCards);
                            SaveSelfCard(slot, card, photo);
                            importedSelfCards++;
                        }
                    }
                }
                else if (upper.Contains("LP_NET_CARD") || len >= 4 + MaxBinderCards * NativeCardRecordBytes)
                {
                    var bytes = File.ReadAllBytes(file);
                    if (bytes.Length >= 4 + MaxBinderCards * NativeCardRecordBytes && BitConverter.ToUInt32(bytes, 0) == 1)
                    {
                        for (var i = 0; i < MaxBinderCards; i++)
                        {
                            var recOff = 4 + i * NativeCardRecordBytes;
                            var photoOff = NativeBinderPhotoRegionOffset + i * NativePhotoSlotStride;
                            var rawPhoto = photoOff + 8 <= bytes.Length ? ReadNativePhotoSlot(bytes, photoOff) : null;
                            var card = ParseNativeCardRecord(bytes, recOff, rawPhoto, out var photo);
                            if (card != null)
                            {
                                AddOrReceiveFriendCard(card, photo, incrementExchangeCount: true);
                                importedFriendCards++;
                            }
                        }
                    }
                }
            }

            if (importedSelfCards == 0 && importedFriendCards == 0)
            {
                message = "未在该路径中发现有效的 3DS 名片数据（LP_NET_MY_CARD / LP_NET_CARD）。";
                return false;
            }

            message = $"已只读导入 {importedSelfCards} 张自用名片、{importedFriendCards} 张好友名片（已收集 {CollectedPrefectureCount}/47 都道府县）。";
            return true;
        }

        public static LovePlusMeishiCard ParseNativeCardRecord(
            byte[] buffer,
            int offset,
            byte[] candidatePhotoJpeg,
            out byte[] resolvedPhoto)
        {
            resolvedPhoto = null;
            if (buffer == null || offset < 0 || offset + NativeCardRecordBytes > buffer.Length)
                return null;

            var cardId = BitConverter.ToInt32(buffer, offset);
            if (cardId < 0)
                return null;

            var flags = BitConverter.ToUInt16(buffer, offset + 0x0E);
            var family = DecodeUtf8NullTerminated(buffer, offset + 0x10, 0x22);
            var given = DecodeUtf8NullTerminated(buffer, offset + 0x32, 0x22);
            var handle = DecodeUtf8NullTerminated(buffer, offset + 0x54, 0x22);
            var girlId = Math.Clamp((int)buffer[offset + 0x78], 0, 2);
            var blood = (byte)Math.Clamp((int)buffer[offset + 0x79], 0, 3);
            var birthMonth = (byte)Math.Clamp((int)buffer[offset + 0x7A], 1, 12);
            var birthDay = (byte)Math.Clamp((int)buffer[offset + 0x7B], 1, 31);
            var pref = (byte)Math.Clamp((int)buffer[offset + 0x7C], 0, 46);
            var titleRank = buffer[offset + 0x7D];
            var relDays = BitConverter.ToUInt32(buffer, offset + 0x7F);
            var mountId = BitConverter.ToUInt16(buffer, offset + 0x85);
            if (mountId == 0) mountId = 1;
            var hasPhotoFlag = buffer[offset + 0x87] != 0;

            var stickerCount = Math.Clamp((int)buffer[offset + 0x19B], 0, MaxStickersPerCard);
            var stickers = new List<LovePlusMeishiPlacedSticker>(stickerCount);
            for (var s = 0; s < stickerCount; s++)
            {
                var sOff = offset + 0x88 + s * 11;
                var sealId = BitConverter.ToUInt16(buffer, sOff);
                var posX = ReadStickerCoord(buffer, sOff + 2);
                var posY = ReadStickerCoord(buffer, sOff + 6);
                var scaleByte = buffer[sOff + 10];
                var scalePct = scaleByte switch
                {
                    50 or 75 or 100 => (int)scaleByte,
                    0 => 100,
                    1 => 75,
                    _ => 50,
                };
                stickers.Add(new LovePlusMeishiPlacedSticker
                {
                    SealKey = sealId,
                    PosX = posX,
                    PosY = posY,
                    ScalePercent = scalePct,
                });
            }

            var intro = DecodeUtf8NullTerminated(buffer, offset + 0x19C, 0x42);
            var stats = new uint[4];
            for (var k = 0; k < 4; k++)
                stats[k] = BitConverter.ToUInt32(buffer, offset + 0x1DE + k * 4);

            if (hasPhotoFlag && candidatePhotoJpeg != null && candidatePhotoJpeg.Length > 4)
                resolvedPhoto = candidatePhotoJpeg;

            return new LovePlusMeishiCard
            {
                CardUid = $"3ds_{cardId}_{BitConverter.ToUInt64(buffer, offset + 0x06):x16}",
                NativeCardId = cardId,
                UseHandleName = (flags & 1) != 0,
                FamilyName = string.IsNullOrWhiteSpace(family) ? "カレシ" : family,
                GivenName = given,
                HandleName = string.IsNullOrWhiteSpace(handle) ? family : handle,
                GirlId = girlId,
                BloodType = blood,
                BirthMonth = birthMonth,
                BirthDay = birthDay,
                PrefectureIndex = pref,
                TitleRank = titleRank,
                RelationshipDays = relDays,
                MountNumber = (ushort)Math.Clamp((int)mountId, 1, LovePlusMeishiCatalog.GetTotalMountCount(girlId)),
                HasAttachedPhoto = resolvedPhoto != null,
                SelfIntroduction = intro,
                BackStats = stats,
                PlacedStickers = stickers,
            };
        }

        private static float ReadStickerCoord(byte[] buffer, int offset)
        {
            var asFloat = BitConverter.ToSingle(buffer, offset);
            if (float.IsFinite(asFloat) && Math.Abs(asFloat) <= 400f && (asFloat == 0f || Math.Abs(asFloat) >= 0.01f))
                return Math.Clamp(asFloat, -195f, 195f);
            var asInt = BitConverter.ToInt32(buffer, offset);
            return Math.Clamp(asInt, -195, 195);
        }

        private static byte[] ReadNativePhotoSlot(byte[] buffer, int offset)
        {
            if (offset + 8 > buffer.Length) return null;
            var ver = BitConverter.ToUInt32(buffer, offset);
            if (ver != 1) return null;
            var maxSearch = Math.Min(NativePhotoMaxJpegBytes, buffer.Length - (offset + 4));
            if (maxSearch < 16) return null;
            // Locate SOI (FF D8) and EOI (FF D9) inside the 0x5000 JPEG slot.
            var start = -1;
            for (var i = 0; i < Math.Min(64, maxSearch - 2); i++)
            {
                if (buffer[offset + 4 + i] == 0xFF && buffer[offset + 4 + i + 1] == 0xD8)
                {
                    start = offset + 4 + i;
                    break;
                }
            }
            if (start < 0) return null;
            var end = -1;
            for (var i = start + 2; i < offset + 4 + maxSearch - 1; i++)
            {
                if (buffer[i] == 0xFF && buffer[i + 1] == 0xD9)
                    end = i + 2;
            }
            if (end <= start) return null;
            var jpeg = new byte[end - start];
            Buffer.BlockCopy(buffer, start, jpeg, 0, jpeg.Length);
            return jpeg;
        }

        private static string ResolveMyCardSlotName(string filePath, int fallbackIndex)
        {
            var name = Path.GetFileNameWithoutExtension(filePath);
            if (name.EndsWith("_01", StringComparison.Ordinal)) return "save02";
            if (name.EndsWith("_02", StringComparison.Ordinal)) return "save03";
            if (name.EndsWith("_00", StringComparison.Ordinal)) return "save01";
            return $"save{Math.Clamp(fallbackIndex + 1, 1, LovePlusJsonSaveStore.StorySlotCount):00}";
        }

        private static string DecodeUtf8NullTerminated(byte[] buffer, int offset, int maxLen)
        {
            if (offset < 0 || offset >= buffer.Length) return string.Empty;
            var len = Math.Min(maxLen, buffer.Length - offset);
            var zero = Array.IndexOf(buffer, (byte)0, offset, len);
            var actual = zero >= 0 ? zero - offset : len;
            return actual <= 0 ? string.Empty : Encoding.UTF8.GetString(buffer, offset, actual).Trim('\0', ' ');
        }

        private void TryDeletePhoto(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return;
            var path = Path.Combine(photoDirectory, Path.GetFileName(fileName));
            if (File.Exists(path))
                File.Delete(path);
        }

        private void LoadOrCreateManifest()
        {
            if (File.Exists(manifestPath))
            {
                try
                {
                    var loaded = JsonConvert.DeserializeObject<StoreManifest>(File.ReadAllText(manifestPath, Encoding.UTF8));
                    if (loaded != null)
                    {
                        loaded.SelfCards ??= new Dictionary<string, LovePlusMeishiCard>(StringComparer.Ordinal);
                        loaded.FriendBinder ??= new List<LovePlusMeishiCard>();
                        manifest = loaded;
                        return;
                    }
                }
                catch
                {
                    // Fall back to empty manifest if corrupted.
                }
            }
            manifest = new StoreManifest();
        }

        private void SaveManifest()
        {
            Directory.CreateDirectory(rootDirectory);
            var tmp = manifestPath + ".tmp";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(manifest, Formatting.Indented), Encoding.UTF8);
            if (File.Exists(manifestPath))
                File.Delete(manifestPath);
            File.Move(tmp, manifestPath);
        }
    }
}
