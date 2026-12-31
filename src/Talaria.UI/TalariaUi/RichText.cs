namespace Talaria.UI {

// Texts for a label with TextMesh Pro's tags on. Free of Unity, for the tests.
internal static class RichText {
  // A text from outside, shown as it is: no "<" of it starts a tag.
  public static string Escape(string text) =>
      text.Replace("<", "<noparse><</noparse>");

  // The text and, in another colour ("RRGGBB"), its note.
  public static string Of(NotedText text, string note_colour) =>
      string.IsNullOrEmpty(text.Note)
          ? Escape(text.Text)
          : $"{Escape(text.Text)} <color=#{note_colour}>" +
            $"{Escape(text.Note)}</color>";
}

}  // namespace Talaria.UI
