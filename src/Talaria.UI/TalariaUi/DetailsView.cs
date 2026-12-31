using System;
using KodeKit;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Talaria.UI {

// The panel at the window's right side about one manoeuvre: its frame, its Δv
// and its ignition time as typed into Principia's burn editor, each with a
// button that copies it.
internal sealed class DetailsView {
  // The longest label of the rows.
  private const string label_template = "Δv binormal";
  private const string time_template = "in 9999 d 23 h";
  private const string frame_list_tooltip =
      "The frames Hermes computed this manoeuvre in; \"New flight plan\" " +
      "writes it in the frame shown.";

  private static readonly string[] no_frames_ = {};

  private readonly UiWindow window_;
  private readonly KodeWindow kode_;
  private readonly TalariaController controller_;
  private readonly WindowSession session_;

  private readonly NotedRow frame_;
  private readonly GameObject frame_list_row_;
  private readonly NotedRow engine_;
  private readonly UIText time_note_;
  private readonly GameObject read_row_;
  private readonly UIText read_note_;

  // Those shown last, kept while the panel is closed; null before the first.
  private ManoeuvreDetails details_;
  // The texts shown that wrap: they are laid out anew only when they change.
  private string[] shown_frames_;
  private string shown_engine_;
  private string shown_time_note_ = "";
  private string shown_read_note_ = "";

  public DetailsView(UiWindow window, TalariaController controller,
                     WindowSession session) {
    window_ = window;
    kode_ = window.Kode;
    controller_ = controller;
    session_ = session;
    // Before those that depend on `details_`.
    kode_.AddSync(Sync);
    LayoutPanel box = KodeWindow.Box(window.Side);
    box.name = "DetailsPanel";
    box.Padding(6, 6, 3, 4).Spacing(2);
    BuildHeader(box);

    frame_ = AddRow(box, "Frame", "Frame");
    Tooltips.Add(frame_.Value.gameObject, ActionStates.NoOtherFrameReason);
    frame_list_row_ = BuildFrameList(box);
    engine_ = AddRow(box, "Engine", "Engine");

    // The colours of Principia's burn editor (style.cs).
    AddDeltaV(box, "Tangent", "Δv tangent", XKCDColors.NeonYellow,
              details => details.Tangent);
    AddDeltaV(box, "Normal", "Δv normal", XKCDColors.AquaBlue,
              details => details.Normal);
    AddDeltaV(box, "Binormal", "Δv binormal", XKCDColors.PurplePink,
              details => details.Binormal);

    BuildTime(box);
    time_note_ = UiParts.Note(box, "TimeNote", "");
    UiParts.Verbatim(time_note_);
    Layout read = UiParts.Row(box, "RowRead");
    read_row_ = read.gameObject;
    read_note_ = UiParts.Note(read, "ReadNote", "");
    UiParts.Verbatim(read_note_);
    UiParts.Button(read, "Read", "Read", controller_.ReadPlanStartNow);
  }

  // Per frame while the window is shown.
  private void Sync() {
    ManoeuvreDetails details =
        session_.DetailsShown ? controller_.Model?.Details : null;
    window_.ShowSide(details != null);
    if (details == null) {
      return;
    }
    details_ = details;
    if (details.FrameNames != shown_frames_) {
      shown_frames_ = details.FrameNames;
      bool choice = shown_frames_.Length > 1;
      frame_.Show(choice ? (NotedText?)null : new NotedText(shown_frames_[0]));
      frame_list_row_.SetActive(choice);
    }
    if (details.ShortEngine != shown_engine_) {
      shown_engine_ = details.ShortEngine;
      engine_.Show(new NotedText(shown_engine_));
    }
    if (details.TimeNote != shown_time_note_) {
      shown_time_note_ = details.TimeNote;
      ShowOrHide(time_note_.gameObject, time_note_, shown_time_note_);
    }
    if (details.ShortReadRow != shown_read_note_) {
      shown_read_note_ = details.ShortReadRow;
      ShowOrHide(read_row_, read_note_, shown_read_note_);
    }
  }

  // `part`, which has the label, is hidden without a text.
  private static void ShowOrHide(GameObject part, UIText label, string text) {
    part.SetActive(text != null);
    if (text != null) {
      label.Text(text);
    }
  }

  private void BuildHeader(Layout box) {
    Layout row = UiParts.Row(box, "RowDetailsHeader");
    // As wide as the row leaves it: a longer name is cut.
    UIText title = kode_.BoundLabel(row, "", () => details_?.Label ?? "", true);
    title.name = "Header";
    UiParts.Verbatim(title);
    KodeWindow.Styled(title.gameObject, theme => {
      title.tmpText.color = theme.Header;
      title.tmpText.fontStyle = FontStyles.Bold;
    });
    UiParts.AddCutTooltip(title.gameObject, title.tmpText);

    UIText time = UiParts.Cell(row, "Note", "", time_template);
    KodeWindow.ToneText(time, KodeWindow.Tone.Dim);
    string shown = "";
    kode_.AddSync(() => {
      string now = details_?.ShortTime ?? "";
      if (now != shown) {
        shown = now;
        time.Text(now);
      }
    });
  }

  // "label | text", the label as bright as those of the controls.
  private static NotedRow AddRow(Layout box, string name, string label) {
    var row = new NotedRow(box, name, label, label_template);
    KodeWindow.ToneText(row.Label, KodeWindow.Tone.Normal);
    return row;
  }

  private static UIText AddLabel(Layout row, string name, string text) {
    UIText label = KodeWindow.Label(row, text);
    label.name = name + "Label";
    var size = label.GetComponent<LayoutElement>();
    KodeWindow.Styled(label.gameObject, theme => {
      size.minWidth = size.preferredWidth =
          NotedRow.WidthOf(label_template, theme);
    });
    return label;
  }

  private GameObject BuildFrameList(Layout box) {
    Layout row = UiParts.Row(box, "RowFrameList");
    AddLabel(row, "FrameList", "Frame");
    // The list closes when the names are others, so a pick is always from
    // those of `details_`.
    var combo = new ComboBox(
        kode_, row, () => details_?.FrameIndex ?? 0,
        index => controller_.UseFrame(details_?.FrameNames, index),
        () => details_?.FrameNames ?? no_frames_, name: "Frame");
    combo.Button.name = "FrameList";
    KodeWindow.NameButton(combo.Button, "FrameList");
    // As wide as the panel leaves it: a longer name is cut.
    UIText name = combo.Button.ChildText;
    KodeWindow.WrapToWidth(name);
    name.tmpText.enableWordWrapping = false;
    name.tmpText.overflowMode = TextOverflowModes.Ellipsis;
    UiParts.Verbatim(name);
    Tooltips.Add(combo.Button.gameObject,
                 () => name.tmpText.isTextTruncated
                           ? RichText.Escape(name.tmpText.text) + "\n" +
                                 frame_list_tooltip
                           : frame_list_tooltip);
    return row.gameObject;
  }

  // "label | value | m/s | copy"; the copy has the value only.
  private void AddDeltaV(Layout box, string name, string label, Color color,
                         Func<ManoeuvreDetails, string> value) {
    Layout row = UiParts.Row(box, "Row" + name);
    UIText label_text = AddLabel(row, name, label);
    KodeWindow.Styled(label_text.gameObject,
                      _ => label_text.tmpText.color = color);
    AddValue(row, name, () => details_ == null ? "" : value(details_));
    KodeWindow.Label(row, "m/s").name = name + "Unit";
    AddCopy(row, name, label, value);
  }

  // On the right of what the row leaves it.
  private void AddValue(Layout row, string name, Func<string> value) {
    UIText text = kode_.BoundLabel(row, "", value, true);
    text.name = name;
    text.tmpText.alignment = TextAlignmentOptions.Right;
    UiParts.Verbatim(text);
  }

  private UIButton AddCopy(Layout row, string name, string what,
                           Func<ManoeuvreDetails, string> value) {
    UIButton copy = KodeWindow.IconButton(row, UiIcons.Copy, () => {
      string text = details_ == null ? null : value(details_);
      if (text != null) {
        GUIUtility.systemCopyBuffer = text;
        controller_.Report($"Copied {what}: {text}");
      }
    });
    copy.name = "Copy" + name;
    KodeWindow.NameButton(copy, copy.name);
    Tooltips.Add(copy.gameObject, "Copy");
    return copy;
  }

  private void BuildTime(Layout box) {
    Layout row = UiParts.Row(box, "RowTimeDisplay");
    KodeWindow.Label(row, "Time").name = "TimeLabel";
    KodeWindow.FlexibleSpace(row);
    // Not KodeKit's Segmented, whose cells are all as wide as the widest: there
    // is no room for that.
    Layout cells = KodeWindow.Row(row);
    cells.name = "TimeDisplay";
    cells.Spacing(1);
    cells.GetComponent<LayoutElement>().flexibleWidth = 0;
    AddTimeDisplay(cells, "TimeBurnEditor", "Burn editor",
                   TimeDisplay.Principia);
    AddTimeDisplay(cells, "TimeMet", "MET", TimeDisplay.Mission);
    AddTimeDisplay(cells, "TimeUtc", "UTC", TimeDisplay.Date);

    Layout value_row = UiParts.Row(box, "RowTime");
    AddValue(value_row, "Time", () => details_?.Time ?? "—");
    UIButton copy =
        AddCopy(value_row, "Time", "time", details => details.Time);
    UiParts.EnableWhen(kode_, copy, () => details_?.Time != null);
  }

  private void AddTimeDisplay(Layout cells, string name, string text,
                              TimeDisplay display) {
    UIButton button = UiParts.Button(
        cells, name, text, () => controller_.ShowTimeDisplay(display));
    kode_.BindRole(button, () => controller_.Settings.TimeDisplay == display
                                     ? ButtonRole.Selected
                                     : ButtonRole.Normal);
  }
}

}  // namespace Talaria.UI
