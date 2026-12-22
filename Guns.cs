using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace PeripeteiaNoMags;

/// <summary>
/// Turns the player's magazine-fed guns into loose-round guns, using the game's own shotgun mechanics:
///  - Shoot.MagazineTypes lists the matching ammo BOX instead of magazines, so Inventory3D.findMagazine
///    hands the reload an ammo box, and Shoot.insertMag takes the rounds straight out of that box.
///  - Shoot.loadedPerReload = how many rounds one reload cycle loads (default: the whole capacity).
///  - Shoot.currentMag = null, so Shoot.Reload never pulls the magazine out. The magazine model stays on the
///    gun as decoration; its rounds are already counted in Shoot.CurrentAmmoCount.
/// Only guns the player holds or carries are converted (enemies reload with the same code). Before every save
/// or load everything is put back exactly as the game expects it, so save files stay vanilla.
/// </summary>
internal static class Guns
{
    private sealed class State
    {
        public Shoot Gun;
        public string Name;
        public Il2CppReferenceArray<ammobox> Original, Converted;
        public int OriginalLoaded, OriginalAmmoCount, MagSize;
        public int Override;     // the magazine size another mod gives it (Api, 1.2.0), 0 = none
        public int LastSize;     // its magazine size at the last tick, and whether another mod gave it: a smaller one
        public bool LastFromMod; // from another mod gives the rounds over the new capacity back
        public bool Trim;        // 1.3.0: rounds over another mod's size go back (a new gun, a magazine put in)
        public bool Fresh;       // 1.3.1: a gun seen for the first time: rounds over that size came with its base gun
                                 // and are thrown away (no ammo box of them)
        public ammobox Deco; // the magazine left on the gun as decoration

        public int Size => Override > 0 ? Override : MagSize;

        /// <summary>Magazine size, plus one chamber round only if enabled in the config (off by default).</summary>
        public int Capacity => Size + (Plugin.ChamberRound.Value && Util.Alive(Gun) && Gun.oneInChamber ? 1 : 0);
    }

    private static readonly Dictionary<IntPtr, State> ConvertedGuns = new();
    private static readonly Dictionary<int, ammobox> BoxByAmmoType = new();
    private static readonly HashSet<IntPtr> Unconvertible = new();
    private static readonly HashSet<IntPtr> Logged = new();

    /// <summary>Guns the player holds, has holstered or carries in the inventory (updated 4x per second).</summary>
    public static HashSet<IntPtr> Owned { get; private set; } = new();

    /// <summary>The same guns as a list (1.4.0: their ammo types are the ones taken from dead bodies).</summary>
    public static List<Shoot> OwnedList { get; private set; } = new();

    public static void Tick()
    {
        var owned = OwnedGuns(out var ownedSet);
        Owned = ownedSet;
        OwnedList = owned;

        foreach (var gun in owned)
        {
            if (ConvertedGuns.TryGetValue(gun.Pointer, out var s)) Enforce(s);
            else if (!gun.reloading) TryConvert(gun);
        }

        // Guns the player dropped, sold or lost go back to normal.
        foreach (var kv in ConvertedGuns.ToList())
        {
            if (ownedSet.Contains(kv.Key) && Util.Alive(kv.Value.Gun)) continue;
            Restore(kv.Value);
            ConvertedGuns.Remove(kv.Key);
        }
    }

    /// <summary>Puts every converted gun back exactly as the game had it (used before saves and loads).</summary>
    /// <summary>
    /// 1.3.2: the game lets a gun loading loose rounds from a box fire mid-reload when it still has a round (that
    /// cancels the reload: its shotguns). A converted magazine gun that a reload fills whole is a magazine swap, so
    /// no shot until the reload is done, like without this mod. Guns loaded a few rounds a cycle (RoundsPerReload,
    /// Gunsmith's tubes) keep the shotgun way.
    /// </summary>
    public static bool NoShotWhileReloading(Shoot gun)
    {
        if (!gun.reloading || !ConvertedGuns.TryGetValue(gun.Pointer, out var s)) return false;
        return gun.loadedPerReload >= s.Capacity;
    }

    public static void RestoreAll(string reason)
    {
        if (ConvertedGuns.Count == 0) return;
        foreach (var s in ConvertedGuns.Values)
        {
            try { Restore(s); } catch (Exception e) { Util.Warn("restore", e); }
        }
        ConvertedGuns.Clear();
        if (reason != "save") Plugin.L.LogInfo($"Guns restored ({reason}).");
    }

