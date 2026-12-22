using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace PeripeteiaNoMags;

/// <summary>
/// No Magazines: guns load loose rounds straight from your ammo boxes, and magazines you pick up are emptied
/// into your ammo boxes. Uses the game's own loose-round reload code (the one shotguns use).
/// </summary>
[BepInPlugin(Guid, Name, Version)]
public class Plugin : BasePlugin
{
    public const string Guid = "community.peripeteia.nomags";
    public const string Name = "Peripeteia No Magazines";
    public const string Version = "1.4.0";

    internal static ManualLogSource L;
    internal static ConfigEntry<bool> Enabled;
    internal static ConfigEntry<bool> ConvertMagazines;
    internal static ConfigEntry<int> RoundsPerReload;
    internal static ConfigEntry<bool> ChamberRound;
    internal static ConfigEntry<bool> UnloadWeapons;
    internal static ConfigEntry<float> UnloadHoldTime;
    internal static ConfigEntry<bool> CorpseAmmo;

    public override void Load()
    {
        L = Log;
        Enabled = Config.Bind("General", "Enabled", true,
            "Guns load loose rounds from your ammo boxes instead of magazines.");
        ConvertMagazines = Config.Bind("General", "ConvertMagazines", true,
            "Magazines you pick up are emptied into your ammo boxes and removed (when the inventory is closed).");
        RoundsPerReload = Config.Bind("General", "RoundsPerReload", 0,
            "0 = one reload fills the gun completely (like swapping a magazine). " +
            "1 or more = load that many rounds per reload cycle, one cycle after another (shotgun style).");
        ChamberRound = Config.Bind("General", "ChamberRound", false,
            "Give guns that keep a round in the chamber one extra round of capacity (e.g. 20 + 1 = 21), " +
            "like the game does when you swap magazines. Off = capacity is exactly the magazine size.");
        UnloadWeapons = Config.Bind("Unload", "Enabled", true,
            "Look at a loaded gun lying in the world: tap the interact key to pick it up, " +
            "hold it to empty the gun's rounds into your ammo boxes instead.");
        UnloadHoldTime = Config.Bind("Unload", "HoldTime", 0.5f,
            "How long to hold the interact key to unload a gun, in seconds (0.25 - 3).");

        CorpseAmmo = Config.Bind("Corpses", "PickUpAmmo", true,
            "Walk over a dead body to take the rounds out of its guns into your ammo boxes, but only of ammo types " +
            "your own guns use (the guns you hold, have holstered or carry). The rest stays in its guns.");

        Patches.Apply();

        ClassInjector.RegisterTypeInIl2Cpp<NoMagsBehaviour>();
        var go = new GameObject("PeripeteiaNoMags");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<NoMagsBehaviour>();

        Log.LogInfo($"{Name} {Version} loaded (enabled={Enabled.Value}, convertMagazines={ConvertMagazines.Value}, " +
                    $"roundsPerReload={RoundsPerReload.Value}, chamberRound={ChamberRound.Value}).");
    }
}

public class NoMagsBehaviour : MonoBehaviour
{
    public NoMagsBehaviour(IntPtr ptr) : base(ptr) { }

    private float _nextTick;
    private bool _wasActive;
    private static bool _active;

    public void Update()
    {
        try { Refs.Refresh(); } catch (Exception e) { Util.Warn("refs", e); }
        try { NewBoxes.Process(); } catch (Exception e) { Util.Warn("boxes", e); }

        bool active = _active = Plugin.Enabled.Value && Refs.InLevel && !Refs.Busy();
        if (!active)
        {
            // Switched off in the config while playing: put the guns back the way the game had them.
            if (_wasActive && !Plugin.Enabled.Value) Guns.RestoreAll("disabled");
            _wasActive = false;
            return;
        }
        _wasActive = true;

        if (Time.unscaledTime < _nextTick) return;
        _nextTick = Time.unscaledTime + 0.25f;
        try { Guns.Tick(); } catch (Exception e) { Util.Warn("guns", e); }
        try { Magazines.Tick(); } catch (Exception e) { Util.Warn("magazines", e); }
        try { Corpses.Tick(); } catch (Exception e) { Util.Warn("corpses", e); }
    }

    // After the game's own ObjectHighlight.Update has handled the interact key this frame.
    public void LateUpdate()
    {
        if (!_active) return;
        try { Unload.LateTick(); } catch (Exception e) { Util.Warn("unload", e); }
    }
}
