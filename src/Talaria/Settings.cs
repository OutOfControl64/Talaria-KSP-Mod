using System;
using System.Globalization;
using System.Text;

namespace Talaria {

// The integration choices of Principia's flight planner (flight_planner.cs:
// `max_steps_`, `integration_tolerances_`, `length_integration_tolerances_names_`),
// offered the same way in Talaria's window.
internal static class PlannerChoices {
  public static readonly long[] MaxSteps = {
      1 << 6, 1 << 8, 1 << 10, 1 << 12, 1 << 14, 1 << 16, 1 << 18, 1 << 20,
  };
  public static readonly string[] MaxStepsNames = Array.ConvertAll(
      MaxSteps, s => s.ToString(CultureInfo.InvariantCulture));
  // Length tolerances in metres. The planner's tolerance buttons set the
  // speed tolerance (in m/s) to the same value.
  public static readonly double[] Tolerances = {
      1e-6, 1e-5, 1e-4, 1e-3, 1e-2, 1e-1, 1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6,
  };
  public static readonly string[] ToleranceNames = {
      "1 µm", "10 µm", "100 µm", "1 mm", "1 cm", "10 cm", "1 m", "10 m",
      "100 m", "1 km", "10 km", "100 km", "1000 km",
  };

  // 16384: Principia's new plans start at 1000 steps, which a long coast
  // exhausts quickly.
  public const int DefaultMaxStepsIndex = 4;
  public const int DefaultToleranceIndex = 6;  // 1 m.

  // The first choice at least `value` (the last one if none), as the planner
  // maps a plan's parameters to its choices.
  public static int MaxStepsIndex(long value) =>
      IndexOf(Array.FindIndex(MaxSteps, s => s >= value), MaxSteps.Length);

  public static int ToleranceIndex(double value) =>
      IndexOf(Array.FindIndex(Tolerances, t => t >= value * (1 - 1e-9)),
              Tolerances.Length);

  private static int IndexOf(int found, int length) =>
      found < 0 ? length - 1 : found;
}

// How the details panel shows a manoeuvre's time; the calendar button goes
// through them in this order.
public enum TimeDisplay {
  // As typed into Principia's burn editor: from the start of the flight plan.
  Principia = 0,
  // Mission elapsed time: from the vessel's launch.
  Mission = 1,
  // UTC date and time.
  Date = 2,
}

// Talaria's settings, kept as "key = value" lines in
// GameData/Talaria/PluginData/settings.cfg. Unknown keys and invalid values
// are ignored, so a damaged file falls back to the defaults; only a damaged
// limit of the corrections is none (KeepCorrections).
internal sealed class TalariaSettings {
  // Of UiScale.
  public const double MinUiScale = 0.8;
  public const double MaxUiScale = 2;
  public const float DefaultWindowX = 300;
  public const float DefaultWindowY = 100;
  public const double MinWindowOpacity = 0.2;
  // The choices for KeepCorrections; 0: all.
  public static readonly int[] KeepCorrectionsChoices = {10, 20, 50, 0};
  public const int DefaultKeepCorrections = 20;

  // The scale of the window, on top of the game's UI scale.
  public double UiScale = 1;
  // The size the user gave the window, in its own units (before any scale);
  // 0: automatic.
  public float UiWidth = 0;
  public float UiHeight = 0;
  // The window's top left corner on the screen; the window puts it back on
  // the screen if the resolution changed.
  public float WindowX = DefaultWindowX;
  public float WindowY = DefaultWindowY;
  // Opacity of the window's background, from MinWindowOpacity to 1; the
  // text and the controls stay opaque.
  public double WindowOpacity = 1;
  // Defaults for new flight plans, indices in PlannerChoices.
  public int MaxStepsIndex = PlannerChoices.DefaultMaxStepsIndex;
  public int ToleranceIndex = PlannerChoices.DefaultToleranceIndex;
  // Show the periapsis of every target in the manoeuvre list, also those with
  // no manoeuvre at them (HermesPlan.HasManoeuvreAt).
  public bool ShowFlybys = true;
  // How the details panel shows a manoeuvre's time.
  public TimeDisplay TimeDisplay = TimeDisplay.Principia;
  // How many corrections of a vessel stay in the link folder
  // (LinkPlans.ApplyLimit); 0: all.
  public int KeepCorrections = DefaultKeepCorrections;
  // The full Principia version (`GetVersion`) for which the user turned the
  // safe mode off ("Disable safe mode for this version"): automatic reads
  // and writes on an untested version. Null otherwise; any other version is
  // in safe mode again (SafeModeOff.Matches). The key of older versions,
  // `principia_reads_enabled` (automatic reads only), is ignored.
  public string PrincipiaSafeModeOff;

