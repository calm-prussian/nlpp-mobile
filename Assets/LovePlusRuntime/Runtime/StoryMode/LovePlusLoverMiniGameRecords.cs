using System;
using System.Collections.Generic;
using System.Text;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Per-save-slot Segment 23 (0x152 bytes) minigame records owner (49bf14..49c348).
    /// Persists all three arcade games' play/clear counts, unlock masks, best records,
    /// PazzleDama Top-5 leaderboard, and TwinBee+ / Yie Ar KUNG-FU+ Top-9 leaderboards
    /// inside ScenarioGameState so all 6 slots and local ZIP backups remain isolated.
    /// </summary>
    public sealed class LovePlusLoverMiniGameRecords
    {
        public const uint AvailabilityKey = 0x4C4D4700u; // "LMG\0"

        // Kind 0: PazzleDama (+0x04..+0x83)
        public const uint PazzleClearCountKey = AvailabilityKey + 1;
        public const uint PazzleMaxChainKey = AvailabilityKey + 2;
        public const uint PazzleUnlockFlagsKey = AvailabilityKey + 3;
        public const uint PazzleWirelessCountKey = AvailabilityKey + 4;
        public const uint PazzleBestInitialsKey = AvailabilityKey + 5;
        public const uint PazzleBestStageKey = AvailabilityKey + 6;
        public const uint PazzleBestScoreKey = AvailabilityKey + 7;
        public const uint PazzleBestCharaKey = AvailabilityKey + 8;
        public const uint PazzleVsWinCountKey = AvailabilityKey + 9;
        public const uint PazzleVsLoseCountKey = AvailabilityKey + 10;
        public const uint PazzleTop5BaseKey = AvailabilityKey + 16; // 5 * 4 u32 = 20 keys (16..35)

        // Kind 1: TwinBee+ (+0x84..+0xe7)
        public const uint TwinClearCountKey = AvailabilityKey + 40;
        public const uint TwinHighScoreKey = AvailabilityKey + 41;
        public const uint TwinTop9BaseKey = AvailabilityKey + 48; // 10 * 2 u32 = 20 keys (48..67)

        // Kind 2: Yie Ar KUNG-FU+ (+0xe8..+0x14b)
        public const uint KungClearCountKey = AvailabilityKey + 72;
        public const uint KungSyaorinFlagsKey = AvailabilityKey + 73;
        public const uint KungHighScoreKey = AvailabilityKey + 74;
        public const uint KungTop9BaseKey = AvailabilityKey + 80; // 10 * 2 u32 = 20 keys (80..99)
        public const uint PendingTitleNoticeMaskKey = AvailabilityKey + 100; // Transient bitmask for titles 60..67

        // PazzleDama unlock bitmask (+0x10 / pazzle+0x1d0)
        public const uint PazzleFlagResultSeen = 0x01u;
        public const uint PazzleFlagEasyCleared = 0x02u;
        public const uint PazzleFlagHardCleared = 0x04u;
        public const uint PazzleFlagShioriUnlocked = 0x08u;
        public const uint PazzleFlagPastelUnlocked = 0x10u;

        public readonly struct PazzleRankEntry
        {
            public string Initials { get; }
            public int Stage { get; }
            public int Score { get; }
            public int Chara { get; }
            public bool Hard => (Stage & 0x100) != 0;
            public int StageNumber => Stage & 0xff;

            public PazzleRankEntry(string initials, int stage, int score, int chara)
            {
                Initials = NormalizeInitials(initials);
                Stage = Math.Max(0, stage);
                Score = Math.Max(0, score);
                Chara = Math.Max(0, chara);
            }
        }

        public readonly struct ArcadeRankEntry
        {
            public string Initials { get; }
            public int Score { get; }

            public ArcadeRankEntry(string initials, int score)
            {
                Initials = NormalizeInitials(initials);
                Score = Math.Max(0, score);
            }
        }

        private static readonly (string Initials, int Stage, int Score, int Chara)[] DefaultPazzleTop5 =
        {
            ("KON", 5, 2865, 0),
            ("ONA", 4, 2292, 1),
            ("NAM", 3, 1719, 2),
            ("AMI", 2, 1146, 3),
            ("MIK", 1, 573, 4)
        };

        private readonly ScenarioGameState state;

        public LovePlusLoverMiniGameRecords(ScenarioGameState state)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
        }

        public bool IsAvailable => state.ReadNativeValue(AvailabilityKey) == 1u;

        public void InitializeNewSave()
        {
            if (IsAvailable) return;
            WriteDefaults();
        }

        public void EnsureInitialized()
        {
            if (!IsAvailable) WriteDefaults();
        }

        private void WriteDefaults()
        {
            state.WriteNativeValue(PazzleClearCountKey, 0u);
            state.WriteNativeValue(PazzleMaxChainKey, 0u);
            state.WriteNativeValue(PazzleUnlockFlagsKey, 0u);
            state.WriteNativeValue(PazzleWirelessCountKey, 0u);
            state.WriteNativeValue(PazzleVsWinCountKey, 0u);
            state.WriteNativeValue(PazzleVsLoseCountKey, 0u);
            WritePazzleEntry(PazzleBestInitialsKey, new PazzleRankEntry("KON", 5, 2865, 0));
            for (var i = 0; i < 5; i++)
            {
                var d = DefaultPazzleTop5[i];
                WritePazzleEntry(PazzleTop5BaseKey + (uint)(i * 4), new PazzleRankEntry(d.Initials, d.Stage, d.Score, d.Chara));
            }

            state.WriteNativeValue(TwinClearCountKey, 0u);
            state.WriteNativeValue(TwinHighScoreKey, 10000u);
            for (var i = 0; i < 10; i++)
                WriteArcadeEntry(TwinTop9BaseKey + (uint)(i * 2), new ArcadeRankEntry("AAA", (10 - i) * 1000));

            state.WriteNativeValue(KungClearCountKey, 0u);
            state.WriteNativeValue(KungSyaorinFlagsKey, 0u);
            state.WriteNativeValue(KungHighScoreKey, 10000u);
            for (var i = 0; i < 10; i++)
                WriteArcadeEntry(KungTop9BaseKey + (uint)(i * 2), new ArcadeRankEntry("AAA", (10 - i) * 1000));

            state.WriteNativeValue(AvailabilityKey, 1u);
        }

        public void RestoreImportedSection23(ReadOnlySpan<byte> sec23)
        {
            if (sec23.Length < 0x14c || ReadU32(sec23, 0) != 1u) return;

            state.WriteNativeValue(PazzleClearCountKey, ReadU32(sec23, 0x008));
            state.WriteNativeValue(PazzleMaxChainKey, ReadU32(sec23, 0x00c));
            state.WriteNativeValue(PazzleUnlockFlagsKey, ReadU32(sec23, 0x010));
            state.WriteNativeValue(PazzleWirelessCountKey, ReadU32(sec23, 0x018));
            state.WriteNativeValue(PazzleVsWinCountKey, ReadU32(sec23, 0x01c));
            state.WriteNativeValue(PazzleVsLoseCountKey, ReadU32(sec23, 0x020));
            WritePazzleEntry(PazzleBestInitialsKey, ReadBinaryPazzleEntry(sec23, 0x024));
            for (var i = 0; i < 5; i++)
                WritePazzleEntry(PazzleTop5BaseKey + (uint)(i * 4), ReadBinaryPazzleEntry(sec23, 0x034 + i * 16));

            state.WriteNativeValue(TwinClearCountKey, ReadU32(sec23, 0x088));
            state.WriteNativeValue(TwinHighScoreKey, ReadU32(sec23, 0x094));
            for (var i = 0; i < 10; i++)
                WriteArcadeEntry(TwinTop9BaseKey + (uint)(i * 2), ReadBinaryArcadeEntry(sec23, 0x098 + i * 8));

            state.WriteNativeValue(KungClearCountKey, ReadU32(sec23, 0x0ec));
            state.WriteNativeValue(KungSyaorinFlagsKey, ReadU32(sec23, 0x0f0));
            state.WriteNativeValue(KungHighScoreKey, ReadU32(sec23, 0x0f8));
            for (var i = 0; i < 10; i++)
                WriteArcadeEntry(KungTop9BaseKey + (uint)(i * 2), ReadBinaryArcadeEntry(sec23, 0x0fc + i * 8));

            state.WriteNativeValue(AvailabilityKey, 1u);
        }

        public uint PazzleClearCount { get { EnsureInitialized(); return state.ReadNativeValue(PazzleClearCountKey); } }
        public uint PazzleMaxChain { get { EnsureInitialized(); return state.ReadNativeValue(PazzleMaxChainKey); } }
        public uint PazzleUnlockFlags { get { EnsureInitialized(); return state.ReadNativeValue(PazzleUnlockFlagsKey); } }
        public uint PazzleVsPlayCount { get { EnsureInitialized(); return state.ReadNativeValue(PazzleWirelessCountKey); } }
        public uint PazzleVsWinCount { get { EnsureInitialized(); return state.ReadNativeValue(PazzleVsWinCountKey); } }
        public uint PazzleVsLoseCount { get { EnsureInitialized(); return state.ReadNativeValue(PazzleVsLoseCountKey); } }
        public int PazzleHighScore { get { EnsureInitialized(); return (int)Math.Min(int.MaxValue, state.ReadNativeValue(PazzleBestScoreKey)); } }
        public uint TwinClearCount { get { EnsureInitialized(); return state.ReadNativeValue(TwinClearCountKey); } }
        public int TwinHighScore { get { EnsureInitialized(); return (int)Math.Min(int.MaxValue, state.ReadNativeValue(TwinHighScoreKey)); } }
        public uint KungClearCount { get { EnsureInitialized(); return state.ReadNativeValue(KungClearCountKey); } }
        public bool KungSyaorinDefeated { get { EnsureInitialized(); return (state.ReadNativeValue(KungSyaorinFlagsKey) & 1u) != 0; } }
        public int KungHighScore { get { EnsureInitialized(); return (int)Math.Min(int.MaxValue, state.ReadNativeValue(KungHighScoreKey)); } }

        public PazzleRankEntry[] ReadPazzleTop5()
        {
            EnsureInitialized();
            var list = new PazzleRankEntry[5];
            for (var i = 0; i < 5; i++)
                list[i] = ReadPazzleEntry(PazzleTop5BaseKey + (uint)(i * 4));
            return list;
        }

        public ArcadeRankEntry[] ReadTwinTop9()
        {
            EnsureInitialized();
            var list = new ArcadeRankEntry[9];
            for (var i = 0; i < 9; i++)
                list[i] = ReadArcadeEntry(TwinTop9BaseKey + (uint)(i * 2));
            return list;
        }

        public ArcadeRankEntry[] ReadKungTop9()
        {
            EnsureInitialized();
            var list = new ArcadeRankEntry[9];
            for (var i = 0; i < 9; i++)
                list[i] = ReadArcadeEntry(KungTop9BaseKey + (uint)(i * 2));
            return list;
        }

        public int RecordPazzleSession(bool solo, bool hard, bool cancelled, bool cleared,
            int finalStage, int score, int maxChain, int chara, bool shioriDefeated, bool pastelDefeated,
            string initials = "YOU")
        {
            EnsureInitialized();
            new LovePlusLoverStatisticsState(state).TryCompleteMiniGame(0, cancelled);

            if ((uint)maxChain > state.ReadNativeValue(PazzleMaxChainKey))
                state.WriteNativeValue(PazzleMaxChainKey, (uint)Math.Max(0, maxChain));

            var flags = state.ReadNativeValue(PazzleUnlockFlagsKey);
            if (!cancelled)
            {
                flags |= PazzleFlagResultSeen;
                if (solo && cleared)
                {
                    var clears = state.ReadNativeValue(PazzleClearCountKey);
                    if (clears < 0x7fffffffu) state.WriteNativeValue(PazzleClearCountKey, clears + 1u);
                    flags |= hard ? PazzleFlagHardCleared : PazzleFlagEasyCleared;
                }
                else if (!solo)
                {
                    var vsPlays = state.ReadNativeValue(PazzleWirelessCountKey);
                    if (vsPlays < 0x7fffffffu) state.WriteNativeValue(PazzleWirelessCountKey, vsPlays + 1u);
                    var vsOutcomeKey = cleared ? PazzleVsWinCountKey : PazzleVsLoseCountKey;
                    var vsOutcomeCount = state.ReadNativeValue(vsOutcomeKey);
                    if (vsOutcomeCount < 0x7fffffffu) state.WriteNativeValue(vsOutcomeKey, vsOutcomeCount + 1u);
                }
                if (shioriDefeated) flags |= PazzleFlagShioriUnlocked;
                if (pastelDefeated) flags |= PazzleFlagPastelUnlocked;
                state.WriteNativeValue(PazzleUnlockFlagsKey, flags);
            }

            var stageToken = Math.Max(1, finalStage) | (hard ? 0x100 : 0);
            var candidate = new PazzleRankEntry(initials, stageToken, Math.Max(0, score), chara);
            if ((uint)candidate.Score > state.ReadNativeValue(PazzleBestScoreKey))
                WritePazzleEntry(PazzleBestInitialsKey, candidate);

            var rank = 0;
            if (!cancelled && solo)
            {
                var board = ReadPazzleTop5();
                for (var i = 0; i < board.Length; i++)
                {
                    if (candidate.Score < board[i].Score) continue;
                    for (var j = board.Length - 1; j > i; j--) board[j] = board[j - 1];
                    board[i] = candidate;
                    rank = i + 1;
                    break;
                }
                if (rank > 0)
                    for (var i = 0; i < board.Length; i++)
                        WritePazzleEntry(PazzleTop5BaseKey + (uint)(i * 4), board[i]);
            }

            SyncSpecialItems(new LovePlusLoverSpecialItemState(state));
            return rank;
        }

        public int RecordTwinBeeSession(bool cancelled, bool cleared, int teamScore, string initials = "YOU")
        {
            EnsureInitialized();
            new LovePlusLoverStatisticsState(state).TryCompleteMiniGame(1, cancelled);

            var cleanScore = Math.Max(0, teamScore);
            if ((uint)cleanScore > state.ReadNativeValue(TwinHighScoreKey))
                state.WriteNativeValue(TwinHighScoreKey, (uint)cleanScore);

            if (!cancelled && cleared)
            {
                var clears = state.ReadNativeValue(TwinClearCountKey);
                if (clears < 0x7fffffffu) state.WriteNativeValue(TwinClearCountKey, clears + 1u);
            }

            var rank = cancelled ? 0 : InsertArcadeTop9(TwinTop9BaseKey, new ArcadeRankEntry(initials, cleanScore));
            SyncSpecialItems(new LovePlusLoverSpecialItemState(state));
            return rank;
        }

        public int RecordKungFuSession(bool cancelled, bool cleared, bool syaorinDefeated, int score, string initials = "YOU")
        {
            EnsureInitialized();
            new LovePlusLoverStatisticsState(state).TryCompleteMiniGame(2, cancelled);

            var cleanScore = Math.Max(0, score);
            if ((uint)cleanScore > state.ReadNativeValue(KungHighScoreKey))
                state.WriteNativeValue(KungHighScoreKey, (uint)cleanScore);

            if (!cancelled && cleared)
            {
                var clears = state.ReadNativeValue(KungClearCountKey);
                if (clears < 0x7fffffffu) state.WriteNativeValue(KungClearCountKey, clears + 1u);
            }
            if (!cancelled && syaorinDefeated)
                state.WriteNativeValue(KungSyaorinFlagsKey, state.ReadNativeValue(KungSyaorinFlagsKey) | 1u);

            var rank = cancelled ? 0 : InsertArcadeTop9(KungTop9BaseKey, new ArcadeRankEntry(initials, cleanScore));
            SyncSpecialItems(new LovePlusLoverSpecialItemState(state));
            return rank;
        }

        public void UpdateTopRankInitials(int kind, int rank, string initials)
        {
            if (rank <= 0) return;
            EnsureInitialized();
            var packed = PackInitials(initials);
            if (kind == 0 && rank <= 5)
            {
                var baseKey = PazzleTop5BaseKey + (uint)((rank - 1) * 4);
                state.WriteNativeValue(baseKey, packed);
                if (rank == 1) state.WriteNativeValue(PazzleBestInitialsKey, packed);
            }
            else if (kind == 1 && rank <= 9)
            {
                state.WriteNativeValue(TwinTop9BaseKey + (uint)((rank - 1) * 2), packed);
            }
            else if (kind == 2 && rank <= 9)
            {
                state.WriteNativeValue(KungTop9BaseKey + (uint)((rank - 1) * 2), packed);
            }
        }

        /// <summary>FUN_004adc80: evaluates Segment 23 minigame titles SpecialItems 60..67.</summary>
        public int[] SyncSpecialItems(LovePlusLoverSpecialItemState special)
        {
            if (special == null || !special.IsAvailable || !IsAvailable) return Array.Empty<int>();
            var granted = new List<int>();
            void Grant(uint id)
            {
                if (special.TryOwns(id, out var owned) && !owned)
                {
                    special.Acquire(id);
                    granted.Add((int)id);
                }
            }

            if (state.ReadNativeValue(PazzleClearCountKey) != 0) Grant(60);
            if (state.ReadNativeValue(PazzleBestScoreKey) > 49999u) Grant(61);
            if (state.ReadNativeValue(PazzleBestScoreKey) > 64999u) Grant(62);
            if (state.ReadNativeValue(TwinClearCountKey) != 0) Grant(63);
            if (state.ReadNativeValue(TwinHighScoreKey) > 449999u) Grant(64);
            if (state.ReadNativeValue(TwinHighScoreKey) > 599999u) Grant(65);
            if (state.ReadNativeValue(KungClearCountKey) != 0) Grant(66);
            if ((state.ReadNativeValue(KungSyaorinFlagsKey) & 1u) != 0) Grant(67);

            if (granted.Count > 0)
            {
                uint mask = state.ReadNativeValue(PendingTitleNoticeMaskKey);
                foreach (var id in granted)
                    if (id >= 60 && id <= 67) mask |= 1u << (id - 60);
                state.WriteNativeValue(PendingTitleNoticeMaskKey, mask);
            }
            return granted.ToArray();
        }

        public int[] DrainPendingTitleNotices()
        {
            uint mask = state.ReadNativeValue(PendingTitleNoticeMaskKey);
            if (mask == 0u) return Array.Empty<int>();
            state.WriteNativeValue(PendingTitleNoticeMaskKey, 0u);
            var ids = new List<int>(8);
            for (int bit = 0; bit < 8; bit++)
                if ((mask & (1u << bit)) != 0u) ids.Add(60 + bit);
            return ids.ToArray();
        }

        private int InsertArcadeTop9(uint baseKey, ArcadeRankEntry candidate)
        {
            var board = new ArcadeRankEntry[10];
            for (var i = 0; i < 10; i++) board[i] = ReadArcadeEntry(baseKey + (uint)(i * 2));
            if (candidate.Score < board[9].Score) return 0;
            for (var i = 0; i < 9; i++)
            {
                if (candidate.Score < board[i].Score) continue;
                for (var j = 9; j > i; j--) board[j] = board[j - 1];
                board[i] = candidate;
                for (var k = 0; k < 10; k++) WriteArcadeEntry(baseKey + (uint)(k * 2), board[k]);
                return i + 1;
            }
            return 0;
        }

        private void WritePazzleEntry(uint baseKey, PazzleRankEntry entry)
        {
            state.WriteNativeValue(baseKey, PackInitials(entry.Initials));
            state.WriteNativeValue(baseKey + 1u, (uint)entry.Stage);
            state.WriteNativeValue(baseKey + 2u, (uint)entry.Score);
            state.WriteNativeValue(baseKey + 3u, (uint)entry.Chara);
        }

        private PazzleRankEntry ReadPazzleEntry(uint baseKey) => new PazzleRankEntry(
            UnpackInitials(state.ReadNativeValue(baseKey)),
            (int)state.ReadNativeValue(baseKey + 1u),
            (int)state.ReadNativeValue(baseKey + 2u),
            (int)state.ReadNativeValue(baseKey + 3u));

        private void WriteArcadeEntry(uint baseKey, ArcadeRankEntry entry)
        {
            state.WriteNativeValue(baseKey, PackInitials(entry.Initials));
            state.WriteNativeValue(baseKey + 1u, (uint)entry.Score);
        }

        private ArcadeRankEntry ReadArcadeEntry(uint baseKey) => new ArcadeRankEntry(
            UnpackInitials(state.ReadNativeValue(baseKey)),
            (int)state.ReadNativeValue(baseKey + 1u));

        public static string NormalizeInitials(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "AAA";
            var chars = new char[3];
            var filled = 0;
            foreach (var ch in raw)
            {
                if (ch <= 0x20 || ch >= 0x7f) continue;
                chars[filled++] = char.ToUpperInvariant(ch);
                if (filled == 3) break;
            }
            while (filled < 3) chars[filled++] = 'A';
            return new string(chars);
        }

        private static uint PackInitials(string initials)
        {
            var s = NormalizeInitials(initials);
            return (uint)(byte)s[0] | ((uint)(byte)s[1] << 8) | ((uint)(byte)s[2] << 16);
        }

        private static string UnpackInitials(uint packed)
        {
            var b0 = (byte)(packed & 0xff);
            var b1 = (byte)((packed >> 8) & 0xff);
            var b2 = (byte)((packed >> 16) & 0xff);
            if (b0 < 0x21 || b0 >= 0x7f) b0 = (byte)'A';
            if (b1 < 0x21 || b1 >= 0x7f) b1 = (byte)'A';
            if (b2 < 0x21 || b2 >= 0x7f) b2 = (byte)'A';
            return Encoding.ASCII.GetString(new[] { b0, b1, b2 });
        }

        private static PazzleRankEntry ReadBinaryPazzleEntry(ReadOnlySpan<byte> buf, int offset) =>
            new PazzleRankEntry(ReadBinaryInitials(buf.Slice(offset, 4)),
                (int)ReadU32(buf, offset + 4),
                (int)Math.Min(int.MaxValue, ReadU32(buf, offset + 8)),
                (int)ReadU32(buf, offset + 12));

        private static ArcadeRankEntry ReadBinaryArcadeEntry(ReadOnlySpan<byte> buf, int offset) =>
            new ArcadeRankEntry(ReadBinaryInitials(buf.Slice(offset, 4)),
                (int)Math.Min(int.MaxValue, ReadU32(buf, offset + 4)));

        private static string ReadBinaryInitials(ReadOnlySpan<byte> span)
        {
            var chars = new char[3];
            for (var i = 0; i < 3; i++)
            {
                var b = span[i];
                chars[i] = (b >= 0x21 && b < 0x7f) ? char.ToUpperInvariant((char)b) : 'A';
            }
            return new string(chars);
        }

        private static uint ReadU32(ReadOnlySpan<byte> span, int offset) =>
            (uint)(span[offset] | (span[offset + 1] << 8) | (span[offset + 2] << 16) | (span[offset + 3] << 24));
    }
}
