namespace Talaria {

// What an action clicked in the window did, for the user.
public struct ActionResult {
  public ActionResult(MessageSeverity severity, string text) {
    Severity = severity;
    Text = text;
  }

  public MessageSeverity Severity { get; }
  public string Text { get; }

  public static ActionResult Done(string text) =>
      new ActionResult(MessageSeverity.Info, text);

  // Not carried out, and nothing is broken: the user can do something about
  // the reason.
  public static ActionResult Refused(string reason) =>
      new ActionResult(MessageSeverity.Warning, reason);

  public static ActionResult Failed(string reason) =>
      new ActionResult(MessageSeverity.Error, reason);
}

}  // namespace Talaria
