using System;
using KodeKit;
using KodeUI;
using UnityEngine;
using UnityEngine.UI;

namespace Talaria.UI {

// A section of the window that a click on its header folds: UiParts.Section
// with a chevron. The header row is "Fold<name>", a button for automated UI
// tests.
internal sealed class FoldBox {
  private readonly Func<bool> is_open_;
  private readonly Image chevron_;
  // Null until the first sync: during the build the content stays active, as
  // KSP's TextMesh Pro needs.
  private bool? shown_open_;

  public GameObject Box { get; }
  // The rows of the section: a vertical layout.
  public Layout Content { get; }
  // The text on the right of the header.
  public UIText Note { get; }
  public bool IsOpen => is_open_();

  // `is_open`, `set_open`: where the state is kept.
  public FoldBox(KodeWindow window, UIObject parent, string name, string title,
                 Func<bool> is_open, Action<bool> set_open,
                 string note_template, Func<string> note) {
    is_open_ = is_open;
    LayoutPanel box = KodeWindow.Box(parent);
    box.name = name;
    // The rows have their own margins: some reach from edge to edge.
    box.Padding(1, 1, 3, 4).Spacing(2);
    Box = box.gameObject;

    Layout header = UiParts.Row(box, "Fold" + name);
    header.Padding(5, 5, 0, 0);
    // Takes the clicks beside the texts.
    header.gameObject.AddComponent<Touchable>();
    var button = header.gameObject.AddComponent<ListButton>();
    KodeWindow.NoSelect(button).transition = Selectable.Transition.None;
    button.Clicked = () => set_open(!is_open());
    chevron_ = UiParts.Icon(header, "Chevron", Sprites.ChevronDown,
                            theme => theme.Header);
    chevron_.transform.localScale = new Vector3(0.75f, 0.75f, 1);
    Note = UiParts.SectionHeader(window, header, title, note_template, note);

    Content = KodeWindow.Panel(box);
    Content.name = "Content";
    Content.Padding(5, 5, 0, 0).Spacing(2);
    window.AddSync(Sync);
  }

  private void Sync() {
    bool open = is_open_();
    if (open == shown_open_) {
      return;
    }
    shown_open_ = open;
    Content.gameObject.SetActive(open);
    chevron_.transform.localRotation = Quaternion.Euler(0, 0, open ? 0 : 90);
  }
}

}  // namespace Talaria.UI
