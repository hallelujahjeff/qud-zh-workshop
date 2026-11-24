using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Xml.Linq;
using XRL;
using XRL.Core;
using XRL.Templates;
using XRL.World.Parts.Mutation;

internal static partial class QuestPreviewProbe
{
    private static string MutationRules(MutationEntry row) => string.Join("\t", new object[]
    {
        row.Class, row.Variant, row.Category?.Name, row.Type, row.Cost, row.Maximum, row.MaxLevel, row.Ranked,
        row.Defect, row.Hidden, row.ExcludeFromPool, row.Prerelease, row.Stat, row.Property, row.ForceProperty,
        row.Exclusions, row.Attribute, row.Foreground, row.Detail, row.Tile, row.BiomeTable
    });

    private static void VerifyMutations(bool chinese, string catalogPath, string gameData, string workshop, string auditPath)
    {
        string overlay = Path.Combine(Path.GetDirectoryName(catalogPath), "Mutations.QudZh.zh.xml");
        if (!File.Exists(overlay))
            return;

        var roots = (Dictionary<string, List<DataFile>>)typeof(DataManager).GetField("XMLFilesByRoot", PrivateStatic)
            .GetValue(null);
        var cacheFile = typeof(DataManager).GetMethod("CacheFile", PrivateStatic);
        var sort = typeof(DataManager).GetMethod("SortXMLRoots", PrivateStatic);
        var init = typeof(MutationFactory).GetMethod("Init", PrivateStatic);
        var mod = (ModInfo)FormatterServices.GetUninitializedObject(typeof(ModInfo));
        mod.ID = "sebastianwei_qudcn";
        mod.LoadOrder = 1;
        mod.Manifest = new ModManifest();
        var preview = (ModInfo)FormatterServices.GetUninitializedObject(typeof(ModInfo));
        preview.ID = "hallelujahjeff_qud_zh_harmony_preview";
        preview.LoadOrder = 2;
        preview.Manifest = new ModManifest();
        var files = new[] { "Mutations.xml", "HiddenMutations.xml" };
        XRLCore.DataPath = gameData;

        void Load(bool includeWorkshop, bool includePreview)
        {
            roots.Remove("mutations");
            foreach (string name in files)
            {
                cacheFile.Invoke(null, new object[] { Path.Combine(gameData, name), null });
                if (includeWorkshop)
                    cacheFile.Invoke(null, new object[] { Path.Combine(workshop, name), mod });
            }
            if (includePreview)
                cacheFile.Invoke(null, new object[] { overlay, preview });
            sort.Invoke(null, null);
            var paths = roots["mutations"];
            Check(paths.Any(file => file.Path == overlay) == (includePreview && chinese),
                "Mutation XML registered for the wrong language.");
            if (includePreview && chinese)
                Check(paths.Last().Mod == preview, "Mutation increment did not load after the language pack.");
            TemplateFactory.Repository.Clear();
            init.Invoke(null, null);
        }

        Load(false, false);
        var stockRules = MutationFactory.AllMutationEntries().ToDictionary(row => row.Name, MutationRules);
        string original = new UnstableGenome().GetDescription();
        Check(original.Contains("33%") && original.Contains("3 random mutations"), "Stock mutation fixture did not render.");
        if (!chinese)
        {
            Load(false, true);
            Check(new UnstableGenome().GetDescription() == original, "English fallback changed with the preview alone.");
        }

        Load(true, false);
        var inherited = MutationFactory.AllMutationEntries().ToDictionary(row => row.Name, row => row.GetDisplayName(false));
        string inheritedDescription = new UnstableGenome().GetDescription();
        string inheritedCategory = MutationFactory.GetCategories().Single(row => row.Name == "Morphotypes").DisplayName;
        Load(true, true);
        var entries = MutationFactory.AllMutationEntries().ToDictionary(row => row.Name);
        Check(entries.Count == 132 && stockRules.Count == entries.Count
            && inherited.Count == entries.Count && entries.All(pair =>
                stockRules[pair.Key] == MutationRules(pair.Value) && inherited[pair.Key] == pair.Value.GetDisplayName(false)),
            "A mutation identity, display name, or gameplay field changed.");
        var genome = new UnstableGenome();
        string description = genome.GetDescription();
        string morphotype = MutationFactory.GetCategories().Single(row => row.Name == "Morphotypes").DisplayName;
        Check(genome.GetMutationEntry().Cost == 3 && genome.GetMutationEntry().Maximum == 99,
            "Unstable Genome lost its cost or repeat-selection limit.");
        Check(chinese
            ? description == "每次购买这项变异，你都能额外获得一项变异，但它不会立刻显现。\n每次升级，你的基因组都有 33% 的概率失稳，让你从 3 项随机变异中选择一项。"
                && morphotype == "{{W|变异体质}}"
            : description == original && description == inheritedDescription && morphotype == inheritedCategory,
            "Wrong Unstable Genome description or morphotype category: " + description);

        var rays = Template.Get("Mutation", "Freezing Ray", "Description");
        string unnamedRay = rays.Build(stats => stats.Set("BodyPartName", "")).TrimEnd('\r', '\n');
        string face = chinese ? "{{Y|面部}}" : "{{Y|face}}";
        string namedRay = rays.Build(stats => stats.Set("BodyPartName", face)).TrimEnd('\r', '\n');
        Check(chinese ? unnamedRay == "你射出一道冰霜。" && namedRay == "你从{{Y|面部}}射出一道冰霜。"
            : namedRay.Contains(face) && !unnamedRay.Contains(face), "Wrong optional ray text: " + namedRay);
        var quickness = new HeightenedSpeed();
        foreach (int level in new[] { 1, 9 })
        {
            string quicknessLine = quickness.GetLevelText(level);
            Check(quicknessLine.Contains(quickness.GetSpeedBonus(level).ToString())
                && quicknessLine.Contains(chinese ? "迅捷" : "Quickness"), "Wrong level value or language: " + quicknessLine);
        }

        var audit = new List<string> { "Mutation,Field,Active" };
        foreach (var entry in XDocument.Load(overlay).Descendants("mutation"))
        {
            string name = (string)entry.Attribute("Name");
            foreach (var field in entry.Elements())
            {
                string key = field.Name.LocalName == "description" ? "Description" : "LevelText";
                Check(entries.ContainsKey(name), "Mutation increment refers to an unknown ID: " + name);
                if (chinese)
                    Check(Template.TryGet("Mutation", name, key, out var loaded) && loaded.Nodes.Count > 0,
                        "Mutation template was not loaded: " + name + "." + key);
                audit.Add("\"" + name.Replace("\"", "\"\"") + "\"," + key + "," + (chinese ? "zh" : "fallback"));
            }
        }
        File.WriteAllLines(auditPath, audit);
        System.Console.WriteLine("Stock mutation XML: 132 stable entries, " + (audit.Count - 1)
            + " audited text templates, native rendering and language filtering passed.");
    }
}
