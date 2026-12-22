using System;
using System.Reflection;
using HarmonyLib;

namespace PeripeteiaNoMags;

/// <summary>
/// Before every save or load, put all guns back exactly as the game expects them (magazine linked and synced,
/// original magazine types). The conversion is re-applied a moment later. That way save files stay vanilla
/// and the mod can be removed at any time.
/// </summary>
internal static class Patches
{
    private static Harmony _harmony;

    public static void Apply()
    {
        _harmony = new Harmony(Plugin.Guid);
        var prefix = new HarmonyMethod(typeof(Patches), nameof(BeforeSaveOrLoad));

        int hooked = 0;
        if (TryPatch(AccessTools.Method(typeof(SaveHandler), nameof(SaveHandler.SaveProcedure)), prefix)) hooked++;
        if (TryPatch(AccessTools.Method(typeof(SaveHandler), nameof(SaveHandler.LoadProcedure)), prefix)) hooked++;
        foreach (var m in typeof(SaveVersionController).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            if ((m.Name == "Save" || m.Name == "Load") && TryPatch(m, prefix)) hooked++;

        // The pickup prompt ("Press F to pick up X") is the string Interaction.Display() returns; ObjectHighlight
        // puts it on screen whenever it changes. Our postfix adds the "Hold F to unload" line to it.
        bool prompt = TryPatch(AccessTools.Method(typeof(Interaction), nameof(Interaction.Display)),
            null, new HarmonyMethod(typeof(Patches), nameof(DisplayPostfix)));

        // 1.3.2: every shot (player's and others') goes through Shoot.Fire(Vector3, LayerMask, Int32, Boolean).
        bool fire = TryPatch(AccessTools.Method(typeof(Shoot), nameof(Shoot.Fire),
                new[] { typeof(UnityEngine.Vector3), typeof(UnityEngine.LayerMask), typeof(int), typeof(bool) }),
            new HarmonyMethod(typeof(Patches), nameof(BeforeFire)));

        Plugin.L.LogInfo($"Save/load hooks installed: {hooked}, unload prompt hook: {prompt}, reload fire hook: {fire}");
    }

    private static bool _blockLogged;

    /// <summary>No shot from a converted magazine gun in the middle of a reload (see Guns.NoShotWhileReloading).</summary>
    private static bool BeforeFire(Shoot __instance)
    {
        try
        {
            if (!Plugin.Enabled.Value || !Guns.NoShotWhileReloading(__instance)) return true;
            if (!_blockLogged)
            {
                _blockLogged = true;
                Plugin.L.LogInfo("A shot during a magazine-style reload was held back (the reload finishes first).");
            }
            return false;
        }
        catch (Exception e) { Util.Warn("fire", e); return true; }
    }

    private static void DisplayPostfix(Interaction __instance, ref string __result)
    {
        try
        {
            var extra = Unload.PromptFor(__instance);
            if (extra != null) __result = (__result ?? "") + extra;
        }
        catch (Exception e) { Util.Warn("prompt", e); }
    }

    private static bool TryPatch(MethodBase method, HarmonyMethod prefix, HarmonyMethod postfix = null)
    {
        if (method == null) return false;
        try
        {
            _harmony.Patch(method, prefix, postfix);
            return true;
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Could not hook {method.DeclaringType?.Name}.{method.Name}: {e.Message}");
            return false;
        }
    }

    private static void BeforeSaveOrLoad()
    {
        try { Guns.RestoreAll("save"); }
        catch (Exception e) { Util.Warn("save-hook", e); }
    }
}
