using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CrossTabHoppers
{
    // Only replace our own settings rows. The game still reads the same toggle keys
    // on Apply and owns saving, resetting and discarding uncommitted edits.
    [HarmonyPatch(typeof(ModConfigWindow))]
    internal static class TagSettings
    {
        [HarmonyPrefix, HarmonyPatch("BuildEntry")]
        private static bool Build(CustomUIBuilder b, ModConfig config, ConfigEntry entry)
        {
            if (config != TagVisibility.Config) return true;
            if (entry != config.Entries[0]) return false;

            var rows = new GameObject("tag_rows", typeof(RectTransform), typeof(TagRows));
            rows.transform.SetParent(b.CurrentContainer, false);
            var tags = new CustomUIBuilder(CustomUIManager.Instance, b.Handle, (RectTransform)rows.transform);
            bool machinery = b.Handle.useMachineryStyle;
            tags.UseMachineryStyle();
            try
            {
                foreach (var type in TagVisibility.OrderedTypes(localized: true))
                {
                    var option = (ConfigEntry<bool>)config.Get("show_" + type);
                    var tag = tags.AddToggle(option.Label(), option.Value, id: option.Key).Last;
                    StyleToggle(tag, type);
                }
            }
            finally { tags.UseMachineryStyle(machinery); }
            return false;
        }

        // Make the plate the entire click target. Reuse the square's image for the
        // tag icon and remove the stock checkbox graphic from the layout.
        private static void StyleToggle(CustomUIElement tag, string type)
        {
            const int size = 20;
            var icon = tag.image;
            var slot = icon.GetComponent<LayoutElement>();
            slot.minWidth = slot.minHeight = slot.preferredWidth = slot.preferredHeight = size;
            icon.raycastTarget = false;
            tag.text.raycastTarget = false;
            tag.toggle.graphic.gameObject.SetActive(false);
            tag.toggle.graphic = null;
            tag.image = tag.root.AddComponent<Image>();
            tag.toggle.targetGraphic = tag.image;
            tag.toggle.transition = Selectable.Transition.ColorTint;
            TagPanel.SizeTag(tag, size, padding: 11, spacing: 9);
            TagPanel.PaintTag(tag, icon, type, tag.GetBool());
            tag.OnToggle(on => TagPanel.PaintTag(tag, icon, type, on));
        }

        // Shrink the stock settings frame by the space the tag rows don't need.
        // Longer translations keep the original scroll view and its full height.
        [HarmonyPostfix, HarmonyPatch(nameof(ModConfigWindow.Open))]
        private static void FitWindow(CustomUIWindow __result)
        {
            var window = __result;
            if (window == null || window.id != ModConfigWindow.WINDOW_ID_PREFIX + TagVisibility.Config.ModId) return;
            var title = window.frame.titleText;
            title.enableWordWrapping = false;
            title.overflowMode = TextOverflowModes.Overflow;
            window.Get("reset").OnClick(() => Reset(window));
            CustomUIBuilder.RebuildLayout(window.ContentRoot);
            var scroll = window.ContentRoot.GetComponentInChildren<ScrollRect>();
            CustomUIBuilder.RebuildLayout(scroll.content);
            float space = scroll.viewport.rect.height - LayoutUtility.GetPreferredHeight(scroll.content);
            // The window root stretches over the screen. Only resize the visible panel.
            var panel = (RectTransform)window.ContentRoot.parent;
            if (space > 0)
            {
                // The title strip scales with the panel artwork. The text itself is top-anchored.
                float height = panel.rect.height;
                var position = title.rectTransform.anchoredPosition;
                panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height - space);
                position.y *= panel.rect.height / height;
                title.rectTransform.anchoredPosition = position;
            }
        }

        // Reset uses SetIsOnWithoutNotify, so refresh the visuals without applying.
        private static void Reset(CustomUIWindow window)
        {
            foreach (string type in TagVisibility.OrderedTypes(localized: false))
            {
                var tag = window.Get("show_" + type);
                TagPanel.PaintTag(tag, tag.Rect.GetChild(0).GetComponent<Image>(), type, tag.GetBool());
            }
        }
    }

    // Wrap measured labels to the width the game gives the settings scroll view.
    internal sealed class TagRows : LayoutGroup
    {
        private const float Gap = 7;

        public override void CalculateLayoutInputHorizontal()
        {
            base.CalculateLayoutInputHorizontal();
            SetLayoutInputForAxis(0, 0, 1, 0);
        }

        public override void CalculateLayoutInputVertical()
        {
            float height = Wrap();
            SetLayoutInputForAxis(height, height, 0, 1);
        }

        public override void SetLayoutHorizontal() => Wrap(0);
        public override void SetLayoutVertical() => Wrap(1);

        private float Wrap(int axis = -1)
        {
            float x = 0, y = 0, lineHeight = 0;
            foreach (var child in rectChildren)
            {
                float width = LayoutUtility.GetPreferredWidth(child);
                float height = LayoutUtility.GetPreferredHeight(child);
                if (x > 0 && x + width > rectTransform.rect.width)
                {
                    x = 0;
                    y += lineHeight + Gap;
                    lineHeight = 0;
                }
                if (axis == 0) SetChildAlongAxis(child, 0, x, width);
                if (axis == 1) SetChildAlongAxis(child, 1, y, height);
                x += width + Gap;
                lineHeight = Mathf.Max(lineHeight, height);
            }
            return y + lineHeight;
        }
    }
}
