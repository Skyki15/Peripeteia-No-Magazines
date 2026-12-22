Peripeteia No Magazines 1.4.0
=============================

No more juggling magazines. Your guns load loose rounds straight from your
ammo boxes, the way the game's shotguns already do:

- Reloading takes rounds out of the matching ammo box in your inventory.
  One reload tops the gun up completely, like swapping a magazine, and
  no rounds are left behind in half-empty magazines. As with a
  magazine, the gun can't fire until the reload is done.
- Magazines you pick up are emptied into your ammo boxes and removed
  (as soon as the inventory is closed). Boxes of the same ammo type are
  filled up first; the rest goes into new boxes.
- Unloading guns: look at a loaded gun lying in the world (for example
  one an enemy dropped). Tap the interact key to pick it up as usual, or
  hold it to empty the gun's rounds into your ammo boxes instead. The
  game's own prompt shows "Hold F to unload (X rounds)".
- The gun's capacity is exactly its magazine size (no extra round in the
  chamber, see SETTINGS).
- Other mods can set a gun's magazine size (since 1.2.0). Gunsmith does:
  the Tarkov magazine on one of its guns sets that gun's capacity. A gun
  that gets a smaller magazine puts the rounds over its size back into
  your ammo boxes; a new gun keeps only as many as its magazine holds.
  Since 1.3.0 such a mod can also make a gun load round by round (a
  shotgun's tube, for example).
- Walk over a dead body and the rounds in its guns go into your ammo
  boxes, but only of ammo types your own guns use (the guns you hold,
  have holstered or carry). With only 9x19 guns, a body with a 12 gauge
  shotgun and a 9x19 pistol gives you the pistol's rounds; the shells
  stay in the shotgun. Can be switched off (Corpses, PickUpAmmo).
- The magazine model stays on the gun, so nothing looks different.

Only your own guns change. Enemies reload with the same code and are left
alone.

Save files stay vanilla: right before every save or load, the mod puts
every gun back exactly the way the game expects it, then converts them
again afterwards. You can remove the mod at any time.


REQUIREMENTS
------------
- Peripeteia (Steam, PC).
- BepInEx 6 bleeding edge, build 793, Unity IL2CPP x64 (the version the
  mod was tested with). The file is
      BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793+dbc82f0.zip
  from https://builds.bepinex.dev/projects/bepinex_be
  BepInEx 5 and the "Unity.Mono" versions do NOT work: the game is IL2CPP.


INSTALLATION
------------
1. Open the game folder: in Steam, right-click Peripeteia > Manage >
   Browse local files (the folder with Peripeteia.exe in it).
2. Extract the BepInEx zip into that folder. Next to Peripeteia.exe there
   is now a BepInEx folder, a dotnet folder, winhttp.dll and
   doorstop_config.ini.
3. Start the game once, wait for the main menu, then quit. The first start
   takes a few minutes and needs an internet connection: BepInEx downloads
   Unity's engine libraries once and builds the files mods need from them.
   After that it works offline. A black console window with BepInEx's log
   opens together with the game; that is normal.
4. Extract this mod's zip into the game folder too, so the mod ends up at
       Peripeteia\BepInEx\plugins\PeripeteiaNoMags\PeripeteiaNoMags.dll
5. Start the game. The console (and BepInEx\LogOutput.log) now shows
       Peripeteia No Magazines 1.4.0 loaded

Steam Deck / Linux (Proton): BepInEx only loads with this in the game's
launch options (Steam > right-click Peripeteia > Properties > General >
Launch options):
    WINEDLLOVERRIDES="winhttp=n,b" %command%

To hide the console window: in BepInEx\config\BepInEx.cfg, under
[Logging.Console], set Enabled = false.


SETTINGS
--------
The file BepInEx\config\community.peripeteia.nomags.cfg is created on the
first start (edit it while the game is closed):

[General]
- Enabled           On/off for the whole mod. Default on.
- ConvertMagazines  Empty picked-up magazines into ammo boxes. Default on.
- RoundsPerReload   0 = one reload fills the gun completely (default).
                    1 or more = load that many rounds per reload cycle,
                    one cycle after another, shotgun style.
- ChamberRound      Give guns that keep a round in the chamber one extra
                    round of capacity (e.g. 20 + 1 = 21), like the game
                    does when you swap magazines. Default off.

[Unload]
- Enabled           Hold the interact key on a gun in the world to unload
                    it. Default on.
- HoldTime          How long to hold the key, in seconds (0.25 - 3).
                    Default 0.5.

[Corpses]
- PickUpAmmo        Walk over a dead body to take the rounds of your
                    ammo types out of its guns. Default on.

With the Peripeteia Mod Configurator installed, the same settings are in
its menu (F9) and can be changed in-game.


FOR MOD MAKERS
--------------
Since 1.2.0 another mod can give guns their magazine size. Call this
static method once, by reflection (no reference to this mod needed):
    PeripeteiaNoMags.Api.AddCapacitySource(Func<Shoot, int> source)
in the assembly PeripeteiaNoMags. The source returns the magazine size
for a gun it knows and 0 for any other (the gun's own size then). It is
asked four times a second for every gun the player owns, so keep it
cheap. A new size applies at once.

Since 1.3.0 a source can return a negative number for a gun it knows
but can't size yet (its parts aren't loaded yet, for example): the gun
waits for its size instead of taking its own. A new gun holding more
rounds than the size a source gives it keeps only that many (since
1.3.1; 1.3.0 put the rest into the player's ammo boxes). And a second
static method:
    PeripeteiaNoMags.Api.AddReloadSource(Func<Shoot, int> source)
The source returns how many rounds one reload cycle loads into a gun (1
for a shotgun's tube), or 0 for the RoundsPerReload setting.


UNINSTALL
---------
Delete the folder BepInEx\plugins\PeripeteiaNoMags (and, if you like, the
file BepInEx\config\community.peripeteia.nomags.cfg). Your saves keep
working: they never contain anything from this mod.


CHANGELOG
---------
1.4.0  Walk over a dead body to take the rounds out of its guns, only
       of ammo types your own guns use ([Corpses] PickUpAmmo).
1.3.2  A gun can't fire in the middle of a reload any more (the game's
       shotgun rule let it, which cancelled the reload). Guns that load
       a few rounds a cycle (RoundsPerReload, Gunsmith's tubes) still
       can, like the game's shotguns.
1.3.1  For Gunsmith 0.9.2. A new gun with more rounds than the magazine
       size another mod gives it keeps only that many: no more extra
       ammo box. The round count on a gun's inventory icon is right
       after the mod changes it (it showed the old count).
1.3.0  For Gunsmith 0.9.1. A new gun comes with its base gun's magazine
       of rounds: the rounds over the magazine size another mod gives it
       now go back into your ammo boxes too (once the inventory is
       closed). Other mods can make a gun load round by round (see FOR
       MOD MAKERS); Gunsmith's tubes and fixed magazines do. A gun whose
       size another mod can't tell yet waits for it.
1.2.0  Other mods can set a gun's magazine size (see FOR MOD MAKERS).
       Gunsmith 0.9.0 uses it: the Tarkov magazine on one of its guns
       sets that gun's capacity. A gun that gets a smaller magazine
       puts the rounds over its new capacity back into your ammo boxes
       (once the inventory is closed). Saving keeps the rounds of a
       magazine bigger than the game's.
1.1.0  First public release.
