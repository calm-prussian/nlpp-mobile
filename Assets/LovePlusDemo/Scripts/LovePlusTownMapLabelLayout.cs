using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Screen-space decluttering; never edits original map coordinates.</summary>
    public static class LovePlusTownMapLabelLayout
    {
        public static bool TryPlace(Vector2 preferred, Vector2 size, Rect bounds,
            IReadOnlyList<Rect> occupied, out Vector2 position)
        {
            position = Vector2.zero;
            if (size.x > bounds.width || size.y > bounds.height) return false;
            const float gap = 2;
            var half = size / 2;
            var best = Vector2.zero;
            var bestDistance = float.PositiveInfinity;
            void Consider(Vector2 candidate)
            {
                candidate.x = Mathf.Clamp(candidate.x, bounds.xMin + half.x, bounds.xMax - half.x);
                candidate.y = Mathf.Clamp(candidate.y, bounds.yMin + half.y, bounds.yMax - half.y);
                var rect = new Rect(candidate - half - Vector2.one * gap / 2, size + Vector2.one * gap);
                foreach (var other in occupied)
                    if (rect.Overlaps(other)) return;
                var distance = (candidate - preferred).sqrMagnitude;
                if (distance >= bestDistance) return;
                bestDistance = distance; best = candidate;
            }
            Consider(preferred);
            if (bestDistance == 0) { position = best; return true; }
            // Obstacle edges supply nearby candidates without scanning the whole
            // viewport on every drag frame. Stable order avoids label flicker.
            foreach (var rect in occupied)
            {
                var left = rect.xMin - half.x - gap;
                var right = rect.xMax + half.x + gap;
                var below = rect.yMin - half.y - gap;
                var above = rect.yMax + half.y + gap;
                Consider(new Vector2(left, preferred.y)); Consider(new Vector2(right, preferred.y));
                Consider(new Vector2(preferred.x, below)); Consider(new Vector2(preferred.x, above));
                Consider(new Vector2(left, below)); Consider(new Vector2(left, above));
                Consider(new Vector2(right, below)); Consider(new Vector2(right, above));
            }
            if (float.IsPositiveInfinity(bestDistance))
            {
                // Dense clusters at minimum zoom still retain every hit target.
                for (var y = bounds.yMin + half.y; y <= bounds.yMax - half.y; y += 2)
                    for (var x = bounds.xMin + half.x; x <= bounds.xMax - half.x; x += 2)
                        Consider(new Vector2(x, y));
            }
            position = best;
            return !float.IsPositiveInfinity(bestDistance);
        }
    }
}
