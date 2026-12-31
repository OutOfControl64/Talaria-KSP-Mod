using System;
using System.Globalization;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Talaria.UI {

// The building blocks of the window: each names its object for automated UI
// tests and takes its look from the theme.
internal static class UiParts {
  // A box with a bold orange header ("Header") and a dim note on its right
  // ("Note"); returns the box, for the rows.
  public static Layout Section(KodeWindow window, UIObject parent, string name,
                               string title, string note_template,
                               Func<string> note) {
    LayoutPanel box = KodeWindow.Box(parent);
    box.name = name;
    box.Padding(6, 6, 3, 4).Spacing(2);
    Layout row = Row(box, "Row" + name + "Header");
    SectionHeader(window, row, title, note_template, note);
    return box;
  }

  // What a header row has: the title and, unless `note` is null, the note,
  // which is returned.
  public static UIText SectionHeader(KodeWindow window, UIObject row,
                                     string title, string note_template,
                                     Func<string> note) {
    UIText header = KodeWindow.Label(row, title, true);
    header.name = "Header";
    KodeWindow.Styled(header.gameObject, theme => {
      header.tmpText.color = theme.Header;
      header.tmpText.fontStyle = FontStyles.Bold;
    });
    if (note == null) {
      return null;
    }
    UIText text = window.BoundLabel(row, note_template, note);
    text.name = "Note";
    text.tmpText.alignment = TextAlignmentOptions.Right;
    KodeWindow.ToneText(text, KodeWindow.Tone.Dim);
    return text;
  }

  public static Layout Row(UIObject parent, string name) {
    Layout row = KodeWindow.Row(parent);
    row.name = name;
    row.Spacing(6);
    return row;
  }

  // A scroll list inside the window's scrolling body, "<name>" with the bar
  // "<name>Bar", which is there only when the content is higher; the content
  // leaves room for it always. The caller gives the list its height.
  public static ScrollView NestedList(UIObject parent, string name,
                                      int spacing, out Layout content) {
    ScrollView list = KodeWindow.ScrollList(parent, 0, out content, spacing);
    list.name = name;
    ScrollRect scroll = list.ScrollRect;
    scroll.verticalScrollbar.name = name + "Bar";
    list.Viewport.gameObject.AddComponent<NestedScroll>().List = scroll;
    KodeWindow.Styled(list.gameObject, theme => {
      scroll.scrollSensitivity = 2 * Mathf.Max(theme.LineHeight, 16);
    });
    return list;
  }

  public static UIText Note(UIObject parent, string name, string text) {
    UIText label = KodeWindow.Paragraph(parent, text);
    label.name = name;
    KodeWindow.ToneText(label, KodeWindow.Tone.Dim);
    return label;
  }

  // The row "Row<name>" with an orange icon and a text from outside, `text`,
  // which wraps.
  public static Layout WarningRow(UIObject parent, string name,
                                  out UIText text) {
    Layout row = Row(parent, "Row" + name);
    Icon(row, name + "Icon", UiIcons.Warning, theme => theme.Caution);
    text = KodeWindow.Paragraph(row, "");
    text.name = name;
    Verbatim(text);
    return row;
  }

  // The whole text, while the label shows only its beginning.
  public static void AddCutTooltip(GameObject target, TMP_Text label) {
    Tooltips.Add(target, () => label.isTextTruncated
                                   ? RichText.Escape(label.text)
                                   : null);
  }

  // A right-aligned table cell as wide as its template.
  public static UIText Cell(UIObject row, string name, string text,
                            string template) {
    UIText cell = KodeWindow.Label(row, text);
    cell.name = name;
    cell.tmpText.alignment = TextAlignmentOptions.Right;
    var size = cell.GetComponent<LayoutElement>();
    KodeWindow.Styled(cell.gameObject, theme => {
      size.minWidth = size.preferredWidth =
          Mathf.Ceil(TextMeasure.Measure(template, theme).x) + 2;
    });
    return cell;
  }

  // One height for every line of a table, whatever its texts: a glyph from the
  // fallback font would make its line taller.
  public static float TableRowHeight(Theme theme) =>
      Mathf.Ceil(Mathf.Max(theme.LineHeight,
                           TextMeasure.Measure("0", theme).y + 2)) + 1;

  public static void TableRow(GameObject row) {
    var size = row.GetComponent<LayoutElement>();
    if (size == null) {
      size = row.AddComponent<LayoutElement>();
    }
    KodeWindow.Styled(row, theme => {
      size.minHeight = size.preferredHeight = TableRowHeight(theme);
    });
  }

  public static UIButton Button(UIObject row, string name, string text,
                                Action click, bool flexible = false) {
    UIButton button = KodeWindow.Button(row, text, click, flexible);
    button.name = name;
    KodeWindow.NameButton(button, name);
    return button;
  }

  // A sprite as high as the text, in a colour of the theme.
  public static Image Icon(UIObject parent, string name, Sprite sprite,
                           Func<Theme, Color> color) {
    var icon_object = new GameObject(name, typeof(RectTransform),
                                     typeof(Image), typeof(LayoutElement)) {
        layer = parent.gameObject.layer,
    };
    icon_object.transform.SetParent(parent.transform, false);
    var image = icon_object.GetComponent<Image>();
    image.sprite = sprite;
    image.raycastTarget = false;
    image.preserveAspect = true;
    var size = icon_object.GetComponent<LayoutElement>();
    KodeWindow.Styled(icon_object, theme => {
      size.minWidth = size.preferredWidth = size.minHeight =
          size.preferredHeight = theme.FontSize;
      image.color = color(theme);
    });
    return image;
  }

  // Texts that come from outside (messages, names): shown as they are.
  public static void Verbatim(UIText text) {
    text.tmpText.richText = false;
  }

  // Shown while `shown` holds, from the first sync on: during the build the
  // object stays active, as KSP's TextMesh Pro needs.
  public static void ShowWhen(KodeWindow window, GameObject part,
                              Func<bool> shown) {
    window.AddSync(() => {
      bool now = shown();
      if (part.activeSelf != now) {
        part.SetActive(now);
      }
    });
  }

  // Dimmed and not clickable while `enabled` does not hold; the tooltip, if
  // any, still opens, and says why.
  public static void EnableWhen(KodeWindow window, UIButton button,
                                Func<bool> enabled,
                                Func<string> tooltip = null) {
    var control = button.GetComponent<Button>();
    var dim = button.gameObject.AddComponent<CanvasGroup>();
    if (tooltip != null) {
      Tooltips.Add(button.gameObject, tooltip);
    }
    window.AddSync(() => {
      bool now = enabled();
      float alpha = now ? 1 : ComboBox.LockedAlpha;
      if (control.interactable != now) {
        control.interactable = now;
      }
      if (dim.alpha != alpha) {
        dim.alpha = alpha;
      }
    });
  }

  // A drop-down as wide as the longest of its names, whichever is chosen.
  // `label` names it for KodeKit: one of its own for each in the window.
  public static void Choice(KodeWindow window, UIObject row, string name,
                            string label, string[] names, Func<int> get,
                            Action<int> set) {
    var combo = new ComboBox(window, row, get, set, () => names,
                             flexible: false, name: label);
    combo.Button.name = name;
    KodeWindow.NameButton(combo.Button, name);
    var size = combo.Button.GetComponent<LayoutElement>();
    KodeWindow.Styled(combo.Button.gameObject, theme => {
      float widest = 0;
      foreach (string entry in names) {
        widest = Mathf.Max(widest, TextMeasure.Measure(entry, theme).x);
      }
      // The paddings of a ComboBox, for the caret on the right.
      size.minWidth = size.preferredWidth = Mathf.Ceil(widest) + 6 + 18 + 1;
    });
  }

  // A whole number in [min, max] and its unit. `at_end`: set only when the
  // typing ends (Enter or leaving the field), not at each key.
  public static void NumberField(KodeWindow window, UIObject row, string name,
                                 string label, Func<int> get, Action<int> set,
                                 int max, string unit, int min = 0,
                                 bool at_end = false) {
    int shown = -1;
    string text = "";
    var range = new NumberRange {
        Min = min,
        Max = max,
        Parser = ParseWhole,
        WriteAtEnd = at_end,
    };
    TMP_InputField field = EditFields.Field(window, row, () => {
      int value = get();
      if (value != shown) {
        shown = value;
        text = value.ToString(CultureInfo.InvariantCulture);
      }
      return text;
    }, s => {
      if (range.Takes(s) && ParseWhole(s, out double value)) {
        set((int)value);
      }
    }, 38, label: label, range: range);
    field.name = name;
    // KodeUI puts a field's text at the top of its area, above the labels.
    EditFields.SetAlignment(field.textComponent, TextAlignmentOptions.Right);
    KodeWindow.Label(row, unit).name = name + "Unit";
  }

  private static bool ParseWhole(string text, out double value) {
    bool whole = long.TryParse(text.Trim(), NumberStyles.Integer,
                               CultureInfo.InvariantCulture, out long number);
    value = number;
    return whole;
  }
}

}  // namespace Talaria.UI
