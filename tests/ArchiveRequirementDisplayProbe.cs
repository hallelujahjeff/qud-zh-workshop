using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Language;
using XRL.Templates;
using XRL.UI;
using XRL.World;
using XRL.World.Skills;

internal static partial class QuestPreviewProbe
{
    private static void VerifyArchivePowerRequirements(bool chinese, string catalog, string gameData)
    {
        string bundle = Path.GetDirectoryName(catalog);
        string standalone = Path.Combine(bundle, "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var stats = (StringMap<StatisticBlueprint>)AccessTools.Field(typeof(IFactory<StatisticBlueprint>), "Valid").GetValue(null);
        var saved = stats.ToArray();
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        var oldSize = modernSize;
        var size = AccessTools.PropertyGetter(typeof(Media), nameof(Media.sizeClass));
        var fixture = new Harmony("qud.zh.power-requirements-fixture");
        try
        {
            modernSize = Media.SizeClass.Medium;
            fixture.Patch(size, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(FixtureAttributeSize)));
            ReadNativeStatistics(Path.Combine(gameData, "Statistics.xml"));
            if (chinese)
                ReadNativeStatistics(Path.Combine(bundle, "QudZhBase.Statistics.xml"));
            var actor = new GameObject();
            GC.SuppressFinalize(actor);
            var ids = new[] { "Strength", "Agility", "Toughness" };
            int[] minima = { 20, 27, 30 };
            int[] actual = { 25, 10, 30 };
            for (int i = 0; i < ids.Length; i++)
                actor.Statistics[ids[i]] = new Statistic(stats[ids[i]]) { Name = ids[i], Owner = actor, _Value = actual[i] };
            WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
            {
                string Describe(string id, int minimum)
                {
                    var one = new PowerEntryRequirement(null) { Attributes = { id }, Minimums = { minimum } };
                    var output = new StringBuilder();
                    one.Render(actor, output);
                    return output.ToString();
                }
                var parts = ids.Select((id, i) => Describe(id, minima[i])).ToList();
                Check(parts[0].Contains("{{G|") && parts[1].Contains("{{R|") && parts[2].Contains("{{G|"),
                    "The original ability thresholds or their colors changed.");
                var rules = new PowerEntryRequirement(null);
                rules.Attributes.AddRange(ids);
                rules.Minimums.AddRange(minima);
                const string prefix = "Requirement: ";
                var text = new StringBuilder(prefix);
                rules.Render(actor, text);
                string native = Strings._T("Skill UI PowerEntryRequirement List", "=elements.join=")
                    .SetArgument("elements", parts).ToString();
                Check(text.ToString() == prefix + (chinese ? "" : ", , ") + native
                    && (!chinese || native == string.Join("、", parts))
                    && rules.Attributes.SequenceEqual(ids) && rules.Minimums.SequenceEqual(minima),
                    "The ability requirements changed their separator, native list or original data.");
                VerifyArchivePowerPrerequisiteName(chinese, actor);
            }, locale, standaloneOnly: true);
        }
        finally
        {
            fixture.Unpatch(size, HarmonyPatchType.Prefix, fixture.Id);
            modernSize = oldSize;
            stats.Clear();
            foreach (var entry in saved)
                stats[entry.Key] = entry.Value;
        }
        Console.WriteLine("Archived skill requirements: original multi-attribute list, thresholds, colors and English separators.");
    }

    private static void VerifyArchivePowerPrerequisiteName(bool chinese, GameObject actor)
    {
        const string context = PowerPrerequisiteNameArchivePatch.Scope;
        const string key = PowerPrerequisiteNameArchivePatch.Key;
        var factoryField = AccessTools.DeclaredField(typeof(SkillFactory), "_Factory");
        var before = (Factory: factoryField.GetValue(null), Popup: lastPopup);
        var logger = UnityEngine.Debug.unityLogger;
        var originalHandler = logger.logHandler;
        var englishDiagnostic = new SkillPrerequisiteLogHandler(originalHandler);
        var factory = (SkillFactory)Activator.CreateInstance(typeof(SkillFactory), nonPublic: true);
        var prerequisite = new SkillEntry { Name = "Axe", Class = "Axe", BaseDisplayName = chinese ? "{{Y|斧术}}" : "{{Y|fighting with axes}}" };
        factory.EntriesByClass[prerequisite.Class] = new List<IBaseSkillEntry> { prerequisite };
        var power = new PowerEntry { Class = "Axe_Cleave", Name = "Requirement fixture", Requires = prerequisite.Class };
        try
        {
            factoryField.SetValue(null, factory);
            if (!chinese)
                logger.logHandler = englishDiagnostic;
            lastPopup = null;
            Check(!power.MeetsRequirements(actor, ShowPopup: false) && lastPopup == null,
                "A quiet unmet skill requirement opened a popup.");
            string expected = key;
            if (chinese)
            {
                Check(ScopedStringLoadPatch.TryGet(context, key, out string frame) && frame.Contains("=skillname="),
                    "The standalone prerequisite resource did not use the original missing alias.");
                expected = frame.Replace("=skillname=", "{{Y|斧术}}");
            }
            Check(!power.MeetsRequirements(actor, ShowPopup: true) && lastPopup == expected
                && (chinese || englishDiagnostic.Count == 1)
                && power.Requires == prerequisite.Class && !actor.HasSkill(prerequisite.Class) && prerequisite.Name == "Axe",
                "The original prerequisite popup changed its gate, displayed name or original ID: " + lastPopup);
            if (chinese)
            {
                ScopedStringLoadPatch.Add(context, key, "作者预设：=skill.name=。", null);
                string authored = Strings._T(context, key).SetArgument("skill", prerequisite).ToString();
                Check(authored.StartsWith("作者预设：", StringComparison.Ordinal) && !power.MeetsRequirements(actor, ShowPopup: true)
                    && lastPopup == authored, "A custom popup lost the previous skill argument: " + lastPopup);
            }
        }
        finally
        {
            logger.logHandler = originalHandler;
            factoryField.SetValue(null, before.Factory);
            lastPopup = before.Popup;
        }
        Console.WriteLine("Skill prerequisite popup: native display name, original skill binding, quiet denial and English fallback.");
    }

    private sealed class SkillPrerequisiteLogHandler(UnityEngine.ILogHandler original) : UnityEngine.ILogHandler
    {
        internal int Count { get; private set; }

        public void LogFormat(UnityEngine.LogType level, UnityEngine.Object context, string format, params object[] args)
        {
            if (level == UnityEngine.LogType.Error && string.Format(format, args) == "ERROR  - No variable replacer by key 'skillname' found.")
                Count++;
            else
                original.LogFormat(level, context, format, args);
        }

        public void LogException(Exception exception, UnityEngine.Object context) => original.LogException(exception, context);
    }
}
