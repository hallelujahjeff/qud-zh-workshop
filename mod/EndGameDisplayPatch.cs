namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using System.Text.RegularExpressions;
    using ConsoleLib.Console;
    using HarmonyLib;
    using HistoryKit;
    using Qud.API;
    using Qud.UI;
    using XRL;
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

    [HarmonyPatch(typeof(EndGame), nameof(EndGame.CreatePlayer))]
    internal static class CodaPlayerShortDescriptionArchivePatch
    {
        internal static string Present(string original)
            => ClassicInterfaceText.Find("Chargen GameBoot Player Short Description", original) ?? original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var setter = AccessTools.PropertySetter(typeof(Description), nameof(Description.Short));
            int[] sites = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsConstant("It's you.")
                && code[i + 1].Calls(setter) && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(CodaPlayerShortDescriptionArchivePatch), nameof(Present)));
            return code;
        }
    }

    [HarmonyPatch(typeof(Faction), nameof(Faction.GetDisplayRank))]
    internal static class FactionDisplayRankPatch
    {
        private static void Postfix(Faction __instance, string RankTerm, ref string __result)
        {
            if (QuestText.IsChinese && RankTerm != null && __instance.Name == "Barathrumites"
                && Strings.TryGetString("QudL10n.DialogueFaction.Rank.Barathrumites", RankTerm + "\n" + __result, out string localized))
                __result = NativeParameterReplacers.StripRoundMarks(localized);
        }
    }

    [HarmonyPatch(typeof(FactionReplacers), nameof(FactionReplacers.FactionAddress))]
    internal static class FactionAddressArchivePatch
    {
        private static string Present(string address, string factionName, string rank)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(address))
                return null;
            if (factionName == "Barathrumites" && !string.IsNullOrEmpty(rank) && Factions.GetIfExists(factionName) is Faction faction)
            {
                string displayRank = faction.GetDisplayRank(rank);
                if (!string.IsNullOrEmpty(displayRank) && displayRank != rank)
                    return displayRank;
            }
            return ClassicInterfaceText.Find("QudNativeReview Faction Address " + factionName, address.ToLowerInvariant()) ?? address;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var rankFromReputation = AccessTools.DeclaredMethod(typeof(Reputation), nameof(Reputation.GetFactionRank), new[] { typeof(string) });
            var player = AccessTools.DeclaredPropertyGetter(typeof(The), nameof(The.Player));
            var isPlural = AccessTools.DeclaredPropertyGetter(typeof(GameObject), nameof(GameObject.IsPlural));
            int rankAt = code.FindIndex(op => op.Calls(rankFromReputation)) + 1;
            int pluralAt = code.FindIndex(op => op.Calls(isPlural)) - 3;
            if (rankAt <= 0 || rankAt >= pluralAt || code[rankAt].opcode != OpCodes.Stloc_0
                || code[pluralAt].opcode != OpCodes.Ldloc_2 || code[pluralAt + 1].opcode != OpCodes.Brtrue_S
                || !code[pluralAt + 2].Calls(player) || code[pluralAt].blocks.Count != 0)
                return code;

            var rank = generator.DeclareLocal(typeof(string));
            var native = generator.DefineLabel();
            var discard = new CodeInstruction(OpCodes.Pop);
            discard.labels.Add(native);
            code.InsertRange(pluralAt, new[] {
                CodeInstruction.LoadLocal(0).MoveLabelsFrom(code[pluralAt]),
                CodeInstruction.LoadLocal(1),
                new CodeInstruction(OpCodes.Ldloc, rank),
                CodeInstruction.Call(typeof(FactionAddressArchivePatch), nameof(Present)),
                new CodeInstruction(OpCodes.Dup),
                new CodeInstruction(OpCodes.Brfalse_S, native),
                new CodeInstruction(OpCodes.Ret),
                discard,
            });
            code.InsertRange(rankAt + 1, new[] { CodeInstruction.LoadLocal(0), new CodeInstruction(OpCodes.Stloc, rank) });
            return code;
        }
    }

    [HarmonyPatch(typeof(Faction), nameof(Faction.GetRankText))]
    internal static class FactionRankTextPatch
    {
        internal static string DisplayRank(string rank, Faction faction)
        {
            return QuestText.IsChinese ? NativeParameterReplacers.StripRoundMarks(faction.GetDisplayRank(rank)) : rank;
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

    [HarmonyPatch]
    internal static class ReputationNoticePatch
    {
        private const string Change = "QudL10n.RightPanelLog.Reputation";
        private const string Promotion = "QudL10n.RightPanelLog.ReputationRank";
        private const string Worship = "QudL10n.RightPanelLog.LOC-000831";
        private const string Blasphemy = "QudL10n.RightPanelLog.LOC-000832";
        private const string Loved = "QudL10n.LOC-000825";
        private const string LovedStart = "You became loved among ";
        private const string MuralStart = "While wandering around ";
        private const string GospelStart = "Deep in the wilds of ";
        private const string QualityStart = "<spice.elements.";
        private const string QualityEnd = ".quality.!random>";
        private const string LovedStory = "=place=, =historyName= stumbled upon a clan of =factionName= performing a secret ritual. Because of =possessive= =quality=, they accepted =acceptedObjective= into their fold and taught =taughtObjective= their secrets.";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(Reputation), nameof(Reputation.SetFactionRank));
            yield return AccessTools.DeclaredMethod(typeof(Reputation), nameof(Reputation.Modify), new[] {
                typeof(Faction), typeof(int), typeof(string), typeof(TextBuilder), typeof(string),
                typeof(bool), typeof(bool), typeof(bool), typeof(bool)
            });
            yield return AccessTools.DeclaredMethod(typeof(Reputation), "ApplyFactionWorshipAttitudes");
            yield return AccessTools.DeclaredMethod(typeof(Reputation), "ApplyFactionBlasphemyAttitudes");
        }

        private static string RankNotice(string original, string factionName, string rank)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(Promotion, "Promoted", out string frame))
                return original;
            var faction = Factions.GetIfExists(factionName);
            string name = faction == null ? factionName : faction.GetFormattedName();
            string title = faction == null ? rank : FactionRankTextPatch.DisplayRank(rank, faction);
            return frame.StartReplace().SetArgument("faction", CombatNoticeText.Reference(name))
                .SetArgument("rank", title).ToString();
        }

        private static void ReputationChange(TextBuilder output, Faction faction, int amount, int score,
            char color, string standing, string because, string type, bool singleLine)
        {
            if (!QuestText.IsChinese)
                return;
            string key = amount > 0 ? "Increase" : "Decrease";
            if (!string.IsNullOrEmpty(because))
                key += "WithCause";
            string second = null;
            if (!Strings.TryGetString(Change, key, out string frame)
                || (standing != null && !Strings.TryGetString(Change, standing, out second)))
                return;
            string name = faction.GetFormattedName();
            string line = frame.StartReplace().SetArgument("faction", name).SetArgument("amount", Math.Abs(amount))
                .SetArgument("score", "{{" + color + "|" + score.ToString(CultureInfo.InvariantCulture) + "}}")
                .SetArgument("cause", Reason(because, type), Silent: true).ToString();
            if (second != null)
                line = NativeParameterReplacers.StripRoundMarks(line) + (singleLine ? " " : "\n\n")
                    + second.StartReplace().SetArgument("faction", name).SetArgument("color", color.ToString()).ToString();
            output.Clear().Append(line);
        }

        private static string Reason(string because, string type)
        {
            if (string.IsNullOrEmpty(because))
                return "";
            string prefix = type switch {
                "WaterRitualFactionAward" => "because they love ",
                "WaterRitualAttitudeAward" => "because they regard ",
                "WaterRitualFriendAward" => "because they admire ",
                "WaterRitualDislikeAward" => "because they dislike ",
                "WaterRitualHateAward" => "because they despise ",
                _ => null,
            };
            if (prefix != null && because.Length > prefix.Length && because.StartsWith(prefix, StringComparison.Ordinal)
                && Strings.TryGetString(Change, type, out string frame))
                return frame.StartReplace().SetArgument("partner", because.Substring(prefix.Length)).ToString();
            return NativeParameterReplacers.StripRoundMarks(because.Capitalize()).TrimEnd(',', '，');
        }

        private static ReplaceBuilder LovedFrame(string key, string factionName, Faction faction)
        {
            if (ClassicInterfaceText.Find(Loved, key) is not string frame)
                return null;
            var player = The.Player;
            return frame.StartReplace().SetArgument("factionName", factionName ?? "", Silent: true)
                .SetArgument("faction", faction, Silent: true).SetArgument("player", player, Silent: true)
                .SetArgument("zone", player?.CurrentZone, Silent: true);
        }

        private static string LovedNotice(string prefix, string factionName, string suffix, Faction faction)
            => LovedFrame(prefix + "=factionName=" + suffix, factionName, faction)?.ToString() ?? string.Concat(prefix, factionName, suffix);

        private static string LovedHistory(string[] pieces, Faction faction)
        {
            if (pieces.Length != 13)
                return string.Concat(pieces);
            bool mural = pieces[0] == MuralStart;
            var frame = LovedFrame(pieces[0] + LovedStory, pieces[3], faction);
            if (frame == null)
                return string.Concat(pieces);
            string quality = mural ? pieces[7] : QualityQuery(QualityStart + pieces[7] + QualityEnd);
            return frame.SetArgument("place", pieces[1], Silent: true)
                .SetArgument("historyName", "=name=", Silent: true)
                .SetArgument("possessive", pieces[5], Silent: true).SetArgument("quality", quality, Silent: true)
                .SetArgument("acceptedObjective", pieces[9], Silent: true).SetArgument("taughtObjective", pieces[11], Silent: true).ToString();
        }

        private static string QualityQuery(string query)
        {
            if (!QuestText.IsChinese || !query.StartsWith(QualityStart, StringComparison.Ordinal)
                || !query.EndsWith(QualityEnd, StringComparison.Ordinal) || query.Length <= QualityStart.Length + QualityEnd.Length)
                return query;
            string domain = query[QualityStart.Length..^QualityEnd.Length];
            return HistoricSpice.root?["nativeTemplateReview"]?["elements"]?[domain]?["quality"] is { HasValues: true }
                ? query.Insert("<spice.".Length, "nativeTemplateReview.") : query;
        }

        private static string LovedQuality(string source, Random random) => HistoricStringExpander.ExpandString(QualityQuery(source), random);

        private static void PatchLovedHistory(List<CodeInstruction> code)
        {
            var strings = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var array = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var add = AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment));
            var expand = AccessTools.DeclaredMethod(typeof(HistoricStringExpander), nameof(HistoricStringExpander.ExpandString), new[] { typeof(string), typeof(Random) });
            int end = code.FindIndex(op => op.Calls(add));
            int known = code.FindIndex(op => op.LoadsConstant(LovedStart));
            int mural = code.FindIndex(op => op.LoadsConstant(MuralStart));
            int gospel = code.FindIndex(op => op.LoadsConstant(GospelStart));
            if (known < 0 || mural <= known || gospel <= mural || end <= gospel)
                return;
            int notice = code.FindIndex(known + 1, mural - known - 1, op => op.Calls(strings));
            int first = code.FindIndex(mural + 1, gospel - mural - 1, op => op.Calls(array));
            int second = code.FindIndex(gospel + 1, end - gospel - 1, op => op.Calls(array));
            int quality = code.FindIndex(mural + 1, gospel - mural - 1, op => op.Calls(expand));
            if (notice < 0 || first < 0 || second < 0 || !code[notice - 1].LoadsConstant(" and were treated as one of their own.")
                || quality < 0 || quality >= first || !code[first - 2].LoadsConstant(" their secrets.") || !code[second - 2].LoadsConstant(" their secrets."))
                return;
            code[quality].operand = AccessTools.DeclaredMethod(typeof(ReputationNoticePatch), nameof(LovedQuality));
            foreach (int site in new[] { second, first, notice })
            {
                code[site].operand = AccessTools.DeclaredMethod(typeof(ReputationNoticePatch), site == notice ? nameof(LovedNotice) : nameof(LovedHistory));
                code.Insert(site, CodeInstruction.LoadArgument(1).MoveLabelsFrom(code[site]));
            }
        }

        private static TextBuilder ShrineSummary(TextBuilder output, string end, string name, bool blasphemy)
        {
            if (!QuestText.IsChinese)
                return output.Append(end);
            string prefix = (blasphemy ? "Your blasphemy against " : "Your worship of ") + name;
            string original = output.ToString();
            if (!original.StartsWith(prefix, StringComparison.Ordinal))
                return output.Append(end);
            string clause = original.Substring(prefix.Length);
            const string mixedApproval = " while meeting with the approval of others";
            const string mixedCondemnation = " while making you infamous to others";
            string mixed = "";
            if (clause.EndsWith(mixedApproval, StringComparison.Ordinal))
                mixed = mixedApproval;
            else if (clause.EndsWith(mixedCondemnation, StringComparison.Ordinal))
                mixed = mixedCondemnation;
            string key = clause.Substring(0, clause.Length - mixed.Length) switch {
                " has made you infamous to many across Qud" => "ManyCondemn",
                " has ennobled you in the eyes of many across Qud" => "ManyApprove",
                " has made you infamous to some across Qud" => "SomeCondemn",
                " has ennobled you in the eyes of some across Qud" => "SomeApprove",
                " has been noted by some across Qud" => "SomeNoted",
                " has been noted by many across Qud" => "ManyNoted",
                _ => null,
            };
            if (key == null || !Strings.TryGetString(blasphemy ? Blasphemy : Worship,
                key + (mixed.Length > 0 ? "Mixed" : ""), out string frame))
                return output.Append(end);
            return output.Clear().Append(frame.StartReplace().SetArgument("being", name ?? "").ToString()).Append("\n\n");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            if (original.Name == nameof(Reputation.SetFactionRank))
            {
                int concat = Array.IndexOf(offsets, 0x0047);
                if (concat >= 0 && code[concat].Calls(AccessTools.Method(typeof(string), nameof(string.Concat),
                    new[] { typeof(string[]) })))
                    code.InsertRange(concat + 1, new[] {
                        CodeInstruction.LoadArgument(1), CodeInstruction.LoadArgument(2),
                        CodeInstruction.Call(typeof(ReputationNoticePatch), nameof(RankNotice)),
                    });
            }
            else if (original.Name == nameof(Reputation.Modify))
            {
                int sink = Array.IndexOf(offsets, 0x03B3);
                if (sink >= 0 && code[sink].IsLdarg(4) && code[sink + 1].opcode == OpCodes.Brtrue_S)
                    code.InsertRange(sink, new[] {
                        CodeInstruction.LoadLocal(14).MoveLabelsFrom(code[sink]),
                        CodeInstruction.LoadArgument(1), CodeInstruction.LoadLocal(1), CodeInstruction.LoadLocal(3),
                        CodeInstruction.LoadLocal(4), CodeInstruction.LoadLocal(10), CodeInstruction.LoadArgument(3),
                        CodeInstruction.LoadArgument(5), CodeInstruction.LoadArgument(8),
                        CodeInstruction.Call(typeof(ReputationNoticePatch), nameof(ReputationChange)),
                    });
                PatchLovedHistory(code);
            }
            else
            {
                bool blasphemy = original.Name == "ApplyFactionBlasphemyAttitudes";
                int append = Array.IndexOf(offsets, blasphemy ? 0x0169 : 0x014D);
                if (append > 0 && code[append - 1].LoadsConstant(".\n\n")
                    && code[append].Calls(AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Append),
                        new[] { typeof(string) })))
                {
                    var name = CodeInstruction.LoadArgument(2).MoveLabelsFrom(code[append]);
                    code[append].opcode = OpCodes.Call;
                    code[append].operand = AccessTools.Method(typeof(ReputationNoticePatch), nameof(ShrineSummary));
                    code.InsertRange(append, new[] { name, new CodeInstruction(blasphemy ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0) });
                }
            }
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

    [HarmonyPatch]
    internal static class BrightsheolDisplayPatch
    {
        private const string JournalScope = "QudL10n.QuestJournal.ThinWorld";
        private const string ConsoleScope = "QudL10n.Results.ThinWorldConsole";
        private static readonly Dictionary<string, string> Records = new Dictionary<string, string>
        {
            [nameof(ThinWorld.CrossIntoBrightsheol)] = "You crossed into Brightsheol.",
            [nameof(ThinWorld.RunThinWorldIntroSequence)] = "You crossed into the Thin World, rarefied, and stood before the gate to Brightsheol.",
            [nameof(ThinWorld.TransitToThinWorld)] = "You died and were entombed in the burial chamber of Resheph, the Last Sultan.",
            [nameof(ThinWorld.ReturnToQud)] = "You were reconstituted in the material world with a stronger magnetic charge.",
        };

        private static IEnumerable<MethodBase> TargetMethods()
            => Records.Keys.Select(name => AccessTools.DeclaredMethod(typeof(ThinWorld), name));

        private static string Translate(string source, string scope)
        {
            if (!QuestText.IsChinese)
                return source;
            if (scope == ConsoleScope)
            {
                const int addressLength = 10;
                string operation = source[addressLength..];
                return source[..addressLength] + Strings._S(scope, operation).PadRight(operation.Length);
            }
            return Strings._S(scope, source);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var destinations = new List<(string Text, int Offset, MethodInfo Method, string Scope)> {
                (Records[original.Name], 11, AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), JournalScope),
            };
            if (original.Name == nameof(ThinWorld.CrossIntoBrightsheol))
                destinations.Add(("Crossing into Brightsheol will retire your character. Are you sure you want to do it? Type 'CROSS' to confirm.",
                    11, AccessTools.Method(typeof(Popup), nameof(Popup.AskString)), "QudL10n.Results.EndingPrompt"));
            if (original.Name == nameof(ThinWorld.RunThinWorldIntroSequence))
            {
                var add = AccessTools.Method(typeof(List<string>), nameof(List<string>.Add));
                foreach (string command in new[] { " 00000000 CRK SHELL", " 00000010 GET SEED", " 00000020 MOV BSHEOL", " 00000030 PUT SEED", " 00000040 GRW" })
                    destinations.Add((command, 2, add, ConsoleScope));
            }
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

    internal static class ScoreboardText
    {
        internal const string Classic = "QudL10n.Results.LegacyScoreboard";
        private const string SavedRun = "QudL10n.Results.SavedRun";
        internal const string Board = "QudL10n.Results.Leaderboard";
        private const string Decor = @"(?<decor>\{\{C\|(?:[ΩΦ]|\{\{c\|[ΩΦ]\}\})\}\})";
        private const string Name = @"(?<name>\{\{W\|.+\}\})";
        private const string Number = @"\{\{C\|(?<value>[0-9]+)\}\}";
        private static readonly (string Key, Regex Pattern)[] Headings = {
            ("Title", new("^" + Decor + " Game summary for " + Name + @" \k<decor>$")),
            ("Chronology", new("^" + Decor + " Chronology for " + Name + @" \k<decor>$")),
            ("FinalMessages", new("^" + Decor + " Final Messages for " + Name + @" \k<decor>$")),
        };
        private static readonly Regex ChineseTitle = new("^" + Decor + @" (?:游戏总结关于 " + Name + "|" + Name.Replace("?<name>", "?<alt>")
            + @"\s*的游戏总结) \k<decor>$");
        private static readonly Regex ColoredName = new(@"\A(?<prefix>\{\{[^{}|]+\|)(?<name>[^{}]+)\}\}\z");
        private static readonly (string Key, Regex Pattern)[] Fields = {
            ("Date", new(@"^This game ended on (?<date>.{1,100})\.$")),
            ("Level", new("^You were level " + Number + @"\.$")),
            ("Score", new("^You scored " + Number + @" points?\.$")),
            ("Turns", new("^You survived for " + Number + @" turns?\.$")),
            ("Lairs", new("^You found " + Number + @" lairs?\.$")),
            ("Named", new("^You named " + Number + @" items?\.$")),
            ("Artifacts", new("^You generated " + Number + @" storied items?\.$")),
            ("Advanced", new(@"^The most advanced artifact in your possession was (?:(?:a|an|the) )?(?<value>.+)\.$")),
            ("Mode", new(@"^This game was played in (?<mode>.+) mode\.$")),
        };
        private static readonly (string Key, Regex Pattern)[] Causes = {
            ("Killed", new(@"^You were killed by (?:(?:a|an|the) )?(?<value>.+)\.$")),
            ("Bitten", new(@"^You were bitten to death by (?:(?:a|an|the) )?(?<value>.+)\.$")),
        };

        private static string SavedName(string raw)
        {
            const string scope = SavedRun + ".Name";
            if (ScopedStringLoadPatch.TryGet(scope, raw, out string exact))
                return exact;

            var colored = ColoredName.Match(raw);
            return colored.Success && ScopedStringLoadPatch.TryGet(scope, colored.Groups["name"].Value, out string translated)
                ? colored.Groups["prefix"].Value + translated + "}}"
                : raw;
        }

        private static string Match(string line, (string Key, Regex Pattern)[] candidates, out string key)
        {
            key = null;
            foreach (var candidate in candidates)
            {
                var match = candidate.Pattern.Match(line);
                if (!match.Success || ClassicInterfaceText.Find(SavedRun, candidate.Key) is not string template)
                    continue;
                var builder = template.StartReplace();
                foreach (var field in new[] { "name", "decor", "value", "mode" })
                    if (match.Groups[field].Success)
                    {
                        string value = match.Groups[field].Value;
                        if (field == "value" && candidate.Key is "Advanced" or "Killed" or "Bitten")
                            value = SavedName(value);
                        builder.SetArgument(field, value, Silent: true);
                    }
                if (match.Groups["date"].Success)
                {
                    if (!DateTime.TryParse(match.Groups["date"].Value.Replace(" at ", " "), CultureInfo.InvariantCulture,
                        DateTimeStyles.AllowWhiteSpaces, out var date))
                        return line;
                    builder.SetArgument("date", date.ToString("yyyy年M月d日 HH:mm:ss", CultureInfo.InvariantCulture), Silent: true);
                }
                key = candidate.Key;
                return builder.ToString();
            }
            return line;
        }

        internal static string Details(string original)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(original))
                return original;
            string[] lines = original.Split('\n');
            string title = Match(lines[0].TrimEnd('\r'), Headings, out string heading);
            if (heading != "Title" && !ChineseTitle.IsMatch(NativeParameterReplacers.StripRoundMarks(lines[0].TrimEnd('\r'))))
                return original;
            if (heading == "Title")
                lines[0] = PreserveLineEnding(title, lines[0]);
            bool summary = true;
            bool beforeLevel = true;
            for (int i = 1; i < lines.Length; i++)
            {
                string raw = lines[i].TrimEnd('\r');
                string display = Match(raw, Headings, out string header);
                if (header is "Chronology" or "FinalMessages" || raw.StartsWith("{{C|", StringComparison.Ordinal)
                    && (raw.Contains("的冒险年表") || raw.Contains("最后收到的消息")))
                    summary = false;
                else if (summary)
                {
                    display = Match(raw, Fields, out string field);
                    if (field == "Level" || raw.StartsWith("你的等级为 ", StringComparison.Ordinal))
                        beforeLevel = false;
                    if (beforeLevel && field == null && raw.Length > 0)
                    {
                        if (raw == "You annulled the plagues of the Gyre." && i + 2 < lines.Length && lines[i + 1].TrimEnd('\r').Length == 0)
                        {
                            string ending = raw + "\n\n" + lines[i + 2].TrimEnd('\r');
                            string caption = EndingText.Present(ending);
                            string[] captionLines = caption.Split('\n');
                            if (caption != ending && captionLines.Length == 3 && captionLines[1].Length == 0)
                            {
                                lines[i] = PreserveLineEnding(captionLines[0], lines[i]);
                                lines[i + 2] = PreserveLineEnding(captionLines[2], lines[i + 2]);
                                i += 2;
                                continue;
                            }
                        }
                        display = EndingText.Present(raw);
                        if (display == raw)
                            display = Match(raw, Causes, out _);
                    }
                }
                if (display != raw)
                    lines[i] = PreserveLineEnding(display, lines[i]);
            }
            return string.Join("\n", lines);
        }

        private static string PreserveLineEnding(string display, string original)
            => original.EndsWith("\r", StringComparison.Ordinal) ? display + "\r" : display;

        internal static string BoardTitle(string id)
        {
            if (QuestText.IsChinese && id != null)
            {
                string[] parts = id.Split(':');
                if (parts.Length == 3 && parts[0] is "daily" or "weekly"
                    && int.TryParse(parts[1], out _) && int.TryParse(parts[2], out _)
                    && CharacterSheetText.Frame(Board, parts[0], ("year", parts[1]), ("number", parts[2])) is string title)
                    return NativeParameterReplacers.StripRoundMarks(title);
            }
            string fallback = LeaderboardManager.GetLeaderboardName(id);
            return QuestText.IsChinese ? NativeParameterReplacers.StripRoundMarks(fallback) : fallback;
        }
    }

    [HarmonyPatch(typeof(LeaderboardManager), nameof(LeaderboardManager.GetLeaderboardName))]
    internal static class LeaderboardNameArchivePatch
    {
        private static void Postfix(string id, ref string __result)
        {
            if (!QuestText.IsChinese)
                return;
            string[] parts = id.Split(':');
            string display = parts[0] is "daily" or "weekly"
                ? CharacterSheetText.Frame(ScoreboardText.Board, parts[0] + ".Period",
                    ("year", parts[1]), ("number", parts[2]))
                : CharacterSheetText.Frame(ScoreboardText.Board, "Unknown", ("id", id));
            __result = display ?? __result;
        }
    }

    [HarmonyPatch]
    internal static class ScoreboardDisplayPatch
    {
        private const string Delete = "Are you sure you want to delete this?\n\n";
        private const string Mode = "This game was played in ";
        private static readonly HashSet<string> ClassicLabels = new(StringComparer.Ordinal) {
            "&Y>Local Scores", " &yLocal Scores", "&Y>Daily", " &yDaily", "&Y>Daily (friends)", " &yDaily (friends)",
            "Local Scores", "No high scores!", "This game was played in Classic mode.", "<more...>",
            "&Y[&WR&y - Revisit Epilogue&Y] &Y[&WD / Del&y - Delete&Y]", "&Y[&WD / Del&y - Delete&Y]",
            "loading scores...", "<not connected to provider>", "&WDown&y-next page &WUp&y-previous page", "&W7&y-previous board &W9&y-next board",
        };
        private static readonly HashSet<string> RetryPrompts = new(StringComparer.Ordinal) {
            "An error has occurred, would you like to retry?",
            "An error occurred while posting to the leaderbaord, would you like to try again?",
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Scores), nameof(Scores.Show));
            yield return AccessTools.Method(AccessTools.Inner(typeof(Scores), "<>c__DisplayClass6_1"), "<Show>b__1");
            yield return AccessTools.Method(AccessTools.Inner(typeof(XRLCore), "<>c__DisplayClass122_0"), "<BuildScore>b__1");
            yield return AccessTools.Method(typeof(HighScoresRow), nameof(HighScoresRow.setData));
            yield return AccessTools.Method(typeof(HighScoresScreen), nameof(HighScoresScreen.Show));
            yield return AccessTools.AsyncMoveNext(AccessTools.Method(typeof(HighScoresScreen), nameof(HighScoresScreen.SelectedInfo)));
            yield return AccessTools.AsyncMoveNext(AccessTools.Method(typeof(HighScoresScreen), nameof(HighScoresScreen.HandleDelete)));
        }

        private static string Label(string raw) => ClassicInterfaceText.Compact(ScoreboardText.Classic, raw);
        private static string Retry(string raw) => ClassicInterfaceText.Find(ScoreboardText.Classic, raw) ?? raw;
        private static string Frame(string key, params (string Name, string Value)[] arguments)
            => QuestText.IsChinese ? CharacterSheetText.Frame(ScoreboardText.Classic, key, arguments) : null;
        private static string DeletePrompt(string prefix, string entry)
            => Frame("Delete", ("entry", entry)) ?? prefix + entry;
        private static string GameMode(string prefix, string mode, string suffix)
            => Frame("GameMode", ("mode", mode)) is string text
                ? NativeParameterReplacers.StripRoundMarks(text) : prefix + mode + suffix;
        private static string NumberPair(string prefix, string first, string middle, string second)
        {
            string text = prefix == "Day "
                ? Frame("DailyDate", ("day", first), ("year", second))
                : Frame("Page", ("page", first), ("total", second));
            return text == null ? string.Concat(prefix, first, middle, second) : NativeParameterReplacers.StripRoundMarks(text);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var details = AccessTools.Field(typeof(ScoreEntry2), nameof(ScoreEntry2.Details));
            var boardName = AccessTools.Method(typeof(LeaderboardManager), nameof(LeaderboardManager.GetLeaderboardName));
            if (original.DeclaringType == typeof(Scores))
            {
                var dynamic = new[] { (Delete, 2, nameof(DeletePrompt)), (Mode, 3, nameof(GameMode)),
                    ("Day ", 4, nameof(NumberPair)), ("Page ", 4, nameof(NumberPair)) };
                foreach (var (start, count, replacement) in dynamic)
                {
                    var concat = AccessTools.Method(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), count).ToArray());
                    for (int i = 0; i < code.Count; i++)
                    {
                        if (!code[i].LoadsConstant(start))
                            continue;
                        for (int j = i + 1; j < Math.Min(i + 31, code.Count); j++)
                        {
                            if (!code[j].Calls(concat))
                                continue;
                            code[j].operand = AccessTools.Method(typeof(ScoreboardDisplayPatch), replacement);
                            break;
                        }
                    }
                }
            }
            foreach (var op in code)
            {
                if (op.Calls(boardName))
                    op.operand = AccessTools.Method(typeof(ScoreboardText), nameof(ScoreboardText.BoardTitle));
                yield return op;
                if (op.LoadsField(details))
                    yield return CodeInstruction.Call(typeof(ScoreboardText), nameof(ScoreboardText.Details));
                if (op.opcode != OpCodes.Ldstr || op.operand is not string literal)
                    continue;
                if (RetryPrompts.Contains(literal))
                    yield return CodeInstruction.Call(typeof(ScoreboardDisplayPatch), nameof(Retry));
                else if (original.DeclaringType == typeof(Scores) && ClassicLabels.Contains(literal))
                    yield return CodeInstruction.Call(typeof(ScoreboardDisplayPatch), nameof(Label));
            }
        }
    }

    [HarmonyPatch(typeof(CheckpointingSystem), nameof(CheckpointingSystem.ShowDeathMessage))]
    internal static class CheckpointRetirePromptPatch
    {
        internal const string Scope = "QudL10n.Results.CheckpointRetire";

        private static string Prompt(string context, string source)
        {
            if (!QuestText.IsChinese || !ScopedStringLoadPatch.TryGet(Scope, "Retire", out string template))
                return Strings._S(context, source);
            string keyword = Strings._S("CheckpointingSystem RETIRE", "RETIRE");
            return template.StartReplace().SetArgument("prompt", keyword, Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var lookup = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._S), new[] { typeof(string), typeof(string) });
            int index = code.FindIndex(op => op.LoadsConstant("CheckpointingSystem TypeRetire"));
            if (index >= 0 && index + 2 < code.Count && code[index + 1].LoadsConstant("Type 'RETIRE' to confirm.")
                && code[index + 2].Calls(lookup))
                code[index + 2].operand = AccessTools.DeclaredMethod(typeof(CheckpointRetirePromptPatch), nameof(Prompt));
            return code;
        }
    }

    [HarmonyPatch(typeof(AchievementView), nameof(AchievementView.UpdateMenuBars))]
    internal static class AchievementNavigationPromptPatch
    {
        internal static string Label(string source) => QuestText.IsChinese ? CommonUIStrings.MenuOptionNavigateText : source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            int command = code.FindIndex(op => op.LoadsConstant("NavigationXYAxis"));
            int label = code.FindIndex(op => op.LoadsConstant("navigate"));
            if (command >= 0 && label > command && label - command < 8)
                code.Insert(label + 1, CodeInstruction.Call(typeof(AchievementNavigationPromptPatch), nameof(Label)));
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

        internal static string DisplayName(Faction faction)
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

        internal static string SultanCult(string raw, HistoryKit.HistoricEntitySnapshot sultan)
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
