using System.Collections.Generic;
using System.Text;
using KodeKit;
using KodeUI;
using TMPro;
using UnityEngine;

namespace Talaria.UI {

// The window's look: KodeKit's Flat and Compact theme with a few colours of its
// own, and the font.
internal static class UiTheme {
  // Section headers.
  public static readonly Color Orange = new Color(1, 0.7f, 0.25f);

  private const float font_size = 13;
  // `Theme.Compact` takes 2 off: rows of 20 units, without the gap between
  // rows.
  private const float row_height = 22;

  private const string preferred_font = "LiberationSans SDF";
  // The characters of the window outside ASCII.
  private const string special_characters = "Δ→·−»‹µ…—–";

  private static readonly Color blue_ = new Color(0.16f, 0.4f, 0.74f);
  private static readonly Color blue_edge_ = new Color(0.3f, 0.52f, 0.85f);
  private static readonly Color field_fill_ = new Color(0.059f, 0.075f, 0.09f);
  private static readonly Color field_edge_ = new Color(0.36f, 0.42f, 0.48f);
  private static readonly Color field_text_ = new Color(0.62f, 0.84f, 1);

  // Kept between scenes: a copy per flight would leak.
  private static TMP_FontAsset flat_font_;

  public static Theme Make() {
    Theme theme = Theme.KspStock();
    theme.Font = FlatFont();
    theme.FontSize = font_size;
    theme.RowHeight = row_height;
    theme.LineHeight = row_height;
    theme = Theme.Compact(Theme.Flat(theme));
    theme.Primary = new ElementStyle {
        Normal = Sprites.RoundedBox(4, 1, blue_, blue_edge_),
        TextColor = Color.white,
    };
    theme.Field = new ElementStyle {
        Normal = Sprites.RoundedBox(3, 1, field_fill_, field_edge_),
        TextColor = field_text_,
    };
    theme.Header = Orange;
    theme.HeaderUpper = false;
    theme.HeaderScale = 1;
    return theme;
  }

  // Liberation Sans as TextMesh Pro has it in KSP. It lacks some of the
  // window's characters, so KSP's own font (Noto Sans) is its fallback; on a
  // copy, because the asset is shared by the whole game.
  private static TMP_FontAsset FlatFont() {
    if (flat_font_ != null) {
      return flat_font_;
    }
    TMP_FontAsset stock = UISkinManager.TMPFont;
    TMP_FontAsset source = FindFont();
    if (source == null) {
      Log.Warning($"No font {preferred_font}, using {stock.name}.");
      return stock;
    }
    flat_font_ = Object.Instantiate(source);
    flat_font_.name = source.name + " (Talaria)";
    var fallbacks = new List<TMP_FontAsset>();
    if (source.fallbackFontAssets != null) {
      fallbacks.AddRange(source.fallbackFontAssets);
    }
    if (!fallbacks.Contains(stock)) {
      fallbacks.Add(stock);
    }
    flat_font_.fallbackFontAssets = fallbacks;
    string missing = Missing(flat_font_);
    if (missing.Length > 0) {
      Log.Warning($"Characters missing in {source.name} and {stock.name}: " +
                  $"{missing}");
    }
    return flat_font_;
  }

  private static TMP_FontAsset FindFont() {
    TMP_FontAsset fallback = TMP_Settings.defaultFontAsset;
    if (fallback != null && fallback.name == preferred_font) {
      return fallback;
    }
    foreach (var font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>()) {
      if (font.name == preferred_font) {
        return font;
      }
    }
    return null;
  }

  // The special characters neither the font nor its fallbacks have.
  private static string Missing(TMP_FontAsset font) {
    var missing = new StringBuilder();
    foreach (char c in special_characters) {
      if (!font.HasCharacter(c, searchFallbacks: true)) {
        missing.Append(c);
      }
    }
    return missing.ToString();
  }
}

}  // namespace Talaria.UI
