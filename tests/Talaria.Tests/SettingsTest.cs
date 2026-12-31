using Xunit;

namespace Talaria.Tests {

public class SettingsTest {
  [Fact]
  public void Defaults() {
    var settings = TalariaSettings.Parse("");
    Assert.Equal(16384, settings.MaxSteps);
    Assert.Equal(1.0, settings.Tolerance);
    Assert.Equal("1 m", PlannerChoices.ToleranceNames[settings.ToleranceIndex]);
    Assert.Equal(TalariaSettings.DefaultWindowX, settings.WindowX);
    Assert.Equal(TalariaSettings.DefaultWindowY, settings.WindowY);
    Assert.Equal(1.0, settings.WindowOpacity);
    Assert.Equal(1.0, settings.UiScale);
    Assert.Equal(0f, settings.UiWidth);
    Assert.Equal(0f, settings.UiHeight);
  }

  // The scale and the size of the window before 0.23.0 are not taken over,
  // only its position.
  [Fact]
  public void KeysOfTheOldWindowStillLoad() {
    var old = TalariaSettings.Parse(
        "font_scale = 1.5\nwindow_width = 581\nwindow_height = 620\n" +
        "window_x = 674\n");
    Assert.Equal(1.0, old.UiScale);
    Assert.Equal(0f, old.UiWidth);
    Assert.Equal(0f, old.UiHeight);
    Assert.Equal(674f, old.WindowX);

    old.UiScale = 1.2;
    old.UiWidth = 450.5f;
    old.UiHeight = 700;
    string text = old.Format();
    Assert.DoesNotContain("font_scale", text);
    Assert.DoesNotContain("window_width", text);
    Assert.DoesNotContain("window_height", text);
    var parsed = TalariaSettings.Parse(text);
    Assert.Equal(1.2, parsed.UiScale);
    Assert.Equal(450.5f, parsed.UiWidth);
    Assert.Equal(700f, parsed.UiHeight);
  }

  [Fact]
  public void UiWindowOutOfRange() {
    var settings = TalariaSettings.Parse(
        "ui_scale = 9\nui_width = -5\nui_height = 1e9\n");
    Assert.Equal(TalariaSettings.MaxUiScale, settings.UiScale);
    Assert.Equal(0f, settings.UiWidth);
    Assert.Equal(10000f, settings.UiHeight);
  }

  [Fact]
  public void RoundTrip() {
    var settings = new TalariaSettings {
        UiScale = 1.3,
        WindowX = 12,
        WindowY = 345.5f,
        WindowOpacity = 0.7,
        MaxStepsIndex = 6,
        ToleranceIndex = 3,
    };
    var parsed = TalariaSettings.Parse(settings.Format());
    Assert.Equal(1.3, parsed.UiScale);
    Assert.Equal(12f, parsed.WindowX);
    Assert.Equal(345.5f, parsed.WindowY);
    Assert.Equal(0.7, parsed.WindowOpacity);
    Assert.Equal(6, parsed.MaxStepsIndex);
    Assert.Equal(3, parsed.ToleranceIndex);
    Assert.Equal(1e-3, parsed.Tolerance);
    // Old settings files may still contain the removed `rcs_auto`.
    var old = TalariaSettings.Parse("rcs_auto = 1\n");
    Assert.Equal(1.0, old.UiScale);
  }

  [Fact]
  public void FlybysAndTimeDisplay() {
    var defaults = TalariaSettings.Parse("");
    Assert.True(defaults.ShowFlybys);
    Assert.Equal(TimeDisplay.Principia, defaults.TimeDisplay);

    var settings = new TalariaSettings {
        ShowFlybys = false,
        TimeDisplay = TimeDisplay.Date,
    };
    var parsed = TalariaSettings.Parse(settings.Format());
    Assert.False(parsed.ShowFlybys);
    Assert.Equal(TimeDisplay.Date, parsed.TimeDisplay);
    Assert.Equal(TimeDisplay.Mission,
                 TalariaSettings.Parse("time_display = 1\n").TimeDisplay);
    foreach (string invalid in new[] {"3", "-1", "1.5", "1e20"}) {
      Assert.Equal(
          TimeDisplay.Principia,
          TalariaSettings.Parse($"time_display = {invalid}\n").TimeDisplay);
    }
  }

