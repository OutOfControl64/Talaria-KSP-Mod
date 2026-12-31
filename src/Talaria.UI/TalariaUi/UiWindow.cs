using System.Collections.Generic;
using System.Reflection;
using KodeKit;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Talaria.UI {

// A window on KodeKit whose content scrolls when it is taller than the room for
// it. Automatic size: as large as the content, at most as high as the screen;
// the corner grip gives a size of its own, a double click on it goes back. The
// position and the size are the controller's settings.
// A panel at the right side opens beside the sections and widens the window; the
// size saved is the one without it.
// Parts by name: "Body", "Viewport", "Content", "Bar", "ResizeGrip"; in the
// content "Columns" with "Main" and "Side".
internal sealed class UiWindow {
  private const float scrollbar_width = 10;
  private const float scrollbar_gap = 2;
  // Window units kept on screen, free below a window as high as the screen, and
  // the least height of the body in rows.
  private const float min_visible = 40;
  private const float bottom_margin = 4;
  private const float min_body_rows = 3;
  private const int column_gap = 6;

  private static readonly List<TMP_Text> texts_ = new List<TMP_Text>();
  private static readonly List<MaskableGraphic> graphics_ =
      new List<MaskableGraphic>();
  private static readonly FieldInfo is_awake_ = typeof(TMP_Text).GetField(
      "m_isAwake", BindingFlags.NonPublic | BindingFlags.Instance);

  private readonly TalariaController controller_;
  private readonly float min_width_;
  private readonly RectTransform body_;
  private readonly LayoutElement body_size_;
  private readonly VerticalLayoutGroup root_layout_;
  private readonly RectMask2D mask_;
  private Transform canvas_;
  private bool just_shown_;
  private float side_width_;
  // Null until the first sync: during the build the panel stays active, as
  // KSP's TextMesh Pro needs.
  private bool? side_shown_;
  private bool side_changed_;
  // The window moves left of the user's place as far as the panel needs, until
  // the user moves or resizes it.
  private bool side_moves_window_;
  // The window was given another scale while it was shown.
  private bool scale_changed_;
  private MaskableGraphic probe_;
  private int probe_frame_ = -1000;
  private int uncull_frame_ = -1000;

  public KodeWindow Kode { get; }
  public PopupShield Shield { get; }
  // Where the contents go: a vertical layout as wide as the body.
  public Layout Content { get; }
  // The columns in it, made by AddColumns: the sections, and the side panel.
  public Layout Columns { get; private set; }
  public Layout Main { get; private set; }
  public Layout Side { get; private set; }

  public bool Shown =>
      Kode.Root != null && Kode.Root.gameObject.activeSelf;

  public float Scale => Kode.Behaviour.Scale;

  // In window units; 0 for the automatic size.
  private Vector2 OwnSize => new Vector2(controller_.Settings.UiWidth,
                                         controller_.Settings.UiHeight);
  private float ChromeWidth => root_layout_.padding.horizontal;
  // What the side panel adds to the window's width now.
  private float SideExtra =>
      side_shown_ == true ? side_width_ + column_gap : 0;
  // The title row, the paddings and the spacing.
  private float ChromeHeight => body_.rect.height > 0
      ? Kode.Root.rectTransform.rect.height - body_.rect.height
      : root_layout_.padding.vertical + root_layout_.spacing + LineHeight;
  private float LineHeight =>
      Mathf.Max(Kode.Behaviour.Theme.LineHeight, 16);

  public UiWindow(string name, string title, float min_width,
                  TalariaController controller) {
    controller_ = controller;
    min_width_ = min_width;
    Kode = new KodeWindow((RectTransform)Overlay.Root.transform, title,
                          min_width, Vector2.zero) {ModuleName = name};
    Kode.Root.name = name + "Window";
    Kode.Behaviour.Moved = _ => StorePosition();
    Kode.CloseButton.name = "Close";
    root_layout_ = Kode.Root.GetComponent<VerticalLayoutGroup>();
    int layer = Kode.Root.gameObject.layer;

    var body = new GameObject("Body", typeof(RectTransform),
                              typeof(LayoutElement)) {layer = layer};
    body_ = (RectTransform)body.transform;
    body_.SetParent(Kode.Root.transform, false);
    body_.pivot = new Vector2(0, 1);
    body_size_ = body.GetComponent<LayoutElement>();
    body_size_.flexibleWidth = 1;
    var scroll = body.AddComponent<WindowScrollRect>();
    scroll.Drag = Kode.BodyDrag;

    var viewport = new GameObject("Viewport", typeof(RectTransform),
                                  typeof(RectMask2D)) {layer = layer};
    var viewport_rect = (RectTransform)viewport.transform;
    viewport_rect.SetParent(body_, false);
    viewport_rect.anchorMin = Vector2.zero;
    viewport_rect.anchorMax = Vector2.one;
    viewport_rect.pivot = new Vector2(0, 1);
    viewport_rect.offsetMin = viewport_rect.offsetMax = Vector2.zero;
    mask_ = viewport.GetComponent<RectMask2D>();
    // The wheel scrolls over the empty parts of the body too.
    viewport.AddComponent<RaycastArea>().color = Color.clear;

    Content = UIKit.CreateUI<Layout>(viewport_rect, "Content");
    Content.Vertical().ControlChildSize(true, true)
        .ChildForceExpand(true, false).Spacing(4);
    Content.PreferredSizeFitter(true, false);
    Content.Finish();
    RectTransform content_rect = Content.rectTransform;
    content_rect.anchorMin = new Vector2(0, 1);
    content_rect.anchorMax = new Vector2(1, 1);
    content_rect.pivot = new Vector2(0, 1);
    content_rect.sizeDelta = Vector2.zero;
    content_rect.anchoredPosition = Vector2.zero;

    scroll.content = content_rect;
    scroll.viewport = viewport_rect;
    scroll.horizontal = false;
    scroll.vertical = true;
    scroll.movementType = ScrollRect.MovementType.Clamped;
    scroll.inertia = false;

    UIScrollbar bar = UIKit.CreateUI<UIScrollbar>(body_, "Bar");
    bar.Direction(Scrollbar.Direction.BottomToTop);
    RectTransform bar_rect = bar.rectTransform;
    bar_rect.anchorMin = new Vector2(1, 0);
    bar_rect.anchorMax = new Vector2(1, 1);
    bar_rect.pivot = new Vector2(1, 1);
    bar_rect.sizeDelta = new Vector2(scrollbar_width, 0);
    bar_rect.anchoredPosition = Vector2.zero;
    KodeWindow.NoSelect(bar.GetComponent<Scrollbar>());
    scroll.verticalScrollbar = bar.scrollbar;
    scroll.verticalScrollbarVisibility =
        ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;
    scroll.verticalScrollbarSpacing = scrollbar_gap;
    Image bar_image = bar.GetComponent<Image>();
    Image handle_image = bar.scrollbar.handleRect.GetComponent<Image>();
    KodeWindow.Styled(bar.gameObject, theme => {
      bar_image.color = new Color(0, 0, 0, 0.35f);
      handle_image.color =
          new Color(theme.Text.r, theme.Text.g, theme.Text.b, 0.6f);
      scroll.scrollSensitivity = 2 * Mathf.Max(theme.LineHeight, 16);
    });

    CornerGrip grip = CornerGrip.Add(Kode);
    grip.Resizing = Resize;
    grip.Resized = controller_.SaveWindowSize;
    grip.DoubleClicked = controller_.ResetUiWindowSize;
    Tooltips.Add(grip.gameObject,
                 "Drag the window's bottom right corner to resize it.");
    Shield = new PopupShield();
  }

  // The contents are built inactive and off KSP's UI hierarchy: no component
  // wakes and no layout runs for each of them.
  public void BeginBuild() {
    Content.gameObject.SetActive(false);
    canvas_ = Kode.Root.transform.parent;
    Kode.Root.transform.SetParent(null, false);
  }

  public void EndBuild() {
    PrepareTexts();
    TipTargets();
    Kode.Root.gameObject.SetActive(false);
    Content.gameObject.SetActive(true);
    Kode.Root.transform.SetParent(canvas_, false);
  }

  // Below what the content has so far. The side panel is `extra` wide with the
  // gap before it, and as high as the sections.
  public void AddColumns(float extra) {
    side_width_ = extra - column_gap;
    Columns = KodeWindow.Row(Content);
    Columns.name = "Columns";
    Columns.ChildAlignment(TextAnchor.UpperLeft).ChildForceExpand(false, true)
        .Spacing(column_gap);
    Main = KodeWindow.Panel(Columns);
    Main.name = "Main";
    Main.Spacing(4);
    Side = KodeWindow.Panel(Columns);
    Side.name = "Side";
    Side.ChildForceExpand(true, true);
    var size = Side.GetComponent<LayoutElement>();
    size.flexibleWidth = 0;
    size.minWidth = size.preferredWidth = side_width_;
  }

  // From a binding: whether the side panel is open.
  public void ShowSide(bool shown) {
    if (shown != side_shown_) {
      side_shown_ = side_moves_window_ = shown;
      side_changed_ = true;
      Side.gameObject.SetActive(shown);
    }
  }

  // From a binding, after it showed or hid a large part: the window takes its
  // new size in this frame.
  public void LayOutNow() {
    side_changed_ = true;
  }

  // On top of the game's UI scale, which the canvas already has.
  public void SetScale(float scale) {
    if (Scale != scale) {
      Kode.Behaviour.MinVisible = min_visible * scale;
      Kode.Behaviour.Scale = scale;
      if (Shown) {
        // Laid out at the next sync: a bar may come or go with the scale.
        scale_changed_ = side_changed_ = true;
      }
    }
  }

  // Of the background only. Not through the theme: a drop-down's list, which
  // takes its background from there, stays opaque.
  public void SetOpacity(float opacity) {
    Image background = Kode.Root.BackGround;
    Color color = background.color;
    if (color.a != opacity) {
      color.a = opacity;
      background.color = color;
    }
  }

  public void SetShown(bool shown) {
    if (Shown == shown) {
      return;
    }
    Kode.Root.gameObject.SetActive(shown);
    if (shown) {
      just_shown_ = true;
      // A drag that hiding the window cut short was never told of its end.
      Kode.Behaviour.EndMove();
      Place();
      Kode.Behaviour.BringToFront();
    }
  }

  // Per frame while shown: the bindings, then the body's size.
  public void Sync() {
    KeepViewportDrawn();
    Kode.Sync();
    if (!just_shown_ && !side_changed_) {
      Fit();
      KeepSideOnScreen();
      return;
    }
    // Laid out at once, so that the first frame has its size, and placed again:
    // the first placement was clamped as a window without a size, and without
    // the side panel the window goes back to the user's place.
    just_shown_ = side_changed_ = false;
    for (int i = 0; i < 2; ++i) {
      LayoutRebuilder.ForceRebuildLayoutImmediate(Kode.Root.rectTransform);
      LayoutRebuilder.ForceRebuildLayoutImmediate(Content.rectTransform);
      Fit();
    }
    LayoutRebuilder.ForceRebuildLayoutImmediate(Kode.Root.rectTransform);
    if (!Kode.Behaviour.Frame.Dragging) {
      Place();
    }
    KeepSideOnScreen();
    if (scale_changed_) {
      scale_changed_ = false;
      BringOnScreen();
    }
  }

  public void Destroy() {
    Shield.Destroy();
    // On a scene change the canvas may be gone already.
    if (Kode.Root != null) {
      Object.Destroy(Kode.Root.gameObject);
    }
  }

  // Where the user left it; KodeKit keeps it on the screen if the resolution
  // changed.
  private void Place() {
    Kode.Behaviour.ScreenTopLeft = new Vector2(controller_.Settings.WindowX,
                                               controller_.Settings.WindowY);
  }

  // Not in the settings: the user's place stays the one of the window without
  // the panel. Every frame, since the window can still grow, e.g. by its bar.
  private void KeepSideOnScreen() {
    if (!side_moves_window_ || Kode.Behaviour.Frame.Dragging) {
      return;
    }
    RectTransform window = Kode.Root.rectTransform;
    Rect screen = ((RectTransform)window.parent).rect;
    Vector3 place = window.localPosition;
    float left = SideColumn.Left(place.x, window.rect.width * Scale,
                                 screen.xMin, screen.xMax);
    if (place.x - left > 0.01f) {
      place.x = left;
      window.localPosition = place;
    }
  }

  // A larger window reaches further right and down: its title's buttons and
  // the field of the scale itself could leave the screen.
  private void BringOnScreen() {
    RectTransform window = Kode.Root.rectTransform;
    Rect screen = ((RectTransform)window.parent).rect;
    Vector3 place = window.localPosition;
    place.x = SideColumn.Left(place.x, window.rect.width * Scale, screen.xMin,
                              screen.xMax);
    place.y = -SideColumn.Left(-place.y, window.rect.height * Scale,
                               -screen.yMax, -screen.yMin);
    window.localPosition = place;
    StorePosition();
  }

  // Where the window is now is the user's place.
  private void StorePosition() {
    side_moves_window_ = false;
    Vector2 position = Kode.Behaviour.ScreenTopLeft;
    controller_.SaveWindowPosition(position.x, position.y);
  }

  private void Resize(Vector2 size) {
    if (side_moves_window_) {
      StorePosition();
    }
    controller_.ResizeUiWindow(
        SideColumn.OwnWidth(size.x, min_width_, SideExtra),
        Mathf.Max(size.y, ChromeHeight + min_body_rows * LineHeight));
    Fit();
  }

  private void Fit() {
    RectTransform content = Content.rectTransform;
    float wanted = LayoutUtility.GetPreferredHeight(content);
    float height;
    float automatic_width = 0;
    Vector2 own = OwnSize;
    if (own.x > 0 && own.y > 0) {
      height = Mathf.Min(own.y - ChromeHeight, ScreenRoom());
    } else {
      own.x = 0;
      height = Mathf.Min(wanted, ScreenRoom());
      automatic_width =
          LayoutUtility.GetPreferredWidth(content) - SideExtra + ChromeWidth +
          (wanted > height + 0.5f ? scrollbar_width + scrollbar_gap : 0);
    }
    height = Mathf.Max(height, min_body_rows * LineHeight);
    float width = SideColumn.WindowWidth(own.x, automatic_width, min_width_,
                                         SideExtra) - ChromeWidth;
    if (Mathf.Abs(body_size_.preferredWidth - width) > 0.5f) {
      body_size_.minWidth = body_size_.preferredWidth = width;
    }
    if (Mathf.Abs(body_size_.preferredHeight - height) > 0.5f) {
      body_size_.minHeight = body_size_.preferredHeight = height;
    }
  }

  // The body's height in a window as high as the screen.
  private float ScreenRoom() {
    var canvas = (RectTransform)Kode.Root.transform.parent;
    return canvas.rect.height / Kode.Behaviour.Scale - bottom_margin -
           ChromeHeight;
  }

  // KSP's TextMesh Pro, waking with a text already set, reads its alignment as
  // an old enum value (Right becomes TopLeft) and takes none of its settings'
  // defaults. So the alignment is marked as converted, and the defaults no
  // builder sets are written here.
  private void PrepareTexts() {
    Kode.Root.GetComponentsInChildren(true, texts_);
    foreach (TMP_Text text in texts_) {
      if (is_awake_ != null && !(bool)is_awake_.GetValue(text)) {
        text.enableKerning = TMP_Settings.enableKerning;
        text.tintAllSprites = TMP_Settings.enableTintAllSprites;
      }
      // A Windows path in a message ("...\link\nbody.json") is no escape.
      text.parseCtrlCharacters = false;
      EditFields.SetAlignment(text, text.alignment);
    }
    texts_.Clear();
  }

  // uGUI tells the pointer's enter only to the object a ray hit and its
  // parents: a tooltip's object without a graphic gets an invisible one.
  private void TipTargets() {
    foreach (var tip in
             Kode.Root.GetComponentsInChildren<TooltipTrigger>(true)) {
      if (tip.GetComponent<Graphic>() == null) {
        tip.gameObject.AddComponent<Touchable>();
      }
    }
  }

  // At a flight scene's start the viewport's children can come out culled, and
  // the mask culls them again only when its rect or a child changes. So a probe
  // graphic that is culled in view gets the mask switched off and on.
  private void KeepViewportDrawn() {
    int frame = Time.frameCount;
    if (probe_ == null || !probe_.isActiveAndEnabled) {
      probe_ = null;
      if (frame - probe_frame_ < 30) {
        return;
      }
      probe_frame_ = frame;
      Content.GetComponentsInChildren(false, graphics_);
      foreach (MaskableGraphic graphic in graphics_) {
        if (graphic.maskable &&
            !(graphic is TMP_Text text && text.ignoreRectMaskCulling) &&
            MaskUtilities.GetRectMaskForClippable(graphic) == mask_) {
          probe_ = graphic;
          break;
        }
      }
      graphics_.Clear();
      return;
    }
    // The first graphic of the content is in view unless it is scrolled away.
    if (probe_.canvasRenderer.cull && mask_.enabled &&
        frame - uncull_frame_ >= 3 &&
        Content.rectTransform.anchoredPosition.y < 1) {
      uncull_frame_ = frame;
      mask_.enabled = false;
      mask_.enabled = true;
    }
  }
}

// The body's scroll area: the wheel and the bar scroll it, a drag moves the
// window, as on the body of every KodeKit window.
internal sealed class WindowScrollRect : ScrollRect {
  public DragHandle Drag;

  public override void OnBeginDrag(PointerEventData e) {
    Drag.OnBeginDrag(e);
  }

  public override void OnDrag(PointerEventData e) {
    Drag.OnDrag(e);
  }

  public override void OnEndDrag(PointerEventData e) {
    Drag.OnEndDrag(e);
  }
}

}  // namespace Talaria.UI
