using System.Collections.Generic;

namespace Talaria.UI {

// Whether a click in a list means what the user aimed at. Its rows change by
// themselves (a new plan, a scroll), also while the button is held down: a
// click counts only if it was pressed and released on the same part of a row
// that shows the same thing (`TKey`), and the list did not change in between.
internal sealed class PressedPart<TPart, TKey> where TKey : class {
  private TKey key_;
  private TPart part_;

  // `key` null: a press that no click is to follow.
  public void Press(TPart part, TKey key) {
    part_ = part;
    key_ = key;
  }

  // The list changed.
  public void Forget() {
    key_ = null;
  }

  // The button came up on `part` of the row that now shows `key`. Returns
  // whether the click counts, which it does once.
  public bool Release(TPart part, TKey key) {
    TKey pressed = key_;
    key_ = null;
    return pressed != null && pressed.Equals(key) &&
           EqualityComparer<TPart>.Default.Equals(part, part_);
  }
}

}  // namespace Talaria.UI
