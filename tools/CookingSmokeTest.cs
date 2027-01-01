// Test only. Copy into a Chinese test mod under an isolated -savepath and
// launch with -qudZhCookingTest. No save is loaded. Expect QudZhCooking PASS.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Qud.UI;
using TMPro;
using UnityEngine.EventSystems;
using XRL;
using XRL.UI;
using XRL.World;
using XRL.World.Effects;
using XRL.World.Parts;
using Photosynthesis = XRL.World.Parts.Mutation.Photosynthesis;
using Debug = UnityEngine.Debug;
using IRenderable = ConsoleLib.Console.IRenderable;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    [HarmonyPatch]
    internal static class CookingSmokeTest
    {
        private static bool started, capture;
        private static List<QudMenuItem> menu;

        [HarmonyPrefix, HarmonyPatch(typeof(Popup), nameof(Popup.PickOption))]
        private static bool Capture(IReadOnlyList<string> Options, IReadOnlyList<IRenderable> Icons, ref int __result)
        {
            if (!capture)
                return true;
            menu = Enumerable.Range(0, Options.Count).Select(i => Popup.GetPopupOption(i, Options, null, Icons)).ToList();
            __result = -1;
            return false;
        }

        private static void Check(bool ok, string message)
        {
            if (!ok)
                throw new Exception(message);
        }

        private static void CheckPlantPreviews(GameObject actor)
        {
            var starch = new CookingDomainPhotosynthesis_StarchUnit();
            var lignin = new CookingDomainPhotosynthesis_LigninUnit();
            Check(!string.IsNullOrWhiteSpace(CookingPreview.UnitDescription(starch)), "empty starch preview");
            Check(!string.IsNullOrWhiteSpace(CookingPreview.UnitDescription(lignin)), "empty lignin preview");
            Check(starch.Tier == 1 && lignin.Tier == 1, "plant defaults");
            var photo = actor.RequirePart<Photosynthesis>();
            photo.Level = 7;
            Check(photo.Level > 1, "plant test level");
            var expectedStarch = new CookingDomainPhotosynthesis_StarchUnit();
            var expectedLignin = new CookingDomainPhotosynthesis_LigninUnit();
            expectedStarch.Init(actor);
            expectedLignin.Init(actor);
            Check(CookingPreview.UnitDescription(starch) == expectedStarch.GetDescription(), "starch description");
            Check(CookingPreview.UnitDescription(lignin) == expectedLignin.GetDescription(), "lignin description");
            Check(starch.Tier == photo.Level && lignin.Tier == photo.Level, "plant level");
        }

        [HarmonyPostfix, HarmonyPatch(typeof(MainMenu), nameof(MainMenu.Show))]
        private static void Run()
        {
            if (started || !Environment.GetCommandLineArgs().Contains("-qudZhCookingTest"))
                return;
            started = true;
            var core = XRL.Core.XRLCore.Core;
            var old = core.Game;
            try
            {
                var option = Options.OptionsByID[CookingPreview.Option];
                Debug.Log("QudZhCooking option " + option.Category + " " + option.DisplayText);
                Check(option.Type == "Checkbox" && option.Default == "No", "checkbox default");
                Options.SetOption(CookingPreview.Option, false);
                core.Game = new XRLGame { Player = new GamePlayer() };
                var actor = GameObject.Create("Snapjaw");
                core.Game.Player._Body = actor;
                Check(actor.HasStat("Nutrition"), "nutrition");
                CheckPlantPreviews(actor);
                actor.AddSkill("CookingAndGathering");
                Check(actor.HasSkill("CookingAndGathering"), "skill");
                foreach (var id in new[] { "Mirror Dust", "Canned Have-It-All", "Wild Rice", "LavaPhial_Ingredient",
                    "AcidCanteen_Ingredient", "Congealed Skulk", "Crusty Loaf", "PlantStarch", "PlantLignin" })
                    actor.Inventory.AddObject(id);
                var camp = GameObject.Create("Campfire").GetPart<Campfire>();
                capture = true;
                camp.CookFromIngredients(false);
                Check(menu.Count >= 4 && menu.All(r => r.icon == null || !CookingPreview.Rows.TryGetValue(r.icon, out _)), "disabled");
                Options.SetOption(CookingPreview.Option, true);
                camp.CookFromIngredients(false);
                capture = false;
                Check(menu[0].icon == null, "cook command");
                foreach (var item in menu.Skip(1))
                {
                    Check(CookingPreview.Rows.TryGetValue(item.icon, out var text), "missing row " + item.text);
                    Debug.Log("QudZhCooking row " + item.text + " " + text.Substring(0, Math.Min(text.Length, 300)));
                }
                var cache = new Dictionary<string, string>();
                const string prefix = "ProceduralCookingIngredient_";
                var domains = GameObjectFactory.Factory.BlueprintList.Where(b => b.Name.StartsWith(prefix))
                    .Select(b => b.Name.Substring(prefix.Length)).Where(s => !s.StartsWith("random")).ToList();
                var all = CookingPreview.Describe(domains, cache);
                Debug.Log("QudZhCooking domains " + domains.Count + " effects " + cache.Count + "\n" + all);
                Check(cache.Count >= 162 && !all.Contains("无法预览") && !all.Contains("=subject."), "incomplete effects");
                var popup = UIManager.getWindow<PopupMessage>("PopupMessage");
                popup.ShowPopup(null, PopupMessage.CancelButton, items: menu, title: "选择要用的食材。", pushView: false);
                ModelShark.TooltipManager.Instance.tooltipDelay = 0;
                Check(!popup.controller.menuItems[0].GetComponent<CookingHover>(), "cook hover");
                bool mirror = false, paged = false;
                foreach (var row in popup.controller.menuItems.Skip(1))
                {
                    var hover = row.GetComponent<CookingHover>();
                    Check(hover != null, "missing hover");
                    hover.OnPointerEnter(new PointerEventData(EventSystem.current));
                    hover.SendMessage("Update");
                    var panel = hover.GetComponentInParent<UnityEngine.Canvas>().rootCanvas.transform.Find("QudZhCookingPreview");
                    Check(panel && panel.gameObject.activeSelf, "missing panel");
                    var labels = panel.GetComponentsInChildren<TextMeshProUGUI>();
                    var body = labels[1];
                    body.ForceMeshUpdate();
                    Debug.Log("QudZhCooking panel " + labels[0].text + " " + ((UnityEngine.RectTransform)panel).rect + " pages " + body.textInfo.pageCount);
                    if (labels[0].text.Contains("镜尘"))
                        mirror = body.text.Contains("15%～18%") && body.text.Contains("触发条件") && body.text.Contains("触发效果");
                    paged |= body.textInfo.pageCount > 1;
                    panel.name = "previous";
                    hover.OnPointerExit(null);
                    Check(!panel.gameObject.activeSelf, "stale panel");
                }
                Check(mirror && paged, "mirror or pagination");
                popup.Hide();
                Debug.Log("QudZhCooking PASS");
            }
            catch (Exception ex) { Debug.LogError("QudZhCooking FAIL " + ex); }
            finally
            {
                capture = false;
                core.Game = old;
                UnityEngine.Application.Quit();
            }
        }
    }
}
