using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using CreatureNoticeText = HallelujahJeff.QudZhWorkshopProbe.CreatureNoticeText;
using XRL.Core;
using XRL.Language;
using XRL.Messages;
using XRL.UI;
using XRL.World;
using XRL.World.Capabilities;
using XRL.World.Parts;
using XRL.World.Parts.Skill;
using XRL.World.Skills;
using XRL.World.Tinkering;

internal static partial class QuestPreviewProbe
{
    private static bool tinkeringUsesNativeEmit;
    private static string tinkeringEnergyType;
    private static int tinkeringOutputBeforeEnergy;
    private static (string Gate, string Progress, int? Bits, int? Offered, int Energy, string PickerTitle,
        GameObject Picked, GameObject[] Menu) tinkering;

    private sealed class TinkerLearningFixture : IPart
    {
        public override bool WantEvent(int ID, int cascade)
            => ID == GetTinkeringBonusEvent.ID || base.WantEvent(ID, cascade);

        public override bool HandleEvent(GetTinkeringBonusEvent E)
        {
            if (E.Type == "ReverseEngineer")
                E.Bonus += 85;
            return base.HandleEvent(E);
        }
    }

    private static bool TinkerStasis(ref bool __result)
    {
        __result = tinkering.Gate == "stasis";
        return false;
    }

    private static bool TinkerHands(ref bool __result)
    {
        __result = tinkering.Gate != "hands";
        return false;
    }

    private static bool TinkerHostiles(ref bool __result)
    {
        __result = tinkering.Gate == "hostiles";
        return false;
    }

    private static bool TinkerGlobalOptions(string Name, bool Default, ref bool __result)
    {
        if (Name != "IncludeModBitsInItemBits")
            return true;
        __result = Default;
        return false;
    }

    private static bool TinkerProgress(string description, bool waitForUiUpdate)
    {
        Check(!waitForUiUpdate, "The original disassembly loading policy changed.");
        tinkering.Progress = description;
        return false;
    }

    private static bool TinkerLogWithColor(string Message, char Color, bool Capitalize)
    {
        Check(Color is ' ' or 'y' && Capitalize, "The original disassembly log color or capitalization changed.");
        lastStepLogColor = Color.ToString();
        stepOutput.Add(("log", Message, Capitalize));
        return false;
    }

    private static void TinkerEnergy(int Amount, string Type)
    {
        Check(Amount == 1000 && Type is "Skill Tinkering Disassemble" or "Skill Tinkering Recharge"
            or "Skill Tinkering Data Disk Build" or "Skill Tinkering Build" or "Skill Tinkering Mod", "Tinkering energy cost changed.");
        tinkering.Energy++;
        tinkeringEnergyType = Type;
        tinkeringOutputBeforeEnergy = lastPopup != null ? 1 : stepOutput.Count;
    }

    private static bool TinkerAskBits(string Message, string Sound, string RestrictChars,
        int Start, int Min, int Max, ref int? __result)
    {
        Check(Start == Max && Min == 0 && RestrictChars == "" && Sound == "Sounds/UI/ui_notification",
            "The original recharge prompt changed its limits, default value or sound.");
        tinkering.Offered = Start;
        repair.Prompt = Message;
        __result = tinkering.Bits;
        return false;
    }

    private static bool TinkerPickItem(string Title, IList<GameObject> Objects, bool AllowEscape, bool ShowContext,
        ref GameObject __result)
    {
        Check(AllowEscape && ShowContext, "Stock recharge selection lost escape or context.");
        tinkering.PickerTitle = Title;
        tinkering.Menu = Objects.ToArray();
        __result = tinkering.Picked;
        return false;
    }

    private static (int Choice, string Title, string[] Options, char[] Keys, string ColorTitle, string Preview, string Used, string Applied) makersMark;
    private static string constructionLoading;

    private static bool EnableMakerFixture(string Name, ref bool __result)
    {
        if (Name != "DynamicMakersMarks")
            return true;
        __result = true;
        return false;
    }

    private static bool MakerEligible(ref bool __result) { __result = true; return false; }
    private static bool MakerGlyphs(ref List<string> __result) { __result = new List<string> { "◇", "○" }; return false; }

    private static bool PickMakerMark(string Title, IReadOnlyList<string> Options, IReadOnlyList<char> Hotkeys, ref int __result)
    {
        makersMark.Title = Title;
        makersMark.Options = Options.ToArray();
        makersMark.Keys = Hotkeys.ToArray();
        __result = makersMark.Choice;
        return false;
    }

    private static bool PickMakerColor(string Title, string previewContent, bool includeNone, bool includePatterns,
        bool allowBackground, ref string __result)
    {
        Check(!includeNone && !includePatterns && !allowBackground, "The stock mark color restrictions changed.");
        makersMark.ColorTitle = Title;
        makersMark.Preview = previewContent;
        __result = "C";
        return false;
    }

    private static bool UseMakerMark(string Mark) { makersMark.Used = Mark; return false; }

    private static bool ApplyMakerMark(string CrafterMark, string MarkColor, ref bool __result)
    {
        makersMark.Applied = CrafterMark + MarkColor;
        __result = true;
        return false;
    }

    private static bool CraftingLoad(string description, Action work)
    {
        Check(work.Method.Name == nameof(BitType.Init), "Tinkering loading lost its original initializer.");
        constructionLoading = description;
        return false;
    }

