using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Collections;
using XRL.Language;
using XRL.Templates;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;
using XRL.World.Text;

internal static partial class QuestPreviewProbe
{
    private static RunOver archiveRunOver;
    private static string archiveRunOverLabel;
    private static int archiveRunOverPickerCalls;
    private static bool archiveRunOverPickerArguments;

    private static bool CaptureArchiveRunOverPicker(IComponent<GameObject> __instance, int Length, AllowVis VisLevel,
        Predicate<GameObject> Filter, bool IgnoreSolid, bool IgnoreLOS, bool RequireCombat, bool BlackoutStops,
        GameObject Attacker, GameObject Projectile, string Label, bool Snap, bool Locked, ref List<Cell> __result)
    {
        if (!ReferenceEquals(__instance, archiveRunOver))
            return true;
        archiveRunOverPickerCalls++;
        archiveRunOverLabel = Label;
        archiveRunOverPickerArguments = Length == archiveRunOver.MaxTargetDistance && VisLevel == AllowVis.OnlyVisible
            && Filter != null && ReferenceEquals(Filter.Target, archiveRunOver) && Filter.Method.Name == "ValidChargeTarget"
            && !IgnoreSolid && !IgnoreLOS && RequireCombat && !BlackoutStops && ReferenceEquals(Attacker, archiveRunOver.ParentObject)
            && Projectile == null && !Snap && Locked;
        __result = null;
        return false;
    }

    private sealed class ArchiveRermadonChord : RermadonChord
    {
        internal int Bonus;
        internal int Reads;

        public override int ResistBonus
        {
            get
            {
                Reads++;
                return Bonus;
            }
        }
    }

    private sealed class ArchiveNephalChord : INephalChord
    {
        public override string Source => "Rermadon";
        public override string SourceName => "和弦试样";
        public override void AppendRules(TextBuilder Postfix) => Postfix.Append("\n• fixture rule");
    }

