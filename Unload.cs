using System;
using UnityEngine;

namespace PeripeteiaNoMags;

/// <summary>
/// Hold the interact key on a loaded gun lying in the world to empty its rounds into your ammo boxes;
/// a short tap still picks the gun up as usual.
///
/// How the game's own interaction works (ObjectHighlight.Update): while the interact key is held, holdTimer
/// counts up and after 0.2 s the object starts being dragged; on release, if holdTimer &lt; 0.2, nothing is being
/// dragged and interactCooldown &lt;= 0, it calls Interaction.Interact() = pick up. So for a loaded world gun we
/// keep holdTimer at 0 (no dragging), run our own hold timer, and after unloading keep interactCooldown above 0
/// until the key is released (no pickup).
///
/// The prompt ("Press F to pick up X") is the string returned by Interaction.Display(); a Harmony postfix adds
/// our line to it (see Patches), so the game shows it in its own prompt.
/// </summary>
internal static class Unload
{
    private static ObjectHighlight _highlight;
    private static float _nextFind;

    private static IntPtr _target;
    private static bool _holding;
    private static float _held;
    private static bool _done;
    private static bool _cooldownTaken;
    private static float _savedCooldown;
    private static IntPtr _reasonLoggedFor;

    private static string _flash;
    private static IntPtr _flashGun;
    private static float _flashUntil;

    private static float HoldTime => Mathf.Clamp(Plugin.UnloadHoldTime.Value, 0.25f, 3f);

    public static void LateTick()
    {
        var oh = Highlighter();
        if (!Plugin.UnloadWeapons.Value || oh == null)
        {
            ReleaseKey(oh);
            return;
        }

        var bind = oh.interactBind;
        if (!Util.Alive(bind)) return;
        bool down = bind.down();
        if (!down) ReleaseKey(oh);

        var sel = oh.objectSelected;
        var gun = Util.Alive(sel) ? sel.GetComponentInParent<Shoot>() : null;
        string why = Util.Alive(gun) ? WhyNotUnloadable(gun) : "no gun";
        if (why != null) gun = null;

        IntPtr ptr = gun?.Pointer ?? IntPtr.Zero;
        if (ptr != _target)
        {
            _target = ptr;
            _held = 0f;
        }
        _holding = down && gun != null;

        // Holding the key on a gun we leave alone: say why in the log (once per gun) to make problems easy to spot.
        var looked = Util.Alive(sel) ? sel.GetComponentInParent<Shoot>() : null;
        if (down && Util.Alive(looked) && why != null && why != "no gun" && _reasonLoggedFor != looked.Pointer)
        {
            _reasonLoggedFor = looked.Pointer;
            Plugin.L.LogInfo($"Hold on {GunName(looked)}: not unloading ({why}).");
        }
        if (gun == null) return;

        int rounds = gun.CurrentAmmoCount;
        if (down && !oh.isDragging && (rounds > 0 || _done))
        {
            oh.holdTimer = 0f; // don't let the game start dragging the gun around
            if (!_done)
            {
                _held += Time.unscaledDeltaTime;
                if (_held >= HoldTime)
                {
                    int n = DoUnload(gun);
                    _done = true;
                    Flash(gun, n > 0 ? $"Unloaded {Rounds(n)}" : "Nothing could be unloaded");
                }
            }
            if (_done) BlockPickupUntilRelease(oh);
        }
    }

    /// <summary>Extra prompt text for Interaction.Display() (Harmony postfix), or null to leave it unchanged.</summary>
    public static string PromptFor(Interaction it)
    {
        if (!Plugin.Enabled.Value || !Plugin.UnloadWeapons.Value || !Util.Alive(it)) return null;
        var gun = it.GetComponentInParent<Shoot>();
        if (!Util.Alive(gun) || WhyNotUnloadable(gun) != null) return null;

        if (_flashGun == gun.Pointer && Time.unscaledTime < _flashUntil) return "\n" + _flash;
        int rounds = gun.CurrentAmmoCount;
        if (rounds <= 0) return " (empty)";
        if (_holding && gun.Pointer == _target && !_done && _held > 0.08f) return "\nUnloading " + Bar(_held / HoldTime);
        return $"\nHold {KeyName(it.interactBind)} to unload ({Rounds(rounds)})";
    }

