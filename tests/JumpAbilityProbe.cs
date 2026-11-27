using System;
using System.IO;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using Newtonsoft.Json;
using XRL;
using XRL.Language;
using XRL.World;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;
using XRL.World.Parts.Skill;

internal static partial class QuestPreviewProbe
{
    private sealed class JumpFixture
    {
        internal GameObject Actor;
        internal Wings Wings;
        internal RocketSkates Skates;
        internal bool UseWings = true;
        internal bool UseSkates;
        internal string AuthoredName;
        internal string DefaultDisplay;
        internal bool ReadOtherActor;
        internal GameObject OtherActor;
        internal int Dispatches;
        internal string Identity;
    }

    private static JumpFixture jumpFixture;

    private static bool FixtureJumpPartReady(IActivePart __instance, ref bool __result)
    {
        if (__instance != jumpFixture.Skates)
            return true;
        __result = true;
        return false;
    }

    private static bool FixtureJumpPartSubject(IActivePart __instance, GameObject Object, ref bool __result)
    {
        if (__instance != jumpFixture.Skates)
            return true;
        __result = Object == jumpFixture.Actor;
        return false;
    }

    private static bool FixtureJumpName(string Context, string ID, ref string __result)
    {
        if (Context != "GetJumpingBehaviorEvent - Default AbilityName" || ID != "Jump" || jumpFixture.DefaultDisplay == null)
            return true;
        __result = jumpFixture.DefaultDisplay;
        return false;
    }

    private static bool DispatchFixtureJump(GameObject __instance, MinEvent E, ref bool __result)
    {
        if (__instance != jumpFixture.Actor || E is not GetJumpingBehaviorEvent jump)
            return true;
        jumpFixture.Dispatches++;
        if (jumpFixture.UseSkates)
            jumpFixture.Skates.HandleEvent(jump);
        if (jumpFixture.AuthoredName != null)
            jump.AbilityName = jumpFixture.AuthoredName;
        if (jumpFixture.UseWings)
            jumpFixture.Wings.HandleEvent(jump);
        jumpFixture.Identity = JumpAbilityIdentity.Read(jump);
        if (jumpFixture.ReadOtherActor)
            GetJumpingBehaviorEvent.Retrieve(jumpFixture.OtherActor, out _, out _, out _, out _, out _, out _);
        __result = true;
        return false;
    }

