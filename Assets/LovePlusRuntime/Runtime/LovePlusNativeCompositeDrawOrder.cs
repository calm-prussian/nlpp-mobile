using System;
using System.Collections.Generic;
using System.IO;

namespace LovePlus.Models
{
    public static partial class LovePlusNativeLighting
    {
        public sealed class CompositeDraw
        {
            public string Model { get; internal set; }
            public int Mesh { get; internal set; }
            public int SourceMaterialSlot { get; internal set; }
            // -1 requests 0x691550's default association, not the predecessor.
            public int MaterialSlot { get; internal set; }
        }

        public static IReadOnlyList<CompositeDraw> ResolveCompositeDrawOrder(IEnumerable<string> modelOrder)
        {
            if (modelOrder == null) throw new ArgumentNullException(nameof(modelOrder));
            if (Database.draw_models == null) throw new InvalidDataException("Native material-order contract is missing.");
            var claimed = new HashSet<uint>();
            var result = new List<CompositeDraw>();
            foreach (var model in modelOrder)
            {
                if (!Database.draw_models.TryGetValue(model, out var draw) || draw.symbols == null || draw.slots == null)
                    throw new InvalidDataException("Missing native composite model: " + model);
                foreach (var slot in draw.slots)
                    if (slot < 0 || slot >= draw.symbols.Length)
                        throw new InvalidDataException("Native mesh has an invalid material slot: " + model);
                // 0x6b0c0c claims every material symbol even when it has no mesh.
                // 0x6ac6b4 traverses materials first, then their source meshes.
                for (var slot = 0; slot < draw.symbols.Length; slot++)
                {
                    var symbol = draw.symbols[slot];
                    var duplicate = !claimed.Add(symbol) && symbol != 0;
                    for (var mesh = 0; mesh < draw.slots.Length; mesh++)
                        if (draw.slots[mesh] == slot)
                            result.Add(new CompositeDraw
                            {
                                Model = model, Mesh = mesh, SourceMaterialSlot = slot, MaterialSlot = duplicate ? -1 : slot
                            });
                }
            }
            return result;
        }
    }
}
