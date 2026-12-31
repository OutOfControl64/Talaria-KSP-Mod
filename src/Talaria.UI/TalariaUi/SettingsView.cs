using System;
using KodeKit;
using KodeUI;
using UnityEngine;
using UnityEngine.UI;

namespace Talaria.UI {

// The page "Settings": shown in place of the sections while the gear is lit.
internal sealed class SettingsView {
  private static readonly string[] keep_corrections_names_ =
      Array.ConvertAll(TalariaSettings.KeepCorrectionsChoices,
                       count => count == 0 ? "all" : "last " + count);

  private readonly UiWindow window_;
  private readonly KodeWindow kode_;
  private readonly TalariaController controller_;
  private readonly WindowSession session_;
  private GameObject page_;
  private GameObject gear_lit_;
  private UIText versions_;
  private GameObject safe_mode_;
  private UIText safe_mode_text_;
  private GameObject self_test_box_;
  private UIText self_test_;

  // Null until the first sync: during the build the page stays active, as
  // KSP's TextMesh Pro needs.
  private bool? shown_;
  // What the texts were made of.
  private bool? untested_;
  private string version_;
  // Unlike a missing text, so that the first sync hides the empty box.
  private string self_test_lines_ = "";

  private TalariaSettings Settings => controller_.Settings;

  public SettingsView(UiWindow window, TalariaController controller,
                      WindowSession session, UIButton gear) {
    window_ = window;
    kode_ = window.Kode;
    controller_ = controller;
    session_ = session;
    LightGear(gear);
    Layout page = KodeWindow.Panel(window.Content);
    page.name = "SettingsPage";
    page.Spacing(4);
    page_ = page.gameObject;
    BuildBack(page);
    BuildWindow(page);
    BuildDefaults(page);
    BuildPlans(page);
    BuildList(page);
    BuildSafeMode(page);
    BuildDiagnostics(page);
    kode_.AddSync(Sync);
  }

  // A second gear over the button's, in the accent colour: the button paints
  // its own icon.
  private void LightGear(UIButton gear) {
    Transform icon = gear.Content.transform.Find("Icon");
    var lit = new GameObject("SettingsLit", typeof(RectTransform),
                             typeof(Image)) {layer = icon.gameObject.layer};
    var rect = (RectTransform)lit.transform;
    rect.SetParent(icon, false);
    rect.anchorMin = Vector2.zero;
    rect.anchorMax = Vector2.one;
    rect.offsetMin = rect.offsetMax = Vector2.zero;
    var image = lit.GetComponent<Image>();
    image.sprite = UiIcons.Gear;
    image.preserveAspect = true;
    image.raycastTarget = false;
    KodeWindow.Styled(lit, theme => image.color = theme.Accent);
    gear_lit_ = lit;
  }

  private void BuildBack(Layout page) {
    Layout row = UiParts.Row(page, "RowBack");
    UiParts.Button(row, "Back", "‹ Back",
                   () => session_.SettingsOpen = false);
    versions_ = UiParts.Note(row, "Versions", "");
  }

  private void BuildWindow(Layout page) {
    Layout box = UiParts.Section(kode_, page, "SettingsWindow", "Window",
                                 null, null);
    AddPercent(box, "UiScale", "UI scale", TalariaSettings.MinUiScale,
               TalariaSettings.MaxUiScale, () => Settings.UiScale,
               controller_.SetUiScale);
    AddPercent(box, "Opacity", "Opacity", TalariaSettings.MinWindowOpacity, 1,
               () => Settings.WindowOpacity, controller_.SetWindowOpacity);
    Layout row = AddLabelled(box, "Size", "Size");
    UiParts.Button(row, "ResetSize", "Reset to automatic",
                   controller_.ResetUiWindowSize);
  }

  // "Row<name>": the label, and what follows at the right edge.
  private static Layout AddLabelled(Layout box, string name, string label) {
    Layout row = UiParts.Row(box, "Row" + name);
    KodeWindow.Label(row, label).name = name + "Label";
    KodeWindow.FlexibleSpace(row);
    return row;
  }

  // In %, set when the typing ends: the window does not change under the
  // pointer while a number is being typed.
  private void AddPercent(Layout box, string name, string label, double min,
                          double max, Func<double> get, Action<double> set) {
    Layout row = AddLabelled(box, name, label);
    UiParts.NumberField(kode_, row, name, label, () => Percent(get()),
                        value => set(value / 100.0), Percent(max), "%",
                        min: Percent(min), at_end: true);
  }

  private static int Percent(double fraction) =>
      (int)Math.Round(100 * fraction);

  private void BuildDefaults(Layout page) {
    Layout box = UiParts.Section(kode_, page, "SettingsDefaults",
                                 "Defaults for new flight plans", null, null);
    UiParts.Choice(kode_,
                   AddLabelled(box, "DefaultMaxSteps",
                               "Max. steps per segment"),
                   "DefaultMaxSteps", "Default max. steps per segment",
                   PlannerChoices.MaxStepsNames,
                   () => Settings.MaxStepsIndex,
                   controller_.SetDefaultMaxStepsIndex);
    UiParts.Choice(kode_,
                   AddLabelled(box, "DefaultTolerance", "Tolerance"),
                   "DefaultTolerance", "Default tolerance",
                   PlannerChoices.ToleranceNames,
                   () => Settings.ToleranceIndex,
                   controller_.SetDefaultToleranceIndex);
  }

