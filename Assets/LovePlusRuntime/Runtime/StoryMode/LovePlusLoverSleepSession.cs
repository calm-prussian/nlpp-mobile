using System;
using System.Globalization;

namespace LovePlus.Scenario
{
    public enum LovePlusLoverSleepPhase
    {
        SelectPreSleep = 1,
        AwaitPreSleep = 2,
        SelectSleep = 3,
        AwaitSleep = 4,
        Completed = 5
    }

    [Serializable]
    public sealed class LovePlusLoverSleepSnapshot
    {
        public int schema = 1;
        public string session_id;
        public string date;
        public int girl_id;
        public int phase;
        public string pending_token;
        public int pending_subtype;
        public string interruption;
        public bool room_lighting_initialized;
    }

    /// <summary>An immutable, saved dispatch. Token zero still requests the normal 0x39 handoff.</summary>
    public sealed class LovePlusLoverSleepRequest
    {
        internal LovePlusLoverSleepRequest(string sessionId, bool preSleep, byte subtype, ulong token)
        {
            RequestId = sessionId + (preSleep ? ":pre" : ":sleep");
            IsPreSleep = preSleep;
            EventSubtype = subtype;
            Token = token;
        }

        public string RequestId { get; }
        public bool IsPreSleep { get; }
        public byte EventSubtype { get; }
        public ulong Token { get; }
        public bool NeedsScript => Token != 0;
        public bool IsDream => !IsPreSleep && EventSubtype == 3 && Token != 0;
        public int Process => IsDream ? 0x6f : 0x39;
    }

    /// <summary>
    /// Persistent host equivalent of SleepHome 4cd298. Selection uses the injected
    /// live condition owners. The host saves a returned request BEFORE playback,
    /// commits playback changes and completion together, and retains pending on
    /// cancellation/fault. This object never advances a calendar or synthesizes a day.
    /// </summary>
    public sealed class LovePlusLoverSleepSession
    {
        private readonly string sessionId;
        private LovePlusLoverSleepRequest pending;

        private LovePlusLoverSleepSession(string sessionId, DateTime date, int girlId,
            LovePlusLoverSleepPhase phase)
        {
            this.sessionId = sessionId;
            Date = date;
            GirlId = girlId;
            CurrentPhase = phase;
        }

        public DateTime Date { get; }
        public int GirlId { get; }
        public LovePlusLoverSleepPhase CurrentPhase { get; private set; }
        public bool IsComplete => CurrentPhase == LovePlusLoverSleepPhase.Completed;
        public LovePlusLoverSleepRequest Pending => pending;
        public string LastInterruption { get; private set; }
        internal bool RoomLightingInitialized { get; set; }

        public static LovePlusLoverSleepSession Create(DateTime date, int girlId)
        {
            if (girlId < 0 || girlId > 2) throw new ArgumentOutOfRangeException(nameof(girlId));
            return new LovePlusLoverSleepSession(Guid.NewGuid().ToString("N"),
                DateTime.SpecifyKind(date, DateTimeKind.Unspecified), girlId, LovePlusLoverSleepPhase.SelectPreSleep);
        }

        /// <summary>
        /// Already selected requests are returned unchanged, including after an
        /// interruption or reload. Unknown predicate errors propagate without
        /// changing the selection phase; the original resolver draws RNG only
        /// after collecting every predicate successfully.
        /// </summary>
        public LovePlusLoverSleepRequest Advance(Func<byte, LovePlusLoverSleepEventResolver.Selection> resolve)
        {
            if (pending != null) return pending;
            if (IsComplete) return null;
            if (resolve == null) throw new ArgumentNullException(nameof(resolve));
            try
            {
                if (CurrentPhase == LovePlusLoverSleepPhase.SelectPreSleep)
                {
                    var pre = resolve(0x23);
                    if (pre != null && pre.Token != 0)
                    {
                        if (pre.EventSubtype != 0x23)
                            throw new InvalidOperationException("Pre-sleep selection must use request subtype 0x23.");
                        pending = new LovePlusLoverSleepRequest(sessionId, true, pre.EventSubtype, pre.Token);
                        CurrentPhase = LovePlusLoverSleepPhase.AwaitPreSleep;
                        LastInterruption = null;
                        return pending;
                    }
                    CurrentPhase = LovePlusLoverSleepPhase.SelectSleep;
                }
                if (CurrentPhase != LovePlusLoverSleepPhase.SelectSleep)
                    throw new InvalidOperationException("Lover sleep phase requires a saved pending request.");
                var selected = resolve(3);
                if (selected != null && selected.EventSubtype == 0x23)
                    throw new InvalidOperationException("Sleep selection must use request subtype 3.");
                pending = new LovePlusLoverSleepRequest(sessionId, false,
                    selected?.EventSubtype ?? 3, selected?.Token ?? 0);
                CurrentPhase = LovePlusLoverSleepPhase.AwaitSleep;
                LastInterruption = null;
                return pending;
            }
            catch (Exception error)
            {
                LastInterruption = error.Message;
                throw;
            }
        }

