using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Language;
using XRL.UI;
using XRL.UI.Framework;
using XRL.UI.ObjectFinderClassifiers;
using XRL.World;
using XRL.World.Effects;
using XRL.Liquids;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;
using XRL.World.Parts.Skill;

internal static partial class QuestPreviewProbe
{
    private static (DialogResult Outcome, string Quote, Action BeforePayment, int PromptCount, int MenuAnswer,
        string Title, string[] Options, char[] Keys, int SoundCount) vendor;
    private static int vendorStockStackDiagnostics;
    private static int vendorRepairSounds;

    private static void ResetVendorDisplay(DialogResult outcome = DialogResult.No, int menu = -1, Action beforePayment = null)
    {
        vendor = (outcome, null, beforePayment, 0, menu, null, null, null, 0);
        lastPopup = null;
        stepOutput.Clear();
    }

    private static void SetVendorWater(LiquidVolume volume, int drams)
    {
        volume.Volume = drams;
        volume.Primary = "water";
        volume.ComponentLiquids = new Dictionary<string, int> { ["water"] = 1000 };
    }

    private static bool VendorStockDiagnostic(string Message)
    {
        // The stock forced-settlement template omits the period in its own reference sentence.
        if (Message.StartsWith("Message Expect XRLUITradeUI Pony Up expected(", StringComparison.Ordinal)
            && Message.Contains("to even up the trade.\n----\nYou pony up ")
            && Message.EndsWith("to even up the trade\n----\n", StringComparison.Ordinal))
            return false;
        if (!(Message.StartsWith("Message Expect XRLUITradeUI TooPoor For Recharge ", StringComparison.Ordinal)
                || Message.StartsWith("Message Expect XRLUITradeUI Recharge Cost ", StringComparison.Ordinal))
            || !Message.Contains("one of those") || !Message.Contains("that"))
            return true;
        vendorStockStackDiagnostics++;
        return false;
    }

    private static bool VendorConfirm(string Message, string Sound, bool AllowEscape, DialogResult defaultResult,
        Action<DialogResult> callback, ref DialogResult __result)
    {
        Check(Sound == "Sounds/UI/ui_notification" && AllowEscape && defaultResult == DialogResult.Yes && callback == null,
            "The original vendor recharge prompt changed its controls.");
        vendor.Quote = Message;
        vendor.PromptCount++;
        vendor.BeforePayment?.Invoke();
        __result = vendor.Outcome;
        return false;
    }

    private static bool VendorPick(string Title, string Intro, string Sound, IReadOnlyList<string> Options,
        IReadOnlyList<char> Hotkeys, int MaxWidth, int DefaultSelected, bool AllowEscape, ref int __result)
    {
        Check(Intro == null && Sound == "Sounds/UI/ui_notification" && MaxWidth == 60 && DefaultSelected == 0
            && AllowEscape && Options.Count == Hotkeys.Count, "The original vendor action menu changed its controls.");
        vendor.Title = Title;
        vendor.Options = Options.ToArray();
        vendor.Keys = Hotkeys.ToArray();
        __result = vendor.MenuAnswer;
        return false;
    }

    private static bool VendorSound(string Clip)
    {
        Check(Clip == "Sounds/Abilities/sfx_ability_energyCell_recharge", "Vendor recharge changed its sound.");
        vendor.SoundCount++;
        return false;
    }

