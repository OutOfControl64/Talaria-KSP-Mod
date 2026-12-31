using System;
using System.Collections.Generic;
using KodeKit;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Talaria.UI {

// The section "Recompute in Hermes" of the window: the delay of a correction
// request, the button that sends one, and under it what became of it. There
// without a plan, too: a correction is a way to get one.
internal sealed class RecomputeView {
  private const float bar_height = 8;
  private const float bar_min_width = 40;
  // Of the labels of the result; a longer one is cut.
  private const float max_label_width = 160;
  // Between the rows of the area.
  private const int spacing = 2;
  // The text the area has room for below the progress bar. Δ comes from the
  // fallback font, whose lines are higher.
  private const string three_lines = "Δ\nΔ\nΔ";

  private readonly KodeWindow kode_;
  private readonly TalariaController controller_;
  private readonly FoldBox fold_;
  private readonly ClickShield shield_;

  private GameObject request_row_;
  private UIText text_;
  private LayoutElement text_size_;
  private GameObject progress_;
  private RectTransform progress_fill_;
  private UIText percent_;
  private UIButton cancel_;
  private readonly NotedRow[] results_ = new NotedRow[RequestSection.MaxRows];
  private GameObject warning_row_;
  private UIText warning_;
  private UIText message_;
  // Of the list with the results, the warning and the message.
  private RectTransform content_;

  // What the section shows: the controller makes a new one for a change.
  private RequestSection section_;

  public RecomputeView(UiWindow window, TalariaController controller,
                       WindowSession session) {
    kode_ = window.Kode;
    controller_ = controller;
    fold_ = new FoldBox(kode_, window.Main, "Recompute",
                        "Recompute in Hermes", () => session.RequestOpen,
                        open => session.RequestOpen = open,
                        "correction ready",
                        () => controller_.Model?.Recompute.Header ?? "");
    shield_ = new ClickShield(window);
    BuildDelay();
    BuildExact();
    BuildButton();
    BuildArea();
    kode_.AddSync(Sync);
  }

  private void BuildDelay() {
    Layout row = UiParts.Row(fold_.Content, "RowDelay");
    Tooltips.Add(row.gameObject, "Delay has no impact on the escape burn " +
                                 "from a parking orbit.");
    KodeWindow.Label(row, "Delay").name = "DelayLabel";
    AddField(row, "DelayDays", "Delay, days", () => controller_.TcmDaysText,
             text => controller_.TcmDaysText = text, "d");
    AddField(row, "DelayHours", "Delay, hours", () => controller_.TcmHoursText,
             text => controller_.TcmHoursText = text, "h");
    AddField(row, "DelayMinutes", "Delay, minutes",
             () => controller_.TcmMinutesText,
             text => controller_.TcmMinutesText = text, "min");
    UIText from_now = KodeWindow.Label(row, "from now");
    from_now.name = "DelayFromNow";
    KodeWindow.ToneText(from_now, KodeWindow.Tone.Dim);
  }

  // The controller has the text as typed, also one that is no number: it is red
  // then.
  private void AddField(Layout row, string name, string label,
                        Func<string> get, Action<string> set, string unit) {
    string read = null;
    bool readable = true;
    TMP_InputField field = EditFields.Field(kode_, row, get, set, 38, () => {
      string text = get();
      if (text != read) {
        read = text;
        readable = CorrectionDelay.IsReadable(text);
      }
      return readable;
    }, label: label);
    field.name = name;
    field.richText = false;
    // KodeUI puts a field's text at the top of its area, above the labels.
    EditFields.SetAlignment(field.textComponent, TextAlignmentOptions.Right);
    KodeWindow.Label(row, unit).name = name + "Unit";
  }

  private void BuildExact() {
    Toggle exact = kode_.CheckBox(
        fold_.Content, "Exactly at this time", () => controller_.TcmExact,
        value => controller_.TcmExact = value, name: "TcmExact");
    exact.name = "TcmExact";
    GameObject row = KodeWindow.RowOf(exact);
    row.name = "RowTcmExact";
    Tooltips.Add(row, "On: Hermes makes the TCM at this time, however " +
                      "small. Off: a very small TCM may move later or be " +
                      "merged into the next manoeuvre. No impact on the " +
                      "escape burn from a parking orbit.");
  }

  private void BuildButton() {
    Layout row = UiParts.Row(fold_.Content, "RowRecompute");
    // The name is from when there was a second button; automated UI tests
    // press it by that.
    UIButton button = UiParts.Button(row, "WholePlan", "Recompute",
                                     controller_.RecomputePlan,
                                     flexible: true);
    UiParts.EnableWhen(
        kode_, button,
        () => controller_.Model?.Recompute.Recompute.Enabled ?? false,
        () => controller_.Model?.Recompute.Recompute.Reason);
  }

  // What became of the request. Of one height in every state, or else each text
  // of Hermes would change the window's height, or give it a scroll bar.
  private void BuildArea() {
    Layout area = KodeWindow.Panel(fold_.Content);
    area.name = "RequestArea";
    area.Spacing(spacing);
    BuildRequest(area);
    BuildList(area);
    var size = area.GetComponent<LayoutElement>();
    // Else it had the list's, and grew beside a higher details panel.
    size.flexibleHeight = 0;
    KodeWindow.Styled(area.gameObject, theme => {
      // Of "Cancel": a text with 1 unit above and below it.
      float row = Mathf.Max(theme.LineHeight,
                            TextMeasure.Measure("0", theme).y + 2);
      size.minHeight = size.preferredHeight =
          Mathf.Ceil(row) + spacing +
          Mathf.Ceil(TextMeasure.Measure(three_lines, theme).y);
    });
  }

  // Takes what the row of the request leaves of the area.
  private void BuildList(Layout area) {
    ScrollView list =
        UiParts.NestedList(area, "RequestList", spacing, out Layout content);
    list.BackgroundColor(Color.clear);
    content_ = content.rectTransform;
    var size = list.GetComponent<LayoutElement>();
    size.flexibleHeight = 1;
    KodeWindow.Styled(list.gameObject, theme => {
      // Beside a text of the request that would fill the area.
      size.minHeight = theme.LineHeight;
    });
    for (int i = 0; i < results_.Length; ++i) {
      results_[i] = new NotedRow(content, "Result:" + i, "", "");
      UIText label = results_[i].Label;
      label.tmpText.overflowMode = TextOverflowModes.Ellipsis;
      UiParts.Verbatim(label);
      UiParts.AddCutTooltip(label.gameObject, label.tmpText);
    }
    warning_row_ = UiParts.WarningRow(content, "RequestWarning",
                                      out warning_).gameObject;
    message_ = UiParts.Note(content, "HermesMessage", "");
    UiParts.Verbatim(message_);
  }

  // "Hermes: computing [bar] 62 % [Cancel]", or a longer text that wraps beside
  // "Cancel", which stays level with the first line.
  private void BuildRequest(Layout area) {
    Layout row = UiParts.Row(area, "RowRequest");
    row.ChildAlignment(TextAnchor.UpperLeft);
    request_row_ = row.gameObject;
    text_ = KodeWindow.Paragraph(row, "");
    text_.name = "RequestText";
    UiParts.Verbatim(text_);
    UiParts.AddCutTooltip(text_.gameObject, text_.tmpText);
    text_size_ = text_.GetComponent<LayoutElement>();
    BuildProgress(row);
    percent_ = UiParts.Cell(row, "ProgressText", "", "100 %");
    cancel_ = UiParts.Button(row, "Cancel", "Cancel",
                             controller_.CancelCorrectionRequest);
    UiParts.EnableWhen(
        kode_, cancel_,
        () => controller_.Model?.Recompute.Cancel.Enabled ?? false,
        () => controller_.Model?.Recompute.Cancel.Reason);
  }

  private void BuildProgress(Layout row) {
    int layer = row.gameObject.layer;
    progress_ = new GameObject("Progress", typeof(RectTransform),
                               typeof(LayoutElement)) {layer = layer};
    progress_.transform.SetParent(row.transform, false);
    var size = progress_.GetComponent<LayoutElement>();
    size.minWidth = bar_min_width;
    size.flexibleWidth = 1;

    var bar = new GameObject("Bar", typeof(RectTransform), typeof(Image)) {
        layer = layer,
    };
    var bar_rect = (RectTransform)bar.transform;
    bar_rect.SetParent(progress_.transform, false);
    bar_rect.anchorMin = new Vector2(0, 0.5f);
    bar_rect.anchorMax = new Vector2(1, 0.5f);
    bar_rect.sizeDelta = new Vector2(0, bar_height);
    var bar_image = bar.GetComponent<Image>();
    bar_image.type = Image.Type.Sliced;
    bar_image.raycastTarget = false;

    var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image)) {
        layer = layer,
    };
    progress_fill_ = (RectTransform)fill.transform;
    progress_fill_.SetParent(bar_rect, false);
    progress_fill_.anchorMin = Vector2.zero;
    var fill_image = fill.GetComponent<Image>();
    fill_image.raycastTarget = false;
    ShowProgress(0);

    KodeWindow.Styled(progress_, theme => {
      // As high as the texts beside it.
      size.minHeight = size.preferredHeight = theme.LineHeight;
      bar_image.sprite = theme.Field.Normal;
      fill_image.color = theme.Accent;
    });
  }

  // Inside the bar's edge of 1 unit.
  private void ShowProgress(float progress) {
    progress_fill_.anchorMax = new Vector2(progress, 1);
    progress_fill_.offsetMin = new Vector2(1, 1);
    progress_fill_.offsetMax = new Vector2(1 - 2 * progress, -1);
  }

  // Per frame while the window is shown, which it is only with a model.
  private void Sync() {
    RequestSection section = controller_.Model.Recompute;
    if (section == section_) {
      return;
    }
    if (section_ != null && section_.HasCancel && !section.HasCancel) {
      shield_.Cover(cancel_.rectTransform);
    }
    // Within a request the list stays where the user scrolled it.
    if (section_?.RequestId != section.RequestId) {
      content_.anchoredPosition = Vector2.zero;
    }
    section_ = section;
    Show(section);
  }

  private void Show(RequestSection section) {
    Theme theme = Theme.Current;
    fold_.Note.tmpText.color = section.HeaderTone switch {
        RequestTone.Bad => theme.Bad,
        RequestTone.Caution => theme.Caution,
        _ => theme.Dim,
    };
    request_row_.SetActive(section.Text != null);
    text_.Text(section.Text ?? "");
    ShowBar(section);
    cancel_.gameObject.SetActive(section.HasCancel);
    ShowRows(section.Rows, theme);
    warning_row_.SetActive(section.Warning != null);
    warning_.Text(section.Warning ?? "");
    message_.gameObject.SetActive(section.Message != null);
    message_.Text(section.Message ?? "");
  }

  private void ShowBar(RequestSection section) {
    bool has_bar = section.Progress != null;
    progress_.SetActive(has_bar);
    percent_.gameObject.SetActive(has_bar);
    if (section.Progress is double progress) {
      ShowProgress((float)progress);
      percent_.Text(section.ProgressText);
    }
    // Beside the bar as wide as the text (-1: its own size), else all that the
    // row leaves.
    text_.tmpText.enableWordWrapping = !has_bar;
    // Of a text that does not fit in the area.
    text_.tmpText.overflowMode = has_bar ? TextOverflowModes.Overflow
                                         : TextOverflowModes.Ellipsis;
    text_size_.minWidth = text_size_.preferredWidth = has_bar ? -1 : 0;
    text_size_.flexibleWidth = has_bar ? 0 : 1;
  }

  private void ShowRows(IReadOnlyList<RequestRow> rows, Theme theme) {
    float label_width = 0;
    foreach (RequestRow row in rows) {
      label_width =
          Mathf.Max(label_width, NotedRow.WidthOf(row.Label, theme));
    }
    for (int i = 0; i < results_.Length; ++i) {
      NotedRow result = results_[i];
      if (i >= rows.Count) {
        result.Show(null);
        continue;
      }
      result.Label.Text(rows[i].Label);
      result.LabelWidth = Mathf.Min(label_width, max_label_width);
      result.Value.tmpText.color =
          rows[i].IsPast ? theme.Caution : theme.Text;
      result.Show(rows[i].Value);
    }
  }
}

}  // namespace Talaria.UI
