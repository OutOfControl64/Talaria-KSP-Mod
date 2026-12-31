using System;
using KodeKit;
using KodeKit.Headless;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Talaria.UI {

// The grip in a window's bottom right corner: a drag gives the window a size, a
// double click asks for the automatic one. The arithmetic of the drag is
// KodeKit's `ResizeModel`; this is its view.
internal sealed class CornerGrip : MonoBehaviour, IPointerDownHandler,
    IPointerUpHandler, IDragHandler, IPointerClickHandler,
    IPointerEnterHandler, IPointerExitHandler {
  private const float side = 14;
  private const int texture_side = 28;

  // The size asked for, in window units, while the grip is dragged.
  public Action<Vector2> Resizing;
  // The drag ended, after at least one `Resizing`.
  public Action Resized;
  public Action DoubleClicked;

  private static Sprite sprite_;

  private readonly ResizeModel model_ = new ResizeModel();
  private RectTransform window_;
  private Image image_;
  private bool hovered_;
  private bool moved_;

  public static CornerGrip Add(KodeWindow window) {
    var grip_object = new GameObject("ResizeGrip", typeof(RectTransform),
                                     typeof(Image), typeof(LayoutElement));
    grip_object.layer = window.Root.gameObject.layer;
    // Over the window's corner, outside its layout.
    grip_object.GetComponent<LayoutElement>().ignoreLayout = true;
    var rect = (RectTransform)grip_object.transform;
    rect.SetParent(window.Root.transform, false);
    rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 0);
    rect.sizeDelta = new Vector2(side, side);
    rect.anchoredPosition = Vector2.zero;

    var grip = grip_object.AddComponent<CornerGrip>();
    grip.window_ = window.Root.rectTransform;
    grip.image_ = grip_object.GetComponent<Image>();
    grip.image_.sprite = GripSprite();
    KodeWindow.Styled(grip_object, _ => grip.Paint());
    return grip;
  }

  public void OnPointerDown(PointerEventData e) {
    if (e.button != PointerEventData.InputButton.Left ||
        !Locate(e.position, e.pressEventCamera, out Vector2 point)) {
      return;
    }
    moved_ = false;
    model_.Begin(point.x, point.y, window_.rect.width, window_.rect.height);
    Paint();
  }

  public void OnDrag(PointerEventData e) {
    if (e.button != PointerEventData.InputButton.Left ||
        !Locate(e.position, e.pressEventCamera, out Vector2 point) ||
        !model_.DragTo(point.x, point.y)) {
      return;
    }
    moved_ = true;
    Resizing?.Invoke(new Vector2(model_.Width, model_.Height));
  }

  public void OnPointerUp(PointerEventData e) {
    if (e.button == PointerEventData.InputButton.Left) {
      Finish();
    }
  }

  public void OnPointerClick(PointerEventData e) {
    // The release of a drag is a click too: the grip is both the pressed and
    // the dragged object.
    if (e.button == PointerEventData.InputButton.Left && !e.dragging &&
        e.clickCount == 2) {
      DoubleClicked?.Invoke();
    }
  }

  public void OnPointerEnter(PointerEventData e) {
    hovered_ = true;
    Paint();
  }

  public void OnPointerExit(PointerEventData e) {
    hovered_ = false;
    Paint();
  }

  private void OnDisable() {
    // Hidden during a drag (F2): no pointer event comes any more.
    hovered_ = false;
    Finish();
  }

  private void Finish() {
    if (model_.End() && moved_) {
      moved_ = false;
      Resized?.Invoke();
    }
    Paint();
  }

  // A screen point from the window's top-left corner, y down, in its units.
  private bool Locate(Vector2 screen, Camera camera, out Vector2 point) {
    point = Vector2.zero;
    if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
            window_, screen, camera, out Vector2 local)) {
      return false;
    }
    Rect rect = window_.rect;
    ResizeModel.FromLocal(local.x, local.y, window_.pivot.x, window_.pivot.y,
                          rect.width, rect.height, out point.x, out point.y);
    return true;
  }

  private void Paint() {
    if (image_ == null || Theme.Current == null) {
      return;
    }
    Color color = Theme.Current.Text;
    color.a = model_.Dragging ? 1 : hovered_ ? 0.8f : 0.45f;
    image_.color = color;
  }

  // The mark: a small filled triangle in the corner. Its transparent rest takes
  // the pointer too.
  private static Sprite GripSprite() {
    if (sprite_ != null) {
      return sprite_;
    }
    var texture = new Texture2D(texture_side, texture_side,
                                TextureFormat.RGBA32, false) {
        name = "TalariaResizeGrip",
        wrapMode = TextureWrapMode.Clamp,
        hideFlags = HideFlags.HideAndDontSave,
    };
    var pixels = new Color32[texture_side * texture_side];
    const int margin = 5;
    const int leg = 15;
    for (int y = 0; y < texture_side; ++y) {
      for (int x = 0; x < texture_side; ++x) {
        int from_right = texture_side - 1 - margin - x;
        int from_bottom = y - margin;
        bool inside = from_right >= 0 && from_bottom >= 0 &&
                      from_right + from_bottom < leg;
        pixels[y * texture_side + x] =
            new Color32(255, 255, 255, inside ? (byte)255 : (byte)0);
      }
    }
    texture.SetPixels32(pixels);
    texture.Apply(false, true);
    sprite_ = Sprite.Create(texture,
                            new Rect(0, 0, texture_side, texture_side),
                            new Vector2(0.5f, 0.5f));
    sprite_.hideFlags = HideFlags.HideAndDontSave;
    return sprite_;
  }
}

}  // namespace Talaria.UI
