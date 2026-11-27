using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using Qud.UI;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Language;
using XRL.Liquids;
using XRL.World;
using XRL.World.Parts;
using XRL.World.Text.Delegates;

internal static partial class QuestPreviewProbe
{
    private static void VerifyNativeAddressDateArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
        {
            const string dateScope = "Achievement View - Unlocked date";
            const string rawDate = "Unlocked =time.fullDate=";
            var row = AccessTools.DeclaredMethod(typeof(AchievementViewRow), nameof(AchievementViewRow.SetAchievementData));
            Check(PatchProcessor.GetOriginalInstructions(row).Count(op => op.LoadsConstant(rawDate)) == 1,
                "The original achievement row no longer consumes the reviewed timestamp template.");
            var time = new DateTime(2026, 11, 27, 17, 46, 0);
            string stockDate = time.ToString("f", Translator.CultureInfo);
            string reviewDate = time.ToString("f", CultureInfo.GetCultureInfo("zh-CN"));
            string date = Strings._T(dateScope, rawDate).SetArgument("time", time).ToString();
            Check(date == (chinese ? "解锁日期：" + reviewDate : "Unlocked " + stockDate)
                && "=time.fullDate=".StartReplace().SetArgument("time", time).ToString() == stockDate,
                "The achievement timestamp or the original unreviewed timestamp changed: " + date);

            var previous = Gender.Genders;
            try
            {
                Gender.Genders = new StringMap<Gender> { ["neuter"] = previous["neuter"] };
                foreach (var (term, translated) in new[] {
                    ("friend", "朋友"), ("friends", "朋友们"), ("buck", "雄鹿"), ("my doe", "鹿姑娘"),
                    ("hartind", "哈廷德"), ("custom marshal", "custom marshal"),
                })
                {
                    const string fixtureGender = "fixture address";
                    Gender.Genders[fixtureGender] = new Gender(fixtureGender, _FormalAddressTerm: term);
                    var companion = CookbookObject("Fixture Address Recipient", "fixture guest");
                    companion.GenderName = fixtureGender;
                    companion.PronounSetName = "";
                    const string address = "=subject.formalAddressTerm=/=subject.FormalAddressTerm=";
                    string originalWord = companion.formalAddressTerm;
                    string originalCapitalized = companion.FormalAddressTerm;
                    string rendered = GameText.VariableReplace(address, companion);
                    string expected = chinese && term != "custom marshal" ? translated + "/" + translated
                        : originalWord + "/" + originalCapitalized;
                    Check(rendered == expected && companion.formalAddressTerm == originalWord
                        && companion.FormalAddressTerm == originalCapitalized,
                        "The real formal-address variable changed its provider data or custom term: " + rendered);
                }
            }
            finally
            {
                Gender.Genders = previous;
            }

            var responsible = CookbookObject("Fixture Responsible Coil", "brass test coil");
            string Render(string frame) => frame.StartReplace().SetArgument("responsible", responsible).ToString();
            const string damageSource = "=responsible.a.damage.source:long:withTitles=";
            const string reviewedSource = "=responsible.a.damage.source:reviewZh:long:withTitles=";
            string originalSource = Render(damageSource);
            string namedSource = Render("=responsible.name:long:withTitles=");
            Check(Render(reviewedSource) == (chinese ? namedSource : originalSource),
                "The reviewed damage variable did not choose the correct article policy.");

            const string rawDeath = "=target.It.does:were= =accidental.if:accidentally= killed =reflected.if:via reflected damage= by =responsible.a.damage.source:long:withTitles=.";
            if (chinese)
                Check(ClassicInterfaceText.Find("QudNativeReview Death Message", rawDeath)
                    ?.Contains(".a.damage.source:reviewZh:") == true,
                    "The active typed death string stripped its producer's review parameter.");
            const string copyDescription = "{{M|fixture temporal echo}}";
            responsible.SetStringProperty("PlayerCopy", "true");
            responsible.SetStringProperty("PlayerCopyDescription", copyDescription);
            Check(Render(damageSource) == copyDescription && Render(reviewedSource) == copyDescription,
                "The reviewed damage variable overwrote the original temporal-fugue description.");
            Console.WriteLine("Archived native displays: achievement timestamp, formal addresses, typed damage source and temporal copy.");
            VerifyNativeReplacerArchive(chinese, Path.GetDirectoryName(standalone));
            VerifyOffspringAndSpeciesArchive(chinese);
            VerifyRelativeDirectionsAndCategory(chinese);
            VerifyGlotrotVoiceArchive(chinese);
            VerifyGameStateReplacerArchive(chinese);
            VerifyShortCommandKeyArchive(chinese);
            VerifyRangeAndMuralArchive(chinese);
        }, locale, standaloneOnly: true);
    }

    private static void VerifyGlotrotVoiceArchive(bool chinese)
    {
        var saved = XRL.Rules.Stat.Rnd2;
        var filter = new XRL.World.Conversations.Parts.GlotrotFilter();
        var initial = new HashSet<char>();
        try
        {
            for (int seed = 0; seed < 16; seed++)
            {
                XRL.Rules.Stat.Rnd2 = new Random(seed);
                var stock = new Random(seed);
                bool hum = stock.Next(1, 101) <= 70;
                int repeats = stock.Next(3, 12);
                char opening = chinese ? (hum ? '嗯' : '咯') : (hum ? 'N' : 'G');
                string expected = opening + new string(chinese ? '嗯' : 'n', repeats) + (chinese ? "。" : ".");
                initial.Add(opening);
                using var text = XRL.World.Text.TextBuilder.Get().Append("Prior conversation text.");
                Check(filter.HandleEvent(new XRL.World.Conversations.PrepareTextEvent { Text = text })
                    && text.ToString() == expected && XRL.Rules.Stat.Rnd2.Next() == stock.Next(),
                    "The original Glotrot filter did not clear the prior line or preserve its two cosmetic draws: " + text);
            }
            Check(initial.Count == 2, "The Glotrot fixture did not exercise both original voice branches.");
        }
        finally
        {
            XRL.Rules.Stat.Rnd2 = saved;
        }
        Console.WriteLine("Glotrot dialogue voice: both original first sounds, identical cosmetic draws, native text replacement and English fallback.");
    }

    private static void VerifyOffspringAndSpeciesArchive(bool chinese)
    {
        var previous = Gender.Genders;
        try
        {
            const string gender = "fixture offspring";
            Gender.Genders = new StringMap<Gender> { ["neuter"] = previous["neuter"] };
            foreach (var (source, display) in new[] {
                ("child", "孩子"), ("children", "孩子们"), ("son", "儿子"), ("sons", "儿子们"),
                ("daughter", "女儿"), ("daughters", "女儿们"), ("young skimmer", "young skimmer"),
            })
            {
                Gender.Genders[gender] = new Gender(gender, _OffspringTerm: source);
                var speaker = CookbookObject("Offspring address fixture", "offspring fixture");
                speaker.GenderName = gender;
                speaker.PronounSetName = "";
                string raw = speaker.offspringTerm + "/" + speaker.OffspringTerm;
                string text = GameText.VariableReplace("=subject.offspringTerm=/=subject.OffspringTerm=", speaker);
                Check(text == (chinese && source != display ? display + "/" + display : raw)
                    && speaker.offspringTerm == source, "The offspring address changed its pronoun-provider term or authored fallback: " + text);
            }
        }
        finally
        {
            Gender.Genders = previous;
        }
        Console.WriteLine("Offspring address archive: six stock terms and plurals, both capitalizations, unchanged provider and authored fallback.");

        var species = CookbookObject("Merchant species fixture", "customer fixture");
        species.GenderName = "neuter";
        species.PronounSetName = "";
        species.SetStringProperty("Species", "human");
        var originalCore = XRL.Core.XRLCore.Core;
        var core = Blank<XRL.Core.XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer { _Body = species };
        try
        {
            XRL.Core.XRLCore.Core = core;
            const string raw = "Welcome, =player.species=. What do you desire?";
            string greeting = Strings._T("Village merchant conversation intro", raw).ToString();
            Check(greeting == (chinese ? "欢迎你，人类。想要点什么？" + StatusMark : "Welcome, human. What do you desire?")
                && GameText.VariableReplace("=subject.species=", species) == "human" && species.GetSpecies() == "human",
                "The native merchant greeting missed the reviewed species or changed the untagged source: " + greeting);
            Check(GameText.VariableReplace("=subject.name=", species) == (chinese ? "你" : species.GetPronounProvider().Subjective),
                "The active generic name variable lost the second-person player form.");
            species.SetStringProperty("Species", "custom river creature");
            Check(GameText.VariableReplace("=subject.Species:reviewZh=", species) == "Custom river creature",
                "The species replacer lost the original capitalization or custom fallback.");
        }
        finally
        {
            XRL.Core.XRLCore.Core = originalCore;
        }
        Console.WriteLine("Species archive: native village merchant greeting, tagged species projection, untagged and authored fallback.");
        Console.WriteLine("Target name variable: active generic name path keeps the native player-reference gate.");
    }

    private static void VerifyRelativeDirectionsAndCategory(bool chinese)
    {
        var subject = CookbookObject("Relative direction actor fixture", "fixture observer");
        var target = CookbookObject("Relative direction target fixture", "fixture target");
        subject.GenderName = target.GenderName = "neuter";
        subject.PronounSetName = target.PronounSetName = "";
        var zone = new Zone(4, 4) { ZoneID = "JoppaWorld.4.5.1.1.10" };
        subject.Physics = new XRL.World.Parts.Physics { ParentObject = subject, _CurrentCell = zone.GetCell(2, 2) };
        target.Physics = new XRL.World.Parts.Physics { ParentObject = target, _CurrentCell = zone.GetCell(3, 2) };
        string Relative(string options) => ("=subject.to.its.direction:general" + options + "#other=")
            .StartReplace().SetSubject(subject).SetArgument("other", target).ToString();
        string fromEast = Relative("");
        Check(fromEast.Length > 0 && Relative(":reviewZhLocation") == (chinese ? "东边的" : fromEast),
            "The native two-object direction missed the reviewed east fragment.");
        target.Physics._CurrentCell = subject.CurrentCell;
        Check(Relative(":reviewZhLocation") == "" && Relative("") == "", "The two-object direction did not omit the same cell.");
        string Incoming(string options, string direction) => ("=subject.from.its.direction:ifAny" + options + "#heading=")
            .StartReplace().SetSubject(subject).SetArgument("heading", direction).ToString();
        Check(Incoming(":reviewZhSource", "E") == (chinese ? "从东边" : Incoming("", "E"))
            && Incoming(":reviewZhSource", ".") == "" && Incoming(":reviewZhSource", "?") == "",
            "The native incoming direction lost its heading or optional fragment.");
        Console.WriteLine("Relative directions: tagged object pair and incoming source, cardinal direction, same cell and optional suppression.");

        subject.SetIntProperty("Creature", 1);
        string category = GameText.VariableReplace("=subject.this.category=", subject);
        var shield = CookbookObject("Classifier shield fixture", "fixture shield");
        shield.GenderName = "neuter";
        shield.PronounSetName = "";
        shield.AddPart(new XRL.World.Parts.Shield(), DoRegistration: false);
        Check(category == (chinese ? "这种生物" : "this creature")
            && GameText.VariableReplace("=subject.this.category=", shield) == (chinese ? "这面盾牌" : "this shield"),
            "The original category outlet lost an indexed category or applied the wrong classifier.");
        Console.WriteLine("Descriptive categories: original creature and shield lookups consume the indexed category nouns and classifiers.");
    }

    private static void VerifyNativeReplacerArchive(bool chinese, string bundle)
    {
        var previous = Gender.Genders;
        var carrier = CookbookObject("Fixture Replacer Owner", "{{G|巡守}}");
        try
        {
            const string gender = "fixture sibling";
            Gender.Genders = new StringMap<Gender> { ["neuter"] = previous["neuter"] };
            foreach (var (source, display) in new[] { ("sib", "同胞"), ("siblings", "同胞们"), ("brother", "兄弟"),
                ("brothers", "兄弟们"), ("sister", "姐妹"), ("sisters", "姐妹们"), ("crew member", "crew member") })
            {
                Gender.Genders[gender] = new Gender(gender, _SiblingTerm: source);
                var speaker = CookbookObject("Fixture Sibling Speaker", "ritual companion");
                speaker.GenderName = gender;
                speaker.PronounSetName = "";
                string original = speaker.siblingTerm + "/" + speaker.SiblingTerm;
                string shown = GameText.VariableReplace("=subject.siblingTerm=/=subject.SiblingTerm=", speaker);
                Check(shown == (chinese && source != "crew member" ? display + "/" + display : original),
                    "Water-ritual sibling address changed its provider, plurality or authored fallback: " + shown);
            }
        }
        finally
        {
            Gender.Genders = previous;
            carrier.GenderName = "neuter";
        }
        Console.WriteLine("Sibling address archive: native terms, plurality, capitalization and authored address.");

        carrier.SetStringProperty("Species", "cat");
        const string species = "=subject.apparentSpecies:reviewZh=";
        Check(GameText.VariableReplace(species, carrier) == (chinese ? "猫" : "cat")
            && GameText.VariableReplace("=subject.apparentSpecies=", carrier) == "cat" && carrier.GetSpecies() == "cat",
            "The Dromad species variable changed its original value or ignored its reviewed locale.");
        carrier.SetStringProperty("Species", "custom river creature");
        Check(GameText.VariableReplace(species, carrier) == "custom river creature", "The species display changed a custom creature.");
        Console.WriteLine("Apparent species archive: real species variable, reviewed species and authored fallback.");

        var item = CookbookObject("Fixture Replacer Compass", "{{Y|罗盘}}");
        string Possessive(string parameters, GameObject owner) => ("=subject.the.name's.item" + parameters + "#item=")
            .StartReplace().SetSubject(owner).SetArgument("item", item).ToString();
        const string reviewed = ":reviewZh:asIfKnown";
        const string stock = ":asIfKnown";
        Check(chinese ? Possessive(reviewed, carrier) == "{{G|巡守}}的{{Y|罗盘}}"
                && Possessive(reviewed, item) == "{{Y|罗盘}}" : Possessive(reviewed, carrier) == Possessive(stock, carrier),
            "The original damage item variable lost the possessor, item, or authored color.");
        item.HasProperName = true;
        Check(chinese ? Possessive(reviewed, carrier) == "{{Y|罗盘}}" : Possessive(reviewed, carrier) == Possessive(stock, carrier),
            "The original named item incorrectly kept a possessor.");
        Console.WriteLine("Possessive item archive: regular, self and proper objects, original colors and English fallback.");

        string Direction(string parameters, string direction) => ("=subject.formatDirection" + parameters + "#heading=")
            .StartReplace().SetSubject(carrier).SetArgument("heading", direction).ToString();
        Check(Direction(":reviewZhLocation", "E") == (chinese ? NativeParameterReplacers.AttributedPlace("E") : Direction("", "E"))
            && Direction(":reviewZhLocation:ifAny", "?") == "", "The original string direction failed its scoped or empty output.");
        Console.WriteLine("String direction archive: relative fragment, ifAny suppression and English fallback.");

        var blueprint = new GameObjectBlueprint { Name = "PrecisionForceLathe" };
        blueprint.Parts["Render"] = new GamePartBlueprint("Render")
        {
            Parameters = new Dictionary<string, string> { ["DisplayName"] = "{{Y|精密力车床}}" },
        };
        string blueprintName = "=item.displayName=".StartReplace().SetArgument("item", blueprint).ToString();
        Check(blueprintName == (chinese ? "{{Y|精密力场车床}}" : "{{Y|精密力车床}}") && blueprint.DisplayName() == "{{Y|精密力车床}}",
            "The native blueprint variable rewrote the asset or missed its reviewed label.");
        string Possession(string frame) => frame.StartReplace().SetArgument("item", blueprint).ToString();
        string possessive = chinese ? "{{Y|精密力场车床的}}" : Grammar.MakePossessive(blueprint.DisplayName());
        Check(Possession("=item.name's=") == possessive && Possession("=item.Name's=") == possessive
            && blueprint.DisplayName() == "{{Y|精密力车床}}", "The native Blueprint ownership variable lost its reviewed name, color or English fallback.");
        blueprint.Name = "Fixture unrelated blueprint";
        Check("=item.DisplayName=".StartReplace().SetArgument("item", blueprint).ToString() == "{{Y|精密力车床}}",
            "An item label leaked across blueprint identities.");
        const string authored = "{{C|fixture's books}}";
        blueprint = new GameObjectBlueprint { Name = "Fixture authored blueprint" };
        blueprint.Parts["Render"] = new GamePartBlueprint("Render")
        {
            Parameters = new Dictionary<string, string> { ["DisplayName"] = authored },
        };
        string authoredPossession = Possession("=item.name's=");
        Check(blueprint.DisplayName() == authored && authoredPossession == Grammar.MakePossessive(authored),
            "The typed Blueprint ownership variable changed an authored English name: " + authoredPossession);
        Console.WriteLine("Blueprint name archive: original name variable, reviewed blueprint identity, color and fallback.");
        Console.WriteLine("Possessive blueprint name archive: both native capitalizations, reviewed identity, preserved color and original authored grammar.");

        const string originalPool = "Moon and Sun. Wisdom and will.~May the earth yield for us this season.~Peace, =player.formalAddressTerm=.";
        string objects = Path.Combine(bundle, "QudZhBase.Objects.xml");
        if (!File.Exists(objects))
            return;
        string pool = chinese ? (string)XElement.Load(objects).Elements("object").Single(node => (string)node.Attribute("Name") == "Creature")
            .Descendants().Single(node => (string)node.Attribute("Name") == "SimpleConversation").Attribute("Value") : originalPool;
        carrier.SetStringProperty("SimpleConversation", pool);
        string greeting = GameObjectReplacers.SimpleConversation(new VariableContext(), carrier);
        Check(pool.Split('~').Contains(greeting) && (chinese ? HasChinese(greeting) : !HasChinese(greeting)),
            "The native simple response no longer consumes the published dialogue pool.");
        Console.WriteLine("Simple greeting archive: original random choice from the fresh stock dialogue pool.");
    }

    private static void VerifyShortCommandKeyArchive(bool chinese)
    {
        var key = AccessTools.DeclaredMethod(typeof(VariableReplacers), nameof(VariableReplacers.CommandKeyShort));
        var fallback = AccessTools.DeclaredMethod(typeof(ShortCommandKeyArchivePatch), nameof(ShortCommandKeyArchivePatch.TryAvailabilityLabel));
        Check(PatchProcessor.GetCurrentInstructions(key).Count(op => op.Calls(fallback)) == 1,
            "The native short key label bypassed its actual control-binding formatter.");
        foreach (var (binding, label) in new[] {
            ((string)null, "未绑定"),
            ("{{K|<nothing bound to this command>}}", "未绑定"),
            ("NEEDUICONTEXT", "按键暂不可用"),
        })
        {
            Check(ShortCommandKeyArchivePatch.TryAvailabilityLabel(binding, out string shown) == chinese
                && shown == (chinese ? "{{K|" + label + StatusMark + "}}" : null),
                "The short key failed its binding or context condition: " + shown);
        }
        Check(!ShortCommandKeyArchivePatch.TryAvailabilityLabel("Keyboard 1", out _), "The original bound key changed its normal path.");
        Console.WriteLine("Short command keys archive: exact native binding boundary, unbound and unavailable sentinels, and stock fallback.");
    }

    private static void VerifyRangeAndMuralArchive(bool chinese)
    {
        string Format(string key, int min, int max) => key.StartReplace()
            .SetArgument("min", min).SetArgument("max", max).ToString();
        const string stock = "=min.range:～#max=";
        const string ascending = "=min.range:～:ascending#max=";
        Check(Format(ascending, 3, 1) == (chinese ? "1～3" : "3～1")
            && Format(ascending, -4, -1) == "-4～-1" && Format(ascending, 2, 2) == "2"
            && Format(stock, 3, 1) == "3～1", "The reviewed numeric range changed an untagged or equal value.");
        Console.WriteLine("Ascending range archive: native reviewed interval, negative and identical bounds, original separators and English.");

        const string scope = "JournalAPI Last-Ditch MuralText from Accomplishment Text";
        const string frame = "=text|capitalize|secondToThirdPerson=";
        string old = The.Game.PlayerName;
        try
        {
            The.Game.PlayerName = "Traveler";
            string Build(string text) => Strings._T(scope, frame).SetArgument("text", text).ToString();
            Check(Build("You found a tomb.") == "Traveler found a tomb."
                && (!chinese || Build("你发现了一座墓。") == "Traveler发现了一座墓。"
                    && Build("你的故事广为流传。") == "Traveler的故事广为流传。"
                    && Build("你们走进了墓室。") == "Traveler走进了墓室。"),
                "The original journal mural fallback lost the player name, possessive form or existing English.");
        }
        finally
        {
            The.Game.PlayerName = old;
        }
        Console.WriteLine("Mural person archive: native last-ditch wording, proper name, possessive and original English.");
    }

    private static void VerifyGameStateReplacerArchive(bool chinese)
    {
        var game = The.Game;
        var original = game.StringGameState;
        var liquids = AccessTools.DeclaredField(typeof(LiquidVolume), "_Liquids");
        object originalLiquids = liquids.GetValue(null);
        const string village = "Fixture Glassbank";
        try
        {
            var water = new BaseLiquid { ID = "water", Blueprint = Blank<LiquidBlueprint>() };
            water.Blueprint.DisplayName = "{{B|淡水}}";
            var honey = new BaseLiquid { ID = "honey", Blueprint = Blank<LiquidBlueprint>() };
            honey.Blueprint.DisplayName = "{{Y|蜂蜜}}";
            var sap = new BaseLiquid { ID = "sap", Blueprint = Blank<LiquidBlueprint>() };
            sap.Blueprint.DisplayName = "{{W|树液}}";
            liquids.SetValue(null, new StringMap<BaseLiquid> { ["water"] = water, ["honey"] = honey, ["sap"] = sap });
            game.StringGameState = new Dictionary<string, string> {
                ["GlotrotCure1"] = "honey", ["GlotrotCure3"] = "sap", ["IronshankCure"] = "water",
                ["villageZeroName"] = "{{g|" + village + "}}",
            };
            Check("=GR1=/=IS1=".StartReplace().ToString() == (chinese ? "蜂蜜/淡水" : "honey/water")
                && game.GetStringGameState("GlotrotCure1") == "honey" && game.GetStringGameState("IronshankCure") == "water",
                "The original disease cure book variables changed their stored liquid or included a color token.");
            game.StringGameState["GlotrotCure1"] = "fixture liquid";
            Check("=GR1=".StartReplace().ToString() == "fixture liquid", "The cure book changed an unknown liquid ID.");
            Check("=GR3=".StartReplace().ToString() == (chinese ? "树液" : "sap") && game.GetStringGameState("GlotrotCure3") == "sap",
                "The third Glotrot ingredient lost the liquid identity or leaked a color token.");
            game.StringGameState["GlotrotCure3"] = "fixture third liquid";
            Check("=GR3=".StartReplace().ToString() == "fixture third liquid", "The third Glotrot ingredient changed an unknown liquid.");
            game.StringGameState.Remove("GlotrotCure3");
            Check("=GR3=".StartReplace().ToString() == "", "The third Glotrot ingredient lost the original absent-key fallback.");
            game.StringGameState["GlotrotCure3"] = null;
            Check("=GR3=".StartReplace().ToString() == "*GLOTROT CURE LIQUID 3 MISSING*", "The third Glotrot ingredient lost the original null fallback.");
            Console.WriteLine("Cure liquids archive: native book bindings, color removal, unknown liquid and saved IDs.");
            Console.WriteLine("Glotrot third cure ingredient: native GR3 book variable, uncolored liquid, saved ID, absent and authored fallback.");

            const string roadScope = "Conversation Neelahind.Direct.Text";
            const string road = "Follow the road =EskhindRoadDirection= to find the hollow tree where Esk and I used to play.";
            foreach (var (raw, expected) in new[] { ("north", "北"), ("east", "东"), ("south", "南"), ("west", "西"), ("upslope", "upslope") })
            {
                game.StringGameState["EskhindRoadDirection"] = raw;
                string text = Strings._T(roadScope, road).ToString();
                Check(text == (chinese ? "沿着路往" + expected + "走，就能找到那棵空心树。埃斯和我以前常在那里玩。"
                        : road.Replace("=EskhindRoadDirection=", raw)) && game.GetStringGameState("EskhindRoadDirection") == raw,
                    "Neelahind's original road directions lost the heading or changed the saved compass code: " + text);
            }
            game.StringGameState.Remove("EskhindRoadDirection");
            Check("=EskhindRoadDirection=".StartReplace().ToString() == "", "The road heading lost its absent-key fallback.");
            game.StringGameState["EskhindRoadDirection"] = null;
            Check("=EskhindRoadDirection=".StartReplace().ToString() == "*ESKHIND ROAD DIRECTION MISSING*",
                "The road heading lost its original null fallback.");
            Console.WriteLine("Eskhind road direction: native Neelahind dialogue, four displayed compass points, unchanged saved value and fallback.");

            PlaceText.Remember(village, "玻湾" + StatusMark);
            string presented = "=villageZeroName=".StartReplace().ToString();
            Check(presented == (chinese ? "{{g|玻湾}}" : "{{g|" + village + "}}")
                && game.GetStringGameState("villageZeroName") == "{{g|" + village + "}}",
                "The original village dialogue changed its canonical village or lost the display name.");
            Console.WriteLine("Village-zero name archive: native dialogue state, color wrapper, unchanged raw name and English.");
        }
        finally
        {
            game.StringGameState = original;
            liquids.SetValue(null, originalLiquids);
        }
    }
}
