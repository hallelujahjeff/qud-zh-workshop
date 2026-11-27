namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using ConsoleLib.Console;
    using HarmonyLib;
    using Qud.UI;
    using XRL;
    using XRL.Language;
    using XRL.Messages;
    using XRL.Templates;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Text;

    internal static class InventoryAbilityText
    {
        private const string Prefix = "CmdInventoryAbility_";
        private const string Scope = "QudL10n.ItemEquipment.InventoryAbility";
        private const string Format = "Access your =item=";
        private const string NativeScope = "InventoryAbilitySystem Access your item";
        private const string NativeItem = "=subject.name:single=";
        private const string NativeFormat = "Access your " + NativeItem;
        private static readonly Func<InventoryAbilitySystem, InventoryAbilitySystem.InventoryAbility, List<GameObject>> InventoryMatches =
            AccessTools.MethodDelegate<Func<InventoryAbilitySystem, InventoryAbilitySystem.InventoryAbility, List<GameObject>>>(
                AccessTools.DeclaredMethod(typeof(InventoryAbilitySystem), "GetInventoryMatches", new[] { typeof(InventoryAbilitySystem.InventoryAbility) }));

        internal static string ForEntry(ActivatedAbilityEntry entry)
        {
            string command = entry.Command;
            if (command?.StartsWith(Prefix, StringComparison.Ordinal) != true || The.Game?.Systems == null)
                return null;
            var system = The.Game.GetSystem<InventoryAbilitySystem>();
            if (system == null || !system.InventoryAbilitiesByObjectKey.TryGetValue(command.Substring(Prefix.Length), out var ability)
                || command != ability.CommandID || entry.DisplayName != ability.AbilityName)
                return null;
            return DefaultName(ability, inline: false);
        }

        internal static string DefaultName(InventoryAbilitySystem.InventoryAbility ability, bool inline, InventoryAbilitySystem system = null)
        {
            string item = ability.ObjectSimpleName;
            if (!QuestText.IsChinese || string.IsNullOrEmpty(item) || !IsDefault(ability.AbilityName, item)
                || ClassicInterfaceText.Find(Scope, Format) is not string frame)
                return null;
            if (system != null && The.Player is GameObject player && player.Body != null && player.Inventory != null)
                item = InventoryMatches(system, ability).FirstOrDefault()?.DisplayNameOnlySingle ?? item;
            string label = frame.StartReplace().SetArgument("item", NativeParameterReplacers.StripRoundMarks(item)).ToString();
            return inline ? NativeParameterReplacers.StripRoundMarks(label) : label;
        }

        private static bool IsDefault(string raw, string item)
            => raw == "Access your " + item
                || Strings.TryGetString(NativeScope, NativeFormat, out string frame) && !string.IsNullOrEmpty(frame)
                && frame.Contains(NativeItem) && raw == frame.Replace(NativeItem, item);
    }

    [HarmonyPatch]
    internal static class InventoryAbilityEditDisplayPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(InventoryAbilitySystem), nameof(InventoryAbilitySystem.EditAbilityName)),
            AccessTools.DeclaredMethod(typeof(InventoryAbilitySystem), nameof(InventoryAbilitySystem.EditInventoryAbility)),
        };

        private static string EditLabel(InventoryAbilitySystem.InventoryAbility ability)
            => InventoryAbilityText.DefaultName(ability, inline: true) ?? ability.AbilityName;

        private static string AskName(string prompt, string original, string sound, string restrict, string specific,
            int max, int min, bool cancel, bool escapeFormatting, bool? colorize,
            InventoryAbilitySystem system, InventoryAbilitySystem.InventoryAbility ability)
        {
            string display = InventoryAbilityText.DefaultName(ability, inline: true, system: system);
            string text = display == null ? original : Options.GetOption("OptionEnableColorTextInput").EqualsNoCase("Yes")
                ? display : ColorUtility.StripFormatting(display);
            string answer = Popup.AskString(prompt, text, sound, restrict, specific, max, min, cancel, escapeFormatting, colorize);
            return text != original && answer == text ? null : answer;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original.Name == nameof(InventoryAbilitySystem.EditAbilityName))
            {
                var popup = AccessTools.Method(typeof(Popup), nameof(Popup.AskString));
                int[] sites = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(popup)).ToArray();
                if (sites.Length == 1 && PlaceNameGenerationPatch.Unlabelled(code[sites[0]]))
                {
                    code[sites[0]].operand = AccessTools.Method(typeof(InventoryAbilityEditDisplayPatch), nameof(AskName));
                    code.InsertRange(sites[0], new[] { CodeInstruction.LoadArgument(0), CodeInstruction.LoadArgument(1) });
                }
                return code;
            }

            var field = AccessTools.Field(typeof(InventoryAbilitySystem.InventoryAbility), nameof(InventoryAbilitySystem.InventoryAbility.AbilityName));
            var argument = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            int[] labels = Enumerable.Range(2, code.Count - 4).Where(i => code[i].LoadsField(field)
                && code[i - 2].LoadsConstant("abilityname") && code[i + 2].Calls(argument)).ToArray();
            if (labels.Length == 3)
                foreach (int i in labels)
                {
                    code[i].opcode = OpCodes.Call;
                    code[i].operand = AccessTools.Method(typeof(InventoryAbilityEditDisplayPatch), nameof(EditLabel));
                }
            return code;
        }
    }

    [HarmonyPatch(typeof(RecoilAbility), nameof(RecoilAbility.HandleEvent), new[] { typeof(CommandEvent) })]
    internal static class RecoilAbilityEmptyDisplayPatch
    {
        private const string Empty = "You do not have any recoilers.";

        private static string Notice(string source) => ClassicInterfaceText.Find("QudL10n.ItemEquipment.Interaction.Recoiler", source) ?? source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                yield return op;
                if (op.LoadsConstant(Empty))
                    yield return CodeInstruction.Call(typeof(RecoilAbilityEmptyDisplayPatch), nameof(Notice));
            }
        }
    }

    [HarmonyPatch(typeof(TurretTinker), nameof(TurretTinker.FireEvent))]
    internal static class TurretTinkerDisplayPatch
    {
        private const string Scope = "QudL10n.LOC-011363";
        private const string Name = "Tinker Turret  [=remainingText= remaining]";
        private const string Prefix = "Tinker Turret  [";
        private const string Suffix = " remaining]";
        private const string Title = "Tinker Turret";
        private const string Empty = "You are out of turrets to place.";

        private static string DisplayName(string prefix, string remainingText, string suffix, TurretTinker part)
        {
            string frame = ClassicInterfaceText.Find(Scope, Name);
            if (frame == null)
                return string.Concat(prefix, remainingText, suffix);
            return frame.StartReplace().SetArgument("remainingText", remainingText, Silent: true)
                .SetArgument("remaining", part.MaxTurretsPlaced, Silent: true)
                .SetArgument("actor", part.ParentObject, Silent: true)
                .SetArgument("turretTypeId", part.TurretType ?? "", Silent: true).ToString();
        }

        private static string Label(string source) => ClassicInterfaceText.Find(Scope, source) ?? source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var pick = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickDirection), new[] { typeof(string), typeof(GameObject) });
            var failure = AccessTools.Method(typeof(global::Extensions), nameof(global::Extensions.ShowFailure), new[] { typeof(GameObject), typeof(string) });
            var host = typeof(TurretTinkerDisplayPatch);
            var names = Enumerable.Range(1, code.Count - 2).Where(i => code[i].LoadsConstant(Suffix) && code[i + 1].Calls(concat)).ToArray();
            if (names.Length != 2 || code.Count(op => op.LoadsConstant(Prefix)) != 2)
                return code;
            for (int i = code.Count - 1; i >= 0; i--)
            {
                if (names.Contains(i))
                {
                    code[i + 1].operand = AccessTools.DeclaredMethod(host, nameof(DisplayName));
                    code.Insert(i + 1, CodeInstruction.LoadArgument(0).MoveLabelsFrom(code[i + 1]));
                }
                else if (code[i].LoadsConstant(Title) || code[i].LoadsConstant(Empty))
                {
                    int outlet = code.FindIndex(i + 1, op => op.Calls(code[i].LoadsConstant(Title) ? pick : failure));
                    if (outlet > i && outlet <= i + 7)
                        code.Insert(i + 1, CodeInstruction.Call(host, nameof(Label)));
                }
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(ActivatedAbilities), nameof(ActivatedAbilities.AddAbility))]
    internal static class AbilityGainedPatch
    {
        private const string Tutorial = "(press =commandKey:CmdAbilities= to use activated abilities)";

        internal static void AppendTutorial(ReplaceBuilder appendix, TextBuilder output, string delimiter)
        {
            string unbound = AbilityStatusText.Text("AbilityMenuUnbound");
            if (unbound == null)
            {
                appendix.CompoundTo(output, delimiter);
                return;
            }
            string display = appendix.ToString();
            output.Compound(display.Contains("{{K|~CmdAbilities}}") ? unbound : display, delimiter);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var bind = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            var compound = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.CompoundTo),
                new[] { typeof(TextBuilder), typeof(string) });
            var appendix = code.Where((instruction, index) => index >= 5 && instruction.Calls(compound)
                && code[index - 1].LoadsConstant("\n") && code[index - 4].LoadsConstant(Tutorial)).ToArray();
            if (appendix.Length == 1)
            {
                appendix[0].opcode = OpCodes.Call;
                appendix[0].operand = AccessTools.Method(typeof(AbilityGainedPatch), nameof(AppendTutorial));
            }
            int[] sites = Enumerable.Range(1, code.Count - 3).Where(i => code[i - 1].opcode == OpCodes.Ldstr
                && code[i - 1].operand as string == "abilityName" && code[i].opcode == OpCodes.Ldarg_1
                && code[i + 1].opcode == OpCodes.Ldc_I4_0 && code[i + 2].Calls(bind)).ToArray();
            var locals = original.GetMethodBody().LocalVariables;
            if (sites.Length != 1 || locals.Count < 2 || locals[1].LocalType != typeof(ActivatedAbilityEntry))
                return code;
            int site = sites[0];
            code[site].opcode = OpCodes.Ldloc_1;
            code[site].operand = null;
            code.Insert(site + 1, CodeInstruction.Call(typeof(AbilityStatusText), nameof(AbilityStatusText.AbilityName)));
            return code;
        }
    }

    [HarmonyPatch(typeof(ActivatedAbilityEntry), nameof(ActivatedAbilityEntry.NotUsableDescription), MethodType.Getter)]
    internal static class AbilityDisabledReasonPatch
    {
        private static void Postfix(ActivatedAbilityEntry __instance, ref string __result)
        {
            if (!QuestText.IsChinese || __instance.Enabled || string.IsNullOrEmpty(__result) || __result != __instance.DisabledMessage)
                return;
            string command = __instance._DescriptionCommand ?? __instance.Command;
            if (command == "CommandToggleNocturnalApex")
                __result = AbilityStatusText.Text("Disabled:" + __result) ?? __result;
        }
    }

    [HarmonyPatch]
    internal static class AbilityCategoryPatch
    {
        private static readonly MethodInfo Line = AccessTools.Method(typeof(AbilityManagerLine), nameof(AbilityManagerLine.setData));
        private static readonly MethodInfo Panel = AccessTools.Method(typeof(AbilityManagerScreen), nameof(AbilityManagerScreen.HandleHighlightLeft));

        private static IEnumerable<MethodBase> TargetMethods() => new[] { Line, Panel };

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var category = AccessTools.Field(typeof(AbilityManagerLineData), nameof(AbilityManagerLineData.category));
            var assignText = AccessTools.Method(typeof(UITextSkin), nameof(UITextSkin.SetText));
            int[] matches = Enumerable.Range(2, code.Count - 3).Where(i => code[i].LoadsField(category)
                && (original == Line ? code[i - 2].opcode == OpCodes.Ldstr && code[i - 2].operand as string == "category"
                    : code[i + 1].Calls(assignText))).ToArray();
            if (matches.Length == 1)
                code.Insert(matches[0] + 1, CodeInstruction.Call(typeof(AbilityStatusText), nameof(AbilityStatusText.AbilityCategory)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class AbilityBindingConflictPatch
    {
        private static MethodBase TargetMethod() => AccessTools.AsyncMoveNext(AccessTools.Method(
            typeof(AbilityManagerScreen), nameof(AbilityManagerScreen.HandleRebindAsync)));

        internal static string InlineName(ActivatedAbilityEntry ability)
        {
            string displayed = AbilityStatusText.AbilityName(ability);
            return displayed == ability.DisplayName ? displayed : NativeParameterReplacers.StripRoundMarks(displayed);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var conflict = AccessTools.Method(typeof(KeybindsScreen), nameof(KeybindsScreen.ConfirmDynamicConflictBind));
            var name = AccessTools.Field(typeof(ActivatedAbilityEntry), nameof(ActivatedAbilityEntry.DisplayName));
            var matches = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsField(name)
                && code[i + 1].Calls(conflict)).Select(i => code[i]).ToArray();
            if (matches.Length == 1)
            {
                matches[0].opcode = OpCodes.Call;
                matches[0].operand = AccessTools.DeclaredMethod(typeof(AbilityBindingConflictPatch), nameof(InlineName));
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static partial class AbilityWarningPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => Archive.Select(rule => rule.Token)
            .Concat(SelfTargetTokens).Distinct().Select(token => typeof(GameObject).Module.ResolveMethod(token));

        private static string Warning(string original, string loc) => AbilityStatusText.Text("Warning:" + loc) ?? original;
        private static string Confirm(string original) => AbilityStatusText.Text("ConfirmSelfTarget") ?? original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (SelfTargetTokens.Contains(original.MetadataToken))
            {
                var concat = AccessTools.Method(typeof(string), nameof(string.Concat),
                    new[] { typeof(string), typeof(string), typeof(string) });
                var reflexive = AccessTools.PropertyGetter(typeof(GameObject), "itself");
                int[] sites = Enumerable.Range(5, code.Count - 5).Where(i => code[i].Calls(concat)
                    && code[i - 1].opcode == OpCodes.Ldstr && code[i - 1].operand as string == "?" && code[i - 2].Calls(reflexive)
                    && code[i - 5].opcode == OpCodes.Ldstr && code[i - 5].operand as string == "Are you sure you want to target ").ToArray();
                if (sites.Length == 1)
                    code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(AbilityWarningPatch), nameof(Confirm)));
                return code;
            }
            var insertions = new List<(int Index, string Loc)>();
            foreach (var rule in Archive.Where(row => row.Token == original.MetadataToken))
            {
                int[] sites = Enumerable.Range(0, code.Count).Where(i => code[i].opcode == OpCodes.Ldstr
                    && code[i].operand as string == rule.Source).ToArray();
                if (sites.Length == 1)
                    insertions.Add((sites[0], rule.Loc));
            }
            foreach (var site in insertions.OrderByDescending(item => item.Index))
                code.InsertRange(site.Index + 1, new[] { new CodeInstruction(OpCodes.Ldstr, site.Loc),
                    CodeInstruction.Call(typeof(AbilityWarningPatch), nameof(Warning)) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class AbilityLogPatch
    {
        private static readonly MethodInfo Toggle = AccessTools.Method(typeof(GameObject), nameof(GameObject.ToggleActivatedAbility));
        private static readonly MethodInfo Refreshed = AccessTools.DeclaredMethod(typeof(RefreshAllCooldownsOnEat),
            nameof(RefreshAllCooldownsOnEat.FireEvent), new[] { typeof(Event) });
        private static IEnumerable<MethodBase> TargetMethods() => new[] { Toggle, Refreshed };

        private static string AbilityMessage(string original, ActivatedAbilityEntry ability, string key)
            => AbilityStatusText.Text(key)?.StartReplace().SetArgument("ability", AbilityStatusText.AbilityName(ability),
                Silent: true).ToString() ?? original;

        private static string Toggled(string original, ActivatedAbilityEntry ability, bool enabled)
            => AbilityMessage(original, ability, enabled ? "Toggle:Enabled" : "Toggle:Disabled");

        private static string AbilityRefreshed(string original, ActivatedAbilityEntry ability)
            => AbilityMessage(original, ability, "Refreshed:Ability");

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            bool toggle = original == Toggle;
            var message = AccessTools.Method(toggle ? typeof(MessageQueue) : typeof(IComponent<GameObject>),
                nameof(MessageQueue.AddPlayerMessage), new[] { typeof(string), typeof(string), typeof(bool) });
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), toggle
                ? new[] { typeof(string[]) } : new[] { typeof(string), typeof(string), typeof(string) });
            string prefix = toggle ? "You toggle " : "You suddenly feel ready to use ";
            int offset = toggle ? 21 : 4;
            int[] matches = Enumerable.Range(offset, code.Count - offset - 3).Where(i => code[i].Calls(concat)
                && code[i + 1].opcode == OpCodes.Ldnull && code[i + 2].opcode == OpCodes.Ldc_I4_1
                && code[i + 3].Calls(message) && code[i - offset].LoadsConstant(prefix)).ToArray();
            var locals = original.GetMethodBody().LocalVariables;
            int entry = toggle ? 0 : 3;
            if (matches.Length != 1 || locals.Count <= entry || locals[entry].LocalType != typeof(ActivatedAbilityEntry)
                || (toggle && (locals.Count < 2 || locals[1].LocalType != typeof(bool))))
                return code;

            int display = matches[0] + 1;
            if (toggle)
                code.InsertRange(display, new[] { new CodeInstruction(OpCodes.Ldloc_0), new CodeInstruction(OpCodes.Ldloc_1),
                    CodeInstruction.Call(typeof(AbilityLogPatch), nameof(Toggled)) });
            else
                code.InsertRange(display, new[] { new CodeInstruction(OpCodes.Ldloc_3),
                    CodeInstruction.Call(typeof(AbilityLogPatch), nameof(AbilityRefreshed)) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class AbilityCooldownPatch
    {
        private const string Longer = "\nCooldown increased by {0} due to {1}.";
        private const string Shorter = "\nCooldown reduced by {0} due to {1}.";
        private const string LongerPercent = "\nCooldown increased by {0}% due to {1}.";
        private const string ShorterPercent = "\nCooldown reduced by {0}% due to {1}.";
        private const string MinimumPrefix = "\nCooldown cannot be reduced below ";
        private const string MinimumSuffix = " rounds.";

        private static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.Method(typeof(StatCollector), nameof(StatCollector.CollectCooldownTurns),
                new[] { typeof(ActivatedAbilityEntry), typeof(int), typeof(int), typeof(bool) }),
            AccessTools.Method(typeof(StatCollector), nameof(StatCollector.CollectCooldownTurns),
                new[] { typeof(ActivatedAbilityEntry), typeof(string) }),
        };

        private static string Key(string source) => source switch
        {
            Longer => "Longer",
            Shorter => "Shorter",
            LongerPercent => "LongerPercent",
            ShorterPercent => "ShorterPercent",
            _ => null,
        };

        private static string Format(string source, object amount, object reason)
        {
            string key = Key(source);
            string template = key == null ? null : AbilityStatusText.Text("Cooldown:" + key);
            return template?.StartReplace().SetArgument("amount", amount, Silent: true)
                .SetArgument("reason", reason is string name ? NativeParameterReplacers.StripRoundMarks(name) : reason ?? "", Silent: true)
                .ToString() ?? string.Format(source, amount, reason);
        }

        private static string Minimum(string previous, string prefix, string amount, string suffix)
        {
            string template = AbilityStatusText.Text("Cooldown:Minimum");
            return template == null ? string.Concat(previous, prefix, amount, suffix)
                : previous + template.StartReplace().SetArgument("amount", amount, Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var format = AccessTools.Method(typeof(string), nameof(string.Format),
                new[] { typeof(string), typeof(object), typeof(object) });
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var concatMinimum = AccessTools.Method(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            var postfix = AccessTools.Field(typeof(StatCollector), nameof(StatCollector.postfix));
            for (int i = 4; i < code.Count - 2; i++)
            {
                if (code[i].Calls(format) && code[i + 1].Calls(concat) && code[i + 2].StoresField(postfix)
                    && Enumerable.Range(Math.Max(1, i - 9), Math.Min(i - 1, 9)).Any(j => code[j].opcode == OpCodes.Ldstr
                        && Key(code[j].operand as string) != null && code[j - 1].LoadsField(postfix)))
                    code[i].operand = AccessTools.Method(typeof(AbilityCooldownPatch), nameof(Format));
                else if (code[i].Calls(concatMinimum) && code[i + 1].StoresField(postfix) && code[i - 4].LoadsField(postfix)
                    && code[i - 3].LoadsConstant(MinimumPrefix) && code[i - 1].LoadsConstant(MinimumSuffix))
                    code[i].operand = AccessTools.Method(typeof(AbilityCooldownPatch), nameof(Minimum));
            }
            return code;
        }
    }
}
