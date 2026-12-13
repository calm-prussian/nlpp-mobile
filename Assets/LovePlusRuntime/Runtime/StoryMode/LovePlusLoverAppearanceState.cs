using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Persistent +98 record fields used by 4252dc/425984. Construct only for a
    /// newly created native Lover record; a legacy missing history stays null.
    /// This does not implement 419320's wardrobe/hair selection process.
    /// </summary>
    [Serializable]
    public sealed class LovePlusLoverAppearanceState
    {
        public LovePlusCoordinateAppearance casual_descriptor_0c;
        public LovePlusCoordinateAppearance date_descriptor_48;
        public uint flags_20c;
        public short? display_accessory_330;
        public short? previous_display_accessory_332;
        public short? cached_clothing_304;
        public uint? display_accessory_seen_32c;
        public uint? display_accessory_unlock_328;
        public sbyte hair_210 = -1;
        public sbyte? hair_211;
        public sbyte hair_212;
        public sbyte? hair_213;
        public byte? hair_214;
        public byte? hair_request_31e;
        public short[] accessory_requested_26e;
        public short[] accessory_banned_282;
        public uint[] accessory_special_2c4;
        // Null means an older portable save did not retain the native matrix.
        public sbyte[] hair_preferences_215;
        // Nullable raw bytes preserve unknown legacy clothing owners. These
        // triples are independent of the currently rendered garment descriptor.
        public byte? clothing_25d;
        public byte? clothing_25e;
        public byte? clothing_25f;
        public byte? clothing_260;
        public byte? clothing_261;
        public byte? clothing_262;
        public byte? clothing_kind_2b6;
        public byte? clothing_kind_2b7;
        public sbyte? style_263;
        public sbyte? preference_264;
        public byte? leg_kind_26a;
        public byte? nightwear_palette_268;
        public byte? swimsuit_palette_269;
        public short? gift_clothing_secondary_314;
        public byte? gift_clothing_secondary_variant_316;
        public byte? gift_clothing_secondary_cooldown_319;
        public short? special_clothing_322;
        public byte? special_clothing_variant_324;
        public short? nightwear_body_308;
        public byte? nightwear_body_variant_30a;
        public short? nightwear_leg_30c;
        public byte? nightwear_leg_variant_30e;
        public byte? color_request_31f;
        public byte? type_request_320;
        public byte? style_score_265;
        public byte? style_score_266;
        public byte? style_score_267;
        public uint[] clothing_seen_298;
        public uint[] clothing_owned_1f4;
        public uint[] clothing_unlock_2bc;
        // Forty row-major (10x4) records: low16 selector, next8 variant.
        // Native byte3 is uninitialized padding and is not state.
        public uint[] clothing_history_84;
        public uint[] clothing_history_124;
        public sbyte suntan_26b;
        public byte progress_26c;
        public sbyte cooldown_26d;
        public byte exposure_2b2;
        public byte exposure_2b3;
        public byte remaining_2b4;
        public byte cooldown_2b5;
        public sbyte cooldown_2b8;
        public short? gift_clothing_310;
        public byte? gift_clothing_variant_312;
        public byte? gift_clothing_cooldown_318;
        public byte cooldown_31a;
        public byte cooldown_31b;
        public sbyte elapsed_31c = -1;
        public byte cooldown_31d;

        public static LovePlusLoverAppearanceState CreateNew() => new LovePlusLoverAppearanceState
        {
            casual_descriptor_0c = new LovePlusCoordinateAppearance(),
            date_descriptor_48 = new LovePlusCoordinateAppearance(),
            hair_preferences_215 = new sbyte[72], hair_211 = -1,
            display_accessory_330 = -1, previous_display_accessory_332 = -1, cached_clothing_304 = -1, display_accessory_seen_32c = 0, display_accessory_unlock_328 = 0,
            clothing_seen_298 = new uint[4],
            hair_213 = -1, hair_214 = 0, hair_request_31e = 0,
            gift_clothing_310 = -1, gift_clothing_variant_312 = 0, gift_clothing_cooldown_318 = 0,
            accessory_requested_26e = new short[] { -1,-1,-1,-1,-1,-1,-1,-1,-1,-1 },
            accessory_banned_282 = new short[] { -1,-1,-1,-1,-1,-1,-1,-1,-1,-1 },
            accessory_special_2c4 = new uint[8],
            clothing_25d = 0, clothing_25e = 0, clothing_25f = 0,
            clothing_260 = 0, clothing_261 = 0, clothing_262 = 0,
            clothing_kind_2b6 = 0, clothing_kind_2b7 = 0,
            style_263 = -1, preference_264 = -1, leg_kind_26a = 0,
            swimsuit_palette_269 = 0, gift_clothing_secondary_314 = -1, gift_clothing_secondary_variant_316 = 0, gift_clothing_secondary_cooldown_319 = 0,
            special_clothing_322 = -1, special_clothing_variant_324 = 0,
            nightwear_palette_268 = 0, nightwear_body_308 = -1, nightwear_body_variant_30a = 0,
            nightwear_leg_30c = -1, nightwear_leg_variant_30e = 0,
            color_request_31f = 0, type_request_320 = 0,
            style_score_265 = 0, style_score_266 = 0, style_score_267 = 0,
            clothing_owned_1f4 = new uint[6], clothing_unlock_2bc = new uint[2],
            clothing_history_84 = EmptyClothingHistory(), clothing_history_124 = EmptyClothingHistory()
        };

        // 421f7c lazily initializes the selected Lover's appearance. This is
        // independent of268e74, which leaves the appearance record untouched.
        public bool EnsureInitializedForFashion(uint girl, uint personality)
        {
            if (girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            if (hair_210 != -1) return false;
            style_score_265 = 0;
            style_score_266 = 0;
            style_score_267 = 0;
            if (personality < 4) style_263 = LovePlusLoverClothingSelection.InitialStyle(girl, personality);
            hair_210 = LovePlusLoverClothingSelection.DefaultHair(girl);
            hair_212 = 0;
            SetClothingSelection(0, girl, false);
            SetClothingSelection(0, girl, true);
            elapsed_31c = -1;
            return true;
        }

        public LovePlusLoverAppearanceState Copy()
        {
            if (hair_preferences_215 != null && hair_preferences_215.Length != 72)
                throw new ArgumentException("Original hair preference owner requires 72 entries.");
            var copy = (LovePlusLoverAppearanceState)MemberwiseClone();
            copy.casual_descriptor_0c = casual_descriptor_0c?.Copy();
            copy.date_descriptor_48 = date_descriptor_48?.Copy();
            copy.hair_preferences_215 = hair_preferences_215 == null ? null : (sbyte[])hair_preferences_215.Clone();
            copy.clothing_history_84 = CopyClothingHistory(clothing_history_84);
            copy.clothing_history_124 = CopyClothingHistory(clothing_history_124);
            if (accessory_requested_26e != null && accessory_requested_26e.Length != 10)
                throw new ArgumentException("Original accessory request owner requires ten entries.");
            copy.accessory_requested_26e = accessory_requested_26e == null ? null : (short[])accessory_requested_26e.Clone();
            if (accessory_banned_282 != null && accessory_banned_282.Length != 10)
                throw new ArgumentException("Original accessory banned owner requires ten entries.");
            copy.accessory_banned_282 = accessory_banned_282 == null ? null : (short[])accessory_banned_282.Clone();
            copy.accessory_special_2c4 = CopyWords(accessory_special_2c4, 8);
            copy.clothing_seen_298 = CopyWords(clothing_seen_298, 4);
            copy.clothing_owned_1f4 = CopyWords(clothing_owned_1f4, 6);
            copy.clothing_unlock_2bc = CopyWords(clothing_unlock_2bc, 2);
            return copy;
        }

        private static uint[] CopyWords(uint[] values, int length)
        {
            if (values == null) return null;
            if (values.Length != length) throw new ArgumentException("Original clothing bitfield length differs.");
            return (uint[])values.Clone();
        }

        private static uint[] EmptyClothingHistory()
        {
            var values = new uint[40];
            for (var i = 0; i < values.Length; i++) values[i] = 0xffff;
            return values;
        }

        private static uint[] CopyClothingHistory(uint[] values)
        {
            if (values == null) return null;
            if (values.Length != 40) throw new ArgumentException("Original clothing history requires forty entries.");
            foreach (var value in values)
                if (value > 0xffffff) throw new ArgumentException("Clothing history contains non-state padding bytes.");
            return (uint[])values.Clone();
        }

        // 425444/425684 push one component, preserving the other three columns.
        public void RecordClothingHistory(bool date, int component, short selector, byte variant)
        {
            if (component < 0 || component >= 4) throw new ArgumentOutOfRangeException(nameof(component));
            if (selector == -1) return;
            var values = date ? clothing_history_124 : clothing_history_84;
            if (values == null) throw new NotSupportedException("This save has no original clothing history owner.");
            if (values.Length != 40) throw new InvalidOperationException("Original clothing history requires forty entries.");
            for (var row = 9; row > 0; row--) values[row * 4 + component] = values[(row - 1) * 4 + component];
            values[component] = (ushort)selector | (uint)variant << 16;
        }

        // 425528/425878 ->4238a8. Kind0 uses the heroine-specific triple;
        // kinds1..19 use the shared table. Unsupported selectors decode to0.
        public void SetClothingSelection(uint kind, uint girl, bool comparison)
        {
            var fields = LovePlusLoverClothingSelection.Decode(kind, girl);
            if (comparison)
            {
                clothing_260 = fields[0]; clothing_261 = fields[1]; clothing_262 = fields[2];
                clothing_kind_2b7 = unchecked((byte)kind);
            }
            else
            {
                clothing_25d = fields[0]; clothing_25e = fields[1]; clothing_25f = fields[2];
                clothing_kind_2b6 = unchecked((byte)kind);
                elapsed_31c = 0;
            }
        }

        // 422eb0: reverse lookup of the current hair-color RGB triple into selection index 0..19 (-1 if custom).
        public int FindClothingSelectionIndex(uint girl)
        {
            if (!clothing_25d.HasValue || !clothing_25e.HasValue || !clothing_25f.HasValue) return -1;
            var r = clothing_25d.Value; var g = clothing_25e.Value; var b = clothing_25f.Value;
            for (uint kind = 0; kind < 20; kind++)
            {
                var fields = LovePlusLoverClothingSelection.Decode(kind, girl);
                if (fields[0] == r && fields[1] == g && fields[2] == b) return (int)kind;
            }
            return -1;
        }

        // 421cf0(flag0). Missing legacy current bytes cannot become a zero triple.
        public bool TryCopyClothingToComparison()
        {
            if (!clothing_25d.HasValue || !clothing_25e.HasValue || !clothing_25f.HasValue ||
                !clothing_kind_2b6.HasValue) return false;
            clothing_260 = clothing_25d; clothing_261 = clothing_25e; clothing_262 = clothing_25f;
            clothing_kind_2b7 = clothing_kind_2b6;
            return true;
        }

        // 421cf0(flag!=0) accepts the actual proposed owner's+34/+35/+36.
        // It does not write either kind byte, unlike425528.
        public void AcceptProposedClothing(byte field34, byte field35, byte field36)
        {
            clothing_25d = field34; clothing_25e = field35; clothing_25f = field36;
            elapsed_31c = 0;
        }

        // 42520c / 425274, reached after 420804 resolves the currently proposed
        // hair descriptor. The caller must supply its real length/style fields.
        // This records preference only; it does not choose a new visible style.
        public void CommitHairPreference(int length, int style, bool accepted)
        {
            if (length < 0 || length >= 3) throw new ArgumentOutOfRangeException(nameof(length));
            if (style < 0 || style >= 24) throw new ArgumentOutOfRangeException(nameof(style));
            if (hair_preferences_215 == null)
                throw new NotSupportedException("This save has no original hair preference owner.");
            if (hair_preferences_215.Length != 72)
                throw new InvalidOperationException("Original hair preference owner requires 72 entries.");
            for (var index = 0; index < hair_preferences_215.Length; index++)
            {
                var previous = hair_preferences_215[index];
                if (accepted && previous > 0) hair_preferences_215[index]--;
                else if (!accepted && previous < 0) hair_preferences_215[index]++;
            }
            hair_preferences_215[length * 24 + style] = accepted ? (sbyte)5 : (sbyte)-5;
        }

        public LovePlusSavedAppearance ToSavedAppearance() => new LovePlusSavedAppearance
        {
            appearance_flags = flags_20c,
            hair_field04 = hair_210,
            hair_field02 = hair_212,
            suntan_mode = suntan_26b,
            suntan_progress = progress_26c
        };

        // Call only at 421de8's verified exposure commit, with 422c7c's type.
        // Merely displaying a hairstyle/clothing or visiting a spot is not this event.
        public void CommitExposure(uint type, bool loverMode)
        {
            var previous = exposure_2b2;
            exposure_2b2 = unchecked((byte)type);
            remaining_2b4 = 30;
            var increment = loverMode ? 3 : 1;
            if (suntan_26b == 2 && type == 2)
            {
                exposure_2b3 = unchecked((byte)(exposure_2b3 + increment));
                if (exposure_2b3 > 11)
                {
                    exposure_2b3 = 0;
                    suntan_26b = 1;
                }
            }
            if ((flags_20c & 1) != 0) return;
            var level = Math.Min(progress_26c * 0xab >> 10, 3);
            if (type == previous || previous == 0 || progress_26c == 0)
            {
                if (level >= 3) return;
                progress_26c = unchecked((byte)(progress_26c + increment));
                var next = Math.Min(progress_26c * 0xab >> 10, 3);
                if (next == level) return;
                progress_26c = (byte)(next * 6);
                suntan_26b = type == 1 ? (sbyte)2 : (sbyte)1;
                flags_20c |= 1;
                if (type == 1) exposure_2b3 = 0;
            }
            else
            {
                progress_26c = (byte)(level * 6);
                if (level == 0) suntan_26b = 0;
            }
        }

        // Audited persistent scalar subset of 425984. Display descriptors and
        // temporary garment selections have separate owners, not represented here.
        public void AdvanceDays(int days, bool loverMode, bool seasonBoundary)
        {
            if (days < 0 || days > 3652058) throw new ArgumentOutOfRangeException(nameof(days));
            //425984 clears cached sleep clothing on every invocation.
            if(nightwear_body_308.HasValue)nightwear_body_308=-1;
            if(nightwear_leg_30c.HasValue)nightwear_leg_30c=-1;
            flags_20c &= seasonBoundary ? 0xffffff7eu : 0xfffffffeu;
            cooldown_26d = TowardZero(cooldown_26d, days);
            cooldown_2b8 = TowardZero(cooldown_2b8, days);
            var remainder = cooldown_2b5 % 14;
            if (remainder == 0)
            {
                if (days < cooldown_2b5) cooldown_2b5 = unchecked((byte)(cooldown_2b5 - days));
            }
            else cooldown_2b5 = days >= remainder ? (byte)0 : unchecked((byte)(cooldown_2b5 - days));
            var level = Math.Min(progress_26c * 0xab >> 10, 3);
            var remaining = days * (loverMode ? 3 : 1);
            while (remaining > 0)
            {
                if (remaining < remaining_2b4)
                {
                    remaining_2b4 = (byte)(remaining_2b4 - remaining);
                    break;
                }
                level--;
                if (level < 0) { remaining_2b4 = 0; break; }
                progress_26c = (byte)(level * 6);
                if (level == 0) { suntan_26b = 0; remaining_2b4 = 0; break; }
                remaining -= remaining_2b4;
                remaining_2b4 = 30;
            }
            cooldown_31a = Down(cooldown_31a, days);
            cooldown_31b = days >= cooldown_31b % 14 ? (byte)0 : unchecked((byte)(cooldown_31b - days));
            if (loverMode && elapsed_31c >= 0) elapsed_31c = (sbyte)Math.Min(100, elapsed_31c + days);
            cooldown_31d = Down(cooldown_31d, days);
            if (cooldown_31d == 0) flags_20c &= 0xfffffffdu;
        }

        private static sbyte TowardZero(sbyte value, int days) => value < 0
            ? (sbyte)Math.Min(0, value + days) : (sbyte)Math.Max(0, value - days);
        private static byte Down(byte value, int days) => (byte)Math.Max(0, value - days);
    }
}
