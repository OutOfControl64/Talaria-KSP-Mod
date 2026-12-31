using System;
using System.Collections.Generic;
using KodeKit;
using KodeUI;
using UnityEngine;
using UnityEngine.UI;

namespace Talaria.UI {

// The contents of the mod's window: built once, then bound to the controller's
// PresentationModel; a click is one call of the controller. Any logic is the
// controller's.
internal sealed class MainWindow {
  public const float Width = 340;
  // What the details panel adds to it. "Jupiter-centred non-rotating" needs 253
  // to stay on one line.
  private const float details_width = 254;

  private sealed class BannerView {
    public BannerKind Kind;
    public GameObject Box;
    public UIText Text;
  }

  private static readonly Color red_ = new Color(1, 0.35f, 0.35f);
  private static readonly Color orange_ = new Color(0.976f, 0.451f, 0.024f);
  private static readonly Color yellow_ = new Color(0.93f, 0.79f, 0.28f);

  private readonly UiWindow window_;
  private readonly KodeWindow kode_;
  private readonly TalariaController controller_;

  // The controller's as of this frame's Sync; null during the build.
  private PresentationModel model_;

  private readonly List<BannerView> banner_views_ = new List<BannerView>();
  // The list the banners show: the controller makes a new one for a change.
  private List<Banner> banners_;

  // The message the status line shows.
  private HistoryMessage message_;
  private Image status_icon_;
  private UIText status_time_;
  private UIText status_text_;

  public MainWindow(UiWindow window, TalariaController controller,
                    WindowSession session, Action close) {
    window_ = window;
    kode_ = window.Kode;
    controller_ = controller;
    kode_.OnClose = close;
    // Unlike the sections, the page does not outlive a change of scene.
    session.SettingsOpen = false;
    UIButton gear = BuildTitleBar(session);
    window_.BeginBuild();
    BuildBanners();
    window_.AddColumns(details_width);
    _ = new PlanView(window_, controller_);
    _ = new ManoeuvresView(window_, controller_, session);
    _ = new FlightPlanView(window_, controller_);
    _ = new RecomputeView(window_, controller_, session);
    _ = new DetailsView(window_, controller_, session);
    _ = new SettingsView(window_, controller_, session, gear);
    UIButton log = BuildStatus(session);
    _ = new HistoryView(window_, controller_, session, log);
    window_.EndBuild();
  }

  // Per frame while the window is shown.
  public void Sync(PresentationModel model) {
    model_ = model;
    window_.Sync();
  }

  private UIButton BuildTitleBar(WindowSession session) {
    UIButton settings = kode_.TitleIcon(
        UiIcons.Gear, "Settings",
        () => session.SettingsOpen = !session.SettingsOpen);
    settings.name = "Settings";
    KodeWindow.NameButton(settings, "Settings");
    return settings;
  }

  // One for each place in the order of Banner.All, hidden without its banner.
  private void BuildBanners() {
    AddBanner(BannerKind.Error, "BannerError", Sprites.Cross, red_,
              new Color(0.2f, 0.12f, 0.14f));
    AddBanner(BannerKind.Warning, "BannerWarning", UiIcons.Warning, orange_,
              new Color(0.19f, 0.13f, 0.09f));
    Layout safe_mode =
        AddBanner(BannerKind.SafeMode, "BannerSafeMode", UiIcons.Warning,
                  yellow_, new Color(0.2f, 0.18f, 0.08f));
    // Under the text: beside it, the button leaves a window of the least width
    // too little room for the text.
    Layout row = UiParts.Row(safe_mode, "RowDisableSafeMode");
    KodeWindow.FlexibleSpace(row);
    UiParts.Button(row, "DisableSafeMode", "Disable safe mode for this version",
                   controller_.DisableSafeModeForThisVersion);
    // For the one after the safe mode's.
    AddBanner(BannerKind.Warning, "BannerWarning2", UiIcons.Warning, orange_,
              new Color(0.19f, 0.13f, 0.09f));
    kode_.AddSync(SyncBanners);
  }

