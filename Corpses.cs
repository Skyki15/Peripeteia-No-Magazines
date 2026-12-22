using System;
using System.Collections.Generic;
using UnityEngine;

namespace PeripeteiaNoMags;

/// <summary>
/// 1.4.0 (the user's idea): walk over a dead body and the rounds in its guns go into your ammo boxes, but only of
/// ammo types your own guns use (the guns you hold, have holstered or carry). A body with a 12 gauge shotgun and a
/// 9x19 pistol gives a player with only 9x19 guns the pistol's rounds; the shotgun keeps its shells until the player
/// owns a 12 gauge gun too.
///
/// A dead NPC's guns: the one in its hands (EnemyController.attachedGun, kept even after it falls out of the hand),
/// the ones in its inventory (inv.objectsContained) and on its holsters (GunPoints). "Over" the body = within
/// Reach of one of its ragdoll's bodies (the ragdoll falls away from the NPC's own transform).
/// </summary>
internal static class Corpses
{
    private const float Reach = 1.2f;      // metres, along the ground
    private const float Height = 2f;       // metres, up or down
    private const float Near = 10f;        // a body whose NPC is further than this isn't looked at closely
    private const float FindEvery = 2f;

    private static readonly List<EnemyController> Dead = new();
    private static readonly HashSet<IntPtr> NoRoomLogged = new();
    private static float _findAt;

    /// <summary>Four times a second (with the gun checks).</summary>
    public static void Tick()
    {
        if (!Plugin.CorpseAmmo.Value || !Util.Alive(Refs.Movement)) return;
        float now = Time.unscaledTime;
        if (now >= _findAt)
        {
            _findAt = now + FindEvery;
            Find();
        }
        if (Dead.Count == 0) return;

        Vector3 me = Refs.Movement.transform.position;
        HashSet<int> mine = null;
        foreach (var ec in Dead)
        {
            if (!Util.Alive(ec)) continue;
            if ((ec.transform.position - me).sqrMagnitude > Near * Near || !Over(ec, me)) continue;
            mine ??= MyAmmo();
            if (mine.Count == 0) return;
            Take(ec, mine);
        }
    }

    /// <summary>The dead NPCs of the level (looked up every FindEvery seconds).</summary>
    private static void Find()
    {
        Dead.Clear();
        foreach (var ec in UnityEngine.Object.FindObjectsOfType<EnemyController>())
        {
            if (!Util.Alive(ec)) continue;
            var hp = ec.health;
            if (Util.Alive(hp) && hp.dead) Dead.Add(ec);
        }
    }

    /// <summary>Is the player standing over this body? (bodies: its ragdoll's parts, else its own place)</summary>
    private static bool Over(EnemyController ec, Vector3 me)
    {
        if (Close(ec.transform.position, me)) return true;
        var hp = ec.health;
        if (Util.Alive(hp) && Close(hp.transform.position, me)) return true;
        foreach (var rb in ec.GetComponentsInChildren<Rigidbody>())
        {
            if (!Util.Alive(rb) || Util.Alive(rb.GetComponentInParent<Shoot>())) continue; // its guns don't count
            if (Close(rb.position, me)) return true;
        }
        return false;
    }

    private static bool Close(Vector3 at, Vector3 me)
    {
        float dx = at.x - me.x, dz = at.z - me.z, dy = at.y - me.y;
        return dx * dx + dz * dz <= Reach * Reach && Mathf.Abs(dy) <= Height;
    }

    /// <summary>The ammo numbers the player's own guns take.</summary>
    private static HashSet<int> MyAmmo()
    {
        var set = new HashSet<int>();
        foreach (var g in Guns.OwnedList)
        {
            if (!Util.Alive(g)) continue;
            if (Util.Alive(g.currentMag)) set.Add(g.currentMag.ammoNumber);
            var types = g.MagazineTypes;
            if (types == null) continue;
            for (int i = 0; i < types.Length; i++)
                if (Util.Alive(types[i])) set.Add(types[i].ammoNumber);
        }
        return set;
    }

    private static void Take(EnemyController ec, HashSet<int> mine)
    {
        foreach (var gun in GunsOf(ec))
        {
            if (gun.CurrentAmmoCount <= 0 || Guns.Owned.Contains(gun.Pointer)) continue; // empty, or picked up by the player
            var type = Unload.AmmoOf(gun);
            if (type == null || !mine.Contains(type.ammoNumber)) continue;
            int rounds = gun.CurrentAmmoCount;
            int n = Unload.Empty(gun, type);
            if (n > 0)
                Plugin.L.LogInfo($"Took {Unload.Rounds(n)} out of the dead {Name(ec)}'s {Unload.GunName(gun)}.");
            else if (NoRoomLogged.Add(gun.Pointer))
                Plugin.L.LogInfo($"No room for the {Unload.Rounds(rounds)} in the dead {Name(ec)}'s {Unload.GunName(gun)}.");
        }
    }

    private static List<Shoot> GunsOf(EnemyController ec)
    {
        var list = new List<Shoot>();
        var seen = new HashSet<IntPtr>();
        void Add(Shoot g)
        {
            if (Util.Alive(g) && seen.Add(g.Pointer)) list.Add(g);
        }
        void AddItem(ItemInfo it)
        {
            if (!Util.Alive(it)) return;
            var g = it.shootScript;
            Add(Util.Alive(g) ? g : it.GetComponent<Shoot>());
        }

        Add(ec.attachedGun);
        var inv = ec.inv;
        var items = Util.Alive(inv) ? inv.objectsContained : null;
        if (items != null)
            for (int i = 0; i < items.Count; i++) AddItem(items[i]);
        var points = ec.GunPoints;
        if (points != null)
            for (int i = 0; i < points.Length; i++)
                if (Util.Alive(points[i]))
                    foreach (var g in points[i].GetComponentsInChildren<Shoot>(true)) Add(g);
        foreach (var g in ec.GetComponentsInChildren<Shoot>(true)) Add(g);
        return list;
    }

    private static string Name(EnemyController ec) => ec.gameObject.name.Replace("(Clone)", "").Trim();
}
