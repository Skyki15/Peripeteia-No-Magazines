using System;
using System.Collections.Generic;

namespace PeripeteiaNoMags;

/// <summary>
/// For other mods (1.2.0): a gun's magazine size from somewhere else. Gunsmith uses it so the Tarkov magazine on one
/// of its guns sets that gun's capacity. A source returns the magazine size for a gun it knows and 0 for any other
/// (No Magazines' own size then); the first source with a size wins. It is asked four times a second for every gun
/// the player owns, so keep it cheap. A change applies at once; if the gun then holds more rounds than its new
/// capacity, the rest go back into the ammo boxes, and so do a new gun's rounds over the size its source gives it
/// (1.3.0). Callable by reflection, so no reference to this mod is needed:
/// type "PeripeteiaNoMags.Api", static method "AddCapacitySource(Func&lt;Shoot, int&gt;)".
/// 1.3.0: a capacity source may return a negative number for a gun it knows but can't size yet (its parts aren't
/// loaded yet, for example): the gun then waits for its size instead of taking No Magazines' own. And
/// "AddReloadSource(Func&lt;Shoot, int&gt;)": how many rounds one reload cycle loads into a gun (1 for a shotgun's
/// tube), 0 for No Magazines' own (its RoundsPerReload setting).
/// </summary>
public static class Api
{
    private static readonly List<Func<Shoot, int>> Sources = new(), ReloadSources = new();
    private static readonly HashSet<string> Failed = new();

    public static void AddCapacitySource(Func<Shoot, int> source) => Add(Sources, source, "Magazine sizes");

    public static void AddReloadSource(Func<Shoot, int> source) => Add(ReloadSources, source, "Rounds per reload");

    private static void Add(List<Func<Shoot, int>> list, Func<Shoot, int> source, string what)
    {
        if (source is null || list.Contains(source)) return;
        list.Add(source);
        Plugin.L?.LogInfo($"{what} from another mod: {Who(source)}.");
    }

    /// <summary>The magazine size a source gives this gun: 0 = none, below 0 = its source can't tell yet.</summary>
    internal static int CapacityOf(Shoot gun) => Ask(Sources, gun, "capacity", true);

    /// <summary>The rounds one reload cycle loads into this gun from a source, or 0.</summary>
    internal static int ReloadOf(Shoot gun) => Ask(ReloadSources, gun, "reload", false);

    private static int Ask(List<Func<Shoot, int>> list, Shoot gun, string what, bool negative)
    {
        for (int i = 0; i < list.Count; i++)
        {
            try
            {
                int n = list[i](gun);
                if (n > 0 || (negative && n < 0)) return n;
            }
            catch (Exception e)
            {
                string who = Who(list[i]);
                if (Failed.Add(what + " " + who)) Util.Warn(what + " source " + who, e);
            }
        }
        return 0;
    }

    private static string Who(Func<Shoot, int> source) => source.Method.DeclaringType?.Assembly.GetName().Name ?? "?";
}
