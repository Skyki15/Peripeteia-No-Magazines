# No Magazines

BepInEx mod for the game Peripeteia. Guns load loose rounds straight from your ammo boxes.

**Download:** [No Magazines on ModDB](https://www.moddb.com/games/peripeteia/addons/no-magazines)

See [README.txt](README.txt) for the full guide, settings and changelog.

## Install

Requires BepInEx 6 bleeding edge build 793 (`BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793+dbc82f0.zip` from https://builds.bepinex.dev/projects/bepinex_be). BepInEx 5 and the Mono versions don't work: the game is IL2CPP.

Put `PeripeteiaNoMags.dll` into `Peripeteia\BepInEx\plugins\PeripeteiaNoMags\`.

## Building

```
dotnet build -c Release -p:GameDir="C:\path\to\Peripeteia"
```

The game folder must have BepInEx installed and started once (for the `BepInEx\interop` assemblies). The build copies the mod into `BepInEx\plugins\PeripeteiaNoMags`.

## License

MIT
