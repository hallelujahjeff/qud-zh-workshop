using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Emit;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using Qud.UI;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Templates;
using XRL.UI;
using XRL.World;
using XRL.World.Parts.Skill;
using XRL.World.Skills;

internal static partial class QuestPreviewProbe
{
    private static string modernSkillStatsText;

    private static void CaptureModernSkillStats(string text) => modernSkillStatsText = text;

    private static IEnumerable<CodeInstruction> SliceModernSkillStats(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        int start = code.FindIndex(op => op.LoadsConstant("Skill UI Stat Header"));
        var setText = AccessTools.DeclaredMethod(typeof(UITextSkin), nameof(UITextSkin.SetText), new[] { typeof(string) });
        int end = code.FindIndex(start + 1, op => op.Calls(setText));
        Check(start >= 0 && end > start, "The original modern skill header left its text sink.");
        foreach (var op in code.Skip(start).Take(end - start))
            yield return new CodeInstruction(op.opcode, op.operand);
        yield return CodeInstruction.Call(typeof(QuestPreviewProbe), nameof(CaptureModernSkillStats));
        yield return new CodeInstruction(OpCodes.Ldnull);
        yield return new CodeInstruction(OpCodes.Ret);
    }

    private static void VerifyModernSkillStatsArchive(bool chinese, string catalog, string gameData)
    {
        string bundle = Path.GetDirectoryName(catalog);
        string strings = Path.Combine(bundle, "QudZhBase.Strings.zh.xml");
        if (!File.Exists(strings))
            return;

        var method = AccessTools.DeclaredMethod(typeof(SkillsAndPowersStatusScreen), nameof(SkillsAndPowersStatusScreen.ShowScreen));
        var adapter = AccessTools.DeclaredMethod(typeof(ModernSkillStatsArchivePatch), nameof(ModernSkillStatsArchivePatch.DisplayName));
        Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(adapter)) == 6,
            "The original skill status block did not bind its six attribute display slots.");

        var setName = AccessTools.DeclaredPropertySetter(typeof(BaseSkill), nameof(BaseSkill.DisplayName));
        var rawName = AccessTools.DeclaredMethod(typeof(SkillDisplayNameArchivePatch), nameof(SkillDisplayNameArchivePatch.Raw));
        Check(PatchProcessor.GetCurrentInstructions(setName).Count(op => op.Calls(rawName)) == 3,
            "The original skill setter still routes its comparison or diagnostic through player-facing text.");
        var skill = new Acrobatics_Jump();
        var entry = new PowerEntry { Name = "Jump fixture", BaseDisplayName = chinese ? "跳跃试样" : null };
        AccessTools.DeclaredField(typeof(BaseSkill), "_Entry").SetValue(skill, entry);
        Check(SkillDisplayNameArchivePatch.Raw(skill) == "Jump fixture" && skill.DisplayName == (chinese ? "跳跃试样" : "Jump fixture")
            && entry.Name == "Jump fixture", "The skill display and the diagnostic no longer share the canonical entry.");
        Console.WriteLine("Skill name setter archive: three original diagnostic reads keep the canonical skill identity.");

        var stats = (StringMap<StatisticBlueprint>)AccessTools.Field(typeof(IFactory<StatisticBlueprint>), "Valid").GetValue(null);
        var saved = stats.ToArray();
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        var fixture = new Harmony("qudzh.verify.modern-skill-stats");
        try
        {
            ReadNativeStatistics(Path.Combine(gameData, "Statistics.xml"));
            if (chinese)
                ReadNativeStatistics(Path.Combine(bundle, "QudZhBase.Statistics.xml"));
            var actor = new GameObject();
            GC.SuppressFinalize(actor);
            var attributes = new[] { "Strength", "Agility", "Toughness", "Intelligence", "Willpower", "Ego" };
            var names = chinese ? new[] { "力量", "敏捷", "坚韧", "智力", "意志力", "自我" }
                : new[] { "STR", "AGI", "TOU", "INT", "WIL", "EGO" };
            foreach (var (name, number) in attributes.Select((name, index) => (name, index + 11)))
                actor.Statistics[name] = new Statistic(stats[name]) { Name = name, Owner = actor, _Value = number };

            fixture.Patch(method, transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(SliceModernSkillStats))
                { priority = Priority.Last });
            WithProbeStringLayer(chinese, () => new[] { strings, catalog }, () =>
            {
                modernSkillStatsText = null;
                Blank<SkillsAndPowersStatusScreen>().ShowScreen(actor, null);
                var segments = names.Select((label, i) => "{{g|" + label + "}}" + (chinese ? "：" : ": ")
                    + "{{g|" + (i + 11) + "}}");
                Check(modernSkillStatsText == "{{K|" + string.Join(" ■ ", segments) + "}}"
                    && attributes.Select(name => actor.Stat(name)).SequenceEqual(Enumerable.Range(11, 6)),
                    "The skill status block lost stat names, values, color, order or punctuation: " + modernSkillStatsText);
            }, locale, standaloneOnly: true);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            stats.Clear();
            foreach (var savedEntry in saved)
                stats[savedEntry.Key] = savedEntry.Value;
            modernSkillStatsText = null;
        }
        Console.WriteLine("Archived modern skill stat header: six named native slots, original values, colors and English abbreviations.");
    }
}
