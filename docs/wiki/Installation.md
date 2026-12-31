# Installation

You need:

- KSP 1.12.5 with Real Solar System or Sol, the same one your Hermes missions are computed for
- Principia Lévy, Lichnerowicz, Lie or Lindelöf ([other versions](#other-versions-of-principia))
- Hermes 2.0.0 or newer

## Installing

The easy way is from Hermes: close KSP, open **Settings → Talaria mod…** and press **Install**. Hermes also tells you when
a newer Talaria is out.

By hand:

1. Close KSP.
2. Download `Talaria-X.Y.Z.zip` from the [releases](https://github.com/OutOfControl64/Talaria-KSP-Mod/releases).
3. Unpack it into the KSP folder, so that its `GameData` merges with the one already there.
4. In Hermes, check that **Settings → KSP folder** is this KSP.

To see if it works, start KSP, go to a vessel in flight and open Talaria. Click the gear and unfold **Diagnostics**. The
last line should say `Result: read and write.`

To update by hand, close KSP and unpack the new ZIP over the old files. Your settings stay. To uninstall, delete
`GameData\Talaria`.

## Other versions of Principia

A mod that talks to a Principia it doesn't know can crash the game. So with an untested version Talaria starts in
**safe mode**: it reads from Principia only when you press a button, and it doesn't create flight plans.

You can still [type the burns in by hand](Using-Talaria.md#typing-a-burn-in-by-hand). Or back up your save and press
**Disable safe mode for this version**. If something goes wrong, turn it back on in the settings.
