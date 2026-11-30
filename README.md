# SOTOR: Spells of the Old Realms

A standalone Mount & Blade II: Bannerlord mod that brings a magic system to the base game: spell lores, casting, Winds of
Magic, a spellbook, a Spellcraft skill with perks, enchanting, rival wizards and the undead.

- `LocalPatches/SOTOR`: the magic mod.
- `LocalPatches/SOTOR_Mythic`: the optional mythic quest lines, built on SOTOR.

## Credit

SOTOR is a port of the magic system from **The Old Realms (TOR)**, and is derived from its source code:

- The Old Realms: https://github.com/TheOldRealms
- TOR_Core: https://github.com/TheOldRealms/TOR_Core

All credit for the original magic system design and implementation goes to the TOR team. SOTOR reworks it to run without
TOR installed.

## Building

```
dotnet build LocalPatches/SOTOR_Mythic/SOTOR_Mythic.csproj -c Release
```

This builds both modules for Bannerlord 1.5 (`LocalPatches/SOTOR/SOTOR.csproj` builds SOTOR alone). Override the game path
with `-p:BannerlordDir="..."`. For Bannerlord 1.4.8 add `-p:GameVersion=148` and point `-p:OlderGameDir="..."` at a folder
holding that version's game DLLs (`1.4.8/GameBin`, `NativeBin`, `SandBoxBin`, `HarmonyBin`, `UiExtenderBin`, `McmBin`,
`NavalBin`).

## License

GPL-3.0, see [LICENSE](LICENSE).
