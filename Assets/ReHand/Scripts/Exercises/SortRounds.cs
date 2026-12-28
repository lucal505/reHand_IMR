using System;
using System.Collections.Generic;
using System.Linq;

namespace ReHand.Exercises
{
    /// <summary>
    /// Decides what is laid out in each round and which place everything gets. It depends only on the seed, so a
    /// participant gets the same rounds in both input-mode blocks.
    /// </summary>
    public static class SortRounds
    {
        /// <summary>
        /// At most one object of every category. The categories, and the objects within a category (fork, knife,
        /// spoon), take turns: the ones used least so far come first.
        /// </summary>
        /// <param name="round">0 for the first round.</param>
        /// <param name="categories">The category of each object.</param>
        /// <param name="timesUsed">How often each object was laid out before.</param>
        /// <returns>Indexes into <paramref name="categories"/>.</returns>
        public static List<int> Pick(int seed, int round, IReadOnlyList<SortCategory> categories, IReadOnlyList<int> timesUsed, int count)
        {
            // OrderBy keeps the shuffled order of equals.
            return Shuffled(RandomFor(seed, round, 0), categories.Count)
                .GroupBy(i => categories[i])
                .OrderBy(group => group.Sum(i => timesUsed[i]))
                .Take(count)
                .Select(group => group.OrderBy(i => timesUsed[i]).First())
                .ToList();
        }

        /// <summary>The numbers 0 to count - 1 in an order that differs from the round before.</summary>
        /// <param name="use">Gives independent orders for different uses, 1 or higher.</param>
        public static int[] Order(int seed, int round, int use, int count)
        {
            int[] order = null;
            for (int r = 0; r <= round; r++)
            {
                Random random = RandomFor(seed, r, use);
                int[] previous = order;
                do order = Shuffled(random, count);
                while (previous != null && count > 1 && order.SequenceEqual(previous));
            }
            return order;
        }

        // System.Random gives the same numbers for a seed on every device.
        private static Random RandomFor(int seed, int round, int use) => new Random(unchecked((seed * 31 + round) * 31 + use));

        private static int[] Shuffled(Random random, int count)
        {
            int[] order = Enumerable.Range(0, count).ToArray();
            for (int i = count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            return order;
        }
    }
}
