using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using ConsoleLib.Console;
using HarmonyLib;
using XRL;
using XRL.CharacterBuilds.Qud;
using XRL.CharacterBuilds.Qud.UI;
using XRL.Language;
using XRL.UI;
using XRL.World;
using XRL.World.Parts.Mutation;

internal static partial class QuestPreviewProbe
{
    private sealed class RayMenuFixture : FreezingRay
    {
        public static readonly List<string> Choices = new List<string> { "Icy Vapor", "Icy Vapor Face", "Icy Vapor Feet" };
        public static readonly IRenderable Icon = new Renderable { Tile = "test" };

        public override List<string> GetVariants() => Choices;
        public override IRenderable GetIcon(string Variant) => Icon;

        public override bool TryGetVariantValidity(GameObject Object, string Variant, out string Message)
        {
            bool valid = Variant != Choices[1];
            Message = valid ? null : "{{R|fixture rejection}}";
            return valid;
        }
    }

    private sealed class StingerMenuFixture : Stinger
    {
        public List<string> Choices;
        public override List<string> GetVariants() => Choices;
        public override IRenderable GetIcon(string Variant) => RayMenuFixture.Icon;
    }

    private static List<(string Title, string[] Options, int Default, bool AllowEscape)> variantMenus;
    private static Queue<int> variantResults;
    private static int variantUpdates;

    private static int CaptureVariantMenu(string title, IReadOnlyList<string> options,
        IReadOnlyList<IRenderable> icons, int defaultSelected, bool allowEscape)
    {
        Check(icons.Count == options.Count && icons.All(icon => icon == RayMenuFixture.Icon),
            "A mutation variant icon or its position changed.");
        variantMenus.Add((title, options.ToArray(), defaultSelected, allowEscape));
        return variantResults.Dequeue();
    }

    [HarmonyPatch(typeof(Popup), nameof(Popup.PickOption))]
    private static class GameVariantMenuProbe
    {
        private static bool Prefix(string Title, IReadOnlyList<string> Options, IReadOnlyList<IRenderable> Icons,
            int DefaultSelected, bool AllowEscape, ref int __result)
        {
            if (variantMenus == null)
                return true;
            __result = CaptureVariantMenu(Title, Options, Icons, DefaultSelected, AllowEscape);
            return false;
        }
    }

    [HarmonyPatch(typeof(Popup), nameof(Popup.PickOptionAsync))]
    private static class ChargenVariantMenuProbe
    {
        private static bool Prefix(string Title, IReadOnlyList<string> Options, IReadOnlyList<IRenderable> Icons,
            int DefaultSelected, bool AllowEscape, ref Task<int> __result)
        {
            if (chargenMenus != null)
            {
                Check(AllowEscape && DefaultSelected == 0, "A customization option changed its original selection controls.");
                chargenMenus.Add((Title, Options.ToArray()));
                __result = Task.FromResult(chargenResults.Dequeue());
                return false;
            }
            if (variantMenus == null)
                return true;
            __result = Task.FromResult(CaptureVariantMenu(Title, Options, Icons, DefaultSelected, AllowEscape));
            return false;
        }
    }

