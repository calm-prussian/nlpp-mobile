using System;
namespace LovePlus.Models
{
    public static class LovePlusRoomAuxiliaryData
    {
        public readonly struct Source
        {
            public readonly string Model;
            public readonly int TexturePackage;
            public Source(string model, int texturePackage) { Model=model; TexturePackage=texturePackage; }
        }
        public static readonly Source[] Sources = {
            new Source("Package_02496/i_obj_100_00", 0),
            new Source("Package_02496/i_obj_100_00", 2495),
            new Source("Package_02496/i_obj_100_00", 2497),
            new Source("Package_02500/i_obj_102_00", 0),
            new Source("Package_02500/i_obj_102_00", 2499),
            new Source("Package_02500/i_obj_102_00", 2501),
            new Source("Package_02504/i_obj_104_00", 0),
            new Source("Package_02504/i_obj_104_00", 2503),
            new Source("Package_02504/i_obj_104_00", 2505),
        };
        public static uint CameraMode(short selector)
        {
            switch(selector)
            {
                case 26:
                case 111:
                case 193:
                    return 0u;
                case 10:
                case 95:
                case 177:
                    return 1u;
                case 33:
                case 118:
                case 200:
                    return 2u;
                case 29:
                case 114:
                case 196:
                    return 3u;
                case 46:
                case 131:
                case 213:
                    return 4u;
                case 47:
                case 132:
                case 214:
                    return 4u;
                case 48:
                case 133:
                case 215:
                    return 4u;
                case 49:
                case 134:
                case 216:
                    return 5u;
                case 50:
                case 135:
                case 217:
                    return 5u;
                case 51:
                case 136:
                case 218:
                    return 5u;
                case 38:
                case 123:
                case 205:
                    return 6u;
                case 39:
                case 124:
                case 206:
                    return 6u;
                case 40:
                case 125:
                case 207:
                    return 6u;
                case 44:
                case 129:
                case 211:
                    return 7u;
                case 45:
                case 130:
                case 212:
                    return 7u;
                case 35:
                case 120:
                case 202:
                    return 8u;
                case 36:
                case 121:
                case 203:
                    return 9u;
                case 37:
                case 122:
                case 204:
                    return 10u;
                case 41:
                case 126:
                case 208:
                    return 11u;
                case 42:
                case 127:
                case 209:
                    return 11u;
                case 43:
                case 128:
                case 210:
                    return 11u;
                case 34:
                case 119:
                case 201:
                    return 12u;
                case 32:
                case 117:
                case 199:
                    return 13u;
                case 12:
                case 97:
                case 179:
                    return 1u;
                case 13:
                case 98:
                case 180:
                    return 14u;
                case 7:
                case 8:
                case 9:
                    return 0u;
                case 92:
                case 93:
                case 94:
                    return 0u;
                case 174:
                case 175:
                case 176:
                    return 0u;
                case 11:
                case 96:
                case 178:
                    return 1u;
                case 426:
                case 436:
                case 446:
                    return 0u;
                case 427:
                case 437:
                case 447:
                    return 0u;
                case 428:
                case 438:
                case 448:
                    return 0u;
                default:return uint.MaxValue;
            }
        }
        private static readonly byte[][] PeriodThresholds = {
            new byte[] { 7,16,17 },
            new byte[] { 7,16,17 },
            new byte[] { 6,17,18 },
            new byte[] { 6,17,18 },
            new byte[] { 6,17,18 },
            new byte[] { 5,18,19 },
            new byte[] { 5,18,19 },
            new byte[] { 5,18,19 },
            new byte[] { 6,17,18 },
            new byte[] { 6,17,18 },
            new byte[] { 6,17,18 },
            new byte[] { 7,16,17 },
        };
        public static int Palette(DateTime clock,uint weather)
        {
            var thresholds=PeriodThresholds[clock.Month-1];
            var band=clock.Hour<thresholds[0]?2:clock.Hour<thresholds[1]?0:clock.Hour<thresholds[2]?1:2;
            return weather==0?(band==1?4:3):(band==2?3:6);
        }
        public static readonly byte[][][] Constants = {
            new byte[][] { new byte[] { 255,255,255,255 }, new byte[] { 255,255,255,255 }, new byte[] { 255,255,255,255 } },
            new byte[][] { new byte[] { 255,191,173,255 }, new byte[] { 255,170,130,255 }, new byte[] { 255,142,99,255 } },
            new byte[][] { new byte[] { 127,147,201,255 }, new byte[] { 81,130,188,255 }, new byte[] { 71,94,132,255 } },
            new byte[][] { new byte[] { 229,229,229,255 }, new byte[] { 255,255,255,255 }, new byte[] { 255,255,255,255 } },
            new byte[][] { new byte[] { 255,229,229,255 }, new byte[] { 255,170,130,255 }, new byte[] { 255,142,99,255 } },
            new byte[][] { new byte[] { 193,206,183,255 }, new byte[] { 127,132,114,255 }, new byte[] { 153,153,147,255 } },
            new byte[][] { new byte[] { 224,224,224,255 }, new byte[] { 127,132,114,255 }, new byte[] { 153,153,147,255 } },
        };
    }
}
