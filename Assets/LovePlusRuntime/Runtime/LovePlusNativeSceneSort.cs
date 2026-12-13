using System;
using System.Collections.Generic;

namespace LovePlus.Models
{
    /// <summary>
    /// Original pointer sort (0x1007fc / 0x1009fa, comparator 0x66b040).
    /// Inputs are already admitted/prepared owner priorities, including no-op
    /// roots. This does not infer ownership, admission, or camera coordinates.
    /// </summary>
    public static class LovePlusNativeSceneSort
    {
        public static int[] Order(IReadOnlyList<float> priorities)
        {
            if (priorities == null) throw new ArgumentNullException(nameof(priorities));
            var result = new int[priorities.Count];
            for (var index = 0; index < result.Length; index++)
            {
                if (float.IsNaN(priorities[index]) || float.IsInfinity(priorities[index]))
                    throw new ArgumentException("Native scene priority must be finite.", nameof(priorities));
                result[index] = index;
            }
            int Compare(int left, int right)
            {
                var a = priorities[result[left]];
                var b = priorities[result[right]];
                return a > b ? 1 : a < b ? -1 : 0;
            }
            void Swap(int left, int right)
            {
                var entry = result[left];
                result[left] = result[right];
                result[right] = entry;
            }
            var pending = new Stack<(int Start, int Count)>();
            if (result.Length > 10) pending.Push((0, result.Length));
            while (pending.Count != 0)
            {
                var (start, count) = pending.Pop();
                while (count > 10)
                {
                    var middle = start + count / 2;
                    var last = start + count - 1;
                    if (Compare(start, middle) > 0) Swap(start, middle);
                    if (Compare(middle, last) > 0)
                    {
                        if (Compare(start, last) > 0) Swap(start, last);
                        Swap(middle, last);
                    }
                    var pivot = last - 1;
                    Swap(middle, pivot);
                    var left = start;
                    var right = pivot;
                    while (true)
                    {
                        do { left++; } while (Compare(left, pivot) < 0);
                        do { right--; } while (Compare(right, pivot) > 0);
                        if (right <= left) break;
                        Swap(left, right);
                    }
                    Swap(left, pivot);
                    // Keep the original partition lengths, including the
                    // pivot in the right range. Library quicksort is not equal.
                    var leftCount = left - start - 1;
                    var rightCount = count - leftCount - 1;
                    if (leftCount > rightCount)
                    {
                        if (rightCount > 10)
                        {
                            pending.Push((start, leftCount));
                            start = left;
                            count = rightCount;
                        }
                        else count = leftCount;
                    }
                    else if (leftCount > 10)
                    {
                        pending.Push((left, rightCount));
                        count = leftCount;
                    }
                    else
                    {
                        start = left;
                        count = rightCount;
                    }
                }
            }
            for (var index = 1; index < result.Length; index++)
            {
                var cursor = index - 1;
                while (cursor >= 0 && Compare(cursor, index) > 0) cursor--;
                var entry = result[index];
                for (var target = index; target > cursor + 1; target--)
                    result[target] = result[target - 1];
                result[cursor + 1] = entry;
            }
            return result;
        }
    }
}
