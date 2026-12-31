# Talaria

Talaria is a mod for Kerbal Space Program. It connects
[Hermes](https://github.com/OutOfControl64/Hermes-KSP-Mission-Planner), a mission planner that runs on your desktop,
with [Principia](https://github.com/mockingbirdnest/Principia), the mod that gives KSP n-body gravity. It puts the burns
Hermes planned into Principia, and it lets Hermes correct your course while you fly.

You need it if you plan your missions in Hermes and fly them with Principia. Without those two it does nothing.

<img src="docs/wiki/images/correction.png" width="420" alt="The Talaria window with a course correction from Hermes">

The [user guide](https://github.com/OutOfControl64/Talaria-KSP-Mod/wiki) shows how to fly a mission with it.

The name comes from the winged sandals of Hermes.

## What you need

- KSP 1.12.5 with Real Solar System or Sol, the same one your Hermes missions are computed for
- Principia Lévy, Lichnerowicz, Lie or Lindelöf
- Hermes 2.0.0 or newer

With any other version of Principia, Talaria starts in
[safe mode](https://github.com/OutOfControl64/Talaria-KSP-Mod/wiki/Installation#other-versions-of-principia): it
creates no flight plans until you allow it.

## Installation

The easy way is from Hermes: close KSP, open **Settings → Talaria mod…** and press **Install**.

By hand: close KSP, download `Talaria-X.Y.Z.zip` from the
[releases](https://github.com/OutOfControl64/Talaria-KSP-Mod/releases) and unpack it into the KSP folder, so that its
`GameData` merges with the one already there.

[Installation](https://github.com/OutOfControl64/Talaria-KSP-Mod/wiki/Installation) in the guide also covers
checking that it works, updating and uninstalling.

## Reporting a problem

Look at [Troubleshooting](https://github.com/OutOfControl64/Talaria-KSP-Mod/wiki/Troubleshooting) first. If that
doesn't help, open an [issue](https://github.com/OutOfControl64/Talaria-KSP-Mod/issues) with
[these two log files](https://github.com/OutOfControl64/Talaria-KSP-Mod/wiki/Troubleshooting#reporting-a-problem).

If the game crashed with Talaria installed, please don't report it to the authors of Principia, unless it also happens
without Talaria.

## Tested with

| Component | Version |
|---|---|
| KSP | 1.12.5 (build 03190) |
| Principia Lévy | `2026091103-Lévy-0-gc6db14e961191ce8fd931d3302bfa7f7e80d0ecd` |
| Principia Lichnerowicz | `2026101016-Lichnerowicz-0-g759238feafbefab3c5382215ed19322048cf8467` |
| Principia Lie | `2026110907-Lie-0-g242a88d95867b9d39557ed1a40269f51d979cdea` |
| Principia Lindelöf | `2026120901-Lindelöf-0-gefa6ded93dd2453b3b08bccdef79af947648f0b7` |
| RealSolarSystem | 20.1.3, 20.2.0 |
| Kopernicus | 1.12.1-249 |
| Hermes | 2.0.0 or newer |

## Build

You need Windows, a recent .NET SDK and a KSP install. The KSP and Unity assemblies are taken from that install;
Principia is not needed to build.

```
dotnet build Talaria.sln -c Release -p:KSPDir="C:\path\to\KSP" -p:CopyToKSP=false -p:CopyToMainKSP=false
```

The mod is then in `src\Talaria.UI\bin\Release`: `Talaria.dll`, `Talaria.UI.dll` and `KodeKit.cfg`.

Always pass `KSPDir`, because the default is a folder on the author's computer. The two `CopyTo` switches keep the build
out of your games:

- Without `-p:CopyToKSP=false` the build installs the mod into `KSPDir`. KSP has to be closed.
- Without `-p:CopyToMainKSP=false` it also installs it into `KSPMainDir`, by default the usual Steam folder of KSP
  (`C:\Program Files (x86)\Steam\steamapps\common\Kerbal Space Program`), if there is one.

The tests cover the code that doesn't depend on the game, and need no KSP:

```
dotnet test tests/Talaria.Tests
```

## Release package

```
python tools/package.py --ksp "C:\path\to\KSP"
```

This builds the mod and writes `Talaria-X.Y.Z.zip` and `Talaria-X.Y.Z.zip.sha256` to `bin\package` (`--out` for another
folder). Nothing is copied into a game. It needs Python 3.10 or newer and a git clone without uncommitted changes
(`--allow-dirty` to pack anyway).

GitHub can build the package too, with the [Windows build](.github/workflows/build-windows.yml) workflow. Started by
hand, it leaves the ZIP as an artifact of the run; a pushed tag `vX.Y.Z` puts it into a draft release. The game
libraries it builds with come from [KSPLibs](https://github.com/KSPModdingLibs/KSPLibs).

## Licences

Talaria is under the [MIT licence](LICENSE). `Talaria.UI.dll` includes two libraries by sarbian, also under the MIT
licence, taken from [MechJeb2](https://github.com/MuMech/MechJeb2):
[KodeUI](src/Talaria.UI/KodeUI/LICENSE.md) (Copyright (c) 2014 sarbian) and
[KodeKit](src/Talaria.UI/KodeKit/LICENSE.md) (Copyright (c) 2026 sarbian).
[VENDORED.txt](src/Talaria.UI/VENDORED.txt) names the commit and the changes. KodeUI in turn contains files from
[Unity-Helpers](https://github.com/mikecann/Unity-Helpers) by Mike Cann, under the
[MIT licence](src/Talaria.UI/UNITY-HELPERS-LICENSE.txt) as well, and a few small pieces from Stack Overflow and Unity
Answers, listed in the `THIRD-PARTY-LICENSES.md` of the package.
