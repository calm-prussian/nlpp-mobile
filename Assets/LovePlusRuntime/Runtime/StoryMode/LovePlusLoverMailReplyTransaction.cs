using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Isolated ordinary Lover reply: 6d5980 -> 288d74 -> 288770 ->
    /// 281fa4. Skip borrows its actual Host+50/+54 plan owners. Meeting replies
    /// 189/190 retain their separate appointment transaction.</summary>
    public sealed class LovePlusLoverMailReplyTransaction
    {
        public ScenarioGameState State { get; }
        public LovePlusProgressionState Progression { get; }
        public bool IsCompleted { get; private set; }
        public LovePlusFriendMail Outgoing { get; private set; }

        private readonly LovePlusSkipSession skip;
        private readonly LovePlusFriendMailNativeCatalog catalog;

        public LovePlusLoverMailReplyTransaction(LovePlusSaveDocument baseline,
            LovePlusSkipSession skip = null, LovePlusFriendMailNativeCatalog catalog = null)
        {
            var restored = LovePlusSaveCodec.Restore(baseline ?? throw new ArgumentNullException(nameof(baseline)));
            State = restored.ScenarioState;
            Progression = restored.Progression;
            this.skip = skip;
            if ((State.ReadNativeValue(0x534b4950) != 0) != (skip != null))
                throw new InvalidOperationException("Skip replies require their actual Home slot and weekday owners.");
            this.catalog = catalog ?? LovePlusFriendMailNativeCatalog.LoadFromResources();
        }

        public static bool IsSupportedReplyId(int id) =>
            id >= 1 && id < LovePlusFriendMailNativeCatalog.OriginalSendInfoCount && id != 189 && id != 190;

        public static bool CanReplyTo(LovePlusFriendMailConditionRecord row, int recipient, int lover, int id)
        {
            if (row.NativeMailId == 0x454 && recipient == lover)
                return id >= 587 && id <= 594;
            if (row.SenderSelector(recipient) != recipient || !row.ReplyOptionIds.Contains((ushort)id)) return false;
            return recipient == lover ? IsSupportedReplyId(id) : row.TriggerCategory == 102 && (id == 584 || id == 585);
        }

        public void Send(string incomingId, int replyId, int emoji, DateTime now, bool holiday, bool busy)
        {
            if (IsCompleted) throw new InvalidOperationException("This mail reply already completed.");
            var lover = Progression.LoverMode;
            var box = Progression.FriendMode.Communications;
            var incoming = box.Mail.SingleOrDefault(mail => mail.Id == incomingId);
            var replyState = new LovePlusLoverMailDateEffects(State);
            if (lover?.IsActive != true || !lover.CharacterType.HasValue || !lover.Feeling.HasValue ||
                !lover.Friendship.HasValue || incoming == null ||
                incoming.Direction != LovePlusFriendMailDirection.Incoming ||
                incoming.IsReplied ||
                !replyState.TryReadDateReplyEnabled(incoming, out var enabled) || !enabled ||
                !CanReplyTo(catalog.Condition(incoming.NativeMailId), incoming.GirlSelector, lover.GirlId, replyId))
                throw new InvalidOperationException("This incoming mail can no longer be answered.");
            var girl = incoming.GirlSelector;
            if (skip != null && (skip.ReturnCompleted || skip.Plan.CurrentSlot > 4 || skip.Plan.Weekday > 6 ||
                skip.Progression.LoverMode.GirlId != lover.GirlId))
                throw new InvalidOperationException("The Skip mail owner is no longer available.");
            if (!box.CanStore(LovePlusFriendMailDirection.Outgoing))
                throw new InvalidOperationException("The outgoing mailbox has no unprotected space.");

            var sendInfo = catalog.SendInfoAt(replyId);
            var cost = sendInfo.First + (emoji >= 0 && emoji < LovePlusFriendMailCallbackState.EmojiCount
                ? LovePlusFriendModeNativeContract.MailEmoji[emoji, 0] : 0);
            var active = Progression.PlayerActive;
            if (skip == null && (active == null || active.Effective < cost))
                throw new InvalidOperationException("行动点数不足。");

            var realtime = skip == null ? new LovePlusLoverResultMailDelivery(State, Progression, catalog) : null;
            var skipped = skip == null ? null : new LovePlusSkipMailDelivery(skip, State, Progression);
            //Settle old RTM requests before assigning a countdown to this reply.
            realtime?.AdvancePendingBeforeSend(now, holiday, busy);
            if (skip == null)
            {
                var changed = active.Copy();
                changed.Add(-cost);
                Progression.CommitPlayerActive(changed);
            }
            Outgoing = box.SendNative(girl, replyId, Progression.Calendar.Day,
                Progression.Calendar.DayPart, incoming.NativeSequence);
            Outgoing.ObserveNativeTimestamp(now);
            Outgoing.ObserveLoverAtReceipt(girl == lover.GirlId);
            Outgoing.ObserveNativeEmoji(emoji);
            if (girl == lover.GirlId) new LovePlusLoverMailFeelingClock(State).RecordSuccessfulSend(now);
            if (skip != null) new LovePlusLoverMailNotificationState(State).ObservePrivateFlag(15, true);

            var normalized = replyId >= 318 && replyId <= 467 ? 6 + (replyId - 318) % 3 : replyId;
            //281fa4 consumes this roll for every ID, even when no candidate survives.
            var roll = State.NextRandom(100);
            var delta = normalized == 6 ? roll < 70 ? 4 : 8 :
                normalized == 7 ? roll < 30 ? 4 : roll < 70 ? 8 : 16 :
                normalized == 8 ? roll < 60 ? 8 : 16 : 0;
            if (delta != 0) lover.ApplyDateFeelingDelta(skip == null ? delta : delta / 4);

            var candidates = catalog.Conditions.Where(row => row.ReplyToMailId == normalized).Take(32).ToList();
            void AddCandidate(int id) { if (candidates.Count < 32) candidates.Add(catalog.Condition(id)); }

            // 002820ac..00282154: grouped range fallbacks.
            if (normalized >= 33 && normalized <= 62 && (normalized - 33) % 3 != 0) AddCandidate(0x19c);
            if (normalized >= 63 && normalized <= 122) AddCandidate((normalized - 63) % 3 == 0 ? 444 : 445);
            if (normalized >= 211 && normalized <= 270) AddCandidate((normalized - 211) % 3 == 0 ? 723 : 724);

            var skipEnqueue = ApplyExtendedNativeReplyEffects(normalized, incoming, lover, girl, AddCandidate);
            if (!skipEnqueue)
            {
                var eligible = new List<LovePlusFriendMailConditionRecord>();
                foreach (var row in candidates)
                {
                    //Original flags5 checks masks/clock probability, but does not
                    //reject the +6 parent, deduplicate receipt, or test bit24.
                    if (skip != null ? skipped.Eligible(row, girl, now, 5) :
                        realtime.EligibleForCompose(row, now, holiday, girl)) eligible.Add(row);
                }
                if (eligible.Count > 0)
                {
                    var selected = eligible[(int)State.NextRandom((uint)eligible.Count)];
                    if (skip != null) box.PendingMail.Enqueue(selected.NativeMailId, girl, State, Outgoing.NativeSequence);
                    else box.PendingMail.EnqueueRealTime(selected.NativeMailId, girl,
                        realtime.RealtimeMailFeelingStage(girl), State, Outgoing.NativeSequence);
                }
            }
            var callbacks = Progression.FriendMode.MailCallbacks;
            callbacks.Add10(2);
            callbacks.Add1C(sendInfo.SignedThird);
            callbacks.Add10(sendInfo.SignedSecond);
            //288d74 clears the actual reply bit after the send. Emoji is later.
            box.MarkReplied(incomingId);
            replyState.ObserveDateReplyEnabled(incoming, false);
            ApplyEmoji(Progression, girl, emoji, skip != null);
            IsCompleted = true;
        }

        private static readonly int[,] PersonalityTargetTable =
        {
            { 3, 2, 0 },
            { 3, 1, 0 },
            { 2, 1, 0 }
        };

        private static readonly byte[] Mail161HairColorTable =
        {
            14, 19, 18, 17, 16, 15, 0, 0, 0, 0, 0, 0, 17, 14, 18, 15, 19, 16, 14, 15, 16, 17, 18, 19,
            15, 14, 19, 18, 17, 16, 18, 15, 19, 16, 14, 17, 0, 0, 0, 0, 0, 0, 15, 16, 17, 18, 19, 14,
            16, 15, 14, 19, 18, 17, 19, 16, 14, 17, 15, 18, 16, 17, 18, 19, 14, 15, 0, 0, 0, 0, 0, 0
        };

        private static readonly int[] FoodPraiseResponseIds = { 0x5e8, 0x5ea, 0x5e9, 0x5eb, 0x5ec };
        private static readonly int[] FoodWeaknessResponseIds = { 0x5ee, 0x5f0, 0x5ef, 0x5f1, 0x5f2 };

        private static void AdjustRgbHsv(byte r, byte g, byte b, float dh, float ds, float dv,
            out byte nr, out byte ng, out byte nb)
        {
            var rf = r / 255f; var gf = g / 255f; var bf = b / 255f;
            var max = Math.Max(rf, Math.Max(gf, bf));
            var min = Math.Min(rf, Math.Min(gf, bf));
            var delta = max - min;
            var h = 0f;
            if (delta > 1e-6f)
            {
                if (max == rf) h = 60f * (((gf - bf) / delta) % 6f);
                else if (max == gf) h = 60f * ((bf - rf) / delta + 2f);
                else h = 60f * ((rf - gf) / delta + 4f);
                if (h < 0f) h += 360f;
            }
            var s = max > 1e-6f ? delta / max : 0f;
            var v = max;
            h = ((h + dh) % 360f + 360f) % 360f;
            s = Math.Max(0f, Math.Min(1f, s + ds));
            v = Math.Max(0f, Math.Min(1f, v + dv));

            var c = v * s;
            var x = c * (1f - Math.Abs((h / 60f) % 2f - 1f));
            var m = v - c;
            float r1, g1, b1;
            if (h < 60f) { r1 = c; g1 = x; b1 = 0f; }
            else if (h < 120f) { r1 = x; g1 = c; b1 = 0f; }
            else if (h < 180f) { r1 = 0f; g1 = c; b1 = x; }
            else if (h < 240f) { r1 = 0f; g1 = x; b1 = c; }
            else if (h < 300f) { r1 = x; g1 = 0f; b1 = c; }
            else { r1 = c; g1 = 0f; b1 = x; }
            nr = (byte)Math.Max(0, Math.Min(255, (int)Math.Round((r1 + m) * 255f)));
            ng = (byte)Math.Max(0, Math.Min(255, (int)Math.Round((g1 + m) * 255f)));
            nb = (byte)Math.Max(0, Math.Min(255, (int)Math.Round((b1 + m) * 255f)));
        }

        // Exact non-StreetPass branches of code.bin 0x00281fa4 (282968..283de8).
        private bool ApplyExtendedNativeReplyEffects(
            int normalized,
            LovePlusFriendMail incoming,
            LovePlusLoverModeState lover,
            int girl,
            Action<int> addCandidate)
        {
            var appearance = lover.Appearance;
            var fashion = lover.FashionRelationship;
            var charType = lover.CharacterType ?? 0;
            var ip = charType == 0 || charType == 1;
            var fp = charType == 0 || charType == 2;
            var girlPrefix = (uint)(girl + 1) << 24;

            void IncrementU8Flag(uint flag)
            {
                var current = State.ReadU8Flag(flag);
                if (current < byte.MaxValue) State.WriteU8Flag(flag, current + 1);
            }

            void CopyClothingSnapshot()
            {
                if (appearance == null) return;
                appearance.clothing_260 = appearance.clothing_25d;
                appearance.clothing_261 = appearance.clothing_25e;
                appearance.clothing_262 = appearance.clothing_25f;
                appearance.clothing_kind_2b7 = appearance.clothing_kind_2b6;
            }

            bool OwnsAccessoryGift(int itemId)
            {
                var inv = lover.Inventory;
                if (inv == null) return false;
                if (inv.TryReadSecondaryOwned(itemId, out var owned)) return owned;
                return itemId >= 0 && itemId < inv.owned.Length && inv.owned[itemId];
            }

            switch (normalized)
            {
                case 123: addCandidate(0x1bf); break;
                case 124: State.WriteBitFlag(girlPrefix | 0x1cu, 1); break;
                case 126: State.WriteBitFlag(girlPrefix | 0x1du, 1); break;
                case 128: State.WriteBitFlag(girlPrefix | 0x1eu, 1); break;
                case 130:
                case 131:
                case 132:
                {
                    // 00282ac8 -> 00274e38 (table 0x7bd478).
                    var target = PersonalityTargetTable[girl, normalized - 130];
                    if (charType == target) addCandidate(0x1dc);
                    else
                    {
                        if (lover.HasNativePersonality)
                        {
                            lover.AddLegacyPersonalityFirst(target == 0 || target == 1 ? 20 : -20);
                            lover.AddLegacyPersonalitySecond(target == 0 || target == 2 ? 20 : -20);
                        }
                        addCandidate(0x1db);
                    }
                    break;
                }
                case 133:
                case 136: addCandidate(0x1df); break;
                case 134:
                    if (fp) addCandidate(0x1e0);
                    else { addCandidate(0x1e1); if (lover.HasNativePersonality) lover.AddLegacyPersonalitySecond(20); }
                    break;
                case 135:
                    if (fp) { addCandidate(0x1e3); if (lover.HasNativePersonality) lover.AddLegacyPersonalitySecond(-20); }
                    else addCandidate(0x1e2);
                    break;
                case 137:
                    if (ip) addCandidate(0x1e4);
                    else { addCandidate(0x1e5); if (lover.HasNativePersonality) lover.AddLegacyPersonalityFirst(20); }
                    break;
                case 138:
                    if (ip) { addCandidate(0x1e7); if (lover.HasNativePersonality) lover.AddLegacyPersonalityFirst(-20); }
                    else addCandidate(0x1e6);
                    break;
                case 139: addCandidate(ip ? 0x1ea : 0x1ee); break;
                case 140: addCandidate(ip ? 0x1ee : 0x1eb); break;
                case 141: addCandidate(fp ? 0x1ec : 0x1ee); break;
                case 142: addCandidate(fp ? 0x1ee : 0x1ed); break;
                case 144:
                case 149:
                case 151:
                case 162:
                {
                    var flags = new LovePlusLoverMailNotificationState(State);
                    flags.ObserveReceived(0x1fd, girl, false);
                    flags.ObserveReceived(0x200, girl, false);
                    CopyClothingSnapshot();
                    break;
                }
                case 145:
                case 146:
                case 147:
                case int id when id >= 154 && id <= 161:
                {
                    // 00282da0 -> 00275d28: select target hair-color index into comparison triple (+260..+262, +2b7).
                    if (appearance == null) break;
                    var cur = appearance.FindClothingSelectionIndex((uint)girl);
                    int choice;
                    if (normalized == 145)
                    {
                        do choice = (int)State.NextRandom(6) + 2; while (choice == cur);
                    }
                    else if (normalized == 146)
                    {
                        do choice = (int)State.NextRandom(6) + 8; while (choice == cur);
                    }
                    else if (normalized == 147 || normalized == 154)
                    {
                        choice = 1;
                    }
                    else if (normalized <= 160)
                    {
                        choice = (normalized - 154) * 2;
                    }
                    else
                    {
                        var cycle = (int)(State.ReadNativeValue(0x4c4d0e1du) % 6u);
                        var tableIdx = girl * 24 + charType * 6 + cycle;
                        choice = tableIdx >= 0 && tableIdx < Mail161HairColorTable.Length ? Mail161HairColorTable[tableIdx] : 14;
                        State.WriteNativeValue(0x4c4d0e1du, (uint)((cycle + 1) % 6));
                    }

                    int response;
                    if (normalized <= 147)
                    {
                        response = cur == choice ? 0x1f3 : 0x1f4;
                    }
                    else if (normalized == 161)
                    {
                        response = 0x200;
                    }
                    else if (cur != choice)
                    {
                        response = 0x1fd;
                    }
                    else
                    {
                        response = 0x1fe;
                        if (choice >= 2) choice += 1;
                    }
                    appearance.SetClothingSelection((uint)choice, (uint)girl, comparison: true);
                    addCandidate(response);
                    break;
                }
                case 163:
                    if (appearance != null && appearance.hair_210 >= 0 && appearance.hair_210 < 3)
                        appearance.CommitHairPreference(appearance.hair_210, appearance.hair_212, true);
                    break;
                case 164:
                    if (appearance?.hair_preferences_215 != null &&
                        appearance.hair_210 >= 0 && appearance.hair_210 < 3 &&
                        appearance.hair_212 >= 0 && appearance.hair_212 < 24)
                        appearance.hair_preferences_215[appearance.hair_210 * 24 + appearance.hair_212] = 0;
                    break;
                case 168:
                case 169:
                case 170:
                case 173:
                case 174:
                case 175:
                {
                    // 00282e60: hair-length preference (168/173=Long(2), 169/174=Medium(1), 170/175=Short(0)).
                    if (appearance == null || fashion == null) break;
                    var requested = (normalized == 168 || normalized == 173) ? 2 :
                        (normalized == 169 || normalized == 174) ? 1 : 0;
                    var firstGroup = normalized <= 170;
                    if (appearance.hair_210 == requested)
                    {
                        fashion.ResetGrowthValue();
                        addCandidate(firstGroup ? 0x209 : 0x20e);
                    }
                    else
                    {
                        var hairDelta = Math.Abs(appearance.hair_210 - requested) <= 1 ? (short)8 : (short)16;
                        fashion.AddGrowthValue(hairDelta);
                        addCandidate(firstGroup ? 0x20a : 0x20f);
                    }
                    break;
                }
                case 176:
                case 177:
                case 178:
                case 179:
                {
                    // 00282fc8: nightwear palette preference + appointment-aware response.
                    if (appearance == null) break;
                    var cur = appearance.nightwear_palette_268 ?? (byte)0;
                    var next = normalized switch
                    {
                        176 => cur == 3 ? 1 : cur == 4 ? 2 : cur,
                        177 => cur == 1 ? 3 : cur == 2 ? 4 : cur,
                        178 => cur == 2 ? 1 : cur == 4 ? 3 : cur,
                        _ => cur == 1 ? 2 : cur == 3 ? 4 : cur
                    };
                    appearance.nightwear_palette_268 = (byte)next;
                    if (normalized == 176 || normalized == 177) addCandidate(0x211);
                    else
                    {
                        var appts = lover.Appointments;
                        var hasAppt = appts?.Record(0)?.IsActive == true || appts?.Record(1)?.IsActive == true;
                        addCandidate(hasAppt ? 0x212 : 0x213);
                    }
                    break;
                }
                case 180:
                case 181:
                case 182:
                case 183:
                {
                    // 002830b4: fashion style preference (180=0, 181=2, 182=1, 183=3).
                    if (appearance == null || fashion?.flags_84?.Length != 20) break;
                    var pref = normalized == 180 ? 0 : normalized == 181 ? 2 : normalized == 182 ? 1 : 3;
                    appearance.preference_264 = (sbyte)pref;
                    fashion.flags_84[4] = 0;
                    fashion.flags_84[5] = 1;
                    fashion.flags_84[12] = 1;
                    if (pref != 3) addCandidate(appearance.style_263 == pref ? 0x215 : 0x216);
                    break;
                }
                case 185:
                case 187:
                    if (appearance != null) appearance.cooldown_26d = 30;
                    break;
                case 186:
                case 188:
                    if (appearance != null) appearance.cooldown_26d = -30;
                    break;
                case 194:
                case 195:
                case 196:
                    if (appearance != null) appearance.hair_214 = (byte)(196 - normalized);
                    break;
                case 199:
                case 200:
                case 201:
                {
                    // 002831d4..002833a8: requested accessory category (glasses/bracelet/ribbon) via 0x72e4f0.
                    if (appearance == null) break;
                    var owned = normalized == 199
                        ? OwnsAccessoryGift(253) || OwnsAccessoryGift(274) || OwnsAccessoryGift(275)
                        : normalized == 200
                            ? OwnsAccessoryGift(254) || OwnsAccessoryGift(276) || OwnsAccessoryGift(277)
                            : OwnsAccessoryGift(255) || OwnsAccessoryGift(278) || OwnsAccessoryGift(279);
                    if (owned)
                    {
                        appearance.cooldown_2b5 = (byte)((normalized - 198) * 14);
                        addCandidate(0x2a5);
                    }
                    else
                    {
                        appearance.cooldown_2b5 = 0;
                        addCandidate(0x2a4);
                    }
                    break;
                }
                case 202:
                    if (appearance != null) appearance.swimsuit_palette_269 = 1;
                    addCandidate(0x2a9);
                    break;
                case 203:
                    if (appearance != null) appearance.swimsuit_palette_269 = 2;
                    addCandidate(0x2a9);
                    break;
                case 204:
                    if (appearance != null) appearance.swimsuit_palette_269 = 0;
                    break;
                case int id when id >= 271 && id <= 294:
                    addCandidate((id & 1) != 0 ? 0x31d : 0x31e);
                    break;
                case 474:
                    addCandidate(0x3c4); addCandidate(0x3c5); addCandidate(0x3c6);
                    break;
                case 475:
                    addCandidate(0x3c4); addCandidate(0x3c7); addCandidate(0x3c8);
                    break;
                case 478:
                case 479:
                {
                    var positive = normalized == 478;
                    var magnitude = positive ? 8 : 16;
                    var cb = Progression.FriendMode.MailCallbacks;
                    switch (incoming.NativeMailId - 0x3dd)
                    {
                        case 0: cb.Add1C(positive ? magnitude : -magnitude); break;
                        case 1: cb.Add1C(positive ? -magnitude : magnitude); break;
                        case 2: cb.Add10(positive ? magnitude : -magnitude); break;
                        case 3: cb.Add10(positive ? -magnitude : magnitude); break;
                    }
                    break;
                }
                case 482:
                    if (appearance != null && appearance.hair_210 >= 0 && appearance.hair_210 < 3)
                        appearance.CommitHairPreference(appearance.hair_210, 0, true);
                    break;
                case 491:
                    State.WriteBitFlag(0x0400039au, 1);
                    break;
                case 495:
                case 497:
                    if (appearance != null && incoming.NativeDownloadedGroup is byte hairChoice)
                        appearance.hair_213 = unchecked((sbyte)hairChoice);
                    break;
                case 496:
                    return true; // 00283de8 returns without enqueuing.
                case 498:
                    if (appearance != null)
                    {
                        var hairMail = Progression.FriendMode.Communications
                            .NativeOrder(LovePlusFriendMailDirection.Incoming)
                            .FirstOrDefault(m => m.NativeMailId == 0x590 && m.NativeDownloadedGroup.HasValue);
                        if (hairMail?.NativeDownloadedGroup is byte prevHair)
                            appearance.hair_213 = unchecked((sbyte)prevHair);
                    }
                    break;
                case 500:
                    if (appearance?.clothing_unlock_2bc != null &&
                        incoming.NativeDownloadedGroup is byte clothBit && clothBit < 38 &&
                        (clothBit >> 5) < appearance.clothing_unlock_2bc.Length)
                        appearance.clothing_unlock_2bc[clothBit >> 5] |= 1u << (clothBit & 31);
                    break;
                case 511:
                case 512:
                {
                    // 00283734..00283884: cooking genre strength/weakness via 0x2616c8 mode 1.
                    var matched = -1;
                    var allMatched = true;
                    for (var i = 0; i < 5; i++)
                    {
                        var rating = LovePlusLoverFoodRecord.Rating(State, i);
                        if ((normalized == 511 && rating == 5) || (normalized == 512 && rating == 0))
                            matched = i;
                        else
                            allMatched = false;
                    }
                    if (matched < 0 || (normalized == 511 && allMatched)) addCandidate(0x5ed);
                    else addCandidate(normalized == 511 ? FoodPraiseResponseIds[matched] : FoodWeaknessResponseIds[matched]);
                    break;
                }
                case 513:
                    if (appearance != null) appearance.cooldown_2b8 = 14;
                    break;
                case 514:
                    if (appearance != null) appearance.cooldown_26d = 30;
                    break;
                case 518:
                    if (appearance != null) appearance.cooldown_2b8 = 14;
                    break;
                case 519:
                    if (appearance != null) appearance.cooldown_2b8 = -14;
                    break;
                case 520:
                    if (appearance != null) appearance.flags_20c &= ~2u;
                    break;
                case 521:
                    if (appearance != null) { appearance.flags_20c |= 2u; appearance.cooldown_31d = 14; }
                    break;
                case 522:
                    if (fashion?.flags_84?.Length == 20) fashion.flags_84[17] = 1;
                    break;
                case 523:
                    if (fashion?.flags_84?.Length == 20) fashion.flags_84[17] = 0;
                    break;
                case 526:
                    CopyClothingSnapshot();
                    break;
                case 527:
                case 528:
                case 529:
                case 530:
                case 534:
                case 535:
                case 536:
                case 537:
                {
                    // 00283988..00283a58 -> 006db774: fine HSV hair-color tweak stored to comparison triple.
                    if (appearance == null || !appearance.clothing_25d.HasValue ||
                        !appearance.clothing_25e.HasValue || !appearance.clothing_25f.HasValue) break;
                    var dh = normalized == 534 ? 10f : normalized == 535 ? -10f :
                        normalized == 536 ? 20f : normalized == 537 ? -20f : 0f;
                    var ds = normalized == 529 ? 0.1f : normalized == 530 ? -0.1f : 0f;
                    var dv = normalized == 527 ? 0.1f : normalized == 528 ? -0.1f : 0f;
                    AdjustRgbHsv(appearance.clothing_25d.Value, appearance.clothing_25e.Value, appearance.clothing_25f.Value,
                        dh, ds, dv, out var nr, out var ng, out var nb);
                    appearance.clothing_260 = nr;
                    appearance.clothing_261 = ng;
                    appearance.clothing_262 = nb;
                    break;
                }
                case 550:
                case 551:
                case 552:
                    IncrementU8Flag(0x0300000du);
                    break;
                case 553:
                case 556:
                case 559:
                case 562:
                case 565:
                    IncrementU8Flag(0x0300000eu);
                    break;
                case int id when id >= 554 && id <= 567:
                    addCandidate(id < 556 ? 0x6d3 : id <= 558 ? 0x6d6 : id <= 561 ? 0x6d9 : id <= 564 ? 0x6dc : 0x6df);
                    break;
                case 568:
                case 569:
                case 570:
                    IncrementU8Flag(0x03000011u);
                    break;
                case 571:
                case 572:
                case 573:
                    IncrementU8Flag(0x0200000cu);
                    break;
                case 574:
                case 575:
                case 576:
                    IncrementU8Flag(0x03000014u);
                    break;
                case 586:
                {
                    // 00283a5c: return hair color to natural default (kind 0).
                    if (appearance == null) break;
                    if (appearance.FindClothingSelectionIndex((uint)girl) != 0)
                    {
                        appearance.SetClothingSelection(0, (uint)girl, comparison: true);
                        addCandidate(0x677);
                    }
                    else addCandidate(0x678);
                    break;
                }
                case int id when id >= 587 && id <= 594:
                    // 00283ce0 records downloaded town-questionnaire choice (+426f/+4270).
                    State.WriteNativeValue(0x4c4d0e1bu, incoming.NativeDownloadedGroup ?? 0);
                    State.WriteNativeValue(0x4c4d0e1cu, (uint)(id - 587));
                    break;
                case 599:
                case 600:
                    State.WriteBitFlag(0x0400069eu, normalized == 599 ? 1u : 0u);
                    break;
            }
            return false;
        }

        //6d571c/6d5980 apply emoji only after send effects and response selection.
        internal static void ApplyEmoji(LovePlusProgressionState progression, int girl, int index, bool skip)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (index < 0 || index >= LovePlusFriendMailCallbackState.EmojiCount) return;
            var lover = progression.LoverMode;
            if (lover?.IsActive != true || !lover.Feeling.HasValue || (uint)girl >= LovePlusProgressionState.GirlCount)
                throw new InvalidOperationException("Lover emoji requires the actual recipient relationship owner.");
            var table = LovePlusFriendModeNativeContract.MailEmoji;
            var delta = table[index, 2];
            switch (table[index, 1])
            {
                case 1: progression.FriendMode.MailCallbacks.Add10(delta); break;
                case 2: progression.FriendMode.MailCallbacks.Add1C(delta); break;
                case 3:
                    var feelingDelta = skip ? LovePlusFriendPendingMail.IncomingFeelingDelta(delta) : delta;
                    if (lover.GirlId == girl) lover.ApplyDateFeelingDelta(feelingDelta);
                    else progression.Relationship((uint)girl).AddFeeling(feelingDelta);
                    break;
            }
        }
    }

    public sealed partial class LovePlusPersistentSession
    {
        public void PublishCompletedLoverMailReply(LovePlusLoverMailReplyTransaction transaction, LovePlusSaveDocument baseline)
        {
            if (transaction == null || baseline == null || !transaction.IsCompleted || scheduledEventCheckpoint != null ||
                Progression.ActiveEventId != "lover-mail-reply" || ReferenceEquals(transaction.State, ScenarioState) ||
                ReferenceEquals(transaction.Progression, Progression))
                throw new InvalidOperationException("Only the isolated completed mail reply may publish.");
            PublishIsolatedLoverResult("lover-mail-reply", transaction.Progression, transaction.State, baseline, alreadyIsolated: true);
        }
    }
}
