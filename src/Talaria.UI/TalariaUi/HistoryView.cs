using KodeKit;
using KodeUI;
using UnityEngine;
using UnityEngine.UI;

namespace Talaria.UI {

// The last messages under the status line, the newest on top, as high as they
// are up to some lines and scrolled beyond that. "Log" folds it.
internal sealed class HistoryView {
  private const int max_lines = 8;
  private const int margin = 6;

  private sealed class Row {
    public GameObject Line;
    public UIText Time;
    public UIText Text;
  }

  private readonly TalariaController controller_;
  private readonly WindowSession session_;
  private readonly GameObject box_;
  private readonly LayoutElement box_size_;
  private readonly RectTransform content_;
  private readonly Image arrow_;
  private readonly Sprite closed_;
  private readonly Sprite open_;
  private readonly Row[] rows_ = new Row[MessageHistory.Capacity];
  private float max_height_;
  // Null until the first sync: during the build the box stays active, as
  // KSP's TextMesh Pro needs.
  private bool? shown_;
  private bool? arrow_open_;
  // The newest message the rows show.
  private HistoryMessage newest_;

  public HistoryView(UiWindow window, TalariaController controller,
                     WindowSession session, UIButton log) {
    controller_ = controller;
    session_ = session;
    closed_ = Sprites.Arrow(Sprites.Direction.Right);
    open_ = Sprites.Arrow(Sprites.Direction.Down);
    arrow_ = KodeWindow.AddIcon(log, closed_, false);
    KodeWindow.Styled(arrow_.gameObject,
                      theme => arrow_.color = theme.Dim);

    ScrollView list =
        UiParts.NestedList(window.Content, "History", 1, out Layout content);
    box_ = list.gameObject;
    box_size_ = list.GetComponent<LayoutElement>();
    content.Padding(margin, margin, 3, 3);
    content_ = content.rectTransform;
    KodeWindow.Styled(box_, theme => {
      max_height_ =
          max_lines * Mathf.Ceil(TextMeasure.Measure("0", theme).y) + 6;
    });
    for (int i = 0; i < rows_.Length; ++i) {
      rows_[i] = MakeRow(content, i);
    }
    window.Kode.AddSync(() => Sync(window));
  }

  private static Row MakeRow(Layout content, int index) {
    Layout line = UiParts.Row(content, "History:" + index);
    line.ChildAlignment(TextAnchor.UpperLeft);
    // Both as the lines of one paragraph: level with each other.
    UIText time = KodeWindow.Paragraph(line, "");
    time.name = "HistoryTime:" + index;
    KodeWindow.ToneText(time, KodeWindow.Tone.Dim);
    var time_size = time.GetComponent<LayoutElement>();
    UIText text = KodeWindow.Paragraph(line, "");
    text.name = "HistoryText:" + index;
    UiParts.Verbatim(text);
    var text_size = text.GetComponent<LayoutElement>();
    KodeWindow.Styled(line.gameObject, theme => {
      time_size.flexibleWidth = 0;
      time_size.minWidth = time_size.preferredWidth =
          Mathf.Ceil(TextMeasure.Measure("00:00", theme).x) + 2;
      time_size.minHeight = text_size.minHeight = 0;
    });
    return new Row {Line = line.gameObject, Time = time, Text = text};
  }

  // Per frame while the window is shown, which it is only with a model.
  private void Sync(UiWindow window) {
    MessageHistory history = controller_.Model.History;
    if (history.Newest != newest_) {
      newest_ = history.Newest;
      Show(history);
    }
    bool open = session_.HistoryOpen;
    if (open != arrow_open_) {
      arrow_open_ = open;
      arrow_.sprite = open ? open_ : closed_;
    }
    bool shown = open && newest_ != null;
    if (shown != shown_) {
      shown_ = shown;
      box_.SetActive(shown);
      window.LayOutNow();
    }
    if (!shown) {
      return;
    }
    // The content's height follows its texts, which wrap to the width it has.
    float height = Mathf.Min(content_.rect.height, max_height_);
    if (Mathf.Abs(box_size_.preferredHeight - height) > 0.5f) {
      box_size_.minHeight = box_size_.preferredHeight = height;
    }
  }

  private void Show(MessageHistory history) {
    Theme theme = Theme.Current;
    int count = history.Messages.Count;
    for (int i = 0; i < rows_.Length; ++i) {
      Row row = rows_[i];
      row.Line.SetActive(i < count);
      if (i >= count) {
        continue;
      }
      HistoryMessage message = history.Messages[count - 1 - i];
      row.Time.Text(message.Time.ToString("HH:mm"));
      row.Text.Text(message.Text);
      row.Text.tmpText.color = message.Severity switch {
          MessageSeverity.Error => theme.Bad,
          MessageSeverity.Warning => theme.Caution,
          _ => theme.Text,
      };
    }
    content_.anchoredPosition = Vector2.zero;
  }
}

}  // namespace Talaria.UI