  public long MaxSteps => PlannerChoices.MaxSteps[MaxStepsIndex];
  public double Tolerance => PlannerChoices.Tolerances[ToleranceIndex];

  public static double ClampUiScale(double scale) =>
      Math.Round(Math.Max(MinUiScale, Math.Min(MaxUiScale, scale)), 2);

  public static double ClampWindowOpacity(double opacity) =>
      Math.Round(Math.Max(MinWindowOpacity, Math.Min(1, opacity)), 2);

  // The first choice at least `value`, so that a value of no choice deletes
  // nothing it did not allow; all of them for one above the last or below 1.
  public static int ValidKeepCorrections(double value) =>
      value > 0 ? Array.Find(KeepCorrectionsChoices, c => c >= value) : 0;

  public static TalariaSettings Parse(string text) {
    var settings = new TalariaSettings();
    foreach (string raw in text.Split('\n')) {
      int equals = raw.IndexOf('=');
      if (equals < 0) {
        continue;
      }
      string key = raw.Substring(0, equals).Trim();
      string text_value = raw.Substring(equals + 1).Trim();
      if (key == "principia_safe_mode_off") {
        settings.PrincipiaSafeModeOff =
            text_value.Length > 0 ? text_value : null;
        continue;
      }
      if (!double.TryParse(text_value,
                           NumberStyles.Float, CultureInfo.InvariantCulture,
                           out double value) ||
          double.IsNaN(value) || double.IsInfinity(value)) {
        if (key == "keep_corrections") {
          settings.KeepCorrections = 0;
        }
        continue;
      }
      switch (key) {
        case "ui_scale":
          settings.UiScale = ClampUiScale(value);
          break;
        case "ui_width":
          settings.UiWidth = (float)Math.Max(0, Math.Min(value, 10000));
          break;
        case "ui_height":
          settings.UiHeight = (float)Math.Max(0, Math.Min(value, 10000));
          break;
        case "window_x":
          settings.WindowX = (float)Math.Max(-10000, Math.Min(value, 10000));
          break;
        case "window_y":
          settings.WindowY = (float)Math.Max(-10000, Math.Min(value, 10000));
          break;
        case "window_opacity":
          settings.WindowOpacity = ClampWindowOpacity(value);
          break;
        case "max_steps":
          settings.MaxStepsIndex = PlannerChoices.MaxStepsIndex(
              (long)Math.Max(0, Math.Min(value, long.MaxValue / 2)));
          break;
        case "tolerance":
          settings.ToleranceIndex = PlannerChoices.ToleranceIndex(value);
          break;
        case "show_flybys":
          settings.ShowFlybys = value != 0;
          break;
        case "time_display":
          if (Enum.IsDefined(typeof(TimeDisplay), (int)value) &&
              value == Math.Floor(value)) {
            settings.TimeDisplay = (TimeDisplay)(int)value;
          }
          break;
        case "keep_corrections":
          settings.KeepCorrections = ValidKeepCorrections(value);
          break;
      }
    }
    return settings;
  }

  public string Format() {
    var text = new StringBuilder();
    text.Append("// Talaria settings, written by the mod.\n");
    Line(text, "ui_scale", UiScale);
    Line(text, "ui_width", UiWidth);
    Line(text, "ui_height", UiHeight);
    Line(text, "window_x", WindowX);
    Line(text, "window_y", WindowY);
    Line(text, "window_opacity", WindowOpacity);
    Line(text, "max_steps", MaxSteps);
    Line(text, "tolerance", Tolerance);
    Line(text, "show_flybys", ShowFlybys ? 1 : 0);
    Line(text, "time_display", (int)TimeDisplay);
    Line(text, "keep_corrections", KeepCorrections);
    if (PrincipiaSafeModeOff != null) {
      text.Append("principia_safe_mode_off = ").Append(PrincipiaSafeModeOff)
          .Append('\n');
    }
    return text.ToString();
  }

  private static void Line(StringBuilder text, string key, double value) {
    text.Append(key).Append(" = ")
        .Append(value.ToString("R", CultureInfo.InvariantCulture))
        .Append('\n');
  }
}

}  // namespace Talaria
