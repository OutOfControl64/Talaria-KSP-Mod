using System;

namespace Talaria {

// The warning that MechJeb turns the vessel with its RCS thrusters although
// the next burn is flown on them and the vessel has reaction wheels: every
// puff that turns the vessel also pushes it, and the direction of a small burn
// moves with it. Game-independent.
public static class RcsRotationWarning {
  // Short, as it is read in a tooltip.
  public const string Text =
      "Precision of small manoeuvres may be affected by MechJeb using RCS " +
      "for rotation. If you can use reaction wheels, untick MechJeb > " +
      "SmartRcs > Use RCS for rotation.";

  // The index in plan.Manoeuvres of the burn to warn at, or -1 without a
  // reason to warn. `mechjeb_turns_with_rcs` and `has_reaction_wheels` are
  // asked only when the next burn is on RCS.
  public static int BurnIndex(HermesPlan plan, double game_now,
                              Func<bool> mechjeb_turns_with_rcs,
                              Func<bool> has_reaction_wheels) {
    int index = plan == null ? -1 : NextBurn(plan, game_now);
    FiniteBurn finite = index < 0 ? null : plan.Manoeuvres[index].Finite;
    if (finite == null || !finite.OnRcs || !mechjeb_turns_with_rcs() ||
        !has_reaction_wheels()) {
      return -1;
    }
    return index;
  }

  // The index of the burn under way, or else of the one that starts first; -1
  // if all are over.
  private static int NextBurn(HermesPlan plan, double game_now) {
    int next = -1;
    for (int i = 0; i < plan.Manoeuvres.Count; ++i) {
      PlannedManoeuvre m = plan.Manoeuvres[i];
      if (m.End > game_now &&
          (next < 0 ||
           m.EarliestStart < plan.Manoeuvres[next].EarliestStart)) {
        next = i;
      }
    }
    return next;
  }
}

}  // namespace Talaria
