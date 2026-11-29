namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using ConsoleLib.Console;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Effects;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;

    [HarmonyPatch(typeof(RefreshAllCooldownsOnEat), nameof(RefreshAllCooldownsOnEat.HandleEvent), typeof(GetShortDescriptionEvent))]
    internal static class CooldownFoodDescriptionPatch
    {
        private const string Guaranteed = "When eaten, each activated ability's cooldown is refreshed.";
        private const string ChanceTail = "% chance that each activated ability's cooldown is refreshed.";

        private static string Rule(string original, int chance)
        {
            if (!QuestText.IsChinese)
                return original;
            if (chance >= 100)
                return ClassicInterfaceText.Find("QudL10n.LOC-007803", Guaranteed) ?? original;
            string key = "When eaten, there's " + (Grammar.IndefiniteArticleShouldBeAn(chance) ? "an" : "a")
                + " =chance=" + ChanceTail;
            return ClassicInterfaceText.Find("QudL10n.LOC-007803", key) is string template
                ? template.StartReplace().SetArgument("chance", chance).ToString() : original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.DeclaredMethod(typeof(XRL.Extensions), nameof(XRL.Extensions.AppendRules), new[] { typeof(TextBuilder), typeof(string) });
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            int full = code.FindIndex(op => op.LoadsConstant(Guaranteed));
            int random = code.FindIndex(op => op.LoadsConstant(ChanceTail));
            if (full < 0 || random < full || random + 2 >= code.Count || !code[full + 1].Calls(append)
                || !code[random + 1].Calls(concat) || !code[random + 2].Calls(append))
                return code;
            var chance = AccessTools.DeclaredField(typeof(RefreshAllCooldownsOnEat), nameof(RefreshAllCooldownsOnEat.ChancePerAbility));
            foreach (int site in new[] { random + 2, full + 1 })
                code.InsertRange(site, new[] { new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, chance),
                    CodeInstruction.Call(typeof(CooldownFoodDescriptionPatch), nameof(Rule)) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class SleepInteractionDisplayPatch
    {
        internal const string Scope = "QudL10n.ItemEquipment.Sleep";
        internal const string Heading = "How long would you like to sleep?";
        private const string HeadingScope = "QudL10n.TMP-G300-001-BED-TITLE";
        private const string TimeScope = "QudL10n.TMP-G300-001-BED-TIME";
        private const string TimeFrame = "Until =time=";
        private static readonly Dictionary<string, string> Failures = new()
        {
            ["You cannot sleep on "] = "SelfBed",
            [" must be laid out before you can do that."] = "LayOut",
            [" broken."] = "BrokenBed",
            [" seem to be working."] = "InactiveBed",
            [" must be hung up before you can do that."] = "Hang",
            ["You cannot do that while sitting."] = "You cannot do that while sitting.",
            ["You cannot do that while flying."] = "You cannot do that while flying.",
            ["You cannot reach "] = "OutOfReachBed",
            ["You are out of phase with "] = "OutOfPhaseBed",
            ["You can't go to sleep right now."] = "You can't go to sleep right now.",
            ["You think you broke "] = "BrokeBed",
        };

        private static MethodBase TargetMethod() => FixedNoticePatch.FindCaller(0x0600A21C, "XRL.World.Parts.Bed::AttemptSleep");

        internal static string Failure(string raw, Bed bed, string key)
        {
            string template = ClassicInterfaceText.Find(Scope, key);
            if (template == null)
                return raw;
            return template.Contains("=bed=")
                ? template.StartReplace().SetArgument("bed",
                    CreatureNoticeText.VisibleName(bed.ParentObject, shortName: true), Silent: true).ToString()
                : template;
        }

        internal static string Title(string raw) => ClassicInterfaceText.Find(HeadingScope, raw) ?? raw;

        internal static string WakeTime(string prefix, string time)
            => ClassicInterfaceText.Find(TimeScope, TimeFrame) is string frame
                ? frame.StartReplace().SetArgument("time", NativeParameterReplacers.StripRoundMarks(time), Silent: true).ToString()
                : string.Concat(prefix, time);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var failure = AccessTools.Method(typeof(global::Extensions), "ShowFailure");
            var clock = AccessTools.Method(typeof(Calendar), nameof(Calendar.GetTime), new[] { typeof(int) });
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var code = instructions.ToList();
            string key = null;
            for (int index = 0; index < code.Count; index++)
            {
                var op = code[index];
                if (op.opcode == OpCodes.Ldstr && op.operand is string raw && Failures.TryGetValue(raw, out string match))
                    key = match;
                if (key != null && op.Calls(failure) && PlaceNameGenerationPatch.Unlabelled(op))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Ldstr, key);
                    yield return CodeInstruction.Call(typeof(SleepInteractionDisplayPatch), nameof(Failure));
                    key = null;
                }
                if (op.Calls(concat) && index > 0 && code[index - 1].Calls(clock))
                    op.operand = AccessTools.Method(typeof(SleepInteractionDisplayPatch), nameof(WakeTime));
                yield return op;
                if (op.LoadsConstant(Heading))
                    yield return CodeInstruction.Call(typeof(SleepInteractionDisplayPatch), nameof(Title));
            }
        }
    }

    [HarmonyPatch]
    internal static class ChairInteractionDisplayPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.Interaction.Chair";
        private static readonly (int Offset, string Key)[] Sit = {
            (0x1F, "Self"), (0x69, "Broken"), (0xAB, "Inoperable"),
            (0xBF, "You are already sitting down."), (0xD3, "You cannot do that while enclosed."),
            (0x13E, "OutOfReach"), (0x18C, "OutOfPhase"), (0x232, "CannotUnequip"),
            (0x2AD, "CannotPlace"), (0x381, "BrokeSeat"),
        };
        private static readonly (int Offset, string Key)[] Stand = {
            (0x14, "You are not sitting down."), (0x62, "OtherSeat"),
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(Chair), nameof(Chair.SitDown));
            yield return AccessTools.DeclaredMethod(typeof(Chair), nameof(Chair.StandUp));
        }

        private static string Failure(string raw, Chair chair, string key)
        {
            if (ClassicInterfaceText.Find(Scope, key) is not string template)
                return raw;
            if (!template.Contains("=seat=", StringComparison.Ordinal))
                return template;
            string seat = key == "OtherSeat" ? CombatNoticeText.Reference(CombatNoticeText.Name(chair.ParentObject))
                : CreatureNoticeText.VisibleName(chair.ParentObject, shortName: true);
            return template.StartReplace().SetArgument("seat", seat, Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var stock = PatchProcessor.GetOriginalInstructions(original);
            var offsets = FixedNoticePatch.StockOffsets(stock);
            var fail = AccessTools.Method(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) });
            int[] sites = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(fail)).ToArray();
            var expected = original.Name == nameof(Chair.SitDown) ? Sit : Stand;
            if (sites.Length != expected.Length || !stock.Select((op, i) => (op, i)).Where(row => row.op.Calls(fail))
                .Select(row => offsets[row.i]).SequenceEqual(expected.Select(row => row.Offset))
                || sites.Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i])))
                return code;
            for (int index = sites.Length - 1; index >= 0; index--)
                code.InsertRange(sites[index], new[] { new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldstr, expected[index].Key),
                    CodeInstruction.Call(typeof(ChairInteractionDisplayPatch), nameof(Failure)) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ClonelingInteractionPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.Interaction.Clone";
        private const string NoFuelPrefix = "Your onboard systems are out of ";
        private const string ResupplyPrefix = "You do not have 1 dram of ";
        private const string Offline = "Your onboard cloning systems are offline.";
        private const string Empty = "There is nothing there for you to clone.";
        private static readonly (string Key, string Prefix, string Suffix, string Parameter)[] Failures = {
            ("NoFuel", NoFuelPrefix, ".", "liquid"),
            (Offline, null, null, null), (Empty, null, null, null),
            ("OutOfReach", "You cannot reach ", ".", "target"),
            ("CannotTouch", "You cannot make contact with ", ".", "target"),
            ("CannotClone", "You cannot clone ", ".", "target"),
            ("Unclonable", "", " cannot be cloned.", "target"),
            ("CloneFailed", "You fail to clone ", ".", "target"),
        };

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(Cloneling), nameof(Cloneling.AttemptCloning)),
            AccessTools.DeclaredMethod(typeof(Cloneling), nameof(Cloneling.HandleEvent), new[] { typeof(InventoryActionEvent) }),
        };

        private static string Title() => ClassicInterfaceText.Find(Scope, "CloneDirection") ?? "Clone";

        private static string Failure(string raw, int route, GameObject target)
        {
            var (key, prefix, suffix, parameter) = Failures[route];
            if (ClassicInterfaceText.Find(Scope, key) is not string template)
                return raw;
            if (parameter == null)
                return template;
            if (target != null)
                return template.StartReplace().SetArgument("target", CreatureNoticeText.VisibleName(target, shortName: true), Silent: true).ToString();
            if (!raw.StartsWith(prefix, StringComparison.Ordinal) || !raw.EndsWith(suffix, StringComparison.Ordinal)
                || raw.Length <= prefix.Length + suffix.Length)
                return raw;
            string argument = raw[prefix.Length..^suffix.Length];
            argument = parameter == "target" ? CombatNoticeText.Reference(argument)
                : NativeParameterReplacers.StripRoundMarks(argument);
            return template.StartReplace().SetArgument(parameter, argument, Silent: true).ToString();
        }

        private static string Resupply(string prefix, string liquid, string suffix)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Scope, "NoResupplyLiquid", ("liquid", liquid)) : null)
                ?? string.Concat(prefix, liquid, suffix);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original.Name == nameof(Cloneling.HandleEvent))
            {
                int start = code.FindIndex(op => op.LoadsConstant(ResupplyPrefix));
                var concat = AccessTools.Method(typeof(string), nameof(string.Concat),
                    new[] { typeof(string), typeof(string), typeof(string) });
                if (start >= 0)
                {
                    int result = code.FindIndex(start + 1, op => op.Calls(concat));
                    if (result > start && code[result - 1].LoadsConstant("."))
                        code[result].operand = AccessTools.Method(typeof(ClonelingInteractionPatch), nameof(Resupply));
                }
                return code;
            }

            var fail = AccessTools.Method(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) });
            var sites = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(fail)).ToArray();
            int title = code.FindIndex(op => op.LoadsConstant("Clone"));
            int target = code.FindIndex(op => op.operand is MethodInfo method && method.DeclaringType == typeof(Cell)
                && method.Name == nameof(Cell.GetCombatTarget));
            if (sites.Length != Failures.Length || title < 0
                || target < 0 || target + 1 >= sites[2] || !code[target + 1].IsStloc()
                || !code[sites[1] - 1].LoadsConstant(Offline) || !code[sites[2] - 1].LoadsConstant(Empty))
                return code;
            int targetLocal = code[target + 1].LocalIndex();
            if (original.GetMethodBody().LocalVariables[targetLocal].LocalType != typeof(GameObject))
                return code;
            code[title].opcode = OpCodes.Call;
            code[title].operand = AccessTools.Method(typeof(ClonelingInteractionPatch), nameof(Title));
            for (int i = sites.Length - 1; i >= 0; i--)
                code.InsertRange(sites[i], new[] {
                    new CodeInstruction(OpCodes.Ldc_I4, i).MoveLabelsFrom(code[sites[i]]),
                    i >= 4 ? CodeInstruction.LoadLocal(targetLocal) : new CodeInstruction(OpCodes.Ldnull),
                    CodeInstruction.Call(typeof(ClonelingInteractionPatch), nameof(Failure)),
                });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class RestingTagDisplayPatch
    {
        private const string Chair = "QudL10n.ItemEquipment.Interaction.Chair";
        private const string Prone = "QudL10n.Character.StatusFeedback";
        private const string ProneTag = "[{{B|prone}}]";
        private const string SittingOn = "[{{B|sitting on ";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(Sitting), nameof(Sitting.HandleEvent), new[] { typeof(GetDisplayNameEvent) }),
            AccessTools.DeclaredMethod(typeof(XRL.World.Effects.Prone), nameof(XRL.World.Effects.Prone.HandleEvent),
                new[] { typeof(GetDisplayNameEvent) }),
        };

        private static string Plain(string raw) => ClassicInterfaceText.Find(raw == ProneTag ? Prone : Chair, raw) ?? raw;

        private static string SupportedProne(string prefix, string support, string suffix)
            => CharacterSheetText.Frame(Prone, "TagProne", ("object", CombatNoticeText.Reference(support)))
                ?? string.Concat(prefix, support, suffix);

        private static string SupportedSitting(GameObject support)
        {
            string frame = ClassicInterfaceText.Find(Chair, "TagSitting");
            if (frame == null)
                return SittingOn + support.an(Single: true, Stripped: true, Short: true, SecondPerson: true) + "}}]";
            string name = support.GetDisplayName(Single: true, Stripped: true, Short: true, SecondPerson: true);
            return frame.StartReplace().SetArgument("object", NativeParameterReplacers.StripRoundMarks(name), Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var tags = AccessTools.Method(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.AddTag));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            int[] sinks = Enumerable.Range(2, code.Count - 2).Where(i => code[i].Calls(tags)).ToArray();
            bool lying = original.DeclaringType == typeof(XRL.World.Effects.Prone);
            if (sinks.Length != 2 || !code[sinks[0] - 2].Calls(concat)
                || !code[sinks[1] - 2].LoadsConstant(lying ? ProneTag : "[{{B|sitting}}]")
                || !PlaceNameGenerationPatch.Unlabelled(code[sinks[1] - 1]))
                return code;
            int join = sinks[0] - 2;
            if (lying)
                code[join].operand = AccessTools.Method(typeof(RestingTagDisplayPatch), nameof(SupportedProne));
            else
            {
                int[] offsets = FixedNoticePatch.StockOffsets(code);
                int start = Array.IndexOf(offsets, 0x0018);
                var support = AccessTools.DeclaredField(typeof(Sitting), nameof(Sitting.SittingOn));
                if (start <= 0 || join <= start + 2 || !code[start].LoadsConstant(SittingOn)
                    || !code[start - 1].IsLdarg(1) || !code[start + 2].LoadsField(support) || !code[join - 1].LoadsConstant("}}]")
                    || !(code[join - 2].operand is MethodInfo name && name.DeclaringType == typeof(GameObject) && name.Name == nameof(GameObject.an))
                    || !code.Skip(start).Take(join - start + 1).All(PlaceNameGenerationPatch.Unlabelled))
                    return code;
                code.Insert(sinks[1] - 1, CodeInstruction.Call(typeof(RestingTagDisplayPatch), nameof(Plain)));
                code.RemoveRange(start, join - start + 1);
                code.InsertRange(start, new[] { CodeInstruction.LoadArgument(0),
                    new CodeInstruction(OpCodes.Ldfld, support), CodeInstruction.Call(typeof(RestingTagDisplayPatch), nameof(SupportedSitting)) });
                return code;
            }
            code.Insert(sinks[1] - 1, CodeInstruction.Call(typeof(RestingTagDisplayPatch), nameof(Plain)));
            return code;
        }
    }

    [HasVariableReplacer(Lang = "zh")]
    public static class FoodDisplayReplacers
    {
        [VariableReplacer(new[] { "foodStatus" })]
        public static string FoodStatus(VariableContext context, Stomach stomach) => stomach.FoodStatus();

        [VariableReplacer(new[] { "waterStatus" })]
        public static string WaterStatus(VariableContext context, Stomach stomach) => stomach.WaterStatus();

        [VariablePostProcessor(new[] { "reviewZhFoodMessage" })]
        public static string FoodMessage(VariableContext context) => FlavorLine(context.Value.ToString());

        [VariablePostProcessor(new[] { "reviewZhStatusClause" })]
        public static string StatusClause(VariableContext context) => Status(context.Value.ToString());

        private static bool Punctuation(char value) => value is '!' or '?' or '.' or '！' or '？' or '。';

        private static int ContentEnd(string text)
        {
            int end = text.Length;
            while (end >= 2 && text[end - 2] == '}' && text[end - 1] == '}')
                end -= 2;
            return end;
        }

        internal static string Status(string source)
        {
            string text = NativeParameterReplacers.StripRoundMarks(source).TrimEnd();
            int end = ContentEnd(text);
            return end > 0 && Punctuation(text[end - 1]) ? text.Remove(end - 1, 1) : text;
        }

        internal static string FlavorLine(string source)
        {
            string text = NativeParameterReplacers.StripRoundMarks(source).TrimEnd();
            if (text.EndsWith(".", StringComparison.Ordinal))
            {
                int end = ContentEnd(text[..^1]);
                if (end > 0 && Punctuation(text[end - 1]))
                    text = text[..^1];
            }
            return text.Length == 0 ? "" : text + "\n";
        }
    }

    [HarmonyPatch]
    internal static class FoodAndMenuDisplayPatch
    {
        private const string Flavor = "QudL10n.RightPanelLog.FoodFlavor";
        private const string BlueprintFlavor = "HallelujahJeff.QudZh.FoodFlavor.";
        private const string DefaultFlavor = "That hits the spot!";
        private const string Unable = "You are unable to consume food.";
        private const string Reluctant = "You're not hungry enough to bring ";
        private const string ReluctantKey = "You're not hungry enough to bring =actor.itself= to eat that.";
        private const string VersionScope = "MainMenu Version Label";
        private const string VersionKey = "=marketing==postfix=\n{{K|build =core=}}";
        private const string BuildPrefix = "\n{{K|build ";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(Food), nameof(Food.HandleEvent), new[] { typeof(InventoryActionEvent) }),
            AccessTools.DeclaredMethod(typeof(Qud.UI.MainMenu), nameof(Qud.UI.MainMenu.Show)),
        };

        private static string Translate(string scope, string key, string original)
            => QuestText.IsChinese && Strings.TryGetString(scope, key, out string display) ? display : original;

        private static string RawFlavor(string source, Food food)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(source))
                return source;
            int split = source.IndexOf('~');
            string first = split < 0 ? source : source[..split];
            string blueprint = food.ParentObject.Blueprint;
            string scope = first == DefaultFlavor ? "QudL10n Food Default Message"
                : blueprint == "Enigma Snail Corpse" ? Flavor : BlueprintFlavor + blueprint;
            if (!Strings.TryGetString(scope, first, out string text))
                return source;
            return split < 0 ? text : text + source[split..];
        }

        private static string Meal(string[] parts)
        {
            if (!QuestText.IsChinese || parts.Length != 9 || parts[0] != "You eat " || parts[2] != ".\n"
                || parts[4] != "You are now {{|" || parts[6] != "}} and {{|" || parts[8] != "}}."
                || !Strings.TryGetString("QudL10n.RightPanelLog.FoodResult", "Body", out string frame))
                return string.Concat(parts);
            return frame.StartReplace().SetArgument("foodName", parts[1], Silent: true)
                .SetArgument("flavor", FoodDisplayReplacers.FlavorLine(parts[3]), Silent: true)
                .SetArgument("hunger", FoodDisplayReplacers.Status(parts[5]), Silent: true)
                .SetArgument("hydration", FoodDisplayReplacers.Status(parts[7]), Silent: true).ToString();
        }

        private static string NoStomach(string original) => Translate("QudL10n.ItemEquipment.Interaction.Food", Unable, original);
        private static string NotHungry(string original) => Translate("QudL10n.LOC-014689", ReluctantKey, original);

        private static string VersionLabel(string original)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(VersionScope, VersionKey, out string template))
                return original;
            string marketing = XRLGame.MarketingVersion.ToString();
            int build = original.IndexOf(BuildPrefix, StringComparison.Ordinal);
            if (build < marketing.Length || !original.StartsWith(marketing, StringComparison.Ordinal)
                || !original.EndsWith("}}", StringComparison.Ordinal))
                return original;
            return template.StartReplace().SetArgument("marketing", marketing, Silent: true)
                .SetArgument("postfix", original[marketing.Length..build], Silent: true)
                .SetArgument("core", original[(build + BuildPrefix.Length)..^2], Silent: true).ToString();
        }

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var host = typeof(FoodAndMenuDisplayPatch);
            if (original.DeclaringType == typeof(Qud.UI.MainMenu))
            {
                var version = AccessTools.Field(typeof(Qud.UI.MainMenu), "versionText");
                int text = code.FindIndex(op => op.LoadsField(version));
                int set = text < 0 ? -1 : code.FindIndex(text + 1, op => op.operand is MethodInfo method && method.Name == "SetText"
                    && method.GetParameters().LastOrDefault()?.ParameterType == typeof(string));
                if (set > text && PlaceNameGenerationPatch.Unlabelled(code[set]))
                    code.Insert(set, CodeInstruction.Call(host, nameof(VersionLabel)));
                return code;
            }

            int meal = code.FindIndex(op => op.LoadsConstant("You eat "));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            int join = meal < 0 ? -1 : code.FindIndex(meal + 1, op => op.Calls(concat));
            int flavor = code.FindIndex(op => op.LoadsField(AccessTools.Field(typeof(Food), nameof(Food.Message)))) + 1;
            int unable = code.FindIndex(op => op.LoadsConstant(Unable)) + 1;
            int reluctance = code.FindIndex(op => op.LoadsConstant(Reluctant));
            var concat3 = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            int refusal = reluctance < 0 ? -1 : code.FindIndex(reluctance + 1, op => op.Calls(concat3)) + 1;
            if (join < 0 || new[] { join, flavor, unable, refusal }.Any(i => i <= 0 || !PlaceNameGenerationPatch.Unlabelled(code[i])))
                return code;
            code[join] = CodeInstruction.Call(host, nameof(Meal));
            var edits = new[] {
                (flavor, new[] { new CodeInstruction(OpCodes.Ldarg_0), CodeInstruction.Call(host, nameof(RawFlavor)) }),
                (unable, new[] { CodeInstruction.Call(host, nameof(NoStomach)) }),
                (refusal, new[] { CodeInstruction.Call(host, nameof(NotHungry)) }),
            };
            foreach (var (index, codeToInsert) in edits.OrderByDescending(edit => edit.Item1))
                code.InsertRange(index, codeToInsert);
            return code;
        }
    }

    [HarmonyPatch(typeof(GameObject), "HandleRename")]
    internal static class RenameDisplayPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.Rename";
        private const string TitleScope = "GameObject Rename Prompt";
        private const string AchievementScope = "QudL10n.LOC-000894";
        private const string Achievement = "You started calling =targetName= by the name '=newName='.";
        private const string Mural = "=justice=! =historyName= brought enlightenment to a simple =targetName= and bestowed onto =targetPronoun= the name =newName=.";
        private const string Gospel = "=weddingCondition=, =historyName= cemented =playerPossessive= friendship with =factionName= by marrying =oldName=, who took the name =newName=.";

        private static string Title(string original) => ClassicInterfaceText.Find(TitleScope, original) ?? original;
        private static string OwnCulture(string original) => ClassicInterfaceText.Find(Scope, original) ?? original;

        private static string Name(GameObject target)
            => CombatNoticeText.Reference(CombatNoticeText.Name(target));

        private static string Prompt(string original, GameObject target, string key)
        {
            if (!QuestText.IsChinese)
                return original;
            string display = !target.IsPlayer() ? Name(target) : key switch
            {
                "RefuseRename" => "你",
                "RandomOwnCulture" => "你自己",
                _ => "自己",
            };
            return CharacterSheetText.Frame(Scope, key, ("target", display)) ?? original;
        }

        private static string Result(string[] parts, InventoryActionEvent action)
        {
            string key = action.Item.IsPlayer() ? "Self" : "Companion";
            string template = ClassicInterfaceText.Find("QudL10n.RightPanelLog.LOC-000892", key);
            return template == null ? string.Concat(parts) : template.StartReplace()
                .SetArgument("oldName", Name(action.Item), Silent: true).SetArgument("newName", parts[3], Silent: true).ToString();
        }

        private static string JournalEntry(string[] parts, InventoryActionEvent action)
            => ClassicInterfaceText.Find(AchievementScope, Achievement)?.StartReplace()
                .SetArgument("targetName", Name(action.Item), Silent: true).SetArgument("newName", parts[3], Silent: true).ToString()
                ?? string.Concat(parts);

        private static string JournalMural(string[] parts)
            => ClassicInterfaceText.Find(AchievementScope, Mural)?.StartReplace()
                .SetArgument("justice", "<spice.instancesOf.justice.!random.capitalize>", Silent: true)
                .SetArgument("historyName", "=name=", Silent: true).SetArgument("targetName", parts[1], Silent: true)
                .SetArgument("newName", parts[5], Silent: true).ToString() ?? string.Concat(parts);

        private static string JournalGospel(string[] parts)
            => ClassicInterfaceText.Find(AchievementScope, string.IsNullOrEmpty(parts[5]) ? "GospelWithoutFaction" : Gospel)?.StartReplace()
                .SetArgument("weddingCondition", parts[0] + parts[1] + ".weddingConditions.!random.capitalize>", Silent: true)
                .SetArgument("historyName", "=name=", Silent: true).SetArgument("factionName", parts[5] ?? "", Silent: true)
                .SetArgument("oldName", parts[7], Silent: true).SetArgument("newName", parts[9], Silent: true).ToString()
                ?? string.Concat(parts);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var host = typeof(RenameDisplayPatch);
            var item = AccessTools.Field(typeof(IActOnItemEvent), nameof(IActOnItemEvent.Item));
            var offsets = FixedNoticePatch.StockOffsets(code);
            var edits = new List<(int Index, CodeInstruction[] Ops)>();
            var str = typeof(string);
            void Fixed(int offset, string source, string adapter)
            {
                int index = Array.IndexOf(offsets, offset);
                if (index >= 0 && code[index].LoadsConstant(source))
                    edits.Add((index + 1, new[] { CodeInstruction.Call(host, adapter) }));
            }
            bool Concat(int index, params Type[] parameters)
                => index >= 0 && code[index].Calls(AccessTools.Method(str, nameof(string.Concat), parameters));

            Fixed(0x242, "Rename your companion", nameof(Title));
            Fixed(0x249, "Rename yourself", nameof(Title));
            Fixed(0x22e, "Choose a random name from your own culture.", nameof(OwnCulture));
            foreach (var (offset, key) in new[] {
                (0x6c, "RefuseRename"), (0xcf, "ManualRenameOption"), (0x11b, "RandomOwnCulture"),
                (0x1f0, "RandomOtherCulture"), (0x2bf, "EnterNewName"),
            })
            {
                int index = Array.IndexOf(offsets, offset);
                if (!(offset == 0x6c ? Concat(index, str, str) : Concat(index, str, str, str)))
                    continue;
                var args = offset == 0x1f0 ? new List<CodeInstruction> { CodeInstruction.LoadLocal(10) }
                    : new List<CodeInstruction> { CodeInstruction.LoadArgument(1), new CodeInstruction(OpCodes.Ldfld, item) };
                args.Add(new CodeInstruction(OpCodes.Ldstr, key));
                args.Add(CodeInstruction.Call(host, nameof(Prompt)));
                edits.Add((index + 1, args.ToArray()));
            }
            foreach (var (offset, adapter) in new[] { (0x354, nameof(Result)), (0x3cf, nameof(JournalEntry)) })
            {
                int index = Array.IndexOf(offsets, offset);
                if (Concat(index, typeof(string[])) && PlaceNameGenerationPatch.Unlabelled(code[index]))
                {
                    code[index] = CodeInstruction.Call(host, adapter);
                    edits.Add((index, new[] { CodeInstruction.LoadArgument(1) }));
                }
            }
            foreach (var (offset, adapter) in new[] { (0x43e, nameof(JournalMural)), (0x4de, nameof(JournalGospel)) })
            {
                int index = Array.IndexOf(offsets, offset);
                if (Concat(index, typeof(string[])))
                    code[index].operand = AccessTools.Method(host, adapter);
            }
            foreach (var (index, ops) in edits.OrderByDescending(edit => edit.Index))
                code.InsertRange(index, ops);
            return code;
        }
    }

    internal static class HeroTitleText
    {
        internal const string Saved = "QudL10n.DialogueFaction.SavedHeroTitle";
        private const string Recorded = "QudL10n.DialogueFaction.GeneratedTitle.";

        internal static bool IsGodhed(string style) => style is "Godhed Hero Title" or "Godhed Hero Epithet" or "Godhed Hero Honorific";

        internal static string Find(string raw)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(raw))
                return null;
            var state = XRL.The.Game?.StringGameState;
            return state != null && state.TryGetValue(Recorded + raw, out var shown)
                ? shown : ClassicInterfaceText.Find(Saved, raw);
        }

        internal static void Record(XRL.Names.NameStyle style, string original, string template,
            Dictionary<string, string> arguments, Dictionary<string, string> words)
        {
            if (string.IsNullOrEmpty(original) || template == null || arguments == null || words.Count == 0
                || ClassicInterfaceText.Find("QudNativeReview Name Style " + style.Name, "Template " + template) is not string frame)
                return;
            var builder = frame.StartReplace();
            foreach (var (key, raw) in arguments)
            {
                if (!frame.Contains("=" + key + "=", StringComparison.Ordinal))
                    continue;
                if (raw == null || !words.TryGetValue(raw, out string shown))
                    return;
                builder.SetArgument(key, NativeParameterReplacers.StripRoundMarks(shown), Silent: true);
            }
            string rendered = style.ApplyFormats(builder.ToString()).Trim();
            if (!string.IsNullOrEmpty(rendered) && !rendered.Contains('='))
                XRL.The.Game?.StringGameState?.TryAdd(Recorded + original, rendered);
        }
    }

    [HarmonyPatch]
    internal static class HeroTraitComparisonPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(XRL.World.ObjectBuilders.BaboonHero1), "Apply"),
            AccessTools.DeclaredMethod(typeof(XRL.World.ObjectBuilders.EyelessKingCrabHero1), "Apply"),
            AccessTools.DeclaredMethod(typeof(XRL.World.ObjectBuilders.GoatfolkHero1), "Apply"),
            AccessTools.DeclaredMethod(typeof(XRL.World.ObjectBuilders.TrollHero1), "Apply"),
            AccessTools.DeclaredMethod(typeof(XRL.World.ObjectBuilders.SnapjawHero), "ApplySnapjawTraits"),
        };

        private static string Trait(string context, string raw) => QuestText.IsChinese && context is
            "Baboon Hero Naming.xml Context" or "Eyeless King Crab Naming.xml Context" or "Goatfolk Hero Naming.xml Context"
            or "Troll Hero Naming.xml Context" or "Snapjaw Hero Naming.xml Context" ? raw : Strings._S(context, raw);

        private static ReplaceBuilder Rings(string context, string raw) => QuestText.IsChinese && context == "Baboon Hero Naming.xml Context"
            && raw == "=rings.toString=-ringed" ? raw.StartReplace() : Strings._T(context, raw);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var types = new[] { typeof(string), typeof(string) };
            return instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._S), types),
                AccessTools.DeclaredMethod(typeof(HeroTraitComparisonPatch), nameof(Trait)))
                .MethodReplacer(AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._T), types),
                    AccessTools.DeclaredMethod(typeof(HeroTraitComparisonPatch), nameof(Rings)));
        }
    }

    [HarmonyPatch]
    internal static class NamedTitleDisplayPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] { typeof(Titles), typeof(Epithets), typeof(Honorifics) }
            .Select(type => AccessTools.DeclaredMethod(type, nameof(Titles.HandleEvent), new[] { typeof(GetDisplayNameEvent) }));

        private static string Present(GetDisplayNameEvent display, string title)
            => display.ForSort ? title : display.Context != "LairName" && display.Object?.GetIntProperty("LairOwner") > 0
                ? SocialRoleDisplayPatch.Title(LairNameText.LegendaryTitle(title)) : SocialRoleDisplayPatch.Title(title);

        private static void AddTitle(GetDisplayNameEvent display, string title, int order)
        {
            ArchiveNameProjection.RememberTitle(display, title, Present(display, title));
            display.AddTitle(title, order);
        }

        private static void AddEpithet(GetDisplayNameEvent display, string title, int order)
            => display.AddEpithet(Present(display, title), order);

        private static void AddHonorific(GetDisplayNameEvent display, string title, int order)
            => display.AddHonorific(Present(display, title), order);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            string add = original.DeclaringType == typeof(Titles) ? nameof(AddTitle)
                : original.DeclaringType == typeof(Epithets) ? nameof(AddEpithet) : nameof(AddHonorific);
            return instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(GetDisplayNameEvent), add),
                AccessTools.DeclaredMethod(typeof(NamedTitleDisplayPatch), add));
        }
    }

    [HarmonyPatch(typeof(EquipmentLoadoutSystem), nameof(EquipmentLoadoutSystem.PickLoadout))]
    internal static class LoadoutDisplayPatch
    {
        private static string StoredName(EquipmentLoadoutSystem.LoadoutPart part)
        {
            string source = part.EquipDisplayName;
            string translated = ClassicInterfaceText.Find("QudL10n.ItemEquipment.LoadoutName." + part.EquipBlueprint, source);
            return translated == null ? source : ColorUtility.StripFormatting(NativeParameterReplacers.StripRoundMarks(translated));
        }

        private static string Join(string separator, IEnumerable<string> list)
            => QuestText.IsChinese ? string.Join("、", list.Select(NativeParameterReplacers.StripRoundMarks))
                : string.Join(separator, list);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var cachedName = AccessTools.Field(typeof(EquipmentLoadoutSystem.LoadoutPart), nameof(EquipmentLoadoutSystem.LoadoutPart.EquipDisplayName));
            var names = code.Where(op => op.LoadsField(cachedName)).ToArray();
            var join = AccessTools.Method(typeof(string), nameof(string.Join), new[] { typeof(string), typeof(IEnumerable<string>) });
            var joins = code.Where(op => op.Calls(join)).ToArray();
            if (names.Length != 3 || joins.Length != 1)
                return code;
            foreach (var op in names)
            {
                op.opcode = OpCodes.Call;
                op.operand = AccessTools.Method(typeof(LoadoutDisplayPatch), nameof(StoredName));
            }
            joins[0].operand = AccessTools.Method(typeof(LoadoutDisplayPatch), nameof(Join));
            return code;
        }
    }

    [HarmonyPatch(typeof(Statistic), nameof(Statistic.AppendStatAdjustDescription),
        new[] { typeof(TextBuilder), typeof(string), typeof(int), typeof(bool), typeof(bool) })]
    internal static class EquipmentStatDescriptionPatch
    {
        private const string Scope = "Statistic - Stat Adjust Description Line";
        private const string Key = "=adjust.signed==percent.if:%= =stat.title=";

        private static bool Prefix(TextBuilder Builder, string Stat, int Adjust, bool Activated, bool Percent)
        {
            string template = Activated ? ClassicInterfaceText.Find(Scope + " - Activated", "When activated, " + Key)
                : ClassicInterfaceText.Find(Scope, Key);
            if (template == null)
                return true;
            Statistic.AppendStatAdjustDescription(Builder, Statistic.RequireBlueprint(Stat), Adjust, Activated, Percent);
            return false;
        }
    }

    [HarmonyPatch]
    internal static class ItemInteractionNoticePatch
    {
        private const string Devices = "QudL10n.ItemEquipment.DeviceFeedback";
        private const string AutoEquip = "QudL10n.ItemEquipment.AutoEquip";
        private const string Rules = "QudL10n.ItemEquipment.Interaction.CyberneticRules";
        private const string CannotEquip = "You can't auto-equip ";
        private const string ReceiverTail = " at the destination to receive you.";
        private const string Cooldown = "Compute power on the local lattice reduces this item's cooldown.";
        private const string Range = "Compute power on the local lattice increases this item's range.";
        private static readonly MethodInfo CellMenu = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.PerformReplaceCell));
        private static readonly MethodInfo Equip = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.AutoEquip));
        private static readonly MethodInfo EquipFailure = AccessTools.DeclaredMethod(typeof(GameObject), "AutoEquipFail");
        private static readonly MethodInfo Tethered = AccessTools.DeclaredMethod(typeof(TetheredOnboardRecoilerTeleporter), "ActuateTeleport");
        private static readonly MethodInfo Onboard = AccessTools.DeclaredMethod(typeof(CyberneticsOnboardRecoilerTeleporter), "ActuateTeleport");
        private static readonly MethodInfo Imprint = AccessTools.DeclaredMethod(typeof(CyberneticsOnboardRecoilerImprinting),
            nameof(CyberneticsOnboardRecoilerImprinting.HandleEvent), new[] { typeof(InventoryActionEvent) });
        private static readonly Dictionary<MethodBase, string> Descriptions = new()
        {
            [Description(typeof(CyberneticsElectromagneticSensor))] = Range,
            [Description(typeof(CyberneticsPenetratingRadar))] = Range,
            [Description(typeof(CyberneticsHighFidelityMatterRecompositer))] = Cooldown,
            [Description(typeof(CyberneticsMatterRecompositer))] = Cooldown,
            [Description(typeof(CyberneticsOnboardRecoilerTeleporter))] = Cooldown,
        };

        private static MethodInfo Description(Type type)
            => AccessTools.DeclaredMethod(type, "HandleEvent", new[] { typeof(GetShortDescriptionEvent) });

        private static IEnumerable<MethodBase> TargetMethods()
            => new MethodBase[] { CellMenu, Equip, EquipFailure, Tethered, Onboard, Imprint }.Concat(Descriptions.Keys);

        private static string Translate(string original, string scope) => ClassicInterfaceText.Find(scope, original) ?? original;

        private static string Reference(GameObject obj) => CombatNoticeText.Reference(CombatNoticeText.Name(obj));

        private static string EquipmentFailure(string previous, string prefix, string itemName, string suffix, GameObject item)
        {
            string text = QuestText.IsChinese && item != null
                ? CharacterSheetText.Frame(AutoEquip, "CannotEquip", ("item", Reference(item))) : null;
            return text != null ? previous + text : string.Concat(previous, prefix, itemName, suffix);
        }

        private static string NoReceiver(string prefix, string name, string suffix, GameObject receiver)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Devices, "MissingReceiver",
                ("receiver", CreatureNoticeText.VisibleName(receiver, shortName: true))) : null)
                ?? string.Concat(prefix, name, suffix);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList();
            var host = typeof(ItemInteractionNoticePatch);
            var edits = new List<(int Index, CodeInstruction[] Ops)>();

            void Literal(string source, string scope, int count = 1)
            {
                var hits = Enumerable.Range(0, code.Count).Where(i => code[i].LoadsConstant(source)).ToArray();
                if (hits.Length != count)
                    return;
                foreach (int index in hits)
                    edits.Add((index + 1, new[] { new CodeInstruction(OpCodes.Ldstr, scope), CodeInstruction.Call(host, nameof(Translate)) }));
            }

            void Frame(string anchor, int strings, CodeInstruction argument, string method)
            {
                int literal = code.FindIndex(op => op.LoadsConstant(anchor));
                var concat = AccessTools.Method(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), strings).ToArray());
                int join = literal < 0 ? -1 : code.FindIndex(literal + 1, op => op.Calls(concat));
                if (join < 0 || !PlaceNameGenerationPatch.Unlabelled(code[join]))
                    return;
                code[join] = CodeInstruction.Call(host, method);
                edits.Add((join, new[] { argument }));
            }

            if (__originalMethod == CellMenu)
            {
                Literal("You have no devices that use energy cells.", "QudL10n.ItemEquipment.Interaction.Cells");
                Literal("Choose an item to slot a cell into.", Devices);
            }
            else if (__originalMethod == Equip)
                Literal("You don't have a missile weapon equipped that uses that ammunition.", "QudL10n.ItemEquipment.Ammunition", count: 2);
            else if (__originalMethod == EquipFailure)
                Frame(CannotEquip, 4, CodeInstruction.LoadArgument(1), nameof(EquipmentFailure));
            else if (__originalMethod == Tethered)
            {
                Literal("You can't recoil yet.", Devices);
                Frame(ReceiverTail, 3, CodeInstruction.LoadLocal(0), nameof(NoReceiver));
            }
            else if (__originalMethod == Onboard)
                Literal("You can't recoil yet.", Devices);
            else if (__originalMethod == Imprint)
                Literal("You can't imprint yet.", Devices);
            else if (Descriptions.TryGetValue(__originalMethod, out string description))
                Literal(description, Rules);

            foreach (var (index, ops) in edits.OrderByDescending(edit => edit.Index))
                code.InsertRange(index, ops);
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ApplicatorNoticePatch
    {
        private const string Devices = "QudL10n.ItemEquipment.DeviceFeedback";
        private const string Applicator = "QudL10n.ItemEquipment.Device.Applicator";
        private const string Log = "QudL10n.RightPanelLog.LOC-";
        private const string Nozzle = "The sprayer head won't move.";
        private const int UsedItem = -1;
        private const int ApplyingPart = -2;
        private const int RenderedName = -3;

        private static readonly Dictionary<Type, (int Offset, string Scope, string Source)[]> Fixed = new()
        {
            [typeof(AnimatorSpray)] = new[] {
                (0x4f, Devices, Nozzle), (0x18b, Devices, "There's nothing viable to animate here."),
                (0x19f, Devices, "Choose a piece of furniture or other viable object to animate."),
                (0x1fa, Devices, "You can't animate an object that already has a brain."),
            },
            [typeof(FixitSpray)] = new[] { (0x48, Devices, Nozzle), (0xf2, Devices, "You can't repair that.") },
            [typeof(MagnetizedApplicator)] = new[] {
                (0x15c, Applicator, "You have no items that can be magnetized."), (0x215, Applicator, "Nothing happens."),
            },
            [typeof(Polygel)] = new[] {
                (0x48, Devices, Nozzle), (0xbd, Applicator, "A loud buzz is emitted. The unauthorized glyph flashes on the side of the applicator."),
            },
            [typeof(Spraybottle)] = new[] { (0x48, Devices, Nozzle) },
            [typeof(DesalinationPellet)] = new[] { (0x6b, Devices, "It doesn't seem to do anything.") },
        };

        private static readonly Dictionary<Type, (int Offset, int Arity, int Object, string Scope, string Key)[]> Frames = new()
        {
            [typeof(AnimatorSpray)] = new[] {
                (0xc4, 4, UsedItem, Log + "002713", "Recognized"),
                (0x265, 3, 6, Log + "002721", "You imbue =objectName1= with life."),
            },
            [typeof(FixitSpray)] = new[] {
                (0x15a, 3, 1, Log + "002731", "Some sticky goop passes through =objectName1=."),
                (0x1b8, 3, 1, Log + "002732", "Some sticky goop mixes in with =objectName1=."),
                (0x278, 2, 1, Log + "002734", "Covered"),
            },
            [typeof(MagnetizedApplicator)] = new[] {
                (0xbe, 2, ApplyingPart, Applicator, "KnownNoEffect"), (0x144, 2, ApplyingPart, Applicator, "KnownNoEffect"),
                (0x1e2, 2, 2, Log + "002736", "Magnetized"), (0x283, 2, ApplyingPart, Log + "002737", "Crumbled"),
            },
            [typeof(Polygel)] = new[] {
                (0x1d6, 4, ApplyingPart, Log + "002739", "Recognized"), (0x242, 3, RenderedName, Log + "002740", "Duplicated"),
            },
            [typeof(Spraybottle)] = new[] {
                (0xa4, 2, ApplyingPart, Applicator, "EmptySpraybottle"), (0x14a, 4, 1, Log + "002741", "Sprayed"),
            },
        };

        private static IEnumerable<MethodBase> TargetMethods() => Fixed.Keys.Select(type =>
            AccessTools.DeclaredMethod(type, "HandleEvent", new[] { typeof(InventoryActionEvent) }));

        private static string Text(string original, string scope) => ClassicInterfaceText.Find(scope, original) ?? original;

        private static string Frame(GameObject target, string fallbackName, string liquid, string scope, string key)
        {
            if (!QuestText.IsChinese)
                return null;
            if (scope == Log + "002739" || scope == Log + "002740")
                return CharacterSheetText.Frame(scope, key, ("name", target?.DisplayNameSingle ?? fallbackName));
            string name = target == null ? fallbackName : CombatNoticeText.Actor(target);
            return CharacterSheetText.Frame(scope, key, ("name", CombatNoticeText.Reference(name)), ("liquid", liquid));
        }

        private static string Pair(string a, string b, GameObject target, string scope, string key)
            => Frame(target, null, null, scope, key) ?? string.Concat(a, b);

        private static string Triple(string a, string b, string c, GameObject target, string scope, string key)
            => Frame(target, b, null, scope, key) ?? string.Concat(a, b, c);

        private static string Quad(string a, string b, string c, string d, GameObject target, string scope, string key)
            => Frame(target, null, key == "Sprayed" ? c : null, scope, key) ?? string.Concat(a, b, c, d);

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList();
            var host = typeof(ApplicatorNoticePatch);
            var type = __originalMethod.DeclaringType;
            var offsets = FixedNoticePatch.StockOffsets(code);
            var edits = new List<(int Index, CodeInstruction[] Ops)>();
            foreach (var (offset, scope, source) in Fixed[type])
            {
                int index = Array.IndexOf(offsets, offset);
                if (index >= 0 && code[index].LoadsConstant(source))
                    edits.Add((index + 1, new[] { new CodeInstruction(OpCodes.Ldstr, scope), CodeInstruction.Call(host, nameof(Text)) }));
            }
            if (Frames.TryGetValue(type, out var frames))
            {
                foreach (var (offset, arity, source, scope, key) in frames)
                {
                    int index = Array.IndexOf(offsets, offset);
                    var concat = AccessTools.Method(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), arity).ToArray());
                    if (index < 0 || !code[index].Calls(concat) || !PlaceNameGenerationPatch.Unlabelled(code[index]))
                        continue;
                    var arguments = new List<CodeInstruction>();
                    if (source == UsedItem)
                    {
                        arguments.Add(CodeInstruction.LoadArgument(1));
                        arguments.Add(new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(IActOnItemEvent), nameof(IActOnItemEvent.Item))));
                    }
                    else if (source == ApplyingPart)
                    {
                        arguments.Add(CodeInstruction.LoadArgument(0));
                        arguments.Add(new CodeInstruction(OpCodes.Call, AccessTools.PropertyGetter(typeof(IPart), nameof(IPart.ParentObject))));
                    }
                    else
                        arguments.Add(source == RenderedName ? new CodeInstruction(OpCodes.Ldnull) : CodeInstruction.LoadLocal(source));
                    arguments.Add(new CodeInstruction(OpCodes.Ldstr, scope));
                    arguments.Add(new CodeInstruction(OpCodes.Ldstr, key));
                    code[index] = CodeInstruction.Call(host, arity == 2 ? nameof(Pair) : arity == 3 ? nameof(Triple) : nameof(Quad));
                    edits.Add((index, arguments.ToArray()));
                }
            }
            foreach (var (index, ops) in edits.OrderByDescending(edit => edit.Index))
                code.InsertRange(index, ops);
            return code;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.DescribeUnequip))]
    internal static class UnequipNoticePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.LOC-000949";
        private const string Key = "=items.AndList:definiteArticles:asPossessed= =items.pluralize:was:were= unequipped.";

        private static void Postfix(List<GameObject> WasUnequipped, ref string __result)
        {
            if (string.IsNullOrEmpty(__result) || ClassicInterfaceText.Find(Scope, Key) is not string translated)
                return;
            // The original list has already been validated and sorted.
            var names = WasUnequipped.Select(item => CombatNoticeText.Reference(CombatNoticeText.Name(item))).ToList();
            __result = translated.StartReplace().SetArgument("items", names, Silent: true).ToString();
        }
    }

    [HarmonyPatch]
    internal static class ProcessingEquipmentNoticePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.ProcessingEquipment";
        [ThreadStatic] private static (TextBuilder Buffer, string Device, bool Localized) preserving;

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(FoodProcessor), "ProcessFoodItem"),
            AccessTools.DeclaredMethod(typeof(Mill), "ProcessItem"),
            AccessTools.DeclaredMethod(typeof(ReclamationCist), "PerformReclamationOf"),
            AccessTools.DeclaredMethod(typeof(Campfire), "PerformPreserve"),
            AccessTools.DeclaredMethod(typeof(CyberneticsButcherableCybernetic), nameof(CyberneticsButcherableCybernetic.AttemptButcher)),
        };

        private static string Name(string stock) => NativeParameterReplacers.StripRoundMarks(NarrativeDisplayPatch.OwnedReference(stock));

        private static string Subject(string predicate, string verb)
        {
            int split = predicate.LastIndexOf(' ');
            return split > 0 && (predicate[(split + 1)..] == verb || predicate[(split + 1)..] == verb + "s")
                ? Name(predicate[..split].TrimEnd(',')) : null;
        }

        private static bool Preserve(GameObject input, TextBuilder output, GameObject device, bool capitalize, bool single,
            out bool localized)
        {
            var previous = preserving;
            preserving = QuestText.IsChinese
                ? (output, Subject(output.ToString().TrimEnd(), single ? "mill" : "preserve"), false) : default;
            try
            {
#pragma warning disable CS0618 // The obsolete entry point preserves the original consumption and sample order.
                return Campfire.PerformPreserve(input, output, device, capitalize, single);
#pragma warning restore CS0618
            }
            finally
            {
                localized = preserving.Localized;
                preserving = previous;
            }
        }

        private static void PreserveText(TextBuilder output, bool single, string input, int inputCount,
            int count, string serving, string result)
        {
            if (!ReferenceEquals(output, preserving.Buffer) || string.IsNullOrEmpty(preserving.Device)
                || !Strings.TryGetString(Scope, single ? "MillPreserve" : "Preserve", out string frame))
                return;
            string amount = "";
            if (inputCount != 1 && Strings.TryGetString(Scope, "SourceAmount", out string quantity))
                amount = quantity.StartReplace().SetArgument("sourceCount", inputCount, Silent: true).ToString();
            string text = frame.StartReplace().SetArgument("deviceName", preserving.Device, Silent: true)
                .SetArgument("sourceAmount", NativeParameterReplacers.StripRoundMarks(amount), Silent: true)
                .SetArgument("sourceName", Name(input), Silent: true).SetArgument("count", count, Silent: true)
                .SetArgument("serving", serving, Silent: true).SetArgument("resultName", Name(result), Silent: true).ToString();
            output.Clear().Append(text);
            preserving.Localized = true;
        }

        private static string MillText(string stock, string device, string input, string product)
            => QuestText.IsChinese && Strings.TryGetString(Scope, "MillTransform", out string template)
                ? template.StartReplace().SetArgument("deviceName", Name(device), Silent: true)
                    .SetArgument("sourceName", Name(input), Silent: true).SetArgument("resultName", Name(product), Silent: true).ToString() : stock;

        private static string Reclaim(string predicate, string space, string corpse, string end)
            => QuestText.IsChinese && Subject(predicate, "reclaim") is string name
                && Strings.TryGetString(Scope, "Reclaim", out string template)
                ? template.StartReplace().SetArgument("deviceName", name, Silent: true)
                    .SetArgument("corpseName", Name(corpse), Silent: true).ToString()
                : string.Concat(predicate, space, corpse, end);

        private static string ButcherText(string[] parts, string direction)
        {
            if (!QuestText.IsChinese || parts.Length is not (6 or 7 or 8 or 11))
                return string.Concat(parts);
            bool player = parts.Length is 6 or 8;
            bool ruined = parts.Length >= 8;
            int offset = player ? 0 : 1;
            if (parts[2 + offset] != (ruined ? " out of " : " from ")
                || (player && parts[0] != (ruined ? "{{r|You rip " : "{{g|You butcher ")))
                return string.Concat(parts);
            string actor = player ? "你" : Subject(parts[0], ruined ? "rip" : "butcher");
            bool hasDirection = !string.IsNullOrEmpty(parts[4 + offset]);
            string place = "";
            if (hasDirection && (direction == null || !Strings.TryGetString(Scope, "Butcher.Direction." + direction, out place)))
                return string.Concat(parts);
            string key = "Butcher." + (ruined ? "Ruined" : "Recovered") + (player ? ".Player" : ".Witness")
                + (hasDirection ? ".Direction" : "");
            if (actor == null || !Strings.TryGetString(Scope, key, out string frame))
                return string.Concat(parts);
            return frame.StartReplace().SetArgument("actorName", actor, Silent: true)
                .SetArgument("direction", NativeParameterReplacers.StripRoundMarks(place), Silent: true)
                .SetArgument("implantName", Name(parts[1 + offset]), Silent: true)
                .SetArgument("corpseName", Name(parts[3 + offset]), Silent: true).ToString();
        }

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original,
            ILGenerator generator)
        {
            var code = instructions.ToList();
            var host = typeof(ProcessingEquipmentNoticePatch);
            if (original.DeclaringType == typeof(Campfire))
                return TrackPreservation(code, generator);
            if (original.DeclaringType == typeof(CyberneticsButcherableCybernetic))
            {
                var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
                var describe = AccessTools.DeclaredMethod(typeof(XRL.Rules.Directions), nameof(XRL.Rules.Directions.GetDirectionDescription),
                    new[] { typeof(GameObject), typeof(string) });
                var chooseDirection = AccessTools.DeclaredMethod(typeof(Cell), nameof(Cell.GetDirectionFromCell), new[] { typeof(Cell), typeof(bool) });
                int direction = code.FindIndex(op => op.Calls(describe));
                int[] outlets = Enumerable.Range(1, code.Count - 1).Where(i => code[i].operand is MethodInfo call
                    && call.DeclaringType == typeof(IComponent<GameObject>) && call.Name == nameof(IComponent<GameObject>.EmitMessage)).ToArray();
                int[] joins = outlets.Select(i => code.FindLastIndex(i - 1, op => op.Calls(concat))).ToArray();
                if (direction > 0 && code[direction - 1].Calls(chooseDirection)
                    && PlaceNameGenerationPatch.Unlabelled(code[direction]) && joins.Length == 4 && joins.Distinct().Count() == 4
                    && joins.All(i => i > direction && PlaceNameGenerationPatch.Unlabelled(code[i]))
                    && outlets.Zip(joins, (emit, join) => emit - join).All(distance => distance <= 12))
                {
                    var selected = generator.DeclareLocal(typeof(string));
                    foreach (int join in joins.Reverse())
                    {
                        code[join].operand = AccessTools.DeclaredMethod(host, nameof(ButcherText));
                        code.Insert(join, new CodeInstruction(OpCodes.Ldloc, selected));
                    }
                    code.InsertRange(direction, Capture(selected));
                }
                return code;
            }

            var log = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                new[] { typeof(string), typeof(string), typeof(bool) });
            if (original.DeclaringType == typeof(ReclamationCist))
            {
                var concat = AccessTools.Method(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), 4).ToArray());
                int site = code.FindIndex(op => op.Calls(log));
                if (site >= 4 && code[site - 4].LoadsConstant(".") && code[site - 3].Calls(concat))
                    code[site - 3].operand = AccessTools.Method(host, nameof(Reclaim));
                return code;
            }

            var preserve = AccessTools.DeclaredMethod(typeof(Campfire), "PerformPreserve");
            int call = code.FindIndex(op => op.Calls(preserve));
            if (call < 0 || code.FindLastIndex(op => op.Calls(preserve)) != call)
                return code;
            var end = AccessTools.DeclaredMethod(typeof(object), nameof(object.ToString), Type.EmptyTypes);
            int preserveLog = code.FindIndex(call + 1, op => op.Calls(end));
            var appendPeriod = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(char) });
            int period = preserveLog < 0 ? -1 : code.FindLastIndex(preserveLog - 1, op => op.Calls(appendPeriod));
            if (period <= call || preserveLog + 3 >= code.Count || !code[preserveLog + 3].Calls(log)
                || !code[period - 1].LoadsConstant((long)'.') || !PlaceNameGenerationPatch.Unlabelled(code[period])
                || !PlaceNameGenerationPatch.Unlabelled(code[call]))
                return code;
            var localized = generator.DeclareLocal(typeof(bool));
            code[period].opcode = OpCodes.Call;
            code[period].operand = AccessTools.Method(host, nameof(FinishPreservation));
            code.Insert(period, new CodeInstruction(OpCodes.Ldloc, localized));
            code[call].operand = AccessTools.Method(host, nameof(Preserve));
            code.Insert(call, new CodeInstruction(OpCodes.Ldloca, localized));
            preserveLog += 2;

            if (original.DeclaringType == typeof(Mill))
            {
                var name = AccessTools.PropertyGetter(typeof(GameObject), nameof(GameObject.DisplayNameOnly));
                int finish = code.FindLastIndex(op => op.Calls(end));
                int[] names = Enumerable.Range(preserveLog + 2, code.Count - preserveLog - 2)
                    .Where(i => code[i].Calls(name)).ToArray();
                if (names.Length == 3 && finish > names[^1] && finish + 3 < code.Count && code[finish + 3].Calls(log)
                    && PlaceNameGenerationPatch.Unlabelled(code[finish + 1])
                    && names.All(i => PlaceNameGenerationPatch.Unlabelled(code[i + 1])))
                {
                    var fields = names.Select(_ => generator.DeclareLocal(typeof(string))).ToArray();
                    code.InsertRange(finish + 1, fields.Select(field => new CodeInstruction(OpCodes.Ldloc, field))
                        .Append(CodeInstruction.Call(host, nameof(MillText))));
                    for (int i = names.Length - 1; i >= 0; i--)
                        code.InsertRange(names[i] + 1, Capture(fields[i]));
                }
            }
            return code;
        }

        private static TextBuilder FinishPreservation(TextBuilder output, char punctuation, bool localized)
            => localized ? output : output.Append(punctuation);

        private static CodeInstruction[] Capture(LocalBuilder destination) => new[] {
            new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc, destination),
        };

        private static List<CodeInstruction> TrackPreservation(List<CodeInstruction> code, ILGenerator generator)
        {
            var objectType = typeof(GameObject);
            var name = AccessTools.PropertyGetter(objectType, nameof(GameObject.DisplayNameOnlyDirect));
            var itemCount = AccessTools.PropertyGetter(objectType, nameof(GameObject.Count));
            var append = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(int) });
            var tag = AccessTools.Method(objectType, nameof(GameObject.GetTagOrStringProperty), new[] { typeof(string), typeof(string) });
            int boundary = code.FindIndex(op => op.LoadsConstant(" into "));
            int item = code.FindIndex(op => op.Calls(itemCount)) + 1;
            int measureKey = code.FindIndex(op => op.LoadsConstant("ServingType"));
            int resultKey = code.FindIndex(op => op.LoadsConstant("ServingName"));
            int measure = measureKey < 0 ? -1 : code.FindIndex(measureKey + 1, op => op.Calls(tag));
            int result = resultKey < 0 ? -1 : code.FindIndex(resultKey + 1, op => op.Calls(tag));
            int quantity = code.FindLastIndex(op => op.Calls(append));
            int exit = code.FindIndex(op => op.opcode == OpCodes.Ret);
            if (boundary < 0 || item <= 0 || !code[item].IsStloc() || measure <= boundary || result <= measure
                || quantity <= result || exit <= quantity || code.FindLastIndex(op => op.opcode == OpCodes.Ret) != exit)
                return code;
            int[] sources = Enumerable.Range(0, boundary).Where(i => code[i].Calls(name)).ToArray();
            if (sources.Length != 3 || sources.Append(measure).Append(result)
                .Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i + 1]))
                || !PlaceNameGenerationPatch.Unlabelled(code[quantity]) || !PlaceNameGenerationPatch.Unlabelled(code[exit]))
                return code;
            var input = generator.DeclareLocal(typeof(string));
            var serving = generator.DeclareLocal(typeof(string));
            var product = generator.DeclareLocal(typeof(string));
            var count = generator.DeclareLocal(typeof(int));
            code.InsertRange(exit, new[] { new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldarg_S, (byte)4),
                new CodeInstruction(OpCodes.Ldloc, input), CodeInstruction.LoadLocal(code[item].LocalIndex()),
                new CodeInstruction(OpCodes.Ldloc, count), new CodeInstruction(OpCodes.Ldloc, serving),
                new CodeInstruction(OpCodes.Ldloc, product), CodeInstruction.Call(typeof(ProcessingEquipmentNoticePatch), nameof(PreserveText)) });
            code.InsertRange(quantity, Capture(count));
            code.InsertRange(result + 1, Capture(product));
            code.InsertRange(measure + 1, Capture(serving));
            foreach (int source in sources.Reverse())
                code.InsertRange(source + 1, Capture(input));
            return code;
        }
    }
}
