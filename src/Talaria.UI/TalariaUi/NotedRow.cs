using KodeKit;
using KodeUI;
using UnityEngine;
using UnityEngine.UI;

namespace Talaria.UI {

// A row "label | text" of a section, "Row<name>": the text wraps, and a dimmer
// note follows it.
internal sealed class NotedRow {
  private readonly GameObject line_;
  private readonly LayoutElement label_size_;

  public UIText Label { get; }
  public UIText Value { get; }

  // `label_template`: the label is as wide as this.
  public NotedRow(Layout box, string name, string label,
                  string label_template) {
    Layout row = UiParts.Row(box, "Row" + name);
    line_ = row.gameObject;
    row.ChildAlignment(TextAnchor.UpperLeft);
    Label = KodeWindow.Label(row, label);
    Label.name = name + "Label";
    KodeWindow.ToneText(Label, KodeWindow.Tone.Dim);
    label_size_ = Label.GetComponent<LayoutElement>();

    // The first line of a text that wraps stands level with the label, which
    // is centred in its row.
    Layout cell = row.Add<Layout>("Cell");
    cell.Vertical().ControlChildSize(true, true).ChildForceExpand(true, false);
    cell.FlexibleLayout(true, false);
    cell.Finish();
    Value = KodeWindow.Paragraph(cell, "");
    Value.name = name;
    var value_size = Value.GetComponent<LayoutElement>();
    KodeWindow.Styled(cell.gameObject, theme => {
      LabelWidth = WidthOf(label_template, theme);
      int gap = Mathf.Max(0, Mathf.RoundToInt(
          (theme.LineHeight - TextMeasure.Measure("0", theme).y) / 2));
      cell.Padding(0, 0, gap, gap);
      value_size.minHeight = 0;
    });
  }

  public float LabelWidth {
    set => label_size_.minWidth = label_size_.preferredWidth = value;
  }

  public static float WidthOf(string label, Theme theme) =>
      Mathf.Ceil(TextMeasure.Measure(label, theme).x) + 2;

  // Null hides the row.
  public void Show(NotedText? text) {
    line_.SetActive(text != null);
    if (text is NotedText noted) {
      Value.Text(RichText.Of(
          noted, ColorUtility.ToHtmlStringRGB(Theme.Current.Dim)));
    }
  }
}

}  // namespace Talaria.UI
