using System;
using System.Collections.Generic;

namespace LovePlus.Models
{
    public static class LovePlusNativeLayerPass
    {
        public sealed class Pass
        {
            public uint Flags;
            // The selected pass root's +8 child pointer, not mesh count or
            // the eligibility/state flags of those children.
            public bool RootHasChildren;
        }

        // Complete 0x6a72b0..0x6a735c preflight. Flags remain mutable state;
        // inactive/empty entries retain their old 0x2000 bit. A table may
        // contain nulls or the same pass more than once, like original pointers.
        // This prepares boundaries only, not render targets, cameras or draws.
        public static bool PrepareBoundaries(IReadOnlyList<Pass> table)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            Pass pending = null;
            var special = false;
            foreach (var pass in table)
            {
                if (pass == null || (pass.Flags & 0x200) == 0 || !pass.RootHasChildren) continue;
                pass.Flags &= ~0x2000u;
                if ((pass.Flags & 0x1002) != 0)
                {
                    pending = pass;
                    special = true;
                }
                else if ((pass.Flags & 1) != 0 && pending != null)
                {
                    pending.Flags |= 0x2000;
                    pending = null;
                }
            }
            if (pending != null) pending.Flags |= 0x2000;
            return special;
        }
    }
}
