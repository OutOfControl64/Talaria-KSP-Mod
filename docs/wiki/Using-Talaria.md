# Using Talaria

<img src="images/window.png" width="420" alt="The Talaria window">

1. **Plan**: the plan you are looking at. A new one from Hermes shows up by itself. Open the list to go back to an older
   correction or to the mission plan.
2. **Manoeuvres**: the burns of the plan. The ticked ones go to Principia. Only the next one is ticked for you, because a
   long flight plan slows the game down. Tick more if you need them, or all with **Select upcoming**.
3. **Details**: the frame, engine, Δv and time of a single burn. Click a burn in the list to select it.
4. **New flight plan**: puts the ticked burns into Principia.
5. **Recompute in Hermes**: asks Hermes for a correction.
6. **Log**: what happened last. Click it for the older messages.
7. The gear opens the [settings](#settings).

## Sending the burns to Principia

Press **New flight plan**. Talaria always makes a new flight plan and never changes the ones you have. You will find it
selected in Principia's flight planner.

The flight plan ends a day after whatever comes next in your mission: a flyby or another burn. To see further, make it
longer in Principia's planner.

Don't worry if the flyby in Principia's planner looks different from the one in Hermes. The planner is less accurate, so
the numbers never match.

Hermes computes a burn for a specific engine: one marked **RCS** is for the RCS thrusters, the others for the engine. Use
what the burn was computed for, or the burn time will be wrong. Talaria warns you if the mass or the active engine of
your vessel is not what Hermes assumed.

A red triangle next to **RCS** means that MechJeb also turns the vessel with the RCS thrusters, which can spoil a small
burn. If your reaction wheels can turn it, untick **Use RCS for rotation** in MechJeb's **SmartRcs** window.

**Max. steps** and **Tolerance** are the same settings as in Principia's planner. The defaults are fine for most flights.

## Correcting your course

No burn is ever perfect, so correct after every burn and every flyby. Your parking orbit isn't perfect either, so do it
there too, before the escape burn. Hermes has to be open, with the mission you are flying loaded.

1. Set the **Delay**: how long from now the correction burn should happen. The game keeps running while Hermes computes,
   so leave enough time for that and for setting the burn up. For an escape burn from a parking orbit the delay doesn't
   matter.
2. If the correction is very small, Hermes may move it to a later time or merge it into the next burn. Tick **Exactly at
   this time** if you don't want that.
3. Press **Recompute**. Hermes recomputes everything that is left of the mission.
4. Wait for *correction ready*. Talaria shows how big the burn is, and by how much you would miss with and
   without it.
5. Press **New flight plan**.

<img src="images/correction.png" width="420" alt="A correction from Hermes">

The red X in the list of plans deletes a correction, **Delete old** deletes all but the newest. Hermes keeps its own
copies.

## Typing a burn in by hand

You only need this in [safe mode](Installation.md#other-versions-of-principia).

<img src="images/details.png" width="580" alt="The details of a burn">

1. Open **Details** and click the burn.
2. In Principia's flight planner, add a manoeuvre and give it the same frame and engine.
3. Copy the three Δv values and the time (**Burn editor**) with the buttons next to them. The time counts from the start
   of the flight plan. If it is missing, press **Read**.

## Settings

- **UI scale**, **Opacity**, **Size**: how the window looks. Drag its bottom right corner to resize it.
- **Defaults for new flight plans**: the steps and tolerance Talaria starts with.
- **Keep corrections of a vessel**: how many corrections stay in the list. The oldest are deleted when a new one
  arrives.
- **Show flybys without a manoeuvre**: the list of burns also shows when and how low you pass each planet. Untick it to
  see only the flybys with a burn.
- **Diagnostics**: tests and dumps for [reporting a problem](Troubleshooting.md#reporting-a-problem).