    private static void VerifyCraftingSetup(bool chinese, GameObject player, GameObject item)
    {
        var fixture = new Harmony("qud.zh.makers-mark-fixture");
        void Bind(Type type, string method, string probe) => fixture.Patch(AccessTools.Method(type, method),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), probe)) { priority = Priority.First });
        var game = XRL.The.Game;
        var before = (game.BooleanGameState, game.StringGameState);
        var bitTypes = AccessTools.Field(typeof(BitType), "_BitTypes");
        object bits = bitTypes.GetValue(null);
        string Text(string zh, string en) => chinese ? zh + StatusMark : en;
        try
        {
            game.BooleanGameState = new Dictionary<string, bool>();
            game.StringGameState = new Dictionary<string, string>();
            Bind(typeof(XRL.GlobalConfig), nameof(XRL.GlobalConfig.GetBoolSetting), nameof(EnableMakerFixture));
            Bind(typeof(TriggersMakersMarkCreationEvent), nameof(TriggersMakersMarkCreationEvent.Check), nameof(MakerEligible));
            Bind(typeof(MakersMark), nameof(MakersMark.GetUsable), nameof(MakerGlyphs));
            Bind(typeof(MakersMark), nameof(MakersMark.RecordUsage), nameof(UseMakerMark));
            Bind(typeof(MakersMark), nameof(MakersMark.AddCrafter), nameof(ApplyMakerMark));
            Bind(typeof(Popup), nameof(Popup.PickOption), nameof(PickMakerMark));
            Bind(typeof(Popup), nameof(Popup.ShowColorPicker), nameof(PickMakerColor));
            item.AddPart(new Description { ParentObject = item }, DoRegistration: false);
            foreach (int choice in new[] { 0, 2 })
            {
                makersMark = default;
                makersMark.Choice = choice;
                game.BooleanGameState.Clear();
                game.StringGameState.Clear();
                TinkeringHelpers.CheckMakersMark(item, player);
                Check(makersMark.Title == Text("选择你的工匠印记。", "Select your maker's mark.")
                    && makersMark.Options.SequenceEqual(new[] { Text("不使用印记", "none"), "◇", "○" })
                    && makersMark.Keys.SequenceEqual(new[] { 'a', 'b', 'c' }) && game.GetBooleanGameState("PlayerMakersMarkDone"),
                    "The stock maker's mark menu lost its role, options or hotkeys.");
                Check(choice == 0 ? !game.StringGameState.ContainsKey("PlayerMakersMark") && makersMark.ColorTitle == null
                    : game.GetStringGameState("PlayerMakersMark") == "○" && game.GetStringGameState("PlayerMakersMarkColor") == "C"
                        && makersMark.ColorTitle == Text("为你的工匠印记选择颜色。", "Choose a color for your maker's mark.")
                        && makersMark.Preview == "○" && makersMark.Used == "○" && makersMark.Applied == "○C",
                    "The maker's mark display changed the stored choice or color: " + choice + " / " + makersMark);
            }
            Bind(typeof(Loading), nameof(Loading.LoadTask), nameof(CraftingLoad));
            bitTypes.SetValue(null, null);
            BitType.CheckInit();
            Check(constructionLoading == Text("正在初始化制作系统", "Initialize tinkering"), "The original tinkering initializer lost its label.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            bitTypes.SetValue(null, bits);
            (game.BooleanGameState, game.StringGameState) = before;
            makersMark = default;
            constructionLoading = null;
        }
        foreach (int load in new[] { 0, 550 })
        {
            int maximum = 4 + IComponent<GameObject>.PowerLoadBonus(load);
            string text = ModDisplacer.GetDescription(1, load);
            Check(text == Text($"移形：武器有电时，命中后会将目标随机传送到距其原位置 1 至 {maximum} 格的地点。",
                $"Displacer: When powered, this weapon randomly teleports its target 1-{maximum} tiles away on a successful hit."),
                "The displacement mod lost its range or powered requirement: " + text);
        }
        Console.WriteLine("Crafting: original maker's mark title, choices, colors, loading callback and displacer range verified.");
    }

    private static void VerifyTinkeringDisplays(bool chinese, Harmony harmony, GameObject player, BitLocker locker,
        Func<string, bool, GameObject> create)
    {
        var disassemblyPatch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.DisassemblyEntryPatch");
        if (disassemblyPatch == null)
            return;
        VerifyCraftingSetup(chinese, player, create("crafting mark fixture", false));
        var entry = AccessTools.Method(typeof(TinkerItem), nameof(TinkerItem.HandleEvent), new[] { typeof(InventoryActionEvent) });
        Check(PatchProcessor.GetCurrentInstructions(entry).Count(op => op.Calls(AccessTools.Method(disassemblyPatch, "Translate"))) == 6,
            "Not all six original disassembly entry displays were bound.");

        void Prefix(Type type, string method, string probe, Type[] args = null)
        {
            var target = AccessTools.Method(type, method, args);
            Check(target != null, "Missing stock tinkering fixture target " + method);
            harmony.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), probe)) { priority = Priority.First });
        }
        Prefix(typeof(GameObject), nameof(GameObject.IsInStasis), nameof(TinkerStasis));
        Prefix(typeof(GameObject), nameof(GameObject.CanMoveExtremities), nameof(TinkerHands));
        Prefix(typeof(AutoAct), nameof(AutoAct.ShouldHostilesInterrupt), nameof(TinkerHostiles),
            new[] { typeof(string), typeof(XRL.OngoingAction), typeof(bool), typeof(bool), typeof(bool) });
        Prefix(typeof(XRL.GlobalConfig), nameof(XRL.GlobalConfig.GetBoolSetting), nameof(TinkerGlobalOptions));
        Prefix(typeof(Loading), nameof(Loading.SetLoadingStatus), nameof(TinkerProgress));
        Prefix(typeof(MessageQueue), nameof(MessageQueue.AddPlayerMessage), nameof(TinkerLogWithColor),
            new[] { typeof(string), typeof(char), typeof(bool) });
        Prefix(typeof(GameObject), nameof(GameObject.UseEnergy), nameof(TinkerEnergy),
            new[] { typeof(int), typeof(string), typeof(string), typeof(int?), typeof(bool) });
        Prefix(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PlayUISound), nameof(SkipConsumedUi));
        Prefix(typeof(Popup), nameof(Popup.AskNumber), nameof(TinkerAskBits));
        Prefix(typeof(Popup), nameof(Popup.PickGameObject), nameof(TinkerPickItem));

        int samples = 0;
        void Start(string gate = null, int? bits = null, GameObject pick = null)
        {
            tinkering = (gate, null, bits, null, 0, null, pick, null);
            repair = (gate, null, DialogResult.Cancel, 0, 0);
            lastPopup = null;
            stepOutput.Clear();
            samples++;
        }
        string Text(string zh, string en) => chinese ? zh + StatusMark : en;
        string name = chinese ? "{{Y|破损电路板}}" : "{{Y|circuit board}}";
        GameObject item = create(name, false);
        item.AddPart(item.Physics, DoRegistration: false);
        item.Physics.IsReal = true;
        item.SetIntProperty("ProperNoun", 1);
        var cell = item.CurrentCell;
        var actionPart = new TinkerItem { ParentObject = item };
        var disassemble = new Tinkering_Disassemble { ParentObject = player };
        void Reason(Disassembly run, string zh, string en)
        {
            bool result = run.Continue();
            string expected = chinese ? zh : en;
            Check(!result && run.GetInterruptBecause() == expected
                && tinkering.Energy == 0 && run.TotalNumberDone == 0 && stepOutput.Count == 0,
                $"Wrong disassembly interruption in case {samples}: {run.GetInterruptBecause()} / expected {expected}."
                + $" Continued={result}, energy={tinkering.Energy}, done={run.TotalNumberDone}, logs={stepOutput.Count}.");
        }

        Start();
        var missing = new Disassembly(item) { Object = null };
        const string gone = "the item you were working on disappeared";
        Reason(missing, "你正在拆解的物品消失了" + StatusMark, gone);
        Check(missing.GetDescription() == (chinese ? "拆解" : "disassembling"), "Existing disassembly action title was not reached.");
        AutoAct.Action = missing;
        AutoAct.Interrupt();
        Check(AutoAct.Action == null && stepOutput.Single().Message == Text("因为你正在拆解的物品消失了，你停止了拆解。",
            "You stop disassembling because the item you were working on disappeared.") && lastStepLogColor == "y",
            "Wrong original interruption log, color or end-of-message marker.");
        Start();
        item.Flags |= 4;
        Reason(new Disassembly(item), "你正在拆解的物品消失了" + StatusMark, gone);
        const string destroyed = "the item you were working on was destroyed";
        Check(Strings._S("Disassembly InterruptBecause", destroyed) == Text("你正在拆解的物品被毁了", destroyed),
            "The stock fallback reason for a destroyed item did not resolve.");
        item.Flags &= ~4;
        Start();
        item.Physics._CurrentCell = null;
        Reason(new Disassembly(item), "你正在拆解的物品消失了" + StatusMark, gone);
        Start();
        item.Physics._CurrentCell = cell.ParentZone.GetCell(8, 8);
        Reason(new Disassembly(item), "你已经够不到" + name, name + " is no longer within your reach");
        Start("stasis");
        item.Physics._CurrentCell = cell;
        Reason(new Disassembly(item), "你已无法再操作" + name, "you can no longer interact with " + item.t());
        Start();
        Reason(new Disassembly(item), name + "已无法拆解", item.t() + " can no longer be disassembled");
        item.AddPart(actionPart, DoRegistration: false);
        Start();
        Reason(new Disassembly(item), "你已不懂得怎么拆解物品" + StatusMark, "you no longer know how to disassemble things");
        player.AddPart(disassemble, DoRegistration: false);
        Start();
        actionPart.CanDisassemble = false;
        Reason(new Disassembly(item), name + "已无法拆解", item.t() + " can no longer be disassembled");
        actionPart.CanDisassemble = true;
        Start("hands");
        Reason(new Disassembly(item), "你的四肢已无法活动", "you can no longer move your extremities");

        TinkerItem.BitCostMap[item.Blueprint] = "R";
        try
        {
            var menu = new GetInventoryActionsAlwaysEvent { Actor = player, Object = item };
            actionPart.HandleEvent(menu);
            Check(menu.Actions["Disassemble"].Display == (chinese ? "拆解" : "disassemble") && menu.Actions["Disassemble"].Key == 'm'
                && menu.Actions["DisassembleAll"].Display == (chinese ? "全部拆解" : "disassemble all")
                && menu.Actions["DisassembleAll"].Command == "DisassembleAll" && menu.Actions["DisassembleAll"].Key == 'M',
                "Existing disassembly menu resources were not used.");
            foreach (bool marked in new[] { false, true })
            {
                Start();
                Tinkering_Disassemble.SetScrapToggle(item, marked);
                var scrapMenu = new OwnerGetInventoryActionsEvent { Actor = player, Object = item };
                disassemble.HandleEvent(scrapMenu);
                var scrap = scrapMenu.Actions?[marked ? "ToggleScrapOff" : "ToggleScrapOn"];
                string title = marked ? (chinese ? "不再把这些当作废料" : "stop treating these as scrap")
                    : (chinese ? "把这些当作废料" : "treat these as scrap");
                Check(scrap != null && scrap.Display == title && scrap.Command == "ToggleScrap"
                    && scrap.FireOnActor && scrap.Key == 'S', "Wrong existing disassembly scrap menu: " + scrap?.Display);
            }
            Tinkering_Disassemble.SetScrapToggle(item, false);
            bool Entry(string command) => actionPart.HandleEvent(new InventoryActionEvent { Actor = player, Item = item, Command = command });
            var visibleItem = new VisiblePartNameFixture { ParentObject = item, Display = "{{Y|精细线路板〔本轮〕}}" };
            if (chinese)
                item.AddPart(visibleItem, DoRegistration: false);
            string visibleName = CreatureNoticeText.VisibleName(item);
            Check(!chinese || visibleName.Contains("精细线路板"), "The disassembly fixture did not supply a visible item name.");
            Start();
            item.Physics._CurrentCell = cell.ParentZone.GetCell(8, 8);
            Check(!Entry("Disassemble") && lastPopup == Text($"你得靠近{visibleName}才能拆解。",
                "You need be near " + item.t() + " in order to disassemble " + item.them + "."),
                "Wrong disassembly reach popup: " + lastPopup);
            item.Physics._CurrentCell = cell;
            item.Stacker = new Stacker { ParentObject = item };
            item.Count = 2;
            Start("hostiles");
            Check(!Entry("DisassembleAll") && lastPopup == Text("附近有敌人，无法全部拆解。", "You cannot use disassemble all with hostiles nearby."),
                "Wrong disassembly hostile popup: " + lastPopup);
            Start("stasis");
            visibleName = CreatureNoticeText.VisibleName(item);
            Check(!Entry("Disassemble") && lastPopup == Text($"你似乎无法对{visibleName}产生任何影响。",
                "You cannot seem to affect " + item.t() + " in any way."), "Wrong disassembly stasis popup: " + lastPopup);
            if (chinese)
                item.RemovePart(visibleItem);
            foreach (bool stack in new[] { false, true })
            {
                string command = stack ? "DisassembleAll" : "Disassemble";
                Start();
                item.Physics.Owner = "WorkshopFixtureOwner";
                string ownedEn = item.The + item.DisplayNameOnly + (stack ? "are" : item.Is)
                    + " not owned by you. Are you sure you want to disassemble " + (stack ? "them" : item.them) + "?";
                Check(!Entry(command) && repair.Prompt == Text(stack ? $"这 2 件{name}不属于你。确定要全部拆解吗？" : $"{name}不属于你。确定要拆解吗？", ownedEn),
                    "Wrong disassembly ownership popup: " + repair.Prompt);
                item.Physics.Owner = null;

                Start();
                item.SetIntProperty("Renamed", 1);
                string confirmEn = "Are you sure you want to disassemble " + (stack
                    ? "all the " + (item.GetGender().Plural ? item.ShortDisplayName : Grammar.Pluralize(item.ShortDisplayName)) : item.t()) + "?";
                Check(!Entry(command) && repair.Prompt == Text(stack ? $"确定要拆解全部 2 件{name}吗？" : $"确定要拆解{name}吗？", confirmEn),
                    "Wrong disassembly confirmation popup: " + repair.Prompt);
                item.RemoveIntProperty("Renamed");

                Start();
                string boxName = chinese ? "{{G|木箱}}" : "{{G|box}}";
                var box = create(boxName, false);
                box.Physics.Owner = "WorkshopFixtureOwner";
                item.Physics.InInventory = box;
                if (chinese)
                    box.AddPart(new VisiblePartNameFixture { ParentObject = box, Display = "{{G|杉木箱〔本轮〕}}" }, DoRegistration: false);
                string displayedBox = chinese ? "{{G|杉木箱}}" : boxName;
                string inBoxEn = box.Does("are") + " not owned by you. Are you sure you want to disassemble "
                    + (stack ? "items" : item.an()) + " inside " + box.them + "?";
                Check(!Entry(command) && repair.Prompt == Text(stack ? $"{displayedBox}不属于你。确定要拆解里面的这些物品吗？" : $"{displayedBox}不属于你。确定要拆解里面的{CreatureNoticeText.VisibleName(item)}吗？", inBoxEn),
                    "Wrong container disassembly confirmation: " + (repair.Prompt ?? lastPopup));
                item.Physics.InInventory = null;
                item.Physics._CurrentCell = cell;
            }
            Console.WriteLine("Archived disassembly names: original reach, stasis, and owned container captions use visible names.");

            string glyphs = "{{|" + BitType.GetString("RR") + "}}";
            locker.BitStorage.Clear();
            Start();
            item.Physics._CurrentCell = cell.ParentZone.GetCell(6, 5);
            var bulk = new Disassembly(item, 2);
            Check(bulk.Continue() && bulk.TotalNumberDone == 1 && !bulk.CanComplete()
                && tinkering.Progress == Text("已拆解 1 件，共 2 件……", "Disassembled 1 item of 2...")
                && tinkering.Energy == 1 && repair.DestroyCalls == 1
                && stepOutput.Count == 1 && stepOutput[0].Message == (chinese ? "你开始拆解" + name + "。" : "You start disassembling " + item.t() + "."),
                "The original start/output/first progress of batch disassembly changed: " + tinkering.Progress + " / " + string.Join(",", stepOutput));
            bulk.Interrupt();
            Check(tinkering.Progress == Text("拆解中断！", "Interrupted!"), "Wrong disassembly interrupted status.");
            Check(bulk.Continue() && bulk.TotalNumberDone == 2 && bulk.CanComplete()
                && tinkering.Progress == Text("已拆解 2 件，共 2 件……", "Disassembled 2 items of 2...")
                && tinkering.Energy == 2 && repair.DestroyCalls == 2,
                "The original second progress of batch disassembly changed: " + tinkering.Progress);
            bulk.Complete();
            Check(tinkering.Progress == (chinese ? "拆解完成。" : "Finished disassembling."), "Wrong disassembly complete status.");
            bulk.End();
            Check(lastPopup != null && lastPopup.Contains(name) && lastPopup.Contains(glyphs) && locker.GetBitCount('R') == 2
                && (chinese ? lastPopup.Contains("东边") && lastPopup.Contains("工匠元件") && lastPopup.EndsWith(StatusMark)
                    : lastPopup.Contains("east") && lastPopup.Contains("tinkering bits") && !lastPopup.Contains(StatusMark)),
                "Wrong native batch disassembly report, direction or color: " + lastPopup);

            const string learn = "Disassembly learned message";
            string build = Strings._T("Disassembly learn to build ('You may now' fragment)", "build =object.pluralize:direct=")
                .SetSubject(player).SetObject(item).ToString();
            var mods = chinese ? new[] { "{{G|加固}}", "{{C|防水}}" } : new[] { "{{G|reinforced}}", "{{C|waterproof}}" };
            string mod = Strings._T("Disassembly learn to mod ('You may now' fragment)", "mod items with the =mods.andList= =mods.pluralize:mod=")
                .SetSubject(player).SetObject(item).SetArgument("mods", mods.ToList()).ToString();
            Check(chinese ? build == "制造" + name && mod.Contains("用") && mod.Contains("改装物品") && mods.All(mod.Contains)
                : build.StartsWith("build ") && build.Contains("circuit board") && mod.EndsWith(" mods") && mods.All(mod.Contains),
                $"Wrong original reverse-engineering fragments: {build} / {mod}");
            string Learn(string key, params string[] fragments)
                => Strings._T(learn, key).SetSubject(player).SetObject(item).SetArgument("fragments", fragments.ToList()).Color("G").ToString();
            string ordinary = Learn("Eureka! You may now =fragments.andList=.", build, mod);
            string preserved = Learn("Eureka! You may now =fragments.andList=... and were able to work out how without needing to destroy =object.the.name=!", mod);
            string singular = Learn("Eureka! You may now =fragments.andList=... and were able to work out how without needing to destroy =object.isplural:these:this one=!", build);
            var pronouns = item.PronounSetName;
            var originalGender = item.GenderName;
            try
            {
                item.GenderName = "plural";
                item.PronounSetName = "";
                Gender.Genders["plural"] = new Gender("plural") { Plural = true };
                item.ResetNameCache();
                string plural = Learn("Eureka! You may now =fragments.andList=... and were able to work out how without needing to destroy =object.isplural:these:this one=!", build);
                Check(plural.Contains(chinese ? "这些物品" : "these"), "Reverse engineering lost its plural target: " + plural);
            }
            finally
            {
                item.GenderName = originalGender;
                item.PronounSetName = pronouns;
                item.ResetNameCache();
                Gender.Genders.Remove("plural");
            }
            Check(ordinary.StartsWith(chinese ? "{{G|有了！" : "{{G|Eureka!")
                && preserved.Contains(chinese ? "没毁掉" : "without needing to destroy")
                && singular.Contains(chinese ? "这件物品" : "this one")
                && new[] { ordinary, preserved, singular }.All(line => !line.Contains(StatusMark)),
                $"Wrong reverse-engineering reports: {ordinary} / {preserved} / {singular}");
            foreach (bool auto in new[] { false, true })
            foreach (string learned in new[] { "", ordinary, preserved + "\n\n" + singular })
            foreach (bool reward in new[] { false, true })
            {
                Start();
                var result = new Disassembly(item, Auto: auto) { TotalNumberDone = 1, NumberDone = 1,
                    DisassemblingWhat = name, BitsDone = reward ? "RR" : "", WasTemporary = false,
                    DoBitMessage = reward, LearnedMessage = learned };
                int count = locker.GetBitCount('R');
                result.End();
                string basis = chinese ? "你拆解了" + name + "。" : "You disassemble " + name + ".";
                string bitsGift = reward ? (chinese ? "你得到了工匠元件 <" + glyphs + ">。" : " You receive tinkering bits <" + glyphs + ">.") : "";
                string gap = learned.Contains('\n') ? "\n\n" : chinese ? "" : " ";
                if (learned.Length != 0)
                {
                    basis += gap + learned;
                    if (reward && gap == "\n\n")
                        basis += "\n\n" + bitsGift.TrimStart();
                    else
                        basis += bitsGift;
                }
                else
                    basis += bitsGift;
                string report = chinese ? basis + StatusMark : basis;
                bool showPopup = !auto || learned.Length > 0;
                Check((showPopup ? lastPopup : stepOutput.Single().Message) == report
                    && locker.GetBitCount('R') == count + (reward ? 2 : 0), "Wrong composed disassembly report: " + (lastPopup ?? stepOutput.FirstOrDefault().Message));
            }
            Start();
            new Disassembly(item) { TotalNumberDone = 1, NumberDone = 1, DisassemblingWhat = name, WasTemporary = true }.End();
            Check(lastPopup == Text($"你拆解了{name}。零件碎成了粉末。", $"You disassemble {name}. The parts crumble into dust."),
                "Wrong temporary disassembly report: " + lastPopup);
        }
        finally
        {
            TinkerItem.BitCostMap.Remove(item.Blueprint);
        }

        Start();
        var reconstructed = create(chinese ? "{{Y|皮甲}}" : "{{Y|leather armor}}", false);
        reconstructed.SetIntProperty("ProperNoun", 1);
        reconstructed.AddPart(new TinkerItem { ParentObject = reconstructed }, DoRegistration: false);
        reconstructed.AddPart(new Armor { ParentObject = reconstructed, AV = 1 }, DoRegistration: false);
        reconstructed.AddPart(new ModReinforced { ParentObject = reconstructed }, DoRegistration: false);
        player.AddPart(new Tinkering_ReverseEngineer { ParentObject = player }, DoRegistration: false);
        player.AddPart(new TinkerLearningFixture { ParentObject = player }, DoRegistration: false);
        var recipe = new TinkerData { Type = "Mod", Blueprint = "[mod]ModReinforced", DisplayName = "{{G|reinforced}}" };
        var originalRecipes = TinkerData._TinkerRecipes;
        var originalKnown = TinkerData.KnownRecipes;
        try
        {
            TinkerData._TinkerRecipes = new List<TinkerData> { recipe };
            TinkerData.KnownRecipes = new List<TinkerData>();
            TinkerItem.BitCostMap[reconstructed.Blueprint] = "R";
            var learning = new Disassembly(reconstructed);
            Check(learning.Continue() && TinkerData.KnownRecipes.SequenceEqual(new[] { recipe })
                && learning.LearnedMessage.Contains(chinese ? "{{G|加固}}" : "{{G|reinforced}}")
                && recipe.DisplayName == "{{G|reinforced}}" && tinkering.Energy == 1 && repair.DestroyCalls == 1,
                "Native reverse engineering lost its localized schematic, recipe identity or output order: " + learning.LearnedMessage);
            learning.End();
            Check(lastPopup.Contains(chinese ? "{{G|加固}}" : "{{G|reinforced}}")
                && lastPopup.EndsWith(chinese ? StatusMark : "."), "Wrong reverse-engineering result: " + lastPopup);
        }
        finally
        {
            TinkerItem.BitCostMap.Remove(reconstructed.Blueprint);
            TinkerData._TinkerRecipes = originalRecipes;
            TinkerData.KnownRecipes = originalKnown;
        }

        locker.BitStorage.Clear();
        var recharge = new Tinkering_Tinker1 { ParentObject = player };
        player.AddPart(recharge, DoRegistration: false);
        string cellName = chinese ? "{{C|化学电池}}" : "{{C|chemical cell}}";
        var battery = create(cellName, false);
        var energy = new EnergyCell { ParentObject = battery, RechargeBit = 'R', RechargeValue = 100, MaxCharge = 300, Charge = 0 };
        battery.AddPart(energy, DoRegistration: false);
        string glyph = "{{|" + BitType.GetString("R") + "}}";
        Start();
        Check(!recharge.Recharge(item) && lastPopup == Text("这件物品既不是能量电池，也没有可充能的电容器。",
            "That isn't an energy cell and does not have a rechargeable capacitor."), "Wrong stock non-cell recharge output: " + lastPopup);
        Start();
        energy.IsRechargeable = false;
        Check(!recharge.Recharge(battery) && lastPopup == Text("无法以这种方式为" + cellName + "充能。",
            battery.T() + " can't be recharged that way."), "Wrong stock incompatible cell recharge output: " + lastPopup);
        Start();
        energy.IsRechargeable = true;
        Check(!recharge.Recharge(battery) && lastPopup == Text($"你没有充能所需的 {glyph} 工匠元件。",
            $"You don't have any {glyph} bits, which are required for recharging."), "Wrong stock no-bits recharge output: " + lastPopup);

        locker.AddBits("RRRR");
        foreach (var (initial, spent) in new (int, int?)[] { (0, null), (0, 1), (200, 1) })
        {
            Start(bits: spent);
            energy.Charge = initial;
            int need = (300 - initial) / 100;
            int before = locker.GetBitCount('R');
            var from = new InventoryActionEvent();
            bool charged = recharge.Recharge(battery, from);
            string prompt = Text($"为{cellName}充满电需要 {{{{C|{need}}}}} 个 {glyph} 工匠元件。你有 {{{{C|{before}}}}} 个，要用几个？",
                $"It would take {{{{C|{need}}}}} {glyph} {(need == 1 ? "bit" : "bits")} to fully recharge {battery.t(Single: true)}. You have {{{{C|{before}}}}}. How many do you want to use?");
            Check(repair.Prompt == prompt && tinkering.Offered == Math.Min(need, before),
                "Wrong stock recharge prompt or limits: " + repair.Prompt);
            Check(charged == spent.HasValue && from.InterfaceExitRequested() == spent.HasValue
                && tinkering.Energy == (spent.HasValue ? 1 : 0) && locker.GetBitCount('R') == before - spent.GetValueOrDefault()
                && energy.Charge == initial + 100 * spent.GetValueOrDefault(), "Charge, materials or turn changed.");
            if (spent.HasValue)
            {
                bool partial = spent.Value < need;
                Check(lastPopup == Text($"你已为{cellName}{(partial ? "充了一部分电。" : "充满电。")}",
                    $"You have {(partial ? "partially " : "")}recharged {battery.t(Single: true)}."), "Wrong stock recharge result: " + lastPopup);
            }
            else
                Check(lastPopup == null, "Canceling recharge showed a success notice.");
        }

        Start();
        recharge.FireEvent(Event.New("CommandRechargeObject"));
        Check(lastPopup == Text("你没有需要充能的物品。", "You have no items that require charging."), "Wrong empty recharge selection: " + lastPopup);
        Start();
        player.Inventory = new Inventory { ParentObject = player };
        player.AddPart(player.Inventory, DoRegistration: false);
        player.Inventory.Objects.Add(battery);
        battery.Physics.InInventory = player;
        energy.Charge = 0;
        recharge.FireEvent(Event.New("CommandRechargeObject"));
        Check(tinkering.PickerTitle == Text("选择要充能的物品。", "Select an item to charge.")
            && tinkering.Menu.SequenceEqual(new[] { battery }) && repair.Prompt == null,
            "Wrong selection title, entries or canceled follow-up: " + (tinkering.PickerTitle ?? lastPopup));
        Start();
        player.Abilities = new ActivatedAbilities { _ParentObject = player };
        player.SetIntProperty("HasAccessAbilities", 3);
        player.SetIntProperty("ReceivedTinker1Recipe", 1);
        Check(recharge.AddSkill(player), "Recharge skill could not be added.");
        var ability = player.GetActivatedAbility(recharge.ActivatedAbilityID);
        Check(ability != null && ability.DisplayName == (chinese ? "充能" : "Recharge") && ability.Command == "CommandRechargeObject"
            && ability.Class == "Skills", "The original recharge ability identity or title did not match: " + ability?.DisplayName);
        var rechargeMenu = new GetInventoryActionsEvent { Actor = player, Object = battery };
        energy.HandleEvent(rechargeMenu);
        var slottedMenu = new GetSlottedInventoryActionsEvent { Actor = player, Object = battery };
        energy.HandleEvent(slottedMenu);
        foreach (var action in new[] { rechargeMenu.Actions?["RechargeEnergyCell"], slottedMenu.Actions?["RechargeEnergyCell"] })
            Check(action != null && action.Display == (chinese ? "充能" : "recharge") && action.Key == 'R',
                "Existing recharge inventory menu was not used.");
        Check(slottedMenu.Actions["RechargeEnergyCell"].FireOn == battery, "Slotted recharge lost its target.");
        recharge.RemoveSkill(player);
        var chair = create("Massage chair fixture", false);
        chair.Blueprint = "Massage Chair";
        var wind = new Windup { ParentObject = chair, MustBeUnderstood = false };
        var windMenu = new GetInventoryActionsEvent { Actor = player, Object = chair };
        wind.HandleEvent(windMenu);
        var actionWind = windMenu.Actions?["WindUp"];
        Check(actionWind != null && actionWind.Display == (chinese ? "上发条" + StatusMark : null)
            && actionWind.Key == ' ' && actionWind.Command == "WindUp",
            "The stock chair windup action label, command or key changed: " + actionWind?.Display);
        wind.ActionLabel = "custom windup label";
        wind.ActionKey = "k";
        windMenu = new GetInventoryActionsEvent { Actor = player, Object = chair };
        wind.HandleEvent(windMenu);
        Check(windMenu.Actions["WindUp"].Display == wind.ActionLabel && windMenu.Actions["WindUp"].Key == 'k',
            "The configured windup action label or key was overwritten.");
        Console.WriteLine($"Tinkering displays: {(chinese ? "zh" : "en")} {samples} native scenarios and menu XML.");
        VerifyDataDiskDisplays(chinese, harmony, player, locker, create);
        VerifyCraftingActions(chinese, harmony, player, locker, create);
        VerifyVendorTrade(chinese, harmony, player, create);
    }

    private static Func<GameObject> dataDiskSample;

    private static bool DataDiskSample(string Blueprint, ref GameObject __result)
    {
        if (Blueprint != "3D Cobblers" || dataDiskSample == null)
            return true;
        __result = dataDiskSample();
        return false;
    }

    private static void VerifyDataDiskDisplays(bool chinese, Harmony harmony, GameObject player, BitLocker locker,
        Func<string, bool, GameObject> create)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var patch = AccessTools.TypeByName(ns + "TinkeringDisplayRoutes");
        if (patch == null)
            return;
        var names = AccessTools.TypeByName(ns + "TinkeringSchematicDisplayPatch");
        var show = AccessTools.Method(typeof(TinkeringScreen), nameof(TinkeringScreen.Show),
            new[] { typeof(GameObject), typeof(GameObject), typeof(IEvent) });
        var disk = typeof(DataDisk);
        MethodInfo Event(Type type) => AccessTools.Method(disk, nameof(DataDisk.HandleEvent), new[] { type });
        foreach (var (method, helper, name, expected) in new[] {
            (Event(typeof(GetDisplayNameEvent)), names, "SchematicName", 2),
            (Event(typeof(InventoryActionEvent)), names, "SchematicName", 1),
            (Event(typeof(GetShortDescriptionEvent)), patch, "SampleDescription", 1),
            (Event(typeof(GetShortDescriptionEvent)), patch, "AppendRequirement", 1),
            (Event(typeof(GetShortDescriptionEvent)), patch, "KnownRecipe", 1),
            (AccessTools.Method(disk, nameof(DataDisk.GetRequiredSkillHumanReadable), new[] { typeof(int) }), patch, "Skill", 3),
            (show, names, "SchematicName", 1),
            (show, patch, "VisibleSchematicName", 2),
            (show, patch, "NavigationKeys", 1),
            (AccessTools.Method(typeof(TinkeringScreen), nameof(TinkeringScreen.PerformUITinkerMod)), names, "SchematicName", 1),
            (AccessTools.DeclaredMethod(typeof(Qud.UI.TinkeringLine), nameof(Qud.UI.TinkeringLine.setData)), names, "SchematicName", 1),
            (AccessTools.DeclaredMethod(typeof(Qud.UI.TinkeringLine), nameof(Qud.UI.TinkeringLine.setData)), names, "SchematicCategory", 2),
            (AccessTools.DeclaredMethod(typeof(Qud.UI.TinkeringDetailsLine), nameof(Qud.UI.TinkeringDetailsLine.setData)), names, "SchematicName", 1),
        })
        {
            int actual = PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(AccessTools.Method(helper, name)));
            Check(actual == expected, $"Stock {method.DeclaringType.Name}.{method.Name} bound {actual} {name} sites, expected {expected}.");
        }
        var learn = PatchProcessor.GetOriginalInstructions(AccessTools.DeclaredMethod(typeof(Tinkering), nameof(Tinkering.LearnNewRecipe)));
        var diskName = AccessTools.PropertyGetter(typeof(GameObject), nameof(GameObject.DisplayName));
        Check(learn.Any(op => op.LoadsConstant("DataDisk")) && Enumerable.Range(0, learn.Count - 1)
            .Count(i => learn[i].Calls(diskName) && learn[i + 1].opcode == System.Reflection.Emit.OpCodes.Stelem_Ref) == 1,
            "The recipe choice stopped reading the same stock data-disk display name.");

        string Text(string zh, string en) => chinese ? zh + StatusMark : en;
        var visible = AccessTools.Method(patch, "VisibleSchematicName");
        var build = new TinkerData { Type = "Build", Blueprint = "3D Cobblers", DisplayName = "{{Y|3D cobblers}}", Tier = 3 };
        var mod = new TinkerData { Type = "Mod", Blueprint = "[mod]ModReinforced", DisplayName = "{{G|reinforced}}", Tier = 3 };
        var unknown = new TinkerData { Type = "Build", Blueprint = "FixtureUnknownSchematic", DisplayName = "{{Y|Unknown blueprint}}" };
        Check((string)visible.Invoke(null, new object[] { build }) == Text("{{Y|三维鞋匠}}", build.DisplayName)
            && (string)visible.Invoke(null, new object[] { mod }) == Text("{{G|加固}}", mod.DisplayName)
            && (string)visible.Invoke(null, new object[] { unknown }) == unknown.DisplayName, "Wrong rendered schematic row or fallback.");
        var schematicLine = Blank<Qud.UI.TinkeringLine>();
        var schematicContext = new Qud.UI.TinkeringLine.Context();
        AccessTools.DeclaredField(typeof(Qud.UI.TinkeringLine), "context").SetValue(schematicLine, schematicContext);
        schematicLine.lineObjects = Array.Empty<UnityEngine.GameObject>();
        schematicLine.categoryObjects = Array.Empty<UnityEngine.GameObject>();
        schematicLine.categoryText = Blank<UITextSkin>();
        var previousSkins = capturedSkins;
        capturedSkins = new List<(UITextSkin, string)>();
        try
        {
            var row = new Qud.UI.TinkeringLineData { category = true, categoryName = "Armor", categoryCount = 3 };
            string stockCategory = Physics.Categories.GetDisplayName(row.categoryName);
            foreach (var (mode, recipe, expanded, expected) in new[] {
                (1, mod, true, chinese ? "{{G|加固}}" : stockCategory),
                (0, mod, false, stockCategory),
                (1, (TinkerData)null, false, stockCategory),
                (1, unknown, false, chinese ? unknown.DisplayName : stockCategory),
            })
            {
                capturedSkins.Clear();
                (row.mode, row.data, row.categoryExpanded) = (mode, recipe, expanded);
                schematicLine.setData(row);
                string shown = capturedSkins.Single(item => ReferenceEquals(item.Target, schematicLine.categoryText)).Text;
                Check(shown.Contains(expected) && shown.Contains("[3]") && ReferenceEquals(schematicContext.data, row)
                    && row.categoryName == "Armor" && row.categoryExpanded == expanded && row.data == recipe,
                    "The original tinkering category changed its state, fallback or displayed count: " + shown);
            }
        }
        finally
        {
            capturedSkins = previousSkins;
        }
        Console.WriteLine("Modern tinkering categories archive: two original schematic sites, count, expansion and native fallback.");
        string modLabel = chinese ? "{{G|加固}}" : mod.DisplayName;
        string modRow = Strings._T("Tinkering ConsoleUI Mod and Cost", "=modname= <=cost=>")
            .SetArgument("modname", modLabel).SetArgument("cost", "{{R|R}}").ToString();
        Check(modRow == Text("{{G|加固}} <{{R|R}}>", "{{G|reinforced}} <{{R|R}}>"), "Wrong mod row and bit colors: " + modRow);
        const string nav = "< {{W|7}} Journal | Skills {{W|9}} >";
        Check((string)AccessTools.Method(patch, "NavigationKeys").Invoke(null, new object[] { nav })
            == Text("< {{W|7}} 日志 | 技能 {{W|9}} >", nav), "Wrong fixed hotkey layout.");
        Console.WriteLine($"Schematic rows: {(chinese ? "zh" : "en")} 5 output samples and 4 original UI sites.");

        var skillField = AccessTools.Field(typeof(SkillFactory), "_Factory");
        var priorFactory = skillField.GetValue(null);
        var known = TinkerData.KnownRecipes;
        var sampleMethod = AccessTools.Method(typeof(GameObject), nameof(GameObject.CreateSample), new[] { typeof(string) });
        harmony.Patch(sampleMethod, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(DataDiskSample))));
        const string rawDescription = "Here lies a waydroid in unknowing slumber. Might a willing tinker give it life again?";
        const string zhDescription = "一具路径机器人静静地躺着，仿佛陷入无知无觉的沉睡。会有哪位工匠愿意让它重新运转吗？";
        string sampleName = chinese ? "{{Y|三维鞋匠}}" : "{{Y|3D cobblers}}";
        int quantity = 1;
        dataDiskSample = () =>
        {
            var sample = create(sampleName, false);
            sample.AddPart(new TinkerItem { ParentObject = sample, NumberMade = quantity }, DoRegistration: false);
            sample.AddPart(new Description { ParentObject = sample, _Short = rawDescription }, DoRegistration: false);
            if (chinese)
                sample.SetIntProperty("ProperNoun", 1);
            return sample;
        };
        var diskObject = create(chinese ? "数据盘" : "data disk", false);
        var part = new DataDisk { ParentObject = diskObject, Data = mod };
        diskObject.AddPart(part, DoRegistration: false);
        try
        {
            skillField.SetValue(null, Activator.CreateInstance(typeof(SkillFactory), nonPublic: true));
            TinkerData.KnownRecipes = new List<TinkerData>();
            TinkerItem.BitCostMap[build.Blueprint] = "R";
            foreach (var (tier, suffix) in new[] { (3, "I"), (4, "II"), (6, "II"), (7, "III") })
                Check(DataDisk.GetRequiredSkillHumanReadable(tier) == (chinese ? "工匠 " : "Tinker ") + suffix,
                    "The stock required-skill tier or fallback changed.");

            string Display(bool knownName) => GetDisplayNameEvent.GetFor(diskObject, diskObject.Render.DisplayName, AsIfKnown: knownName);
            string hidden = Display(false);
            string shown = Display(true);
            Check(!hidden.Contains(modLabel) && shown.Contains(Text("：[{{W|物品改装}}] {{C|{{G|加固}}}}",
                ": [{{W|Item mod}}] - {{C|{{G|reinforced}}}}")), "The stock data disk name or knowledge gate changed: " + hidden + " / " + shown);
            string Describe()
            {
                var description = new GetShortDescriptionEvent { Object = diskObject };
                Check(part.HandleEvent(description), "The stock description handler stopped processing.");
                return description.Postfix.ToString();
            }
            bool Act(string command) => part.HandleEvent(new InventoryActionEvent { Command = command, Actor = player, Item = diskObject });
            string SkillLine(string suffix) => Text("\n\n{{rules|需要：}}工匠 " + suffix, "\n\n{{rules|Requires:}} Tinker " + suffix);
            repair = (null, null, DialogResult.Cancel, 0, 0);
            lastPopup = null;
            mod.Tier = 7;
            Act("LearnFromDataDisk");
            Check(lastPopup == Text("你缺少所需技能：工匠 III！", "You don't have the required skill: Tinker III!")
                && TinkerData.KnownRecipes.Count == 0 && repair.DestroyCalls == 0, "Failed skill check consumed the disk or used the wrong text: " + lastPopup);
            mod.Tier = 3;
            Act("LearnFromDataDisk");
            Check(lastPopup == Text("你学会了「{{W|{{G|加固}}}}」改装。", "You learn the item modification {{W|{{G|reinforced}}}}.")
                && TinkerData.KnownRecipes.SequenceEqual(new[] { mod }) && repair.DestroyCalls == 1 && mod.DisplayName == "{{G|reinforced}}",
                "The stock learning popup, disk consumption, or recipe data changed: " + lastPopup);
            Act("LearnFromDataDisk");
            Check(lastPopup == Text("你已掌握这张图纸上的技术！", "You already know that recipe!") && repair.DestroyCalls == 1,
                "Already-known learning altered the recipe or consumed a disk: " + lastPopup);
            string description = Describe();
            string knownLine = Text("\n\n{{rules|你已掌握这张图纸上的技术。}}", "\n\n{{rules|You already know this recipe.}}");
            Check(description.StartsWith(chinese ? "\n可用于改装物品：加固" : "\nAdds item modification: Reinforced")
                && description.EndsWith(SkillLine("I") + knownLine, StringComparison.Ordinal),
                "Wrong modification description, known recipe postfix or line order: " + description);

            part.Data = build;
            build.Tier = 6;
            int destroysBeforeFailedBuild = repair.DestroyCalls;
            Act("BuildFromDataDisk");
            Check(lastPopup == Text("你缺少所需技能：工匠 II！", "You don't have the required skill: Tinker II!")
                && TinkerData.KnownRecipes.Count == 1 && repair.DestroyCalls == destroysBeforeFailedBuild,
                "Wrong build skill failure or disk consumption: " + lastPopup);
            part.ObjectName = null;
            shown = Display(true);
            Check(shown.Contains(chinese ? "：{{C|" : ": {{C|") && shown.Contains(sampleName)
                && shown.Contains("<") && shown.EndsWith(chinese ? ">" + StatusMark : ">", StringComparison.Ordinal)
                && !shown.Contains(">>"),
                "Build disk name lost an item name, color, or bit cost: " + shown);
            foreach (int count in new[] { 1, 4 })
            {
                quantity = count;
                description = Describe();
                Check(description.Contains(chinese ? "{{rules|可制作：}}" : "{{rules|Creates:}} ")
                    && (count == 1 || description.Contains(chinese ? "4 件" : "four "))
                    && description.Contains(Text(zhDescription, rawDescription))
                    && description.EndsWith(SkillLine("II"), StringComparison.Ordinal),
                    "Build disk description lost its number, sample text or requirement order: " + description);
            }
            build.Tier = 3;
            locker.BitStorage.Clear();
            int destroysBeforeBuild = repair.DestroyCalls;
            Act("BuildFromDataDisk");
            Check(lastPopup.Contains(chinese ? "你缺少所需的工匠元件" : "You don't have the required")
                && lastPopup.EndsWith(chinese ? "没有工匠元件" + StatusMark : "no bits", StringComparison.Ordinal)
                && repair.DestroyCalls == destroysBeforeBuild, "Wrong missing bits output or disk consumption: " + lastPopup);
            Act("LearnFromDataDisk");
            Check(lastPopup.Contains(chinese ? "你学会了制作" : "You learn to build ")
                && lastPopup.Contains(chinese ? "三维鞋匠" : "3D cobblers")
                && TinkerData.KnownRecipes.SequenceEqual(new[] { mod, build })
                && repair.DestroyCalls > destroysBeforeBuild && build.DisplayName == "{{Y|3D cobblers}}",
                "Build recipe learning lost the existing localized name or recipe: " + lastPopup);
            Console.WriteLine($"Data disk: {(chinese ? "zh" : "en")} 16 stock display, skill and learning scenarios.");
        }
        finally
        {
            TinkerItem.BitCostMap.Remove(build.Blueprint);
            TinkerData.KnownRecipes = known;
            skillField.SetValue(null, priorFactory);
            dataDiskSample = null;
            harmony.Unpatch(sampleMethod, AccessTools.Method(typeof(QuestPreviewProbe), nameof(DataDiskSample)));
        }
    }

    private static Func<string, GameObject> craftingObject;

    private static bool CraftingObject(string Blueprint, ref GameObject __result)
    {
        var result = craftingObject?.Invoke(Blueprint);
        if (result == null)
            return true;
        __result = result;
        return false;
    }

    private static bool RefuseCraftMaterial(Event E, ref bool __result)
    {
        if (E.ID != "CommandRemoveObject")
            return true;
        __result = false;
        return false;
    }

    private static void VerifyCraftingActions(bool chinese, Harmony harmony, GameObject player, BitLocker locker,
        Func<string, bool, GameObject> create)
    {
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.TinkeringDisplayRoutes");
        if (patch == null || AccessTools.Method(patch, "CaptureIngredientName") == null)
            return;
        foreach (string route in new[] { nameof(TinkeringScreen.PerformUITinkerBuild), nameof(TinkeringScreen.PerformUITinkerMod) })
        {
            var code = PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(TinkeringScreen), route));
            foreach (string helper in new[] { "CaptureIngredientName", "IngredientDisplayArgument" })
                Check(code.Count(op => op.Calls(AccessTools.Method(patch, helper))) == 1, "Missing stock ingredient binding: " + route);
        }
        const string outputId = "FixtureCraftedRing";
        string ring = chinese ? "{{Y|铜戒指}}〔本轮〕" : "{{Y|bronze ring}}";
        string[] ids = { "FixtureIngredientAmber", "FixtureIngredientGlass", "FixtureIngredientLens" };
        string[] displayed = chinese ? new[] { "{{C|琥珀}}〔本轮〕", "{{G|玻璃板}}〔第2轮〕", "{{W|透镜}}" }
            : new[] { "{{C|amber}}", "{{G|glass plate}}", "{{W|lens}}" };
        var samples = new List<string>();
        int count = 1;
        craftingObject = blueprint =>
        {
            int ingredient = Array.IndexOf(ids, blueprint);
            if (ingredient < 0 && blueprint != outputId)
                return null;
            samples.Add(blueprint);
            var item = create(ingredient < 0 ? ring : displayed[ingredient], false);
            item.SetBlueprint(new GameObjectBlueprint { Name = blueprint, Tags = new Dictionary<string, string>() });
            item.Physics.Takeable = true;
            if (ingredient < 0)
                item.AddPart(new TinkerItem { ParentObject = item, NumberMade = count }, DoRegistration: false);
            return item;
        };
        var shortSignature = new[] { typeof(string) };
        var createSignature = new[] { typeof(string), typeof(int), typeof(int), typeof(string), typeof(Action<GameObject>),
            typeof(Action<GameObject>), typeof(string), typeof(List<GameObject>) };
        var factoryCalls = new[] {
            AccessTools.Method(typeof(GameObject), nameof(GameObject.CreateSample), shortSignature),
            AccessTools.Method(typeof(GameObject), nameof(GameObject.Create), shortSignature),
            AccessTools.Method(typeof(GameObject), nameof(GameObject.Create), createSignature),
        };
        var fixture = AccessTools.Method(typeof(QuestPreviewProbe), nameof(CraftingObject));
        var sound = AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayUISound));
        var skipUi = AccessTools.Method(typeof(QuestPreviewProbe), nameof(SkipConsumedUi));
        var inventoryEvent = AccessTools.Method(typeof(Inventory), nameof(Inventory.FireEvent), new[] { typeof(Event) });
        var refuse = AccessTools.Method(typeof(QuestPreviewProbe), nameof(RefuseCraftMaterial));
        foreach (var call in factoryCalls)
            harmony.Patch(call, prefix: new HarmonyMethod(fixture));
        harmony.Patch(sound, prefix: new HarmonyMethod(skipUi));
        var originalInventory = player.Inventory.Objects.ToArray();
        var originalBits = locker.BitStorage.ToArray();
        var build = new TinkerData { Type = "Build", Blueprint = outputId, Tier = 3 };
        var mod = new TinkerData { Type = "Mod", Blueprint = "[mod]ModReinforced", DisplayName = "{{G|reinforced}}", Tier = 3 };
        var disk = create(chinese ? "数据盘" : "data disk", false);
        var part = new DataDisk { ParentObject = disk, Data = build };
        var armor = create(chinese ? "{{C|皮甲}}〔本轮〕" : "{{C|leather armor}}", false);
        armor.AddPart(new Armor { ParentObject = armor, AV = 1 }, DoRegistration: false);
        armor.Physics.InInventory = player;
        string Text(string zh, string en) => chinese ? zh + StatusMark : en;
        bool DiskBuild(GameObject actor) => part.HandleEvent(new InventoryActionEvent { Command = "BuildFromDataDisk", Actor = actor, Item = disk });
        bool Mod(ref bool applied) => TinkeringScreen.PerformUITinkerMod(player, armor, mod, new BitCost("R"), null, ref applied);
        int scenarios = 0;
        void Start(string gate = null)
        {
            scenarios++;
            repair = (gate, null, DialogResult.Cancel, 0, 0);
            tinkering = (gate, null, null, null, 0, null, null, null);
            lastPopup = null;
            stepOutput.Clear();
            samples.Clear();
            locker.BitStorage.Clear();
            locker.BitStorage['R'] = 2;
        }
        try
        {
            TinkerItem.BitCostMap[outputId] = "R";
            foreach (int candidates in new[] { 1, 2, 3 })
            {
                build.Ingredient = mod.Ingredient = string.Join(",", ids.Take(candidates));
                foreach (string route in new[] { "build", "mod", "disk" })
                {
                    Start();
                    bool applied = false;
                    Check((route == "build" ? TinkeringScreen.PerformUITinkerBuild(player, build, null)
                            : route == "mod" ? Mod(ref applied) : DiskBuild(player)) && !applied,
                        "Missing ingredients changed a return value or applied a modification.");
                    var zhNames = new[] { "{{C|琥珀}}", "{{G|玻璃板}}", "{{W|透镜}}" };
                    string joined = candidates == 1 ? zhNames[0] : string.Join("、", zhNames.Take(candidates - 1)) + "或" + zhNames[candidates - 1];
                    var englishNames = route == "disk" ? displayed.Take(candidates).ToArray() : ids.Take(candidates).ToArray();
                    string old = "You don't have the required ingredient: " + Translator.MakeOrList(englishNames, true)
                        + (route == "disk" ? "" : "!");
                    Check(lastPopup == Text("你缺少所需材料：" + joined + "。", old)
                        && stepOutput.Count == 0 && tinkering.Energy == 0 && locker.GetBitCount('R') == 2
                        && samples.SequenceEqual(ids.Take(candidates)),
                        $"Wrong {route} missing material ({candidates}), sample reuse or craft state: {lastPopup}");
                }
            }
            build.Ingredient = mod.Ingredient = null;
            foreach (string route in new[] { "disk", "build", "mod" })
            {
                Start("hostiles");
                bool applied = false;
                bool continued = route == "disk" ? DiskBuild(player)
                    : route == "build" ? TinkeringScreen.PerformUITinkerBuild(player, build, null) : Mod(ref applied);
                Check(continued == (route != "disk") && !applied && locker.GetBitCount('R') == 2 && tinkering.Energy == 0
                    && lastPopup == Text(route == "disk" ? "附近有敌对生物，无法制造！" : "附近有敌对生物，无法制造或改装！",
                        "You can't tinker with hostiles nearby!"), $"The {route} combat gate or message changed: {lastPopup}");
            }

            var material = craftingObject(ids[0]);
            material.Flags |= 8;
            material.Physics.InInventory = player;
            player.Inventory.Objects.Add(material);
            Start();
            mod.Ingredient = ids[0];
            bool didMod = false;
            Check(Mod(ref didMod) && !didMod && locker.GetBitCount('R') == 2 && tinkering.Energy == 0
                && lastPopup == Text("{{C|琥珀}}不能用作制造材料。", "You can't craft with that FixtureIngredientAmber."),
                "A temporary ingredient passed the original check or rendered incorrectly: " + lastPopup);

            material.Flags &= ~8;
            build.Ingredient = ids[0];
            harmony.Patch(inventoryEvent, prefix: new HarmonyMethod(refuse));
            foreach (string route in new[] { "disk", "build", "mod" })
            {
                Start();
                bool continued = route == "disk" ? DiskBuild(player)
                    : route == "build" ? TinkeringScreen.PerformUITinkerBuild(player, build, null) : Mod(ref didMod);
                Check(continued == (route != "build") && !didMod && locker.GetBitCount('R') == 2
                    && tinkering.Energy == 0 && player.Inventory.Objects.Contains(material)
                    && lastPopup == Text("这种材料无法使用！", "You cannot use the ingredient!"),
                    $"The {route} material rejection changed its state or message: {lastPopup}");
            }
            harmony.Unpatch(inventoryEvent, refuse);
            player.Inventory.Objects.Remove(material);
            build.Ingredient = mod.Ingredient = null;

            var skillField = AccessTools.Field(typeof(SkillFactory), "_Factory");
            var previousSkillFactory = skillField.GetValue(null);
            try
            {
                skillField.SetValue(null, Activator.CreateInstance(typeof(SkillFactory), nonPublic: true));
                Start();
                build.Tier = 7;
                Check(TinkeringScreen.PerformUITinkerBuild(player, build, null) && tinkering.Energy == 0
                    && samples.Count == 0 && locker.GetBitCount('R') == 2
                    && lastPopup == Text("你缺少所需技能：工匠 III！", "You don't have the required skill: Tinker III!"),
                    "Missing screen build skill changed the original gate or message: " + lastPopup);
                build.Tier = 3;
            }
            finally
            {
                skillField.SetValue(null, previousSkillFactory);
            }
            foreach (string route in new[] { "build", "mod" })
            {
                Start();
                locker.BitStorage.Clear();
                Check((route == "build" ? TinkeringScreen.PerformUITinkerBuild(player, build, null) : Mod(ref didMod))
                    && !didMod && tinkering.Energy == 0 && samples.Count == 0
                    && lastPopup.StartsWith(chinese ? "你缺少所需的工匠元件" : "You don't have the required", StringComparison.Ordinal)
                    && lastPopup.EndsWith(chinese ? "没有工匠元件" + StatusMark : "no bits", StringComparison.Ordinal),
                    $"The {route} bits gate did not reuse the existing data disk template: {lastPopup}");
            }

            foreach (string route in new[] { "disk", "build" })
            {
                foreach (int quantity in new[] { 1, 3 })
                {
                    Start();
                    count = quantity;
                    int before = player.Inventory.Objects.Count;
                    Check(route == "disk" ? DiskBuild(player) : TinkeringScreen.PerformUITinkerBuild(player, build, null),
                        "A successful craft requested interface exit without hostiles.");
                    string expected = "你制造了 " + count + " 件{{Y|铜戒指}}！" + StatusMark;
                    Check(lastPopup != null && lastPopupLogged && (chinese ? lastPopup == expected
                            : lastPopup.StartsWith("You tinker up ", StringComparison.Ordinal) && lastPopup.Contains("bronze ring"))
                        && stepOutput.Count == 0 && player.Inventory.Objects.Count == before + count
                        && player.Inventory.Objects.Skip(before).All(item => item.Blueprint == outputId && item.GetIntProperty("TinkeredItem") == 1)
                        && samples.Count == count + 1 && locker.GetBitCount('R') == 1 && tinkering.Energy == 1
                        && tinkeringEnergyType == (route == "disk" ? "Skill Tinkering Data Disk Build" : "Skill Tinkering Build")
                        && tinkeringOutputBeforeEnergy == 1,
                        $"Wrong {route} craft output, inventory, cost or ordering: {lastPopup}");
                }
            }
            Start();
            Check(Mod(ref didMod) && didMod && armor.HasPart<ModReinforced>() && armor.GetPart<Armor>().AV == 2
                && locker.GetBitCount('R') == 1 && tinkering.Energy == 1 && tinkeringOutputBeforeEnergy == 1 && lastPopupLogged
                && lastPopup == Text("你改装了皮甲（{{C|{{G|加固}}}}）。",
                    "You mod the leather armor to be {{C|{{G|reinforced}}}}."),
                "The stock modification or its fallback name, cost and text changed: " + lastPopup);

            var npc = create(chinese ? "{{G|工匠}}〔本轮〕" : "{{G|tinker}}", false);
            npc.AddPart(new Tinkering_Tinker1 { ParentObject = npc }, DoRegistration: false);
            npc.Inventory = new Inventory { ParentObject = npc };
            npc.AddPart(npc.Inventory, DoRegistration: false);
            var npcBits = new BitLocker { ParentObject = npc };
            npc.AddPart(npcBits, DoRegistration: false);
            foreach (bool visible in new[] { true, false })
            {
                Start(visible ? "visible" : null);
                count = 1;
                npcBits.BitStorage['R'] = 2;
                int before = npc.Inventory.Objects.Count;
                Check(DiskBuild(npc) && npc.Inventory.Objects.Count == before + 1 && npcBits.GetBitCount('R') == 1
                    && tinkering.Energy == 1 && lastPopup == null && tinkeringOutputBeforeEnergy == (visible ? 1 : 0),
                    "The stock NPC data disk craft routing or visibility changed.");
                Check(visible ? stepOutput.Count == 1 && (chinese
                        ? stepOutput[0].Message == "{{G|工匠}}制造了 1 件{{Y|铜戒指}}！" + StatusMark
                        : stepOutput[0].Message.Contains("tinkers up") && stepOutput[0].Message.Contains("bronze ring"))
                    : stepOutput.Count == 0, "Wrong visible/hidden NPC line: " + stepOutput.FirstOrDefault().Message);
            }
            Console.WriteLine($"Crafting actions: {(chinese ? "zh" : "en")} {scenarios} stock requirement and output scenarios.");
        }
        finally
        {
            player.Inventory.Objects.Clear();
            player.Inventory.Objects.AddRange(originalInventory);
            locker.BitStorage.Clear();
            foreach (var (bit, value) in originalBits)
                locker.BitStorage[bit] = value;
            TinkerItem.BitCostMap.Remove(outputId);
            craftingObject = null;
            foreach (var call in factoryCalls)
                harmony.Unpatch(call, fixture);
            harmony.Unpatch(sound, skipUi);
            harmony.Unpatch(inventoryEvent, refuse);
        }
    }
}
