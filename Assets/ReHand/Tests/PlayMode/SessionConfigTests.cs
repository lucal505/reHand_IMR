using NUnit.Framework;
using ReHand.Core;

namespace ReHand.Tests
{
    public class SessionConfigTests
    {
        [TestCase("1", InputMode.Hands)]
        [TestCase("2", InputMode.Controllers)]
        public void FirstMode_FollowsParticipantId(string id, InputMode expected)
        {
            Assert.AreEqual(expected, new SessionConfig { participantId = id }.FirstMode);
        }

        [TestCase("1", OrderOverride.ControllersFirst, InputMode.Controllers)]
        [TestCase("2", OrderOverride.HandsFirst, InputMode.Hands)]
        public void FirstMode_OverrideWins(string id, OrderOverride order, InputMode expected)
        {
            Assert.AreEqual(expected, new SessionConfig { participantId = id, orderOverride = order }.FirstMode);
        }

        [Test]
        public void Seed_IsStable()
        {
            // Fixed values: a change here would give returning participants a different layout.
            Assert.AreEqual(873244444, new SessionConfig { participantId = "1" }.Seed);
            Assert.AreEqual(923577301, new SessionConfig { participantId = "2" }.Seed);
        }
    }
}
