using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Language;
using XRL.UI;
using XRL.UI.Framework;
using XRL.World;
using XRL.World.Effects;
using XRL.Liquids;
using XRL.World.Parts;
using XRL.World.Parts.Skill;

internal static partial class QuestPreviewProbe
{
    private static (DialogResult Outcome, string Quote, Action BeforePayment, int PromptCount, int MenuAnswer,
        string Title, string[] Options, char[] Keys, int SoundCount) vendor;
    private static int vendorStockStackDiagnostics;

    private static bool VendorStockDiagnostic(string Message)
    {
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
        Console.WriteLine($"Trade categories: {(chinese ? "zh" : "en")} both filtering modes, original filter keys, rows, colors and sort labels.");
    }

    private static void VerifyVendorTrade(bool chinese, Harmony harmony, GameObject player, Func<string, bool, GameObject> create)
    {
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.VendorActionDisplayPatch");
        if (patch == null)
            return;
        VerifyTradeCategoryDisplay(chinese, harmony);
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
        var rechargeMethod = AccessTools.Method(typeof(TradeUI), nameof(TradeUI.DoVendorRecharge));
        var modern = AccessTools.Method(typeof(Qud.UI.TradeLine), nameof(Qud.UI.TradeLine.HandleVendorRecharge));
        var modernState = AccessTools.AsyncMoveNext(modern);
        var modernDelegates = AccessTools.GetDeclaredMethods(typeof(Qud.UI.TradeLine))
            .Concat(AccessTools.InnerTypes(typeof(Qud.UI.TradeLine)).SelectMany(AccessTools.GetDeclaredMethods))
            .Where(m => m.Name.Contains("HandleVendorRecharge"));
        Check(modernState != null && modernDelegates.Any(method =>
            PatchProcessor.GetOriginalInstructions(method).Any(op => op.Calls(rechargeMethod))),
            "The modern trade shortcut was not traced to the same recharge method.");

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

        void Water(LiquidVolume volume, int drams)
        {
            volume.Volume = drams;
            volume.Primary = "water";
            volume.ComponentLiquids = new Dictionary<string, int> { ["water"] = 1000 };
        }

        int samples = 0;
        void Start(DialogResult outcome = DialogResult.No, int menu = -1, Action beforePayment = null)
        {
            vendor = (outcome, null, beforePayment, 0, menu, null, null, null, 0);
            lastPopup = null;
            stepOutput.Clear();
            samples++;
        }
        string Trace(string zh, string en, bool marked = true) => chinese ? zh + (marked ? StatusMark : "") : en;

        try
        {
            liquidRegistry.SetValue(null, new StringMap<BaseLiquid> { ["water"] = water });
            Options.Sound = true;
            var money = BodyWater(playerWater, player);
            var received = BodyWater(vendorWater, trader);
            Water(money, 0);
            Water(received, 8);
            Check(player.GetFreeDrams() == 0 && trader.GetFreeDrams() == 8, "Original vendor water inventory fixture could not be read.");
            string noSkillText = Strings._T(noSkillContext, noSkillFrame).SetArgument("trader", trader).ToString();
            Check(chinese ? noSkillText == "{{Y|商贩}}不会给物品充能。" + StatusMark
                : noSkillText.EndsWith("does not have the skill to recharge items."), "Wrong legacy vendor shortcut warning: " + noSkillText);

            Start();
            Check(!TradeUI.DoVendorRecharge(create("Non-rechargeable vendor fixture", false), trader) && vendor.PromptCount == 0
                && lastPopup == Trace("那件物品里没有电池或可充能的电容器。", "That item has no cell or rechargeable capacitor in it.", false),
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
                Water(money, 5);
                Check(!TradeUI.DoVendorRecharge(battery, trader) && vendor.PromptCount == 1 && vendor.Quote == Trace(
                    $"要花 {glyph} 特拉姆淡水，为{target}充能吗？", $"You may recharge {originalTarget} for {cardinal} {unit} of fresh water.")
                    && energy.Charge == before && battery.Count == count && player.GetFreeDrams() == 5
                    && trader.GetFreeDrams() == 8 && lastPopup == null && vendor.SoundCount == 0,
                    "Wrong vendor quote or cancel behavior: " + vendor.Quote);
                Water(money, 0);
            }
            Check(vendorStockStackDiagnostics == (chinese ? 0 : 2),
                "The original English stock diagnostic count changed for a stack of singular items.");

            Start(DialogResult.Yes, beforePayment: () => Water(money, 0));
            battery.Count = 1;
            energy.Charge = 0;
            Water(money, 5);
            Check(!TradeUI.DoVendorRecharge(battery, trader) && vendor.PromptCount == 1 && energy.Charge == 0
                && trader.GetFreeDrams() == 8 && vendor.SoundCount == 0, "The original vendor service charged an unpaid item.");

            Start(DialogResult.Yes);
            Water(money, 5);
            Check(TradeUI.DoVendorRecharge(battery, trader) && vendor.PromptCount == 1 && energy.Charge == 1500
                && player.GetFreeDrams() == 2 && trader.GetFreeDrams() == 11 && vendor.SoundCount == 1 && lastPopup == null,
                "The original vendor payments, charge, sound or result changed.");

            Start(DialogResult.Yes);
            Water(money, 5);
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
            Water(money, 5);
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
        }
        finally
        {
            Options.Sound = previousSound;
            player.Inventory.Objects.Remove(playerWater);
            liquidRegistry.SetValue(null, previousLiquids);
        }
    }
}
