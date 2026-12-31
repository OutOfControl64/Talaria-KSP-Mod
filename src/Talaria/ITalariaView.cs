namespace Talaria {

// What the addon needs of the window it created (TalariaAddon.CreateWindow).
// Whether the window is shown is the addon's: the window reads its WindowShown.
internal interface ITalariaView {
  // The manoeuvre list is open, and with it the details panel: what the
  // controller's Update does for what the window shows.
  bool ListOpen { get; }
  bool DetailsOpen { get; }
}

}  // namespace Talaria
