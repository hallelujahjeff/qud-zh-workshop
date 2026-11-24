namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using Qud.API;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Text;

    [HarmonyPatch(typeof(AbsorbablePsyche), nameof(AbsorbablePsyche.HandleEvent), new[] { typeof(BeforeDeathRemovalEvent) })]
    internal static class PsycheRewardPatch
    {
        private const string Scope = "QudL10n.PsycheReward";
        private const string Pretender = "<spice.nativeTemplateReview.commonPhrases.pretender.!random>";
        // The stock legacy setter adds the scope separator when it converts this to =spice.set:...=.
        private const string PossessiveDraw = "<$rightPanelPsycheDraw=spicepronouns.possessive.!random>";
        private static readonly string[] Branches = { "Encoded", "Vanished", "Ordinary" };
        private static readonly string[] Popups = { "Offer", "Encoded", "Vanished" };

        private static string Display(string prefix, string target, string suffix, int ego, int popup)
            => QuestText.IsChinese && Read(Popups[popup], out string frame)
                ? frame.StartReplace().SetArgument("target", Reference(target), Silent: true)
                    .SetArgument("ego", ego, Silent: true).ToString()
                : string.Concat(prefix, target, suffix);

        private static bool Read(string key, out string frame)
            => Strings.TryGetString(Scope, key, out frame) && !string.IsNullOrEmpty(frame);

        private static string Reference(string name)
        {
            string text = NativeParameterReplacers.StripRoundMarks(name);
            return "=target|reviewZhReference=".StartReplace().SetArgument("target", text).ToString();
        }

        private static void Record(string text, string muralText, string gospelText, string aggregateWith,
            string category, MuralCategory muralCategory, MuralWeight muralWeight, string secretId, long time, bool revealed,
            int branch, string name, string muralName, string month, int year, string faction)
        {
            string key = Branches[branch];
            if (QuestText.IsChinese && Read(key + ".Text", out string textFrame)
                && Read(key + ".Mural", out string muralFrame) && Read(key + ".Gospel", out string gospelFrame))
            {
                text = textFrame.StartReplace().SetArgument("target", Reference(name)).ToString();
                // Leave the stock player name and history draws for the original journal expansion.
                muralText = muralFrame.StartReplace().Explicit().Cull(false).SetArgument("target", Reference(muralName)).ToString();
                gospelText = gospelFrame.StartReplace().Explicit().Cull(false).SetArgument("year", year).SetArgument("month", month)
                    .SetArgument("pretender", Pretender)
                    .SetArgument("factionName", NarrativeDisplayPatch.Reference(NativeParameterReplacers.StripRoundMarks(faction)))
                    .SetArgument("deferredDraw", branch == 2 ? PossessiveDraw : "", Silent: true).ToString();
            }
            JournalAPI.AddAccomplishment(text, muralText, gospelText, aggregateWith, category, muralCategory,
                muralWeight, secretId, time, revealed);
        }

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            MethodInfo concat = AccessTools.Method(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string) });
            MethodInfo yesNo = AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo),
                new[] { typeof(string), typeof(string), typeof(bool), typeof(DialogResult), typeof(Action<DialogResult>) });
            MethodInfo popup = AccessTools.Method(typeof(Popup), nameof(Popup.Show));
            MethodInfo reference = AccessTools.Method(typeof(GameObject), nameof(GameObject.GetReferenceDisplayName));
            MethodInfo baseName = AccessTools.PropertyGetter(typeof(GameObject), nameof(GameObject.BaseDisplayName));
            MethodInfo month = AccessTools.Method(typeof(Calendar), nameof(Calendar.GetMonth), Type.EmptyTypes);
            MethodInfo year = AccessTools.Method(typeof(Calendar), nameof(Calendar.GetYear), Type.EmptyTypes);
            MethodInfo faction = AccessTools.Method(typeof(Factions), nameof(Factions.GetMostLikedFormattedName), new[] { typeof(bool) });
            MethodInfo journal = AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment));
            if (new[] { concat, yesNo, popup, reference, baseName, month, year, faction, journal }.Any(method => method == null))
                return code;

            int[] Sites(MethodInfo method) => Enumerable.Range(0, code.Count).Where(i => code[i].Calls(method)).ToArray();
            var choices = Sites(yesNo);
            var messages = Sites(popup);
            var entries = Sites(journal);
            var names = Sites(reference);
            var months = Sites(month);
            var years = Sites(year);
            var factions = Sites(faction);
            if (choices.Length != 1 || messages.Length != 2 || entries.Length != 3 || names.Length != 7
                || months.Length != 3 || years.Length != 3 || factions.Length != 3
                || code.Count < 18 || !code[14].LoadsField(AccessTools.Field(typeof(AbsorbablePsyche), nameof(AbsorbablePsyche.EgoBonus)))
                || code[15].opcode != OpCodes.Stloc_0)
                return code;

            int[] displays = { choices[0] - 5, messages[0] - 8, messages[1] - 8 };
            string[] tails = { "(+1 Ego permanently)", "{{Y|Ego}}!", " radiates into nothingness." };
            for (int i = 0; i < displays.Length; i++)
            {
                int site = displays[i];
                if (site < 2 || !code[site].Calls(concat) || !PlaceNameGenerationPatch.Unlabelled(code[site])
                    || !code[site - 2].Calls(i == 0 ? reference : baseName)
                    || code[site - 1].operand is not string tail || !tail.EndsWith(tails[i], StringComparison.Ordinal))
                    return code;
            }
            for (int i = 0; i < entries.Length; i++)
            {
                int firstName = names[2 * i + 1];
                int secondName = names[2 * i + 2];
                int start = i < messages.Length ? messages[i] : entries[i - 1];
                if (!(start < firstName && firstName < secondName && secondName < months[i]
                    && months[i] < years[i] && years[i] < factions[i] && factions[i] < entries[i])
                    || !new[] { firstName + 1, secondName + 1, months[i] + 1, years[i] + 1, factions[i] + 1, entries[i] }
                        .All(site => PlaceNameGenerationPatch.Unlabelled(code[site])))
                    return code;
            }

            var nameLoc = generator.DeclareLocal(typeof(string));
            var muralLoc = generator.DeclareLocal(typeof(string));
            var monthLoc = generator.DeclareLocal(typeof(string));
            var yearLoc = generator.DeclareLocal(typeof(int));
            var factionLoc = generator.DeclareLocal(typeof(string));
            var inserts = new Dictionary<int, CodeInstruction[]>();
            void Save(int site, LocalBuilder local) => inserts.Add(site + 1,
                new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc, local) });
            for (int i = 0; i < entries.Length; i++)
            {
                Save(names[2 * i + 1], nameLoc);
                Save(names[2 * i + 2], muralLoc);
                Save(months[i], monthLoc);
                Save(years[i], yearLoc);
                Save(factions[i], factionLoc);
                inserts.Add(entries[i], new[] {
                    new CodeInstruction(OpCodes.Ldc_I4, i), new CodeInstruction(OpCodes.Ldloc, nameLoc),
                    new CodeInstruction(OpCodes.Ldloc, muralLoc), new CodeInstruction(OpCodes.Ldloc, monthLoc),
                    new CodeInstruction(OpCodes.Ldloc, yearLoc), new CodeInstruction(OpCodes.Ldloc, factionLoc),
                });
                code[entries[i]].operand = AccessTools.Method(typeof(PsycheRewardPatch), nameof(Record));
            }
            for (int i = 0; i < displays.Length; i++)
            {
                inserts.Add(displays[i], new[] { new CodeInstruction(OpCodes.Ldloc_0), new CodeInstruction(OpCodes.Ldc_I4, i) });
                code[displays[i]].operand = AccessTools.Method(typeof(PsycheRewardPatch), nameof(Display));
            }
            foreach (var insert in inserts.OrderByDescending(item => item.Key))
                code.InsertRange(insert.Key, insert.Value);
            return code;
        }
    }
}
