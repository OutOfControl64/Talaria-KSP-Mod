namespace Talaria.UI {

// What of the window outlives a change of scene (quickload, revert, a visit to
// the tracking station), for the save it belongs to; the addon and the
// controller keep their own.
internal sealed class WindowSession {
  private static WindowSession current_;

  private readonly string save_folder_;

  // The section "Manoeuvres" is unfolded.
  public bool ListOpen = true;
  // "Details »" is on. The panel goes with the list: it is closed while that is
  // folded, and back with it.
  public bool DetailsOpen;
  // The page "Settings" stands in place of the sections: neither the list nor
  // the panel is shown then, and both are as before once it is closed. Each new
  // window starts without it.
  public bool SettingsOpen;
  public bool ListShown => !SettingsOpen && ListOpen;
  public bool DetailsShown => ListShown && DetailsOpen;
  // The history under the status line is unfolded.
  public bool HistoryOpen;
  // The section "Diagnostics" of the Settings page is unfolded.
  public bool DiagnosticsOpen;
  // The section "Recompute in Hermes" is unfolded.
  public bool RequestOpen = true;

  private WindowSession(string save_folder) {
    save_folder_ = save_folder;
  }

  // The one of the scene before, or a new one in another save.
  public static WindowSession For(string save_folder) {
    if (current_ == null || current_.save_folder_ != save_folder) {
      current_ = new WindowSession(save_folder);
    }
    return current_;
  }
}

}  // namespace Talaria.UI
