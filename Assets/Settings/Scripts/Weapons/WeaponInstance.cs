using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>
    /// Runtime state (ammo, reload progress, cooldown) for one owned weapon.
    /// A plain C# object, not a component: PlayerWeapons owns a list of these, one per gun.
    /// </summary>
    public class WeaponInstance
    {
        public readonly WeaponData data;
        public int Ammo { get; private set; }
        /// <summary>Seconds accumulated toward the current reload step.</summary>
        public float ReloadProgress { get; private set; }
        float lastFireTime = float.NegativeInfinity; // Starts in the past so the first shot is never on cooldown.

        public WeaponInstance(WeaponData data)
        {
            this.data = data;
            Ammo = data.magazineSize; // Guns start fully loaded.
        }

        public bool IsFull => Ammo >= data.magazineSize;
        public bool IsReloading => !IsFull && ReloadProgress > 0f;
        /// <summary>0..1 progress of the current reload step (one shell or the whole magazine).</summary>
        public float ReloadFraction => data.reloadTime > 0f ? Mathf.Clamp01(ReloadProgress / data.reloadTime) : 1f;
        public bool CanFire => Ammo > 0 && Time.time >= lastFireTime + data.fireCooldown;

        /// <summary>Uses one round. Does not touch reload progress: shooting never interrupts a reload.</summary>
        public void ConsumeShot()
        {
            Ammo--;

            // Frames are discrete, so a gun that became ready mid-frame actually fires a little late (up to one
            // frame). If we then measured the next cooldown from that late moment, every shot would drift a bit
            // later by a random amount, making the rhythm feel uneven.
            // Fix: if this shot happened on the first frame the gun was allowed to fire, record the time it
            // BECAME ready instead. The lateness doesn't carry over, so held/mashed fire keeps an even rhythm.
            float readyTime = lastFireTime + data.fireCooldown;
            bool firedAsSoonAsReady = Time.time - readyTime < Time.deltaTime;
            lastFireTime = firedAsSoonAsReady ? readyTime : Time.time;
        }

        /// <summary>
        /// Advances reloading whenever the magazine isn't full, including while shooting.
        /// The caller decides when reloading is allowed (grounded / reload coyote time).
        /// Returns true if a round (or the magazine) finished loading on this tick.
        /// </summary>
        public bool TickReload(float dt)
        {
            if (IsFull)
            {
                ReloadProgress = 0f; // So the next reload starts from scratch.
                return false;
            }

            ReloadProgress += dt;
            if (ReloadProgress < data.reloadTime) return false; // Current step not finished yet.

            if (data.reloadOneAtATime)
            {
                // Shell by shell: add one round and carry any leftover time into the next shell.
                Ammo++;
                ReloadProgress -= data.reloadTime;
                if (IsFull) ReloadProgress = 0f;
            }
            else
            {
                // Whole magazine at once.
                Ammo = data.magazineSize;
                ReloadProgress = 0f;
            }
            return true;
        }

        /// <summary>Instantly fills the magazine (used on respawn).</summary>
        public void Refill()
        {
            Ammo = data.magazineSize;
            ReloadProgress = 0f;
        }
    }
}
