using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using IRenderable = ConsoleLib.Console.IRenderable;
using HarmonyLib;
using Qud.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using XRL;
using XRL.UI;
using XRL.World;
using XRL.World.Effects;
using XRL.World.Parts;
using Photosynthesis = XRL.World.Parts.Mutation.Photosynthesis;
using Item = XRL.World.GameObject;
using Widget = UnityEngine.GameObject;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    [HarmonyPatch(typeof(Campfire), nameof(Campfire.CookFromIngredients))]
    internal static class CookingPreview
    {
        internal const string Option = "OptionQudZhDiasporaCookingPreview";

        // PickOption passes each boxed Visual unchanged to QudMenuItem. Tie the
        // snapshot to that exact row, even when two ingredients share a sprite.
        internal static readonly ConditionalWeakTable<IRenderable, string> Rows = new();

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var lists = original.GetMethodBody().LocalVariables
                .Where(v => v.LocalType == typeof(List<(int, Item, string)>)).ToList();
            var icons = AccessTools.Method(typeof(List<IRenderable>), "ToArray");
            int i = code.FindIndex(c => c.Calls(icons));
            if (lists.Count != 1 || i < 0 || code.Count(c => c.Calls(icons)) != 1)
            {
                Debug.LogWarning("QudZh: cooking selector changed, skipping ingredient previews.");
                return code;
            }
            code.Insert(i + 1, CodeInstruction.LoadLocal(lists[0].LocalIndex));
            code.Insert(i + 2, CodeInstruction.Call(typeof(CookingPreview), nameof(Bind)));
            return code;
        }

        internal static IRenderable[] Bind(IRenderable[] icons, List<(int count, Item item, string name)> ingredients)
        {
            // Build text on the game thread. The UI never reads inventory or
            // runs game text replacers. Row zero is the cook command.
            if (!QuestText.IsChinese || !Options.GetOptionBool(Option) || icons.Length != ingredients.Count + 1)
                return icons;

            var descriptions = new Dictionary<string, string>();
            for (int i = 0; i < ingredients.Count; i++)
            {
                var row = ingredients[i];
                try
                {
                    var domains = new List<string>();
                    if (row.item.TryGetPart<PreparedCookingIngredient>(out var part))
                        part.GetTypeOptions(domains);
                    else
                        domains.AddRange(row.item.LiquidVolume.GetPreparedCookingIngredient().Split(','));

                    string text = Describe(domains, descriptions);
                    if (text.Length > 0 && icons[i + 1] != null)
                        Rows.Add(icons[i + 1], Plain(row.name) + "\n" + text);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("QudZh: skipping cooking preview for " + row.name + ": " + ex.Message);
                }
            }
            return icons;
        }

        // Plant starch and lignin inherit GetTemplatedDescription from the base
        // unit. Copy the Photosynthesis tier onto the preview only, without
        // initializing the meal or rolling values for any other effect.
        internal static string UnitDescription(ProceduralCookingEffectUnit unit)
        {
            if (unit is CookingDomainPhotosynthesis_StarchUnit starch)
                starch.Tier = The.Player?.GetPart<Photosynthesis>()?.Level ?? starch.Tier;
            else if (unit is CookingDomainPhotosynthesis_LigninUnit lignin)
                lignin.Tier = The.Player?.GetPart<Photosynthesis>()?.Level ?? lignin.Tier;
            else
                return unit.GetTemplatedDescription();

            string text = unit.GetTemplatedDescription();
            return string.IsNullOrWhiteSpace(text) ? "当前光合作用等级无额外加成。" : text;
        }

        private static string Plain(string text) => ConsoleLib.Console.ColorUtility.StripFormatting(text)
            .Replace('<', '＜').Replace('>', '＞').Trim().TrimEnd('，', ',');

        internal static string Describe(IEnumerable<string> domains, Dictionary<string, string> cache)
        {
            var groups = new[] { new List<string>(), new List<string>(), new List<string>() };
            string[] tags = { "Units", "Triggers", "Actions" };
            string[] titles = { "直接效果", "触发条件", "触发效果" };
            bool partial = false, tasty = false;
            foreach (string domain in domains.Distinct())
            {
                tasty |= domain == "tastyMinor";
                var mapping = GameObjectFactory.Factory.GetBlueprintIfExists("ProceduralCookingIngredient_" + domain);
                if (mapping == null)
                {
                    partial = true;
                    continue;
                }
                for (int g = 0; g < tags.Length; g++)
                {
                    foreach (string id in mapping.GetTag(tags[g]).Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (!cache.TryGetValue(id, out string description))
                        {
                            try
                            {
                                // Match the recipe journal. Never call Init, Apply, or a random picker.
                                var type = ModManager.ResolveType("XRL.World.Effects." + id);
                                string template = (type == null ? null : Activator.CreateInstance(type)) switch
                                {
                                    ProceduralCookingEffectUnit unit => UnitDescription(unit),
                                    ProceduralCookingEffectWithTrigger trigger => trigger.GetTemplatedTriggerDescription(),
                                    ProceduralCookingTriggeredAction action => action.GetTemplatedDescription(),
                                    _ => null
                                };
                                if (!string.IsNullOrEmpty(template))
                                    description = Plain(Campfire.ProcessEffectDescription(template, The.Player));
                            }
                            catch (Exception ex)
                            {
                                Debug.LogWarning("QudZh: unavailable cooking effect " + id + ": " + ex.Message);
                            }
                            cache[id] = description;
                        }
                        if (string.IsNullOrEmpty(description))
                            partial = true;
                        else if (!groups[g].Contains(description))
                            groups[g].Add(description);
                    }
                }
            }

            var lines = new List<string>();
            for (int g = 0; g < groups.Length; g++)
            {
                if (groups[g].Count == 0)
                    continue;
                lines.Add("<color=#66D9CD>" + titles[g] + "</color>");
                foreach (string description in groups[g])
                    lines.Add("· " + description);
            }
            // Campfire.RollTasty grants one extra effect for tastyMinor while hungry.
            if (tasty)
            {
                lines.Add("<color=#66D9CD>美味加成（随机一项）</color>");
                lines.Add("· " + new BasicCookingEffect_Hitpoints().GetDetails());
                lines.Add("· " + new BasicCookingEffect_MA().GetDetails());
                lines.Add("· " + new BasicCookingEffect_MS().GetDetails());
                lines.Add("· " + new BasicCookingEffect_Quickness().GetDetails());
                lines.Add("· 随机一项基础属性 +1");
                lines.Add("· " + new BasicCookingEffect_Regeneration().GetDetails());
                lines.Add("· " + new BasicCookingEffect_ToHit().GetDetails());
            }
            if (partial)
                lines.Add("部分效果无法预览。");
            return string.Join("\n", lines);
        }
    }

    [HarmonyPatch(typeof(PopupMessage), nameof(PopupMessage.ShowPopup))]
    internal static class CookingPreviewPopup
    {
        private static void Postfix(PopupMessage __instance)
        {
            if (!QuestText.IsChinese || !Options.GetOptionBool(CookingPreview.Option))
                return;
            foreach (var row in __instance.controller.menuItems)
            {
                var icon = row.getIcon();
                if (icon != null && CookingPreview.Rows.TryGetValue(icon, out _) &&
                    !row.GetComponent<CookingHover>())
                    row.gameObject.AddComponent<CookingHover>();
            }
        }
    }

    internal sealed class CookingHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private PopupMessage popup;
        private SelectableTextMenuItem row;
        private IRenderable icon;
        private float showAt;
        private RectTransform panel;
        private TextMeshProUGUI body;
        private TextMeshProUGUI footer;

        public void OnPointerEnter(PointerEventData data)
        {
            Close();
            row = GetComponent<SelectableTextMenuItem>();
            var current = row.getIcon();
            if (current == null || !CookingPreview.Rows.TryGetValue(current, out _))
                return;
            popup = GetComponentInParent<PopupMessage>();
            icon = current;
            showAt = Time.unscaledTime + ModelShark.TooltipManager.Instance.tooltipDelay;
        }

        public void OnPointerExit(PointerEventData data) => Close();
        private void OnDisable() => Close();

        private void Close()
        {
            icon = null;
            body = null;
            footer = null;
            if (panel != null)
            {
                panel.gameObject.SetActive(false);
                Destroy(panel.gameObject);
                panel = null;
            }
        }

        private void Update()
        {
            if (icon == null)
                return;
            if (!popup || !popup.isCurrentWindow() || !ReferenceEquals(icon, row.getIcon()))
            {
                Close();
                return;
            }
            if (Time.unscaledTime < showAt)
                return;
            if (panel == null && CookingPreview.Rows.TryGetValue(icon, out string text))
                Show(text);
            if (panel == null || footer == null || body.textInfo.pageCount < 2)
                return;
            int pages = body.textInfo.pageCount;
            int previous = body.pageToDisplay;
            if (Input.GetKeyDown(KeyCode.LeftShift))
                body.pageToDisplay = body.pageToDisplay % pages + 1;
            if (Input.GetKeyDown(KeyCode.RightShift))
                body.pageToDisplay = (body.pageToDisplay + pages - 2) % pages + 1;
            if (previous != body.pageToDisplay || string.IsNullOrEmpty(footer.text))
                footer.text = body.pageToDisplay + " / " + pages + "    左 Shift 下页   右 Shift 上页";
        }

        private static RectTransform Box(string name, Transform parent, Color color)
        {
            var image = new Widget(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.raycastTarget = false;
            image.color = color;
            return image.rectTransform;
        }

        private TextMeshProUGUI Label(RectTransform parent, float top, float bottom, float size)
        {
            var label = new Widget("Text", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            label.transform.SetParent(parent, false);
            label.raycastTarget = false;
            label.font = row.item.GetComponent<TextMeshProUGUI>().font;
            label.fontSize = size;
            label.color = new Color32(187, 212, 205, 255);
            label.textWrappingMode = TextWrappingModes.Normal;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(16, bottom);
            label.rectTransform.offsetMax = new Vector2(-16, -top);
            return label;
        }

        private void Show(string text)
        {
            var canvas = GetComponentInParent<Canvas>().rootCanvas;
            var root = (RectTransform)canvas.transform;
            Rect bounds = root.rect;
            var corners = new Vector3[4];
            ((RectTransform)transform).GetWorldCorners(corners);
            Vector3 left = root.InverseTransformPoint(corners[0]);
            Vector3 right = root.InverseTransformPoint(corners[2]);
            bool onRight = bounds.xMax - right.x >= left.x - bounds.xMin;
            float space = onRight ? bounds.xMax - right.x : left.x - bounds.xMin;
            float width = Mathf.Min(bounds.width - 24, Mathf.Clamp(space - 24, 370, 550));
            float height = bounds.height - 32;

            panel = Box("QudZhCookingPreview", root, new Color32(76, 116, 116, 255));
            panel.pivot = new Vector2(0, 1);
            panel.sizeDelta = new Vector2(width, height);
            var inner = Box("Background", panel, new Color32(6, 40, 40, 255));
            inner.anchorMin = Vector2.zero;
            inner.anchorMax = Vector2.one;
            inner.sizeDelta = new Vector2(-4, -4);
            int split = text.IndexOf('\n');
            var title = Label(inner, 12, 0, 23);
            title.color = new Color32(229, 205, 73, 255);
            title.text = text.Substring(0, split) + " · 可能的烹饪效果";
            float top = title.preferredHeight + 22;
            body = Label(inner, top, 16, 21);
            body.text = text.Substring(split + 1);
            float needed = body.preferredHeight + top + 24;
            if (needed > height)
            {
                body.rectTransform.offsetMin = new Vector2(16, 48);
                body.overflowMode = TextOverflowModes.Page;
                footer = Label(inner, 0, 12, 17);
                footer.text = "";
                footer.alignment = TextAlignmentOptions.BottomRight;
                footer.color = title.color;
                body.ForceMeshUpdate();
            }
            else
            {
                height = needed;
                panel.sizeDelta = new Vector2(width, height);
            }

            float x = onRight ? right.x + 12 : left.x - width - 12;
            panel.localPosition = new Vector3(
                Mathf.Clamp(x, bounds.xMin + 12, bounds.xMax - width - 12),
                Mathf.Clamp(right.y + 10, bounds.yMin + height + 16, bounds.yMax - 16), 0);
        }
    }
}