    private static void VerifyArchivedJumpNames(bool chinese, string directory, XRLGame game)
    {
        var fixture = new Harmony("qudzh.verify.jump.ability");
        void Hook(System.Reflection.MethodBase method, string name) => fixture.Patch(method,
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), name) { priority = Priority.First });
        var prior = game.Player._Body;
        string priorPopup = lastPopup;
        var actor = CookbookObject("Jump ability fixture", "jumper");
        actor.SetIntProperty("HasAccessAbilities", 3);
        actor.AddPart(new ActivatedAbilities { _ParentObject = actor }, DoRegistration: false);
        Guid flight = actor.Abilities.AddAbility("Fixture flight", "FixtureFlight", "Skills", Silent: true);
        var wings = new Wings { ParentObject = actor, FlightActivatedAbilityID = flight };
        var skates = new RocketSkates { ParentObject = CookbookObject("Rocket skates fixture", "skates") };
        var skill = new Acrobatics_Jump { ParentObject = actor };
        jumpFixture = new JumpFixture { Actor = actor, Wings = wings, Skates = skates, OtherActor = CookbookObject("Nested jump fixture", "other") };
        string basic = chinese ? "跳跃" : "Jump";
        string rocket = chinese ? "火箭跳" : "Rocket Jump";
        using var output = new StreamWriter(Path.Combine(directory, "harmony-archived-jump-ability-" + (chinese ? "zh" : "en") + ".jsonl"));
        void Record(string test, string shown, string identity) => output.WriteLine(JsonConvert.SerializeObject(new { test, shown, identity }));
        bool addedGlyph = TextConstants.Glyphs.TryAdd("UpDownLine", new TextConstants.GlyphData { Name = "UpDownLine", Glyph = "↨", Color = "y" });
        try
        {
            game.Player._Body = actor;
            Hook(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.IsReady)), nameof(FixtureJumpPartReady));
            Hook(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.IsObjectActivePartSubject)), nameof(FixtureJumpPartSubject));
            Hook(AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._S), new[] { typeof(string), typeof(string) }), nameof(FixtureJumpName));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.HandleEvent), new[] { typeof(MinEvent) }), nameof(DispatchFixtureJump));

            void Behavior(string test, string display, string identity, string verb, string provider, int offset, int min, bool overCreatures)
            {
                int before = jumpFixture.Dispatches;
                GetJumpingBehaviorEvent.Retrieve(actor, out int range, out int minimum, out string shown, out string actualVerb,
                    out string actualProvider, out bool actualCanCross);
                Check(shown == display && jumpFixture.Identity == identity && actualVerb == verb && actualProvider == provider
                    && range == offset && minimum == min && actualCanCross == overCreatures && jumpFixture.Dispatches == before + 1,
                    "The native jump event changed its label, provider, range or creature guard: " + test + " / " + shown);
                Record(test, shown, identity);
            }
            string basicVerb = chinese ? "跳跃" : "jump";
            string rocketVerb = chinese ? "火箭跳" : "rocket jump";
            Behavior("wings", basic, "Jump", basicVerb, "Acrobatics_Jump", 0, 2, true);
            actor.Effects.Add(new Grounded());
            Behavior("grounded", basic, "Jump", basicVerb, "Acrobatics_Jump", 0, 2, false);
            actor.Effects.Clear();
            jumpFixture.UseWings = false;
            Behavior("basic", basic, "Jump", basicVerb, "Acrobatics_Jump", 0, 2, false);
            jumpFixture.UseWings = true;

            skill.SyncAbility(Silent: true);
            Guid first = skill.ActivatedAbilityID;
            var original = actor.GetActivatedAbility(first);
            Check(original?.DisplayName == basic && original.Command == Acrobatics_Jump.COMMAND_NAME && original.Icon == "↨" && skill.ActiveRange == 2,
                "The original jump was not registered under its normal command and range.");
            original.SetScaledCooldown(40);
            jumpFixture.DefaultDisplay = chinese ? "腾跃" : "Leap display";
            jumpFixture.ReadOtherActor = true;
            lastPopup = null;
            skill.SyncAbility();
            Check(skill.ActivatedAbilityID == first && actor.GetActivatedAbility(first) == original && original.Cooldown == 40
                && skill.ActiveAbilityName == jumpFixture.DefaultDisplay && original.DisplayName == jumpFixture.DefaultDisplay
                && lastPopup == null && original.Command == Acrobatics_Jump.COMMAND_NAME,
                "A title-only resource change recreated the ability or reset its cooldown or command.");
            Record("updated-display", original.DisplayName, jumpFixture.Identity);
            jumpFixture.DefaultDisplay = null;
            jumpFixture.ReadOtherActor = false;

            jumpFixture.UseSkates = true;
            Behavior("rocket", rocket, "Rocket Jump", rocketVerb, "RocketSkates", 4, 3, true);
            skill.SyncAbility(Silent: true);
            Guid rocketId = skill.ActivatedAbilityID;
            Check(rocketId != Guid.Empty && rocketId != first && actor.GetActivatedAbility(first) == null
                && actor.GetActivatedAbility(rocketId)?.DisplayName == rocket && skill.ActiveRange == 6,
                "Equipping rocket skates did not recreate the jump with its original range and display.");
            jumpFixture.UseSkates = false;
            skill.SyncAbility(Silent: true);
            Guid returned = skill.ActivatedAbilityID;
            Check(returned != Guid.Empty && returned != rocketId && actor.GetActivatedAbility(rocketId) == null
                && actor.GetActivatedAbility(returned)?.DisplayName == basic && skill.ActiveRange == 2,
                "Taking off rocket skates did not restore the stock jump.");
            Record("removed-skates", skill.ActiveAbilityName, jumpFixture.Identity);

            jumpFixture.AuthoredName = "{{C|private hop}}";
            Behavior("authored", jumpFixture.AuthoredName, jumpFixture.AuthoredName, basicVerb, "Acrobatics_Jump", 0, 2, false);
            skill.SyncAbility(Silent: true);
            Check(skill.ActivatedAbilityID != returned && actor.GetActivatedAbility(returned) == null
                && actor.GetActivatedAbility(skill.ActivatedAbilityID)?.DisplayName == jumpFixture.AuthoredName,
                "A legacy provider's explicit text lost its distinct ability or color.");
            var pooled = new GetJumpingBehaviorEvent();
            JumpAbilityIdentity.SetRocket(pooled, rocket + " fixture");
            pooled.Reset();
            pooled.AbilityName = rocket + " fixture";
            Check(JumpAbilityIdentity.Read(pooled) == pooled.AbilityName && pooled.ProviderKey == null && pooled.Priority == 0,
                "A recycled event retained its former rocket identity or provider state.");
            Record("pooled-reset", pooled.AbilityName, pooled.AbilityName);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            game.Player._Body = prior;
            if (addedGlyph)
                TextConstants.Glyphs.Remove("UpDownLine");
            jumpFixture = null;
            lastPopup = priorPopup;
        }
        Console.WriteLine("Archived jump names: default, rocket skates, wings and grounded, title refresh, authored identity and recycled events.");
    }
}
