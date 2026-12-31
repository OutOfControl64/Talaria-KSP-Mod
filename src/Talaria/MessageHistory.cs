using System;
using System.Collections.Generic;

namespace Talaria {

public enum MessageSeverity {
  Info,
  // Not done, for a reason the user can do something about; or a result that
  // needs attention.
  Warning,
  Error,
}

public enum MessageKind {
  // The result of an action clicked in the window.
  ActionResult,
  // Hermes' query was answered.
  QueryAnswer,
  // Something about the plans in the link folder: a new plan, the end of a
  // correction request, a deletion.
  Plans,
  // The window's own, e.g. "Copied …".
  Note,
}

public sealed class HistoryMessage {
  // Local time.
  public DateTime Time;
  public MessageSeverity Severity;
  public MessageKind Kind;
  public string Text;
}

// The last messages to the user, for the log section. A new flight scene
// starts with none.
public sealed class MessageHistory {
  public const int Capacity = 20;

  // The oldest first.
  public IReadOnlyList<HistoryMessage> Messages => messages_;

  // Null without one.
  public HistoryMessage Newest =>
      messages_.Count > 0 ? messages_[messages_.Count - 1] : null;

  public void Add(DateTime local_now, MessageSeverity severity,
                  MessageKind kind, string text) {
    if (messages_.Count == Capacity) {
      messages_.RemoveAt(0);
    }
    messages_.Add(new HistoryMessage {
        Time = local_now,
        Severity = severity,
        Kind = kind,
        Text = text,
    });
  }

  private readonly List<HistoryMessage> messages_ =
      new List<HistoryMessage>();
}

}  // namespace Talaria
