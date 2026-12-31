using KodeKit;
using KodeKit.Headless;
using KodeUI;
using UnityEngine;

namespace Talaria.UI {

// Takes the clicks where ClickShieldModel says, over the window and what is
// beside it, under a list that is open. Invisible.
internal sealed class PopupShield {
  private readonly ClickShieldModel model_;
  // Fills the canvas as the lists' own object does: their boxes hold in it.
  private readonly RectTransform canvas_;
  private readonly RectTransform area_;
  // The button of the last WindowMayMove.
  private RectTransform button_;

  public PopupShield() {
    model_ = new ClickShieldModel(Pointer);
    Canvas root = Overlay.Root;
    var canvas = new GameObject("TalariaPopupShield", typeof(RectTransform)) {
        layer = root.gameObject.layer,
    };
    canvas_ = (RectTransform)canvas.transform;
    canvas_.SetParent(root.transform, false);
    canvas_.anchorMin = Vector2.zero;
    canvas_.anchorMax = Vector2.one;
    canvas_.offsetMin = canvas_.offsetMax = Vector2.zero;
    // Always active, only the area is not: Unity ignores the sorting set on an
    // inactive canvas.
    Overlay.Setup(canvas.AddComponent<Canvas>(), root, Overlay.PopupOrder - 1);
    canvas.AddComponent<UnityEngine.UI.GraphicRaycaster>();

    var area = new GameObject("Area", typeof(RectTransform),
                              typeof(Touchable)) {layer = canvas.layer};
    area_ = (RectTransform)area.transform;
    area_.SetParent(canvas_, false);
    area_.pivot = new Vector2(0, 1);
    area.SetActive(false);
  }

  // From the click on `button`, before what it does.
  public void WindowMayMove(RectTransform button) {
    button_ = button;
    model_.Click(Popups.BoxIn(button, canvas_), Time.unscaledTime);
  }

  // Once per frame, after every Update.
  public void Sync() {
    FrameBox button =
        button_ == null ? default : Popups.BoxIn(button_, canvas_);
    model_.Update(Popups.Layers, button, Time.unscaledTime);
    if (model_.IsUp) {
      FrameBox box = model_.Area;
      Popups.Put(area_, box);
      area_.sizeDelta = new Vector2(box.Right - box.Left, box.Top - box.Bottom);
    }
    if (area_.gameObject.activeSelf != model_.IsUp) {
      area_.gameObject.SetActive(model_.IsUp);
    }
  }

  public void Destroy() {
    // On a scene change the canvas may be gone already.
    if (canvas_ != null) {
      Object.Destroy(canvas_.gameObject);
    }
  }

  private (float x, float y) Pointer() {
    Canvas root = Overlay.Root;
    Camera camera = root.renderMode == RenderMode.ScreenSpaceOverlay
        ? null
        : root.worldCamera;
    RectTransformUtility.ScreenPointToLocalPointInRectangle(
        canvas_, Input.mousePosition, camera, out Vector2 place);
    return (place.x, place.y);
  }
}

}  // namespace Talaria.UI
