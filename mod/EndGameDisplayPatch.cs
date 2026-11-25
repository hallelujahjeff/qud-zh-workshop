namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using ConsoleLib.Console;
    using HarmonyLib;
    using Qud.API;
    using Qud.UI;
    using XRL.Core;
    using XRL.Language;
    using XRL.UI;
    using XRL.UI.Framework;
    using XRL.World;
    using XRL.World.Conversations;
    using XRL.World.Conversations.Parts;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Delegates;

    [HarmonyPatch(typeof(Faction), nameof(Faction.GetRankText))]
    internal static class FactionRankTextPatch
    {
        private static string DisplayRank(string rank, Faction faction)
        {
            if (!QuestText.IsChinese)
                return rank;
            string display = faction.GetDisplayRank(rank);
            if (faction.Name == "Barathrumites" && Strings.TryGetString("QudL10n.DialogueFaction.Rank.Barathrumites",
                rank + "\n" + display, out string localized))
                display = localized;
            return NativeParameterReplacers.StripRoundMarks(display);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var setArgument = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            var sites = Enumerable.Range(0, code.Count - 3).Where(i => code[i].LoadsConstant("rank")
                && code[i + 1].IsLdloc() && code[i + 2].opcode == OpCodes.Ldc_I4_0 && code[i + 3].Calls(setArgument)).ToArray();
            if (sites.Length == 1)
                code.InsertRange(sites[0] + 2, new[] {
                    new CodeInstruction(OpCodes.Ldarg_0),
                    CodeInstruction.Call(typeof(FactionRankTextPatch), nameof(DisplayRank)),
                });
            return code;
        }
    }

    internal static class EndingText
    {
        internal static string Present(string source)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(source))
                return source;
            if (ConsumedDeathContext.Summary(source) is string consumed)
                return consumed;
            if (SpecialDeathText.Summary(source) is string special)
                return special;
            if (DamageDeathText.Summary(source) is string damage)
                return damage;
            return (Strings.TryGetString("QudL10n.RightPanelLog.EndGame.Cause", source, out string text)
                || Strings.TryGetString("QudL10n.RightPanelLog.Game.DeathReason", source, out text))
                && !string.IsNullOrEmpty(text) ? text : source;
        }
    }

    [HarmonyPatch(typeof(EndGame), nameof(EndGame.HandleEvent), new[] { typeof(EnterElementEvent) })]
    internal static class EndingConfirmationPatch
    {
        private static string Translate(string source, string keyword)
        {
            const string Heading = "End game?";
            const string Scope = "EndGame Confirmation Prompt";
            const string Frame = Heading + "\n\nType =confirmation= to confirm.";
            if (!QuestText.IsChinese)
                return source;
            if (source == Heading)
                return Strings._S(Scope, source);
            return source == Heading + "\n\nType " + keyword + " to confirm."
                && Strings.TryGetString(Scope, Frame, out string text) && !string.IsNullOrEmpty(text)
                ? text.StartReplace().SetArgument("confirmation", keyword, Silent: true).ToString() : source;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var ask = AccessTools.Method(typeof(Popup), nameof(Popup.AskString));
            int[] sites = Enumerable.Range(0, code.Count - 14)
                .Where(i => code[i].LoadsConstant("End game?") && code[i + 1].opcode == OpCodes.Ldloc_1
                    && code[i + 2].Calls(concat) && code[i + 14].Calls(ask)
                    && PlaceNameGenerationPatch.Unlabelled(code[i + 3])).ToArray();
            if (sites.Length == 1)
                code.InsertRange(sites[0] + 3, new[] { new CodeInstruction(OpCodes.Ldloc_0),
                    CodeInstruction.Call(typeof(EndingConfirmationPatch), nameof(Translate)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(ThinWorld), nameof(ThinWorld.CrossIntoBrightsheol))]
    internal static class BrightsheolDisplayPatch
    {
        private static string Translate(string source, string scope) => QuestText.IsChinese ? Strings._S(scope, source) : source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var destinations = new[] {
                (Text: "Crossing into Brightsheol will retire your character. Are you sure you want to do it? Type 'CROSS' to confirm.",
                    Offset: 11, Method: AccessTools.Method(typeof(Popup), nameof(Popup.AskString)), Scope: "QudL10n.Results.EndingPrompt"),
                (Text: "You crossed into Brightsheol.", Offset: 11, Method: AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment),
                    new[] { typeof(string), typeof(string), typeof(string), typeof(string), typeof(string), typeof(MuralCategory), typeof(MuralWeight),
                        typeof(string), typeof(long), typeof(bool) }), Scope: "QudL10n.QuestJournal.ThinWorld"),
            };
            var sites = new List<(int Index, string Scope)>();
            foreach (var destination in destinations)
            {
                int[] matches = Enumerable.Range(0, code.Count - destination.Offset)
                    .Where(i => code[i].LoadsConstant(destination.Text) && code[i + destination.Offset].Calls(destination.Method)
                        && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
                if (matches.Length != 1)
                    return code;
                sites.Add((matches[0] + 1, destination.Scope));
            }
            foreach (var (index, scope) in sites.OrderByDescending(site => site.Index))
                code.InsertRange(index, new[] { new CodeInstruction(OpCodes.Ldstr, scope),
                    CodeInstruction.Call(typeof(BrightsheolDisplayPatch), nameof(Translate)) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class EndingCreditsPatch
    {
        private static MethodBase TargetMethod()
            => AccessTools.Method(AccessTools.Inner(typeof(EndGame), "<>c__DisplayClass48_0"), "<RunCreditsAsync>b__0");

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var caption = AccessTools.Field(typeof(EndgameCredits), nameof(EndgameCredits.tombstoneText));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var setText = AccessTools.Method(typeof(UITextSkin), nameof(UITextSkin.SetText), new[] { typeof(string) });
            int[] sites = Enumerable.Range(0, code.Count - 4)
                .Where(i => code[i].LoadsField(caption) && code[i + 1].LoadsConstant("\n")
                    && code[i + 2].opcode == OpCodes.Ldloc_1 && code[i + 3].Calls(concat) && code[i + 4].Calls(setText)
                    && PlaceNameGenerationPatch.Unlabelled(code[i + 3])).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 3, CodeInstruction.Call(typeof(EndingText), nameof(EndingText.Present)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class EndingSummaryCaptionPatch
    {
        private static MethodBase TargetMethod()
            => AccessTools.AsyncMoveNext(AccessTools.Method(typeof(GameSummaryScreen), nameof(GameSummaryScreen._ShowGameSummary)));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var caption = AccessTools.Field(typeof(GameSummaryScreen), nameof(GameSummaryScreen.causeText));
            var setText = AccessTools.Method(typeof(UITextSkin), nameof(UITextSkin.SetText), new[] { typeof(string) });
            int[] sites = Enumerable.Range(0, code.Count - 3)
                .Where(i => code[i].LoadsField(caption) && code[i + 1].opcode == OpCodes.Ldarg_0
                    && code[i + 2].operand is FieldInfo field && field.Name == "cause" && field.FieldType == typeof(string)
                    && code[i + 3].Calls(setText) && PlaceNameGenerationPatch.Unlabelled(code[i + 3])).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 3, CodeInstruction.Call(typeof(EndingText), nameof(EndingText.Present)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class EndingScoreDetailsPatch
    {
        private static MethodBase TargetMethod()
            => AccessTools.Method(typeof(XRLCore), nameof(XRLCore.ConstructScore),
                new[] { typeof(string), typeof(TextBuilder), typeof(string).MakeByRefType() });

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            var appendChar = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(char) });
            int start = code.FindIndex(instruction => instruction.LoadsConstant("Core GameEnd DateTime"));
            int end = code.FindIndex(instruction => instruction.LoadsConstant("Core GameEnd Level"));
            if (start < 0 || end <= start)
                return code;
            int[] sites = Enumerable.Range(start, end - start - 2)
                .Where(i => code[i].Calls(append) && code[i + 1].LoadsConstant(10) && code[i + 2].Calls(appendChar)
                    && PlaceNameGenerationPatch.Unlabelled(code[i])).ToArray();
            if (sites.Length == 2)
                foreach (int site in sites.Reverse())
                    code.Insert(site, CodeInstruction.Call(typeof(EndingText), nameof(EndingText.Present)));
            return code;
        }
    }

    [HarmonyPatch(typeof(GameSummaryUI), nameof(GameSummaryUI.Show))]
    internal static class ClassicSummaryDisplayPatch
    {
        private const string Saved = "Your tombstone file was saved:\n\n";
        private const string Failed = "There was an error saving: ";

        private static string Label(string source)
            => QuestText.IsChinese ? Strings._S("QudL10n.Results.LegacySummary", source) : source;

        private static string SaveResult(string prefix, string path)
        {
            string scope = prefix == Saved ? "QudL10n.RightPanelLog.LOC-006377" : "QudL10n.RightPanelLog.LOC-006378";
            return QuestText.IsChinese && Strings.TryGetString(scope, "Result", out string frame) && !string.IsNullOrEmpty(frame)
                ? frame.StartReplace().SetArgument("detail", path, Silent: true).ToString() : string.Concat(prefix, path);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var write = AccessTools.Method(typeof(ScreenBuffer), nameof(ScreenBuffer.Write),
                new[] { typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(List<string>), typeof(int) });
            var replace = AccessTools.Method(typeof(string), nameof(string.Replace), new[] { typeof(string), typeof(string) });
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var popup = AccessTools.Method(typeof(Popup), nameof(Popup.Show));
            var headings = new[] { "[ &wGame Summary && Chronology&y ]", " &WESC&y - Exit ", " [&Ws or F1&y - save tombstone file]" };
            var display = new List<int>();
            var results = new List<int>();
            foreach (string title in headings)
            {
                int[] sites = Enumerable.Range(0, code.Count - 6).Where(i => code[i].LoadsConstant(title)
                    && code[i + 6].Calls(write) && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
                if (sites.Length != 1)
                    return code;
                display.Add(sites[0] + 1);
            }
            int waiting = code.FindIndex(op => op.LoadsConstant("<requesting leaderboard results...>"));
            int leader = code.FindIndex(op => op.LoadsConstant(" &ySteam leaderboard results &C"));
            if (waiting < 0 || leader < 0 || !code[waiting + 1].Calls(replace) || code[leader + 1].opcode != OpCodes.Stelem_Ref
                || !PlaceNameGenerationPatch.Unlabelled(code[waiting + 1]) || !PlaceNameGenerationPatch.Unlabelled(code[leader + 1]))
                return code;
            display.Add(waiting + 1);
            display.Add(leader + 1);
            foreach (string prefix in new[] { Saved, Failed })
            {
                int[] sites = Enumerable.Range(0, code.Count - 11)
                    .Where(i => code[i].LoadsConstant(prefix) && code[i + 3].Calls(concat) && code[i + 11].Calls(popup)).ToArray();
                if (sites.Length != 1)
                    return code;
                results.Add(sites[0] + 3);
            }
            foreach (int index in results)
                code[index].operand = AccessTools.Method(typeof(ClassicSummaryDisplayPatch), nameof(SaveResult));
            foreach (int index in display.OrderByDescending(i => i))
                code.Insert(index, CodeInstruction.Call(typeof(ClassicSummaryDisplayPatch), nameof(Label)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class AchievementDisplayPatch
    {
        private const string Scope = "QudL10n.Results.Achievement.";
        private static readonly MethodInfo Row = AccessTools.Method(typeof(AchievementViewRow), nameof(AchievementViewRow.SetAchievementData));
        private static readonly MethodInfo Progress = AccessTools.Method(typeof(AchievementInfo), nameof(AchievementInfo.NotifyProgress));
        private static readonly MethodInfo Unlock = AccessTools.Method(typeof(AchievementInfo), nameof(AchievementInfo.NotifyUnlock));
        private static readonly FieldInfo NameField = AccessTools.Field(typeof(AchievementInfo), nameof(AchievementInfo.Name));
        private static readonly FieldInfo DescriptionField = AccessTools.Field(typeof(AchievementInfo), nameof(AchievementInfo.Description));

        private static IEnumerable<MethodBase> TargetMethods() => new MethodBase[]
        {
            Row, Progress, Unlock, AccessTools.Constructor(typeof(AchievementInfoData), new[] { typeof(AchievementInfo) }),
        };

        private static string Text(string context, string raw) => QuestText.IsChinese && raw != null
            && Strings.TryGetString(Scope + context, raw, out string display) && !string.IsNullOrEmpty(display) ? display : raw;

        private static string Name(AchievementInfo achievement) => Text("Name." + achievement.ID, achievement.Name);
        private static string Description(AchievementInfo achievement) => Text("Description." + achievement.ID, achievement.Description);
        private static string NotificationCaption(string raw) => Text("Notification", raw);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList();
            var names = code.Where(op => op.LoadsField(NameField)).ToArray();
            var descriptions = code.Where(op => op.LoadsField(DescriptionField)).ToArray();
            if (names.Length != 1 || descriptions.Length != (__originalMethod == Row ? 1 : 0))
                return code;

            int notification = -1;
            if (__originalMethod == Progress || __originalMethod == Unlock)
            {
                string original = __originalMethod == Progress ? "Achievement progress." : "Achievement unlocked!";
                var sites = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsConstant(original)
                    && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
                if (sites.Length != 1)
                    return code;
                notification = sites[0] + 1;
            }

            names[0].opcode = OpCodes.Call;
            names[0].operand = AccessTools.Method(typeof(AchievementDisplayPatch), nameof(Name));
            if (descriptions.Length == 1)
            {
                descriptions[0].opcode = OpCodes.Call;
                descriptions[0].operand = AccessTools.Method(typeof(AchievementDisplayPatch), nameof(Description));
            }
            if (notification >= 0)
                code.Insert(notification, CodeInstruction.Call(typeof(AchievementDisplayPatch), nameof(NotificationCaption)));
            return code;
        }
    }

    [HarmonyPatch(typeof(Faction), nameof(Faction.DisplayName), MethodType.Getter)]
    internal static class CodaCultNamePatch
    {
        internal const string Coda = "QudL10n.DialogueFaction.CodaFaction";
        internal const string CultPrefix = "Cult of ";

        private static void Postfix(Faction __instance, ref string __result)
        {
            if (QuestText.IsChinese && __instance.Name == "PlayerCult" && __result?.StartsWith(CultPrefix, StringComparison.Ordinal) == true
                && __result.Length > CultPrefix.Length)
                __result = CharacterSheetText.Frame(Coda, "Cult of =player=", ("player", __result[CultPrefix.Length..])) ?? __result;
        }
    }

    [HarmonyPatch]
    internal static class GeneratedFactionNamePatch
    {
        private const string Coda = CodaCultNamePatch.Coda;
        private const string Cult = "QudL10n.DialogueFaction.SavedSultanCult";
        private const string VillagePrefix = "villagers of ";
        private static readonly string[] Orders = {
            "brood", "cabal", "church", "clan", "cult", "family", "flock", "folk",
            "host", "kinfolk", "kith", "order", "people", "sect", "society",
        };

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(Faction), nameof(Faction.GetFormattedName), Type.EmptyTypes),
            AccessTools.DeclaredMethod(typeof(FactionsScreen), "WriteFaction"),
            AccessTools.DeclaredMethod(typeof(FactionReplacers), nameof(FactionReplacers.Name)),
            AccessTools.DeclaredMethod(typeof(FactionReplacers), nameof(FactionReplacers.FormattedNameColor)),
            AccessTools.DeclaredMethod(typeof(FactionReplacers), nameof(FactionReplacers.GetFactionName), new[] { typeof(VariableContext) }),
            AccessTools.DeclaredMethod(typeof(FactionReplacers), nameof(FactionReplacers.MostHatedFactionName)),
            AccessTools.DeclaredMethod(typeof(FactionReplacers), nameof(FactionReplacers.MostSecondHatedFactionName)),
        };

        private static string DisplayName(Faction faction)
        {
            string raw = faction.DisplayName;
            return QuestText.IsChinese && !string.IsNullOrEmpty(raw) ? Present(faction, raw) ?? raw : raw;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var getter = AccessTools.PropertyGetter(typeof(Faction), nameof(Faction.DisplayName));
            var display = AccessTools.Method(typeof(GeneratedFactionNamePatch), nameof(DisplayName));
            foreach (var op in instructions)
            {
                if (op.Calls(getter))
                {
                    op.opcode = OpCodes.Call;
                    op.operand = display;
                }
                yield return op;
            }
        }

        private static string Present(Faction faction, string raw)
        {
            string identity = faction.Name;
            if (identity?.Length == 11 && identity.StartsWith("SultanCult", StringComparison.Ordinal) && identity[10] is >= '1' and <= '5')
                return SultanCult(raw, HistoryAPI.GetSultanForPeriod(identity[10] - '0'));
            bool coda = XRL.The.Game?.StringGameState != null && EndGame.IsAnyNorthSheva;
            if (coda && identity is "Barathrumites" or "Hindren" or "Mechanimists" or "Nephilim")
                return ClassicInterfaceText.Find(Coda + "." + identity, raw);
            if (identity?.StartsWith(VillagePrefix, StringComparison.Ordinal) == true
                && raw.StartsWith(VillagePrefix, StringComparison.Ordinal) && raw.Length > VillagePrefix.Length
                && (identity == raw || coda) && faction.GetIntProperty("Village") == 1 && !string.IsNullOrEmpty(faction.EntityID)
                && HistoryAPI.GetEntityCurrentSnapshot(faction.EntityID) is HistoryKit.HistoricEntitySnapshot village
                && identity == VillagePrefix + village.GetProperty("name"))
                return CharacterSheetText.Frame(Coda, "villagers of =place=", ("place", PlaceText.PresentDecorated(raw[VillagePrefix.Length..])));
            return null;
        }

        private static string SultanCult(string raw, HistoryKit.HistoricEntitySnapshot sultan)
        {
            if (sultan == null || sultan.GetProperty("cultName") != raw)
                return null;
            string name = sultan.GetProperty("name");
            if (raw == CodaCultNamePatch.CultPrefix + name)
                return RenderCult("Sultan", name);
            string root = sultan.GetProperty("nameRoot", name);
            if (string.IsNullOrEmpty(root))
                return null;
            string adherent = Grammar.GetWordRoot(root) + "ian";
            int.TryParse(sultan.GetProperty("suffix", "0"), out int suffix);
            string ordinal = suffix > 0 ? new TranslatorEnglish().Ordinal(suffix) + " " : "";
            var cognomens = sultan.GetList("cognomen").Select(Grammar.TrimLeadingThe).ToArray();
            foreach (string kind in Orders)
            {
                string noun = kind.InitUpper();
                foreach (string epithet in cognomens)
                {
                    if (raw == noun + " of the " + epithet)
                        return RenderCult("Venerate", epithet, kind);
                    if (raw == epithet + " " + noun)
                        return RenderCult("Epithet", epithet, kind);
                }
                if (raw.Equals(ordinal + adherent + " " + noun, StringComparison.OrdinalIgnoreCase))
                    return RenderCult(suffix > 0 ? "Branch" : "Root", root, kind, suffix);
            }
            return null;
        }

        private static string RenderCult(string kind, string name, string term = null, int number = 0)
            => CharacterSheetText.Frame(Cult, kind, ("name", PlaceText.PresentDecorated(name)),
                ("kind", term == null ? "" : ClassicInterfaceText.Compact(Cult + ".Term", term)),
                ("number", number.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    [HarmonyPatch(typeof(FactionInterest), nameof(FactionInterest.GetDescription))]
    internal static class FactionInterestCachePatch
    {
        private sealed class Locale
        {
            internal string Language;
        }

        private static readonly ConditionalWeakTable<FactionInterest, Locale> CachedLocales = new();

        private static bool Prefix(FactionInterest __instance, ref string ___DescriptionCache, ref string __result)
        {
            if (!string.IsNullOrEmpty(__instance.Description))
            {
                __result = __instance.Description;
                return false;
            }
            var state = CachedLocales.GetValue(__instance, _ => new Locale());
            string language = LanguageLoader.ActiveLanguage;
            if (state.Language != language)
            {
                ___DescriptionCache = null;
                state.Language = language;
            }
            return true;
        }
    }
}
