using System;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>A value copy of the native 0x3c-byte Fashion descriptor.</summary>
    [Serializable]
    public sealed class LovePlusCoordinateAppearance
    {
        public int[] Cloth = { -1, -1, -1, -1 };
        public uint[] Variants = new uint[4];
        public int[] Items = { -1, -1, -1, -1, -1, -1, -1 };
        public int[] GeneratedItems = { -1, -1, -1 };
        public int Hair = -1;
        public uint HairVariant;
        public uint[] Color = new uint[3];
        public byte ColorKind;
        public int SuntanMode;
        public uint SuntanStrength;

        public bool IsValid => Cloth[0] != -1 && Hair != -1;

        public LovePlusCoordinateAppearance Copy() => new LovePlusCoordinateAppearance
        {
            Cloth = Cloth.ToArray(), Variants = Variants.ToArray(), Items = Items.ToArray(),
            GeneratedItems = GeneratedItems.ToArray(), Hair = Hair, HairVariant = HairVariant,
            Color = Color.ToArray(), ColorKind = ColorKind, SuntanMode = SuntanMode, SuntanStrength = SuntanStrength
        };

        public void CopyItemsFrom(LovePlusCoordinateAppearance source)
        {
            Array.Copy(source.Items, Items, Items.Length);
            Array.Copy(source.GeneratedItems, GeneratedItems, GeneratedItems.Length);
        }

        //Semantic fields of the original0x3c descriptor. Vtable/header and
        //padding are intentionally zero;413158 never archives those bytes.
        public byte[] ToNativeDescriptor()
        {
            if (Cloth?.Length != 4 || Variants?.Length != 4 || Items?.Length != 7 ||
                GeneratedItems?.Length != 3 || Color?.Length != 3)
                throw new InvalidOperationException("Incomplete Fashion descriptor.");
            var bytes = new byte[0x3c];
            for (var slot = 0; slot < 4; slot++)
            {
                WriteShort(bytes, 0xc + slot * 4, Cloth[slot]);
                bytes[0xe + slot * 4] = unchecked((byte)Variants[slot]);
            }
            for (var slot = 0; slot < 3; slot++) WriteShort(bytes, 0x1c + slot * 2, GeneratedItems[slot]);
            for (var slot = 0; slot < 7; slot++) WriteShort(bytes, 0x22 + slot * 2, Items[slot]);
            WriteShort(bytes, 0x30, Hair);
            WriteShort(bytes, 0x32, unchecked((int)HairVariant));
            for (var i = 0; i < 3; i++) bytes[0x34 + i] = unchecked((byte)Color[i]);
            bytes[0x37] = unchecked((byte)SuntanMode);
            bytes[0x38] = unchecked((byte)SuntanStrength);
            bytes[0x39] = ColorKind;
            return bytes;
        }

        private static void WriteShort(byte[] bytes, int offset, int value)
        {
            bytes[offset] = unchecked((byte)value);
            bytes[offset + 1] = unchecked((byte)(value >> 8));
        }
    }
}
