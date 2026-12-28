using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ReHand.Core;
using ReHand.Session;

namespace ReHand.Tests
{
    public class ExerciseSequenceTests
    {
        private static readonly string[] All = { "reach", "sort", "grasp" };

        [Test]
        public void Fixed_KeepsTheConfigOrder()
        {
            var config = new SessionConfig { stepOrder = StepOrder.Fixed, exercises = new List<string> { "grasp", " reach ", "", "sort" } };
            CollectionAssert.AreEqual(new[] { "grasp", "reach", "sort" }, ExerciseSequence.Build(config));
        }

        [Test]
        public void Shuffled_DependsOnlyOnTheParticipant()
        {
            var orders = new HashSet<string>();
            for (int id = 1; id <= 20; id++)
            {
                List<string> first = ExerciseSequence.Build(new SessionConfig { participantId = id.ToString() });
                List<string> again = ExerciseSequence.Build(new SessionConfig { participantId = id.ToString() });
                CollectionAssert.AreEqual(first, again);
                CollectionAssert.AreEquivalent(All, first);
                orders.Add(string.Join(" ", first));
            }
            Assert.Greater(orders.Count, 3, "participants must get different orders");
        }

        [Test]
        public void EveryDefaultExerciseHasAStation()
        {
            CollectionAssert.AreEqual(new[] { "hallway", "kitchen", "dining_table" }, All.Select(ExerciseSequence.StationOf));
            Assert.IsNull(ExerciseSequence.StationOf("unknown"));
        }
    }
}