    // ------------------------------------------------------------------ which guns

    private static List<Shoot> OwnedGuns(out HashSet<IntPtr> set)
    {
        var list = new List<Shoot>();
        var seen = new HashSet<IntPtr>();
        void Add(Shoot g)
        {
            if (Util.Alive(g) && seen.Add(g.Pointer)) list.Add(g);
        }

        var sh = Refs.Shooter;
        Add(sh.AttachedGun);
        Add(sh.AkimboGun);

        // Held and holstered guns hang somewhere under the player.
        foreach (var g in Refs.Movement.GetComponentsInChildren<Shoot>(true)) Add(g);
        var pickup = Refs.Pickup;
        if (Util.Alive(pickup) && pickup.holsterSlots != null)
            foreach (var slot in pickup.holsterSlots)
                if (Util.Alive(slot))
                    foreach (var g in slot.GetComponentsInChildren<Shoot>(true)) Add(g);

        // Guns stored in the inventory grid.
        var items = Refs.Inventory.itemsInInventory;
        if (items != null)
        {
            foreach (var ii in items)
            {
                if (!Util.Alive(ii)) continue;
                var g = ii.shootScript;
                if (!Util.Alive(g)) g = ii.GetComponent<Shoot>();
                Add(g);
            }
        }

        set = seen;
        return list;
    }

    // ------------------------------------------------------------------ convert / restore

    private static void TryConvert(Shoot gun)
    {
        var types = gun.MagazineTypes;
        if (types == null || types.Length == 0) return;

        bool usesMagazines = false;
        for (int i = 0; i < types.Length; i++)
            if (Util.Alive(types[i]) && types[i].isMagazine) usesMagazines = true;
        if (!usesMagazines) return; // already loads loose rounds (shotguns etc.)

        // 1.3.0: another mod sizes this gun but can't tell yet (its parts aren't loaded): converted once it can.
        int modSize = Api.CapacityOf(gun);
        if (modSize < 0) return;

        // One entry per ammo type. Guns that take several magazines of the same ammo (e.g. 10- and 20-round)
        // would otherwise list the same box twice, and the HUD (Inventory3D.countMags) would count it twice.
        // During play the game only loops over this list or reads entry 0; index-based access only happens
        // while spawning/loading guns, and the original list is restored before every save and load.
        var entries = new List<ammobox>();
        var ammoTypes = new HashSet<int>();
        string ammoName = null;
        for (int i = 0; i < types.Length; i++)
        {
            var t = types[i];
            if (!Util.Alive(t)) continue;
            var entry = t.isMagazine ? BoxFor(t) : t;
            if (entry == null)
            {
                if (Unconvertible.Add(gun.Pointer))
                    Plugin.L.LogWarning($"{GunName(gun)}: no ammo box type found for its magazine '{t.gameObject.name}', left unchanged.");
                return;
            }
            if (!ammoTypes.Add(entry.ammoNumber)) continue;
            entries.Add(entry);
            ammoName ??= AmmoName(entry);
        }
        if (entries.Count == 0) return;

        var converted = new Il2CppReferenceArray<ammobox>(entries.Count);
        for (int i = 0; i < entries.Count; i++) converted[i] = entries[i];

        // Converted before (only undone for a save): its rounds are the player's. Else a gun just spawned, picked up
        // or loaded.
        bool first = !Logged.Contains(gun.Pointer);
        var s = new State
        {
            Gun = gun,
            Name = GunName(gun),
            Original = types,
            Converted = converted,
            OriginalLoaded = gun.loadedPerReload,
            OriginalAmmoCount = gun.AmmoCount,
            MagSize = MagSize(gun, types),
            Override = modSize,
            Trim = modSize > 0, // a new gun holds its base gun's magazine of rounds: only its own size stays
            Fresh = modSize > 0 && first,
            Deco = gun.currentMag
        };

        gun.MagazineTypes = converted;
        gun.loadedPerReload = RoundsPerCycle(s);
        gun.AmmoCount = s.Capacity;
        s.LastSize = s.Size;
        s.LastFromMod = s.Override > 0;
        if (Util.Alive(gun.currentMag)) gun.currentMag = null; // its rounds are already in CurrentAmmoCount
        ConvertedGuns[gun.Pointer] = s;

        // Conversions are undone before every save and re-applied after: only log the first time.
        if (Logged.Add(gun.Pointer))
            Plugin.L.LogInfo($"{s.Name}: now loads loose {ammoName ?? "ammo"} rounds (capacity {s.Capacity}" +
                             (s.Override > 0 ? ", its magazine size from another mod" : "") + ").");
    }