    /// <summary>Null if the gun lies in the world and can be unloaded; otherwise the reason it's left alone.</summary>
    private static string WhyNotUnloadable(Shoot gun)
    {
        if (Guns.Owned.Contains(gun.Pointer)) return "it's yours";
        if (!Util.Alive(gun.itemInfo) && !Util.Alive(gun.GetComponent<ItemInfo>())) return "not an item";
        var holder = gun.GetComponentInParent<HealthScript>();
        if (Util.Alive(holder) && !holder.dead) return "someone is holding it";
        return null;
    }

    /// <summary>Key released (or feature off): give the game its normal interaction back.</summary>
    private static void ReleaseKey(ObjectHighlight oh)
    {
        if (_cooldownTaken && Util.Alive(oh)) oh.interactCooldown = _savedCooldown;
        _cooldownTaken = false;
        _held = 0f;
        _done = false;
        _holding = false;
    }

    private static void BlockPickupUntilRelease(ObjectHighlight oh)
    {
        if (!_cooldownTaken)
        {
            _savedCooldown = oh.interactCooldown;
            _cooldownTaken = true;
        }
        oh.interactCooldown = 1f;
    }

    private static ObjectHighlight Highlighter()
    {
        if (Util.Alive(_highlight)) return _highlight;
        if (Time.unscaledTime < _nextFind) return null;
        _nextFind = Time.unscaledTime + 1f;
        var pm = Refs.Movement;
        _highlight = Util.Alive(pm) && Util.Alive(pm.hilite) ? pm.hilite : UnityEngine.Object.FindObjectOfType<ObjectHighlight>();
        return Util.Alive(_highlight) ? _highlight : null;
    }

    private static int DoUnload(Shoot gun)
    {
        int rounds = Empty(gun, AmmoOf(gun));
        if (rounds > 0) Plugin.L.LogInfo($"Unloaded {Rounds(rounds)} from {GunName(gun)}.");
        return rounds;
    }

    /// <summary>The ammo type a gun is loaded with: the inserted magazine, else the selected or first type it takes.</summary>
    internal static ammobox AmmoOf(Shoot gun)
    {
        if (Util.Alive(gun.currentMag)) return gun.currentMag;
        var types = gun.MagazineTypes;
        if (types == null || types.Length == 0) return null;
        int sel = Mathf.Clamp(gun.selectedMagType, 0, types.Length - 1);
        if (Util.Alive(types[sel])) return types[sel];
        for (int i = 0; i < types.Length; i++)
            if (Util.Alive(types[i])) return types[i];
        return null;
    }

    /// <summary>Moves all of a gun's rounds into the player's ammo boxes (0 if there's no room or no type).</summary>
    internal static int Empty(Shoot gun, ammobox type)
    {
        int rounds = gun.CurrentAmmoCount;
        if (rounds <= 0 || type == null) return 0;

        var inv = Refs.Inventory;
        if (!Magazines.Store(inv, type, rounds)) return 0;

        // A world gun with a magazine in it keeps the magazine's count equal to the gun's (Shoot.insertMag).
        gun.CurrentAmmoCount = 0;
        if (Util.Alive(gun.currentMag)) gun.currentMag.currentAmmoCount = 0;
        try { if (Util.Alive(gun.itemInfo)) gun.itemInfo.setAmmoInInv(0); } catch { }
        try { if (Util.Alive(gun.beltObject)) gun.beltObject.setBeltCount(0); } catch { }
        try { if (Util.Alive(inv.PickupSound)) inv.playInventoryAudio(inv.PickupSound, true); } catch { }
        return rounds;
    }

    private static void Flash(Shoot gun, string text)
    {
        _flash = text;
        _flashGun = gun.Pointer;
        _flashUntil = Time.unscaledTime + 1.5f;
    }

    internal static string Rounds(int n) => n == 1 ? "1 round" : $"{n} rounds";

    private static string Bar(float progress)
    {
        int filled = Mathf.Clamp(Mathf.RoundToInt(progress * 10f), 0, 10);
        return "[" + new string('#', filled) + new string('-', 10 - filled) + "]";
    }

    private static string KeyName(Keybind bind)
    {
        try
        {
            var codes = Util.Alive(bind) ? bind.codes : null;
            if (codes != null)
                for (int i = 0; i < codes.Length; i++)
                    if (codes[i] != KeyCode.None) return codes[i].ToString();
        }
        catch { }
        return "the interact key";
    }

    internal static string GunName(Shoot gun)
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
