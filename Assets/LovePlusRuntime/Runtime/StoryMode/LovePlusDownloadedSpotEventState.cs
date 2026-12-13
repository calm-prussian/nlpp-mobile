using System;

namespace LovePlus.Scenario
{
    /// <summary>482084/482360 source0x238 ->36168c immutableQuest+544 copy.
    /// Only a new original owner or an actual complete source establishes knowledge.</summary>
    public sealed class LovePlusDownloadedSpotEventState
    {
        public const uint KnownKey = 0x4c5c0000;
        public const int SourceSize = 0x238;
        private readonly ScenarioGameState state;

        public LovePlusDownloadedSpotEventState(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }

        public static void InitializeNewPlayer(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            for (uint index = 0; index <= SourceSize / 4; index++)
                if (state.TryReadNativeValue(KnownKey + index, out _))
                    throw new InvalidOperationException("Downloaded source already has records.");
            new LovePlusDownloadedSpotEventState(state).ImportOriginalSource(new byte[SourceSize]);
        }

        public void ImportOriginalSource(byte[] source)
        {
            if (source == null || source.Length != SourceSize)
                throw new FormatException("Original downloaded source requires0x238 bytes.");
            var words = new uint[SourceSize / 4];
            for (var index = 0; index < words.Length; index++)
                words[index] = (uint)(source[index * 4] | source[index * 4 + 1] << 8 |
                    source[index * 4 + 2] << 16 | source[index * 4 + 3] << 24);
            if (unchecked((int)words[0x1e4 / 4]) > 13)
                throw new FormatException("Original downloaded spot count exceeds13.");
            //Validate the whole source before publishing any new record.
            for (var index = 0; index < words.Length; index++)
                state.WriteNativeValue(KnownKey + 1 + (uint)index, words[index]);
            state.WriteNativeValue(KnownKey, 1);
        }

        //362928/36285c read the live+540 copy.36168c copies this whole
        //source into+540/+544, then changes only+21c..233 city slots; the
        //first120 root/category rows and signed16+234 remain identical.
        public bool TryReadAudioScheduleContext(int targetRoot, out LovePlusSpotScheduleContext context)
        {
            context = null;
            if (state.ReadNativeValue(KnownKey) != 1) return false;
            var words = new uint[SourceSize / 4];
            for (var index = 0; index < words.Length; index++)
                if (!state.TryReadNativeValue(KnownKey + 1 + (uint)index, out words[index])) return false;
            //7033e8 caps the downloaded first table at120 rows;482084
            //constructs an entirely zeroed source. Unknown legacy/partial
            //sources cannot borrow that new-owner constructor observation.
            if (words[0] > 120)
                throw new FormatException("Invalid downloaded root/category source count.");
            var category = 3;
            for (var index = 0; index < (int)words[0]; index++)
                if (unchecked((short)words[1 + index]) == targetRoot)
                {
                    category = unchecked((byte)(words[1 + index] >> 16));
                    break;
                }
            context = new LovePlusSpotScheduleContext(unchecked((short)words[0x234 / 4]), category);
            return true;
        }

        //362928 reads the signed current root independently of the category rows.
        public bool TryReadCurrentSpotRoot(out int root)
        {
            root = -1;
            if (state.ReadNativeValue(KnownKey) != 1 ||
                !state.TryReadNativeValue(KnownKey + 1 + 0x234 / 4, out var value)) return false;
            root = unchecked((short)value);
            return true;
        }

        //3619b8: first matching signed16 spot, unsigned byte at row+2.
        //Known fresh calloc means0; a missing/partial imported source is unknown.
        public bool TryReadHeadCount(int spot,out byte count)
        {
            count=0;
            if(state.ReadNativeValue(KnownKey)!=1)return false;
            var words=new uint[SourceSize/4];
            for(var i=0;i<words.Length;i++)if(!state.TryReadNativeValue(KnownKey+1+(uint)i,out words[i]))return false;
            var rows=unchecked((int)words[0x1e4/4]);
            if(rows>13)throw new FormatException("Invalid downloaded spot source count.");
            for(var i=0;i<rows;i++)
                if(unchecked((short)words[0x1e8/4+i])==spot){count=(byte)(words[0x1e8/4+i]>>16);break;}
            return true;
        }

        public bool TryHasEvent(int spot, out bool result)
        {
            result = false;
            if (state.ReadNativeValue(KnownKey) != 1) return false;
            var words = new uint[SourceSize / 4];
            for (var index = 0; index < words.Length; index++)
                if (!state.TryReadNativeValue(KnownKey + 1 + (uint)index, out words[index])) return false;
            var count = unchecked((int)words[0x1e4 / 4]);
            if (count > 13) throw new FormatException("Invalid downloaded spot source count.");
            for (var index = 0; index < count; index++)
                if (unchecked((short)words[0x1e8 / 4 + index]) == spot) result = true;
            return true;
        }
    }
}
