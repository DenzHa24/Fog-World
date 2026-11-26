using System.Reflection;
using FogWorld.Core;
using FogWorld.Fog;
using FogWorld.Player;
using FogWorld.Weapons;
using FogWorld.World;
using NUnit.Framework;
using UnityEngine;

namespace FogWorld.Tests
{
    /// <summary>EditMode tests for the level objects: ammo orb, keys, room clearing, light shapes and the fog machine.</summary>
    public class ObjectTests
    {
        const float Edge = 1f;

        WeaponData weapon;
        GrapplingHookData hook;
        KeyType red, blue;
        GameObject playerObject;
        GameObject roomObject;

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in new Object[] { weapon, hook, red, blue, playerObject, roomObject })
                if (o != null) Object.DestroyImmediate(o);
        }

        WeaponInstance MakeGun(int magazine)
        {
            weapon = ScriptableObject.CreateInstance<WeaponData>();
            weapon.magazineSize = magazine;
            return new WeaponInstance(weapon);
        }

        // --- Ammo orb ---

        [Test]
        public void AmmoOrbRefillsAnEmptiedGun()
        {
            var gun = MakeGun(4);
            gun.ConsumeShot();
            gun.ConsumeShot();
            Assert.IsTrue(AmmoOrb.TryRefill(gun));
            Assert.AreEqual(4, gun.Ammo);
        }

        [Test]
        public void AmmoOrbIsNotUsedOnAFullGunTheHookOrNothing()
        {
            Assert.IsFalse(AmmoOrb.TryRefill(MakeGun(4)));
            Assert.IsFalse(AmmoOrb.TryRefill(null));
            hook = ScriptableObject.CreateInstance<GrapplingHookData>();
            Assert.IsFalse(AmmoOrb.TryRefill(new WeaponInstance(hook)));
        }

        // --- Keys ---

        [Test]
        public void KeysAreUsedUpOneAtATimeAndOnlyByTheirColour()
        {
            red = ScriptableObject.CreateInstance<KeyType>();
            blue = ScriptableObject.CreateInstance<KeyType>();
            playerObject = new GameObject("Keys Test");
            var keys = playerObject.AddComponent<PlayerKeys>();
            int changes = 0;
            keys.Changed += () => changes++;

            keys.Add(red);
            keys.Add(red);
            Assert.IsFalse(keys.TryUse(blue));
            Assert.IsTrue(keys.TryUse(red));
            Assert.IsTrue(keys.TryUse(red));
            Assert.IsFalse(keys.TryUse(red));
            Assert.AreEqual(4, changes); // Two adds, two uses; failed uses don't notify.
        }

        // --- Room clearing ---

        Health MakeEnemy()
        {
            var health = new GameObject("Enemy").AddComponent<Health>();
            health.transform.SetParent(roomObject.transform); // Destroyed with the room.
            health.maxHealth = 1;
            health.ResetHealth(); // Awake doesn't run in edit mode.
            return health;
        }

        [Test]
        public void RoomClearsOnlyOnceEveryEnemyIsDeadIncludingLateAdditions()
        {
            roomObject = new GameObject("Room Test");
            var room = roomObject.AddComponent<Room>();
            Health a = MakeEnemy(), b = MakeEnemy(), late = MakeEnemy();
            room.AddEnemy(a); // AddEnemy subscribes like Start does (Start doesn't run in edit mode).
            room.AddEnemy(b);

            a.TakeDamage(1, Vector2.zero);
            Assert.IsFalse(room.IsCleared, "one enemy still alive");
            room.AddEnemy(late); // Like a Splitter's halves, added before the last original dies.
            b.TakeDamage(1, Vector2.zero);
            Assert.IsFalse(room.IsCleared, "the late addition is still alive");
            late.TakeDamage(1, Vector2.zero);
            Assert.IsTrue(room.IsCleared);
        }

        [Test]
        public void ClearedRoomComesBackQuietlyClearedWhenItsSceneLoadsAgain()
        {
            // First visit: cleared, then the room's scene unloads.
            roomObject = new GameObject("Room Reload Test");
            roomObject.AddComponent<Room>().Clear();
            Object.DestroyImmediate(roomObject);

            // Streamed back in: same scene and hierarchy path, so UsedOnce recognises it.
            roomObject = new GameObject("Room Reload Test");
            var room = roomObject.AddComponent<Room>();
            Health enemy = MakeEnemy();
            room.enemies.Add(enemy);
            var gate = new GameObject("Gate");
            gate.transform.SetParent(roomObject.transform);
            room.openOnClear.Add(gate);

            bool announced = false;
            System.Action<Room> onCleared = _ => announced = true;
            Room.AnyCleared += onCleared;
            try { typeof(Room).GetMethod("Start", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(room, null); } // Start doesn't run in edit mode.
            finally { Room.AnyCleared -= onCleared; }

            Assert.IsTrue(room.IsCleared);
            Assert.IsFalse(enemy.gameObject.activeSelf, "its enemies stay gone");
            Assert.IsFalse(gate.activeSelf, "its gates stay open");
            Assert.IsFalse(announced, "no second 'room cleared' message");
        }

        // --- Light shapes (cone pointing along +x) ---

        [Test]
        public void CircleLightClearsInsideAndLeavesOutsideAlone()
        {
            Assert.AreEqual(0f, FogLight.ShapeFog(new Vector2(2f, 0f), 8f, Edge, 360f, 1f, null));
            Assert.AreEqual(1f, FogLight.ShapeFog(new Vector2(9f, 0f), 8f, Edge, 360f, 1f, null));
        }

        [Test]
        public void ConeOnlyClearsWithinItsAngle()
        {
            Assert.AreEqual(0f, FogLight.ShapeFog(new Vector2(5f, 0f), 8f, Edge, 60f, 1f, null));
            Assert.AreEqual(1f, FogLight.ShapeFog(new Vector2(0f, 5f), 8f, Edge, 60f, 1f, null));  // 90 degrees off axis.
            Assert.AreEqual(1f, FogLight.ShapeFog(new Vector2(-5f, 0f), 8f, Edge, 60f, 1f, null)); // Behind.
        }

        [Test]
        public void WallsStopTheLight()
        {
            var reach = new[] { 3f, 3f, 3f }; // Wall 3 units out across the whole cone.
            Assert.AreEqual(0f, FogLight.ShapeFog(new Vector2(1.5f, 0f), 8f, Edge, 60f, 1f, reach));
            Assert.AreEqual(1f, FogLight.ShapeFog(new Vector2(5f, 0f), 8f, Edge, 60f, 1f, reach));
        }

        [Test]
        public void WeakLightOnlyThinsTheFog()
        {
            Assert.AreEqual(0.5f, FogLight.ShapeFog(new Vector2(1f, 0f), 8f, Edge, 360f, 0.5f, null));
        }

        // --- Fog machine ---

        [Test]
        public void FogMachineNeverFogsAFullyClearPixel()
        {
            Assert.AreEqual(0f, FogMachine.Push(0f, 1f));
            Assert.AreEqual(0.8f, FogMachine.Push(0.5f, 0.3f), 1e-5f);
            Assert.AreEqual(1f, FogMachine.Push(0.9f, 0.5f));
        }

        [Test]
        public void FogMachineRefillsGraduallyUpToItsSprayStrength()
        {
            Assert.AreEqual(0.25f, FogMachine.Refilled(0f, 1f, 0.25f), 1e-5f);
            Assert.AreEqual(0.6f, FogMachine.Refilled(0.5f, 0.6f, 0.25f), 1e-5f); // Capped at the spray's rim strength.
            Assert.AreEqual(0.9f, FogMachine.Refilled(0.9f, 0.6f, 0.25f));        // Never lowers fog.
        }
    }
}
