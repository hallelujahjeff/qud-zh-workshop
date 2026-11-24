namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;

    [HasVariableReplacer(Lang = "zh")]
    public static class StatusNoticeReplacers
    {
        private const string Scope = "HallelujahJeff.QudZh.StatusNotices";

        private static string Text(string key)
            => Strings.TryGetString(Scope, Scope + ":" + key, out string value) ? value : null;

        [VariablePostProcessor(new[] { "reviewZhExploreReason" })]
        public static string ExploreReason(VariableContext context)
        {
            string cause = context.Value.ToString();
            if (cause.EndsWith(CombatNoticeText.Mark, StringComparison.Ordinal))
                return cause[..^CombatNoticeText.Mark.Length];
            return Text("Explore:" + cause) ?? cause;
        }

        [VariablePostProcessor(new[] { "reviewZhExploreStamp" })]
        public static string ExploreStamp(VariableContext context)
        {
            string cause = context.Value.ToString();
            return cause.EndsWith(CombatNoticeText.Mark, StringComparison.Ordinal) || Text("Explore:" + cause) != null
                ? CombatNoticeText.Mark : "";
        }

        [VariableReplacer(new[] { "reviewZhEffectCause" })]
        public static string EffectCause(VariableContext context, Effect effect, bool definite = true)
        {
            string state = effect.GetStateDescription();
            if (!string.IsNullOrEmpty(state))
            {
                var kind = effect.GetType();
                if (kind.Assembly == typeof(Effect).Assembly
                    && AbilityStatusText.Match("EffectCause", kind.FullName, state) is string phrase)
                    return phrase;
                string translated = AbilityStatusText.LocalizeEffectName(effect, state);
                return translated == state ? state : NativeParameterReplacers.StripRoundMarks(translated);
            }

            string fallback = definite ? "the effect" : "a mental state";
            return Text("Effect:" + fallback) ?? fallback;
        }
    }
}
