namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using TinkeringDetailsLine = Qud.UI.TinkeringDetailsLine;
    using TinkeringLine = Qud.UI.TinkeringLine;
    using TinkeringLineData = Qud.UI.TinkeringLineData;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Tinkering;

    [HarmonyPatch(typeof(TinkerItem), nameof(TinkerItem.HandleEvent), new[] { typeof(InventoryActionEvent) })]
    internal static class DisassemblyEntryPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.Disassembly";
        private const string Hostiles = "You cannot use disassemble all with hostiles nearby.";

        private static readonly (int Literal, int Producer, int Sink, string English, string Key, string Consumer, int Arguments)[] Prompts = {
            (0x0093, 0x00E5, 0x00EA, "You need be near ", "OutOfReach", "ShowFailure", 5),
            (0x0117, 0x0117, 0x011F, Hostiles, Hostiles, nameof(Popup.ShowFail), 0),
            (0x0133, 0x0168, 0x0170, "You cannot seem to affect ", "Stasis", nameof(Popup.ShowFail), 3),
            (0x01DD, 0x0203, 0x020F, " not owned by you. Are you sure you want to disassemble ", "OwnedByAnother", nameof(Popup.ShowYesNoCancel), 6),
            (0x027A, 0x02EE, 0x02FA, "Are you sure you want to disassemble ", "Confirm", nameof(Popup.ShowYesNoCancel), 3),
            (0x039B, 0x03F2, 0x03FE, " not owned by you. Are you sure you want to disassemble ", "ContainerOwnedByAnother", nameof(Popup.ShowYesNoCancel), 6),
        };

        private static string Translate(string original, string key, TinkerItem part, bool stack, GameObject container)
        {
            if (!QuestText.IsChinese)
                return original;
            if (stack)
                key = key switch {
                    "OwnedByAnother" => "StackOwnedByAnother",
                    "Confirm" => "StackConfirm",
                    "ContainerOwnedByAnother" => "StackInContainerOwnedByAnother",
                    _ => key,
                };
            if (!Strings.TryGetString(Scope, key, out string frame) || string.IsNullOrEmpty(frame))
                return original;
            if (key == Hostiles)
                return frame;
            GameObject item = part.ParentObject;
            bool useVisibleName = key is "OutOfReach" or "Stasis" or "ContainerOwnedByAnother" or "StackInContainerOwnedByAnother";
            string itemName = useVisibleName ? CreatureNoticeText.VisibleName(item)
                : RepairDisplayPatch.Name(item.GetDisplayName(Single: true, Reference: true));
            var replacement = frame.StartReplace().SetArgument("item", itemName, Silent: true);
            if (container != null)
                replacement.SetArgument("container", CreatureNoticeText.VisibleName(container), Silent: true);
            if (stack)
                replacement.SetArgument("count", item.Count, Silent: true);
            return replacement.ToString();
        }

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original.MetadataToken != 0x0600BD4B || original.GetMethodBody()?.LocalVariables is not { Count: > 2 } locals
                || locals[2].LocalType != typeof(bool))
                return code;
            int[] offsets = FixedNoticePatch.StockOffsets(code);
            var concatArray = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var concatThree = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            int container = System.Array.IndexOf(offsets, 0x03E2);
            if (container < 0 || code[container].opcode != OpCodes.Ldloc_S)
                return code;
            var positions = new List<(int Insert, string Key)>();
            foreach (var prompt in Prompts)
            {
                int literal = System.Array.IndexOf(offsets, prompt.Literal);
                int producer = System.Array.IndexOf(offsets, prompt.Producer);
                int sink = System.Array.IndexOf(offsets, prompt.Sink);
                var consumer = prompt.Consumer == "ShowFailure" ? AccessTools.Method(typeof(global::Extensions), prompt.Consumer)
                    : AccessTools.Method(typeof(Popup), prompt.Consumer);
                if (literal < 0 || literal > producer || producer >= sink || !code[literal].LoadsConstant(prompt.English)
                    || !code[sink].Calls(consumer) || !PlaceNameGenerationPatch.Unlabelled(code[producer + 1]))
                    return code;
                if (prompt.Arguments != 0 && !code[producer].Calls(prompt.Arguments == 3 ? concatThree : concatArray))
                    return code;
                positions.Add((producer + 1, prompt.Key));
            }
            foreach (var (index, key) in positions.OrderByDescending(position => position.Insert))
                code.InsertRange(index, new[] {
                    new CodeInstruction(OpCodes.Ldstr, key),
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldloc_2),
                    key == "ContainerOwnedByAnother" ? new CodeInstruction(OpCodes.Ldloc_S, code[container].operand)
                        : new CodeInstruction(OpCodes.Ldnull),
                    CodeInstruction.Call(typeof(DisassemblyEntryPatch), nameof(Translate)),
                });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class TinkeringSchematicDisplayPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(Disassembly), nameof(Disassembly.Continue)),
            AccessTools.DeclaredMethod(typeof(TinkeringLine), nameof(TinkeringLine.setData)),
            AccessTools.DeclaredMethod(typeof(TinkeringDetailsLine), nameof(TinkeringDetailsLine.setData)),
        };

        internal static string SchematicName(TinkerData recipe)
        {
            string name = recipe.DisplayName;
            if (!QuestText.IsChinese || string.IsNullOrEmpty(name) || string.IsNullOrEmpty(recipe.Blueprint)
                || recipe.Type is not ("Build" or "Mod"))
                return name;
            string context = "QudL10n.ItemEquipment.Crafting.Schematic." + recipe.Type + "." + recipe.Blueprint;
            if (Strings.TryGetString(context, name, out string text) && !string.IsNullOrEmpty(text))
                return NativeParameterReplacers.StripRoundMarks(text);
            string plain = ConsoleLib.Console.ColorUtility.StripFormatting(name);
            return !string.IsNullOrEmpty(plain) && plain != name && name.Contains(plain)
                && Strings.TryGetString(context, plain, out text) && !string.IsNullOrEmpty(text)
                    ? name.Replace(plain, NativeParameterReplacers.StripRoundMarks(text))
                    : name;
        }

        private static string SchematicCategory(string category, TinkeringLineData row)
            => QuestText.IsChinese && row.mode == 1 && row.data != null
                ? SchematicName(row.data)
                : Physics.Categories.GetDisplayName(category);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var field = AccessTools.Field(typeof(TinkerData), nameof(TinkerData.DisplayName));
            var add = AccessTools.Method(typeof(List<string>), nameof(List<string>.Add));
            var matches = Enumerable.Range(0, code.Count - 1)
                .Where(index => code[index].LoadsField(field)
                    && (original.DeclaringType != typeof(Disassembly) || code[index + 1].Calls(add)))
                .ToArray();
            if (matches.Length == 1)
            {
                code[matches[0]].opcode = OpCodes.Call;
                code[matches[0]].operand = AccessTools.Method(typeof(TinkeringSchematicDisplayPatch), nameof(SchematicName));
            }
            if (original.DeclaringType == typeof(TinkeringLine))
            {
                var category = AccessTools.DeclaredMethod(typeof(Physics.Categories), nameof(Physics.Categories.GetDisplayName));
                var key = AccessTools.DeclaredField(typeof(TinkeringLineData), nameof(TinkeringLineData.categoryName));
                int[] sites = Enumerable.Range(2, code.Count - 2)
                    .Where(index => code[index].Calls(category) && code[index - 1].LoadsField(key)
                        && code[index - 2].IsLdloc())
                    .ToArray();
                if (sites.Length == 2)
                {
                    var display = AccessTools.DeclaredMethod(typeof(TinkeringSchematicDisplayPatch), nameof(SchematicCategory));
                    foreach (int site in sites.Reverse())
                    {
                        CodeInstruction row = code[site - 2];
                        code[site].operand = display;
                        code.Insert(site, new CodeInstruction(row.opcode, row.operand).MoveLabelsFrom(code[site]));
                    }
                }
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class CraftingSetupTextPatch
    {
        private const string MarkScope = "QudL10n.ItemEquipment.Crafting.MakerMark";
        private const string LoadingScope = "QudL10n.ItemEquipment.Crafting.Loading";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(TinkeringHelpers), nameof(TinkeringHelpers.CheckMakersMark)),
            AccessTools.DeclaredMethod(typeof(BitType), nameof(BitType.CheckInit)),
        };

        private static string MakerText(string original) => ClassicInterfaceText.Find(MarkScope, original) ?? original;
        private static string LoadingText(string original) => ClassicInterfaceText.Find(LoadingScope, original) ?? original;

        private static string[] MarkOptions(string[] options)
        {
            if (options.Length > 0 && options[0] == "none")
                options[0] = MakerText(options[0]);
            return options;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var pack = AccessTools.DeclaredMethod(typeof(List<string>), nameof(List<string>.ToArray));
            foreach (var op in instructions)
            {
                yield return op;
                if (original.DeclaringType == typeof(BitType))
                {
                    if (op.LoadsConstant("Initialize tinkering"))
                        yield return CodeInstruction.Call(typeof(CraftingSetupTextPatch), nameof(LoadingText));
                }
                else if (op.LoadsConstant("Select your maker's mark.") || op.LoadsConstant("Choose a color for your maker's mark."))
                    yield return CodeInstruction.Call(typeof(CraftingSetupTextPatch), nameof(MakerText));
                else if (op.Calls(pack))
                    yield return CodeInstruction.Call(typeof(CraftingSetupTextPatch), nameof(MarkOptions));
            }
        }
    }

    [HarmonyPatch]
    internal static class TinkeringDisplayRoutes
    {
        private const string Mark = "〔第2轮〕";
        private const string Requires = "\n\n{{rules|Requires:}} ";
        private const string Known = "\n\n{{rules|You already know this recipe.}}";
        private const string Navigation = "< {{W|7}} Journal | Skills {{W|9}} >";
        private const string MissingIngredient = "Tinkering MissingIngredient";
        private const string DiskIngredient = "DataDisk InventoryActionsEvent MissingIngredientList";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(DataDisk), nameof(DataDisk.HandleEvent), new[] { typeof(GetDisplayNameEvent) });
            yield return AccessTools.Method(typeof(DataDisk), nameof(DataDisk.HandleEvent), new[] { typeof(GetShortDescriptionEvent) });
            yield return AccessTools.Method(typeof(DataDisk), nameof(DataDisk.HandleEvent), new[] { typeof(InventoryActionEvent) });
            yield return AccessTools.Method(typeof(DataDisk), nameof(DataDisk.GetRequiredSkillHumanReadable), new[] { typeof(int) });
            yield return AccessTools.Method(typeof(TinkeringScreen), nameof(TinkeringScreen.Show),
                new[] { typeof(GameObject), typeof(GameObject), typeof(IEvent) });
            yield return AccessTools.Method(typeof(TinkeringScreen), nameof(TinkeringScreen.PerformUITinkerMod));
            yield return AccessTools.Method(typeof(TinkeringScreen), nameof(TinkeringScreen.PerformUITinkerBuild));
        }

        private static string Translate(string scope, string raw)
            => QuestText.IsChinese && Strings.TryGetString(scope, raw, out string text) ? text : raw;

        private static string KnownRecipe(string raw) => Translate("QudL10n.ItemEquipment.DataDisk", raw);
        private static string Skill(string raw) => Translate("QudL10n DataDisk Skill Fallback", raw);
        private static string NavigationKeys(string raw) => Translate("QudL10n.ItemEquipment.Crafting.Navigation", raw);

        private static string SampleDescription(string raw)
            => string.IsNullOrEmpty(raw) ? raw : Translate(DescriptionDisplayPatch.Scope, raw);

        private static TextBuilder AppendRequirement(TextBuilder builder, string skill)
        {
            const string key = Requires + "=skillName=";
            string template = Translate("QudL10n.LOC-007862", key);
            if (template == key)
                return builder.Append(Requires).Append(skill);
            return builder.Append(template.Replace("=skillName=", NativeParameterReplacers.StripRoundMarks(skill)));
        }

        private static string VisibleSchematicName(TinkerData recipe)
        {
            string name = TinkeringSchematicDisplayPatch.SchematicName(recipe);
            return name == recipe.DisplayName ? name : name + Mark;
        }

        private static string CaptureIngredientName(string name, ref List<string> names)
        {
            if (QuestText.IsChinese)
                (names ??= new List<string>()).Add(name);
            return name;
        }

        private static object IngredientDisplayArgument(object original, List<string> names)
            => names != null && Strings.TryGetString(MissingIngredient,
                "You don't have the required ingredient: =ingredients.orList=!", out _)
                    ? names : original;

        private static ReplaceBuilder DiskIngredientFrame(string context, string key)
        {
            if (Strings.DebugEnabled || Strings.TryGetString(context, key, out _))
                return Strings._T(context, key);
            return key.Replace(".orlist=", ".orList=").StartReplace();
        }

        private static void BindIngredientNames(List<CodeInstruction> code, ILGenerator generator)
        {
            var sampleName = AccessTools.Method(typeof(TinkeringHelpers), nameof(TinkeringHelpers.TinkeredItemShortDisplayName));
            var argument = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            var contexts = Enumerable.Range(0, code.Count).Where(i => code[i].LoadsConstant(MissingIngredient)).ToArray();
            if (contexts.Length != 1)
                return;
            int frame = contexts[0];
            var sources = Enumerable.Range(0, frame).Where(i => code[i].Calls(sampleName)).ToArray();
            var destinations = Enumerable.Range(frame, code.Count - frame - 4)
                .Where(i => code[i].LoadsConstant("ingredients") && code[i + 1].IsLdloc()
                    && code[i + 2].opcode == OpCodes.Ldc_I4_0 && code[i + 3].Calls(argument)).ToArray();
            if (sources.Length != 1 || destinations.Length != 1)
                return;
            var names = generator.DeclareLocal(typeof(List<string>));
            code.InsertRange(destinations[0] + 2, new[] {
                new CodeInstruction(OpCodes.Ldloc, names),
                CodeInstruction.Call(typeof(TinkeringDisplayRoutes), nameof(IngredientDisplayArgument)),
            });
            code.InsertRange(sources[0] + 1, new[] {
                new CodeInstruction(OpCodes.Ldloca, names),
                CodeInstruction.Call(typeof(TinkeringDisplayRoutes), nameof(CaptureIngredientName)),
            });
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original,
            ILGenerator generator)
        {
            var code = instructions.ToList();
            var field = AccessTools.Field(typeof(TinkerData), nameof(TinkerData.DisplayName));
            var schematic = AccessTools.Method(typeof(TinkeringSchematicDisplayPatch), nameof(TinkeringSchematicDisplayPatch.SchematicName));

            if (original.DeclaringType == typeof(TinkeringScreen) && original.Name == nameof(TinkeringScreen.Show))
            {
                var names = Enumerable.Range(0, code.Count - 6).Where(i => code[i].LoadsField(field)).ToArray();
                int[] offsets = { 2, 1, 6, 1 };
                if (names.Length != offsets.Length)
                    return code;
                var consumers = names.Select((i, index) => (code[i + offsets[index]].operand as MethodInfo)?.Name).ToArray();
                if (!consumers.SequenceEqual(new[] { "SetArgument", "IsNullOrEmpty", "Write", "Concat" }))
                    return code;
                var visible = AccessTools.Method(typeof(TinkeringDisplayRoutes), nameof(VisibleSchematicName));
                Replace(names[0], schematic);
                Replace(names[2], visible);
                Replace(names[3], visible);
                AfterLiterals(nameof(NavigationKeys), Navigation);
                return code;
            }
            if (original.Name == nameof(DataDisk.GetRequiredSkillHumanReadable))
            {
                AfterLiterals(nameof(Skill), "Tinker I", "Tinker II", "Tinker III");
                return code;
            }
            if (original.GetParameters()[0].ParameterType == typeof(GetShortDescriptionEvent))
            {
                var append = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
                var required = AccessTools.Method(typeof(DataDisk), nameof(DataDisk.GetRequiredSkillHumanReadable), Type.EmptyTypes);
                var sample = AccessTools.Field(typeof(Description), nameof(Description._Short));
                var descriptionSites = Enumerable.Range(0, code.Count).Where(i => code[i].LoadsField(sample)).ToArray();
                var requirement = Enumerable.Range(0, code.Count - 4).Where(i => code[i].opcode == OpCodes.Ldstr
                    && (string)code[i].operand == Requires && code[i + 1].Calls(append) && code[i + 2].IsLdarg(0)
                    && code[i + 3].Calls(required) && code[i + 4].Calls(append)
                    && code[i + 1].labels.Count == 0 && code[i + 1].blocks.Count == 0).ToArray();
                if (descriptionSites.Length != 1 || requirement.Length != 1)
                    return code;
                int start = requirement[0];
                code[start].opcode = code[start + 1].opcode = OpCodes.Nop;
                code[start].operand = code[start + 1].operand = null;
                Replace(start + 4, AccessTools.Method(typeof(TinkeringDisplayRoutes), nameof(AppendRequirement)));
                code.Insert(descriptionSites[0] + 1, CodeInstruction.Call(typeof(TinkeringDisplayRoutes), nameof(SampleDescription)));
                AfterLiterals(nameof(KnownRecipe), Known);
                return code;
            }

            var sites = Enumerable.Range(0, code.Count).Where(i => code[i].LoadsField(field)).ToArray();
            if (sites.Length == (original.GetParameters()[0].ParameterType == typeof(GetDisplayNameEvent) ? 2 : 1))
                foreach (int i in sites)
                    Replace(i, schematic);
            if (original.DeclaringType == typeof(TinkeringScreen))
                BindIngredientNames(code, generator);
            else if (original.GetParameters()[0].ParameterType == typeof(InventoryActionEvent))
            {
                var template = AccessTools.Method(typeof(IComponent<GameObject>), "_T", new[] { typeof(string), typeof(string) });
                var frames = Enumerable.Range(0, code.Count - 2).Where(i => code[i].LoadsConstant(DiskIngredient)
                    && code[i + 1].LoadsConstant("You don't have the required ingredient: =ingredientList.orlist=")
                    && code[i + 2].Calls(template)).ToArray();
                if (frames.Length == 1)
                    Replace(frames[0] + 2, AccessTools.Method(typeof(TinkeringDisplayRoutes), nameof(DiskIngredientFrame)));
            }
            return code;

            void Replace(int index, MethodInfo method)
            {
                code[index].opcode = OpCodes.Call;
                code[index].operand = method;
            }

            void AfterLiterals(string method, params string[] literals)
            {
                var matches = Enumerable.Range(0, code.Count)
                    .Where(i => code[i].opcode == OpCodes.Ldstr && literals.Contains(code[i].operand as string)).ToArray();
                if (matches.Length == literals.Length)
                    foreach (int i in matches.Reverse())
                        code.Insert(i + 1, CodeInstruction.Call(typeof(TinkeringDisplayRoutes), method));
            }
        }
    }
}
