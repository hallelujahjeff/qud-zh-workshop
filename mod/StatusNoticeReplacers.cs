namespace HallelujahJeff.QudZhWorkshopProbe
{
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
            return Text("Explore:" + cause) ?? cause;
        }

        [VariablePostProcessor(new[] { "reviewZhExploreStamp" })]
        public static string ExploreStamp(VariableContext context)
            => Text("Explore:" + context.Value.ToString()) == null ? "" : "〔第2轮〕";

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
                return AbilityStatusText.LocalizeEffectName(effect, state);
            }

            string fallback = definite ? "the effect" : "a mental state";
            return Text("Effect:" + fallback) ?? fallback;
        }
    }
}