    [HarmonyPatch]
    private static class ChargenVariantUpdateProbe
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.Method(typeof(QudMutationsModuleWindow), nameof(QudMutationsModuleWindow.UpdateDataFromNodes)),
            AccessTools.Method(typeof(QudMutationsModuleWindow), nameof(QudMutationsModuleWindow.UpdateControls)),
        };

        private static bool Prefix()
        {
            if (variantMenus == null)
                return true;
            variantUpdates++;
            return false;
        }
    }

    private static void VerifyVariantMenus(bool chinese, string catalog, string gameData, string workshop, string auditPath)
    {
        const string scope = "HallelujahJeff.QudZh.MutationVariants";
        if (!XElement.Load(catalog).Elements("string").Any(row => (string)row.Attribute("Context") == scope))
            return;
        var blueprintField = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        var oldFactory = blueprintField.GetValue(null);
        var factory = new GameObjectFactory();
        blueprintField.SetValue(null, factory);
        try
        {
            var stingers = new Dictionary<string, string>
            {
                ["Stinger Poison"] = "尾刺（致毒型）", ["Stinger Paralysis"] = "尾刺（麻痹型）",
                ["Stinger Confusion"] = "尾刺（混乱型）",
            };
            var rayIDs = RayMenuFixture.Choices.Concat(new[] { "Ghostly Flames", "Ghostly Flames Face", "Ghostly Flames Feet" });
            var inheritedHorns = new[] { "Horns", "Horns Single", "Horns Casque", "Horns Antlers", "Horns Spiral" };
            var inheritedBeaks = new[] { "Beak", "Beak Bill", "Beak Rostrum", "Beak Frill", "Beak Proboscis" };
            var inherited = new HashSet<string>(inheritedHorns.Concat(inheritedBeaks));
            var ids = new HashSet<string>(rayIDs.Concat(stingers.Keys).Concat(inherited));
            using var itemReader = XmlReader.Create(Path.Combine(gameData, "ObjectBlueprints", "Items.xml"),
                new XmlReaderSettings { CheckCharacters = false });
            var stockObjects = XElement.Load(itemReader);
            var translatedObjects = XElement.Load(Path.Combine(workshop, "Items.xml")).Elements("object")
                .Where(row => inherited.Contains((string)row.Attribute("Name")))
                .ToDictionary(row => (string)row.Attribute("Name"));
            Check(translatedObjects.Count == inherited.Count, "An inherited Workshop variant name is missing.");
            string RenderName(XElement row) => (string)row.Elements("part")
                .Single(part => (string)part.Attribute("Name") == "Render").Attribute("DisplayName");
            foreach (var row in stockObjects.Elements("object").Where(node => ids.Contains((string)node.Attribute("Name"))))
            {
                string id = (string)row.Attribute("Name");
                var blueprint = new GameObjectBlueprint { Name = id, Tags = new Dictionary<string, string>() };
                var armor = row.Elements("part").SingleOrDefault(node => (string)node.Attribute("Name") == "Armor");
                if (armor != null)
                    blueprint.Parts["Armor"] = new GamePartBlueprint("Armor")
                    {
                        Parameters = new Dictionary<string, string> { ["WornOn"] = (string)armor.Attribute("WornOn") },
                    };
                var name = row.Elements("tag").SingleOrDefault(node => (string)node.Attribute("Name") == "VariantName");
                if (name != null)
                    blueprint.Tags["VariantName"] = (string)name.Attribute("Value");
                if (inherited.Contains(id))
                    blueprint.Parts["Render"] = new GamePartBlueprint("Render")
                    {
                        Parameters = new Dictionary<string, string>
                        {
                            ["DisplayName"] = RenderName(chinese ? translatedObjects[id] : row)
                        },
                    };
                factory.Blueprints.Add(id, blueprint);
            }
            Check(factory.Blueprints.Count == ids.Count, "Missing stock variant blueprints.");

            // Keep chargen's title lookup on its existing native Workshop context.
            if (chinese)
            {
                var contexts = new HashSet<string>
                {
                    "Chargen Mutations Variant Popup Title", "FlamingRay Chargen Variant", "FreezingRay Chargen Variant",
                };
                var nativeStrings = XElement.Load(Path.Combine(workshop, "Strings.xml")).Elements("string")
                    .Where(row => contexts.Contains((string)row.Attribute("Context"))).ToArray();
                Check(nativeStrings.Length == contexts.Count, "Missing Workshop mutation contexts.");
                using var xml = new XmlDataHelper(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
                    new XElement("strings", new XAttribute("Encoding", "utf-8"), nativeStrings).ToString())));
                StringsLoader.HandleStringsNode(xml);
            }
            string title = chinese ? "选择变体" : "Choose variant";
            string[] rayLabels = chinese ? new[] { "双手", "面部", "双脚" } : new[] { "Hands", "Face", "Feet" };
            var ray = new RayMenuFixture();
            variantMenus = new List<(string, string[], int, bool)>();
            variantResults = new Queue<int>(new[] { 1, 2, -1 });
            Check(ray.SelectVariant(null, false) && ray.Variant == RayMenuFixture.Choices[2] && ray.BodyPartType == "Feet",
                "Gameplay selection did not retain the original blueprint and body slot.");
            Check(!ray.SelectVariant(null) && ray.Variant == RayMenuFixture.Choices[2]
                && variantMenus.Count == 3 && variantMenus.Select(menu => menu.Default).SequenceEqual(new[] { 0, 1, 0 })
                && variantMenus.Select(menu => menu.AllowEscape).SequenceEqual(new[] { false, false, true }),
                "Gameplay option rejection, focus or cancellation changed.");
            Check(variantMenus.All(menu => menu.Title == title && menu.Options[0] == rayLabels[0]
                && menu.Options[1].Contains(rayLabels[1] + "}}\n{{R|fixture rejection}}")
                && menu.Options[2] == rayLabels[2]), "Wrong gameplay mutation option display: "
                + string.Join(" | ", variantMenus[0].Options));

            variantMenus.Clear();
            variantResults = new Queue<int>(new[] { 1, -1 });
            var node = new QudMutationsModuleWindow.MLNode { Exemplar = ray };
            var window = (QudMutationsModuleWindow)FormatterServices.GetUninitializedObject(typeof(QudMutationsModuleWindow));
            AccessTools.Field(typeof(QudMutationsModuleWindow), "selectedNode").SetValue(window, node);
            window.SelectVariant();
            window.SelectVariant();
            Check(node.Variant == RayMenuFixture.Choices[1] && variantUpdates == 2 && ray.Variant == RayMenuFixture.Choices[2],
                "Chargen selection did not preserve its stock accepted or canceled callback.");
            Check(variantMenus.Count == 2 && variantMenus.All(menu => menu.Title == title && menu.AllowEscape
                && menu.Default == 0 && menu.Options.SequenceEqual(rayLabels)), "Wrong chargen popup options or original title.");

            var audit = new List<string> { "Path,Blueprint,Display" };
            var stinger = new Stinger();
            foreach (var item in stingers)
            {
                stinger.SetVariant(item.Key);
                string raw = factory.Blueprints[item.Key].Tags["VariantName"];
                string display = stinger.GetDisplayName();
                Check(stinger.Variant == item.Key && stinger.GetVariantName() == raw && display == (chinese ? item.Value : raw),
                    "Stinger display changed its blueprint or raw name: " + display);
                audit.Add($"display,{item.Key},{display}");
            }
            var stingerMenu = new StingerMenuFixture { Choices = stingers.Keys.ToList() };
            var stingerLabels = stingers.Select(item => (chinese ? item.Value : factory.Blueprints[item.Key].Tags["VariantName"])).ToArray();
            variantMenus.Clear();
            variantResults = new Queue<int>(new[] { 2, 0 });
            Check(stingerMenu.SelectVariant(null) && stingerMenu.Variant == stingerMenu.Choices[2],
                "The in-game stinger menu lost its original blueprint outcome.");
            var stingerNode = new QudMutationsModuleWindow.MLNode { Exemplar = stingerMenu };
            AccessTools.Field(typeof(QudMutationsModuleWindow), "selectedNode").SetValue(window, stingerNode);
            window.SelectVariant();
            Check(stingerNode.Variant == stingerMenu.Choices[0] && stingerMenu.Variant == stingerMenu.Choices[2]
                && variantMenus.Count == 2 && variantMenus.All(menu => menu.Options.SequenceEqual(stingerLabels)),
                "The stock stinger menus changed the listed variants or selected blueprint: "
                + string.Join(" / ", variantMenus.SelectMany(menu => menu.Options)));
            for (int i = 0; i < stingerLabels.Length; i++)
                audit.Add($"both menus,{stingerMenu.Choices[i]},{stingerLabels[i]}");
            var flame = new FlamingRay();
            foreach (string id in rayIDs.Skip(3))
            {
                flame.SetVariant(id);
                string raw = flame.BodyPartType;
                string bodyPart = rayLabels[Array.IndexOf(new[] { "Hands", "Face", "Feet" }, raw)];
                string shown = flame.GetDisplayName(Variant: VariantDisplay.Annotation);
                Check(shown.EndsWith("(" + bodyPart + ")") && flame.Variant == id,
                    "Flaming Ray annotation lost its display part or changed its slot: " + shown);
                string listName = flame.GetCreateCharacterDisplayName();
                Check(listName.EndsWith(chinese ? "（" + bodyPart + "）" : "(" + bodyPart + ")"),
                    "Flaming Ray list display kept the raw slot: " + listName);
                audit.Add($"annotation,{id},{shown}");
            }
            var summary = new QudMutationModuleDataRow { Mutation = "Freezing Ray", Variant = RayMenuFixture.Choices[1] };
            Check(summary.DisplayName.EndsWith("(" + rayLabels[1] + ")") && summary.Variant == RayMenuFixture.Choices[1],
                "Chargen summary row bypassed the translated annotation: " + summary.DisplayName);
            var frost = new FreezingRay();
            for (int i = 0; i < RayMenuFixture.Choices.Count; i++)
            {
                frost.SetVariant(RayMenuFixture.Choices[i]);
                string listName = frost.GetCreateCharacterDisplayName();
                Check(listName.EndsWith(chinese ? "（" + rayLabels[i] + "）" : "(" + rayLabels[i] + ")"),
                    "Freezing Ray list display kept the raw slot: " + listName);
            }
            factory.Blueprints["Fixture Stinger"] = new GameObjectBlueprint
            {
                Tags = new Dictionary<string, string> { ["VariantName"] = "Fixture venom" },
            };
            stinger.SetVariant("Fixture Stinger");
            Check(stinger.GetDisplayName() == "Fixture venom", "An unknown modded variant label changed.");
            var horns = new MultiHorns();
            var originalName = AccessTools.DeclaredField(typeof(BaseMutation), "_DisplayName");
            foreach (var (raw, presented) in new[] {
                ("Triple Horn", "三支角"), ("Horns", "犄角"), ("Antlers", "鹿角"), ("Horn", "独角"),
                ("Custom Horn", "Custom Horn"),
            })
            {
                horns.SetDisplayName(raw);
                var expected = chinese ? presented : raw;
                Check(horns.GetDisplayName() == expected && horns.GetDisplayName(true) == expected
                    && (string)originalName.GetValue(horns) == raw,
                    "The stock MultiHorns title changed its stored name or missed the display route: " + raw);
            }
            var otherHorns = new Horns();
            otherHorns.SetDisplayName("Horns");
            Check(otherHorns.GetDisplayName() == "Horns", "A different mutation used the MultiHorns title lookup.");
            Console.WriteLine("MultiHorns titles: all four stored names, base-name requests, custom and other mutation names.");
            var broken = MutationFactory.GetMutationEntryByName("Unstable Genome");
            string previousClass = broken.Class;
            try
            {
                broken.Class = "FixtureMissingMutationType";
                var unknown = new QudMutationModuleDataRow { Mutation = broken.Name };
                Check(unknown.DisplayName == (chinese ? broken.GetDisplayName(false) : broken.Name),
                    "A missing generic mutation did not use its localized entry fallback: " + unknown.DisplayName);
            }
            finally
            {
                broken.Class = previousClass;
            }
            for (int i = 0; i < RayMenuFixture.Choices.Count; i++)
                audit.Add($"both menus,{RayMenuFixture.Choices[i]},{rayLabels[i]}");
            void VerifyInherited(BaseMutation mutation, IEnumerable<string> names)
            {
                foreach (string id in names)
                {
                    mutation.SetVariant(id);
                    string original = mutation.GetVariantName();
                    string shown = mutation.GetCreateCharacterDisplayName();
                    Check(shown == original && mutation.Variant == id
                        && System.Text.RegularExpressions.Regex.IsMatch(shown, @"[\u3400-\u9fff]") == chinese,
                        "The original blueprint display route changed: " + id + " | " + shown);
                    audit.Add($"inherited,{id},{shown}");
                }
            }
            VerifyInherited(new Horns(), inheritedHorns);
            VerifyInherited(new Beak(), inheritedBeaks);
            File.WriteAllLines(auditPath, audit);
            System.Console.WriteLine("Mutation variant menus: nine translated and ten inherited variant displays, "
                + "acceptance, rejection, cancel, chargen summary and custom labels passed.");
        }
        finally
        {
            variantMenus = null;
            variantResults = null;
            variantUpdates = 0;
            blueprintField.SetValue(null, oldFactory);
        }
    }
}
