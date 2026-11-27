namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using HarmonyLib;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Parts.Mutation;
    using XRL.World.Parts.Skill;

    internal static class JumpAbilityIdentity
    {
        private sealed class EventName
        {
            internal string Identity;
            internal string Display;
        }

        private sealed class Capture { internal string Identity; }

        private static readonly ConditionalWeakTable<GetJumpingBehaviorEvent, EventName> Names = new();
        [ThreadStatic] private static Capture pending;

        internal static void SetDefault(GetJumpingBehaviorEvent e, string display) => SetName(e, display, "Jump");
        internal static void SetRocket(GetJumpingBehaviorEvent e, string display) => SetName(e, display, "Rocket Jump");
        internal static void Clear(GetJumpingBehaviorEvent e) => Names.Remove(e);

        private static void SetName(GetJumpingBehaviorEvent e, string display, string identity)
        {
            e.AbilityName = display;
            var name = Names.GetOrCreateValue(e);
            name.Display = display;
            name.Identity = identity;
        }

        // A legacy provider can still override the current jump by writing only AbilityName.
        internal static string Read(GetJumpingBehaviorEvent e)
            => Names.TryGetValue(e, out var name) && e.AbilityName == name.Display ? name.Identity : e.AbilityName;

        internal static bool Dispatch(GameObject actor, GetJumpingBehaviorEvent e)
        {
            var capture = pending;
            if (capture == null)
                return actor.HandleEvent(e);

            pending = null;
            try
            {
                bool result = actor.HandleEvent(e);
                capture.Identity = Read(e);
                return result;
            }
            finally { pending = capture; }
        }

        internal static string Retrieve(GameObject actor, out int range, out string display)
        {
            var previous = pending;
            var capture = new Capture();
            pending = capture;
            try
            {
                GetJumpingBehaviorEvent.Retrieve(actor, out range, out _, out display, out _, out _, out _);
                return capture.Identity ?? display;
            }
            finally { pending = previous; }
        }
    }

    [HarmonyPatch(typeof(GetJumpingBehaviorEvent), nameof(GetJumpingBehaviorEvent.Reset))]
    internal static class JumpEventResetPatch
    {
        private static void Postfix(GetJumpingBehaviorEvent __instance) => JumpAbilityIdentity.Clear(__instance);
    }

    [HarmonyPatch]
    internal static class JumpEventNamePatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(GetJumpingBehaviorEvent), nameof(GetJumpingBehaviorEvent.Retrieve)),
            AccessTools.DeclaredMethod(typeof(RocketSkates), nameof(RocketSkates.HandleEvent), new[] { typeof(GetJumpingBehaviorEvent) }),
            AccessTools.DeclaredMethod(typeof(Wings), nameof(Wings.HandleEvent), new[] { typeof(GetJumpingBehaviorEvent) }),
        };

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var label = AccessTools.DeclaredField(typeof(GetJumpingBehaviorEvent), nameof(GetJumpingBehaviorEvent.AbilityName));
            var host = typeof(JumpAbilityIdentity);
            bool retrieve = original.DeclaringType == typeof(GetJumpingBehaviorEvent);
            bool wings = original.DeclaringType == typeof(Wings);
            int[] sites = Enumerable.Range(0, code.Count).Where(i => wings ? code[i].LoadsField(label) : code[i].StoresField(label)).ToArray();
            if (sites.Length != 1)
                return code;
            int site = sites[0];
            if (wings && (site + 1 >= code.Count || !code[site + 1].LoadsConstant("Jump")))
                return code;
            if (retrieve)
            {
                var dispatch = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.HandleEvent), new[] { typeof(MinEvent) });
                int[] outlets = Enumerable.Range(site + 1, code.Count - site - 1).Where(i => code[i].Calls(dispatch)).ToArray();
                if (outlets.Length != 1)
                    return code;
                code[outlets[0]].opcode = OpCodes.Call;
                code[outlets[0]].operand = AccessTools.DeclaredMethod(host, nameof(JumpAbilityIdentity.Dispatch));
            }
            code[site].opcode = OpCodes.Call;
            code[site].operand = AccessTools.DeclaredMethod(host,
                wings ? nameof(JumpAbilityIdentity.Read) : retrieve ? nameof(JumpAbilityIdentity.SetDefault) : nameof(JumpAbilityIdentity.SetRocket));
            return code;
        }
    }

    [HarmonyPatch(typeof(Acrobatics_Jump), nameof(Acrobatics_Jump.SyncAbility), new[] { typeof(bool) })]
    internal static class JumpAbilitySyncPatch
    {
        private sealed class Active { internal string Identity; }

        private static readonly ConditionalWeakTable<Acrobatics_Jump, Active> Identities = new();

        private static bool Prefix(Acrobatics_Jump __instance, bool Silent)
        {
            var skill = __instance;
            string identity = JumpAbilityIdentity.Retrieve(skill.ParentObject, out int modifier, out string display);
            int range = skill.GetBaseRange() + modifier;
            bool legacyNameChanged = false;
            if (!Identities.TryGetValue(skill, out var active))
            {
                legacyNameChanged = skill.ActiveAbilityName != display;
                active = Identities.GetOrCreateValue(skill);
                active.Identity = legacyNameChanged ? skill.ActiveAbilityName : identity;
            }
            bool sameAbility = !legacyNameChanged && active.Identity == identity;
            if (skill.ActivatedAbilityID == Guid.Empty || !sameAbility || range != skill.ActiveRange)
            {
                skill.RemoveMyActivatedAbility(ref skill.ActivatedAbilityID);
                skill.ActiveAbilityName = display;
                active.Identity = identity;
                skill.ActiveRange = range;
                if (!string.IsNullOrEmpty(display))
                    skill.ActivatedAbilityID = skill.AddMyActivatedAbility(display, Acrobatics_Jump.COMMAND_NAME, "Skills",
                        null, TextConstants.GetGlyph("UpDownLine").Glyph, Silent: Silent || sameAbility);
            }
            else if (skill.ActiveAbilityName != display)
            {
                skill.ActiveAbilityName = display;
                skill.SetMyActivatedAbilityDisplayName(skill.ActivatedAbilityID, display);
            }
            return false;
        }
    }
}
