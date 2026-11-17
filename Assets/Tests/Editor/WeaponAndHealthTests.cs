using FogWorld.Core;
using FogWorld.Weapons;
using NUnit.Framework;
using UnityEngine;

namespace FogWorld.Tests
{
    /// <summary>
    /// EditMode tests for the gun and health rules that playtesting won't reliably catch when tuning changes.
    /// Run from Window > General > Test Runner > EditMode.
    /// </summary>
    public class WeaponAndHealthTests
    {
        WeaponData weapon;
        GameObject healthObject;

        [TearDown]
        public void TearDown()
        {
            if (weapon != null) Object.DestroyImmediate(weapon);
            if (healthObject != null) Object.DestroyImmediate(healthObject);
        }

        WeaponInstance MakeGun(int magazine, float reloadTime, bool oneAtATime)
        {
            weapon = ScriptableObject.CreateInstance<WeaponData>();
            weapon.magazineSize = magazine;
            weapon.reloadTime = reloadTime;
            weapon.reloadOneAtATime = oneAtATime;
            return new WeaponInstance(weapon);
        }

        Health MakeHealth(int max, float iFrames)
        {
            healthObject = new GameObject("Health Test");
            var health = healthObject.AddComponent<Health>();
            health.maxHealth = max;
            health.invulnerabilityTime = iFrames;
            health.ResetHealth(); // Awake doesn't run in edit mode.
            return health;
        }

        [Test]
        public void WholeMagazineReloadsOnlyWhenTheTimeIsUp()
        {
            var gun = MakeGun(6, 1f, oneAtATime: false);
            gun.ConsumeShot();
            gun.ConsumeShot();

            gun.TickReload(0.5f);
            Assert.AreEqual(4, gun.Ammo);
            Assert.IsTrue(gun.IsReloading);

            gun.TickReload(0.5f);
            Assert.AreEqual(6, gun.Ammo);
            Assert.AreEqual(0f, gun.ReloadProgress);
        }

        [Test]
        public void ShellReloadCarriesLeftoverTimeIntoTheNextShell()
        {
            var gun = MakeGun(6, 1f, oneAtATime: true);
            for (int i = 0; i < 3; i++) gun.ConsumeShot();

            gun.TickReload(1.5f);
            Assert.AreEqual(4, gun.Ammo);
            Assert.AreEqual(0.5f, gun.ReloadProgress, 1e-5f);

            gun.TickReload(0.5f);
            Assert.AreEqual(5, gun.Ammo);
        }

        [Test]
        public void EmptyOrCoolingGunCannotFire()
        {
            var gun = MakeGun(1, 1f, oneAtATime: false);
            weapon.fireCooldown = 0.2f;
            Assert.IsTrue(gun.CanFire);

            gun.ConsumeShot();
            Assert.IsFalse(gun.CanFire, "out of ammo");

            gun.Refill();
            Assert.IsFalse(gun.CanFire, "still on cooldown");
        }

        [Test]
        public void PelletsSpreadEvenlyAcrossTheCone()
        {
            MakeGun(1, 1f, oneAtATime: false);
            weapon.pellets = 3;
            weapon.spreadAngle = 30f;
            Assert.AreEqual(-10f, weapon.PelletAngle(0), 1e-4f);
            Assert.AreEqual(0f, weapon.PelletAngle(1), 1e-4f);
            Assert.AreEqual(10f, weapon.PelletAngle(2), 1e-4f);

            weapon.pellets = 1;
            Assert.AreEqual(0f, weapon.PelletAngle(0));
        }

        [Test]
        public void DamageStopsAtZeroAndDiesOnce()
        {
            var health = MakeHealth(3, iFrames: 0f);
            int deaths = 0;
            health.Died += () => deaths++;

            Assert.IsFalse(health.TakeDamage(0, Vector2.zero), "zero damage is ignored");
            Assert.IsTrue(health.TakeDamage(5, Vector2.zero));
            Assert.AreEqual(0, health.Current);
            Assert.IsFalse(health.TakeDamage(1, Vector2.zero), "already dead");
            Assert.AreEqual(1, deaths);
        }

        [Test]
        public void InvulnerabilityBlocksTheNextHit()
        {
            var health = MakeHealth(3, iFrames: 0f);
            health.invulnerabilityTime = 10f; // Set after MakeHealth, whose reset would otherwise start i-frames already.

            Assert.IsTrue(health.TakeDamage(1, Vector2.zero));
            Assert.IsFalse(health.TakeDamage(1, Vector2.zero));
            Assert.AreEqual(2, health.Current);
        }
    }
}