    private static void VerifyCreaturePartArchive(bool chinese)
    {
        var owner = CookbookObject("Fixture Archive Slog", "心智试样");
        var actor = CookbookObject("Fixture Archive Actor", "旅人");
        const string typed = "=subject.T= =verb:are= insensible to your blandishments.";
        const string conviction = "=subject.T's= commitment to =pronouns.possessive= cause is unwavering.";
        const string mind = "The place where a mind should be is blank and smooth in =subject.t=.";
        const string fallback = "The tonic has no effect on =subject.t=.";
        var resistant = new CannotBeInfluenced
        {
            ParentObject = owner,
            Messages = "Proselytize::" + typed + ";;Conviction::" + conviction + ";;Mind::" + mind + ";;default::" + fallback,
        };
        foreach (var (type, raw, localized) in new[] {
            ("Proselytize", typed, "心智试样对你的花言巧语毫无反应。"),
            ("Conviction", conviction, "心智试样始终忠于自己的信念，毫不动摇。"),
            ("Mind", mind, "心智试样理应有心智的地方，只有一片光滑的空白。"),
            ("custom", fallback, "这剂补剂对心智试样毫无作用。"),
        })
        {
            var message = Event.New("CanBeInfluenced", "Type", type);
            Check(!resistant.FireEvent(message), "The original influence prohibition was removed.");
            string selected = message.GetStringParameter("Message");
            string rendered = chinese && selected != null ? GameText.VariableReplace(selected, owner, actor, StripColors: true) : selected;
            Check(chinese ? rendered == localized : selected == raw,
                "The original typed/default refusal or the subject rendered incorrectly: " + rendered);
        }
        resistant.Messages = "custom::custom refusal";
        var noMatch = Event.New("CanBeInfluenced", "Type", "missing", "Message", "prior message");
        Check(!resistant.FireEvent(noMatch) && noMatch.GetStringParameter("Message") == "prior message",
            "Missing influence text did not preserve the original incoming message.");
        System.Console.WriteLine("Influence refusal archive: original type and default branches, subject expansion and missing fallback.");

        foreach (var (inventory, equipment, raw, localized) in new[] {
            (true, true, "Inventory and equipment immune to rusting", "随身物品和装备都不会生锈"),
            (true, false, "Inventory immune to rusting", "随身物品不会生锈"),
            (false, true, "Equipment immune to rusting", "装备不会生锈"),
            (false, false, "Equipment immune to rusting", "装备不会生锈"),
        })
        {
            var part = new Galvanized { ParentObject = owner, Inventory = inventory, Equipment = equipment };
            foreach (var subject in new[] { owner, null })
            {
                var description = new GetShortDescriptionEvent { Object = subject };
                description.Postfix.Append("fixture");
                part.HandleEvent(description);
                string display = chinese && subject != null ? localized : raw;
                Check(description.Postfix.ToString() == "fixture\n{{rules|" + display + "}}",
                    "The rust rules lost the original selection, wrapper or raw cache path.");
            }
        }
        System.Console.WriteLine("Galvanized archive: all original rust rules, visible descriptions and unowned cache.");

        var chord = new ArchiveNephalChord { ParentObject = owner };
        var look = new GetShortDescriptionEvent { Object = owner };
        look.Postfix.Append("fixture");
        chord.HandleEvent(look);
        string header = chinese ? "这生物在 {{rermadon|和弦试样}} 的和弦中熊熊燃烧。"
            : "This creature burns bright in the chord of {{rermadon|和弦试样.}}";
        Check(look.Postfix.ToString() == "fixture\n{{rules|" + header + "\n• fixture rule}}",
            "The original chord header lost its source, selected color, trailing rule or outer wrapper.");
        System.Console.WriteLine("Nephal chord archive: original source color, authored name, rule continuation and English header.");

        var gigantic = new Gigantism { ParentObject = owner };
        var large = new GetShortDescriptionEvent { Object = owner };
        gigantic.HandleEvent(large);
        string size = chinese ? "体型异常巨大。" : owner.Itis + " unusually large.";
        owner.SetIntProperty("GigantismNoShortDescription", 1);
        var hidden = new GetShortDescriptionEvent { Object = owner };
        gigantic.HandleEvent(hidden);
        Check(large.Base.ToString() == size && hidden.Base.Length == 0,
            "The original gigantism inspection lost its visible text or suppression flag.");
        System.Console.WriteLine("Gigantism inspection archive: original suppression, localized size and English pronoun.");

        string PartName(string key, string name) => key.StartReplace()
            .SetArgument("part", new BodyPart { Name = name }).ToString();
        Check(PartName("=part.name:reviewZh=", "left arm") == (chinese ? "左手臂" : "left arm")
            && PartName("=part.Name:reviewZh=", "opal fin") == "Opal fin"
            && PartName("=part.name=", "left arm") == "left arm",
            "The body-part name changed an untagged or authored name, capitalization or locale.");
        System.Console.WriteLine("Body-part noun archive: native named slot, capitalization, authored and untagged fallback.");

        var level = AccessTools.DeclaredMethod(typeof(MultiHorns), nameof(MultiHorns.ChangeLevel), new[] { typeof(int) });
        var remember = AccessTools.DeclaredMethod(typeof(MultiHornsEquipmentArchivePatch), nameof(MultiHornsEquipmentArchivePatch.Remember));
        Check(PatchProcessor.GetCurrentInstructions(level).Count(op => op.Calls(remember)) == 1,
            "The original multihorns naming slot missed its saved display identity.");
        foreach (var (source, translated) in new[] { ("horn", "角"), ("little horn", "小角"), ("horns", "犄角"), ("antlers", "鹿角"),
            ("custom antlers", "custom antlers") })
        {
            var equipment = CookbookObject("Horns Single", source);
            MultiHornsEquipmentArchivePatch.Remember(equipment);
            string Show(bool sort = false) => GetDisplayNameEvent.GetFor(equipment, source, ForSort: sort, AsIfKnown: true, NoConfusion: true);
            Check(Show() == (chinese ? translated : source) && Show(sort: true) == source && equipment.Render.DisplayName == source,
                "A generated horn lost its displayed or saved name: " + source);
            equipment.SetIntProperty("Renamed", 1);
            Check(Show() == source, "A marked custom horn name was overwritten.");
        }
        System.Console.WriteLine("Multihorns equipment archive: original naming slot, four forms, raw sort key and authored names.");

        var before = DateTime.Now;
        string time = Strings._T("Core GameEnd DateTime", "This game ended on =longDate= at =longTime=.").ToString();
        var after = DateTime.Now;
        var culture = chinese ? CultureInfo.GetCultureInfo("zh-CN") : Translator.CultureInfo;
        Check((time.Contains(before.ToString("T", culture)) || time.Contains(after.ToString("T", culture)))
            && (chinese ? !time.Contains("This game ended on") && HasChinese(time) : time.StartsWith("This game ended on", StringComparison.Ordinal)),
            "The original final score timestamp did not use its language's clock: " + time);
        Check(time.Contains(before.ToString("D", culture)) || time.Contains(after.ToString("D", culture)),
            "The original final score timestamp did not use its language's long date: " + time);
        System.Console.WriteLine("End date archive: original score template uses the active language's long-date format.");
        System.Console.WriteLine("End time archive: original score template uses the active language's long-time format.");
    }

