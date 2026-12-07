using System;
using HarmonyLib;
using ModelShark;
using Qud.UI;
using TMPro;
using UnityEngine.UI;
using XRL.UI;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    [HarmonyPatch(typeof(TooltipManager), "SetTextAndSize")]
    internal static class ChineseTooltipLayoutPatch
    {
        private static void Postfix(TooltipTrigger trigger)
        {
            if (!QuestText.IsChinese || trigger?.Tooltip?.GameObject == null)
                return;

            var tooltip = trigger.Tooltip;
            var container = tooltip.TooltipStyle.mainTextContainer;
            if (container == null || container.preferredWidth <= 0 || trigger.maxTextWidth <= 0)
                return;

            float width = Math.Min(container.preferredWidth, trigger.maxTextWidth);
            bool changed = false;
            foreach (var skin in tooltip.GameObject.GetComponentsInChildren<UITextSkin>(true))
            {
                if (skin.name != "LongDescription" || !ChineseBookLayout.Applies(skin.text))
                    continue;

                var tmp = skin.GetComponent<TextMeshProUGUI>();
                if (tmp == null || !tmp.richText || tmp.textWrappingMode is not
                    (TextWrappingModes.Normal or TextWrappingModes.PreserveWhitespace))
                    continue;

                // TMP measures the unbroken paragraph when reporting its preferred
                // width. Bound the child as well as the container so the layout
                // gives TMP a finite line width for its existing glyph wrapping.
                var layout = skin.GetComponent<LayoutElement>() ?? skin.gameObject.AddComponent<LayoutElement>();
                layout.layoutPriority = 10;
                layout.minWidth = 0f;
                layout.preferredWidth = width;
                layout.flexibleWidth = 0f;
                changed = true;
            }

            if (changed)
            {
                container.minWidth = 0f;
                container.preferredWidth = width;
                LayoutRebuilder.ForceRebuildLayoutImmediate(tooltip.RectTransform);
            }
        }
    }
}
