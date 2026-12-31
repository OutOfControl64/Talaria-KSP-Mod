using System;
using System.Collections.Generic;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Talaria.UI {

// The open list of the drop-down of plans: KodeKit's ComboBox with a red X in
// the rows of the corrections, which its rows have no place for. Like that one
// it is made at each opening, on a canvas over the windows, and closes at a
// click outside, Escape, a hidden button and a scene change; a deletion leaves
// it open. The parts have the names of a ComboBox's ("ComboPopup/List"), so
// that automated UI tests open and pick in both alike.
// Parts of a row by name: "Choose:<key>", "Delete:<key>".
internal sealed class PlanList {
  private sealed class Row {
    public Layout Root;
    public Image Fill;
    public GameObject HeadingCell;
    public UIText Heading;
    public ListButton Choose;
    public UIText Name;
    public TooltipTrigger Card;
    public ListButton Delete;
    public Image DeleteFill;
    public Image Cross;
    // The plan in this row now; null for a heading.
    public LinkPlanItem Item;
    public bool Hovered;
    public bool DeleteHovered;
  }

  private const int panel_padding = 3;
  private const int heading_indent = 6;
  private const int name_indent = 14;
  private const int name_margin = 6;
  private const int row_margin = 4;
  private const float delete_width = 20;
  private const float scrollbar_width = 12;
  // As for a ComboBox: free at the screen's edge, and the least height.
  private const float screen_margin = 8;
  private const float min_room = 200;
  // The names of corrections are longer than the window is wide.
  private const float max_width = 400;

  private static readonly Color hover_ = new Color(1, 1, 1, 0.08f);
  // The cross on the green row of the plan shown.
  private static readonly Color cross_on_accent_ =
      new Color(0.6f, 0.06f, 0.06f);

  private readonly UIButton button_;
  private readonly KeyboardScope keys_;
  private readonly Func<PlanSection> section_;
  private readonly Action<string> choose_;
  private readonly Action<string> delete_;
  // What the virtual list does per frame.
  private readonly List<Action> syncs_ = new List<Action>();

  // The rest is null while the list is closed.
  private GameObject popup_;
  private RectTransform list_;
  private PopupLayer layer_;
  private PlanListModel model_;
  private VirtualList<Row> rows_;
  private FrameBox anchor_;
  private PopupSide side_;
  private float row_height_;
  private float width_;
  private float shown_height_;
  private bool has_bar_;

  public bool IsOpen => popup_ != null;

  // `section`: what the controller has now, or null. `button`: the closed
  // list. The keys of the plans go to `choose` and `delete`.
  public PlanList(UIButton button, Func<PlanSection> section,
                  Action<string> choose, Action<string> delete) {
    button_ = button;
    section_ = section;
    choose_ = choose;
    delete_ = delete;
    // On the button, which outlives the list: KSP gets the keyboard back only
    // after Escape has come up, else it would open its menu.
    keys_ = button.gameObject.AddComponent<KeyboardScope>();
    keys_.Configure(ScopeKeys.Escape, true).Dismissed +=
        () => Dismiss(PopupDismiss.Escape);
    button.gameObject.AddComponent<HoverReport>().Hidden =
        () => Dismiss(PopupDismiss.OwnerClosed);
  }

  public void Toggle() {
    if (IsOpen) {
      Close();
    } else {
      Open();
    }
  }

  public void Close() {
    Dismiss(PopupDismiss.Program);
  }

  // Per frame while the window is shown.
  public void Sync() {
    if (!IsOpen) {
      return;
    }
    Refresh();
    if (!IsOpen) {
      return;
    }
    // The button moves with the contents above it, and with the window.
    FrameBox anchor = Anchor();
    if (Mathf.Abs(anchor.Left - anchor_.Left) > 0.5f ||
        Mathf.Abs(anchor.Bottom - anchor_.Bottom) > 0.5f) {
      Place();
    }
    foreach (Action sync in syncs_) {
      sync();
    }
  }

  private void Open() {
    PlanSection section = section_();
    if (section == null || section.Items.Count == 0) {
      return;
    }
    ComboBox.Open?.Close();
    model_ = new PlanListModel();
    model_.Update(section, Time.unscaledTime);
    keys_.Lock();
    layer_ = Popups.Push(button_.gameObject);
    layer_.Dismissed += _ => TearDown();
    try {
      Build();
    } catch {
      // Without its list the blocker would keep every click from the windows.
      Close();
      throw;
    }
  }

  private void Build() {
    Canvas root = Overlay.Root;
    popup_ = new GameObject("ComboPopup", typeof(RectTransform)) {
        // The UI camera draws this layer only.
        layer = root.gameObject.layer,
    };
    RectTransform popup_rect = Fill(popup_, root.transform);
    Overlay.Setup(popup_.AddComponent<Canvas>(), root, Overlay.PopupOrder);
    popup_.AddComponent<GraphicRaycaster>();

    // Takes every click outside the list.
    var blocker = new GameObject("Blocker", typeof(RectTransform)) {
        layer = popup_.layer,
    };
    Fill(blocker, popup_rect);
    blocker.AddComponent<RaycastArea>().color = Color.clear;
    KodeWindow.NoSelect(blocker.AddComponent<Button>()).transition =
        Selectable.Transition.None;
    blocker.AddComponent<Popups.OutsidePressCatcher>();

    LayoutPanel panel = UIKit.CreateUI<LayoutPanel>(popup_rect, "List");
    panel.Vertical().ControlChildSize(true, true).ChildForceExpand(true, false)
        .Padding(panel_padding);
    panel.PreferredSizeFitter(true, true).Anchor(AnchorPresets.TopLeft)
        .Pivot(PivotPresets.TopLeft);
    panel.Finish();
    list_ = panel.rectTransform;
    // KSP gets no click through the list, and ClickGuard finds it.
    var behaviour = panel.gameObject.AddComponent<WindowBehaviour>();
    Theme theme = behaviour.Theme;
    theme.Window.ApplyImage(panel.BackGround);
    // The scale of the window.
    float scale = button_.transform.lossyScale.x /
                  root.transform.lossyScale.x;
    list_.localScale = new Vector3(scale, scale, 1);

    row_height_ = UiParts.TableRowHeight(theme);
    has_bar_ = false;
    shown_height_ = Height();
    width_ = Width(theme);
    rows_ = new VirtualList<Row>(syncs_.Add, panel, shown_height_,
                                 model_.Rows.Count, MakeRow,
                                 row => row.Root.rectTransform, Bind);
    // The panel has the look already.
    rows_.View.BackgroundColor(Color.clear);
    var size = rows_.View.GetComponent<LayoutElement>();
    if (size == null) {
      size = rows_.View.gameObject.AddComponent<LayoutElement>();
    }
    size.minWidth = size.preferredWidth = width_;
    LeaveRoomForBar();

    LayoutRebuilder.ForceRebuildLayoutImmediate(list_);
    side_ = PopupSide.Below;
    Place();
    foreach (Action sync in syncs_) {
      sync();
    }
    rows_.ScrollTo(Mathf.Max(model_.IndexOf(model_.ShownKey), 0),
                   ScrollAlign.Center);
  }

  private void Dismiss(PopupDismiss reason) {
    layer_?.Dismiss(reason);
  }

  // The layer has closed.
  private void TearDown() {
    keys_.UnlockAfterKeys();
    if (popup_ != null) {
      UnityEngine.Object.Destroy(popup_);
    }
    syncs_.Clear();
    popup_ = null;
    list_ = null;
    layer_ = null;
    model_ = null;
    rows_ = null;
  }

  // Brings the rows to what the controller has now. The scroll position stays.
  private void Refresh() {
    PlanSection section = section_();
    if (section == null || section.Items.Count == 0) {
      Close();
      return;
    }
    if (!model_.Update(section, Time.unscaledTime)) {
      return;
    }
    // Before any layout: a scroll it causes binds rows.
    rows_.SetCount(model_.Rows.Count);
    rows_.Rebind();
    // The width stays: the X under the pointer must not move sideways.
    float height = Height();
    if (height != shown_height_) {
      shown_height_ = height;
      rows_.View.PreferredHeight(height);
      LeaveRoomForBar();
      LayoutRebuilder.ForceRebuildLayoutImmediate(list_);
      Place();
    }
  }

  // Of the rows, in the window's units: all of them, or the room on the screen.
  private float Height() {
    float all = model_.Rows.Count * row_height_;
    float room = PopupPlacer.MaxHeight(Anchor(), Screen(), screen_margin,
                                       min_room) / list_.localScale.x -
                 2 * panel_padding;
    // Once there is room for a bar it stays, for the X to keep its place.
    has_bar_ |= all > room;
    return Mathf.Min(all, room);
  }

  // As wide as the longest name, at least as the button and at most
  // `max_width`: a longer name is cut.
  private float Width(Theme theme) {
    float widest = 0;
    foreach (PlanListRow row in model_.Rows) {
      widest = Mathf.Max(
          widest, row.Item == null
                      ? heading_indent + TextWidth(row.Heading, theme)
                      : name_indent + TextWidth(row.Item.Name, theme));
    }
    widest += name_margin + 2 * row_margin + delete_width +
              (has_bar_ ? scrollbar_width : 0);
    float button = ((RectTransform)button_.transform).rect.width;
    float most = Mathf.Min(Mathf.Max(max_width, button),
                           Screen().Width / list_.localScale.x) -
                 2 * panel_padding;
    return Mathf.Min(Mathf.Max(widest, button - 2 * panel_padding), most);
  }

  // Rounded up: a text as wide as its room would be cut.
  private static float TextWidth(string text, Theme theme) =>
      Mathf.Ceil(TextMeasure.Measure(text, theme).x) + 2;

  // VirtualList always leaves it.
  private void LeaveRoomForBar() {
    rows_.ViewportRect.offsetMax =
        new Vector2(has_bar_ ? -scrollbar_width : 0, 0);
  }

  private FrameBox Anchor() =>
      Popups.BoxIn((RectTransform)button_.transform,
                   (RectTransform)popup_.transform);

  private FrameBox Screen() =>
      Popups.Box(((RectTransform)popup_.transform).rect);

  // Under the button, or above it where there is more room. It keeps the side:
  // a list that a deletion made shorter does not jump over.
  private void Place() {
    anchor_ = Anchor();
    Vector2 size = list_.rect.size;
    PopupPlacement placement = PopupPlacer.Place(
        anchor_, size.x, size.y, Screen(), list_.localScale.x, side_);
    side_ = placement.Side;
    Popups.Put(list_, placement.Box);
    layer_.Place(placement.Box);
  }

  private Row MakeRow(UIObject parent) {
    var row = new Row();
    Layout root = row.Root = parent.Add<Layout>("Row");
    root.Horizontal().ControlChildSize(true, true)
        .ChildForceExpand(false, false).ChildAlignment(TextAnchor.MiddleLeft)
        .Padding(0, row_margin, 0, 0).Spacing(row_margin);
    root.Finish();
    UiParts.TableRow(root.gameObject);
    // Takes the pointer in the gaps too: the row stays lit there.
    row.Fill = root.gameObject.AddComponent<Image>();
    var hover = root.gameObject.AddComponent<HoverReport>();
    hover.Hovered = hovered => {
      row.Hovered = hovered;
      Paint(row);
    };

    row.Heading = Cell(root, "Heading", heading_indent,
                       out row.HeadingCell);
    row.Name = Cell(root, "Choose", name_indent, out GameObject choose);
    // Rows are clicked on the whole of their height.
    choose.GetComponent<LayoutElement>().flexibleHeight = 1;
    choose.AddComponent<Touchable>();
    row.Choose = AddButton(choose, row, PlanListPart.Name);
    row.Card = Tooltips.Add(choose, card => FillCard(row, card), null,
                            Tooltips.BesideWindow(root.rectTransform));

    var delete = new GameObject("Delete", typeof(RectTransform), typeof(Image),
                                typeof(LayoutElement)) {
        layer = root.gameObject.layer,
    };
    delete.transform.SetParent(root.transform, false);
    var delete_size = delete.GetComponent<LayoutElement>();
    delete_size.minWidth = delete_size.preferredWidth = delete_width;
    // A gap between one X and the next.
    delete_size.preferredHeight = row_height_ - 4;
    row.DeleteFill = delete.GetComponent<Image>();
    row.DeleteFill.sprite = Sprites.Rounded;
    row.DeleteFill.type = Image.Type.Sliced;
    row.Delete = AddButton(delete, row, PlanListPart.Delete);
    delete.AddComponent<HoverReport>().Hovered = hovered => {
      row.DeleteHovered = hovered;
      Paint(row);
    };
    Tooltips.Add(delete, "Delete this correction");

    var cross = new GameObject("Cross", typeof(RectTransform), typeof(Image)) {
        layer = delete.layer,
    };
    var cross_rect = (RectTransform)cross.transform;
    cross_rect.SetParent(delete.transform, false);
    cross_rect.sizeDelta = new Vector2(14, 14);
    row.Cross = cross.GetComponent<Image>();
    row.Cross.sprite = Sprites.Cross;
    row.Cross.raycastTarget = false;
    return row;
  }

  // A text on one line, cut with "…", as wide as the row leaves it.
  private static UIText Cell(Layout row, string name, int indent,
                             out GameObject cell) {
    UIText text = KodeWindow.LiveLabel(row, "", true);
    text.name = name + "Text";
    text.rectTransform.offsetMin = new Vector2(indent, 0);
    text.rectTransform.offsetMax = new Vector2(-name_margin, 0);
    text.tmpText.parseCtrlCharacters = false;
    text.tmpText.raycastTarget = false;
    UiParts.Verbatim(text);
    cell = KodeWindow.CellOf(text);
    cell.name = name;
    return text;
  }

  private ListButton AddButton(GameObject part, Row row, PlanListPart which) {
    var button = part.AddComponent<ListButton>();
    KodeWindow.NoSelect(button).transition = Selectable.Transition.None;
    button.Pressed = () =>
        model_?.Press(which, row.Item?.Key, Time.unscaledTime);
    button.Clicked = () => Click(row, which);
    return button;
  }

  private void Click(Row row, PlanListPart part) {
    if (!IsOpen) {
      return;
    }
    // Judged by the list as it is now, not as it was drawn last.
    Refresh();
    if (!IsOpen || row.Item == null || !model_.Click(part, row.Item.Key)) {
      return;
    }
    string key = row.Item.Key;
    if (part == PlanListPart.Delete) {
      delete_(key);
    } else {
      Close();
      choose_(key);
    }
  }

  private void Bind(Row row, int index) {
    PlanListRow data = model_.Rows[index];
    LinkPlanItem item = data.Item;
    if (item?.Key != row.Item?.Key) {
      // The card is of the plan that was in this row before.
      if (Tooltips.CardTrigger == row.Card) {
        Tooltips.Close(row.Card);
      }
      if (item != null) {
        row.Choose.name = "Choose:" + item.Key;
        row.Delete.name = "Delete:" + item.Key;
      }
    }
    row.Item = item;
    SetActive(row.HeadingCell, item == null);
    SetActive(row.Choose.gameObject, item != null);
    SetActive(row.Delete.gameObject, item != null && item.CanDelete);
    if (item == null) {
      row.Heading.Text(data.Heading);
    } else {
      row.Name.Text(item.Name);
    }
    Paint(row);
  }

  private void Paint(Row row) {
    if (!IsOpen) {
      return;
    }
    Theme theme = Theme.Current;
    LinkPlanItem item = row.Item;
    bool shown = item != null && item.Key == model_.ShownKey;
    row.Fill.color = shown                        ? theme.Accent
                     : item != null && row.Hovered ? hover_
                                                   : Color.clear;
    row.Heading.tmpText.color = theme.Header;
    Color past = theme.Dim;
    past.a = 0.65f;
    row.Name.tmpText.color = shown                         ? theme.AccentText
                             : item != null && item.IsPast ? past
                                                           : theme.Text;
    row.DeleteFill.color = row.DeleteHovered ? theme.Bad : Color.clear;
    row.Cross.color = row.DeleteHovered ? Color.white
                      : shown           ? cross_on_accent_
                                        : theme.Bad;
  }

  private static void FillCard(Row row, HoverCard card) {
    if (row.Item == null) {
      return;
    }
    if (row.Name.tmpText.isTextTruncated) {
      AddLine(card, row.Item.Name, false);
    }
    for (int i = 0; i < row.Item.Card.Count; ++i) {
      AddLine(card, row.Item.Card[i], i > 0);
    }
  }

  private static void AddLine(HoverCard card, string text, bool dim) {
    UIText line = card.Text(text, dim);
    if (line != null) {
      UiParts.Verbatim(line);
    }
  }

  private static void SetActive(GameObject part, bool active) {
    if (part.activeSelf != active) {
      part.SetActive(active);
    }
  }

  // Over all of its parent.
  private static RectTransform Fill(GameObject part, Transform parent) {
    var rect = (RectTransform)part.transform;
    rect.SetParent(parent, false);
    rect.anchorMin = Vector2.zero;
    rect.anchorMax = Vector2.one;
    rect.offsetMin = rect.offsetMax = Vector2.zero;
    return rect;
  }
}

// A button that also tells of the press: a row of a virtual list may show
// something else by the time of the click.
internal sealed class ListButton : Selectable, IPointerClickHandler {
  public Action Pressed;
  public Action Clicked;

  public override void OnPointerDown(PointerEventData e) {
    base.OnPointerDown(e);
    if (e.button == PointerEventData.InputButton.Left) {
      Pressed?.Invoke();
    }
  }

  public void OnPointerClick(PointerEventData e) {
    if (e.button == PointerEventData.InputButton.Left) {
      Clicked();
    }
  }
}

// Tells when the pointer comes over its object or a part of it and leaves, and
// when the object is hidden, which uGUI reports to nobody.
internal sealed class HoverReport : MonoBehaviour, IPointerEnterHandler,
                                    IPointerExitHandler {
  public Action<bool> Hovered;
  public Action Hidden;

  public void OnPointerEnter(PointerEventData e) {
    Hovered?.Invoke(true);
  }

  public void OnPointerExit(PointerEventData e) {
    Hovered?.Invoke(false);
  }

  private void OnDisable() {
    Hovered?.Invoke(false);
    Hidden?.Invoke();
  }
}

}  // namespace Talaria.UI
