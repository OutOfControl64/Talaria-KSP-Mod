using System.Collections.Generic;

namespace Talaria {

// The check boxes of the manoeuvres of one plan: which ones "Add selected" is
// for. Until the user changes something, only the next manoeuvre is checked (a
// long flight plan is heavy for the computer): of those still ahead the one
// that starts first, none once all are past. From the first change on, the
// choice is the user's.
public sealed class ManoeuvreTicks {
  public ManoeuvreTicks(HermesPlan plan, double game_now) {
    plan_ = plan;
    Values = new bool[plan.Manoeuvres.Count];
    unchecked_as_past_ = new bool[plan.Manoeuvres.Count];
    Follow(game_now);
  }

  // One per manoeuvre; to be read only.
  public bool[] Values { get; }

  public int Count {
    get {
      int count = 0;
      foreach (bool value in Values) {
        if (value) {
          ++count;
        }
      }
      return count;
    }
  }

  public List<int> Indices() {
    var indices = new List<int>();
    for (int i = 0; i < Values.Length; ++i) {
      if (Values[i]) {
        indices.Add(i);
      }
    }
    return indices;
  }

  // A past manoeuvre cannot be checked.
  public void Set(int index, bool value, double game_now) {
    if (value && IsPast(index, game_now)) {
      return;
    }
    // What the user saw stays: the choice as of now.
    Follow(game_now);
    chosen_by_user_ = true;
    Values[index] = value;
    unchecked_as_past_[index] = false;
  }

  public void CheckUpcoming(double game_now) {
    chosen_by_user_ = true;
    for (int i = 0; i < Values.Length; ++i) {
      Values[i] = true;
    }
    Follow(game_now);
  }

  public void Clear() {
    chosen_by_user_ = true;
    for (int i = 0; i < Values.Length; ++i) {
      Values[i] = false;
      unchecked_as_past_[i] = false;
    }
  }

  // Brings the check boxes up to the time `game_now`. Until the user changes
  // something, the next manoeuvre is checked, whichever it is by then.
  // Afterwards the past manoeuvres are unchecked. After a quickload or a revert
  // the time is earlier: what was unchecked only for being past is checked
  // again, or the next flight plan would lack it without the user having
  // unchecked it. Called at every Update: allocates nothing.
  public void Follow(double game_now) {
    if (!chosen_by_user_) {
      int next = Next(game_now);
      for (int i = 0; i < Values.Length; ++i) {
        Values[i] = i == next;
      }
      return;
    }
    for (int i = 0; i < Values.Length; ++i) {
      if (IsPast(i, game_now)) {
        unchecked_as_past_[i] |= Values[i];
        Values[i] = false;
      } else if (unchecked_as_past_[i]) {
        unchecked_as_past_[i] = false;
        Values[i] = true;
      }
    }
  }

  // Whether `plan` has the manoeuvres these check boxes are for: the same
  // plan, or read anew from an unchanged file. The frames chosen in it do not
  // matter.
  public bool IsFor(HermesPlan plan) {
    if (plan == plan_) {
      return true;
    }
    if (plan.Manoeuvres.Count != plan_.Manoeuvres.Count) {
      return false;
    }
    for (int i = 0; i < plan.Manoeuvres.Count; ++i) {
      if (!Same(plan.Manoeuvres[i], plan_.Manoeuvres[i])) {
        return false;
      }
    }
    return true;
  }

  private static bool Same(PlannedManoeuvre a, PlannedManoeuvre b) {
    Vec3 u = a.Frames[0].Tnb;
    Vec3 v = b.Frames[0].Tnb;
    return a.Label == b.Label && a.Time == b.Time &&
           a.EarliestStart == b.EarliestStart && a.End == b.End &&
           u.X == v.X && u.Y == v.Y && u.Z == v.Z;
  }

  // Of the manoeuvres not past, the one that starts first (the first in the
  // plan on a tie); -1 if all are past.
  private int Next(double game_now) {
    int next = -1;
    for (int i = 0; i < Values.Length; ++i) {
      if (!IsPast(i, game_now) &&
          (next < 0 || plan_.Manoeuvres[i].EarliestStart <
                           plan_.Manoeuvres[next].EarliestStart)) {
        next = i;
      }
    }
    return next;
  }

  private bool IsPast(int index, double game_now) =>
      plan_.Manoeuvres[index].EarliestStart <= game_now;

  private readonly HermesPlan plan_;
  private readonly bool[] unchecked_as_past_;
  private bool chosen_by_user_;
}

}  // namespace Talaria
