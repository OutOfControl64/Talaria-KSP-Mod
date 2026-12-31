using System;
using KodeKit;
using KodeUI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Talaria.UI {

// Tells of the press on a control of KodeKit, which itself tells only of the
// click.
internal sealed class PressReport : MonoBehaviour, IPointerDownHandler {
  public Action Pressed;

  public void OnPointerDown(PointerEventData e) {
    if (e.button == PointerEventData.InputButton.Left) {
      Pressed();
    }
  }
}

// Takes the clicks for a moment where a button was that left by itself: a press
// aimed at it does nothing, whatever came to its place. Invisible.
internal sealed class ClickShield {
  // As long as a double click, or a click already on its way, takes [s].
  private const float duration = 0.5f;

  private readonly RectTransform area_;
  private readonly Vector3[] corners_ = new Vector3[4];
  private float end_;

  // Over `window`'s contents; it does not scroll with them.
  public ClickShield(UiWindow window) {
    var shield = new GameObject("ClickShield", typeof(RectTransform),
                                typeof(Touchable)) {
        layer = window.Content.gameObject.layer,
    };
    area_ = (RectTransform)shield.transform;
    area_.SetParent(window.Content.transform.parent, false);
    area_.anchorMin = area_.anchorMax = new Vector2(0, 1);
    area_.pivot = Vector2.zero;
    shield.SetActive(false);
    window.Kode.AddSync(Sync);
  }

  // Call before `button` is hidden, while it is still where the user saw it.
  public void Cover(RectTransform button) {
    if (!button.gameObject.activeInHierarchy) {
      return;
    }
    button.GetWorldCorners(corners_);
    Vector3 bottom_left = area_.parent.InverseTransformPoint(corners_[0]);
    Vector3 top_right = area_.parent.InverseTransformPoint(corners_[2]);
    area_.localPosition = bottom_left;
    area_.sizeDelta = top_right - bottom_left;
    area_.gameObject.SetActive(true);
    end_ = Time.unscaledTime + duration;
  }

  private void Sync() {
    if (area_.gameObject.activeSelf && Time.unscaledTime >= end_) {
      area_.gameObject.SetActive(false);
    }
  }
}

// On the viewport of a list inside the window, before the list's own
// ScrollRect: the wheel scrolls the list as far as it goes, then the window, and
// a drag moves the window as everywhere on its body.
internal sealed class NestedScroll : MonoBehaviour, IScrollHandler,
                                     IBeginDragHandler, IDragHandler,
                                     IEndDragHandler {
  public ScrollRect List;

  private WindowScrollRect body_;

  // Not known while the window is built.
  private WindowScrollRect Body {
    get {
      if (body_ == null) {
        body_ = GetComponentInParent<WindowScrollRect>();
      }
      return body_;
    }
  }

  public void OnScroll(PointerEventData e) {
    RectTransform content = List.content;
    bool moves = ManoeuvreTableModel.WheelMoves(
        e.scrollDelta.y, content.anchoredPosition.y, content.rect.height,
        ((RectTransform)transform).rect.height);
    (moves ? List : Body).OnScroll(e);
  }

  public void OnBeginDrag(PointerEventData e) {
    Body.OnBeginDrag(e);
  }

  public void OnDrag(PointerEventData e) {
    Body.OnDrag(e);
  }

  public void OnEndDrag(PointerEventData e) {
    Body.OnEndDrag(e);
  }
}

}  // namespace Talaria.UI