        /// <summary>Call only after normal playback/handoff completion; stale callbacks cannot advance twice.</summary>
        public void CompletePending(string requestId)
        {
            if (pending == null || !string.Equals(requestId, pending.RequestId, StringComparison.Ordinal))
                throw new InvalidOperationException("Lover sleep completion does not match the pending request.");
            CurrentPhase = pending.IsPreSleep ? LovePlusLoverSleepPhase.SelectSleep : LovePlusLoverSleepPhase.Completed;
            pending = null;
            LastInterruption = null;
        }

        public void RecordInterruption(string message)
        {
            if (IsComplete) throw new InvalidOperationException("Completed Lover sleep cannot be interrupted.");
            LastInterruption = message ?? string.Empty;
        }

        public LovePlusLoverSleepSnapshot CreateSnapshot() => new LovePlusLoverSleepSnapshot
        {
            session_id = sessionId,
            date = Date.ToString("O", CultureInfo.InvariantCulture),
            girl_id = GirlId,
            phase = (int)CurrentPhase,
            pending_token = pending?.Token.ToString("x16", CultureInfo.InvariantCulture),
            pending_subtype = pending?.EventSubtype ?? 0,
            interruption = LastInterruption,
            room_lighting_initialized = RoomLightingInitialized
        };

        public static LovePlusLoverSleepSession Restore(LovePlusLoverSleepSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (snapshot.schema != 1 || !Guid.TryParseExact(snapshot.session_id, "N", out _) ||
                !DateTime.TryParseExact(snapshot.date, "O", CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var date) || date.Kind != DateTimeKind.Unspecified ||
                snapshot.girl_id < 0 || snapshot.girl_id > 2 ||
                snapshot.phase < 1 || snapshot.phase > 5)
                throw new FormatException("Invalid Lover sleep session snapshot.");
            var phase = (LovePlusLoverSleepPhase)snapshot.phase;
            var hasPending = phase == LovePlusLoverSleepPhase.AwaitPreSleep || phase == LovePlusLoverSleepPhase.AwaitSleep;
            var session = new LovePlusLoverSleepSession(snapshot.session_id, date, snapshot.girl_id, phase)
            {
                LastInterruption = snapshot.interruption,
                RoomLightingInitialized = snapshot.room_lighting_initialized
            };
            if (hasPending)
            {
                if (snapshot.pending_token == null || snapshot.pending_token.Length != 16 ||
                    !ulong.TryParse(snapshot.pending_token, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var token) ||
                    snapshot.pending_subtype < 0 || snapshot.pending_subtype > byte.MaxValue ||
                    (phase == LovePlusLoverSleepPhase.AwaitPreSleep && (token == 0 || snapshot.pending_subtype != 0x23)) ||
                    (phase == LovePlusLoverSleepPhase.AwaitSleep && snapshot.pending_subtype == 0x23))
                    throw new FormatException("Invalid Lover sleep pending selection.");
                session.pending = new LovePlusLoverSleepRequest(snapshot.session_id,
                    phase == LovePlusLoverSleepPhase.AwaitPreSleep, (byte)snapshot.pending_subtype, token);
            }
            else if (snapshot.pending_token != null || snapshot.pending_subtype != 0)
                throw new FormatException("Unexpected pending selection for Lover sleep phase.");
            return session;
        }
    }
}