    /// <summary>Re-applies the conversion if the game changed something (e.g. a magazine was dragged onto the gun).</summary>
    private static void Enforce(State s)
    {
        var gun = s.Gun;
        if (!Util.Alive(gun) || gun.reloading) return;

        var mag = gun.currentMag;
        if (Util.Alive(mag))
        {
            // The game inserted a magazine (its rounds were added to the gun): keep it as the new decoration.
            if (Util.Alive(s.Deco) && s.Deco.Pointer != mag.Pointer && s.Deco.transform.IsChildOf(gun.transform))
                UnityEngine.Object.Destroy(s.Deco.gameObject);
            s.Deco = mag;
            s.MagSize = mag.ammoAmount;
            gun.currentMag = null;
            s.Trim = true; // only for a gun another mod sizes (below)
            s.Fresh = false; // the player's rounds: given back
        }

        if (gun.MagazineTypes == null || gun.MagazineTypes.Pointer != s.Converted.Pointer) gun.MagazineTypes = s.Converted;
        int modSize = Api.CapacityOf(gun);
        if (modSize >= 0) s.Override = modSize; // below 0: its size isn't known again yet, the last one stays
        int perCycle = RoundsPerCycle(s);
        if (gun.loadedPerReload != perCycle) gun.loadedPerReload = perCycle;
        int cap = s.Capacity, size = s.Size;
        bool fromMod = s.Override > 0;
        // Only a size another mod gave or gives (its magazine changed or came off; 1.3.0: a new gun, or a magazine put
        // in): the game's own magazines as before (the game itself adds the chamber round on a magazine swap).
        int over = gun.CurrentAmmoCount - (size + (Plugin.ChamberRound.Value ? 1 : 0));
        bool shrank = (fromMod || s.LastFromMod) && size < s.LastSize;
        bool waiting = false;
        if ((shrank || (s.Trim && fromMod)) && over > 0)
        {
            // 1.3.1: a new gun's extra rounds came with its base gun's magazine: gone, not into an ammo box.
            if (s.Fresh && !shrank) Discard(s, over);
            else waiting = !GiveBack(s, over);
        }
        if (!waiting)
        {
            s.LastSize = size;
            s.LastFromMod = fromMod;
            s.Trim = false;
            s.Fresh = false;
        }
        if (gun.AmmoCount != cap) gun.AmmoCount = cap;
    }

    /// <summary>1.3.1: a new gun holding more than the size another mod gives it: the rest are thrown away.</summary>
    private static void Discard(State s, int rounds)
    {
        s.Gun.CurrentAmmoCount -= rounds;
        ShowCount(s.Gun);
        Plugin.L.LogInfo($"{s.Name}: holds {s.Capacity}, the {rounds} round(s) over that it came with removed.");
    }

    /// <summary>1.3.1: the round count on the gun's inventory icon (the game only sets it when it changes the count).</summary>
    private static void ShowCount(Shoot gun)
    {
        try
        {
            var ii = gun.itemInfo;
            if (Util.Alive(ii)) ii.setAmmoInInv(gun.CurrentAmmoCount);
        }
        catch { }
    }

    /// <summary>
    /// A gun whose magazine got smaller (1.2.0: another mod gave it a smaller one) holding more rounds than its new
    /// capacity, or (1.3.0) one another mod sizes that got a magazine put in holding more than that size: the rest go
    /// back into the ammo boxes, as emptied magazines' rounds do. False: not now (the inventory or a loot window is
    /// open; tried again next tick).
    /// </summary>
    private static bool GiveBack(State s, int rounds)
    {
        var inv = Refs.Inventory;
        if (inv.invOn || inv.dragging || Util.Alive(inv.currentlyHeldItem) || Util.Alive(inv.currentlyDraggedItem)) return false;
        if (Util.Alive(Refs.Loot) && Refs.Loot.lootOn) return false;
        var gun = s.Gun;
        var types = s.Converted;
        if (rounds <= 0 || types == null || types.Length == 0) return true;
        var box = types[Mathf.Clamp(gun.selectedMagType, 0, types.Length - 1)];
        if (!Util.Alive(box) || BoxFor(box) == null) return true; // nowhere to put them: kept in the gun
        if (!Magazines.Store(inv, box, rounds)) return true;
        gun.CurrentAmmoCount -= rounds;
        ShowCount(gun);
        Plugin.L.LogInfo($"{s.Name}: holds {s.Capacity}, {rounds} round(s) over that back into your ammo boxes.");
        return true;
    }

