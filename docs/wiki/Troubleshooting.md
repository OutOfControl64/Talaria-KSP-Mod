# Troubleshooting

**No window opens, and the game says `Talaria.UI.dll` is missing.** Unpack the whole ZIP again. Both DLLs have to be in
`GameData\Talaria\Plugins`.

**"No plan".** Press **Send to KSP** in Hermes. If the plan still doesn't show up, Hermes uses another KSP: check
**Settings → KSP folder**.

**"Hermes has not picked up the request".** Hermes has to be open, and the **TALARIA** label above its results has to be
violet. If it is grey, Hermes uses another KSP: check **Settings → KSP folder**.

**"No mission result is open in Hermes".** Load the mission you are flying in Hermes and press **Recompute** again.

**"Hermes: queued".** Hermes is busy computing something else. Your correction is next.

**Load from Talaria in Hermes doesn't answer.** KSP has to be in the flight scene. Talaria's window can stay closed. In
safe mode Talaria doesn't answer on its own: open the settings, unfold **Diagnostics** and press **Send vessel state**.

**"Safe mode" or "Read-only".** Talaria doesn't know your version of Principia. See
[Other versions of Principia](Installation.md#other-versions-of-principia).

**"Principia unavailable".** Principia is not installed, or this version changed too much for Talaria. Look for a newer
Talaria.

**"No active vessel known to Principia".** Principia doesn't handle vessels on the ground. Try again in flight.

**"… already has 10 flight plans".** That is Principia's limit. Delete one in its flight planner.

**"… would start before the previous burn ends".** The burns no longer fit together. Untick that one, or ask Hermes
for a correction.

**"… no body named … in this game".** The mission was computed for another planet pack.

**"Principia has not integrated the whole plan yet".** Raise **Max. steps per segment** in Principia's flight planner.

## Reporting a problem

Open an [issue](https://github.com/OutOfControl64/Talaria-KSP-Mod/issues) and attach:

- `KSP.log` from the KSP folder
- the newest file from `glog\Principia` in the KSP folder

If the game crashed with Talaria installed, please don't report it to the authors of Principia, unless it also happens
without Talaria.
