using System;
using KodeKit;
using KodeKit.Headless;
using UnityEngine;

namespace Talaria.UI {

// Offers the window of this DLL to the addon, once, while the game loads: KSP
// starts it before any scene, so whatever the flight scene creates first, the
// addon knows of it.
[KSPAddon(KSPAddon.Startup.Instantly, once: true)]
public sealed class WindowRegistration : MonoBehaviour {
  private void Awake() {
    TalariaAddon.CreateWindow = WindowHost.Create;
  }
}

// The mod's window in a flight scene: a component of the addon's object, made
// by the addon and gone with it. Shows and hides the window as the addon says
// and applies the settings of its look. For automated UI tests: `Instance`,
// `Tick`.
public sealed class WindowHost : MonoBehaviour, ITalariaView {
  private const float tooltip_delay = 0.25f;

  private TalariaAddon addon_;
  private TalariaController controller_;
  private UiWindow window_;
  private MainWindow contents_;
  private WindowSession session_;
  private Vector3 tooltip_place_;
  private Vector2 tooltip_size_;

  // Null outside the flight scene.
  public static WindowHost Instance { get; private set; }

  public bool ListOpen => session_.ListShown;
  public bool DetailsOpen => session_.DetailsShown;

  internal static ITalariaView Create(TalariaAddon addon,
                                      TalariaController controller) {
    var host = addon.gameObject.AddComponent<WindowHost>();
    try {
      host.Build(addon, controller);
    } catch {
      // The addon goes on without a window: leave nothing of this one.
      host.enabled = false;
      Destroy(host);
      throw;
    }
    return host;
  }

  private void Build(TalariaAddon addon, TalariaController controller) {
    addon_ = addon;
    controller_ = controller;
    session_ = WindowSession.For(HighLogic.SaveFolder);
    Theme.Set(UiTheme.Make());
    Tooltips.Delay = tooltip_delay;
    window_ = new UiWindow("Talaria", "Talaria", MainWindow.Width, controller);
    contents_ = new MainWindow(window_, controller, session_,
                               addon.CloseWindow);
    Instance = this;
  }

  private void Update() {
    Tick();
  }

  // The work of a frame, public so that an automated UI test can measure what
  // it allocates.
  public void Tick() {
    TalariaSettings settings = controller_.Settings;
    window_.SetScale((float)settings.UiScale);
    window_.SetOpacity((float)settings.WindowOpacity);
    // Just opened, there is nothing to show until the controller's Update has
    // filled the model.
    PresentationModel model = addon_.WindowShown ? controller_.Model : null;
    window_.SetShown(model != null);
    if (model != null) {
      contents_.Sync(model);
    }
  }

  // After every Update, in which popups open, and after KodeKit's Tooltips
  // placed the tooltip.
  private void LateUpdate() {
    window_.Shield.Sync();
    ClickGuard.Cover();
    ScaleTooltip();
  }

  private void OnDestroy() {
    if (Instance == this) {
      Instance = null;
    }
    window_?.Destroy();
  }

  // KodeKit draws a tooltip at the game's UI scale only: brought to the
  // window's scale here, and kept on screen at that size.
  private void ScaleTooltip() {
    RectTransform panel = Tooltips.Panel;
    if (panel == null || !panel.gameObject.activeSelf) {
      return;
    }
    RectTransform canvas = Tooltips.CanvasRect;
    float scale = window_.Scale * Overlay.Root.transform.lossyScale.x /
                  canvas.lossyScale.x;
    if (!(scale > 0)) {
      return;
    }
    Vector3 place = panel.localPosition;
    Vector2 size = panel.rect.size;
    if (panel.localScale.x == scale && place == tooltip_place_ &&
        size == tooltip_size_) {
      return;
    }
    panel.localScale = new Vector3(scale, scale, 1);
    var box = new FrameBox(place.x, place.y, place.x + size.x * scale,
                           place.y - size.y * scale);
    Popups.Put(panel, PopupPlacer.Clamp(box, Popups.Box(canvas.rect)));
    tooltip_place_ = panel.localPosition;
    tooltip_size_ = size;
  }
}

}  // namespace Talaria.UI
