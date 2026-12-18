using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CrossTabHoppers
{
    // One panel per open intake. The game's FillList rebuilds only the selected chips,
    // leaving the search field, scroll position and tag buttons alive during edits.
    [HarmonyPatch(typeof(HopperHelper), "FillList")]
    internal sealed class TagPanel
    {
        private static TagPanel current;
        private static Sprite tagIcon, checkIcon, oreIcon;
        private readonly CustomUIWindow window;
        private readonly GameItem intake;
        private readonly RectTransform panel, searchRow, rows;
        private readonly CustomUIElement title, summary, count;
        private readonly List<(string type, string label, CustomUIElement button, Image icon)> buttons = new();
        private readonly ScrollRect scroll;
        private static readonly Color Ink = MachineryStyle.Hex("211e28");
        private static readonly Color Plate = MachineryStyle.Hex("413b4c");

        internal static Sprite Icon => tagIcon ??= PixelIcon(new[]
        {
            "1111100000", "1111110000", "1101111000", "1111111100", "1111111110",
            "0111111111", "0011111111", "0001111110", "0000111100", "0000011000"
        });

        private static Sprite Check => checkIcon ??= PixelIcon(new[]
        {
            "0000000000", "0000000011", "0000000111", "0000001110", "1100011100",
            "1110111000", "0111110000", "0011100000", "0001000000", "0000000000"
        });

        // The game's ore2 sprite in 1.0.1.6 has alpha 1/255 throughout. Supply a
        // legible thumbnail for this filter chip without changing inventory sprites.
        private static Sprite Ore => oreIcon ??= PixelIcon(new[]
        {
            "0000000000", "0000011000", "0000132100", "0011322210", "0132122120",
            "1322211121", "1221132221", "2111222111", "0111111100", "0000000000"
        }, new[] { Color.clear, MachineryStyle.Hex("7860ab"), MachineryStyle.Hex("be9be5"), MachineryStyle.Hex("f3dfef") });

        // Original pixel masks keep the icons legible in every font.
        private static Sprite PixelIcon(string[] pixels, Color[] colors = null)
        {
            colors ??= new[] { Color.clear, Color.white };
            var texture = new Texture2D(10, 10, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (var y = 0; y < 10; y++)
                for (var x = 0; x < 10; x++)
                    texture.SetPixel(x, 9 - y, colors[pixels[y][x] - '0']);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, 10, 10), new Vector2(.5f, .5f));
        }

        internal static void Dispose()
        {
            current?.window.Close();
            foreach (var sprite in new[] { tagIcon, checkIcon, oreIcon })
                if (sprite != null)
                {
                    Object.Destroy(sprite.texture);
                    Object.Destroy(sprite);
                }
            tagIcon = checkIcon = oreIcon = null;
        }

        private static void Postfix(CustomUIWindow window, GameItem ___openItem, RectTransform ___listHost)
        {
            var mode = HopperHelper.GetFilterMode(___openItem);
            if (mode == HopperHelper.FILTER_ALL && current == null) return;
            current ??= new TagPanel(window, ___openItem, ___listHost);
            current.panel.gameObject.SetActive(mode != HopperHelper.FILTER_ALL);
            if (mode != HopperHelper.FILTER_ALL) current.Refresh(mode, ___listHost);
            ModReflect.CallStatic(typeof(HopperHelper), "FitWindowHeight", window);
        }

        // Insert the search and tag rows immediately before the original three-column list.
        private TagPanel(CustomUIWindow window, GameItem intake, RectTransform listHost)
        {
            this.window = window;
            this.intake = intake;
            window.onClose += () => current = null;
            var list = listHost.GetComponentInParent<ScrollRect>(true);
            list.GetComponent<LayoutElement>().minHeight = 108;
            var b = new CustomUIBuilder(CustomUIManager.Instance, window);
            b.BeginPanel(padding: 5, alignment: TextAnchor.UpperLeft, id: "cth_tags");
            panel = b.CurrentContainer;
            panel.SetSiblingIndex(list.transform.GetSiblingIndex());
            b.Last.SetImageColor(MachineryStyle.SLIDER_TRACK);
            b.BeginRow(8, TextAnchor.MiddleLeft);
            searchRow = b.CurrentContainer;
            searchRow.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            b.AddLabel(Words.tags);
            b.AddInput(Words.search, id: "cth_search", onTyping: Arrange);
            b.Last.SetFlexible(1, 0).SetPreferredSize(200, 28);
            count = b.AddLabel("").Last;
            b.End().BeginScroll(106);
            rows = b.CurrentContainer;
            scroll = rows.GetComponentInParent<ScrollRect>(true);
            foreach (var type in TagVisibility.OrderedTypes(localized: true)) AddTag(b, type);
            b.End().BeginRow(6, TextAnchor.MiddleLeft);
            b.CurrentContainer.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            title = b.AddLabel("").Last;
            b.AddFlexibleSpace();
            summary = b.AddLabel("").Last;
            b.End().End();
            Arrange("");
        }

        private void AddTag(CustomUIBuilder b, string type)
        {
            var label = TypeHelper.GetTypeDisplayName(type);
            var button = b.AddButton(label, () => Toggle(type), "cth_" + type).Last;
            SizeTag(button, 14, padding: 5, spacing: 4);
            button.button.transition = Selectable.Transition.ColorTint;
            var icon = b.AddImage(Icon, 14, 14).Last;
            MachineStorageCoordinator.NestInPlate(icon, button);
            icon.Rect.SetAsFirstSibling();
            buttons.Add((type, label, button, icon.image));
        }

        // The same measured plate and color states serve both the intake and mod settings.
        internal static void SizeTag(CustomUIElement button, int size, int padding, int spacing)
        {
            var group = button.root.GetComponent<HorizontalLayoutGroup>();
            group.padding = new RectOffset(padding, padding, 0, 0);
            group.spacing = spacing;
            var layout = button.root.GetComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = 2 * size;
            button.text.fontStyle = FontStyles.Normal;
            button.text.fontSize = size;
            button.SetFixedWidth(Mathf.Ceil(button.text.preferredWidth) + 2 * padding + group.spacing + size + 2);
            button.image.sprite = MachineryStyle.PlateNotched;
            button.image.type = Image.Type.Sliced;
            button.image.pixelsPerUnitMultiplier = .5f;
        }

        internal static void PaintTag(CustomUIElement button, Image icon, string type, bool selected)
        {
            var accent = Accent(type);
            button.SetImageColor(selected ? accent : Plate).SetTextColor(selected ? Ink : Color.white);
            icon.sprite = selected ? Check : Icon;
            icon.color = selected ? Ink : accent;
        }

        // Applying preferences or gaining a permit must preserve the current search.
        internal static void RefreshChoices()
        {
            if (current?.window.IsAlive == true)
                current.Arrange(current.window.Get("cth_search").GetString());
        }

        // Reuse the measured buttons when filtering by preference, permit and name.
        private void Arrange(string query)
        {
            query = query.Trim();
            foreach (var tag in buttons) tag.button.Rect.SetParent(panel, false);
            CustomUIBuilder.ClearContainer(rows);

            var b = new CustomUIBuilder(CustomUIManager.Instance, window, rows);
            float used = 0;
            int shown = 0, available = 0;
            foreach (var tag in buttons)
            {
                bool visible = TagVisibility.Show(tag.type);
                if (visible) available++;
                bool matches = visible && tag.label.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
                tag.button.SetVisible(matches);
                if (!matches) continue;
                float width = tag.button.root.GetComponent<LayoutElement>().preferredWidth;
                if (used == 0 || used + width > 614)
                {
                    if (used > 0) b.End();
                    b.BeginRow(4, TextAnchor.MiddleLeft);
                    used = 0;
                }
                tag.button.Rect.SetParent(b.CurrentContainer, false);
                used += width + 4;
                shown++;
            }
            count.SetText(query.Length == 0 ? shown.ToString() : $"{shown} / {available}");
            // With all choices excluded, leave the active rules and Add items usable.
            if (searchRow.gameObject.activeSelf != (available > 0))
            {
                searchRow.gameObject.SetActive(available > 0);
                scroll.gameObject.SetActive(available > 0);
                ModReflect.CallStatic(typeof(HopperHelper), "FitWindowHeight", window);
            }
            CustomUIBuilder.RebuildLayout(rows);
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1;
        }

        private void Toggle(string type)
        {
            var filter = HopperHelper.GetFilterList(intake);
            var key = TagFilters.Key(type);
            if (!filter.Remove(key)) filter.Add(key);
            HopperHelper.SetFilterList(intake, filter);
            AudioManager.Instance?.Play("interface_click");
            ModReflect.CallStatic(typeof(HopperHelper), "RebuildList");
        }

        // Keep the game's category hues but brighten them against the machinery plates.
        private static Color Accent(string type)
        {
            Color.RGBToHSV(TypeHelper.GetTypeColor(type), out float hue, out float saturation, out _);
            return Color.HSVToRGB(hue, saturation * .7f, .96f);
        }

        private void Refresh(int mode, RectTransform listHost)
        {
            var filter = HopperHelper.GetFilterList(intake);
            var tagCount = filter.Count(TagFilters.IsType);
            bool allow = mode == HopperHelper.FILTER_ALLOW;
            var words = Words;
            title.SetText(allow ? words.allow : words.block)
                .SetTextColor(MachineryStyle.Hex(allow ? "b3e89d" : "ffb7a8"));
            summary.SetText($"{words.tags} × {tagCount}   +   {words.items} × {filter.Count - tagCount}");
            foreach (var tag in buttons)
                PaintTag(tag.button, tag.icon, tag.type, filter.Contains(TagFilters.Key(tag.type)));
            if (filter.Count == 0) return;
            var grid = listHost.GetComponentInChildren<GridLayoutGroup>();
            bool compact = filter.Count > 3;
            grid.cellSize = new Vector2(200, compact ? 44 : 92);
            for (var i = 0; i < filter.Count; i++)
            {
                var chip = grid.transform.GetChild(i);
                StyleChip(chip, compact, filter[i]);
            }
        }

        // Keep the original removal button. A longer list fits two rows by moving the
        // icon beside its label. The close mark and underline never intercept clicks.
        private static void StyleChip(Transform chip, bool compact, string id)
        {
            bool isTag = TagFilters.IsType(id);
            var accent = isTag ? Accent(TagFilters.TypeOf(id)) : Color.white;
            var button = chip.GetComponent<Button>();
            var colors = button.colors;
            colors.normalColor = colors.selectedColor = isTag ? Color.Lerp(Plate, accent, .15f) : Plate;
            colors.highlightedColor = Color.Lerp(colors.normalColor, Color.white, .18f);
            colors.fadeDuration = 0;
            button.colors = colors;
            var label = chip.GetComponentInChildren<TMP_Text>();
            var icon = chip.GetChild(0).GetComponent<Image>();
            if (id == "rare_ore" && icon.sprite?.name == "ore2") icon.sprite = Ore;
            if (isTag)
            {
                icon.color = label.color = accent;
                var line = new GameObject("accent", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                line.transform.SetParent(chip, false);
                line.color = accent;
                line.raycastTarget = false;
                line.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                line.rectTransform.anchorMin = Vector2.zero;
                line.rectTransform.anchorMax = Vector2.right;
                line.rectTransform.sizeDelta = new Vector2(-4, 2);
                line.rectTransform.anchoredPosition = Vector2.up;
            }
            if (compact)
            {
                chip.GetComponent<VerticalLayoutGroup>().enabled = false;
                icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0, .5f);
                icon.rectTransform.sizeDelta = Vector2.one * 24;
                icon.rectTransform.anchoredPosition = new Vector2(18, 0);
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = new Vector2(35, 2);
                label.rectTransform.offsetMax = new Vector2(-21, -2);
                label.horizontalAlignment = HorizontalAlignmentOptions.Left;
                label.enableAutoSizing = true;
                label.fontSizeMin = 11;
                label.fontSizeMax = 15;
            }
            var cross = new GameObject("remove", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            cross.transform.SetParent(chip, false);
            cross.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            cross.font = label.font;
            cross.fontSize = 16;
            cross.alignment = TextAlignmentOptions.Center;
            cross.text = "×";
            cross.raycastTarget = false;
            cross.rectTransform.anchorMin = cross.rectTransform.anchorMax = new Vector2(1, compact ? .5f : 1);
            cross.rectTransform.sizeDelta = new Vector2(18, 20);
            cross.rectTransform.anchoredPosition = new Vector2(-11, compact ? 0 : -11);
        }

        private static (string tags, string search, string allow, string block, string items) Words =>
            LocHelper.GetCurrentLocaleCode().Split('-')[0] switch
            {
                "zh" => ("标签", "搜索标签", "允许列表", "黑名单", "物品"),
                "fr" => ("Tags", "Rechercher un tag", "Liste autorisée", "Liste noire", "Objets"),
                "de" => ("Tags", "Tag suchen", "Zugelassen", "Gesperrt", "Objekte"),
                "es" => ("Etiquetas", "Buscar etiqueta", "Permitidos", "Bloqueados", "Objetos"),
                "pl" => ("Tagi", "Szukaj tagu", "Dozwolone", "Zablokowane", "Przedmioty"),
                "ru" => ("Метки", "Найти метку", "Белый список", "Чёрный список", "Предметы"),
                "ja" => ("タグ", "タグを検索", "許可リスト", "除外リスト", "アイテム"),
                "ko" => ("태그", "태그 검색", "허용 목록", "차단 목록", "아이템"),
                "ptBR" or "ptbr" or "pt" => ("Tags", "Buscar tag", "Permitidos", "Bloqueados", "Itens"),
                "it" => ("Tag", "Cerca tag", "Consentiti", "Bloccati", "Oggetti"),
                _ => ("Tags", "Find a tag", "Allow list", "Blacklist", "Items")
            };
    }
}
