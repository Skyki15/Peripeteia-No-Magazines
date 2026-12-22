using UnityEngine;

namespace PeripeteiaNoMags;

/// <summary>The live player's components. Re-found after loads, deaths and level changes.</summary>
internal static class Refs
{
    public static PlayerMovement Movement;
    public static PlayerShootScript Shooter;
    public static Inventory3D Inventory;
    public static AmmoController AmmoCtl;
    public static WeaponPickup Pickup;
    public static LootUI Loot;

    private static float _nextSearch;

    public static bool InLevel => Util.Alive(Movement) && Util.Alive(Shooter) && Util.Alive(Inventory);

    /// <summary>The game is saving, loading or changing level: don't touch anything.</summary>
    public static bool Busy()
    {
        try { return SaveSystem.isSaving || SaveSystem.isLoading || SaveSystem.transitioningScenesFromLoad; }
        catch { return true; }
    }

    public static void Refresh()
    {
        float now = Time.unscaledTime;
        if (now < _nextSearch) return;
        _nextSearch = now + 1f;

        if (InLevel && !Movement.onMainMenu && Util.Alive(Movement.playerHP) && !Movement.playerHP.dead) return;

        Movement = null;
        Shooter = null;
        Inventory = null;
        foreach (var pm in Object.FindObjectsOfType<PlayerMovement>())
        {
            if (!Util.Alive(pm) || pm.onMainMenu) continue;
            var hs = pm.playerHP;
            if (!Util.Alive(hs) || hs.dead) continue;
            Movement = pm;
            Shooter = pm.playerShoot;
            break;
        }
        if (!Util.Alive(Movement)) return;

        var hub = GameObjects.Instance;
        Inventory = Util.Alive(Shooter) ? (Shooter.inventory ?? Shooter.inv) : null;
        if (!Util.Alive(Inventory) && Util.Alive(hub)) Inventory = hub.inventory3D;
        AmmoCtl = Util.Alive(hub) ? hub.ammoController : null;
        if (!Util.Alive(AmmoCtl)) AmmoCtl = Object.FindObjectOfType<AmmoController>();
        Pickup = Util.Alive(hub) ? hub.weaponPickup : null;
        Loot = Util.Alive(hub) ? hub.lootUI : null;
    }
}
