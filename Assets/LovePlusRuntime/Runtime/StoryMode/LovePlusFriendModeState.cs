using System;

namespace LovePlus.Scenario
{
    public enum LovePlusFriendModePhase
    {
        Active = 0,
        EndingRequested = 1,
        Completed = 2
    }

    [Serializable]
    public sealed class LovePlusFriendModeSnapshot
    {
        public const int CurrentSchema = 11;

        public int schema = CurrentSchema;
        public bool retrospect_mail_bank;
        public int phase;
        public uint raw_game_over_value;
        public int lover_girl_id = -1;
        public int last_ordinary_mail_day = -1;
        public uint incoming_mail_sequence;
        public uint outgoing_mail_sequence;
        public uint contact_mail_flags;
        public uint contact_mail_receipt_history;
        public long pending_mail_elapsed_units;
        public bool pending_mail_suppress_next_pulse;
        public int mail_callback_value_10;
        public int mail_callback_value_1c;
        public int? mail_callback_previous_10;
        public int? mail_callback_previous_1c;
        public int? player_personality_kind;
        public byte? player_personality_change;
        public byte[] generated_mail_history = new byte[64];
        public LovePlusFriendPendingMailSnapshot[] pending_mail = Array.Empty<LovePlusFriendPendingMailSnapshot>();
        public LovePlusFriendMailSnapshot[] mail = Array.Empty<LovePlusFriendMailSnapshot>();
        public LovePlusFriendTelephoneSnapshot[] telephone_calls =
            Array.Empty<LovePlusFriendTelephoneSnapshot>();
    }

    /// <summary>
    /// Persistent owner for the native Friend Mode lifecycle boundary. The
    /// meaning of friendModeSetGameOver's value is intentionally retained raw:
    /// static script evidence proves the write, but not every native transition.
    /// </summary>
    public sealed class LovePlusFriendModeState
    {
        public LovePlusFriendModePhase Phase { get; private set; } =
            LovePlusFriendModePhase.Active;
        public uint RawGameOverValue { get; private set; }
        public int LoverGirlId { get; private set; } = -1;
        public int LastOrdinaryMailDay { get; private set; } = -1;
        public LovePlusFriendModeCommunications Communications { get; private set; } =
            new LovePlusFriendModeCommunications();
        public LovePlusFriendMailCallbackState MailCallbacks { get; } =
            new LovePlusFriendMailCallbackState();

        public bool IsActive => Phase == LovePlusFriendModePhase.Active;
        public bool IsEnding => Phase == LovePlusFriendModePhase.EndingRequested;
        public bool IsCompleted => Phase == LovePlusFriendModePhase.Completed;

        public void RequestEnding(uint nativeValue)
        {
            if (Phase == LovePlusFriendModePhase.Completed)
            {
                return;
            }
            RawGameOverValue = nativeValue;
            Phase = LovePlusFriendModePhase.EndingRequested;
        }

        public void Complete(int loverGirlId = -1)
        {
            if (loverGirlId < -1 || loverGirlId >= LovePlusProgressionState.GirlCount)
            {
                throw new ArgumentOutOfRangeException(nameof(loverGirlId));
            }
            LoverGirlId = loverGirlId;
            Phase = LovePlusFriendModePhase.Completed;
        }

        public bool MarkOrdinaryMailChecked(int gameDay)
        {
            if (gameDay < 0) throw new ArgumentOutOfRangeException(nameof(gameDay));
            if (LastOrdinaryMailDay == gameDay) return false;
            LastOrdinaryMailDay = gameDay;
            return true;
        }

