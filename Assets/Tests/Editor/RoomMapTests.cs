using FogWorld.World;
using NUnit.Framework;
using UnityEngine;

namespace FogWorld.Tests
{
    /// <summary>EditMode tests for what the map remembers about rooms.</summary>
    public class RoomMapTests
    {
        Room start, next, far;

        [SetUp]
        public void SetUp()
        {
            RoomMap.Clear();
            start = MakeRoom("Map Start", new Vector2(20f, 8f));
            next = MakeRoom("Map Next", new Vector2(60f, 8f));
            far = MakeRoom("Map Far", new Vector2(100f, 8f));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var room in new[] { start, next, far })
                if (room != null) Object.DestroyImmediate(room.gameObject);
            RoomMap.Clear();
        }

        static Room MakeRoom(string name, Vector2 center)
        {
            var room = new GameObject(name).AddComponent<Room>();
            room.transform.position = center;
            room.size = new Vector2(40f, 20f);
            return room;
        }

        void EnterStart()
        {
            RoomMap.Enter(start);
            RoomMap.DiscoverAround(start, null, new[] { start, next, far });
        }

        [Test]
        public void EnteringARoomRevealsOnlyItsNeighbors()
        {
            EnterStart();
            Assert.AreEqual(2, RoomMap.Rooms.Count, "The far room isn't next to the start.");
            Assert.AreEqual(start.Bounds, RoomMap.Current.bounds);
        }

        [Test]
        public void RoomsWithNothingToFightAreClearedOnEntry()
        {
            RoomMap.Enter(start);
            Assert.AreEqual(RoomMap.State.Cleared, RoomMap.Current.state);

            next.enemies.Add(null);
            RoomMap.Enter(next);
            Assert.AreEqual(RoomMap.State.Visited, RoomMap.Current.state);
            RoomMap.MarkCleared(next);
            Assert.AreEqual(RoomMap.State.Cleared, RoomMap.Current.state);
        }

        [Test]
        public void SeeingAVisitedRoomFromNextDoorDoesntMakeItUnexploredAgain()
        {
            next.enemies.Add(null);
            RoomMap.Enter(next);
            var nextEntry = RoomMap.Current;
            EnterStart();
            Assert.AreEqual(RoomMap.State.Visited, nextEntry.state);
        }

        [Test]
        public void RoomsStayOnTheMapAfterUnloading()
        {
            EnterStart();
            Object.DestroyImmediate(next.gameObject);
            Assert.AreEqual(2, RoomMap.Rooms.Count);

            // The same room loading again is the same entry, not a second one.
            next = MakeRoom("Map Next", new Vector2(60f, 8f));
            RoomMap.Enter(next);
            Assert.AreEqual(2, RoomMap.Rooms.Count);
        }

        [Test]
        public void SideBySideAllowsSmallGapsButNotCorners()
        {
            // Real level layouts: Level 3 and 5 share part of a wall; Level 8 and G1 have a 3-unit gap.
            Assert.IsTrue(RoomMap.SideBySide(new Rect(80, -2, 40, 20), new Rect(120, -12, 40, 20)));
            Assert.IsTrue(RoomMap.SideBySide(new Rect(160, -26, 64, 38), new Rect(227, -8, 20, 18)));
            // Level 5 and 6 only meet near a corner.
            Assert.IsFalse(RoomMap.SideBySide(new Rect(120, -12, 40, 20), new Rect(160, 13, 40, 20)));
        }

        [Test]
        public void KnownAreaCoversEveryKnownRoomAndNoOthers()
        {
            EnterStart();
            Assert.AreEqual(Rect.MinMaxRect(0f, -2f, 80f, 18f), RoomMap.KnownArea, "The far room isn't known yet.");
        }

        [Test]
        public void NodeLinksToAnySide()
        {
            var node = ScriptableObject.CreateInstance<RoomNode>();
            var below = ScriptableObject.CreateInstance<RoomNode>();
            below.sceneName = "Below";
            node.roomBelow = below;
            Assert.IsTrue(node.LinksTo("Below"));
            Assert.IsFalse(node.LinksTo("Elsewhere"));
            Object.DestroyImmediate(node);
            Object.DestroyImmediate(below);
        }
    }
}
