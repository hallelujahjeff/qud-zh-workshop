namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Effects;
    using XRL.World.Parts;
    using XRL.World.Text;

    [HarmonyPatch(typeof(Enclosing), nameof(Enclosing.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class EnclosureRuleDisplayPatch
    {
        private const string Rules = "QudL10n.ItemEquipment.Enclosure";
        private const string Enter = "QudL10n.LOC-007807";
        private const string EnterStat = "Entering may not succeed, and is a task dependent on ";
        private const string ExitStat = "Exiting may not succeed, and is a task dependent on ";
        private const string LiquidPrefix = "Must be completely filled with ";
        private const string LiquidSuffix = " to be fully functional.";
        private const string ArmorSuffix = " AV to occupant.";
        private const string DodgeSuffix = " DV to occupant.";

        private static string Present(string raw)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(raw))
                return raw;
            if (raw.StartsWith(EnterStat, StringComparison.Ordinal) && raw.EndsWith(".", StringComparison.Ordinal))
                return Render(Enter, EnterStat + "=stat.exactStatKeyDisplay=.", "stat", Attribute(raw[EnterStat.Length..^1]));
            if (raw.StartsWith(ExitStat, StringComparison.Ordinal) && raw.EndsWith(".", StringComparison.Ordinal))
                return Render(Rules, "ExitSaveStat", "stat", Attribute(raw[ExitStat.Length..^1]));
            if (raw.StartsWith(LiquidPrefix, StringComparison.Ordinal) && raw.EndsWith(LiquidSuffix, StringComparison.Ordinal))
            {
                string id = raw[LiquidPrefix.Length..^LiquidSuffix.Length];
                return Render(Rules, "RequiredLiquid", "liquid", LiquidVolume.GetLiquid(id)?.GetName() ?? id);
            }
            if (raw.EndsWith(ArmorSuffix, StringComparison.Ordinal))
                return Render(Rules, "OccupantArmor", "bonus", raw[..^ArmorSuffix.Length]);
            if (raw.EndsWith(DodgeSuffix, StringComparison.Ordinal))
                return Render(Rules, "OccupantDodge", "bonus", raw[..^DodgeSuffix.Length]);
            if (raw is "ExitSaveStat" or "RequiredLiquid" or "OccupantArmor" or "OccupantDodge")
                return raw;
            return Strings.TryGetString(raw == "Entering may not succeed." ? Enter : Rules, raw, out string text) ? text : raw;

            string Render(string scope, string key, string parameter, string value)
                => CharacterSheetText.Frame(scope, key, (parameter, value)) ?? raw;
        }

        private static string Attribute(string stat) => CharacterSheetText.StatName(stat) ?? stat;

        private static TextBuilder Rule(TextBuilder builder, string text) => builder.AppendRules(Present(text));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var append = AccessTools.Method(typeof(XRL.Extensions), nameof(XRL.Extensions.AppendRules),
                new[] { typeof(TextBuilder), typeof(string) });
            var rule = AccessTools.Method(typeof(EnclosureRuleDisplayPatch), nameof(Rule));
            foreach (var op in instructions)
            {
                if (op.Calls(append))
                    op.operand = rule;
                yield return op;
            }
        }
    }

    [HarmonyPatch]
    internal static class EnclosureDamageSourcePatch
    {
        private const string Stock = "from %O!";
        internal const string Scope = "QudL10n.RightPanelLog.LOC-013317";
        internal static readonly string Message = new string(Stock.ToCharArray());

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(Enclosing), nameof(Enclosing.PerformDamage));
            yield return AccessTools.DeclaredMethod(typeof(Engulfing), nameof(Engulfing.PerformDamage));
        }

        private static string Source() => QuestText.IsChinese ? Message : Stock;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var source = AccessTools.Method(typeof(EnclosureDamageSourcePatch), nameof(Source));
            foreach (var op in instructions)
            {
                if (op.LoadsConstant(Stock))
                {
                    op.opcode = OpCodes.Call;
                    op.operand = source;
                }
                yield return op;
            }
        }
    }

    [HarmonyPatch(typeof(Sitting), nameof(Sitting.HandleEvent), new[] { typeof(EndTurnEvent) })]
    internal static class SittingDamageSourcePatch
    {
        private const string Stock = "from %O!";
        internal const string WithoutSeat = "from sitting!";
        internal const string Scope = "QudL10n.RightPanelLog.LOC-013214";
        internal static readonly string WithSeat = new string(Stock.ToCharArray());

        private static string Source() => QuestText.IsChinese ? WithSeat : Stock;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var source = AccessTools.Method(typeof(SittingDamageSourcePatch), nameof(Source));
            foreach (var op in instructions)
            {
                if (op.LoadsConstant(Stock))
                {
                    op.opcode = OpCodes.Call;
                    op.operand = source;
                }
                yield return op;
            }
        }
    }
}
