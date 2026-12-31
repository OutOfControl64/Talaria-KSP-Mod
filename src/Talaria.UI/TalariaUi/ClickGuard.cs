using System;
using System.Collections.Generic;
using KodeKit;
using UnityEngine;

namespace Talaria.UI {

// Principia's windows are IMGUI: they draw over uGUI, but a click on one also
// reaches the uGUI control below it. Principia holds an input lock while the
// pointer is over one of its windows, named "<type>:lock:<hash>"
// (window_renderer.cs); while there is one, the guarded objects take no
// raycasts.
internal static class ClickGuard {
  // Once per frame, after everything that can open a window: guards the
  // window and whatever KodeKit opened for it (a drop-down's list, a context
  // menu, a dialog), each with all of its canvas. They are KodeKit's own
  // objects, made at each opening; all have a WindowBehaviour, and those of
  // other mods are of another type.
  public static void Cover() {
    Transform canvas = Overlay.Root.transform;
    IReadOnlyList<WindowBehaviour> windows = WindowBehaviour.Shown;
    for (int i = 0; i < windows.Count; ++i) {
      Transform top = windows[i].transform;
      while (top.parent != null && top.parent != canvas) {
        top = top.parent;
      }
      if (top.GetComponent<ClickGuardFilter>() == null) {
        top.gameObject.AddComponent<ClickGuardFilter>();
      }
    }
  }

  // The pointer is over one of Principia's windows. Asked for every graphic
  // under the pointer, inside the event system's raycast: the lock is read at
  // the very moment that decides a click.
  public static bool Blocks() {
    foreach (KeyValuePair<string, ulong> entry in InputLockManager.lockStack) {
      if (entry.Key.StartsWith("principia.", StringComparison.Ordinal) &&
          entry.Key.IndexOf(":lock:", StringComparison.Ordinal) >= 0) {
        return true;
      }
    }
    return false;
  }
}

// uGUI asks it about every graphic below its object.
internal sealed class ClickGuardFilter : MonoBehaviour, ICanvasRaycastFilter {
  public bool IsRaycastLocationValid(Vector2 screen_point, Camera camera) =>
      !ClickGuard.Blocks();
}

}  // namespace Talaria.UI