  private Layout AddBanner(BannerKind kind, string name, Sprite icon,
                           Color edge, Color fill) {
    LayoutPanel box = KodeWindow.Box(window_.Content);
    box.name = name;
    box.Padding(8, 6, 4, 4);
    KodeWindow.Styled(box.gameObject, theme => {
      box.BackGround.sprite = Sprites.RoundedBox(3, 1, fill, edge);
      box.BackGround.type = Image.Type.Sliced;
      box.BackGround.color = Color.white;
    });
    Layout row = UiParts.Row(box, "Row" + name);
    UiParts.Icon(row, name + "Icon", icon, _ => edge);
    UIText text = KodeWindow.Paragraph(row, "");
    text.name = name + "Text";
    UiParts.Verbatim(text);
    banner_views_.Add(new BannerView {
        Kind = kind,
        Box = box.gameObject,
        Text = text,
    });
    return box;
  }

  private void SyncBanners() {
    if (model_.Banners == banners_) {
      return;
    }
    banners_ = model_.Banners;
    int next = 0;
    foreach (BannerView view in banner_views_) {
      Banner banner =
          next < banners_.Count && banners_[next].Kind == view.Kind
              ? banners_[next++]
              : null;
      view.Box.SetActive(banner != null);
      if (banner != null) {
        view.Text.Text(banner.Text);
      }
    }
  }

  // Returns the button "Log".
  private UIButton BuildStatus(WindowSession session) {
    KodeWindow.Rule(window_.Content);
    Layout row = UiParts.Row(window_.Content, "RowStatus");
    status_icon_ = UiParts.Icon(row, "StatusIcon", Sprites.Tick,
                                theme => theme.Accent);
    status_time_ = UiParts.Cell(row, "StatusTime", "", "00:00");
    KodeWindow.ToneText(status_time_, KodeWindow.Tone.Dim);
    // Before those that depend on `message_`.
    kode_.AddSync(SyncStatus);
    UiParts.ShowWhen(kode_, status_icon_.gameObject, () => message_ != null);
    UiParts.ShowWhen(kode_, status_time_.gameObject, () => message_ != null);
    // As wide as the row leaves it: a longer message is cut, the tooltip has
    // all of it.
    status_text_ = KodeWindow.LiveLabel(row, "No messages.", true);
    status_text_.name = "Status";
    UiParts.Verbatim(status_text_);
    KodeWindow.ToneText(status_text_, KodeWindow.Tone.Dim);
    // With "/": in a tooltip, TextMesh Pro reads "\r" in a path as a control
    // character.
    Tooltips.Add(status_text_.gameObject,
                 () => message_ == null
                           ? null
                           : RichText.Escape(message_.Text)
                                 .Replace('\\', '/'));

    UIButton log = KodeWindow.HeaderButton(
        row, "Log", () => session.HistoryOpen = !session.HistoryOpen);
    log.name = "Log";
    KodeWindow.NameButton(log, "Log");
    log.transform.Find("Separator").gameObject.SetActive(false);
    UiParts.EnableWhen(kode_, log, () => model_.History.Newest != null);
    return log;
  }

  private void SyncStatus() {
    HistoryMessage newest = model_.History.Newest;
    if (newest == message_) {
      return;
    }
    message_ = newest;
    // A message is never taken back: there is one from here on.
    Theme theme = Theme.Current;
    status_icon_.sprite = newest.Severity switch {
        MessageSeverity.Error => Sprites.Cross,
        MessageSeverity.Warning => UiIcons.Warning,
        _ => Sprites.Tick,
    };
    status_icon_.color = newest.Severity switch {
        MessageSeverity.Error => theme.Bad,
        MessageSeverity.Warning => theme.Caution,
        _ => theme.Accent,
    };
    status_time_.Text(newest.Time.ToString("HH:mm"));
    status_text_.Text(FirstLine(newest.Text));
    status_text_.tmpText.color = theme.Text;
  }

  private static string FirstLine(string text) {
    int end = text.IndexOf('\n');
    return end < 0 ? text : text.Substring(0, end) + " …";
  }
}

}  // namespace Talaria.UI
