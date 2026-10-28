using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>Runtime state (ammo, reload progress, cooldown) for one owned weapon.</summary>
    public class WeaponInstance
    {
        public readonly WeaponData data;
        public int Ammo { get; private set; }
        public float ReloadProgress { get; private set; }
        float lastFireTime = float.NegativeInfinity;

        public WeaponInstance(WeaponData data)
        {
            this.data = data;
            Ammo = data.magazineSize;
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
            lastFireTime = Time.time;
        }

        /// <summary>
        /// Advances reloading whenever the magazine isn't full, including while shooting.
        /// The caller decides when reloading is allowed (grounded / reload coyote time).
        /// </summary>
        public void TickReload(float dt)
        {
            if (IsFull)
            {
                ReloadProgress = 0f;
                return;
            }

            ReloadProgress += dt;
            if (ReloadProgress < data.reloadTime) return;

            if (data.reloadOneAtATime)
            {
                Ammo++;
                ReloadProgress -= data.reloadTime;
                if (IsFull) ReloadProgress = 0f;
            }
            else
            {
                Ammo = data.magazineSize;
                ReloadProgress = 0f;
            }
        }

        public void Refill()
        {
            Ammo = data.magazineSize;
            ReloadProgress = 0f;
        }
    }
}
