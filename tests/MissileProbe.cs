using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ConsoleLib.Console;
using HarmonyLib;
using Qud.UI;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.UI;
using XRL.World;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Skill;
using XRL.World.Text.Delegates;

internal static partial class QuestPreviewProbe
{
    private static Dictionary<GameObject, string> missileNames;

    private static List<GameObject> rifleNoticeWeapons;
    private static List<string> rifleNoticeSounds;
    private static List<bool> rifleNoticeKeyReads;
    private static (GameObject Actor, FireType Type)? rifleNoticeFire;

    private sealed class RifleNoticeBlocked : IPart
    {
        public override bool WantEvent(int ID, int cascade) => ID == PooledEvent<CheckReadyToFireEvent>.ID || base.WantEvent(ID, cascade);
        public override bool HandleEvent(CheckReadyToFireEvent E) => false;
    }

    private static bool RifleNoticeWeapons(ref List<GameObject> __result)
    {
        __result = rifleNoticeWeapons;
        return false;
    }

    private static bool RifleNoticeSound(string Clip)
    {
        Check(lastPopup == null, "The original no-ammo sound did not precede the reload popup.");
        rifleNoticeSounds.Add(Clip);
        return false;
    }

    private static bool RifleNoticeKey(string __0, bool __1, ref string __result)
    {
        Check(__0 == "CmdReload", "The original alternate fire asked for a different key binding: " + __0);
        rifleNoticeKeyReads.Add(__1);
        __result = __1 ? "Shift-R" : "R";
        return false;
    }

    private static bool RifleNoticeCommandKey(VariableContext Context, ref string __result)
    {
        __result = ControlManager.getCommandInputDescription(Context.GetParameter(0), Options.ModernUI, allowAlt: false);
        return false;
    }

    private static bool RifleNoticeFire(GameObject Attacker, GameObject AimedAt, Cell TargetCell, FireType FireType, ref bool __result)
    {
        Check(rifleNoticeFire == null && AimedAt == null && TargetCell == null, "Alternate fire changed the original targeting arguments.");
        rifleNoticeFire = (Attacker, FireType);
        __result = true;
        return false;
    }

