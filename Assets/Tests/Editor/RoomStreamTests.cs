using NUnit.Framework;
using UnityEngine;

namespace FogWorld.Tests
{
    /// <summary>EditMode tests for which rooms RoomStreamManager keeps loaded.</summary>
    public class RoomStreamTests
    {
        RoomNode a, b, c, d;

        [SetUp]
        public void SetUp()
        {
            // a - b - c - d in a row, with d also above a, so d is 1 step from a one way and 3 the other.
            a = ScriptableObject.CreateInstance<RoomNode>();
            b = ScriptableObject.CreateInstance<RoomNode>();
            c = ScriptableObject.CreateInstance<RoomNode>();
            d = ScriptableObject.CreateInstance<RoomNode>();
            a.roomRight = b; b.roomLeft = a;
            b.roomRight = c; c.roomLeft = b;
            c.roomRight = d; d.roomLeft = c;
            a.roomAbove = d; d.roomBelow = a;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var node in new[] { a, b, c, d }) Object.DestroyImmediate(node);
        }

        [Test]
        public void RoomsNearStopsAtTheStepLimit()
        {
            CollectionAssert.AreEquivalent(new[] { b, a, c }, RoomStreamManager.RoomsNear(b, 1));
            // d is 2 steps from b either way round; nothing is further.
            CollectionAssert.AreEquivalent(new[] { a, b, c, d }, RoomStreamManager.RoomsNear(b, 2));
        }

        [Test]
        public void RoomsNearUsesTheShortestRoute()
        {
            // d is 3 steps away along the row but 1 step up, so it's within 1.
            CollectionAssert.AreEquivalent(new[] { a, b, d }, RoomStreamManager.RoomsNear(a, 1));
        }

        [Test]
        public void RoomsNearOfNothingIsEmpty()
        {
            Assert.IsEmpty(RoomStreamManager.RoomsNear(null, 2));
        }
    }
}