    private static void WithArchiveNeuterGender(Action verify)
    {
        var saved = (Gender.Genders, Gender.DefaultNeuter);
        try
        {
            var neuter = new Gender("neuter", _Subjective: "it", _Objective: "it", _PossessiveAdjective: "its",
                _Reflexive: "itself");
            Gender.Genders = new StringMap<Gender> { ["neuter"] = neuter };
            Gender.DefaultNeuter = neuter;
            verify();
        }
        finally
        {
            (Gender.Genders, Gender.DefaultNeuter) = saved;
        }
    }

    private static Template LoadArchiveMineTemplate(bool chinese, string catalog, string gameData, string command)
    {
        string path = chinese ? Path.Combine(Path.GetDirectoryName(catalog), "ActivatedAbilities.QudZh.zh.xml")
            : Path.Combine(gameData, "ActivatedAbilities.xml");
        var description = XElement.Load(path).Elements("ability")
            .Single(row => (string)row.Attribute("Command") == command).Element("description");
        string id = "ActivatedAbility." + command;
        var root = new XElement("templates", new XAttribute("Encoding", "utf-8"),
            new XElement("template", new XAttribute("ID", id), description.Nodes()));
        var saved = TemplateFactory.Repository;
        try
        {
            TemplateFactory.Repository = new StringMap<Template>();
            using var xml = new XmlDataHelper(new MemoryStream(Encoding.UTF8.GetBytes(root.ToString())));
            TemplateFactory.HandleNodes(xml);
            return Template.Get(id);
        }
        finally
        {
            TemplateFactory.Repository = saved;
        }
    }

