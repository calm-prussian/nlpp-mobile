using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverFoodManagerData
    {
        public sealed class TemporaryFood
        {
            public uint Element { get; internal set; }
            public uint Field { get; internal set; }
            public IReadOnlyList<uint> ModelIds { get; internal set; }
            //Exact267f8c+24/+28/+2c values; these are not texture resource IDs.
            public IReadOnlyList<uint> ModelAuxiliaryValues { get; internal set; }
            public uint PieceModelId { get; internal set; }
            public uint MetadataId { get; internal set; }
            public IReadOnlyList<uint> Nodes { get; internal set; }
            public IReadOnlyList<float> PiecePosition { get; internal set; }
            public IReadOnlyList<float> PieceRotation { get; internal set; }
            public IReadOnlyList<float> PieceScale { get; internal set; }
            public int Consumed { get; internal set; }
            public bool PresentationReady { get; internal set; }
        }
        public static TemporaryFood CreateTemporary(uint element, uint field)
        {
            if (element >= 304 || field >= 3) throw new ArgumentOutOfRangeException();
            var index = element * 3 + field;
            var row = TemporaryRows[index];
            var transform = TemporaryTransforms[index];
            return new TemporaryFood
            {
                Element = element, Field = field,
                ModelIds = Array.AsReadOnly(row.Take((int)row[8]).ToArray()),
                ModelAuxiliaryValues = Array.AsReadOnly(row.Skip(3).Take((int)row[8]).ToArray()),
                PieceModelId = row[6], MetadataId = row[7], Nodes = Array.AsReadOnly(TemporaryNodes[index]),
                PiecePosition = Array.AsReadOnly(transform.Take(3).ToArray()),
                PieceRotation = Array.AsReadOnly(transform.Skip(3).Take(3).Select(v => v * 0.017453292f).ToArray()),
                PieceScale = Array.AsReadOnly(transform.Skip(6).Take(3).ToArray())
            };
        }
    }
}
