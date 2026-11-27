namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Anatomy;
    using XRL.World.Parts;
    using XRL.World.Parts.Mutation;
    using XRL.World.Text;
    using XRL.World.Text.Delegates;

    [HarmonyPatch(typeof(CannotBeInfluenced), nameof(CannotBeInfluenced.FireEvent))]
    internal static class InfluenceRefusalArchivePatch
    {
        private static string Display(string raw)
            => ClassicInterfaceText.Find("QudNativeReview CannotBeInfluenced Messages", raw) ?? raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var setter = AccessTools.DeclaredMethod(typeof(Event), nameof(Event.SetParameter),
                new[] { typeof(string), typeof(string) });
            var sites = Enumerable.Range(2, Math.Max(0, code.Count - 2)).Where(i =>
                code[i - 2].LoadsConstant("Message") && code[i - 1].IsLdloc() && code[i].Calls(setter)).ToArray();
            if (sites.Length == 2 && sites.All(i => code[i].labels.Count == 0 && code[i].blocks.Count == 0))
                foreach (int site in sites.Reverse())
                    code.Insert(site, CodeInstruction.Call(typeof(InfluenceRefusalArchivePatch), nameof(Display)));
            return code;
        }
    }

    [HarmonyPatch(typeof(Galvanized), nameof(Galvanized.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class GalvanizedRulesArchivePatch
    {
        private static TextBuilder AppendRules(TextBuilder builder, Action<TextBuilder> original,
            Galvanized part, GetShortDescriptionEvent description)
        {
            string key = part.Inventory
                ? part.Equipment ? "Inventory and equipment immune to rusting" : "Inventory immune to rusting"
                : "Equipment immune to rusting";
            string translated = description.Object == null ? null : ClassicInterfaceText.Find("QudL10n.LOC-008160", key);
            return translated == null ? builder.AppendRules(original) : builder.AppendRules(translated);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.DeclaredMethod(typeof(XRL.Extensions), nameof(XRL.Extensions.AppendRules),
                new[] { typeof(TextBuilder), typeof(Action<TextBuilder>) });
            var callback = AccessTools.DeclaredMethod(typeof(Galvanized), nameof(Galvanized.AppendEffect));
            int site = code.FindIndex(instruction => instruction.Calls(append));
            if (site >= 2 && code.FindLastIndex(instruction => instruction.Calls(append)) == site
                && code[site - 2].opcode == OpCodes.Ldftn && Equals(code[site - 2].operand, callback)
                && code[site - 1].opcode == OpCodes.Newobj && code[site].labels.Count == 0 && code[site].blocks.Count == 0)
            {
                code[site].operand = AccessTools.DeclaredMethod(typeof(GalvanizedRulesArchivePatch), nameof(AppendRules));
                code.Insert(site, new CodeInstruction(OpCodes.Ldarg_1));
                code.Insert(site, new CodeInstruction(OpCodes.Ldarg_0));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(INephalChord), nameof(INephalChord.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class NephalChordHeaderArchivePatch
    {
        private const string Lead = "This creature burns bright in the chord of ";
        private const string Key = Lead + "{{=color=|=sourceName=.}}";

        private static TextBuilder AppendHeader(TextBuilder builder, INephalChord part)
        {
            string source = part.Source;
            string template = ClassicInterfaceText.Find("QudL10n.LOC-007762", Key);
            if (template == null)
                return builder.Append(Lead).Append("{{").AppendLower(source).Append('|').Append(part.SourceName).Append(".}}");

            var nameGetter = AccessTools.PropertyGetter(part.GetType(), nameof(INephalChord.SourceName));
            string name = nameGetter?.DeclaringType == typeof(INephalChord)
                ? GameObjectFactory.Factory.GetBlueprint(source).DisplayName().Strip()
                : part.SourceName;
            using var color = TextBuilder.Get();
            color.AppendLower(source);
            return builder.Append(template.StartReplace().SetArgument("color", color.ToString(), Silent: true)
                .SetArgument("sourceName", name ?? "", Silent: true).ToString());
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            var source = AccessTools.DeclaredPropertyGetter(typeof(INephalChord), nameof(INephalChord.Source));
            var name = AccessTools.DeclaredPropertyGetter(typeof(INephalChord), nameof(INephalChord.SourceName));
            int at = code.FindIndex(op => op.LoadsConstant(Lead));
            const int width = 15;
            if (at < 2 || at + width >= code.Count || code.FindLastIndex(op => op.LoadsConstant(Lead)) != at
                || !code[at - 2].LoadsConstant("\n{{rules|") || !code[at - 1].Calls(append) || !code[at + 1].Calls(append)
                || !code[at + 2].LoadsConstant("{{") || !code[at + 5].Calls(source) || !code[at + 11].Calls(name)
                || !code[at + 13].LoadsConstant(".}}") || !code[at + 14].Calls(append)
                || code.GetRange(at, width).Any(op => op.labels.Count != 0 || op.blocks.Count != 0))
                return code;
            code.RemoveRange(at, width);
            code.Insert(at, CodeInstruction.Call(typeof(NephalChordHeaderArchivePatch), nameof(AppendHeader)));
            code.Insert(at, new CodeInstruction(OpCodes.Ldarg_0));
            return code;
        }
    }

    [HarmonyPatch(typeof(Gigantism), nameof(Gigantism.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class GigantismInspectionArchivePatch
    {
        private const string Tail = " unusually large.";

        private static string Display(string raw, Gigantism gigantism)
            => ClassicInterfaceText.Find("QudL10n.LOC-008142", "=object.exactCapitalItIs=" + Tail) is string template
                ? template.StartReplace().SetArgument("object", gigantism.ParentObject, Silent: true).ToString() : raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var sites = Enumerable.Range(1, code.Count - 1)
                .Where(i => code[i - 1].LoadsConstant(Tail) && code[i].Calls(concat)).ToArray();
            if (sites.Length == 1)
            {
                code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(GigantismInspectionArchivePatch), nameof(Display)));
                code.Insert(sites[0] + 1, CodeInstruction.LoadArgument(0));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(BodyPartReplacers), nameof(BodyPartReplacers.Name), new[] { typeof(VariableContext), typeof(BodyPart) })]
    internal static class BodyPartNameArchivePatch
    {
        private static bool Prefix(VariableContext Context, BodyPart Part)
        {
            if (!QuestText.IsChinese || !Context.HasParameter("reviewZh")
                || !NativeParameterReplacers.DescribePart(Part.Name, concise: true, out string name))
                return true;

            Context.Value.Append(name);
            if (Context.Capitalize)
                Context.Value.InitUpper();
            else
                Context.Value.InitLower();
            return false;
        }
    }

    [HarmonyPatch(typeof(MultiHorns), nameof(MultiHorns.ChangeLevel))]
    internal static class MultiHornsEquipmentArchivePatch
    {
        private const string CreatedName = "QudL10nMultiHornsRaw";
        private const string Blueprint = "Horns Single";

        internal static void Remember(GameObject item)
        {
            if (item.Blueprint == Blueprint && item.Render?.DisplayName is "horn" or "little horn" or "horns" or "antlers")
                item.SetStringProperty(CreatedName, item.Render.DisplayName);
        }

        internal static string Present(GameObject item, string raw)
            => item.Blueprint == Blueprint && item.GetStringProperty(CreatedName) == raw
                && item.GetIntProperty("Renamed") == 0 && !item.GetHasProperName(AsIfKnown: true)
                ? ClassicInterfaceText.Find("QudL10n.LOC-000261 equipment", raw) : null;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var render = AccessTools.DeclaredField(typeof(GameObject), nameof(GameObject.Render));
            var name = AccessTools.DeclaredField(typeof(Render), nameof(Render.DisplayName));
            var horns = AccessTools.DeclaredField(typeof(MultiHorns), nameof(MultiHorns.HornsName));
            var sites = Enumerable.Range(4, code.Count - 4).Where(i => code[i].StoresField(name)
                && code[i - 1].LoadsField(horns) && code[i - 2].IsLdarg(0)
                && code[i - 3].LoadsField(render) && code[i - 4].IsLdloc()).ToArray();
            if (sites.Length == 1)
            {
                int site = sites[0];
                code.Insert(site + 1, CodeInstruction.Call(typeof(MultiHornsEquipmentArchivePatch), nameof(Remember)));
                code.Insert(site + 1, new CodeInstruction(code[site - 4].opcode, code[site - 4].operand));
            }
            return code;
        }
    }
}
