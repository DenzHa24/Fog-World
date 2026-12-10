using FogWorld.UI;
using NUnit.Framework;

namespace FogWorld.Tests
{
    /// <summary>EditMode tests for how the speedrun timer is written out.</summary>
    public class SpeedrunTimerTests
    {
        [TestCase(0, "0:00.00")]
        [TestCase(65.329, "1:05.32")]
        [TestCase(3599.999, "59:59.99")] // Cut off, not rounded up, so a time is never shown before it's reached.
        [TestCase(3665.5, "1:01:05.50")]
        public void FormatsMinutesAndHours(double seconds, string expected) =>
            Assert.AreEqual(expected, SpeedrunTimer.Format(seconds));
    }
}
