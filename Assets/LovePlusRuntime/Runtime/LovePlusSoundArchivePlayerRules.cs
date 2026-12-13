using System;

namespace LovePlus.Scenario
{
    // Archive SoundPlayer admission is independent of the game's sixteen SE
    // records. 64fe58 initializes equal-priority replacement; 64fba0/64fae0
    // compare the first (lowest priority, oldest equal priority) live sound.
    public static partial class LovePlusSoundArchivePlayerRules
    {
        public readonly struct Binding
        {
            public readonly int Player, Capacity, Priority;
            public Binding(int player, int capacity, int priority)
            { Player = player; Capacity = capacity; Priority = priority; }
        }

        public static bool TryGet(uint selector, out Binding binding)
        {
            for (var i = 0; i < Rows.GetLength(0); i++)
            {
                if (selector < (uint)Rows[i, 0] || selector > (uint)Rows[i, 1]) continue;
                binding = new Binding(Rows[i, 2], Rows[i, 3], Rows[i, 4]);
                return true;
            }
            binding = default;
            return false;
        }

        public static bool CanAdmit(int capacity, int count, int lowestPriority, int priority) =>
            capacity > 0 && (count < capacity || Math.Min(127, Math.Max(0, priority)) >= lowestPriority);
    }
}
