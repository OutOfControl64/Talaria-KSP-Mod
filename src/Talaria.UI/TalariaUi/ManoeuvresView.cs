using System;
using System.Collections.Generic;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Talaria.UI {

// The section "Manoeuvres" of the window: the plan's manoeuvres and the
// periapsides at its targets in time order. The box of a row checks the
// manoeuvre for the next flight plan, a click elsewhere on it makes the details
// about it. Hidden without a plan.
// Parts of the table by name: "Manoeuvre:<index in the plan>" with the box
// "Tick:<index in the plan>", "Target:<row>".
internal sealed class ManoeuvresView {
  private sealed class Row {
    public Layout Root;
    public Image Fill;
    public Image Edge;
    public ListButton Button;
    public Toggle Box;
    public CanvasGroup BoxDim;
    public GameObject Indent;
    public UIText Name;
    public LayoutElement NameSize;
    public UIText Rcs;
    public Image RcsWarning;
    public UIText DeltaV;
    public LayoutElement DeltaVSize;
    public UIText Time;
    // The row of the list shown here now, and what is drawn of it that changes.
    public ManoeuvreRow Item;
    public string ShownTime;
    public bool ShownPast;
    public bool ShownInDetails;
    public bool Hovered;
  }

  private const int margin = 5;
  private const int spacing = 6;
  private const int target_indent = 8;
  private const float edge_width = 2;
  private const float scrollbar_width = 12;
  // The longest texts of the columns.
  private const string delta_v_template = "00 000.00";
  private const string time_template = "9999 d 23 h";

  private static readonly Color hover_ = new Color(1, 1, 1, 0.05f);
  private static readonly Color in_details_ = new Color(1, 1, 1, 0.1f);

  private readonly KodeWindow kode_;
  private readonly TalariaController controller_;
  private readonly ManoeuvreTableModel model_ = new ManoeuvreTableModel();
  private readonly FoldBox fold_;
  private Layout column_names_;
  private VirtualList<Row> rows_;

  // The note of the header, and what it was made of.
  private string selected_ = "";
  private int selected_count_ = -1;
  private int selected_all_ = -1;

  public ManoeuvresView(UiWindow window, TalariaController controller,
                        WindowSession session) {
    kode_ = window.Kode;
    controller_ = controller;
    fold_ = new FoldBox(kode_, window.Main, "Manoeuvres", "Manoeuvres",
                        () => session.ListOpen, open => session.ListOpen = open,
                        "99 of 99 selected", SelectedText);
    // From edge to edge, for the light of the rows.
    fold_.Content.Padding(0);
    BuildColumnNames();
    KodeWindow.Rule(fold_.Content);
    BuildTable();
    BuildButtons(session, window.Shield);
    kode_.AddSync(Sync);
  }

  // Every frame, also while the section is folded.
  private string SelectedText() {
    PresentationModel model = controller_.Model;
    if (model != null && (model.ChosenCount != selected_count_ ||
                          model.ManoeuvreCount != selected_all_)) {
      selected_count_ = model.ChosenCount;
      selected_all_ = model.ManoeuvreCount;
      selected_ = ManoeuvreTexts.Selected(selected_count_, selected_all_);
    }
    return selected_;
  }

  private void BuildColumnNames() {
    column_names_ = UiParts.Row(fold_.Content, "RowColumnNames");
    column_names_.Padding(margin, margin, 0, 0).Spacing(spacing);
    // Over the boxes.
    UIEmpty box = column_names_.Add<UIEmpty>("BoxColumn");
    box.Finish();
    var box_size = box.gameObject.AddComponent<LayoutElement>();
    KodeWindow.Styled(box.gameObject, theme => {
      box_size.minWidth = box_size.preferredWidth = BoxWidth(theme);
    });
    UIText name = KodeWindow.Label(column_names_, "Name", true);
    name.name = "NameColumn";
    KodeWindow.ToneText(name, KodeWindow.Tone.Dim);
    KodeWindow.ToneText(UiParts.Cell(column_names_, "DeltaVColumn", "Δv [m/s]",
                                     delta_v_template),
                        KodeWindow.Tone.Dim);
    KodeWindow.ToneText(UiParts.Cell(column_names_, "TimeColumn", "Ignition",
                                     time_template),
                        KodeWindow.Tone.Dim);
  }

  private static float BoxWidth(Theme theme) => theme.FontSize + 2;

  private void BuildTable() {
    // Without rows: they come with the first plan, once the window is laid out.
    rows_ = new VirtualList<Row>(kode_, fold_.Content, 0, 0, MakeRow,
                                 row => row.Root.rectTransform, Bind);
    rows_.View.name = "ManoeuvreTable";
    rows_.View.BackgroundColor(Color.clear);
    rows_.ViewportRect.gameObject.AddComponent<NestedScroll>().List =
        rows_.ScrollRect;
  }

  private void BuildButtons(WindowSession session, PopupShield shield) {
    Layout row = UiParts.Row(fold_.Content, "RowManoeuvreButtons");
    row.Padding(margin, margin, 2, 0);
    UiParts.Button(row, "SelectUpcoming", "Select upcoming",
                   controller_.SelectUpcoming);
    UiParts.Button(row, "Clear", "Clear", controller_.ClearChosen);
    KodeWindow.FlexibleSpace(row);
    UIButton details = null;
    details = UiParts.Button(row, "Details", "Details »", () => {
      shield.WindowMayMove(details.rectTransform);
      session.DetailsOpen = !session.DetailsOpen;
    });
    kode_.BindRole(details, () => session.DetailsOpen ? ButtonRole.Selected
                                                      : ButtonRole.Normal);
    UiParts.EnableWhen(
        kode_, details, () => controller_.Model?.ManoeuvreCount > 0,
        () => controller_.Model?.ManoeuvreCount == 0
                  ? "The plan has no manoeuvres."
                  : null);
  }

  // Per frame while the window is shown.
  private void Sync() {
    PresentationModel model = controller_.Model;
    if (model == null) {
      return;
    }
    bool has_plan = model.HasPlan;
    if (fold_.Box.activeSelf != has_plan) {
      fold_.Box.SetActive(has_plan);
    }
    // Rows are never made while the section is folded or behind the Settings
    // page: KSP's TextMesh Pro reads the alignment wrong of a text that wakes
    // with one already set.
    if (!has_plan || !fold_.Content.gameObject.activeInHierarchy) {
      return;
    }
    Refresh(model);
    VirtualListModel list = rows_.Model;
    for (int i = list.RenderFirst; i <= list.RenderLast; ++i) {
      Row row = rows_.RowAt(i);
      if (row != null) {
        ShowChanges(row);
      }
    }
  }

  // Other rows only with another plan.
  private void Refresh(PresentationModel model) {
    if (!model_.Update(model.Rows)) {
      return;
    }
    float height = model_.VisibleRows * UiParts.TableRowHeight(Theme.Current);
    rows_.View.PreferredHeight(height);
    // VirtualList always leaves room for its bar.
    float bar = model_.Scrolls ? scrollbar_width : 0;
    rows_.ViewportRect.offsetMax = new Vector2(-bar, 0);
    column_names_.Padding(margin, margin + (int)bar, 0, 0);
    rows_.SetCount(model_.Rows.Count);
    rows_.Rebind();
    rows_.SetOffset(0);
    rows_.ScrollTo(model_.FirstAhead, ScrollAlign.Start);
  }

  private Row MakeRow(UIObject parent) {
    var row = new Row();
    Layout root = row.Root = parent.Add<Layout>("Row");
    root.Horizontal().ControlChildSize(true, true)
        .ChildForceExpand(false, false).ChildAlignment(TextAnchor.MiddleLeft)
        .Padding(margin, margin, 0, 0).Spacing(spacing);
    root.Finish();
    UiParts.TableRow(root.gameObject);
    row.Fill = root.gameObject.AddComponent<Image>();
    row.Button = root.gameObject.AddComponent<ListButton>();
    KodeWindow.NoSelect(row.Button).transition = Selectable.Transition.None;
    row.Button.Pressed = () => model_.Press(ManoeuvrePart.Row, row.Item);
    row.Button.Clicked = () => {
      if (IsClick(ManoeuvrePart.Row, row)) {
        controller_.ShowInDetails(row.Item.Index);
      }
    };
    root.gameObject.AddComponent<HoverReport>().Hovered = hovered => {
      row.Hovered = hovered;
      Paint(row);
    };
    AddEdge(row);
    AddBox(row);

    UIEmpty indent = root.Add<UIEmpty>("Indent");
    indent.PreferredWidth(target_indent).Finish();
    row.Indent = indent.gameObject;
    row.Name = KodeWindow.Label(root, "");
    row.Name.name = "Name";
    row.Name.tmpText.overflowMode = TextOverflowModes.Ellipsis;
    row.Name.tmpText.parseCtrlCharacters = false;
    UiParts.Verbatim(row.Name);
    // Where there is no room for all of it, the name is cut, not the tag.
    row.NameSize = row.Name.GetComponent<LayoutElement>();
    row.NameSize.minWidth = 0;
    Tooltips.Add(row.Name.gameObject,
                 () => row.Name.tmpText.isTextTruncated
                           ? RichText.Escape(row.Name.tmpText.text)
                           : null);
    row.Rcs = Tag(root, "Rcs", "<b>RCS</b>");
    AddRcsWarning(row);
    KodeWindow.FlexibleSpace(root);
    // As wide as its text: a small Δv, as of an RCS burn, leaves its room to
    // the name.
    row.DeltaV = KodeWindow.Label(root, "");
    row.DeltaV.name = "DeltaV";
    row.DeltaV.tmpText.alignment = TextAlignmentOptions.Right;
    row.DeltaVSize = row.DeltaV.GetComponent<LayoutElement>();
    row.Time = UiParts.Cell(root, "Time", "", time_template);
    return row;
  }

  // The triangle after the tag, and what it and the tag say under the pointer.
  private void AddRcsWarning(Row row) {
    row.RcsWarning = UiParts.Icon(row.Root, "RcsWarning", UiIcons.Warning,
                                  theme => theme.Bad);
    // Off by default; a tooltip needs it.
    row.RcsWarning.raycastTarget = true;
    row.RcsWarning.gameObject.SetActive(false);
    Func<string> tooltip = () => IsWarnedAt(row)
                                     ? RichText.Escape(RcsRotationWarning.Text)
                                     : null;
    Tooltips.Add(row.RcsWarning.gameObject, tooltip);
    Tooltips.Add(row.Rcs.gameObject, tooltip);
  }

  // A target's row has the index -1, which also says "no warning": it is not
  // on RCS.
  private bool IsWarnedAt(Row row) {
    PresentationModel model = controller_.Model;
    return model != null && row.Item != null && row.Item.OnRcs &&
           row.Item.Index == model.RcsWarningIndex;
  }

  // The green mark of the manoeuvre the details are about.
  private static void AddEdge(Row row) {
    var edge = new GameObject("Edge", typeof(RectTransform), typeof(Image),
                              typeof(LayoutElement)) {
        layer = row.Root.gameObject.layer,
    };
    edge.GetComponent<LayoutElement>().ignoreLayout = true;
    var rect = (RectTransform)edge.transform;
    rect.SetParent(row.Root.transform, false);
    rect.anchorMin = Vector2.zero;
    rect.anchorMax = new Vector2(0, 1);
    rect.pivot = new Vector2(0, 0.5f);
    rect.sizeDelta = new Vector2(edge_width, 0);
    rect.anchoredPosition = Vector2.zero;
    row.Edge = edge.GetComponent<Image>();
    row.Edge.raycastTarget = false;
  }

  private void AddBox(Row row) {
    row.Box = kode_.SelectBox(
        row.Root, () => row.Item != null && row.Item.Checked, chosen => {
          // Refused, the box goes back to what the controller says.
          if (IsClick(ManoeuvrePart.Box, row)) {
            controller_.SetChosen(row.Item.Index, chosen);
          }
        }, "Select");
    row.Box.gameObject.AddComponent<PressReport>().Pressed =
        () => model_.Press(ManoeuvrePart.Box, row.Item);
    // It keeps its place in the row of a target.
    GameObject cell = KodeWindow.RowOf(row.Box);
    cell.name = "BoxCell";
    row.BoxDim = cell.AddComponent<CanvasGroup>();
    var size = cell.GetComponent<LayoutElement>();
    if (size == null) {
      size = cell.AddComponent<LayoutElement>();
    }
    KodeWindow.Styled(cell, theme => {
      size.minWidth = size.preferredWidth = BoxWidth(theme);
    });
  }

  private static UIText Tag(Layout row, string name, string text) {
    UIText tag = KodeWindow.Label(row, text);
    tag.name = name;
    var size = tag.GetComponent<LayoutElement>();
    KodeWindow.Styled(tag.gameObject, theme => {
      size.minWidth = size.preferredWidth =
          Mathf.Ceil(TextMeasure.Measure(text, theme).x) + 1;
    });
    return tag;
  }

  // Judged by the rows the controller has now, not by those drawn last.
  private bool IsClick(ManoeuvrePart part, Row row) {
    PresentationModel model = controller_.Model;
    if (model == null || row.Item == null) {
      return false;
    }
    Refresh(model);
    return model_.Click(part, row.Item);
  }

  private void Bind(Row row, int index) {
    ManoeuvreRow item = model_.Rows[index];
    if (item != row.Item) {
      row.Root.name =
          item.IsTarget ? "Target:" + index : "Manoeuvre:" + item.Index;
      row.Box.name = "Tick:" + item.Index;
    }
    row.Item = item;
    row.Button.enabled = !item.IsTarget;
    SetActive(row.Box.gameObject, !item.IsTarget);
    SetActive(row.Indent, item.IsTarget);
    SetActive(row.Rcs.gameObject, item.OnRcs);
    SetActive(row.RcsWarning.gameObject, IsWarnedAt(row));
    // Its room goes to the name, which has the periapsis.
    SetActive(row.DeltaV.gameObject, !item.IsTarget);
    string name = ManoeuvreTexts.Name(item);
    row.Name.Text(name);
    row.NameSize.preferredWidth =
        Mathf.Ceil(TextMeasure.Measure(name, Theme.Current).x) + 2;
    string delta_v = item.IsTarget ? "" : Format.DeltaV(item.DeltaV);
    row.DeltaV.Text(delta_v);
    row.DeltaVSize.minWidth = row.DeltaVSize.preferredWidth =
        Mathf.Ceil(TextMeasure.Measure(delta_v, Theme.Current).x) + 2;
    row.Box.SetIsOnWithoutNotify(item.Checked);
    ShowTime(row);
    Paint(row);
  }

  // What changes in a row by itself.
  private void ShowChanges(Row row) {
    ManoeuvreRow item = row.Item;
    SetActive(row.RcsWarning.gameObject, IsWarnedAt(row));
    if (item.ColumnTime != row.ShownTime) {
      ShowTime(row);
    }
    if (item.Past != row.ShownPast || item.InDetails != row.ShownInDetails) {
      Paint(row);
    }
  }

  private static void ShowTime(Row row) {
    row.ShownTime = row.Item.ColumnTime;
    row.Time.Text(row.ShownTime ?? "");
  }

  private static void Paint(Row row) {
    ManoeuvreRow item = row.Item;
    if (item == null) {
      return;
    }
    row.ShownPast = item.Past;
    row.ShownInDetails = item.InDetails;
    row.Fill.color = item.InDetails                  ? in_details_
                     : row.Hovered && !item.IsTarget ? hover_
                                                     : Color.clear;
    Theme theme = Theme.Current;
    row.Edge.color = item.InDetails ? theme.Accent : Color.clear;
    row.Box.interactable = !item.Past;
    row.BoxDim.alpha = item.Past ? ComboBox.LockedAlpha : 1;
    Color past = theme.Dim;
    past.a = 0.65f;
    Color text = item.Past       ? past
                 : item.IsTarget ? theme.Dim
                                 : theme.Text;
    row.Name.tmpText.color = text;
    row.DeltaV.tmpText.color = text;
    row.Time.tmpText.color = text;
    row.Rcs.tmpText.color = item.Past ? past : theme.Bad;
  }

  private static void SetActive(GameObject part, bool active) {
    if (part.activeSelf != active) {
      part.SetActive(active);
    }
  }
}

}  // namespace Talaria.UI
