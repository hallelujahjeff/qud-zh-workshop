namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using HarmonyLib;
    using XRL;
    using XRL.Blueprints;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Parts.Mutation;
    using XRL.World.Text;

    [HarmonyPatch(typeof(Physics), nameof(Physics.Read), typeof(GameObject), typeof(SerializationReader))]
    internal static class PhysicsReadDamageCausePatch
    {
        private static void Prefix(Physics __instance) => DamageDeathText.Forget(__instance);
    }

    [HarmonyPatch(typeof(Physics), nameof(Physics.Reset))]
    internal static class PhysicsResetDamageCausePatch
    {
        private static void Postfix(Physics __instance) => DamageDeathText.Forget(__instance);
    }

    [HarmonyPatch(typeof(Physics), nameof(Physics.ProcessTakeDamage))]
    internal static class DamageDeathText
    {
        private const string DisplayScope = "QudL10n.RightPanelLog.DeathReason.LOC-013632";
        private const string JournalScope = "QudL10n.RightPanelLog.DamageDeath.Journal";
        private const string BlueprintScope = "QudNativeReview Death Message";
        private const string ExplosionScope = "QudL10n.CombatDamage.ExplosionDeath";
        private const string CompanionScope = "QudL10n.RightPanelLog.LOC-000868";
        private const string FallbackScope = "QudL10n.RightPanelLog.DamageDeath.Fallback";
        internal const string SunderTrauma = "from the cumulative trauma of %t mental assault!";
        private const string SunderHeadReason = "Your head was exploded by =object.a.name:withTitles=.";
        private const string SunderBleedReason = "You died from =source|article=.";
        private const string SunderJournalScope = "QudL10n T300-058 DeathJournal sunder:";
        private const string SunderHeadJournal = "On the =day= of =month=, your head was exploded by =captured0=.";
        private const string SunderBleedJournal = "On the =day= of =month=, you died from =captured0=.";
        private static readonly ConditionalWeakTable<Physics, Cause> Causes = new();

        internal static void Forget(Physics physics) => Causes.Remove(physics);

        private sealed class Cause
        {
            internal string Raw;
            internal string DisplayKey;
            internal string Kind;
            internal string Source;
            internal string TypedFrame;
            internal GameObject Origin;
            internal GameObject Responsible;
            internal bool Illusion;
            internal bool Accidental;
            internal bool Reflected;
            internal bool Attached;
            internal bool UseDisplayForJournal;
            internal string Display;
            internal string JournalFrame;
            internal string JournalSource;
        }

        private static bool CanDisplay(GameObject victim) => QuestText.IsChinese
            && (victim.IsPlayer() || The.Player is GameObject player && victim.Brain?.PartyLeader == player && !victim.IsTrifling);

        private static void Clear(Physics physics)
        {
            if (CanDisplay(physics.ParentObject))
                Causes.Remove(physics);
        }

        private static void BeginDamageDisplay(Physics physics, Event request)
        {
            if (!CanDisplay(physics.ParentObject))
                return;
            Causes.Remove(physics);
            string raw = request.GetStringParameter("DeathReason");
            if (SunderCause(physics.ParentObject, request, raw) is Cause sunder)
            {
                Causes.Add(physics, sunder);
                return;
            }
            if (SlamImpactNoticePatch.Death(physics.ParentObject, request.GetStringParameter("Message"), raw) is string slam)
            {
                Causes.Add(physics, new Cause { Raw = raw, Display = slam, UseDisplayForJournal = true });
                return;
            }
            if (request.GetStringParameter("Message") != "from %t explosion!"
                || request.GetParameter<Damage>("Damage") is not Damage damage || damage.Blueprint != null
                || !damage.HasAttribute("Explosion"))
                return;
            var victim = physics.ParentObject;
            var origin = request.GetGameObjectParameter("Source");
            var owner = request.GetGameObjectParameter("Owner");
            bool hasOwner = owner != null && owner != origin;
            string key;
            if (origin == victim && hasOwner && raw?.StartsWith("You exploded caused by ", StringComparison.Ordinal) == true)
                key = "ExplodedBy";
            else if (raw?.StartsWith(origin == null ? "You died in an explosion" : "You died in the explosion of ",
                         StringComparison.Ordinal) == true)
                key = (origin == null ? "Unknown" : "Named") + (!hasOwner ? "" : owner == victim ? "Self" : "By");
            else
                return;
            if (!Strings.TryGetString(ExplosionScope, key, out string frame))
                return;
            string ownerName = !hasOwner ? ""
                : victim.IsPlayer() && owner.GetStringProperty("PlayerCopy") == "true" && owner.HasStringProperty("PlayerCopyDescription")
                    ? PlayerCopyReference(victim, owner.GetStringProperty("PlayerCopyDescription"))
                    : NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(owner));
            string display = frame.StartReplace()
                .SetArgument("victim", NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(victim)), Silent: true)
                .SetArgument("owner", ownerName, Silent: true)
                .SetArgument("source", origin == null ? "" : NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(origin)), Silent: true)
                .ToString();
            Causes.Add(physics, new Cause { Raw = raw, Display = display, UseDisplayForJournal = true });
        }

        private static string PlayerCopyReference(GameObject player, string source)
        {
            if (source == "one of your Temporal Fugue clones" && Strings.TryGetString("TemporalFugue Player Copy Description",
                    "one of =player.possessiveAdjective= =context= clones", out string template))
                source = template.StartReplace().SetSubject(player).SetArgument("context", TemporalFugue.FugueCopyDefaultContext).ToString();
            return CombatNoticeText.Reference(source);
        }

        private static Cause SunderCause(GameObject victim, Event request, string raw)
        {
            if (!victim.IsPlayer() || string.IsNullOrEmpty(raw) || request.GetParameter<Damage>("Damage") is not Damage damage
                || damage.Blueprint != null || !damage.HasAttribute("Unavoidable")
                || request.GetGameObjectParameter("Attacker") is not GameObject attacker
                || request.GetGameObjectParameter("Owner") != attacker)
                return null;

            const string headToken = "=object.name:withTitles=";
            string message = request.GetStringParameter("Message");
            if (message == SunderTrauma && damage.HasAttribute("Mental") && damage.HasAttribute("Psionic")
                && request.GetGameObjectParameter("Source") == attacker
                && Strings.TryGetString("SunderMind DeathReason", SunderHeadReason, out string headFrame))
            {
                int start = headFrame.IndexOf(headToken, StringComparison.Ordinal);
                if (start >= 0 && start == headFrame.LastIndexOf(headToken, StringComparison.Ordinal))
                {
                    string end = headFrame[(start + headToken.Length)..];
                    if (raw.Length > start + end.Length && raw.StartsWith(headFrame[..start], StringComparison.Ordinal)
                        && raw.EndsWith(end, StringComparison.Ordinal))
                        return Journal("head-explosion", SunderHeadJournal, raw.Substring(start, raw.Length - start - end.Length));
                }
                return null;
            }

            if (!damage.HasAttribute("Circulatory") || !damage.HasAttribute("Physical")
                || !Strings.TryGetString("SunderMind Nosebleed death reason", SunderBleedReason, out string bleedFrame)
                || !Strings.TryGetString("SunderMind damage message", "from =source|article=.", out string messageFrame)
                || !bleedFrame.Contains("=source=", StringComparison.Ordinal) || !messageFrame.Contains("=source=", StringComparison.Ordinal))
                return null;
            foreach (var (source, kind, scope) in new[] {
                ("nosebleed", "nosebleed", "SunderMind Nosebleed death source"),
                ("processor leak", "processor-leak", "SunderMind Nosebleed death source (for robot)"),
                ("hemorrhage", "hemorrhage", "SunderMind Nosebleed death source"),
            })
                if (Strings.TryGetString(scope, source, out string term) && raw == bleedFrame.Replace("=source=", term)
                    && message == messageFrame.Replace("=source=", term))
                    return Journal(kind, SunderBleedJournal, term);
            return null;

            Cause Journal(string kind, string key, string source)
                => ScopedStringLoadPatch.TryGet(SunderJournalScope + kind, key, out string frame)
                    ? new Cause { Raw = raw, Display = raw, JournalFrame = frame,
                        JournalSource = NativeParameterReplacers.StripRoundMarks(source.Replace('!', '.')) }
                    : null;
        }

        private static (string Kind, string Display) Keys(string verb, string link) => verb switch
        {
            "killed" when link == "by colliding with" => ("collision", "Collision"),
            "killed" => ("killed", "Killed"), "cooked" => ("cooked", "Cooked"),
            "immolated" => ("immolated", "Burned"), "vaporized" => ("vaporized", "Vaporized"),
            "frozen to death" => ("frozen", "Cold"), "electrocuted" => ("electrocuted", "Electric"),
            "dissolved" => ("dissolved", "Acid"), "disintegrated" => ("disintegrated", "Disintegrated"),
            "plasma-burned to death" => ("plasma", "Plasma"), "lased to death" => ("lased", "Laser"),
            "illuminated to death" => ("illuminated", "Light"), "died of poison" => ("poison", "Poison"),
            "bled to death" => ("bleeding", "Bleeding"), "died of asphyxiation" => ("asphyxiation", "Asphyxiation"),
            "failed" => ("metabolic", "Metabolic"), "drained to extinction" => ("drain", "Drain"),
            "psychically extinguished" => ("psionic", "Psionic"), "mentally obliterated" => ("mental", "Mental"),
            "pricked to death" => ("thorns", "Thorns"), "bitten to death" => ("bite", "Bite"),
            _ => default,
        };

        private static void RememberBuiltIn(Physics physics, string verb, string link, GameObject attacker,
            string source, bool illusion, bool accidental, bool reflected)
        {
            if (!CanDisplay(physics.ParentObject))
                return;
            var (kind, display) = Keys(verb, link);
            if (kind == null)
                return;
            bool attached = attacker != null && attacker != physics.ParentObject;
            Causes.Remove(physics);
            Causes.Add(physics, new Cause {
                Raw = physics.LastDeathReason, DisplayKey = display, Kind = kind,
                Source = attached && attacker.IsPlayer() ? "你" : source,
                Illusion = illusion, Accidental = accidental, Reflected = reflected, Attached = attached,
            });
        }

        private static string BuildBlueprint(DeathCategoryBlueprint blueprint, GameObject victim, Event request, Physics physics)
        {
            var builder = blueprint.DeathMessageTemplate(victim, request);
            if (!CanDisplay(victim))
                return builder.ToString();

            Clear(physics);
            var original = (ReplaceBuilder.Core)builder;
            // BuildTemplate selected the branch and resolved its aliases before this call.
            var input = original.Target.AsSpan();
            string key = input.SequenceEqual(blueprint.DeathMessageWithOrigin.AsSpan()) ? blueprint.DeathMessageWithOrigin
                : input.SequenceEqual(blueprint.DeathMessage.AsSpan()) ? blueprint.DeathMessage : null;
            if (key == null || !Strings.TryGetString(BlueprintScope, key, out string frame))
                return builder.ToString();

            original.TryGetArgument("origin", out object origin);
            original.TryGetArgument("responsible", out object responsible);
            original.TryGetArgument("accidental", out object accidental);
            original.TryGetArgument("reflected", out object reflected);
            string raw = builder.ToString();
            Causes.Remove(physics);
            Causes.Add(physics, new Cause {
                Raw = raw, TypedFrame = frame,
                Origin = origin as GameObject, Responsible = (responsible ?? origin) as GameObject,
                Accidental = accidental is true, Reflected = reflected is true,
            });
            return raw;
        }

        private static Cause Find(GameObject victim, string raw)
            => QuestText.IsChinese && raw != null && victim?.Physics is Physics physics
                && Causes.TryGetValue(physics, out var cause) && ReferenceEquals(cause.Raw, raw)
                && ReferenceEquals(cause.Raw, physics.LastDeathReason) ? cause : null;

        internal static void RememberFallback(string raw, Physics physics, bool self)
        {
            Clear(physics);
            if (!CanDisplay(physics.ParentObject) || !Strings.TryGetString(FallbackScope, self ? "Self" : "Other", out string frame))
                return;
            Causes.Add(physics, new Cause {
                Raw = raw, TypedFrame = frame,
                Responsible = physics.LastDamagedBy, Accidental = physics.LastDamageAccidental,
            });
        }

        private static string RenderDisplay(GameObject victim, Cause cause)
        {
            if (cause.Display != null)
                return cause.Display;
            if (cause.TypedFrame != null)
            {
                return cause.Display = cause.TypedFrame.StartReplace().SetSubject("target", victim)
                    .SetObject("origin", cause.Origin, Silent: true)
                    .SetArgument("responsible", cause.Responsible, Silent: true)
                    .SetArgument("accidental", cause.Accidental).SetArgument("reflected", cause.Reflected).ToString();
            }
            string key = cause.Attached ? cause.DisplayKey + ".Origin" : cause.DisplayKey;
            if (!Strings.TryGetString(DisplayScope, key, out string frame))
                return null;
            string source = "=source|reviewZhReference|reviewZhWithoutMark=".StartReplace()
                .SetArgument("source", cause.Source ?? "").ToString();
            string actor = CombatNoticeText.Actor(victim);
            string body = frame.StartReplace().SetArgument("victim", cause.Illusion ? "自己" : actor, Silent: true)
                .SetArgument("source", source, Silent: true)
                .SetArgument("accidental", cause.Accidental ? "意外" : "", Silent: true)
                .SetArgument("reflected", cause.Reflected ? "（反弹伤害）" : "", Silent: true).ToString();
            if (!cause.Illusion)
                return cause.Display = body;
            return Strings.TryGetString(DisplayScope, "Illusion", out string illusion)
                ? cause.Display = illusion.StartReplace().SetArgument("victim", actor)
                    .SetArgument("body", NativeParameterReplacers.StripRoundMarks(body)).ToString()
                : null;
        }

        internal static string Popup(GameObject player, string raw)
            => Find(player, raw) is Cause cause ? RenderDisplay(player, cause) : null;

        internal static string Companion(GameObject victim, string raw, string thirdPerson, string legacy, string verb, string special)
        {
            if (!QuestText.IsChinese || verb != "died")
                return null;
            string cause = special ?? (!string.IsNullOrEmpty(legacy)
                && ReferenceEquals(thirdPerson, victim.Physics?.LastThirdPersonDeathReason) ? Popup(victim, raw) : null);
            if (cause != null && Strings.TryGetString(CompanionScope, "WithCause", out string detail))
                return detail.StartReplace().SetArgument("cause", NativeParameterReplacers.StripRoundMarks(cause)).ToString();
            return string.IsNullOrEmpty(legacy) && Strings.TryGetString(CompanionScope, "Default", out string frame)
                ? frame.StartReplace().SetArgument("companion", NativeParameterReplacers.StripRoundMarks(victim.BaseDisplayName)).ToString()
                : null;
        }

        internal static string Dated(GameObject victim, string raw)
        {
            if (Find(victim, raw) is not Cause cause)
                return null;
            if (cause.JournalFrame != null)
                return cause.JournalFrame.StartReplace().SetArgument("month", Calendar.GetMonth())
                    .SetArgument("captured0", cause.JournalSource, Silent: true).ToString();
            if (cause.TypedFrame != null || cause.UseDisplayForJournal)
                return DateBody(RenderDisplay(victim, cause));
            string key = cause.Kind + ":"
                + (cause.Illusion ? "1" : "0") + (cause.Accidental ? "1" : "0")
                + (cause.Reflected ? "1" : "0") + (cause.Attached ? "1" : "0");
            return Strings.TryGetString(JournalScope, key, out string frame)
                ? frame.StartReplace().SetArgument("month", Calendar.GetMonth())
                    .SetArgument("sourceName", NativeParameterReplacers.StripRoundMarks(cause.Source), Silent: true).ToString()
                : null;
        }

        internal static string DateBody(string body)
        {
            return body != null && Strings.TryGetString(JournalScope, "Typed", out string frame)
                ? frame.StartReplace().SetArgument("month", Calendar.GetMonth())
                    .SetArgument("body", NativeParameterReplacers.StripRoundMarks(body)).ToString()
                : null;
        }

        internal static string Summary(string source)
        {
            var game = The.Game;
            string raw = game?.DeathReason;
            return game?.Running == false && raw != null && (source == raw || source == raw.Replace("!", "."))
                ? Popup(The.Player, raw) : null;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var locals = original.GetMethodBody().LocalVariables;
            if (locals.Count <= 25 || locals[5].LocalType != typeof(GameObject) || locals[11].LocalType != typeof(string)
                || locals[12].LocalType != typeof(string) || locals[15].LocalType != typeof(bool)
                || locals[16].LocalType != typeof(bool) || locals[17].LocalType != typeof(bool) || locals[25].LocalType != typeof(string))
                return code;
            var reason = AccessTools.Field(typeof(Physics), nameof(Physics.LastDeathReason));
            var category = AccessTools.Field(typeof(Physics), nameof(Physics.LastDeathCategory));
            var blueprint = AccessTools.Method(typeof(DeathCategoryBlueprint), nameof(DeathCategoryBlueprint.DeathMessageTemplate));
            var append = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            var toString = AccessTools.Method(typeof(object), nameof(ToString), Type.EmptyTypes);
            var getProperty = AccessTools.Method(typeof(GameObject), nameof(GameObject.GetStringProperty), new[] { typeof(string), typeof(string) });
            int begin = code.FindIndex(op => op.StoresField(category));
            int[] writes = Enumerable.Range(0, code.Count).Where(i => code[i].StoresField(reason)).ToArray();
            int call = code.FindIndex(op => op.Calls(blueprint));
            int copy = code.FindIndex(op => op.LoadsConstant("PlayerCopyDescription"));
            if (begin < 0 || writes.Length != 3 || begin >= writes[0] || call != writes[2] - 2
                || !code[call + 1].Calls(toString) || copy <= writes[0] || copy + 8 >= writes[1]
                || !code[copy + 5].LoadsConstant("PlayerCopyDescription") || !code[copy + 7].Calls(getProperty)
                || !code[copy + 8].Calls(append) || !code[writes[1] - 1].Calls(toString)
                || new[] { begin + 1, writes[1] + 1, copy + 8, call, call + 1 }.Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i])))
                return code;

            code[call + 1] = CodeInstruction.Call(typeof(DamageDeathText), nameof(BuildBlueprint));
            code[call] = new CodeInstruction(OpCodes.Ldarg_0);
            code.InsertRange(writes[1] + 1, new[] {
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldloc_S, (byte)11),
                new CodeInstruction(OpCodes.Ldloc_S, (byte)12), new CodeInstruction(OpCodes.Ldloc_S, (byte)5),
                new CodeInstruction(OpCodes.Ldloc_S, (byte)25), new CodeInstruction(OpCodes.Ldloc_S, (byte)16),
                new CodeInstruction(OpCodes.Ldloc_S, (byte)15), new CodeInstruction(OpCodes.Ldloc_S, (byte)17),
                CodeInstruction.Call(typeof(DamageDeathText), nameof(RememberBuiltIn)),
            });
            code.InsertRange(copy + 8, new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc_S, (byte)25) });
            code.InsertRange(begin + 1, new[] {
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                CodeInstruction.Call(typeof(DamageDeathText), nameof(BeginDamageDisplay)),
            });
            return code;
        }
    }

    [HarmonyPatch(typeof(Physics), nameof(Physics.CheckHP))]
    internal static class HealthCheckDeathPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var reason = AccessTools.Field(typeof(Physics), nameof(Physics.LastDeathReason));
            int[] writes = Enumerable.Range(0, code.Count - 1).Where(i => code[i].StoresField(reason)).ToArray();
            if (writes.Length != 2 || !Contains(writes[0], "DeathReason Self Kill") || !Contains(writes[1], "DeathReason Killed By")
                || writes.Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i])))
                return code;
            for (int i = writes.Length - 1; i >= 0; i--)
                code.InsertRange(writes[i], new[] {
                    new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(i == 0 ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0),
                    CodeInstruction.Call(typeof(DamageDeathText), nameof(DamageDeathText.RememberFallback)),
                });
            return code;

            bool Contains(int end, string key) => code.Skip(Math.Max(0, end - 32)).Take(Math.Min(end, 32)).Any(op => op.LoadsConstant(key));
        }
    }
}