    private static void VerifyTradeCategoryDisplay(bool chinese, Harmony harmony)
    {
        const string nativeCategory = "TradeUI ConsoleUI CategoryName";
        const string modernCategory = "TradeLine Category and Collapse";
        const string alphaOrder = "TradeScreen sort name a-z";
        string Stamp() => chinese ? StatusMark : "";
        var categoryPatch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.TradeCategoryDisplayPatch");
        var tooltip = AccessTools.Method(categoryPatch, "FilterTooltip");
        var refresh = AccessTools.Method(typeof(Qud.UI.TradeScreen), nameof(Qud.UI.TradeScreen.UpdateViewFromData));
        var filterCall = AccessTools.Method(typeof(FilterBar), nameof(FilterBar.SetCategories));
        var viewed = PatchProcessor.GetCurrentInstructions(refresh);
        int categories = viewed.FindIndex(op => op.Calls(filterCall));
        Check(categories > 0 && viewed[categories - 1].Calls(tooltip), "Trade filter tooltips were not attached to the stock call.");
        var provider = (Func<string, string>)tooltip.Invoke(null, null);
        Check((provider != null) == chinese, "The modern filter changed its English name provider.");

        var scope = Blank<FilterBar>();
        scope.choices = new List<FrameworkDataElement>();
        scope.enabledCategories = new List<string> { "*All" };
        scope.scrollContext = new ScrollContext<FrameworkDataElement, NavigationContext>();
        AccessTools.Field(typeof(FrameworkScroller), "lastContexts").SetValue(scope, new List<NavigationContext>());
        foreach (var method in new[] {
            AccessTools.Method(typeof(FrameworkScroller), nameof(FrameworkScroller.LayoutChildren)),
            AccessTools.Method(typeof(FilterBar), nameof(FilterBar.UpdateViewFromData))
        })
            harmony.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(SkipConsumedUi))));
        string[] keys = { "*All", "Energy Cells", "Tools", "Custom vendor category" };
        scope.SetCategories(keys, provider);
        var buttons = scope.choices.Cast<FilterBarCategoryButtonData>().ToArray();
        Check(buttons.Select(row => row.category).SequenceEqual(keys) &&
            buttons.Select(row => row.tooltip).SequenceEqual(chinese
                ? new[] { "全部物品" + StatusMark, "能量电池", "工具", keys[3] } : keys),
            "The modern category tooltips changed their display or filter keys.");
        buttons[1].onSelect(keys[1]);
        Check(scope.enabledCategories.SequenceEqual(new[] { keys[1] }), "Selecting a localized trade filter changed the original category key.");
        buttons[0].onSelect(keys[0]);
        Check(scope.enabledCategories.SequenceEqual(new[] { keys[0] }), "Selecting all categories changed the original filter key.");
        var buttonPatch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.TradeFilterButtonDisplayPatch");
        var captionPatch = AccessTools.Method(buttonPatch, "Label");
        var fallback = AccessTools.Method(buttonPatch, "FallbackTooltip");
        var button = AccessTools.Method(typeof(Qud.UI.FilterBarCategoryButton), nameof(Qud.UI.FilterBarCategoryButton.SetCategory));
        var buttonCode = PatchProcessor.GetCurrentInstructions(button);
        Check(buttonCode.Count(op => op.Calls(captionPatch)) == 1 && buttonCode.Count(op => op.Calls(fallback)) == 1
            && (string)captionPatch.Invoke(null, new object[] { "ALL", "*All" }) == (chinese ? "全部" + StatusMark : "ALL")
            && (string)captionPatch.Invoke(null, new object[] { "BookMods", "BookMods" }) == (chinese ? "书籍" + StatusMark : "BookMods")
            && (string)captionPatch.Invoke(null, new object[] { "ALT", "Custom vendor category" }) == "ALT"
            && (string)fallback.Invoke(null, new object[] { "*All", "*All" }) == (chinese ? "全部" + StatusMark : "*All")
            && (string)fallback.Invoke(null, new object[] { "BookMods", "BookMods" }) == (chinese ? "书籍" + StatusMark : "BookMods")
            && (string)fallback.Invoke(null, new object[] { "Custom tooltip", "*All" }) == "Custom tooltip",
            "The visible all-categories label did not retain its stock control key or fallbacks.");

        var classic = AccessTools.Method(typeof(TradeUI), nameof(TradeUI.ShowTradeScreen));
        Check(PatchProcessor.GetOriginalInstructions(classic).Count(op => op.LoadsConstant(nativeCategory)) == 4,
            "Legacy buyer and seller category displays did not use the stock frame and its assertion.");
        var modernRow = AccessTools.Method(typeof(Qud.UI.TradeLine), nameof(Qud.UI.TradeLine.setData));
        Check(PatchProcessor.GetOriginalInstructions(modernRow).Count(op => op.LoadsConstant(modernCategory)) == 1,
            "The modern list did not use its original category template.");
        foreach (var (key, localized) in new[] { ("Energy Cells", "能量电池"), ("Tools", "工具") })
        {
            string caption = chinese ? localized : key;
            string classicLine = Strings._T(nativeCategory, "[{{y|=category=}}]").SetArgument("category", key).Color("K").ToString();
            Check(classicLine == "{{K|[{{y|" + caption + "}}]" + Stamp() + "}}", "Wrong classic trade category or color: " + classicLine);
            foreach (bool collapsed in new[] { false, true })
            {
                string row = Strings._T(modernCategory, "=collapsed.collapsed= =category=")
                    .SetArgument("collapsed", collapsed).SetArgument("category", key).ToString();
                string indicator = collapsed ? Strings._S("line expander (collapsed)", "[+]") : Strings._S("line expander (expanded)", "[-]");
                Check(row == indicator + " " + caption + Stamp(), "Wrong modern trade category or expand indicator: " + row);
            }
        }
        var initialize = AccessTools.AsyncMoveNext(AccessTools.Method(typeof(Qud.UI.TradeScreen), "showScreen"));
        Check(PatchProcessor.GetOriginalInstructions(initialize).Any(op => op.LoadsConstant(alphaOrder))
            && Strings._S(alphaOrder, "A-Z") == (chinese ? "按名称" + StatusMark : "A-Z")
            && Strings._S("TradeScreen sort name by class", "By Class") == (chinese ? "按类别" : "By Class"),
            "The native sort labels stopped matching their actual options.");
        var tradeModes = AccessTools.Field(typeof(Qud.UI.TradeScreen), "SortModes");
        object previousTradeModes = tradeModes.GetValue(null);
        try
        {
            string alpha = Strings._S(alphaOrder, "A-Z");
            string category = Strings._S("TradeScreen sort name by class", "By Class");
            tradeModes.SetValue(null, new List<string> { alpha, category });
            var screen = Blank<Qud.UI.TradeScreen>();
            screen.CurrentSortMode = 0;
            string first = screen.GetSortModeDescription();
            screen.CurrentSortMode = 1;
            string second = screen.GetSortModeDescription();
            Check(first.Contains(alpha) && first.Contains(category) && second.Contains(alpha)
                && second.Contains(category) && first != second, "The original trade sort display lost a choice or highlight.");
        }
        finally
        {
            tradeModes.SetValue(null, previousTradeModes);
        }
        Console.WriteLine($"Trade categories: {(chinese ? "zh" : "en")} both filtering modes, original filter keys, rows, colors and sort labels.");
    }

    private static void VerifyItemPickers(bool chinese, GameObject player)
    {
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.ItemPickerWeightPatch") == null)
            return;
        const string category = "PickItem Category Name and Expander";
        const string frame = "=start==keychar=) =expand.expanded= {{K|[{{|=category=}}]}}";
        var pick = AccessTools.Method(typeof(PickItem), nameof(PickItem.ShowPickerInternal));
        var body = PatchProcessor.GetCurrentInstructions(pick);
        var weight = AccessTools.Method(typeof(ItemPickerWeightPatch), "TotalWeight");
        var context = AccessTools.Method(typeof(GameObject), nameof(GameObject.GetListDisplayContext));
        Check(body.Count(op => op.LoadsConstant(category)) == 1 && body.Count(op => op.Calls(weight)) == 1
            && body.Count(op => op.Calls(context)) == 2,
            "The classic picker no longer binds the category, measuring and row display to the original paths.");
        var row = AccessTools.Method(typeof(Qud.UI.PickGameObjectLine), nameof(Qud.UI.PickGameObjectLine.setData));
        Check(PatchProcessor.GetCurrentInstructions(row).Count(op => op.Calls(context)) == 1,
            "The modern item row did not use the original item display context.");
        const string modernCategory = "PickGameObjectLine CategoryExpanderAndName";
        const string modernFrame = "=expand.expanded= =category|color:K=";
        var modernRow = PatchProcessor.GetCurrentInstructions(row);
        var template = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._T), new[] { typeof(string), typeof(string) });
        Check(modernRow.Where((op, index) => op.LoadsConstant(modernCategory) && index + 2 < modernRow.Count
            && modernRow[index + 1].LoadsConstant(modernFrame) && modernRow[index + 2].Calls(template)).Count() == 1,
            "The modern picker lost its original category heading.");
        var inventory = AccessTools.DeclaredMethod(typeof(Qud.UI.InventoryAndEquipmentStatusScreen),
            nameof(Qud.UI.InventoryAndEquipmentStatusScreen.ShowScreen),
            new[] { typeof(GameObject), typeof(Qud.UI.StatusScreensScreen) });
        const string inventorySort = "InventoryAndEquipmentStatusScreen A-Z sort mode name";
        Check(PatchProcessor.GetCurrentInstructions(inventory).Count(op => op.LoadsConstant(inventorySort)) == 1
            && Strings._S(inventorySort, "A-Z") == (chinese ? "按名称" + StatusMark : "A-Z"),
            "The inventory sort name lost the original list item or its language fallback.");
        foreach (bool expanded in new[] { false, true })
        {
            string display = Strings._T(category, frame).SetArgument("start", "{{Y|>}}")
                .SetArgument("keychar", 'b').SetArgument("expand", expanded).SetArgument("category", "Energy Cells").ToString();
            string label = chinese ? "能量电池" : "Energy Cells";
            string expander = expanded ? Strings._S("line expander (expanded)", "[-]") : Strings._S("line expander (collapsed)", "[+]");
            Check(display == "{{Y|>}}b) " + expander + " {{K|[{{|" + label + "}}]}}" + (chinese ? StatusMark : ""),
                "The picker category row lost its shortcut, color or expansion state: " + display);
            foreach (var (raw, translated) in new[] { ("Energy Cells", "能量电池"), ("Fixture category", "Fixture category") })
            {
                string heading = Strings._T(modernCategory, modernFrame).SetArgument("expand", expanded)
                    .SetArgument("category", raw).ToString();
                Check(heading == expander + " {{K|" + (chinese ? translated : raw) + "}}" + (chinese ? StatusMark : ""),
                    "The modern item picker lost an expansion indicator, category name or color: " + heading);
            }
        }
        Console.WriteLine("Inventory display archive: original modern picker category and inventory sort name in both languages.");
        const string stockWeight = "Total weight: {{Y|145 {{y|/}}  90";
        string shownWeight = weight.Invoke(null, new object[] { new StringBuilder(stockWeight), " lbs.}}" }).ToString();
        Check(shownWeight == (chinese ? "总重量：{{Y|145 {{y|/}} 90 磅}}" + StatusMark : stockWeight + " lbs.}}"),
            "The classic picker changed its total-weight display: " + shownWeight);
        var item = new GameObject();
        GC.SuppressFinalize(item);
        item.Physics = new Physics { ParentObject = item, InInventory = player };
        Check(player.GetListDisplayContext(player) == (chinese ? "自身" + StatusMark : "self")
            && item.GetListDisplayContext(player) == (chinese ? "背包中" + StatusMark : "inventory"),
            "The stock picker context did not distinguish self and inventory.");
        var contextCode = PatchProcessor.GetCurrentInstructions(context);
        Check(contextCode.Count(op => op.Calls(AccessTools.Method(typeof(ItemPickerContextPatch), "Location"))) == 5
            && contextCode.Count(op => op.Calls(AccessTools.Method(typeof(ItemPickerContextPatch), "EquippedPart"))) == 1,
            "A built-in location or body-part branch was missed.");
        var priorModes = Qud.UI.PickGameObjectScreen.SortModeDisplayNames;
        const string sortName = "PickGameObjectScreen SortMode az";
        var initialize = AccessTools.AsyncMoveNext(AccessTools.Method(typeof(Qud.UI.PickGameObjectScreen), "showScreen"));
        var setup = PatchProcessor.GetOriginalInstructions(initialize);
        int name = setup.FindIndex(op => op.LoadsConstant(sortName));
        Check(name >= 0 && setup[name + 1].LoadsConstant("A-Z")
            && setup.Skip(name).Take(15).Any(op => op.StoresField(AccessTools.Field(typeof(Qud.UI.PickGameObjectScreen),
                nameof(Qud.UI.PickGameObjectScreen.SortModeDisplayNames)))),
            "The localized name-sort option did not bind the original picker choice list.");
        try
        {
            string alpha = Strings._S(sortName, "A-Z");
            string byClass = Strings._S("PickGameObjectScreen SortMode category", "By Class");
            Qud.UI.PickGameObjectScreen.SortModeDisplayNames = new List<string> { alpha, byClass };
            var screen = Blank<Qud.UI.PickGameObjectScreen>();
            screen.CurrentSortMode = 0;
            string first = screen.GetSortModeDescription();
            screen.CurrentSortMode = 1;
            string second = screen.GetSortModeDescription();
            Check(alpha == (chinese ? "按名称" + StatusMark : "A-Z") && first.Contains(alpha) && first.Contains(byClass)
                && second.Contains(alpha) && second.Contains(byClass) && first != second,
                "The modern picker no longer highlights the two original sorting modes.");
        }
        finally
        {
            Qud.UI.PickGameObjectScreen.SortModeDisplayNames = priorModes;
        }
        Console.WriteLine("Item pickers: both location exits, original category and weight layout, and modern sort choices verified.");
    }

    private sealed class ModFinderClassifier : ObjectFinder.Classifier
    {
        public override string GetDisplayName() => "Everything";
        public override bool Check(GameObject go, ObjectFinder.Context context) => true;
    }

    private static Queue<int> finderChoices;
    private static readonly List<(string Title, string[] Rows)> finderMenus = new();

    private static bool PickFinderOption(string Title, IReadOnlyList<string> Options, bool AllowEscape, ref int __result)
    {
        Check(AllowEscape, "The original filter menu stopped offering escape.");
        finderMenus.Add((Title, Options.ToArray()));
        __result = finderChoices.Dequeue();
        return false;
    }

    private static void VerifyFinderFilterMenu(bool chinese)
    {
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.ObjectFinderFilterDisplayPatch") == null)
            return;
        var hooks = new Harmony("qudzh.verify.finder.filters");
        var finder = new ObjectFinder();
        var everything = new ObjectFinder.FilterRule { classifier = new Everything() };
        var cosmetic = new ObjectFinder.FilterRule { classifier = new Cosmetic(), enabled = false };
        var custom = new ObjectFinder.FilterRule { classifier = new ModFinderClassifier(), show = false };
        var filters = new List<ObjectFinder.FilterRule> { everything, cosmetic, custom };
        AccessTools.Field(typeof(ObjectFinder), "filters").SetValue(finder, filters);
        finderChoices = new Queue<int>(new[] { 0, 1, 1, 2, -1 });
        string Label(string zh, string en) => chinese ? zh + StatusMark : en;
        string Status(ObjectFinder.FilterRule rule, string text)
        {
            using var builder = XRL.World.Text.TextBuilder.Get();
            return XRL.Extensions.AppendColored(builder, rule.stateColor, " [" + text + "]").ToString();
        }
        string show = Label("显示", "Show");
        string hidden = Label("隐藏", "Hide");
        string disabled = Label("已停用", "Disabled");
        string first = Label("所有物件", "Everything");
        string second = Label("装饰物", "Cosmetic");
        string originalFirst = first + Status(everything, show);
        try
        {
            hooks.Patch(AccessTools.Method(typeof(Popup), nameof(Popup.PickOption)),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(PickFinderOption))));
            finder.ConfigFilters();
            Check(finderChoices.Count == 0 && finderMenus.Count == 5 && filters.SequenceEqual(new[] { cosmetic, everything, custom })
                && !everything.enabled && !cosmetic.enabled && !custom.show,
                "The original filter actions did not keep their indices and state.");
            Check(finderMenus[0].Title == Label("选择要修改的筛选规则", "Pick a filter to change")
                && finderMenus[0].Rows.SequenceEqual(new[] { originalFirst, second + Status(cosmetic, disabled), "Everything" + Status(custom, hidden) })
                && finderMenus[1].Title == first && finderMenus[3].Title == second,
                "Filter menu captions lost state colors or renamed a mod classifier: " + string.Join(" / ", finderMenus[0].Rows));
            Check(finderMenus[1].Rows.SequenceEqual(new[] { Label("隐藏物件", "Hide Items"), Label("停用规则", "Ignore Rule"), Label("下移", "Move Down") })
                && finderMenus[3].Rows.SequenceEqual(new[] { Label("显示物件", "Show Items"), Label("隐藏物件", "Hide Items"),
                    Label("上移", "Move Up"), Label("下移", "Move Down") }),
                "Filter submenu translated the wrong stock actions or order.");
        }
        finally
        {
            hooks.UnpatchAll(hooks.Id);
            finderChoices = null;
            finderMenus.Clear();
        }
        Console.WriteLine("Object finder: original two-stage filter menu, action indices, color, rule state and third-party fallback verified.");
    }

    private static void VendorRepairSound(string Clip)
    {
        if (Clip == "Sounds/Misc/sfx_interact_artifact_repair")
            vendorRepairSounds++;
    }

    private static void VerifyVendorRepairAndIdentify(bool chinese, Harmony harmony, GameObject player, GameObject trader,
        LiquidVolume money, LiquidVolume received, Func<string, bool, GameObject> create)
    {
        var legacy = PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(TradeUI), nameof(TradeUI.ShowTradeScreen)));
        const string cantRepair = "XRLUITradeUI Cant Repair";
        const string cantRepairFrame = "=trader.T= =trader.verb:do= not have the skill to repair items.";
        int skillNotice = legacy.FindIndex(op => op.LoadsConstant(cantRepair));
        Check(skillNotice >= 0 && legacy[skillNotice + 1].LoadsConstant(cantRepairFrame)
            && legacy.Skip(skillNotice).Take(90).Any(op => op.Calls(AccessTools.Method(typeof(Popup), nameof(Popup.Show)))),
            "The legacy repair shortcut did not use the checked frame and consumer.");
        string legacyRepair = Strings._T(cantRepair, cantRepairFrame).SetArgument("trader", trader).ToString();
        Check(chinese ? legacyRepair == "{{Y|商贩}}不会修理物品。" + StatusMark
            : legacyRepair.EndsWith("does not have the skill to repair items."), "Wrong legacy repair notice: " + legacyRepair);
        harmony.Patch(AccessTools.Method(typeof(GameObject), nameof(GameObject.PlayWorldOrUISound)),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(VendorRepairSound))) { priority = Priority.First + 1 });

        var novice = create(chinese ? "旅商" : "trader", false);
        string Text(string zh, string en, bool marked = true) => chinese ? zh + (marked ? StatusMark : "") : en;
        int repairCases = 0;
        int identifyCases = 0;
        void StartRepair(int drams, DialogResult result = DialogResult.No, bool exhaustWater = false)
        {
            ResetVendorDisplay(result, beforePayment: exhaustWater ? () => SetVendorWater(money, 0) : null);
            SetVendorWater(money, drams);
            SetVendorWater(received, 8);
            vendorRepairSounds = 0;
            repairCases++;
        }
        void StartIdentify(int drams, DialogResult result = DialogResult.No, bool exhaustWater = false)
        {
            ResetVendorDisplay(result, beforePayment: exhaustWater ? () => SetVendorWater(money, 0) : null);
            SetVendorWater(money, drams);
            SetVendorWater(received, 8);
            identifyCases++;
        }

        foreach (int count in new[] { 1, 2 })
        {
            var item = create(chinese ? "打火机" : "lighter", true);
            item.AddPart(new Stacker { ParentObject = item }, DoRegistration: false);
            item.Count = count;
            item.AddPart(new Commerce { ParentObject = item, Value = 50 }, DoRegistration: false);
            string target = count == 1 ? "这件物品" : "这些物品";
            StartRepair(30);
            TradeUI.DoVendorRepair(item, trader);
            Check(lastPopup == Text(count == 1 ? "这件物品没有损坏！" : "这些物品都没有损坏！",
                count == 1 ? "That item isn't broken!" : "Those items aren't broken!", false)
                && vendor.PromptCount == 0 && player.GetFreeDrams() == 30 && !item.IsBroken(),
                "The existing fault-free notice or repair gate changed: " + lastPopup);
            Check(item.ApplyEffect(new Broken()), "The trader fixture could not acquire the stock Broken effect.");

            StartRepair(30);
            item.SetStringProperty("RepairCost", "M");
            TradeUI.DoVendorRepair(item, trader);
            Check(lastPopup == Text(target + "太复杂，{{Y|商贩}}修不了。",
                (count == 1 ? "This item is" : "These items are") + " too complex for " + trader.t() + " to repair.")
                && vendor.PromptCount == 0 && item.IsBroken(), "Wrong trader repair difficulty wording or gate: " + lastPopup);
            item.SetStringProperty("RepairCost", "RR");
            int cost = Math.Max(5 + (int)(TradeUI.GetValue(item, false) / 25.0), 5) * count;
            Check(cost >= 5 * count, "Stock repaired value no longer scales with the stack.");

            StartRepair(0);
            TradeUI.DoVendorRepair(item, trader);
            string amount = "{{C|" + cost + "}}";
            string quote = Text($"要花 {amount} 特拉姆淡水修理{target}吗？",
                $"You may repair {(count == 1 ? "this" : "those")} for {amount} drams of fresh water.");
            Check(lastPopup == Text($"修理{target}需要 {amount} 特拉姆淡水，你的淡水不够。",
                $"You need {amount} drams of fresh water to repair {(count == 1 ? "that" : "those")}.")
                && vendor.PromptCount == 0 && trader.GetFreeDrams() == 8 && item.IsBroken(),
                "Wrong insufficient-water repair wording or gate: " + lastPopup);

            StartRepair(cost + 1, count == 1 ? DialogResult.No : DialogResult.Cancel);
            TradeUI.DoVendorRepair(item, trader);
            Check(vendor.PromptCount == 1 && vendor.Quote == quote && lastPopup == null && item.IsBroken()
                && item.Count == count && vendorRepairSounds == 0 && player.GetFreeDrams() == cost + 1 && trader.GetFreeDrams() == 8,
                "Declining paid repair changed the original quote, funds, sound or damage: " + vendor.Quote);

            StartRepair(cost + 1, DialogResult.Yes, exhaustWater: true);
            TradeUI.DoVendorRepair(item, trader);
            Check(vendor.PromptCount == 1 && trader.GetFreeDrams() == 8 && vendorRepairSounds == 0 && item.IsBroken(),
                "A payment failure still repaired the item.");

            StartRepair(cost + 1, DialogResult.Yes);
            TradeUI.DoVendorRepair(item, trader);
            Check(vendor.PromptCount == 1 && vendor.Quote == quote && lastPopup == null
                && !item.IsBroken() && item.Count == count && vendorRepairSounds == 1
                && player.GetFreeDrams() == 1 && trader.GetFreeDrams() == 8 + cost,
                "Completed paid repair changed the original amount, stack, damage, sound or message.");
        }

        var sampleField = AccessTools.Field(typeof(Examiner), "Samples");
        var randomSamples = AccessTools.Field(typeof(Examiner), "RandomSamples");
        var previousSamples = sampleField.GetValue(null);
        var previousRandom = randomSamples.GetValue(null);
        var previousUnderstanding = Examiner.UnderstandingTable;
        var previousSeen = XRL.The.Game.BlueprintsSeen;
        try
        {
            const string disguisedKey = "vendor identify fixture unknown";
            const string alternateKey = "vendor identify fixture alternate";
            string disguisedName = chinese ? "{{Y|不明器械}}" : "{{Y|odd device}}";
            string alternateName = chinese ? "{{G|照明器械}}" : "{{G|lighting device}}";
            var unknown = create(chinese ? disguisedName + "〔本轮〕" : disguisedName, false);
            var alternate = create(chinese ? alternateName + "〔本轮〕" : alternateName, false);
            sampleField.SetValue(null, new Dictionary<string, GameObject> { [disguisedKey] = unknown, [alternateKey] = alternate });
            randomSamples.SetValue(null, new Dictionary<string, GameObject>());
            Examiner.ResetGlobals();
            XRL.The.Game.BlueprintsSeen = new HashSet<string>();
            (GameObject Item, Examiner Examine) IdentifySample(string name, int complexity, int difficulty)
            {
                var item = create(name, false);
                var examine = new Examiner { ParentObject = item, Complexity = complexity, Difficulty = difficulty, EpistemicStatus = 0,
                    Unknown = disguisedKey, Alternate = alternateKey, KeepTile = true };
                item.AddPart(examine, DoRegistration: false);
                return (item, examine);
            }

            string lamp = chinese ? "{{C|信号灯}}" : "{{C|signal lamp}}";
            var (item, examiner) = IdentifySample(chinese ? lamp + "〔本轮〕" : lamp, 2, 0);
            StartIdentify(8);
            TradeUI.DoVendorExamine(item, novice);
            Check(lastPopup == Text("旅商不会鉴定古物。", novice.Does("don't", Stripped: true) + " have the skill to identify artifacts.")
                && vendor.PromptCount == 0 && !item.Understood(), "Wrong vendor identification skill failure: " + lastPopup);

            StartIdentify(8);
            var difficulty = new Dystechnia { ParentObject = player };
            player.AddPart(difficulty, DoRegistration: false);
            TradeUI.DoVendorExamine(item, trader);
            Check(lastPopup == Text("你听不懂商贩的解释。", "You can't understand " + Grammar.MakePossessive(trader.t(Stripped: true)) + " explanation.")
                && vendor.PromptCount == 0 && !item.Understood(), "The original Dystechnia failure changed: " + lastPopup);
            player.RemovePart(difficulty);

            StartIdentify(8);
            int beyondMerchant = Tinkering.GetIdentifyLevel(trader) + 1;
            var (highTier, _) = IdentifySample("High complexity vendor fixture", beyondMerchant, 0);
            TradeUI.DoVendorExamine(highTier, trader);
            Check(lastPopup == Text("这件物品太复杂，商贩鉴定不了。", "This item is too complex for " + trader.t(Stripped: true) + " to identify.")
                && vendor.PromptCount == 0 && !highTier.Understood(), "The original vendor complexity failure changed: " + lastPopup);

            StartIdentify(0);
            TradeUI.DoVendorExamine(item, trader);
            Check(lastPopup == Text("鉴定这件物品需要 {{C|3}} 特拉姆淡水，你的淡水不够。",
                "You do not have the required {{C|3}} drams to identify this item.")
                && vendor.PromptCount == 0 && !item.Understood(), "Wrong insufficient-water identify notice: " + lastPopup);

            foreach (var (answer, exhaust) in new[] { (DialogResult.No, false), (DialogResult.Cancel, false), (DialogResult.Yes, true) })
            {
                StartIdentify(8, answer, exhaust);
                TradeUI.DoVendorExamine(item, trader);
                Check(vendor.PromptCount == 1 && vendor.Quote == Text("要花 3 特拉姆淡水鉴定这件物品吗？",
                    "You may identify this for 3 drams of fresh water.")
                    && !item.Understood() && lastPopup == null && trader.GetFreeDrams() == 8, "An unpaid identification changed knowledge or the quote.");
            }

            StartIdentify(8, DialogResult.Yes);
            string enSuccess = trader.Does("identify") + " " + item.the + item.GetDisplayName()
                + " as " + item.an(AsIfKnown: true) + ".";
            TradeUI.DoVendorExamine(item, trader);
            Check(lastPopup == Text("{{Y|商贩}}鉴定出" + disguisedName + "是" + lamp + "。", enSuccess)
                && item.Understood() && examiner.Understanding == examiner.Complexity && item.BlueprintSeen()
                && player.GetFreeDrams() == 5 && trader.GetFreeDrams() == 11,
                "Identification changed the original name transition, knowledge or payment: " + lastPopup);

            StartIdentify(8);
            TradeUI.DoVendorExamine(item, trader);
            Check(lastPopup == Text("你已经认得这件物品了。", "You already understand this item.", false)
                && vendor.PromptCount == 0 && item.Understood(), "The existing already-known notice or state changed: " + lastPopup);

            StartIdentify(8, DialogResult.Yes);
            string partName = chinese ? "{{C|储能模块}}" : "{{C|storage module}}";
            var (partial, partExaminer) = IdentifySample(partName, 2, 1);
            partExaminer.Understanding = 1;
            partExaminer.CheckEpistemicStatus();
            string partialEn = trader.Does("identify") + " " + partial.the + partial.GetDisplayName()
                + " as " + partial.an(AsIfKnown: true) + ".";
            TradeUI.DoVendorExamine(partial, trader);
            Check(lastPopup == Text("{{Y|商贩}}鉴定出" + alternateName + "是" + partName + "。", partialEn)
                && partial.Understood() && vendor.Quote == Text("要花 7 特拉姆淡水鉴定这件物品吗？",
                    "You may identify this for 7 drams of fresh water.")
                && player.GetFreeDrams() == 1 && trader.GetFreeDrams() == 15,
                "Partially known item lost its original alternate name, fee or identify result: " + lastPopup);
        }
        finally
        {
            sampleField.SetValue(null, previousSamples);
            randomSamples.SetValue(null, previousRandom);
            Examiner.UnderstandingTable = previousUnderstanding;
            XRL.The.Game.BlueprintsSeen = previousSeen;
        }
        Console.WriteLine($"Vendor repair and identify: {(chinese ? "zh" : "en")} {repairCases} repair and {identifyCases} identify service scenarios.");
    }

    private sealed class VendorDropVeto : IPart
    {
        public override bool FireEvent(XRL.World.Event E) => E.ID != "CommandRemoveObject" && base.FireEvent(E);
    }

    private static void VerifyTradeSettlement(bool chinese, GameObject player, GameObject trader,
        LiquidVolume money, LiquidVolume received, Func<string, bool, GameObject> create)
    {
        var previousOutput = placeOutput;
        bool previousAssumption = TradeUI.AssumeTradersHaveWater;
        int scenarios = 0;
        string Text(string zh, string en, bool mark = true) => chinese ? zh + (mark ? StatusMark : "") : en;
        string traderName = trader.T(Stripped: true);
        string nothing = Text("没有可交易的物品。", "Nothing to trade.", false);

        void Start(int playerDrams, int traderDrams, DialogResult result = DialogResult.No, int capacity = 100, Action beforePayment = null)
        {
            ResetVendorDisplay(result, beforePayment: beforePayment);
            placeOutput.Clear();
            money.MaxVolume = capacity;
            SetVendorWater(money, playerDrams);
            SetVendorWater(received, traderDrams);
            trader.RemoveIntProperty("TraderCreditExtended");
            scenarios++;
        }

        TradeUI.OfferStatus Offer(int difference, bool force = false, GameObject purchase = null)
        {
            var stock = purchase == null ? new List<TradeEntry>() : new List<TradeEntry> { new TradeEntry(purchase) };
            return TradeUI.PerformOffer(difference, force, trader, TradeUI.TradeScreenMode.Trade,
                new[] { stock, new List<TradeEntry>() }, new[] { purchase == null ? Array.Empty<int>() : new[] { 1 }, Array.Empty<int>() });
        }

        void Popups(params string[] expected)
            => Check(placeOutput.Select(row => row.Text).SequenceEqual(expected),
                "Trade settlement used the wrong popup sequence: " + string.Join(" / ", placeOutput.Select(row => row.Text)));

        void Quote(string expected, int count = 1)
            => Check(vendor.PromptCount == count && vendor.Quote == expected, "Wrong trade settlement confirmation: " + vendor.Quote);

        void Balances(int buyer, int seller, int debt = 0)
            => Check(player.GetFreeDrams() == buyer && trader.GetFreeDrams() == seller && trader.GetIntProperty("TraderCreditExtended") == debt,
                $"Unexpected trade balances or debt: {player.GetFreeDrams()} / {trader.GetFreeDrams()} / {trader.GetIntProperty("TraderCreditExtended")}.");

        try
        {
            placeOutput = new List<(string Channel, string Text)>();
            TradeUI.AssumeTradersHaveWater = false;
            Start(0, 8);
            Check(Offer(1) == TradeUI.OfferStatus.NEXT && vendor.PromptCount == 0, "An unaffordable offer did not return to trading.");
            Popups(Text("你拿不出 1 特拉姆淡水补足差额！", "You don't have 1 dram of fresh water to even up the trade!", false));
            Balances(0, 8);

            Start(5, 8);
            Check(Offer(1) == TradeUI.OfferStatus.NEXT, "Declining the buyer's quote committed the trade.");
            Quote(Text("你还得补付 1 特拉姆淡水。要继续交易吗？", "You'll have to pony up 1 dram of fresh water to even up the trade. Agreed?"));
            Popups();
            Balances(5, 8);

            Start(5, 8);
            Check(Offer(3, force: true) == TradeUI.OfferStatus.TOP, "The original forced offer did not complete.");
            Popups(Text("你补付了 3 特拉姆淡水。", "You pony up 3 drams of fresh water to even up the trade"), nothing);
            Balances(2, 11);

            Start(1, 8);
            Check(Offer(3, force: true) == TradeUI.OfferStatus.TOP, "The stock partially paid offer did not complete.");
            Popups(Text("你补付了 1 特拉姆淡水，还欠商贩 2 特拉姆。",
                $"You pony up 1 dram of fresh water, and now owe {trader.t(Stripped: true)} 2 drams."), nothing);
            Balances(0, 11, debt: 2);

            Start(0, 8);
            Check(Offer(1, force: true) == TradeUI.OfferStatus.TOP, "The stock full-credit offer did not complete.");
            Popups(Text("你现在欠商贩 1 特拉姆淡水。",
                $"You now owe {trader.t(Stripped: true)} 1 dram of fresh water."), nothing);
            Balances(0, 9, debt: 1);

            Start(5, 8);
            Check(Offer(-1) == TradeUI.OfferStatus.NEXT, "Declining the seller's quote committed the trade.");
            Quote(Text("商贩需要补付 1 特拉姆淡水。要继续交易吗？",
                $"{traderName} will have to pony up 1 dram of fresh water to even up the trade. Agreed?"));
            Popups();
            Balances(5, 8);

            Start(5, 8);
            Check(Offer(-3, force: true) == TradeUI.OfferStatus.TOP, "The stock forced seller transfer did not complete.");
            Popups(Text("商贩补付了 3 特拉姆淡水。",
                trader.Does("pony", Stripped: true) + " up 3 drams of fresh water to even up the trade."), nothing);
            Balances(8, 5);

            Start(5, 1);
            Check(Offer(-3) == TradeUI.OfferStatus.NEXT, "Declining a merchant shortfall committed the trade.");
            Quote(Text("商贩拿不出 3 特拉姆淡水补足差额。仍要完成交易吗？",
                trader.Does("don't", Stripped: true) + " have 3 drams of fresh water to even up the trade! Do you want to complete the trade anyway?"));
            Popups();
            Balances(5, 1);

            Start(5, 1);
            Check(Offer(-3, force: true) == TradeUI.OfferStatus.TOP, "The stock forced merchant shortfall did not complete.");
            Popups(Text("商贩拿不出 3 特拉姆淡水补足差额！",
                trader.Does("don't", Stripped: true) + " have 3 drams of fresh water to even up the trade!"), nothing);
            Balances(8, 0);

            Start(5, 8, DialogResult.Yes, capacity: 6, beforePayment: () =>
            {
                if (vendor.PromptCount == 2)
                    vendor.Outcome = DialogResult.No;
            });
            Check(Offer(-3) == TradeUI.OfferStatus.NEXT, "Declining insufficient container capacity committed the trade.");
            Quote(Text("你的容器装不下那么多淡水。要按能装下的 1 特拉姆完成交易吗？",
                "You don't have enough water containers to carry that many drams! Do you want to complete the trade for the 1 dram you can store?"), 2);
            Popups();
            Balances(5, 8);

            Start(5, 8, capacity: 7);
            Check(Offer(-3, force: true) == TradeUI.OfferStatus.TOP, "The original forced capacity case did not complete.");
            Popups(Text("商贩补付了 3 特拉姆淡水。",
                    trader.Does("pony", Stripped: true) + " up 3 drams of fresh water to even up the trade."),
                Text("你的容器装不下那么多淡水，只能再装 2 特拉姆。",
                    "You don't have enough water containers to carry that many drams! You can store 2 drams."), nothing);
            Balances(7, 5);

            Start(5, 8);
            Check(Offer(0) == TradeUI.OfferStatus.TOP && vendor.PromptCount == 0, "The empty offer changed its original return status.");
            Popups(nothing);

            trader.RegisterPartEvent(trader.Inventory, "CommandRemoveObject");
            trader.RegisterPartEvent(trader.Inventory, "PerformDrop");
            player.RegisterPartEvent(player.Inventory, "CommandTakeObject");
            player.RegisterPartEvent(player.Inventory, "PerformTake");
            var item = create(chinese ? "{{C|工具}}" : "{{C|tool}}", false);
            item.AddPart(item.Physics, DoRegistration: false);
            trader.Inventory.Objects.Add(item);
            item.Physics.InInventory = trader;
            Start(5, 8, DialogResult.Yes);
            Check(Offer(3, purchase: item) == TradeUI.OfferStatus.TOP && item.InInventory == player
                && player.Inventory.Objects.Contains(item) && !trader.Inventory.Objects.Contains(item),
                "The original successful trade did not move the selected item.");
            Popups(Text("交易完成！", "Trade complete!", false));
            Balances(2, 11);

            var refused = create(chinese ? "{{C|零件}}〔本轮〕" : "{{C|spare part}}", false);
            trader.Inventory.Objects.Add(refused);
            refused.Physics.InInventory = trader;
            var veto = new VendorDropVeto { ParentObject = trader };
            trader.AddPart(veto, DoRegistration: false);
            trader.UnregisterPartEvent(trader.Inventory, "CommandRemoveObject");
            trader.RegisterPartEvent(veto, "CommandRemoveObject");
            Start(5, 8);
            Check(Offer(0, purchase: refused) == TradeUI.OfferStatus.REFRESH && refused.InInventory == trader
                && stepOutput.Single().Message == Text("交易未能完成。商贩无法放下{{C|零件}}。",
                    "Trade could not be completed, " + trader.t(Stripped: true) + " couldn't drop object: {{C|spare part}}"),
                "The original refusal did not render or retain the item: " + stepOutput.FirstOrDefault().Message);
            Balances(5, 8);
        }
        finally
        {
            placeOutput = previousOutput;
            TradeUI.AssumeTradersHaveWater = previousAssumption;
        }
        Console.WriteLine($"Trade settlement: {(chinese ? "zh" : "en")} {scenarios} stock scenarios with original balances and results.");
    }

    private static void VerifyVendorTrade(bool chinese, Harmony harmony, GameObject player, Func<string, bool, GameObject> create)
    {
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.VendorActionDisplayPatch");
        if (patch == null)
            return;
        VerifyTradeCategoryDisplay(chinese, harmony);
        VerifyItemPickers(chinese, player);
        VerifyFinderFilterMenu(chinese);
        var show = AccessTools.Method(typeof(TradeUI), nameof(TradeUI.ShowVendorActions));
        var il = PatchProcessor.GetCurrentInstructions(show);
        foreach (string adapter in new[] { "MenuTitle", "MenuOptions" })
            Check(il.Count(op => op.Calls(AccessTools.Method(patch, adapter))) == 1, "Wrong vendor menu display binding " + adapter);
        var legacy = AccessTools.Method(typeof(TradeUI), nameof(TradeUI.ShowTradeScreen));
        const string noSkillContext = "XRLUITradeUI Cant Recharge";
        const string noSkillFrame = "=trader.T= =trader.verb:do= not have the skill to recharge items.";
        var legacyCode = PatchProcessor.GetOriginalInstructions(legacy);
        int noSkill = legacyCode.FindIndex(op => op.LoadsConstant(noSkillContext));
        Check(noSkill >= 0 && legacyCode[noSkill + 1].LoadsConstant(noSkillFrame)
            && legacyCode.Skip(noSkill).Take(90).Any(op => op.Calls(AccessTools.Method(typeof(Popup), nameof(Popup.Show)))),
            "The older vendor shortcut no longer uses the checked string and output.");
        var modernDelegates = AccessTools.GetDeclaredMethods(typeof(Qud.UI.TradeLine))
            .Concat(AccessTools.InnerTypes(typeof(Qud.UI.TradeLine)).SelectMany(AccessTools.GetDeclaredMethods))
            .Where(m => m.Name.Contains("<HandleVendor")).ToArray();
        foreach (var (shortcut, service) in new[] {
            (nameof(Qud.UI.TradeLine.HandleVendorRecharge), nameof(TradeUI.DoVendorRecharge)),
            (nameof(Qud.UI.TradeLine.HandleVendorRepair), nameof(TradeUI.DoVendorRepair)),
            (nameof(Qud.UI.TradeLine.HandleVendorExamine), nameof(TradeUI.DoVendorExamine)),
        })
        {
            var target = AccessTools.Method(typeof(TradeUI), service);
            Check(AccessTools.AsyncMoveNext(AccessTools.Method(typeof(Qud.UI.TradeLine), shortcut)) != null
                && modernDelegates.Where(method => method.Name.Contains(shortcut)).Any(method =>
                    PatchProcessor.GetOriginalInstructions(method).Any(op => op.Calls(target))),
                "The modern trade shortcut was not traced to its stock service: " + shortcut);
        }

        void Prefix(Type type, string method, string probe)
            => harmony.Patch(AccessTools.Method(type, method), prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), probe))
                { priority = Priority.First });
        Prefix(typeof(Popup), nameof(Popup.ShowYesNo), nameof(VendorConfirm));
        Prefix(typeof(Popup), nameof(Popup.PickOption), nameof(VendorPick));
        Prefix(typeof(SoundManager), nameof(SoundManager.PlaySound), nameof(VendorSound));
        harmony.Patch(AccessTools.Method(typeof(MetricsManager), nameof(MetricsManager.LogError), new[] { typeof(string) }),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(VendorStockDiagnostic))));
        vendorStockStackDiagnostics = 0;

        var liquidRegistry = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        var previousLiquids = liquidRegistry.GetValue(null);
        bool previousSound = Options.Sound;
        var trader = create(chinese ? "{{Y|商贩}}〔本轮〕" : "{{Y|merchant}}", false);
        var traderSkill = new Tinkering_Tinker1 { ParentObject = trader };
        var waterBlueprint = Blank<LiquidBlueprint>();
        waterBlueprint.DisplayName = "water";
        waterBlueprint.Colors = "bB";
        var water = new BaseLiquid { ID = "water", Blueprint = waterBlueprint };
        var playerWater = create("Player vendor fixture waterskin", false);
        var vendorWater = create("Merchant vendor fixture waterskin", false);
        var label = chinese ? "{{C|化学电池}}" : "{{C|chemical cell}}";
        var battery = create(label, false);
        var energy = new EnergyCell { ParentObject = battery, RechargeBit = 'R', RechargeValue = 100, MaxCharge = 1500 };
        battery.AddPart(energy, DoRegistration: false);
        trader.AddPart(new Inventory { ParentObject = trader }, DoRegistration: false);

        LiquidVolume BodyWater(GameObject bag, GameObject actor)
        {
            var volume = new LiquidVolume { ParentObject = bag, MaxVolume = 100, AutoCollectLiquidType = "water" };
            bag.AddPart(volume, DoRegistration: false);
            actor.Inventory.Objects.Add(bag);
            bag.Physics.InInventory = actor;
            return volume;
        }

        int samples = 0;
        void Start(DialogResult outcome = DialogResult.No, int menu = -1, Action beforePayment = null)
        {
            ResetVendorDisplay(outcome, menu, beforePayment);
            samples++;
        }
        string Trace(string zh, string en, bool marked = true) => chinese ? zh + (marked ? StatusMark : "") : en;

        try
        {
            liquidRegistry.SetValue(null, new StringMap<BaseLiquid> { ["water"] = water });
            Options.Sound = true;
            var money = BodyWater(playerWater, player);
            var received = BodyWater(vendorWater, trader);
            SetVendorWater(money, 0);
            SetVendorWater(received, 8);
            Check(player.GetFreeDrams() == 0 && trader.GetFreeDrams() == 8, "Original vendor water inventory fixture could not be read.");
            string noSkillText = Strings._T(noSkillContext, noSkillFrame).SetArgument("trader", trader).ToString();
            Check(chinese ? noSkillText == "{{Y|商贩}}不会给物品充能。" + StatusMark
                : noSkillText.EndsWith("does not have the skill to recharge items."), "Wrong legacy vendor shortcut warning: " + noSkillText);

            Start();
            Check(!TradeUI.DoVendorRecharge(create("Non-rechargeable vendor fixture", false), trader) && vendor.PromptCount == 0
                && lastPopup == Trace("这件物品里没有电池或可充能的电容器。", "That item has no cell or rechargeable capacitor in it.", false),
                "Wrong original vendor no-cell warning: " + lastPopup);
            Start();
            energy.IsRechargeable = false;
            Check(!TradeUI.DoVendorRecharge(battery, trader) && vendor.PromptCount == 0
                && lastPopup == Trace("那件物品无法以此方式充能。", "That item cannot be recharged this way.", false),
                "Wrong original incompatible-cell warning: " + lastPopup);
            Start();
            energy.IsRechargeable = true;
            energy.Charge = energy.MaxCharge;
            if (chinese)
                battery.Render.DisplayName = label + "〔本轮〕";
            battery.ResetNameCache();
            Check(!TradeUI.DoVendorRecharge(battery, trader) && vendor.PromptCount == 0
                && (chinese ? lastPopup == label + "已经充满电！" + StatusMark : lastPopup.EndsWith(" is fully charged!")),
                "Wrong original fully charged warning: " + lastPopup);
            battery.Render.DisplayName = label;
            battery.ResetNameCache();

            battery.Stacker = new Stacker { ParentObject = battery };
            foreach (int count in new[] { 1, 2 })
            {
                battery.Count = count;
                int demand = count == 1 ? 1 : 3;
                energy.Charge = count == 1 ? 1150 : 0;
                string target = count == 1 ? "这件物品" : "这叠物品中的一件";
                string glyph = "{{C|" + demand + "}}";
                string cardinal = "{{C|" + Grammar.Cardinal(demand) + "}}";
                string unit = demand == 1 ? "dram" : "drams";
                string originalTarget = (battery.IsPlural ? "one of " : "") + battery.indicativeDistal;
                int before = energy.Charge;
                Start();
                Check(!TradeUI.DoVendorRecharge(battery, trader) && lastPopup == Trace($"给{target}充能需要 {glyph} 特拉姆淡水。",
                    $"You need {cardinal} {unit} of fresh water to charge {originalTarget}.")
                    && vendor.PromptCount == 0 && trader.GetFreeDrams() == 8 && energy.Charge == before && vendor.SoundCount == 0,
                    "Wrong no-water vendor recharge branch: " + lastPopup);
                Start(count == 1 ? DialogResult.No : DialogResult.Cancel);
                SetVendorWater(money, 5);
                Check(!TradeUI.DoVendorRecharge(battery, trader) && vendor.PromptCount == 1 && vendor.Quote == Trace(
                    $"要花 {glyph} 特拉姆淡水，为{target}充能吗？", $"You may recharge {originalTarget} for {cardinal} {unit} of fresh water.")
                    && energy.Charge == before && battery.Count == count && player.GetFreeDrams() == 5
                    && trader.GetFreeDrams() == 8 && lastPopup == null && vendor.SoundCount == 0,
                    "Wrong vendor quote or cancel behavior: " + vendor.Quote);
                SetVendorWater(money, 0);
            }
            Check(vendorStockStackDiagnostics == (chinese ? 0 : 2),
                "The original English stock diagnostic count changed for a stack of singular items.");

            Start(DialogResult.Yes, beforePayment: () => SetVendorWater(money, 0));
            battery.Count = 1;
            energy.Charge = 0;
            SetVendorWater(money, 5);
            Check(!TradeUI.DoVendorRecharge(battery, trader) && vendor.PromptCount == 1 && energy.Charge == 0
                && trader.GetFreeDrams() == 8 && vendor.SoundCount == 0, "The original vendor service charged an unpaid item.");

            Start(DialogResult.Yes);
            SetVendorWater(money, 5);
            Check(TradeUI.DoVendorRecharge(battery, trader) && vendor.PromptCount == 1 && energy.Charge == 1500
                && player.GetFreeDrams() == 2 && trader.GetFreeDrams() == 11 && vendor.SoundCount == 1 && lastPopup == null,
                "The original vendor payments, charge, sound or result changed.");

            Start(DialogResult.Yes);
            SetVendorWater(money, 5);
            var host = create(chinese ? "便携仪器" : "portable device", false);
            host.AddPart(new EnergyCellSocket { ParentObject = host, Cell = battery }, DoRegistration: false);
            energy.Charge = 1250;
            Check(TradeUI.DoVendorRecharge(host, trader) && vendor.PromptCount == 1 && energy.Charge == 1500
                && player.GetFreeDrams() == 4 && trader.GetFreeDrams() == 12 && vendor.SoundCount == 1,
                "The merchant did not use the original installed-cell path.");

            string Label(string zh, string en) => Trace(zh, en);
            void Menu(params (string Display, char Key)[] expected)
                => Check(vendor.Title == Label("选择一项操作", "select an action")
                    && vendor.Options.SequenceEqual(expected.Select(row => row.Display))
                    && vendor.Keys.SequenceEqual(expected.Select(row => row.Key)),
                    "Vendor menu choices, order or hotkeys changed: " + string.Join(",", vendor.Options ?? Array.Empty<string>()));
            var look = (Label("查看", "Look"), 'l');
            var add = (Label("加入交易", "Add to trade"), 't');
            var charge = (Label("充能", "Recharge"), 'c');
            Start();
            energy.Charge = 0;
            Check(TradeUI.ShowVendorActions(battery, trader) == null, "Canceling vendor menu returned a service.");
            Menu(look);
            Start(DialogResult.Yes, menu: 1);
            trader.AddPart(traderSkill, DoRegistration: false);
            Check(TradeUI.ShowVendorActions(battery, trader) == "Recharge", "The localized vendor menu changed its recharge command.");
            Menu(look, charge);
            Check(energy.Charge == 1500 && player.GetFreeDrams() == 1 && trader.GetFreeDrams() == 15
                && vendor.PromptCount == 1 && vendor.SoundCount == 1, "The menu did not dispatch the original paid service.");
            Start(menu: 1);
            energy.Charge = 0;
            Check(TradeUI.ShowVendorActions(battery, trader, IncludeModernTradeOptions: true) == "Add to trade" && vendor.PromptCount == 0,
                "The translated modern menu changed its add-to-trade return value.");
            Menu(look, add, charge);
            Start();
            energy.Charge = energy.MaxCharge;
            TradeUI.ShowVendorActions(battery, trader, IncludeModernTradeOptions: true);
            Menu(look, add);

            Start();
            trader.AddPart(new Tinkering_GadgetInspector { ParentObject = trader }, DoRegistration: false);
            var unidentified = create(chinese ? "未知设备" : "unknown device", false);
            unidentified.AddPart(new Examiner { ParentObject = unidentified, Complexity = 2, EpistemicStatus = 0,
                KeepTile = true, Unknown = null, Alternate = null }, DoRegistration: false);
            TradeUI.ShowVendorActions(unidentified, trader);
            Menu(look, (Label("鉴定", "Identify"), 'i'));
            Start();
            trader.AddPart(new Tinkering_Repair { ParentObject = trader }, DoRegistration: false);
            var broken = create(chinese ? "损坏设备" : "broken device", true);
            Check(broken.ApplyEffect(new Broken()), "The vendor repair fixture did not become broken.");
            TradeUI.ShowVendorActions(broken, trader);
            Menu(look, (Label("修理", "Repair"), 'r'));
            Start();
            trader.SetIntProperty("Librarian", 1);
            var book = create(chinese ? "书" : "book", false);
            book.AddPart(new Book { ParentObject = book }, DoRegistration: false);
            TradeUI.ShowVendorActions(book, trader);
            Menu(look, (Label("阅读", "Read"), 'b'));

            Start(DialogResult.Yes);
            SetVendorWater(money, 5);
            var stacked = create(chinese ? "矿物电池" : "mineral cell", false);
            stacked.AddPart(stacked.Physics, DoRegistration: false);
            stacked.AddPart(new Stacker { ParentObject = stacked }, DoRegistration: false);
            var stackedCell = new EnergyCell { ParentObject = stacked, MaxCharge = 1500, Charge = 0 };
            stacked.AddPart(stackedCell, DoRegistration: false);
            stacked.Count = 2;
            player.Inventory.Objects.Add(stacked);
            stacked.Physics.InInventory = player;
            Check(TradeUI.DoVendorRecharge(stacked, trader) && stacked.Count == 1 && stackedCell.Charge == 1500
                && player.Inventory.Objects.Any(obj => obj != stacked && obj.Blueprint == stacked.Blueprint
                    && obj.Count == 1 && obj.GetPart<EnergyCell>()?.Charge == 0)
                && player.GetFreeDrams() == 2 && trader.GetFreeDrams() == 18 && vendor.SoundCount == 1,
                "The original recharge did not split and charge exactly one cell.");

            Console.WriteLine($"Vendor trade: {(chinese ? "zh" : "en")} {samples} original service and menu scenarios.");
            // The stock English repair comparison builds one side without color.
            if (!chinese)
            {
                trader.Render.DisplayName = "merchant";
                trader.ResetNameCache();
            }
            VerifyVendorRepairAndIdentify(chinese, harmony, player, trader, money, received, create);
            VerifyTradeSettlement(chinese, player, trader, money, received, create);
        }
        finally
        {
            Options.Sound = previousSound;
            player.Inventory.Objects.Remove(playerWater);
            liquidRegistry.SetValue(null, previousLiquids);
        }
    }
}