    private static void VerifyRifleReloadNotices(bool chinese, string directory)
    {
        var previous = (XRLCore.Core, Options.ModernUI, Gender.Genders, lastPopup, nativeStatusLifecycle);
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.RegisteredEvents = EventRegistry.Get();
        core.Game.Player = new GamePlayer();
        var fixture = new Harmony("hallelujahjeff.qud.zh.rifle-reload-notices");
        var glyphs = (StringMap<TextConstants.GlyphData>)AccessTools.DeclaredField(typeof(TextConstants), "_Glyphs").GetValue(null);
        bool addedPenetration = glyphs.TryAdd("PV", new TextConstants.GlyphData { Name = "PV", Glyph = "→", Color = "c" });
        bool addedDamage = glyphs.TryAdd("Damage", new TextConstants.GlyphData { Name = "Damage", Glyph = "♥", Color = "r" });
        void Hook(MethodBase target, string handler) => fixture.Patch(target,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), handler)));
        GameObject Make(string id, string name)
        {
            var obj = CookbookObject(id, name);
            AccessTools.Field(typeof(GameObjectBlueprint), "_Proper").SetValue(obj.GetBlueprint(), false);
            obj.GenderName = "neuter";
            obj.Physics = new Physics { ParentObject = obj };
            return obj;
        }
        GameObject Weapon(string id, string name, string skill, IPart loader = null)
        {
            var weapon = Make(id, name);
            weapon.SetStringProperty("NoAmmoSound", id);
            weapon.AddPart(new MissileWeapon { ParentObject = weapon, Skill = skill }, DoRegistration: false);
            if (loader != null)
            {
                loader.ParentObject = weapon;
                weapon.AddPart(loader, DoRegistration: false);
            }
            return weapon;
        }
        try
        {
            XRLCore.Core = core;
            nativeStatusLifecycle = true;
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter", _Subjective: "it", _Objective: "it") };
            var player = Make("Rifle notice player", "traveler");
            var npc = Make("Rifle notice NPC", "witness");
            core.Game.Player._Body = player;
            var sound = AccessTools.DeclaredMethod(typeof(SoundManager), nameof(SoundManager.PlaySound), new[] {
                typeof(string), typeof(float), typeof(float), typeof(float), typeof(SoundRequest.SoundEffectType), typeof(float),
            });
            Hook(sound, nameof(RifleNoticeSound));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.GetMissileWeapons)), nameof(RifleNoticeWeapons));
            Hook(AccessTools.DeclaredMethod(typeof(ControlManager), nameof(ControlManager.getCommandInputDescription)), nameof(RifleNoticeKey));
            Hook(AccessTools.DeclaredMethod(typeof(VariableReplacers), nameof(VariableReplacers.CommandKey)), nameof(RifleNoticeCommandKey));
            Hook(AccessTools.DeclaredMethod(typeof(Combat), nameof(Combat.FireMissileWeapon)), nameof(RifleNoticeFire));
            rifleNoticeSounds = new();
            rifleNoticeKeyReads = new();
            var blocked = Weapon("empty-rifle", "rifle", "Rifle", new RifleNoticeBlocked());
            var exhausted = new BioAmmoLoader { Available = 0 };
            var organic = Weapon("bio-bow", chinese ? "{{C|生体弓}}" : "{{C|organic bow}}", "Bow", exhausted);
            var ready = Weapon("ready-rifle", "rifle", "Rifle");
            var wrong = Weapon("wrong-pistol", "pistol", "Pistol");
            Check(!blocked.GetPart<MissileWeapon>().ReadyToFire() && blocked.GetPart<MissileWeapon>().GetNotReadyToFireMessage() == null
                && !organic.GetPart<MissileWeapon>().ReadyToFire() && ready.GetPart<MissileWeapon>().ReadyToFire(),
                "The original rifle fixtures did not enter the intended stock readiness checks.");
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-rifle-reload-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var (command, mode, required) in new[]
            {
                ("CommandSuppressiveFire", FireType.SuppressingFire, "SuppressiveFire"),
                ("CommandWoundingFire", FireType.WoundingFire, "WoundingFire"),
            })
            foreach (var (route, actor, modern, weapons) in new[]
            {
                ("fallback-classic", player, false, new[] { blocked }), ("fallback-modern", player, true, new[] { blocked }),
                ("explicit", player, true, new[] { organic, blocked }), ("wrong-type", player, false, new[] { wrong }),
                ("ready", player, false, new[] { blocked, ready }), ("npc", npc, false, new[] { blocked }),
            })
            {
                Options.ModernUI = modern;
                rifleNoticeWeapons = weapons.ToList();
                rifleNoticeSounds.Clear();
                rifleNoticeKeyReads.Clear();
                rifleNoticeFire = null;
                lastPopup = null;
                stepOutput.Clear();
                BaseSkill part = mode == FireType.SuppressingFire ? new Rifle_SuppressiveFire() : new Rifle_WoundingFire();
                part.ParentObject = actor;
                bool continued = part.FireEvent(Event.New(command));
                bool fallback = route.StartsWith("fallback", StringComparison.Ordinal);
                string key = modern ? "Shift-R" : "R";
                string formatted = lastPopup == null ? null : ColorUtility.StripFormatting(lastPopup);
                string expected = route switch
                {
                    "fallback-classic" or "fallback-modern" => chinese ? "需要重新装填！（" + key + "）" : "You need to reload! (" + key + ")",
                    "explicit" => ColorUtility.StripFormatting(exhausted.ExhaustedMessage),
                    "wrong-type" => ColorUtility.StripFormatting(Strings._T(required + " Weapon Type Fail", "You do not have a bow or rifle equipped!")
                        .SetSubject(player).ToString()),
                    _ => null,
                };
                Check(continued && formatted == expected && (route == "ready" ? rifleNoticeFire == (actor, mode) : rifleNoticeFire == null)
                    && rifleNoticeSounds.SequenceEqual(fallback ? new[] { "empty-rifle" } : route == "explicit" ? new[] { "bio-bow" } : Array.Empty<string>())
                    && (fallback ? rifleNoticeKeyReads.Count > 0 && rifleNoticeKeyReads.All(value => value == modern) : rifleNoticeKeyReads.Count == 0),
                    $"The native rifle refusal or selection changed: {command}/{route}/{formatted}/{string.Join(",", rifleNoticeSounds)}");
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    command, route, mode = mode.ToString(), continued, fired = rifleNoticeFire.HasValue,
                    sounds = rifleNoticeSounds.ToArray(), keyReads = rifleNoticeKeyReads.ToArray(), popup = lastPopup, text = formatted,
                }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            if (addedPenetration)
                glyphs.Remove("PV");
            if (addedDamage)
                glyphs.Remove("Damage");
            (XRLCore.Core, Options.ModernUI, Gender.Genders, lastPopup, nativeStatusLifecycle) = previous;
            rifleNoticeWeapons = null;
            rifleNoticeSounds = null;
            rifleNoticeKeyReads = null;
            rifleNoticeFire = null;
            stepOutput.Clear();
        }
        Console.WriteLine("Rifle reload notices: real alternate-fire events, native failure priority, both bindings, sound and uninterrupted firing choice.");
    }

    private sealed class MissilePickerFixture
    {
        internal GameObject Target;
        internal bool Advanced;
        internal int MenuIndex;
        internal string MenuTitle;
        internal IReadOnlyList<string> MenuLabels;
        internal readonly Queue<Keys> Keys = new();
        internal readonly List<string> Draws = new();
        internal readonly List<string> Errors = new();
        internal int Entered, Exited;
    }

    private static MissilePickerFixture missilePicker;

    private static bool MissilePickerPush(string NewView)
    {
        Check(NewView == "FireMissileWeapon", "The picker changed its game view identifier.");
        missilePicker.Entered++;
        return false;
    }

    private static bool MissilePickerPop()
    {
        missilePicker.Exited++;
        return false;
    }

    private static bool MissilePickerInput(ref Keys __result)
    {
        Check(missilePicker.Keys.Count > 0, "The picker did not take the expected stock exit.");
        __result = missilePicker.Keys.Dequeue();
        return false;
    }

    private static bool MissilePickerReady(ref bool __result) { __result = true; return false; }

    private static bool MissilePickerDraw()
    {
        if (Options.ModernUI)
            missilePicker.Draws.Add(PickTargetWindow.currentText);
        return false;
    }

    private static bool MissilePickerWrite(ScreenBuffer __instance, string s, ref ScreenBuffer __result)
    {
        missilePicker.Draws.Add(s);
        __result = __instance;
        return false;
    }

    private static bool MissilePickerControls(string id, ref string __result)
    {
        __result = id switch {
            "Accept" => "A", "CmdLockUnlock" => "L", "CmdMarkTarget" => "M", "CmdMissileWeaponMenu" => "B",
            "CmdAltFire1" => "1", "CmdAltFire2" => "2", "CmdAltFire3" => "3", "CmdAltFire4" => "4", _ => id,
        };
        return false;
    }

    private static bool MissilePickerCriteria(ref bool __result) { __result = missilePicker.Advanced; return false; }
    private static bool MissilePickerTarget(ref GameObject __result) { __result = missilePicker.Target; return false; }
    private static bool MissilePickerReject(string Message) { missilePicker.Errors.Add(Message); return false; }

    private static bool MissilePickerMenu(string Title, IReadOnlyList<string> Options, bool AllowEscape, ref int __result)
    {
        Check(AllowEscape, "The original missile mode menu ceased to allow cancellation.");
        missilePicker.MenuTitle = Title;
        missilePicker.MenuLabels = Options.ToArray();
        __result = missilePicker.MenuIndex;
        return false;
    }

    private static void VerifyMissilePicker(bool chinese, string catalogPath, string auditDirectory)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        const string scope = "QudL10n.CombatDamage.Targeting";
        var caption = AccessTools.DeclaredMethod(AccessTools.TypeByName(ns + "MissileTargetingPatch"), "Caption");
        var keys = XElement.Load(catalogPath).Elements("string").Where(row => (string)row.Attribute("Context") == scope)
            .ToDictionary(row => (string)row.Attribute("ID"), row => (string)row.Attribute("Value"));
        var picker = AccessTools.Method(typeof(MissileWeapon), nameof(MissileWeapon.ShowPicker));
        var stock = PatchProcessor.GetOriginalInstructions(picker);
        var applied = PatchProcessor.GetCurrentInstructions(picker);
        var raw = stock.Where(op => op.opcode == OpCodes.Ldstr && op.operand is string text && keys.ContainsKey(text)).Select(op => (string)op.operand).ToArray();
        var hooked = applied.Select((op, index) => (op, index)).Where(entry => entry.op.Calls(caption))
            .Select(entry => (string)applied[entry.index - 1].operand).ToArray();
        Check(raw.SequenceEqual(hooked) && raw.Distinct().Count() == keys.Count - 1, "Missile picker lost an archived literal or changed its order.");
        var evidence = new List<string> { "Case,Display" };
        void Record(string scenario, string text)
            => evidence.Add("\"" + scenario + "\",\"" + text.Replace("\"", "\"\"").Replace("\n", " ") + "\"");
        foreach (string key in raw.Distinct())
        {
            string display = (string)caption.Invoke(null, new object[] { key });
            string expected = keys[key];
            if (key == " {{K||" || key.EndsWith(" (") || (key.StartsWith(" - ") && key.EndsWith(" ")))
                expected = expected.Replace(StatusMark, "");
            Check(display == (chinese ? expected : key), "A stock targeting fragment resolved incorrectly: " + key);
            Record(key, display);
        }
        foreach (var (ticks, rounds) in new[] { (0, 1), (1, 1), (10, 1), (11, 2), (21, 3), (99, 10) })
        {
            string display = MissileWeapon.GetRoundCooldown(ticks);
            string number = "{{C|" + rounds + "}}";
            Check(display == (chinese ? "（" + number + " 回合）" + StatusMark : "(" + number + (rounds == 1 ? " turn)" : " turns)")),
                "The missile cooldown changed its original rounding: " + display);
            Record("cooldown " + ticks, display);
        }

        var fixture = new Harmony("hallelujahjeff.qud.zh.missile-picker.fixture");
        void Prefix(MethodBase target, string adapter) => fixture.Patch(target,
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), adapter)) { priority = Priority.First });
        var original = (XRLCore.Core, GameManager.Instance, Popup._TextConsole, TextConsole.ScrapBuffer,
            Options.ModernUI, Keyboard.CurrentMouseEvent, PickTargetWindow.currentMode, PickTargetWindow.currentText);
        var locking = AccessTools.Field(typeof(MissileWeapon), "LockActive");
        var previouslyLocked = locking.GetValue(null);
        var cooldownField = AccessTools.Field(typeof(Rifle_OneShot), "CommandCooldown");
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.ZoneManager = new ZoneManager();
        var player = new GameObject();
        var target = new GameObject();
        GC.SuppressFinalize(player);
        GC.SuppressFinalize(target);
        var zone = new Zone(1, 1);
        var cell = zone.GetCell(0, 0);
        player.Physics = new Physics { ParentObject = player, _CurrentCell = cell };
        core.Game.Player = new GamePlayer { _Body = player };
        var aim = new Rifle_DrawABead { ParentObject = player };
        var ultra = new Rifle_OneShot { ParentObject = player };
        var cooldown = new CommandCooldown("CommandRifleOneShot", 0);
        cooldownField.SetValue(ultra, cooldown);
        foreach (var part in new BaseSkill[] { aim, ultra, new Rifle_SuppressiveFire(), new Rifle_FlatteningFire(),
            new Rifle_WoundingFire(), new Rifle_DisorientingFire(), new Rifle_SureFire(), new Rifle_BeaconFire() })
            player.AddPart(part, DoRegistration: false);
        try
        {
            XRLCore.Core = core;
            GameManager.Instance = Blank<GameManager>();
            Popup._TextConsole = Blank<TextConsole>();
            TextConsole.ScrapBuffer = ScreenBuffer.create(80, 25);
            Prefix(AccessTools.Method(typeof(GameManager), nameof(GameManager.PushGameView)), nameof(MissilePickerPush));
            Prefix(AccessTools.Method(typeof(GameManager), nameof(GameManager.PopGameView)), nameof(MissilePickerPop));
            Prefix(AccessTools.Method(typeof(XRLCore), nameof(XRLCore.RenderMapToBuffer)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(TextConsole), nameof(TextConsole.LoadScrapBuffers)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(TextConsole), nameof(TextConsole.DrawBuffer)), nameof(MissilePickerDraw));
            Prefix(AccessTools.Method(typeof(ScreenBuffer), nameof(ScreenBuffer.Write),
                new[] { typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(List<string>), typeof(int) }), nameof(MissilePickerWrite));
            Prefix(AccessTools.Method(typeof(ControlManager), nameof(ControlManager.getCommandInputFormatted)), nameof(MissilePickerControls));
            Prefix(AccessTools.Method(typeof(ControlManager), nameof(ControlManager.getCommandInputDescription)), nameof(MissilePickerControls));
            Prefix(AccessTools.Method(typeof(Keyboard), nameof(Keyboard.kbhit)), nameof(MissilePickerReady));
            Prefix(AccessTools.Method(typeof(Keyboard), nameof(Keyboard.getvk)), nameof(MissilePickerInput));
            Prefix(AccessTools.Method(typeof(Cell), nameof(Cell.GetCombatTarget)), nameof(MissilePickerTarget));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.PickOption)), nameof(MissilePickerMenu));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.ShowFail)), nameof(MissilePickerReject));
            foreach (Type type in new[] { typeof(Rifle_FlatteningFire), typeof(Rifle_DisorientingFire), typeof(Rifle_BeaconFire) })
                Prefix(AccessTools.Method(type, "MeetsCriteria"), nameof(MissilePickerCriteria));

            void Reset(bool modern, bool marked, bool advanced, int ticks, params Keys[] inputs)
            {
                Options.ModernUI = modern;
                locking.SetValue(null, advanced);
                Keyboard.CurrentMouseEvent = new Keyboard.MouseEvent("Command:CmdMissileWeaponMenu");
                missilePicker = new MissilePickerFixture { Target = target, Advanced = advanced };
                target.Effects.Clear();
                if (marked)
                    target.Effects.Add(new RifleMark(player) { Object = target });
                cooldown.Segments = ticks;
                foreach (Keys key in inputs)
                    missilePicker.Keys.Enqueue(key);
            }

            string Run(AllowVis visibility, FireType expected, bool accepted)
            {
                var actual = FireType.Normal;
                var shot = MissileWeapon.ShowPicker(0, 0, false, visibility, 6, true, null, ref actual);
                Check(actual == expected && (shot != null) == accepted && (shot == null || shot.Path.Last() == cell)
                    && missilePicker.Entered == 1 && missilePicker.Exited == 1 && missilePicker.Keys.Count == 0,
                    "The targeting text changed the selected cell, mode or original exit behavior.");
                return string.Join(" ", missilePicker.Draws);
            }

            string Text(string zh, string en) => chinese ? zh : en;
            foreach (bool modern in new[] { false, true })
            foreach (bool marked in new[] { false, true })
            foreach (bool advanced in new[] { false, true })
            {
                Reset(modern, marked, advanced, marked && advanced ? 21 : 0, Keys.Escape);
                string display = Run(AllowVis.Any, FireType.Normal, false);
                string[] alternate = advanced ? new[] { "平射", "扰乱射击", "信标射击" } : new[] { "压制射击", "致伤射击", "必中射击" };
                string[] stockModes = advanced ? new[] { "Flattening Fire", "Disorienting Fire", "Beacon Fire" }
                    : new[] { "Suppressive Fire", "Wounding Fire", "Sure Fire" };
                Check(display.Contains(Text("选择 | " + (advanced ? "解除锁定（" : "锁定（"), "select | " + (advanced ? "unlock (" : "lock (")))
                    && display.Contains("{{W|A}}") && display.Contains(Text("L）", "L)"))
                    && display.Contains(Text(marked ? "已标记目标" : "标记目标", marked ? "marked target" : "mark target"))
                    && display.Contains(Text("究极射击", "Ultra Fire"))
                    && (chinese ? alternate : stockModes).All(label => display.Contains(label))
                    && (!modern || display.Contains(Text("发射远程武器", "Fire Missile Weapon")))
                    && (!chinese || !display.Contains("{{K||")),
                    "The modern or classic targeting display lost a bound option or style: " + display);
                if (!marked)
                    Check(Regex.Matches(display, Regex.Escape(Text("（目标未标记）", " (not marked)"))).Count == 4,
                        "The original disabled options were not shown for an unmarked target.");
                if (marked && advanced)
                    Check(display.Contains(Text("（{{C|3}} 回合）", "({{C|3}} turns)")), "The live ultra cooldown lost its round count.");
                Record((modern ? "modern" : "classic") + " marked=" + marked + " advanced=" + advanced, display);
            }

            Reset(true, false, false, 0, Keys.MouseEvent);
            Run(AllowVis.Any, FireType.Mark, true);
            Check(missilePicker.MenuTitle == Text("选择射击模式" + StatusMark, "Select Fire Mode")
                && missilePicker.MenuLabels.SequenceEqual(new[] { Text("标记目标" + StatusMark, "mark target") }),
                "The original marking menu lost its caption or selection.");
            Reset(true, false, false, 0, Keys.MouseEvent, Keys.L, Keys.Escape);
            missilePicker.MenuIndex = -1;
            string canceled = Run(AllowVis.Any, FireType.Normal, false);
            Check(canceled.Contains(Text("锁定（", "select | lock (")) && canceled.Contains(Text("解除锁定（", "select | unlock ("))
                && (bool)locking.GetValue(null), "Canceling the fire menu or toggling the lock changed the original controls.");
            for (int index = 0; index < 4; index++)
            {
                Reset(true, true, true, 0, Keys.MouseEvent);
                missilePicker.MenuIndex = index;
                // The offline core has no cooldown scheduler. Ultra's original test flag disables assigning a new cooldown here.
                core.cool = true;
                Run(AllowVis.Any, new[] { FireType.FlatteningFire, FireType.DisorientingFire, FireType.BeaconFire, FireType.OneShot }[index], true);
                string[] expected = chinese ? new[] { "平射", "扰乱射击", "信标射击", "究极射击" }
                    : new[] { "Flattening Fire", "Disorienting Fire", "Beacon Fire", "Ultra Fire" };
                Check(missilePicker.MenuLabels.SequenceEqual(expected.Select(label => chinese ? label + StatusMark : label)),
                    "The missile mode menu changed option order or captions.");
            }
            foreach (var (vis, zh, en) in new[] {
                (AllowVis.OnlyVisible, "只能选择视野内的格子！", "You may only select a visible square!"),
                (AllowVis.OnlyExplored, "只能选择已探索的格子！", "You may only select an explored square!"),
            })
            foreach (Keys key in new[] { Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.Enter })
            {
                Reset(true, true, false, 0, key, Keys.Escape);
                Run(vis, FireType.Normal, false);
                Check(missilePicker.Errors.SequenceEqual(new[] { Text(zh + StatusMark, en) }),
                    "A blocked shot lost its original rejection or changed the choice.");
            }
            File.WriteAllLines(Path.Combine(auditDirectory, "harmony-missile-picker-" + (chinese ? "zh" : "en") + ".csv"), evidence);
            Console.WriteLine("Missile picker: every bound fragment, both UI modes, five stock menu selections, cancellation, round counts, and ten invalid targeting paths.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (XRLCore.Core, GameManager.Instance, Popup._TextConsole, TextConsole.ScrapBuffer,
                Options.ModernUI, Keyboard.CurrentMouseEvent, PickTargetWindow.currentMode, PickTargetWindow.currentText) = original;
            locking.SetValue(null, previouslyLocked);
            missilePicker = null;
        }
    }

    [HarmonyPatch]
    private static class MissileNameProbe
    {
        private static MethodBase TargetMethod() => typeof(GameObject).GetMethods().Single(method =>
            method.Name == nameof(GameObject.GetDisplayName) && !method.GetParameters()[0].ParameterType.IsByRef);

        private static bool Prefix(GameObject __instance, ref string __result)
        {
            if (missileNames == null || !missileNames.TryGetValue(__instance, out string name))
                return true;
            __result = name;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.GetDirectionToward), new[] { typeof(GameObject), typeof(bool) })]
    private static class MissileDirectionProbe
    {
        private static bool Prefix(GameObject __instance, GameObject Object, ref string __result)
        {
            if (missileNames == null)
                return true;
            __result = __instance.IsPlayer() ? "U" : Object.IsPlayer() ? "D" : "N";
            return false;
        }
    }

    private static void VerifyMissileNotices(bool chinese, string catalogPath, string auditPath)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        const string scope = "HallelujahJeff.QudZh.Missile";
        var patch = Assembly.GetExecutingAssembly().GetType(ns + "MissileNoticePatch");
        if (patch == null)
            return;
        VerifyMissilePicker(chinese, catalogPath, Path.GetDirectoryName(auditPath));
        var render = patch.GetMethod("Render", PrivateStatic);
        var translateOutcome = patch.GetMethod("TranslateOutcome", PrivateStatic);
        var missileHit = AccessTools.Method(typeof(MissileWeapon), "MissileHit");
        var stock = PatchProcessor.GetOriginalInstructions(missileHit);
        var current = PatchProcessor.GetCurrentInstructions(missileHit);
        var criticalParticle = AccessTools.DeclaredMethod(typeof(HallelujahJeff.QudZhWorkshopProbe.MeleeNoticeText), "CriticalParticle");
        int particle = current.FindIndex(op => op.LoadsConstant("*critical hit*"));
        Check(particle >= 0 && current[particle + 1].Calls(criticalParticle)
            && current.Count(op => op.Calls(criticalParticle)) == 1
            && HallelujahJeff.QudZhWorkshopProbe.MeleeNoticeText.CriticalParticle("*critical hit*") == (chinese ? "*暴击*〔第2轮〕" : "*critical hit*"),
            "The missile critical particle did not keep its original display site or use the shared translation.");
        var offsets = (int[])Assembly.GetExecutingAssembly().GetType(ns + "FixedNoticePatch")
            .GetMethod("StockOffsets", PrivateStatic).Invoke(null, new[] { stock });
        var rules = (Array)Assembly.GetExecutingAssembly().GetType(ns + "MissileRules")
            .GetField("Entries", PrivateStatic).GetValue(null);
        var injected = current.Select((instruction, index) => (instruction, index))
            .Where(item => item.instruction.Calls(render)).Select(item => item.index).ToArray();
        Check(injected.Length == 62 && injected.Length == rules.Length, "Wrong missile branch count: " + injected.Length);
        var resources = XElement.Load(catalogPath).Elements("string").Where(row => (string)row.Attribute("Context") == scope)
            .ToDictionary(row => (string)row.Attribute("ID"), row => (string)row.Attribute("Value"));
        var originalStockTail = new List<CodeInstruction>();
        var result = new List<string> { "site,status,destination" };
        var oldCore = XRLCore.Core;
        GameObject Fixture()
        {
            var actor = (GameObject)FormatterServices.GetUninitializedObject(typeof(GameObject));
            GC.SuppressFinalize(actor);
            actor.PartsList = new PartRack(8);
            actor.IntProperty = new Dictionary<string, int> { ["ProperNoun"] = 1 };
            return actor;
        }
        var player = Fixture();
        var attacker = Fixture();
        var owner = Fixture();
        var defender = Fixture();
        var projectile = Fixture();
        var origin = Fixture();
        var core = (XRLCore)FormatterServices.GetUninitializedObject(typeof(XRLCore));
        var game = (XRLGame)FormatterServices.GetUninitializedObject(typeof(XRLGame));
        game.Player = new GamePlayer { _Body = player };
        core.Game = game;
        XRLCore.Core = core;
        missileNames = new Dictionary<GameObject, string>
        {
            [player] = "玩家", [attacker] = "开火者", [owner] = "持有者", [defender] = "目标",
            [projectile] = "{{C|弹丸}}", [origin] = "显名来源",
        };
        try
        {
            var oldGender = Gender.Genders;
            var oldPronouns = PronounSet.DefaultPlayer;
            try
            {
                Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter") };
                PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _PossessiveAdjective: "your", _Plural: false);
                foreach (var actor in new[] { player, defender, origin })
                {
                    actor.PronounSetName = "";
                    actor.GenderName = "neuter";
                    actor.Property = new Dictionary<string, string>();
                    actor.Render = new Render { DisplayName = missileNames[actor] };
                    actor.SetBlueprint(new GameObjectBlueprint { Name = "Missile fixture" });
                    actor.RegisteredEvents = EventRegistry.Get();
                }
                VerifyGlassArmorReflection(chinese, catalogPath, player, defender, origin);
            }
            finally
            {
                PronounSet.DefaultPlayer = oldPronouns;
                Gender.Genders = oldGender;
            }
            const string mental = ", but your mental attack has no effect";
            const string grapple = ", but manages to latch on anyway";
            const string modText = "〈模组附加效果〉";
            if (chinese)
            {
                Check((string)translateOutcome.Invoke(null, new object[] { mental + grapple }) == "，但你的精神攻击不起作用，但仍然挂住了",
                    "Stock outcome order or fragments changed.");
                Check((string)translateOutcome.Invoke(null, new object[] { mental + modText }) == "，但你的精神攻击不起作用" + modText,
                    "A mod-supplied outcome fragment was lost.");
                var lookup = typeof(StringsLoader).GetMethod("ContextStrings", PrivateStatic);
                var context = (StringMap<string>)lookup.Invoke(null, new object[] { scope });
                var global = (StringMap<string>)lookup.Invoke(null, new object[] { null });
                const string key = scope + ":PANEL-0600B131-01CF";
                string original = resources[key];
                Check(context.Remove(key) && global.Remove(key), "Could not temporarily remove the missile template.");
                try
                {
                    Check(render.Invoke(null, new object[] { 0, null, null, null, null, null, false, 0, null, null }) == null,
                        "A missing template bypassed the original message expression.");
                }
                finally
                {
                    context[key] = original;
                    global[key] = original;
                }
            }
            var expectedNames = new Dictionary<GameObject, string>(missileNames);
            foreach (var name in expectedNames)
                missileNames[name.Key] = name.Value + "〔第2轮〕〔本轮〕";
            for (int i = 0; i < rules.Length; i++)
            {
                var rule = rules.GetValue(i);
                var ruleType = rule.GetType();
                object Field(string name) => ruleType.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rule);
                string site = (string)Field("Site");
                int originalEnd = Array.IndexOf(offsets, (int)Field("End"));
                int originalCall = Array.IndexOf(offsets, (int)Field("Call"));
                int branch = injected[i] + 2;
                Check(current[branch].opcode == OpCodes.Brtrue && current[branch - 1].opcode == OpCodes.Dup
                    && current[branch + 1].opcode == OpCodes.Pop && (int)current[injected[i] - 10].operand == i,
                    "Missile fallback edge missing: " + site);
                var join = (Label)current[branch].operand;
                int end = current.FindIndex(instruction => instruction.labels.Contains(join));
                originalStockTail.Clear();
                originalStockTail.AddRange(stock.GetRange(originalEnd, originalCall - originalEnd + 1));
                Check(end > branch && originalStockTail.Select(item => item.opcode).SequenceEqual(
                    current.Skip(end).Take(originalStockTail.Count).Select(item => item.opcode)),
                    "Missile message consumer flags changed: " + site);
                var called = current[end + originalStockTail.Count - 1].operand as MethodInfo;
                Check(called != null && called.MetadataToken == (int)Field("Destination"), "Missile message consumer changed: " + site);

                string source = Field("Source").ToString();
                string target = Field("Target").ToString();
                string direction = Field("Direction").ToString();
                foreach (var actualDefender in new[] { defender, owner, origin, player })
                {
                    foreach (bool critical in new[] { false, true })
                    {
                        string answer = (string)render.Invoke(null,
                            new object[] { i, attacker, actualDefender, owner, projectile, origin, critical, 3, new Damage(7), mental + modText });
                        if (!chinese)
                        {
                            Check(answer == null, "Stock English message branch was bypassed: " + site);
                            continue;
                        }
                        var expected = new Dictionary<string, string>
                        {
                            ["source"] = expectedNames[source == "Attacker" ? attacker : source == "Owner" ? owner : origin],
                            ["target"] = target == "SelfOwner" && actualDefender == owner || target == "SelfOrigin" && actualDefender == origin
                                ? "自己" : actualDefender == player ? "你" : expectedNames[actualDefender],
                            ["location"] = direction == "PlayerTowardOwner" || direction == "DefenderTowardOwner" && actualDefender == player
                                ? "上方" : direction == "OwnerTowardDefender" && actualDefender == player ? "下方" : "北边",
                            ["ammo"] = "{{C|弹丸}}", ["projectile"] = "{{C|弹丸}}", ["ownedAmmo"] = "持有者的{{C|弹丸}}",
                            ["critical"] = critical ? "暴击" : "", ["outcome"] = "，但你的精神攻击不起作用" + modText,
                            ["penetrations"] = "3", ["damage"] = "7",
                        };
                        string text = Regex.Replace(resources[scope + ":" + site], "=([a-zA-Z]+)=",
                            match => expected[match.Groups[1].Value]);
                        Check(answer == text, "Wrong missile text for " + site + ": " + answer + " != " + text);
                    }
                }
                if (chinese && (site == "PANEL-0600B131-0634" || site == "PANEL-0600B131-0708"))
                {
                    string armor = site == "PANEL-0600B131-0634" ? "目标的护甲" : "你的护甲";
                    string sight = (string)render.Invoke(null,
                        new object[] { i, attacker, defender, owner, projectile, origin, false, 0, null, "" });
                    Check(sight == "显名来源的{{C|弹丸}}没能穿透" + armor + "！〔第2轮〕",
                        "Armor failure lost the visible source, ammo color or empty outcome: " + sight);
                }
                result.Add(site + ",verified," + called.MetadataToken.ToString("X8"));
            }
            File.WriteAllLines(auditPath, result);
            System.Console.WriteLine($"Missile notices verified: {rules.Length} message spans, consumer arguments, two outcome producers, targeting, directions and fallback.");
        }
        finally
        {
            missileNames = null;
            XRLCore.Core = oldCore;
        }
    }

    private static void VerifyGlassArmorReflection(bool chinese, string catalog, GameObject player, GameObject defender, GameObject origin)
    {
        const string scope = "QudL10n.RightPanelLog.GlassArmorDamage";
        if (!XElement.Load(catalog).Elements("string").Any(row => (string)row.Attribute("Context") == scope))
            return;
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.GlassArmorDamagePatch");
        var adapter = AccessTools.Method(patch, "Reflect");
        var source = AccessTools.Method(typeof(ModGlassArmor), nameof(ModGlassArmor.HandleEvent),
            new[] { typeof(BeforeApplyDamageEvent) });
        var code = PatchProcessor.GetCurrentInstructions(source);
        Check(code.Count(instruction => instruction.Calls(adapter)) == 1,
            "Missing glass armor binding at the original reflection site.");
        var templates = new ModGlassArmor();
        var tiered = new ModGlassArmor(3);
        Check(tiered.MessageTemplate == templates.MessageTemplate && tiered.MessageWithOriginTemplate == templates.MessageWithOriginTemplate,
            "The two original constructors supplied different templates.");
        var incoming = new Damage(21) { DeathCategory = "Probe" };
        incoming.AddAttribute("crushing");
        origin.Physics = new Physics();
        foreach (int amount in new[] { 1, 7 })
        {
            foreach (var (material, armor, newlyCovered) in new[] {
                ("glass", "玻璃甲", false), ("玻璃", "玻璃甲", false), ("quartz", "石英护甲", true), ("toothed", "带齿护甲", true),
            })
            {
                string bare = templates.MessageTemplate.Replace("glass", material);
                string owned = templates.MessageWithOriginTemplate.Replace("glass", material);
                var reflected = (Damage)adapter.Invoke(null, new object[] { incoming, amount, bare, owned });
                var target = amount == 1 ? player : defender;
                var eventData = Event.New("TakeDamage").SetParameter("Damage", reflected);
                Check(reflected.Amount == amount && reflected.HasAttribute("reflected") && reflected.HasAttribute("crushing")
                    && reflected.DeathCategory == "Probe" && incoming.Amount == 21 && !incoming.HasAttribute("reflected"),
                    "Glass armor changed the original damage calculation or attributes.");
                string noOrigin = reflected.BuildMessage(target, eventData).ToString();
                eventData.SetParameter("Owner", origin);
                string withOrigin = reflected.BuildMessage(target, eventData).ToString();
                if (chinese)
                {
                    string name = target == player ? "你" : "目标";
                    string mark = newlyCovered ? StatusMark : "";
                    Check(noOrigin == name + "受到" + armor + "反弹的" + amount + "点伤害。" + mark
                        && withOrigin == name + "受到显名来源的" + armor + "反弹的" + amount + "点伤害。" + mark,
                        "Glass armor used the wrong target, origin or damage text: " + noOrigin + " / " + withOrigin);
                }
                else
                {
                    Check(reflected.MessageTemplate == bare && reflected.MessageWithOriginTemplate == owned
                        && noOrigin.Contains(" " + amount + " damage from the ") && withOrigin.Contains(" " + amount + " damage from "),
                        "English glass armor changed the original strings.");
                }
            }
        }
        var custom = (Damage)adapter.Invoke(null, new object[] { incoming, 1, "Custom fixture hit", "Custom origin" });
        Check(custom.MessageTemplate == "Custom fixture hit" && custom.MessageWithOriginTemplate == "Custom origin",
            "Glass armor replaced a custom template.");
        System.Console.WriteLine("Armor reflection: two constructors, glass, quartz and toothed templates, two amounts and both stock origin routes.");
    }
}