  [Fact]
  public void PrincipiaSafeModeOff() {
    const string version =
        "2026061503-Lejeune Dirichlet-0-gc6db14e961191ce8fd931d3302bfa7f7e8";
    Assert.Null(TalariaSettings.Parse("").PrincipiaSafeModeOff);
    Assert.DoesNotContain("principia_safe_mode_off",
                          new TalariaSettings().Format());
    var settings = new TalariaSettings { PrincipiaSafeModeOff = version };
    string text = settings.Format();
    Assert.Contains($"principia_safe_mode_off = {version}\n", text);
    Assert.Equal(version, TalariaSettings.Parse(text).PrincipiaSafeModeOff);
    Assert.Equal(
        "2026091103-Lévy-0-gc6db14e9",
        TalariaSettings.Parse(
            "principia_safe_mode_off =  2026091103-Lévy-0-gc6db14e9 \r\n")
            .PrincipiaSafeModeOff);
    Assert.Null(TalariaSettings.Parse("principia_safe_mode_off = \n")
                    .PrincipiaSafeModeOff);
  }

  [Fact]
  public void OldReadsEnabledKeyIgnored() {
    // Up to 0.19 it enabled automatic reads only; the version is in safe
    // mode again and the key is not written back.
    const string old =
        "ui_scale = 1.5\n" +
        "principia_reads_enabled = 2026091103-Lévy-0-gc6db14e9\n";
    TalariaSettings settings = TalariaSettings.Parse(old);
    Assert.Null(settings.PrincipiaSafeModeOff);
    Assert.Equal(1.5, settings.UiScale);
    string text = settings.Format();
    Assert.DoesNotContain("principia_reads_enabled", text);
    Assert.DoesNotContain("principia_safe_mode_off", text);
  }

  [Fact]
  public void InvalidValuesKeepDefaults() {
    var settings = TalariaSettings.Parse(
        "ui_scale = abc\r\nmax_steps\nunknown = 3\ntolerance = NaN\n");
    Assert.Equal(1.0, settings.UiScale);
    Assert.Equal(PlannerChoices.DefaultMaxStepsIndex, settings.MaxStepsIndex);
    Assert.Equal(PlannerChoices.DefaultToleranceIndex, settings.ToleranceIndex);
  }

  [Fact]
  public void ValuesAreClampedToTheChoices() {
    var settings = TalariaSettings.Parse(
        "ui_scale = 9\nmax_steps = 5000\n" +
        "tolerance = 1e9\nwindow_opacity = 0\n");
    Assert.Equal(TalariaSettings.MaxUiScale, settings.UiScale);
    Assert.Equal(TalariaSettings.MinWindowOpacity, settings.WindowOpacity);
    Assert.Equal(1.0, TalariaSettings.Parse("window_opacity = 3\n")
                          .WindowOpacity);
    Assert.Equal(1 << 14, settings.MaxSteps);
    Assert.Equal(1e6, settings.Tolerance);
  }

  [Fact]
  public void IndicesMatchThePlanner() {
    Assert.Equal(0, PlannerChoices.MaxStepsIndex(1));
    Assert.Equal(2, PlannerChoices.MaxStepsIndex(1000));
    Assert.Equal(0, PlannerChoices.ToleranceIndex(0));
    Assert.Equal(5, PlannerChoices.ToleranceIndex(0.1));
    Assert.Equal(PlannerChoices.Tolerances.Length,
                 PlannerChoices.ToleranceNames.Length);
  }

  [Theory]
  [InlineData("", 0)]
  [InlineData("10", 10)]
  [InlineData("20", 20)]
  [InlineData("50", 50)]
  [InlineData("0", 0)]
  [InlineData("1", 10)]
  [InlineData("11", 20)]
  [InlineData("51", 0)]
  [InlineData("-10", 0)]
  [InlineData("10.5", 20)]
  [InlineData("1e30", 0)]
  [InlineData("1e999", 0)]
  [InlineData("NaN", 0)]
  [InlineData("all", 0)]
  public void KeepCorrections(string value, int expected) {
    var settings = TalariaSettings.Parse($"keep_corrections = {value}\n");
    Assert.Equal(expected, settings.KeepCorrections);
    Assert.Equal(expected,
                 TalariaSettings.Parse(settings.Format()).KeepCorrections);
  }
}

}  // namespace Talaria.Tests