  private void BuildPlans(Layout page) {
    Layout box = UiParts.Section(kode_, page, "SettingsPlans",
                                 "Plans from Hermes", null, null);
    const string label = "Keep corrections of a vessel";
    UiParts.Choice(
        kode_, AddLabelled(box, "KeepCorrections", label), "KeepCorrections",
        label, keep_corrections_names_,
        () => Array.IndexOf(TalariaSettings.KeepCorrectionsChoices,
                            Settings.KeepCorrections),
        index => controller_.SetKeepCorrections(
            TalariaSettings.KeepCorrectionsChoices[index]));
  }

  private void BuildList(Layout page) {
    Layout box = UiParts.Section(kode_, page, "SettingsList",
                                 "Manoeuvre list", null, null);
    Toggle flybys = kode_.CheckBox(
        box, "Show flybys without a manoeuvre", () => Settings.ShowFlybys,
        controller_.SetShowFlybys, name: "ShowFlybys");
    flybys.name = "ShowFlybys";
    GameObject row = KodeWindow.RowOf(flybys);
    row.name = "RowShowFlybys";
    Tooltips.Add(row, "On: the manoeuvre list shows the periapsis " +
                      "(altitude, time) of every target. Off: only of those " +
                      "with a burn within an hour of it.");
  }

  private void BuildSafeMode(Layout page) {
    Layout box = UiParts.Section(kode_, page, "SettingsSafeMode", "Safe mode",
                                 null, null);
    safe_mode_ = box.gameObject;
    safe_mode_text_ = UiParts.Note(box, "SafeModeText", "");
    Layout row = UiParts.Row(box, "RowTurnSafeModeOn");
    UiParts.Button(row, "TurnSafeModeOn", "Turn safe mode on",
                   controller_.TurnSafeModeOn);
  }

  private void BuildDiagnostics(Layout page) {
    var fold = new FoldBox(kode_, page, "Diagnostics", "Diagnostics",
                           () => session_.DiagnosticsOpen,
                           open => session_.DiagnosticsOpen = open,
                           null, null);
    LayoutPanel report = KodeWindow.Box(fold.Content);
    report.name = "SelfTestBox";
    report.Padding(6, 6, 3, 3);
    self_test_box_ = report.gameObject;
    self_test_ = KodeWindow.Paragraph(report, "");
    self_test_.name = "SelfTest";
    UiParts.Verbatim(self_test_);

    Layout row = UiParts.Row(fold.Content, "RowVesselState");
    AddDiagnostic(row, "SendVesselState", "Send vessel state",
                  controller_.SendVesselState);
    AddDiagnostic(row, "DumpVesselState", "Dump vessel state",
                  controller_.DumpVesselState);
    AddDiagnostic(UiParts.Row(fold.Content, "RowReadFlightPlan"),
                  "ReadSelectedFlightPlan", "Read selected flight plan",
                  controller_.ReadFlightPlan);
  }

  private void AddDiagnostic(Layout row, string name, string text,
                             Action click) {
    UIButton button = UiParts.Button(row, name, text, click, flexible: true);
    UiParts.EnableWhen(
        kode_, button,
        () => controller_.Model?.Actions.Diagnostics.Enabled ?? false,
        () => controller_.Model?.Actions.Diagnostics.Reason);
  }

  // Per frame while the window is shown.
  private void Sync() {
    bool open = session_.SettingsOpen;
    if (open != shown_) {
      shown_ = open;
      window_.Columns.gameObject.SetActive(!open);
      page_.SetActive(open);
      gear_lit_.SetActive(open);
      window_.LayOutNow();
    }
    bool turned_off = controller_.SafeModeTurnedOff;
    if (safe_mode_.activeSelf != turned_off) {
      safe_mode_.SetActive(turned_off);
    }
    if (open) {
      SyncTexts();
    }
  }

  private void SyncTexts() {
    string version = controller_.PrincipiaVersion;
    bool untested = controller_.PrincipiaUntested;
    if (version != version_ || untested != untested_) {
      version_ = version;
      untested_ = untested;
      string talaria = "Talaria " + TalariaController.TalariaVersion;
      versions_.Text(version == null
          ? talaria
          : $"{talaria} · Principia {version} " +
            (untested ? "(not tested)" : "(tested)"));
      safe_mode_text_.Text(
          $"Safe mode is off for Principia {version}, which is not tested " +
          "with Talaria: automatic reads and writes are on.");
    }
    string lines = controller_.SelfTestText;
    if (lines != self_test_lines_) {
      self_test_lines_ = lines;
      self_test_box_.SetActive(lines != null);
      self_test_.Text(lines ?? "");
    }
  }
}

}  // namespace Talaria.UI