        internal LovePlusFriendModeSnapshot CaptureSnapshot() =>
            new LovePlusFriendModeSnapshot
            {
                retrospect_mail_bank = Communications.IsRetrospectBank,
                phase = (int)Phase,
                raw_game_over_value = RawGameOverValue,
                lover_girl_id = LoverGirlId,
                last_ordinary_mail_day = LastOrdinaryMailDay,
                mail = Communications.CaptureMail(),
                incoming_mail_sequence = Communications.IncomingSequence,
                outgoing_mail_sequence = Communications.OutgoingSequence,
                contact_mail_flags = Communications.ContactMailFlags,
                contact_mail_receipt_history = Communications.ContactMailReceiptHistory,
                pending_mail = Communications.PendingMail.Capture(),
                pending_mail_elapsed_units = Communications.PendingMail.ElapsedUnits,
                pending_mail_suppress_next_pulse = Communications.PendingMail.SuppressNextPulse,
                mail_callback_value_10 = MailCallbacks.Value10,
                mail_callback_value_1c = MailCallbacks.Value1C,
                mail_callback_previous_10 = MailCallbacks.Previous10,
                mail_callback_previous_1c = MailCallbacks.Previous1C,
                player_personality_kind = MailCallbacks.PersonalityKind,
                player_personality_change = MailCallbacks.PersonalityChange,
                generated_mail_history = (byte[])Communications.GeneratedMailHistory.Clone(),
                telephone_calls = Communications.CaptureCalls()
            };

        internal static LovePlusFriendModeState FromSnapshot(
            LovePlusFriendModeSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return new LovePlusFriendModeState();
            }
            if ((snapshot.schema != 1 && snapshot.schema != 2 && snapshot.schema != 3 && snapshot.schema != 4 && snapshot.schema != 5 && snapshot.schema != 6 && snapshot.schema != 7 &&
                 snapshot.schema != 8 && snapshot.schema != 9 && snapshot.schema != 10 && snapshot.schema != LovePlusFriendModeSnapshot.CurrentSchema) ||
                !Enum.IsDefined(typeof(LovePlusFriendModePhase), snapshot.phase) ||
                snapshot.lover_girl_id < -1 ||
                snapshot.lover_girl_id >= LovePlusProgressionState.GirlCount)
            {
                throw new FormatException("Friend Mode snapshot is invalid.");
            }

            var result = new LovePlusFriendModeState
            {
                Phase = (LovePlusFriendModePhase)snapshot.phase,
                RawGameOverValue = snapshot.raw_game_over_value,
                LoverGirlId = snapshot.lover_girl_id,
                LastOrdinaryMailDay = snapshot.schema < 3
                    ? -1
                    : snapshot.last_ordinary_mail_day,
                Communications = snapshot.schema < 2
                    ? new LovePlusFriendModeCommunications()
                    : LovePlusFriendModeCommunications.FromSnapshot(
                        snapshot.mail,
                        snapshot.telephone_calls,
                        legacy: snapshot.schema < 4,
                        incomingSequence: snapshot.incoming_mail_sequence,
                        outgoingSequence: snapshot.outgoing_mail_sequence,
                        retrospectBank: snapshot.schema >= 11 && snapshot.retrospect_mail_bank)
            };
            if (snapshot.schema >= 10)
            {
                if (snapshot.generated_mail_history == null || snapshot.generated_mail_history.Length != 64)
                    throw new FormatException("Invalid generated-mail owner history.");
                Array.Copy(snapshot.generated_mail_history, result.Communications.GeneratedMailHistory, 64);
            }
            if (snapshot.schema >= 5)
                result.Communications.PendingMail.Restore(snapshot.pending_mail, snapshot.pending_mail_elapsed_units,
                    snapshot.schema >= 6 && snapshot.pending_mail_suppress_next_pulse);
            if (snapshot.schema >= 9)
                result.Communications.RestoreContactMailState(
                    snapshot.contact_mail_flags, snapshot.contact_mail_receipt_history);
            // Older saves can recover receipt evidence only from retained mail.
            // A legacy ContactUnlocked bool does not prove 446/448 ever arrived.
            if (snapshot.schema >= 7)
                result.MailCallbacks.Restore(snapshot.mail_callback_value_10, snapshot.mail_callback_value_1c,
                    snapshot.mail_callback_previous_10, snapshot.mail_callback_previous_1c);
            result.MailCallbacks.RestorePersonality(snapshot.player_personality_kind, snapshot.player_personality_change);
            // Earlier saves never recorded this owner. Preserve their existing
            // heroine state; deleted mail/history cannot reconstruct past errors.
            if (result.Phase != LovePlusFriendModePhase.Completed &&
                result.LoverGirlId != -1)
            {
                throw new FormatException(
                    "A non-completed Friend Mode snapshot cannot contain a lover girl.");
            }
            if (result.LastOrdinaryMailDay < -1)
            {
                throw new FormatException("Friend Mode ordinary-mail day is invalid.");
            }
            return result;
        }
    }
}
