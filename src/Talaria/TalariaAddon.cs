using System;
using KSP.UI.Screens;
using UnityEngine;

namespace Talaria {

// The mod in the flight scene: owns the controller (TalariaController) and
// drives it from Update, holds the toolbar button and whether the window is
// open, and creates the window (ITalariaView, of Talaria.UI.dll), which only
// draws and reports what is clicked. KSP creates the addon anew in every flight
// scene, and with it the controller and the window: what must outlive a change
// of scene is kept in the `Session` of each.
[KSPAddon(KSPAddon.Startup.Flight, once: false)]
public sealed class TalariaAddon : MonoBehaviour {
  private void Start() {
    controller_.LoadSettings();
    window_ = MakeWindow();
    RestoreSession();
    controller_.RestoreSession();
    controller_.Start();
    GameEvents.onHideUI.Add(HideUI);
    GameEvents.onShowUI.Add(ShowUI);
    GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
    GameEvents.onGUIApplicationLauncherDestroyed.Add(RemoveButton);
    if (ApplicationLauncher.Ready) {
      AddButton();
    }
  }

  // Makes the window of a flight scene, a component of the addon's object.
  // Set by Talaria.UI.dll while the game loads, so before any flight scene;
  // null without that DLL.
  internal static Func<TalariaAddon, TalariaController, ITalariaView>
      CreateWindow { get; set; }

  // Null if there is none: the mod then only answers Hermes' queries.
  private ITalariaView MakeWindow() {
    if (CreateWindow == null) {
      Log.Error("No window: Talaria.UI.dll is missing or KSP did not load " +
                "it (see above in KSP.log).");
      return null;
    }
    try {
      return CreateWindow(this, controller_);
    } catch (Exception e) {
      Log.Error("No window: building it failed: " + e);
      return null;
    }
  }

  // The window stops by itself, before or after this (its OnDestroy). What
  // was clicked and not carried out yet is dropped with the controller.
  private void OnDestroy() {
    SaveSession();
    controller_.SaveSession();
    GameEvents.onHideUI.Remove(HideUI);
    GameEvents.onShowUI.Remove(ShowUI);
    GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
    GameEvents.onGUIApplicationLauncherDestroyed.Remove(RemoveButton);
    RemoveButton();
  }

  // The flight plan start is read automatically only while the window shows
  // the details panel (whether F2 hides the UI or not).
  private void Update() {
    controller_.Update(
        window_shown: window_ != null && WindowShown,
        list_open: window_?.ListOpen ?? false,
        details_open: open_ && (window_?.DetailsOpen ?? false));
  }

  // The window is open and not hidden with the game's UI.
  internal bool WindowShown => open_ && !ui_hidden_;

  // Closes the window as the toolbar button does, keeping the button's state
  // in step.
  internal void CloseWindow() {
    open_ = false;
    button_?.SetFalse(makeCall: false);
  }

  // Whether the window is open, for the save it belongs to: outlives a change
  // of scene (quickload, revert, a visit to the tracking station).
  private sealed class Session {
    public string SaveFolder;
    public bool Open;
  }

  private static Session session_;

  private void SaveSession() {
    session_ = new Session {
        SaveFolder = HighLogic.SaveFolder,
        Open = open_,
    };
  }

  private void RestoreSession() {
    Session session = session_;
    if (session != null && session.SaveFolder == HighLogic.SaveFolder) {
      open_ = session.Open;
    }
  }

  private void AddButton() {
    if (button_ != null) {
      return;
    }
    button_ = ApplicationLauncher.Instance.AddModApplication(
        onTrue: () => SetOpen(true),
        onFalse: () => SetOpen(false),
        onHover: null,
        onHoverOut: null,
        onEnable: null,
        onDisable: null,
        visibleInScenes: ApplicationLauncher.AppScenes.FLIGHT |
                         ApplicationLauncher.AppScenes.MAPVIEW,
        texture: ButtonTexture());
    if (open_) {
      // Open in the previous flight scene (RestoreSession).
      button_.SetTrue(makeCall: false);
    }
  }

  // By the toolbar button. Without a window the first click says why nothing
  // appears.
  private void SetOpen(bool open) {
    open_ = open;
    if (window_ == null && !told_no_window_) {
      told_no_window_ = true;
      ScreenMessages.PostScreenMessage(
          "Talaria.UI.dll is missing or could not be loaded: install " +
          "Talaria again.", 10, ScreenMessageStyle.UPPER_CENTER);
    }
  }

  private void RemoveButton() {
    if (button_ != null && ApplicationLauncher.Instance != null) {
      ApplicationLauncher.Instance.RemoveModApplication(button_);
    }
    button_ = null;
  }

  // F2 hides the game's UI, and the window with it.
  private void HideUI() => ui_hidden_ = true;
  private void ShowUI() => ui_hidden_ = false;

  // Built once: KSP recreates the addon, and with it the toolbar button, in
  // every flight scene. The `== null` is Unity's: true once destroyed.
  private static Texture2D ButtonTexture() {
    if (button_texture_ == null) {
      button_texture_ = MakeTexture(ButtonIcon.Size, ButtonIcon.Rgba());
    }
    return button_texture_;
  }

  // A size × size texture of RGBA bytes, rows from the bottom.
  private static Texture2D MakeTexture(int size, byte[] rgba) {
    var pixels = new Color32[size * size];
    for (int i = 0; i < pixels.Length; ++i) {
      pixels[i] = new Color32(rgba[4 * i], rgba[4 * i + 1], rgba[4 * i + 2],
                              rgba[4 * i + 3]);
    }
    var texture = new Texture2D(size, size, TextureFormat.ARGB32, false);
    texture.SetPixels32(pixels);
    texture.Apply();
    return texture;
  }

  private static Texture2D button_texture_;

  // The mod's state and actions; each flight scene has its own.
  private readonly TalariaController controller_ = new TalariaController();
  private ITalariaView window_;
  private ApplicationLauncherButton button_;
  private bool open_;
  // The game's UI is hidden (F2).
  private bool ui_hidden_;
  private bool told_no_window_;
}

}  // namespace Talaria
