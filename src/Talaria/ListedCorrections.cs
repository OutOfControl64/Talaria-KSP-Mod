using System;
using System.Collections.Generic;

namespace Talaria {

// The corrections of a vessel as the window lists them: what a click on "Delete
// old" is for. Two are equal if they are of the same vessel with the same ids.
public sealed class ListedCorrections : IEquatable<ListedCorrections> {
  private readonly List<string> ids_ = new List<string>();

  // Null without a vessel.
  public string VesselGuid { get; private set; }
  // The one "Delete old" keeps; null without a correction.
  public string Newest => ids_.Count > 0 ? ids_[0] : null;

  public static ListedCorrections Of(LinkPlans plans) {
    var result = new ListedCorrections {VesselGuid = plans.VesselGuid};
    foreach (LinkPlan plan in plans.Plans) {
      if (plan.CorrectionId != null) {
        result.ids_.Add(plan.CorrectionId);
      }
    }
    return result;
  }

  public bool Has(string id) => ids_.Contains(id);

  public bool Equals(ListedCorrections other) {
    if (ReferenceEquals(this, other)) {
      return true;
    }
    if (other == null || ids_.Count != other.ids_.Count ||
        !PlanChoice.SameVessel(VesselGuid, other.VesselGuid)) {
      return false;
    }
    for (int i = 0; i < ids_.Count; ++i) {
      if (ids_[i] != other.ids_[i]) {
        return false;
      }
    }
    return true;
  }

  public override bool Equals(object other) =>
      Equals(other as ListedCorrections);

  public override int GetHashCode() => Newest?.GetHashCode() ?? 0;
}

}  // namespace Talaria
