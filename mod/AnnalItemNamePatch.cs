namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using HarmonyLib;
    using HistoryKit;
    using XRL;
    using XRL.Annals;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Text;
    using XRL.World.Text.Delegates;

    internal static class AnnalItemName
    {
        private static readonly TranslatorEnglish StockGrammar = new TranslatorEnglish();

        internal static (string Stock, string Display) ReadSpice(SpiceContext spice, string query)
        {
            var previous = ScopedSpiceDrawPatch.Annal;
            var draws = new SpiceDraws();
            ScopedSpiceDrawPatch.Annal = draws;
            try
            {
                string original = ("=spice:" + query + "=").StartReplace().SetArgument("spice", spice).ToString();
                draws.BeginReplay();
                string translated = ("=spice:nativeTemplateReview." + query + "=").StartReplace().SetArgument("spice", spice).ToString();
                return (original, draws.ReplayedExactly && !string.IsNullOrEmpty(translated) && !translated.Contains("<undefined")
                    ? translated : original);
            }
            finally { ScopedSpiceDrawPatch.Annal = previous; }
        }

        internal static (string Stock, string Display) AdjectiveRoot(SpiceContext spice, string stockAdjective, string displayAdjective)
        {
            string root;
            string shown;
            // Preserve the original chance checks, word draw and name collision retry.
            do
            {
                root = stockAdjective;
                shown = displayAdjective;
                if (50.in100())
                {
                    string prefix = "=object|wordRoot=".StartReplace().SetArgument("object", stockAdjective).ToString();
                    var suffix = ReadSpice(spice, "items.suffixes.!random");
                    root = prefix + suffix.Stock;
                    shown = displayAdjective + suffix.Display;
                }
                else if (50.in100())
                {
                    // Keep the article test ahead of the adjective word draw and the blessing lookup.
                    string prefix = "=coinflip.if:the ==object|randomMeaningfulWord=".StartReplace()
                        .SetArgument("object", stockAdjective).ToString();
                    var blessing = ReadSpice(spice, "items.blessing.!random");
                    root = prefix + " " + blessing.Stock;
                    shown = displayAdjective + "之" + blessing.Display;
                }
            }
            while (spice.History.GetEntitiesWherePropertyEquals("name", root).Count > 0);

            return (root, shown);
        }

        internal static string ChooseFactionWord(Faction faction)
        {
            string original = faction.DisplayName;
            if (Strings.TryGetString(BattleItemNamePatch.Scope + " Faction " + faction.Name, original, out string stock))
                original = stock;
            return Grammar.GetRandomMeaningfulWord(faction.FormatWithArticle ? "the " + original : original);
        }

        internal static string Color(string label, string article, string stockName)
        {
            if (stockName == null)
                return QudHistoryHelpers.Ansify(label, article);
            StockGrammar.ExtractArticle(ref stockName, out string stockArticle);
            string original = QudHistoryHelpers.Ansify(stockName, stockArticle);
            if (!string.IsNullOrEmpty(stockArticle))
                original = original[(stockArticle.Length + 1)..];
            return NativeParameterReplacers.StripRoundMarks(RelicNameDisplayPatch.Display(original, label));
        }
    }

    [HarmonyPatch(typeof(BattleItem), nameof(BattleItem.Generate))]
    internal static class BattleItemNamePatch
    {
        internal const string Scope = "QudL10n Battle Item Name";
        private const string AdjectiveContext = "HistoricEvent BattleItem itemAdjective";
        private const string NameContext = "HistoricEvent BattleItem itemName";
        private const string Compact = "=spice.nameItemAdjectiveRoot#itemAdjective|title= =faction.formattedName|randomMeaningfulWord|title==liberate.if:boon:bane=";
        private const string Epithet = "=spice.nameItemAdjectiveRoot#itemAdjective|title=, the =liberate.if:Boon:Bane= of =faction.formattedName|randomMeaningfulWord|title=";
        private static string Adjective(ReplaceBuilder builder, out string stock)
        {
            stock = null;
            if (!QuestText.IsChinese || HistoricSpice.root["nativeTemplateReview"] == null
                || !Strings.TryGetString(Scope, "Compact", out _) || !Strings.TryGetString(Scope, "Epithet", out _))
                return builder.ToString();
            var spice = builder.GetSpiceContext();
            var pair = AnnalItemName.ReadSpice(spice, "elements.$element.adjectives.!random");
            ReplaceBuilder.Return(builder);
            stock = pair.Stock;
            return pair.Display;
        }

        private static string ItemName(ReplaceBuilder builder, string key, string stockAdjective, out string stockName)
        {
            stockName = null;
            var core = (ReplaceBuilder.Core)builder;
            if (stockAdjective == null
                || !Strings.TryGetString(Scope, key == Compact ? "Compact" : "Epithet", out string frame)
                || !core.TryGetArgument("faction", out object factionValue) || factionValue is not Faction faction
                || !core.TryGetArgument("liberate", out object liberated) || liberated is not bool liberate
                || !core.TryGetArgument("itemAdjective", out object label) || label is not string adjective)
                return builder.ToString();

            var spice = builder.GetSpiceContext();
            ReplaceBuilder.Return(builder);
            var (root, shown) = AnnalItemName.AdjectiveRoot(spice, stockAdjective, adjective);
            string displayFaction = faction.GetFormattedName();
            string member = Grammar.MakeTitleCase(AnnalItemName.ChooseFactionWord(faction));
            root = Grammar.MakeTitleCase(root);
            stockName = key == Compact ? root + " " + member + (liberate ? "boon" : "bane")
                : root + ", the " + (liberate ? "Boon" : "Bane") + " of " + member;
            return frame.StartReplace().SetArgument("root", shown).SetArgument("faction", displayFaction)
                .SetArgument("liberate", liberate).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var toString = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.ToString), Type.EmptyTypes);
            var boxed = AccessTools.Method(typeof(object), nameof(ToString), Type.EmptyTypes);
            var color = AccessTools.DeclaredMethod(typeof(QudHistoryHelpers), nameof(QudHistoryHelpers.Ansify));
            var sites = Enumerable.Range(0, code.Count - 1)
                .Where(i => code[i].operand is AdjectiveContext or NameContext)
                .Select(i => (At: code.FindIndex(i + 2, op => op.Calls(toString) || op.Calls(boxed)),
                    Key: (string)code[i + 1].operand, IsAdjective: code[i].LoadsConstant(AdjectiveContext))).ToArray();
            int output = code.FindIndex(op => op.Calls(color));
            if (output < 0 || sites.Length != 3 || sites.Count(site => site.IsAdjective) != 1
                || !sites.Where(site => !site.IsAdjective).Select(site => site.Key).ToHashSet().SetEquals(new[] { Compact, Epithet })
                || sites.Any(site => site.At < 0 || site.At >= output || !PlaceNameGenerationPatch.Unlabelled(code[site.At]))
                || !PlaceNameGenerationPatch.Unlabelled(code[output]))
                return code;
            var stockAdjective = generator.DeclareLocal(typeof(string));
            var stockName = generator.DeclareLocal(typeof(string));
            code[output].operand = AccessTools.DeclaredMethod(typeof(AnnalItemName), nameof(AnnalItemName.Color));
            code.Insert(output, new CodeInstruction(OpCodes.Ldloc, stockName));
            foreach (var site in sites.OrderByDescending(site => site.At))
            {
                code[site.At].opcode = OpCodes.Call;
                code[site.At].operand = AccessTools.DeclaredMethod(typeof(BattleItemNamePatch), site.IsAdjective ? nameof(Adjective) : nameof(ItemName));
                code.InsertRange(site.At, site.IsAdjective
                    ? new[] { new CodeInstruction(OpCodes.Ldloca, stockAdjective) }
                    : new[] {
                        new CodeInstruction(OpCodes.Ldstr, site.Key), new CodeInstruction(OpCodes.Ldloc, stockAdjective),
                        new CodeInstruction(OpCodes.Ldloca, stockName),
                    });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(ForgeItem), nameof(ForgeItem.Generate))]
    internal static class ForgeItemNamePatch
    {
        private const string Noun = "QudNativeReview Annal noun";

        private static string Render(string noun, History history, HistoricEntity entity, out string stockName)
        {
            stockName = null;
            if (!QuestText.IsChinese || !Strings.TryGetString(Noun, noun, out string displayedNoun)
                || HistoricSpice.root["nativeTemplateReview"] == null)
                return QudHistoryHelpers.NameItemNounRoot(noun, history, entity);

            var spice = new SpiceContext(history);
            string raw;
            string label;
            // The noun-root helper rolls its naming pattern before it draws the individual words.
            do
            {
                if (50.in100())
                {
                    string word = "=object|wordRoot|capitalize=".StartReplace().SetArgument("object", noun).ToString();
                    var suffix = AnnalItemName.ReadSpice(spice, "items.suffixes.!random");
                    raw = word + suffix.Stock;
                    label = displayedNoun + suffix.Display;
                }
                else if (50.in100())
                {
                    string article = If.CoinFlip() ? "the " : "";
                    var blessing = AnnalItemName.ReadSpice(spice, "items.blessing.!random");
                    raw = article + blessing.Stock + " of " + Grammar.GetRandomMeaningfulWord(noun);
                    label = blessing.Display + "·" + displayedNoun;
                }
                else
                {
                    string owner = "=object|randomMeaningfulWord|'s=".StartReplace().SetArgument("object", noun).ToString();
                    var blessing = AnnalItemName.ReadSpice(spice, "items.blessing.!random");
                    raw = owner + " " + blessing.Stock;
                    label = displayedNoun + "之" + blessing.Display;
                }
            }
            while (history.GetEntitiesWherePropertyEquals("name", raw).Count > 0);
            stockName = Grammar.MakeTitleCase(raw);
            return label;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var root = AccessTools.DeclaredMethod(typeof(QudHistoryHelpers), nameof(QudHistoryHelpers.NameItemNounRoot));
            var color = AccessTools.DeclaredMethod(typeof(QudHistoryHelpers), nameof(QudHistoryHelpers.Ansify));
            int source = code.FindIndex(op => op.Calls(root));
            int output = code.FindIndex(op => op.Calls(color));
            if (source < 0 || output <= source || !PlaceNameGenerationPatch.Unlabelled(code[source])
                || !PlaceNameGenerationPatch.Unlabelled(code[output]))
                return code;
            var stockName = generator.DeclareLocal(typeof(string));
            code[output].operand = AccessTools.DeclaredMethod(typeof(AnnalItemName), nameof(AnnalItemName.Color));
            code.Insert(output, new CodeInstruction(OpCodes.Ldloc, stockName));
            code[source].operand = AccessTools.DeclaredMethod(typeof(ForgeItemNamePatch), nameof(Render));
            code.Insert(source, new CodeInstruction(OpCodes.Ldloca, stockName));
            return code;
        }
    }

    [HarmonyPatch(typeof(LoseItemAtTavern), nameof(LoseItemAtTavern.Generate))]
    internal static class TavernItemNamePatch
    {
        private const string Context = "HistoricEvent LoseItemAtTavern item";
        private const string Key = "=spice.nameItemAdjectiveRoot#nameRoot|title= =spice.entity:name|randomMeaningfulWord==spice:commonPhrases.boon.!random=";

        private static string Render(ReplaceBuilder builder, out string display)
        {
            display = null;
            if (!QuestText.IsChinese || HistoricSpice.root["nativeTemplateReview"] == null
                || !Strings.TryGetString("QudL10n Annal Tavern Name", "Present", out string frame)
                || !((ReplaceBuilder.Core)builder).TryGetArgument("nameRoot", out object value) || value is not string adjective)
                return builder.ToString();

            var spice = builder.GetSpiceContext();
            ReplaceBuilder.Return(builder);
            string reviewed = Strings._S("QudNativeReview Annal adjective", adjective);
            var root = AnnalItemName.AdjectiveRoot(spice, adjective, reviewed);
            string owner = "=spice.entity:name|randomMeaningfulWord=".StartReplace().SetArgument("spice", spice).ToString();
            var boon = AnnalItemName.ReadSpice(spice, "commonPhrases.boon.!random");
            display = frame.StartReplace().SetArgument("root", root.Display)
                .SetArgument("sultan", HistoricJournalText.SnapshotName(owner, spice.Entity))
                .SetArgument("boon", boon.Display).ToString();
            return Grammar.MakeTitleCase(root.Stock) + " " + owner + boon.Stock;
        }

        private static void UseDisplay(ref string label, string display, out string stockName)
        {
            // Only switch the stored label after the full stock name passes the duplicate check.
            stockName = display == null ? null : label;
            if (display != null)
                label = display;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var toString = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.ToString), Type.EmptyTypes);
            var boxed = AccessTools.Method(typeof(object), nameof(ToString), Type.EmptyTypes);
            var extract = AccessTools.DeclaredMethod(typeof(Translator), nameof(Translator.ExtractArticle));
            var color = AccessTools.DeclaredMethod(typeof(QudHistoryHelpers), nameof(QudHistoryHelpers.Ansify));
            int start = code.FindIndex(op => op.LoadsConstant(Context));
            if (start < 0 || start + 1 >= code.Count || !code[start + 1].LoadsConstant(Key))
                return code;
            int render = code.FindIndex(start + 2, op => op.Calls(toString) || op.Calls(boxed));
            int article = code.FindIndex(op => op.Calls(extract));
            int output = code.FindIndex(op => op.Calls(color));
            if (render < 0 || article <= render + 2 || output <= article
                || (code[article - 2].opcode != OpCodes.Ldloca && code[article - 2].opcode != OpCodes.Ldloca_S)
                || !PlaceNameGenerationPatch.Unlabelled(code[article - 2]) || !PlaceNameGenerationPatch.Unlabelled(code[render])
                || !PlaceNameGenerationPatch.Unlabelled(code[output]))
                return code;

            var display = generator.DeclareLocal(typeof(string));
            var stockName = generator.DeclareLocal(typeof(string));
            code[output].operand = AccessTools.DeclaredMethod(typeof(AnnalItemName), nameof(AnnalItemName.Color));
            code.Insert(output, new CodeInstruction(OpCodes.Ldloc, stockName));
            code.InsertRange(article - 2, new[] {
                new CodeInstruction(code[article - 2].opcode, code[article - 2].operand),
                new CodeInstruction(OpCodes.Ldloc, display),
                new CodeInstruction(OpCodes.Ldloca, stockName),
                CodeInstruction.Call(typeof(TavernItemNamePatch), nameof(UseDisplay)),
            });
            code[render].opcode = OpCodes.Call;
            code[render].operand = AccessTools.DeclaredMethod(typeof(TavernItemNamePatch), nameof(Render));
            code.Insert(render, new CodeInstruction(OpCodes.Ldloca, display));
            return code;
        }
    }
}
