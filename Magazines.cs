using System;
using System.Collections.Generic;
using UnityEngine;

namespace PeripeteiaNoMags;

/// <summary>
/// Empties magazines in the player's inventory into ammo boxes and removes the magazines, using the same steps
/// the game uses when an ammo box runs empty. Only runs while the inventory and loot windows are closed.
/// </summary>
internal static class Magazines
{
    public static void Tick()
    {
        if (!Plugin.ConvertMagazines.Value) return;
        var inv = Refs.Inventory;
        if (inv.invOn || inv.dragging || Util.Alive(inv.currentlyHeldItem) || Util.Alive(inv.currentlyDraggedItem)) return;
        if (Util.Alive(Refs.Loot) && Refs.Loot.lootOn) return;

        var mags = inv.magazines;
        if (mags == null || mags.Count == 0) return;
        var snapshot = new List<ammobox>();
        for (int i = 0; i < mags.Count; i++) snapshot.Add(mags[i]);

        int emptied = 0, rounds = 0;
        foreach (var mag in snapshot)
        {
            try
            {
                if (!Util.Alive(mag) || !mag.isMagazine) continue;
                if (mag.GetComponentInParent<Shoot>() != null) continue; // sits in a gun
                int n = Math.Max(0, mag.currentAmmoCount);
                if (n > 0 && !Store(inv, mag, n)) continue; // keep it if the rounds can't go anywhere
                Remove(inv, mag);
                emptied++;
                rounds += n;
            }
            catch (Exception e) { Util.Warn("magazine", e); }
        }
        if (emptied > 0) Plugin.L.LogInfo($"Emptied {emptied} magazine(s) into loose ammo ({rounds} rounds).");
    }

    /// <summary>
    /// Puts rounds into existing boxes of the same ammo type (up to their limit), the rest into new boxes.
    /// <paramref name="mag"/> only supplies the ammo type: any magazine or ammo box of that type works.
    /// </summary>
    internal static bool Store(Inventory3D inv, ammobox mag, int rounds)
    {
        var boxes = inv.ammoBoxes;
        if (boxes != null)
        {
            for (int i = 0; i < boxes.Count && rounds > 0; i++)
            {
                var box = boxes[i];
                if (!Util.Alive(box) || box.isMagazine || box.ammoNumber != mag.ammoNumber) continue;
                int space = (box.ammoLimit > 0 ? box.ammoLimit : int.MaxValue) - box.currentAmmoCount;
                if (space <= 0) continue;
                int n = Math.Min(space, rounds);
                box.currentAmmoCount += n;
                box.ammoAmount = box.currentAmmoCount; // boxes keep both in sync (see Inventory3D.manipulateGun)
                if (Util.Alive(box.iteminfo)) box.iteminfo.setAmmoInInv(box.currentAmmoCount);
                rounds -= n;
            }
        }
        if (rounds <= 0) return true;

        var prefab = Guns.BoxFor(mag);
        if (prefab == null) return false;
        int perBox = prefab.ammoLimit > 0 ? prefab.ammoLimit : rounds;
        while (rounds > 0)
        {
            int n = Math.Min(perBox, rounds);
            if (!NewBoxes.Create(prefab.gameObject, n)) return false;
            rounds -= n;
        }
        return true;
    }

    /// <summary>Same removal steps the game does in Shoot.insertMag when an ammo box is used up.</summary>
    private static void Remove(Inventory3D inv, ammobox mag)
    {
        var ii = Util.Alive(mag.iteminfo) ? mag.iteminfo : mag.GetComponent<ItemInfo>();
        if (Util.Alive(ii))
        {
            try { ii.removeFromHotslots(); } catch (Exception e) { Util.Warn("hotslots", e); }
            inv.removeItem(ii);
            var copy = ii.InventoryCopy;
            if (Util.Alive(copy)) UnityEngine.Object.Destroy(copy.gameObject);
            var preview = ii.previewCopy;
            if (Util.Alive(preview)) UnityEngine.Object.Destroy(preview.gameObject);
        }
        UnityEngine.Object.Destroy(mag.gameObject);
    }
}

/// <summary>Creates a new ammo box in front of the player, sets its round count and lets the game pick it up.</summary>
internal static class NewBoxes
{
    private sealed class Pending
    {
        public GameObject Go;
        public int Rounds;
        public int Frame;
        public bool PickedUp;
    }

    private static readonly List<Pending> Queue = new();

    public static bool Create(GameObject prefab, int rounds)
    {
        var obj = UnityEngine.Object.Instantiate(prefab.Cast<UnityEngine.Object>(), DropPoint(), Quaternion.identity);
        var go = obj?.TryCast<GameObject>();
        if (!Util.Alive(go)) return false;
        if (!go.activeSelf) go.SetActive(true);
        // Its own Start() sets the default count first; ours is applied a few frames later.
        Queue.Add(new Pending { Go = go, Rounds = rounds, Frame = Time.frameCount + 3 });
        return true;
    }

    public static void Process()
    {
        for (int i = Queue.Count - 1; i >= 0; i--)
        {
            var p = Queue[i];
            if (Time.frameCount < p.Frame) continue;
            if (!Util.Alive(p.Go))
            {
                Queue.RemoveAt(i);
                continue;
            }

            var box = p.Go.GetComponent<ammobox>();
            var item = p.Go.GetComponent<ItemInfo>();
            if (!p.PickedUp)
            {
                if (Util.Alive(box))
                {
                    box.ammoAmount = p.Rounds;
                    box.currentAmmoCount = p.Rounds;
                }
                if (Util.Alive(item))
                {
                    item.setAmmoInInv(p.Rounds);
                    try { item.pickupitem(); } catch (Exception e) { Util.Warn("pickup", e); }
                }
                p.PickedUp = true;
                p.Frame = Time.frameCount + 20;
                continue;
            }

            Queue.RemoveAt(i);
            bool inInventory = false;
            try
            {
                var inv = Refs.Inventory;
                inInventory = Util.Alive(item) && (item.successfullyPlaced ||
                              (Util.Alive(inv) && inv.itemsInInventory != null && inv.itemsInInventory.Contains(item)));
            }
            catch { }
            if (!inInventory)
                Plugin.L.LogInfo($"No room in the inventory: a box with {p.Rounds} rounds is on the floor in front of you.");
        }
    }

    private static Vector3 DropPoint()
    {
        var cam = Camera.main;
        if (!Util.Alive(cam)) return Refs.Movement.transform.position + Vector3.up;
        var view = cam.transform;
        float dist = 0.9f;
        if (Physics.Raycast(view.position, view.forward, out RaycastHit hit, 1.2f, -1, QueryTriggerInteraction.Ignore))
            dist = Mathf.Max(0.25f, hit.distance - 0.3f);
        return view.position + view.forward * dist;
    }
}
