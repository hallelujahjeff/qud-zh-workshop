namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using ConsoleLib.Console;
    using HarmonyLib;
    using HistoryKit;
    using Newtonsoft.Json.Linq;
    using XRL.Language;
    using XRL.Names;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;
    using XRL.World.Text.Delegates;
    using CultureInfo = System.Globalization.CultureInfo;

    [HasVariableReplacer(Lang = "zh")]
    public static class UpstreamLookupReplacers
    {
        private static readonly CultureInfo Chinese = CultureInfo.GetCultureInfo("zh-CN");

        [VariableReplacer(new[] { "reviewZhMonthDay" })]
        public static string MonthDay(VariableContext context)
            => NativeParameterReplacers.MonthDay(context, Calendar.GetTimeOfYear());

        [VariableReplacer(new[] { "reviewZhLongDate" })]
        public static string LongDate(VariableContext context) => DateTime.Now.ToString("D", Chinese);

        [VariableReplacer(new[] { "reviewZhLongTime" })]
        public static string LongTime(VariableContext context) => DateTime.Now.ToString("T", Chinese);

        [VariablePostProcessor(new[] { "reviewZhGameMode" })]
        public static string GameMode(VariableContext context) => context.Value.ToString() switch
        {
            "Classic" => "经典模式", "Roleplay" => "角色扮演模式", "Wander" => "漫游模式",
            "Daily" => "每日挑战", "Weekly" => "每周挑战", string mode => mode,
        };

        [VariablePostProcessor(new[] { "reviewZhFabricateVerb" })]
        public static string Fabricate(VariableContext context) => context.Value.ToString() switch
        {
            "fabricate" => "制造", "excavate" or "挖掘" => "挖", string verb => verb,
        };

        [VariablePostProcessor(new[] { "reviewZhArticle" })]
        public static string Article(VariableContext context)
            => ArticlePrefix(context.Value.ToString());

        internal static string ArticlePrefix(string source)
        {
            string article = source.Trim();
            return article.ToLowerInvariant() switch
            {
                "" or "a" or "an" or "the" or "该" => "",
                "some" => "一些",
                _ => article[article.Length - 1] < 128 && char.IsLetterOrDigit(article[article.Length - 1]) ? article + " " : article,
            };
        }

        [VariablePostProcessor(new[] { "reviewZhQuestPath" })]
        public static string QuestPath(VariableContext context) => context.Value.ToString() switch
        {
            "road" => "道路", "river" => "河流", string path => path,
        };

        [VariablePostProcessor(new[] { "reviewZhLanguageName" })]
        public static string LanguageName(VariableContext context)
        {
            string code = context.Value.ToString();
            if (code == "en")
                return "英语";
            if (LanguageLoader.Languages.TryGetValue(code, out var language) && !string.IsNullOrEmpty(language.DisplayName))
                return language.DisplayName;
            return code == "zh" ? "简体中文" : code;
        }

        [VariablePostProcessor(new[] { "reviewZhVersionPostfix" })]
        public static string VersionPostfix(VariableContext context) =>
            context.Value.ToString() == " Lang Beta" ? " 语言测试版" : context.Value.ToString();

        [VariablePostProcessor(new[] { "reviewZhVillageTask" })]
        public static string VillageTask(VariableContext context) => context.Value.ToString() switch
        {
            "employ my magisterial skills and lead the village" => "施展理政本领，带领村庄",
            "employ my martial skills and protect the village" => "施展武艺，保护村庄",
            string task => task,
        };

        [VariablePostProcessor(new[] { "reviewZhAdjunct" })]
        public static string Adjunct(VariableContext context)
        {
            string noun = context.Value.ToString().Trim().TrimStart('▶');
            if (noun.Length == 0)
                return "";
            if (context.HasParameter("after"))
                return noun is "implant" or "implants" ? "植入体" : noun[0] < 128 ? " " + noun : noun;
            return noun switch
            {
                "pair" => "一对",
                "set" or "suit" or "套" or "套装" or "设置" => "一套",
                "portion" => "一份",
                "pile" or "堆" => "一堆",
                "clump" or "团" => "一团",
                "example" or "样品" => "一个",
                "piece" or "物件" => "一件",
                "chunk" or "块" => "一块",
                "implant" or "植入体" => "一枚",
                "copy" or "副本" => "一本",
                "tube" or "管" => "一管",
                "bunch" => "一串",
                "pairs" => "对",
                "sets" or "suits" or "套s" or "设置s" => "套",
                "portions" => "份",
                "piles" => "堆",
                "clumps" => "团",
                "examples" => "个",
                "pieces" => "件",
                "chunks" => "块",
                "implants" => "枚",
                "copies" => "本",
                "tubes" => "管",
                "bunches" => "串",
                _ => noun[0] < 128 ? noun + " " : noun,
            };
        }

        [VariablePostProcessor(new[] { "reviewZhSiteModifier" })]
        public static string SiteModifier(VariableContext context)
        {
            string text = context.Value.ToString();
            return text.StartsWith("第 ", StringComparison.Ordinal) && int.TryParse(text.Substring(2), out int ordinal)
                ? $"第{ordinal}号" : text;
        }

        [VariablePostProcessor(new[] { "reviewZhDistortionPurpose" })]
        public static string DistortionPurpose(VariableContext context)
        {
            const string Prefix = "alter the phase of ";
            string purpose = NativeParameterReplacers.StripRoundMarks(context.Value.ToString());
            return purpose.StartsWith(Prefix, StringComparison.Ordinal)
                ? "改变" + NarrativeDisplayPatch.Reference(purpose.Substring(Prefix.Length)) + "的相位" : purpose;
        }

        [VariablePostProcessor(new[] { "reviewZhChroniclePronoun" })]
        public static string ChroniclePronoun(VariableContext context)
        {
            string display = context.Value.ToString();
            string raw = context.GetState(SpiceEntityPronounArchivePatch.OriginalPronoun, display);
            string pronoun = raw.ToLowerInvariant() switch
            {
                "he" or "him" or "his" => "他", "she" or "her" or "hers" => "她",
                "it" or "its" => "它", "they" or "them" or "their" or "theirs" => "他们", _ => null,
            };
            return pronoun == null ? display : context.HasParameter("possessive") ? pronoun + "的" : pronoun;
        }

        [VariablePostProcessor(new[] { "reviewZhChronicleNameSuffix" })]
        public static string ChronicleNameSuffix(VariableContext context)
        {
            string text = context.Value.ToString();
            if (text.EndsWith(" suitor", StringComparison.OrdinalIgnoreCase))
                return text.Substring(0, text.Length - " suitor".Length) + "之追求者";
            return text.EndsWith("ecus", StringComparison.OrdinalIgnoreCase)
                ? text.Substring(0, text.Length - "ecus".Length) + "埃库斯" : text;
        }

        [VariablePostProcessor(new[] { "reviewZhChronicleColor" })]
        public static string ChronicleColor(VariableContext context)
            => Strings._S("QudNativeReview Chronicle Color", context.Value.ToString());

        [VariablePostProcessor(new[] { "reviewZhAnnalAdjective" })]
        public static string AnnalAdjective(VariableContext context)
            => Strings._S("QudNativeReview Annal adjective", context.Value.ToString());

        [VariablePostProcessor(new[] { "reviewZhGeneratedName" })]
        public static string GeneratedName(VariableContext context) => PlaceText.Present(context.Value.ToString());

        [VariablePostProcessor(new[] { "reviewZhWeddingMethod" })]
        public static string WeddingMethod(VariableContext context)
        {
            string method = context.Value.ToString();
            return method switch
            {
                _ when method.StartsWith("用", StringComparison.Ordinal) => method + "杀死一名仇敌",
                _ when method.StartsWith("扼死", StringComparison.Ordinal) => "亲手扼死一名仇敌",
                _ when method.StartsWith("屠尽", StringComparison.Ordinal) => "杀死一名仇敌，灭其全族",
                _ => "杀死一名仇敌",
            };
        }

        [VariableReplacer(new[] { "reviewZhWeddingGiftFaction" })]
        public static string WeddingGiftFaction(VariableContext context, Faction faction)
        {
            // The stock name skips articles and prepositions when selecting a faction word.
            // Keep that draw against the stock name before displaying the localized faction.
            AnnalItemName.ChooseFactionWord(faction);
            return faction.GetFormattedName();
        }

        [VariableReplacer(new[] { "reviewZhMarriageBlessing" })]
        public static string MarriageBlessing(VariableContext context)
        {
            var spice = AnnalSpice(context);
            string blessing = AnnalSpiceText(context, spice, "commonPhrases.blessed.!random");
            string couple = AnnalSpiceText(context, spice, "commonPhrases.betrothed.!random");
            return Strings._T("HistoricEvent Marry blessing", "The =couple= are =blessing=")
                .SetArgument("blessing", blessing).SetArgument("couple", couple).ToString();
        }

        [VariableReplacer(new[] { "reviewZhFakedDeathReturn" })]
        public static string FakedDeathReturn(VariableContext context)
        {
            var spice = AnnalSpice(context);
            string emerged = AnnalSpiceText(context, spice, "commonPhrases.emerged.!random");
            const string era = "history.gospels.entity@era.";
            string adjective = AnnalSpiceText(context, spice, era + "adjective.!random");
            string location = AnnalSpiceText(context, spice, era + "location.!random");
            return Strings._T("HistoricEvent FakedDeath return", "=emerged= from the =place=")
                .SetArgument("emerged", emerged).SetArgument("place", adjective + location).ToString();
        }

        [VariablePostProcessor(new[] { "reviewZhWeddingOccasion" })]
        public static string WeddingOccasion(VariableContext context)
            => context.Value.ToString().Replace("这次场合", "这场婚礼").Replace("这次仪式", "这场婚礼")
                .Replace("这次事件", "这场婚礼").Replace("这次结合", "这场婚礼");

        [VariablePostProcessor(new[] { "reviewZhNarratedEntityName" })]
        public static string NarratedEntityName(VariableContext context)
        {
            var invocation = context.Invocation;
            var spice = invocation.Aliases != null && invocation.Aliases.TryGetValue("spice", out int index)
                ? invocation.Arguments[index] as SpiceContext : null;
            return HistoricJournalText.SnapshotName(context.Value.ToString(), spice?.Entity);
        }

        [VariablePostProcessor(new[] { "reviewZhAnnalNoun" })]
        public static string AnnalNoun(VariableContext context)
        {
            const string scope = "QudNativeReview Annal noun";
            string source = context.Value.ToString();
            if (Strings.TryGetString(scope, source, out string display))
                return display;
            var invocation = context.Invocation;
            // Preserve the original word selection before projecting a compound noun.
            if (invocation.Aliases == null)
                return source;
            if (invocation.Aliases.TryGetValue("elementNoun", out int index)
                && invocation.Arguments[index] is GenderedNoun noun
                && Strings.TryGetString(scope, noun.Name, out display))
                return display;
            return (invocation.Aliases.TryGetValue("object", out index) || invocation.Aliases.TryGetValue("idol", out index)
                || invocation.Aliases.TryGetValue("var", out index))
                && invocation.Arguments[index] is string original && Strings.TryGetString(scope, original, out display)
                ? display : source;
        }

        private static SpiceContext AnnalSpice(VariableContext context)
        {
            var invocation = context.Invocation;
            var spice = invocation.Aliases != null && invocation.Aliases.TryGetValue("spice", out int index)
                ? invocation.Arguments[index] as SpiceContext : null;
            return spice ?? new SpiceContext();
        }

        private static string AnnalSpiceText(VariableContext context, SpiceContext spice, string query, bool reviewed = true)
        {
            string path = reviewed ? "nativeTemplateReview." + query : query;
            using var value = TextBuilder.Get(HistoricStringExpander.DelegateExpandQuery(spice, "spice", path));
            XRL.GameText.Process(value, context.Invocation.Arguments, context.Invocation.Aliases);
            return value.ToString();
        }

        [VariablePostProcessor(new[] { "reviewZhChariotRoute" })]
        public static string ChariotRoute(VariableContext context)
        {
            var spice = AnnalSpice(context);
            string traveling = AnnalSpiceText(context, spice, "commonPhrases.whileTraveling.!random");
            string preposition = AnnalSpiceText(context, spice, "commonPhrases.in.!random");
            return preposition + context.Value.ToString() + traveling;
        }

        [VariablePostProcessor(new[] { "reviewZhGuildStudyNoun" })]
        public static string GuildStudyNoun(VariableContext context)
        {
            string source = context.Value.ToString();
            var spice = AnnalSpice(context);
            if (spice.Variables == null || !spice.Variables.TryGetValue("$element", out string domain))
                return source;
            var stock = HistoricSpice.root;
            var reviewed = stock["nativeTemplateReview"];
            var nouns = stock["elements"]?[domain]?["nounsPlural"] as JArray;
            var displays = reviewed?["elements"]?[domain]?["nounsPlural"] as JArray;
            if (nouns != null && displays != null && nouns.Count == displays.Count)
                for (int i = 0; i < nouns.Count; i++)
                    if ((string)nouns[i] == source)
                        return (string)displays[i] ?? source;
            const string sides = "-sided dice";
            if (domain == "chance" && source.EndsWith(sides, StringComparison.Ordinal)
                && stock["numbers"] is JArray numbers && reviewed?["numbers"] is JArray translated
                && numbers.Count == translated.Count)
                for (int i = 0; i < numbers.Count; i++)
                    if ((string)numbers[i] == source[..^sides.Length])
                        return (string)translated[i] + "面骰子";
            return source;
        }

        [VariableReplacer(new[] { "reviewZhAnnalObserveInWonder" })]
        public static string AnnalObserveInWonder(VariableContext context)
        {
            var spice = AnnalSpice(context);
            string verb = AnnalSpiceText(context, spice, "commonPhrases.observe.!random");
            string manner = AnnalSpiceText(context, spice, "commonPhrases.wonder.!random");
            return "怀着" + manner + verb;
        }

        [VariableReplacer(new[] { "reviewZhAnnalMurderWeapon" })]
        public static string AnnalMurderWeapon(VariableContext context)
        {
            var spice = AnnalSpice(context);
            string prefix = "elements." + context.FetchParameter(0) + ".";
            string weapon = AnnalSpiceText(context, spice, prefix + "nouns.!random");
            string material = AnnalSpiceText(context, spice, prefix + "materials.!random");
            return "用" + material + "制成的" + weapon;
        }

        [VariableReplacer(new[] { "reviewZhBanditCognomenNoun" })]
        public static string BanditCognomenNoun(VariableContext context)
        {
            const string scope = "QudNativeReview Annal noun";
            string noun = AnnalSpiceText(context, AnnalSpice(context), "elements.$element.nouns.!random", reviewed: false);
            string word = Grammar.GetRandomMeaningfulWord(noun);
            return Strings.TryGetString(scope, word, out string display) || Strings.TryGetString(scope, noun, out display)
                ? display : word;
        }

        [VariableReplacer(new[] { "reviewZhBanditFate" })]
        public static string BanditFate(VariableContext context)
        {
            var spice = AnnalSpice(context);
            string fate = AnnalSpiceText(context, spice, "commonPhrases.fate.!random");
            string foes = AnnalSpiceText(context, spice, "commonPhrases.foes.!random");
            return foes + "的" + fate;
        }

        [VariableReplacer(new[] { "reviewZhBanditDwelling" })]
        public static string BanditDwelling(VariableContext context)
        {
            var spice = AnnalSpice(context);
            string dwell = AnnalSpiceText(context, spice, "instancesOf.dwellOrWork.!random");
            string folk = AnnalSpiceText(context, spice, "instancesOf.commonFolk.!random");
            return "在" + folk + "中" + dwell;
        }

        [VariableReplacer(new[] { "reviewZhBirthYearName" })]
        public static string BirthYearName(VariableContext context)
        {
            const string original = "Year of the =spice:adjectives.!random|title= =spice:nouns.!random|randomMeaningfulWord|title=";
            const string scope = "QudHistoryHelpers GenerateSultanYearName";
            if (!Strings.TryGetString(scope, original, out string display))
                return original.StartReplace().ToString();
            var previous = ScopedSpiceDrawPatch.Annal;
            var draws = new SpiceDraws();
            ScopedSpiceDrawPatch.Annal = draws;
            try
            {
                // Word selection uses the original phrase. Rendering the localized noun uses the recorded choices.
                original.StartReplace().ToString();
                draws.BeginReplay();
                return display.Replace("|randomMeaningfulWord=", "=").StartReplace().ToString();
            }
            finally
            {
                ScopedSpiceDrawPatch.Annal = previous;
            }
        }

        [VariablePostProcessor(new[] { "reviewZhBirthMiracleName" })]
        public static string BirthMiracleName(VariableContext context)
        {
            // The original inscription draws an Eater name even for stories without a famous person.
            string name = NameMaker.MakeName(Culture: "Eater");
            string miracle = context.Value.ToString();
            if (!miracle.StartsWith("一位著名的", StringComparison.Ordinal))
                return miracle;
            int completed = miracle.IndexOf("完成了", StringComparison.Ordinal);
            return completed < 0 ? miracle : PlaceText.Present(name) + miracle[completed..];
        }

        [VariablePostProcessor(new[] { "reviewZhChronicleWord" })]
        public static string ChronicleWord(VariableContext context)
        {
            string word = context.Value.ToString();
            if (Strings.TryGetString("QudL10n.RightPanelLog.ChronicleWord", word, out string reviewed))
                return reviewed;
            return word switch
            {
                "sword" => "剑", "axe" => "斧", "hammer" => "锤", "dagger" => "匕首", "rifle" => "步枪",
                "pistol" => "手枪", "mace" => "钉锤", "iron gauntlet" => "铁护手", "skull" => "头骨",
                "pummel" => "剑柄首", "helmet" => "头盔", "breastplate" => "胸甲", "gauntlet" => "护手",
                "boot" => "靴子", "shield" => "盾牌", "treatise" => "论著", "chronology" => "编年史",
                "philosophy" => "哲学论述", "hypothesis" => "假说", "account" => "纪述",
                "feast" => "盛宴", "meal" => "餐食", "artifact" => "古物", "bracelet" => "手镯",
                "horoscope reading" => "星象解读", "star-tool" => "观星仪", "allegory" => "寓言",
                "wintry truth" => "寒冬真理", "coin" => "硬币",
                "one-sided die" => "一面骰", "two-sided die" => "两面骰", "three-sided die" => "三面骰",
                "four-sided die" => "四面骰", "five-sided die" => "五面骰", "six-sided die" => "六面骰",
                "seven-sided die" => "七面骰", "eight-sided die" => "八面骰", "nine-sided die" => "九面骰",
                "ten-sided die" => "十面骰", "twelve-sided die" => "十二面骰", "twenty-sided die" => "二十面骰",
                "apprentice" => "学徒", "student" => "学生", "underscribe" => "助理书记", "undercook" => "帮厨",
                "novice" => "新手", "recluse" => "隐士", "recruit" => "新兵", "slave" => "奴隶",
                "mark" => "入局者", "meanderer" => "漫游客", "tramp" => "流浪者",
                "suitor" or "Suitor" => "之追求者", _ => word,
            };
        }

        [VariablePostProcessor(new[] { "reviewZhPlacePhrase" })]
        public static string PlacePhrase(VariableContext context)
        {
            const string Outskirts = "the outskirts of ";
            string text = context.Value.ToString();
            if (text.StartsWith(Outskirts, StringComparison.OrdinalIgnoreCase))
                return NarrativeDisplayPatch.Reference(text.Substring(Outskirts.Length)) + "郊外";
            string name = NativeParameterReplacers.Reference(context);
            return name is "unknown" or "Unknown" ? "未知之地" : name;
        }

        [VariablePostProcessor(new[] { "reviewZhSaveLabel" })]
        public static string SaveLabel(VariableContext context)
            => string.Join("与", context.Value.ToString().Split('与').Select(label => label switch
            {
                "被震慑" => "震慑", "poison" => "中毒", "disease" => "疾病", _ => label,
            }));

        [VariablePostProcessor(new[] { "reviewZhLiquidIngredient" })]
        public static string LiquidIngredient(VariableContext context)
            => context.Value.ToString().Replace("特拉姆 ", "特拉姆");

        private static readonly HashSet<string> DimensionSymbols = "\u00f4\u00e1\u00e3\u00e4\u00e5\u00e6\u00e7\u00e8\u00e9\u00ea\u00eb\u00ec\u00ed\u00ee\u00ef\u00fc\u000b\f\u0014\u009d\u009e\u00a8"
            .Select(symbol => symbol.FromCP437().ToString())
            .SelectMany(symbol => new[] { symbol, Grammar.InitialCap(symbol) }).ToHashSet(StringComparer.Ordinal);

        private static string DimensionTerm(string kind, string raw)
            => Strings.TryGetString("QudNativeReview Dimension " + kind, raw.ToLowerInvariant(), out string text)
                && !string.IsNullOrEmpty(text) ? text : null;

        private static string DimensionSymbol(string raw)
        {
            if (DimensionSymbols.Contains(raw))
                return raw;
            if (raw.Length != 1)
                return null;
            string decoded = raw[0].FromCP437().ToString();
            return DimensionSymbols.Contains(decoded) ? decoded : null;
        }

        [VariablePostProcessor(new[] { "reviewZhDimension" })]
        public static string Dimension(VariableContext context) => PresentDimension(context.Value.ToString());

        private static string PresentDimension(string source)
        {
            if (string.IsNullOrWhiteSpace(source))
                return source;
            if (source.StartsWith("{{O|", StringComparison.Ordinal) && source.EndsWith("}}", StringComparison.Ordinal))
                return "{{O|" + PresentDimension(source.Substring(4, source.Length - 6)) + "}}";
            string name = source.Trim(' ');
            bool hasArticle = name.StartsWith("the ", StringComparison.OrdinalIgnoreCase);
            if (hasArticle)
                name = name.Substring(4);
            if (DimensionTerm("Plane", name) is string plane)
                return plane;
            int divided = name.IndexOf(" of ", StringComparison.OrdinalIgnoreCase);
            if (divided > 0 && DimensionTerm("Region", name.Substring(0, divided)) is string region)
            {
                string descriptor = name.Substring(divided + 4);
                string label = DimensionTerm("Material", descriptor) ?? DimensionSymbol(descriptor);
                if (label != null)
                    return label + "之" + region;
            }
            int space = name.IndexOf(' ');
            if (space > 0 && DimensionTerm("Quality", name.Substring(0, space)) is string quality
                && DimensionTerm("Shape", name.Substring(space + 1)) is string shape)
                return quality + shape;
            return hasArticle && name.Length >= 8 && name.Length <= 12 && name.All(Uri.IsHexDigit) ? name : source;
        }
    }

    [HarmonyPatch(typeof(TranslatorBase), nameof(TranslatorBase.MakeAndList))]
    internal static class ChineseAndListPatch
    {
        private static bool Prefix(IReadOnlyList<string> List, ref string __result)
            => !TryCompose(List, "MakeAndList", "And", "and", out __result);

        internal static bool TryCompose(IReadOnlyList<string> entries, string scope, string finalName, string finalWord,
            out string text)
        {
            text = null;
            if (!QuestText.IsChinese || entries.Count < 3
                || !Strings.TryGetString(scope + " Default Separator", ", ", out string separator)
                || string.IsNullOrEmpty(separator)
                || !Strings.TryGetString(scope + " Alternate Separator", "; ", out string alternate)
                || !Strings.TryGetString(scope + " NoSerialComma Separator", " ", out string finalSeparator)
                || !Strings.TryGetString(scope + " Final " + finalName, finalWord, out string conjunction))
                return false;

            char punctuation = separator[0];
            if (entries.Any(entry => entry.Contains(punctuation) || entry.Contains(',')))
                separator = alternate;
            using var buffer = TextBuilder.Get();
            int last = entries.Count - 1;
            for (int i = 0; i < last; i++)
                buffer.Append(entries[i]).Append(i + 1 == last ? finalSeparator : separator);
            text = buffer.Append(conjunction).Append(entries[last]).ToString();
            return true;
        }
    }

    [HarmonyPatch(typeof(TranslatorBase), nameof(TranslatorBase.MakeOrList))]
    internal static class ChineseOrListPatch
    {
        private static bool Prefix(IReadOnlyList<string> List, ref string __result)
            => !ChineseAndListPatch.TryCompose(List, "MakeOrList", "Or", "or", out __result);
    }

    [HarmonyPatch(typeof(ModGlassArmor), nameof(ModGlassArmor.HandleEvent), new[] { typeof(BeforeApplyDamageEvent) })]
    internal static class GlassArmorDamagePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.GlassArmorDamage";

        private static string Present(string source)
            => QuestText.IsChinese && !string.IsNullOrEmpty(source)
                && Strings.TryGetString(Scope, source, out string text) && !string.IsNullOrEmpty(text) ? text : source;

        private static Damage Reflect(Damage damage, int amount, string bare, string withOrigin)
            => damage.MakeReflected(amount, Present(bare), Present(withOrigin));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var reflect = AccessTools.Method(typeof(Damage), nameof(Damage.MakeReflected));
            var bare = AccessTools.Field(typeof(ModGlassArmor), nameof(ModGlassArmor.MessageTemplate));
            var origin = AccessTools.Field(typeof(ModGlassArmor), nameof(ModGlassArmor.MessageWithOriginTemplate));
            var calls = Enumerable.Range(3, Math.Max(0, code.Count - 3)).Where(index =>
                code[index].Calls(reflect) && code[index - 1].LoadsField(origin) && code[index - 3].LoadsField(bare)).ToArray();
            if (calls.Length == 1)
            {
                code[calls[0]].opcode = OpCodes.Call;
                code[calls[0]].operand = AccessTools.Method(typeof(GlassArmorDamagePatch), nameof(Reflect));
            }
            return code;
        }
    }
}
