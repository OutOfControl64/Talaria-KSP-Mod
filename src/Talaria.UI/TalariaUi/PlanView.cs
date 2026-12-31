using System.IO;
using KodeKit;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Talaria.UI {

// The plan section of the window: which plan is shown, the list to choose it
// from, and what of it Hermes computed from the vessel's state. Without a plan,
// how to get one.
internal sealed class PlanView {
  // The longest label of the rows "label | text".
  private const string label_template = "Not recomputed";

  private readonly KodeWindow kode_;
  private readonly TalariaController controller_;

  private UIText title_;
  private UIText newest_;
  private UIButton delete_old_;
  private GameObject plan_row_;
  private UIButton plan_button_;
  private TMP_Text plan_name_;
  private PlanList list_;
  private NotedRow vessel_state_;
  private NotedRow recomputed_;
  private NotedRow not_recomputed_;
  private GameObject warning_row_;
  private UIText warning_;
  private UIText hint_;

  // What the section shows: the controller makes a new one for a change.
  private PlanSection section_;

  private readonly SettledPress<ListedCorrections> delete_old_press_ =
      new SettledPress<ListedCorrections>();

  public PlanView(UiWindow window, TalariaController controller) {
    kode_ = window.Kode;
    controller_ = controller;
    // Before those that depend on `section_`.
    kode_.AddSync(Sync);
    LayoutPanel box = KodeWindow.Box(window.Main);
    box.name = "Plan";
    box.Padding(6, 6, 3, 4).Spacing(2);
    BuildHeader(box);
    BuildPlanRow(box);
    vessel_state_ = new NotedRow(box, "VesselState", "Vessel state",
                                 label_template);
    recomputed_ = new NotedRow(box, "Recomputed", "Recomputed", label_template);
    not_recomputed_ = new NotedRow(box, "NotRecomputed", "Not recomputed",
                                   label_template);
    warning_row_ = UiParts.WarningRow(box, "PlanWarning", out warning_)
                       .gameObject;
    hint_ = UiParts.Note(box, "NoPlanHint", "");
    UiParts.Verbatim(hint_);
    // With "/": in a tooltip, TextMesh Pro reads "\n" in a path as a new line.
    Tooltips.Add(hint_.gameObject,
                 Path.GetFullPath(TalariaController.PlanPath)
                     .Replace('\\', '/'));
  }

  // Per frame while the window is shown, which it is only with a model.
  private void Sync() {
    PlanSection section = controller_.Model.Plans;
    delete_old_press_.Update(section.Corrections, Time.unscaledTime);
    if (section != section_) {
      section_ = section;
      Show(section);
    }
    list_.Sync();
  }

  private void BuildHeader(Layout box) {
    Layout row = UiParts.Row(box, "RowPlanHeader");
    // As wide as the row leaves it: a longer mission is cut.
    title_ = KodeWindow.LiveLabel(row, "", true);
    title_.name = "Header";
    UiParts.Verbatim(title_);
    KodeWindow.Styled(title_.gameObject, theme => {
      title_.tmpText.color = theme.Header;
      title_.tmpText.fontStyle = FontStyles.Bold;
    });
    UiParts.AddCutTooltip(title_.gameObject, title_.tmpText);

    newest_ = UiParts.Cell(row, "Note", "", LinkPlanTexts.NotNewest);

    delete_old_ = UiParts.Button(row, "DeleteOld", LinkPlanTexts.DeleteOld(0),
                                 DeleteOld);
    delete_old_.gameObject.AddComponent<PressReport>().Pressed =
        () => delete_old_press_.Press(Time.unscaledTime);
    UiParts.EnableWhen(
        kode_, delete_old_, () => section_ != null &&
                                  section_.Header.OldCount > 0,
        () => "Deletes all corrections of this vessel but the newest.");
  }

  private void DeleteOld() {
    if (delete_old_press_.Release() is ListedCorrections clicked) {
      controller_.DeleteOldCorrections(clicked);
    }
  }

  private void BuildPlanRow(Layout box) {
    Layout row = UiParts.Row(box, "RowPlan");
    plan_row_ = row.gameObject;
    KodeWindow.Label(row, "Plan").name = "PlanLabel";
    plan_button_ = UiParts.Button(row, "PlanList", "", () => list_.Toggle(),
                                  flexible: true);
    // The look of KodeKit's ComboBox. A ComboBox is as wide as its text, and
    // would widen the window for a long name.
    plan_button_.Content.ChildAlignment(TextAnchor.MiddleLeft);
    plan_button_.Content.Padding(6, 18, 1, 1);
    UIText name = plan_button_.ChildText;
    plan_name_ = name.tmpText;
    KodeWindow.WrapToWidth(name);
    plan_name_.enableWordWrapping = false;
    plan_name_.overflowMode = TextOverflowModes.Ellipsis;
    UiParts.Verbatim(name);

    // Automated UI tests know a drop-down by this name.
    var caret_object = new GameObject("Caret", typeof(RectTransform),
                                      typeof(Image), typeof(LayoutElement)) {
        layer = plan_button_.gameObject.layer,
    };
    caret_object.GetComponent<LayoutElement>().ignoreLayout = true;
    var caret_rect = (RectTransform)caret_object.transform;
    caret_rect.SetParent(plan_button_.transform, false);
    caret_rect.anchorMin = caret_rect.anchorMax = caret_rect.pivot =
        new Vector2(1, 0.5f);
    caret_rect.anchoredPosition = new Vector2(-5, 0);
    var caret = caret_object.GetComponent<Image>();
    caret.sprite = Sprites.Caret;
    caret.raycastTarget = false;

    var image = plan_button_.GetComponent<Image>();
    var control = plan_button_.GetComponent<Button>();
    var size = plan_button_.GetComponent<LayoutElement>();
    KodeWindow.Styled(plan_button_.gameObject, theme => {
      theme.Field.ApplySelectable(control, image);
      theme.ApplyText(plan_name_, theme.Text);
      plan_name_.alignment = TextAlignmentOptions.Left;
      // One height for every name: "→" is from the fallback font, and makes
      // its line taller.
      size.preferredHeight = size.minHeight;
      caret_rect.sizeDelta =
          new Vector2(theme.FontSize * 0.7f, theme.FontSize * 0.7f);
      caret.color = theme.Text;
    });
    UiParts.AddCutTooltip(plan_button_.gameObject, plan_name_);

    list_ = new PlanList(plan_button_, () => controller_.Model?.Plans,
                         controller_.ChoosePlan, controller_.DeleteCorrection);
  }

  private void Show(PlanSection section) {
    LinkPlanHeader header = section.Header;
    bool has_plan = section.ShownKey != null;
    title_.Text(header.Title);
    newest_.gameObject.SetActive(has_plan);
    delete_old_.gameObject.SetActive(has_plan);
    plan_row_.SetActive(has_plan);
    vessel_state_.Show(has_plan ? header.VesselState : (NotedText?)null);
    recomputed_.Show(has_plan ? header.Recomputed : (NotedText?)null);
    not_recomputed_.Show(has_plan ? header.NotRecomputed : null);
    warning_row_.SetActive(has_plan && header.Warning != null);
    hint_.gameObject.SetActive(!has_plan);
    if (!has_plan) {
      hint_.Text(header.Hint);
      return;
    }
    newest_.Text(header.Newest);
    newest_.tmpText.color =
        header.IsNewest ? Theme.Current.Dim : Theme.Current.Caution;
    delete_old_.Text(header.DeleteOld);
    plan_button_.Text(header.Name);
    if (header.Warning != null) {
      warning_.Text(header.Warning);
    }
  }
}

}  // namespace Talaria.UI
