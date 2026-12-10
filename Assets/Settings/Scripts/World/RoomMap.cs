using System.Collections.Generic;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>
    /// Remembers which rooms the player has found, for the map. Room scenes unload when the player is far away, so
    /// this keeps its own copy of each room's outline instead of reading Room.All.
    /// Like UsedOnce, it lasts for the play session only.
    /// </summary>
    public static class RoomMap
    {
        /// <summary>How much the player knows about a room. Only ever goes up.</summary>
        public enum State
        {
            /// <summary>Next to a room the player has been in, but not entered yet.</summary>
            Discovered,
            /// <summary>Entered, with enemies still to kill.</summary>
            Visited,
            /// <summary>Entered, with nothing left to fight (including rooms that never had enemies).</summary>
            Cleared
        }

        public class Entry
        {
            public Rect bounds; // World units.
            public State state;
        }

        // Rooms count as side by side when the gap between them is at most MaxGap and they line up along at least
        // MinShared of that side (so rooms that only touch at a corner don't count). World units.
        const float MaxGap = 4f;
        const float MinShared = 2f;

        static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();

        public static IReadOnlyCollection<Entry> Rooms => entries.Values;
        /// <summary>The room the player is in, or was last in. Null until they enter one.</summary>
        public static Entry Current { get; private set; }
        /// <summary>The smallest rectangle around every known room, in world units.</summary>
        public static Rect KnownArea
        {
            get
            {
                Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
                foreach (var room in entries.Values)
                {
                    min = Vector2.Min(min, room.bounds.min);
                    max = Vector2.Max(max, room.bounds.max);
                }
                return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            }
        }

        /// <summary>Goes up whenever the map changes, so a display only needs to redraw when this differs.</summary>
        public static int Version { get; private set; }

        // Statics survive leaving Play mode when domain reload is off; start every session fresh.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Clear()
        {
            entries.Clear();
            Current = null;
            Version++;
        }

        /// <summary>The player walked into this room.</summary>
        public static void Enter(Room room)
        {
            bool nothingToFight = room.IsCleared || room.enemies.Count == 0;
            Current = Record(room, nothingToFight ? State.Cleared : State.Visited);
            Version++;
        }

        public static void MarkCleared(Room room) => Record(room, State.Cleared);

        /// <summary>
        /// Puts the loaded rooms next to <paramref name="room"/> on the map as unexplored.
        /// <paramref name="node"/> is the room scene's node; null for scenes that aren't streamed.
        /// </summary>
        public static void DiscoverAround(Room room, RoomNode node, IEnumerable<Room> loadedRooms)
        {
            string scene = room.gameObject.scene.name;
            foreach (var other in loadedRooms)
            {
                if (other == null || other == room) continue;

                // Being side by side isn't enough between scenes: some levels sit against each other with solid wall
                // between them. The node links say which ones really connect. (Positions still come from the rooms
                // themselves, because a link's direction doesn't always match where the level sits.)
                string otherScene = other.gameObject.scene.name;
                bool connected = otherScene == scene || (node != null && node.LinksTo(otherScene));
                if (connected && SideBySide(room.Bounds, other.Bounds)) Record(other, State.Discovered);
            }
        }

        public static bool SideBySide(Rect a, Rect b)
        {
            // Distance between the rectangles on each axis. Negative = they overlap by that much.
            float gapX = Mathf.Max(a.xMin, b.xMin) - Mathf.Min(a.xMax, b.xMax);
            float gapY = Mathf.Max(a.yMin, b.yMin) - Mathf.Min(a.yMax, b.yMax);
            return (gapX <= MaxGap && gapY <= -MinShared) || (gapY <= MaxGap && gapX <= -MinShared);
        }

        static Entry Record(Room room, State state)
        {
            string id = UsedOnce.IdOf(room);
            if (!entries.TryGetValue(id, out Entry entry))
            {
                entry = new Entry { bounds = room.Bounds, state = state };
                entries.Add(id, entry);
                Version++;
            }
            else if (state > entry.state)
            {
                entry.state = state;
                Version++;
            }
            return entry;
        }
    }
}
