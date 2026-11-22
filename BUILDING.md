# Building LethalFlow

This repository holds the source code of LethalFlow and the text and asset files of the package. The finished mod with all Jarvis runtime files is on Thunderstore.

## Layout

- `src/`: the C# source of the plugin (`LethalFlow.csproj`, output `LethalFlow.Core.dll`, shipped as `LethalFlow.dll`)
- `tools/Publicizer/`: small helper that makes a game assembly public for compiling
- `package/`: files that go into the `LethalFlow/` folder of the package (`assets/`, `moresuits/`, Jarvis license files) plus `manifest.json` and `icon.png` for Thunderstore
- `LICENSE`, `THIRD-PARTY-NOTICES.md`, `licenses/`: license texts

## Requirements

- .NET SDK 8 or newer
- Lethal Company v81 with BepInEx 5

## Reference assemblies

Game and library DLLs are not part of this repository. Create a folder `refs/` in the repository root and copy these files into it:

- From `Lethal Company_Data/Managed/` of the game: `Assembly-CSharp.dll`, `Assembly-CSharp-firstpass.dll`, all `UnityEngine.*.dll`, `Unity.*.dll`, `DissonanceVoip.dll`, `DunGen.dll`, `Facepunch.Steamworks.Win64.dll`, `ClientNetworkTransform.dll`, `Newtonsoft.Json.dll`
- From BepInEx (`BepInEx/core/`): `BepInEx.dll`, `BepInEx.Harmony.dll`, `0Harmony.dll` (HarmonyX 2.9.0, netstandard2.0), `Mono.Cecil.dll`, `MonoMod.RuntimeDetour.dll`, `MonoMod.Utils.dll`
- From the dependency mods: `LethalLib.dll`, `MoreCompany.dll`, `TooManyEmotes.dll`, `com.github.teamxiaolan.dawnlib.dll`, `com.github.teamxiaolan.dawnlib.interfaces.dll`

`Assembly-CSharp.dll` has to be publicized, because some modules use private game code:

```
dotnet run --project tools/Publicizer -- "<game>/Lethal Company_Data/Managed/Assembly-CSharp.dll" refs/Assembly-CSharp.dll
```

## Build

```
dotnet build src/LethalFlow.csproj -c Release
```

The DLL is written to `src/bin/Release/netstandard2.1/LethalFlow.Core.dll`. Rename it to `LethalFlow.dll`. Another reference folder can be set with `-p:RefDir=<path>/`.

## Package

The Thunderstore zip has this layout:

```
manifest.json
icon.png
README.md
LethalFlow/
  LethalFlow.dll
  LICENSE
  README.md
  THIRD-PARTY-NOTICES.md
  licenses/
  assets/
  moresuits/
  jarvis/
```

The `jarvis/` folder also holds the speech runtime (Vosk, whisper.cpp with CUDA, Piper with espeak-ng and onnxruntime) and the speech models. Those files are large and come from their own projects, so they are only in the released package, not in this repository. Their licenses are listed in `package/jarvis/LICENSES.txt`.