    private static void VerifyPartStatAndTargetArchive(bool chinese, string catalog, string gameData)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () => WithArchiveNeuterGender(() =>
        {
            VerifyCreaturePartArchive(chinese);
            const string command = "CommandPlaceMine";
            var template = LoadArchiveMineTemplate(chinese, catalog, gameData, command);
            foreach (var (payload, expected) in new[] { ("{{C|freeze}} ", "III 型{{C|冷冻}}"), ("custom mine ", "custom mine  mk III") })
            {
                var mine = new Miner { MineName = payload, MineType = "OriginalMine", MineTimer = "4", Mark = 3 };
                var values = new StatCollector { mode = "ability " + command };
                mine.CollectStats(values);
                string display = chinese ? expected : payload + " mk III";
                string description = template.Build(values);
                Check(values.Get("MineDisplayName") == display && description.Contains(display) && values.Get("MineName") == payload
                    && values.Get("MineType") == "OriginalMine" && values.Get("MineTimer") == "4"
                    && values.Get("MineMark") == "III" && values.Get("MineAn") == "a" && mine.MineName == payload && mine.Mark == 3,
                    "The mine description did not consume only the localized stock label: " + description);
            }

            foreach (int amount in new[] { 80, 0, -7 })
            {
                var chord = new ArchiveRermadonChord { Bonus = amount };
                using var rules = TextBuilder.Get();
                rules.Append("{{R|existing}}");
                chord.AppendRules(rules);
                string expected = chinese ? "\n• 全部抗性 +" + amount : "\n• +" + amount + " all resists";
                Check(rules.ToString() == "{{R|existing}}" + expected && chord.Reads == 1,
                    "The Rermadon rule changed its prefix, amount, or original bonus call: " + rules);
            }

            var picker = AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickLine));
            var stockTarget = AccessTools.DeclaredMethod(typeof(RunOver), nameof(RunOver.PickChargeTarget));
            var displayLabel = AccessTools.DeclaredMethod(typeof(RunOverPickerArchivePatch), nameof(RunOverPickerArchivePatch.Display));
            Check(PatchProcessor.GetCurrentInstructions(stockTarget).Count(op => op.Calls(displayLabel)) == 1,
                "The Run Over label was not attached to the original picker call.");
            var fixture = new Harmony("qudzh.fixture.runover-picker");
            fixture.Patch(picker, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureArchiveRunOverPicker)));
            try
            {
                archiveRunOver = new RunOver { Charging = 1, ParentObject = CookbookObject("Fixture Run Over", "driver") };
                archiveRunOverPickerCalls = 0;
                archiveRunOver.PickChargeTarget();
                archiveRunOver.Charging = 0;
                archiveRunOver.PickChargeTarget();
                Check(archiveRunOverPickerCalls == 1 && archiveRunOverPickerArguments && archiveRunOver.Charging == 0
                    && archiveRunOverLabel == (chinese ? "碾压" : "Run Over"),
                    "The original targeting gate, picker arguments, or translated title changed: " + archiveRunOverLabel);
            }
            finally
            {
                archiveRunOver = null;
                fixture.Unpatch(picker, HarmonyPatchType.Prefix, fixture.Id);
            }

            var original = CookbookObject("Fixture Copied Sludge", "{{Y|Monosludge}} Keeper");
            original.SetIntProperty("ProperNoun", 1);
            var sludge = new SoupSludge { ParentObject = original, MaxAdjectives = 0, ComponentLiquids = { "a", "b" } };
            original.AddPart(sludge, DoRegistration: false);
            var originalRoles = new SocialRoles { ParentObject = original };
            originalRoles.AddRole("Warden of Monosludge");
            original.AddPart(originalRoles, DoRegistration: false);
            sludge.CatalyzeName();
            string raw = original.Render.DisplayName;
            string role = originalRoles.RoleList.Single();
            var copy = CookbookObject("Fixture Copied Sludge", raw);
            copy.SetIntProperty("ProperNoun", 1);
            var copiedSludge = (SoupSludge)sludge.DeepCopy(copy);
            copy.AddPart(copiedSludge, DoRegistration: false);
            var copiedRoles = new SocialRoles { ParentObject = copy };
            copiedRoles.AddRole(role);
            copy.AddPart(copiedRoles, DoRegistration: false);
            string shown = GetDisplayNameEvent.GetFor(copy, raw, AsIfKnown: true, WithoutTitles: true);
            var show = new GetDisplayNameEvent { Object = copy, Visible = true };
            show.DB.Reset();
            copiedRoles.HandleEvent(show);
            Check(raw == "{{Y|Disludge}} Keeper" && role == "Warden of Disludge"
                && shown == (chinese ? "{{Y|二相软泥}} Keeper" + StatusMark : raw)
                && show.DB.Titles.Single() == role
                && ArchiveNameProjection.CaptureGroup(show.DB)?.Names.Single() == (chinese ? "Warden of 二相软泥" + StatusMark : null)
                && copy.Render.DisplayName == raw && copiedSludge.ParentObject == copy
                && !ReferenceEquals(copiedSludge.ComponentLiquids, sludge.ComponentLiquids) && copiedSludge.ComponentLiquids.SequenceEqual(sludge.ComponentLiquids),
                "Copying a catalyzed sludge lost the projected name or role, or reused the component list.");
            if (chinese)
            {
                SludgeDisplayText.Remember(sludge, raw, "fixture for the source only");
                Check(SludgeDisplayText.Resolve(copiedSludge, raw) == shown, "The source and clone share the same display cache.");
            }
            Console.WriteLine("Archived part labels: native mine details, Rermadon resistance line, Run Over picker and independent sludge copies.");
        }), locale, standaloneOnly: true);
    }
}