    private static void Restore(State s)
    {
        var gun = s.Gun;
        if (!Util.Alive(gun)) return;

        gun.MagazineTypes = s.Original;
        // Saving in the middle of loading from a box: the game finishes that reload during the save, so keep
        // the rounds-per-cycle value it needs (this field isn't stored in save files).
        bool loadingFromBox = gun.reloading && Util.Alive(gun.magToload) && !gun.magToload.isMagazine;
        if (!loadingFromBox) gun.loadedPerReload = s.OriginalLoaded;

        if (!Util.Alive(gun.currentMag) && Util.Alive(s.Deco) && s.Deco.transform.IsChildOf(gun.transform))
        {
            // Exactly what Shoot.insertMag leaves behind: magazine linked, its count = the gun's count.
            // A gun with a bigger magazine from another mod (1.2.0) keeps its rounds: its capacity never under them.
            gun.currentMag = s.Deco;
            s.Deco.currentAmmoCount = gun.CurrentAmmoCount;
            gun.AmmoCount = Math.Max(s.Deco.ammoAmount, gun.CurrentAmmoCount);
        }
        else if (!Util.Alive(gun.currentMag))
        {
            gun.AmmoCount = Math.Max(s.OriginalAmmoCount, gun.CurrentAmmoCount);
        }
    }

    // ------------------------------------------------------------------ helpers

    private static int RoundsPerCycle(State s)
    {
        int mod = Api.ReloadOf(s.Gun); // 1.3.0: another mod's for this gun (Gunsmith: a tube loads round by round)
        if (mod > 0) return mod;
        int n = Plugin.RoundsPerReload.Value;
        return n > 0 ? n : s.Capacity;
    }

    /// <summary>Size of the magazine the gun uses (the inserted one, else its selected / first magazine type).</summary>
    private static int MagSize(Shoot gun, Il2CppReferenceArray<ammobox> types)
    {
        int cap = 0;
        var mag = gun.currentMag;
        if (Util.Alive(mag) && mag.isMagazine) cap = mag.ammoAmount;
        if (cap <= 0)
        {
            var t = types[Mathf.Clamp(gun.selectedMagType, 0, types.Length - 1)];
            if (Util.Alive(t) && t.isMagazine) cap = t.ammoAmount;
        }
        if (cap <= 0)
            for (int i = 0; i < types.Length && cap <= 0; i++)
                if (Util.Alive(types[i]) && types[i].isMagazine) cap = types[i].ammoAmount;
        if (cap <= 0) cap = Math.Max(gun.AmmoCount, 1);
        return cap;
    }

    /// <summary>The ammo-box prefab that holds the same ammo type as the given magazine.</summary>
    public static ammobox BoxFor(ammobox mag)
    {
        int type = mag.ammoNumber;
        if (BoxByAmmoType.TryGetValue(type, out var cached) && Util.Alive(cached)) return cached;

        GameObject prefab = null;
        try
        {
            var t = mag.ammotype;
            if (t != null && Util.Alive(t.boxPrefab)) prefab = t.boxPrefab;
        }
        catch { }

        if (!Util.Alive(prefab))
        {
            var all = Util.Alive(Refs.AmmoCtl) ? Refs.AmmoCtl.ammotypes : null;
            if (all != null && type >= 0 && type < all.Length)
            {
                var t = all[type];
                if (t != null && Util.Alive(t.boxPrefab)) prefab = t.boxPrefab;
            }
        }
        if (!Util.Alive(prefab)) return null;

        var box = prefab.GetComponent<ammobox>();
        if (!Util.Alive(box) || box.isMagazine) return null;
        BoxByAmmoType[type] = box;
        return box;
    }

    private static string AmmoName(ammobox box)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(box.choice)) return box.choice;
        }
        catch { }
        return box.gameObject.name;
    }

    private static string GunName(Shoot gun)
    {
        try
        {
            var ii = gun.itemInfo;
            if (Util.Alive(ii) && !string.IsNullOrWhiteSpace(ii.ItemName)) return ii.ItemName;
        }
        catch { }
        return gun.gameObject.name.Replace("(Clone)", "").Trim();
    }
}
