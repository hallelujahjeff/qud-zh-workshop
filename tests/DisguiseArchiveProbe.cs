using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Blueprints;
using XRL.Core;
using XRL.UI;
using XRL.World;
using XRL.World.Parts;
using XRL.World.Skills;

internal static partial class QuestPreviewProbe
{
    private static void VerifyArchivedDisguiseAndSkillDialog(bool chinese, string catalog)
    {
        const string nativeName = "alpha apparition";
        const string missingSkill = "QudZhPreviewFixtureMissingSkill";
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;

        var blueprints = AccessTools.Field(typeof(ModDisguise), "DisguiseBlueprints");
        var saved = (XRLCore.Core, blueprints.GetValue(null));
        var actor = CookbookObject("FixtureArchiveDialogActor", "tester");
        var armor = CookbookObject("FixtureArchiveDialogArmor", "vest");
        var disguise = new ModDisguise(1) { ParentObject = armor };
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.BooleanGameState = new Dictionary<string, bool>();
        core.Game.Player = new GamePlayer { _Body = actor };
        actor.Statistics["SP"] = new Statistic(new StatisticBlueprint { Name = "SP", Minimum = 0, Maximum = 1000 })
            { Name = "SP", Owner = actor, _Value = 150 };

        GameObjectBlueprint Seen(string blueprint, string name)
        {
            var item = new GameObjectBlueprint { Name = blueprint };
            item.Parts["Render"] = new GamePartBlueprint("Render")
            {
                Parameters = new Dictionary<string, string> { ["DisplayName"] = name }
            };
            AccessTools.Field(typeof(GameObjectBlueprint), "_Seen").SetValue(item, true);
            return item;
        }

        var generic = Seen("FixtureDisguiseGeneric", "creature");
        var native = Seen("FixtureDisguiseNative", nativeName);
        var unknown = Seen("FixtureDisguiseUnknown", "zeta wanderer");
        var fixture = new Harmony("qudzh.verify.archive-disguise-skill-dialog");
        var mod = Blank<ModInfo>();
        mod.ID = ScopedStringLoadPatch.ModId;
        try
        {
            XRLCore.Core = core;
            fixture.Patch(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.Show)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureClassicSkillPopup)) { priority = Priority.First });
            fixture.Patch(AccessTools.Method(typeof(Popup), nameof(Popup.PickOption)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(PickMakerMark)));
            WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
            {
                blueprints.SetValue(null, new List<GameObjectBlueprint>());
                classicSkillPopups.Clear();
                Check(!disguise.BeingAppliedBy(armor, actor) && disguise.DisguiseBlueprint == null
                    && classicSkillPopups.Count == 1 && classicSkillPopups[0].Logged
                    && classicSkillPopups[0].Text == (chinese ? "你对任何生物都不够熟悉，无法制作伪装。" + StatusMark
                        : "You aren't familiar enough with any creatures to make a disguise."),
                    "The stock disguise empty list lost its translated warning or modified the item.");

                if (chinese)
                    ScopedStringLoadPatch.Add("QudNativeReview Item Name " + native.Name, nativeName, "{{W|幻影}}", null);
                blueprints.SetValue(null, new List<GameObjectBlueprint> { unknown, generic, native });
                makersMark = default;
                makersMark.Choice = 1;
                var labels = chinese ? new[] { "{{W|幻影}}", "生物", "zeta wanderer" }
                    : new[] { nativeName, "creature", "zeta wanderer" };
                Check(disguise.BeingAppliedBy(armor, actor) && disguise.DisguiseBlueprint == generic.Name
                    && makersMark.Options.SequenceEqual(labels) && makersMark.Keys.SequenceEqual(new[] { 'a', 'b', 'c' }),
                    "Generic and native-review disguise labels changed the original menu order, colors, keys or blueprint.");

                classicSkillPopups.Clear();
                var skill = new SkillEntry { Class = missingSkill, Name = "test skill", Cost = 75, PowerList = new List<PowerEntry>() };
                AccessTools.Field(typeof(IBaseSkillEntry), "_Generic").SetValue(skill, new XRL.World.Parts.Skill.BaseSkill());
                SkillsAndPowersScreen.SelectNode(new SPNode(skill, null, false, null), actor);
                const string implementation = "XRL.World.Parts.Skill." + missingSkill;
                Check(classicSkillPopups.Count == 1 && classicSkillPopups[0].Logged
                    && classicSkillPopups[0].Text == (chinese ? "缺少 " + implementation + " 的实现。"
                        : "No implementation for " + implementation)
                    && !actor.HasSkill(missingSkill) && actor.Stat("SP") == 150,
                    "The original missing-skill path lost its class name, fallback, or unchanged skill points.");
            }, mod, standaloneOnly: true);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            classicSkillPopups.Clear();
            makersMark = default;
            XRLCore.Core = saved.Core;
            blueprints.SetValue(null, saved.Item2);
        }
        Console.WriteLine("Archived disguise and skill dialogs: empty picker, translated labels, original blueprint selection and missing-class fallback.");
    }
}
