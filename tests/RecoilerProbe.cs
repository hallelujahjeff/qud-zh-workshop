using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using HarmonyLib;
using XRL;
using XRL.Collections;
using XRL.Core;
using XRL.UI;
using XRL.World;
using XRL.World.Capabilities;
using XRL.World.Parts;
using XRL.World.Text;

internal static partial class QuestPreviewProbe
{
    private sealed class RecoilerZone : Zone
    {
        internal WorldBlueprint World;
        internal RecoilerZone(string id) : base(2, 2) { ZoneID = id; }
        public override WorldBlueprint ResolveWorldBlueprint() => World;
    }

    private sealed class RecoilerFixturePart : Teleporter
    {
        internal Zone Origin;
        internal bool Authorized = true;
        internal string ModFailure;
        public override Zone GetAnyBasisZone() => Origin;
        public override bool IsObjectActivePartSubject(GameObject Object) => Authorized;
        public override string GetCustomTeleportFailure(GameObject Actor) => ModFailure;
    }

    private sealed class RecoilerFixture
    {
        internal GameObject Device;
        internal GameObject Actor;
        internal Cell Destination;
        internal ActivePartStatus Status;
        internal bool Hostile;
        internal bool Move;
        internal bool Block;
        internal readonly Queue<int> Charge = new Queue<int>();
        internal readonly List<(string Channel, string Message)> Output = new List<(string, string)>();
    }

    private static RecoilerFixture recoil;

    private static bool RecoilerHostility(GameObject __instance, ref bool __result)
    {
        if (__instance != recoil.Actor)
            return true;
        __result = recoil.Hostile;
        return false;
    }

    private static bool RecoilerCharge(GameObject __instance, bool LiveOnly, long GridMask, ref int __result)
    {
        if (__instance != recoil.Device)
            return true;
        Check(!LiveOnly && GridMask == 0L, "The recoiler queried a different power source.");
        __result = recoil.Charge.Count == 0 ? 0 : recoil.Charge.Dequeue();
        return false;
    }

    private static bool RecoilerStatus(IActivePart __instance, bool UseCharge, bool IgnoreRealityStabilization, ref ActivePartStatus __result)
    {
        if (__instance is not RecoilerFixturePart)
            return true;
        Check(UseCharge == IgnoreRealityStabilization, "The action and inspection used different original energy rules.");
        __result = recoil.Status;
        return false;
    }

    private static bool RecoilerSound(GameObject __instance, string Clip)
    {
        if (__instance != recoil.Actor)
            return true;
        recoil.Output.Add(("sound", Clip));
        return false;
    }

    private static bool RecoilerPopup(string Message, string Title, bool CopyScrap, bool Capitalize, bool DimBackground, bool LogMessage)
    {
        Check(Title == null && CopyScrap && Capitalize && DimBackground, "A stock recoiler popup option changed.");
        recoil.Output.Add((LogMessage ? "popup+log" : "popup", Message));
        return false;
    }

    private static void RecoilerLog(GameObject Source, string Msg, char Color, bool FromDialog, bool UsePopup)
    {
        Check(Source == recoil.Actor && Source.IsPlayer() && Color == ' ' && !FromDialog && !UsePopup,
            "Recoiler activation left its original log channel or formatting.");
        recoil.Output.Add(("log", Msg));
    }

    private static bool RecoilerMove(GameObject __instance, Cell targetCell, int? energyCost, ref bool __result)
    {
        if (__instance != recoil.Actor)
            return true;
        Check(targetCell == recoil.Destination && energyCost == 0, "The original recoiler selected a different destination or cost.");
        recoil.Output.Add(("move", null));
        __result = recoil.Move;
        if (__result)
            __instance.Physics._CurrentCell = targetCell;
        return false;
    }

    private static bool RecoilerSwirl(GameObject __instance)
    {
        if (__instance != recoil.Actor)
            return true;
        recoil.Output.Add(("swirl", null));
        return false;
    }

    private static bool RecoilerTransit(GameObject __instance, Event E, ref bool __result)
    {
        if (__instance != recoil.Actor || E.ID != "InitiateRealityDistortionTransit")
            return true;
        Check(E.GetGameObjectParameter("Device") == recoil.Device && E.GetGameObjectParameter("Operator") == recoil.Actor
            && E.GetParameter("Cell") == recoil.Destination, "The original recoiler transit event lost its arguments.");
        recoil.Output.Add(("transit", null));
        __result = !recoil.Block;
        return false;
    }

    private sealed class NativeTeleportFixture : IPart
    {
        internal Cell Source;
        internal Cell Target;
        internal bool Block;
        internal GameObject Device;
        internal readonly List<string> Calls = new();
        internal string Popup;
        internal bool Logged;
        internal string Leave;
        internal string Arrive;

        public override bool FireEvent(Event E)
        {
            if (E.ID == "InitiateRealityDistortionTransit")
            {
                Check(E.GetGameObjectParameter("Object") == ParentObject && E.GetParameter("Cell") == Target
                    && E.GetGameObjectParameter("Device") == Device && E.GetGameObjectParameter("Operator") == ParentObject,
                    "Teleport transit changed its actor, operator, device or target cell.");
                Calls.Add("transit");
                return !Block;
            }
            if (E.ID == "BeforeTeleport" || E.ID == "AfterTeleport")
            {
                bool before = E.ID == "BeforeTeleport";
                Check(ParentObject.CurrentCell == (before ? Source : Target)
                    && E.GetParameter(before ? "Cell" : "FromCell") == (before ? Target : Source),
                    "The stock teleport changed the position at its movement event.");
                Calls.Add(before ? "before" : "after");
            }
            return base.FireEvent(E);
        }
    }

    private static NativeTeleportFixture nativeTeleport;

    private static bool CaptureNativeTeleportPopup(string Message, string Title, string Sound, bool CopyScrap, bool Capitalize,
        bool DimBackground, bool LogMessage, Genkit.Location2D PopupLocation)
    {
        Check(nativeTeleport.ParentObject.IsPlayer() && nativeTeleport.ParentObject.CurrentCell == nativeTeleport.Source
            && Title == null && Sound == "Sounds/UI/ui_notification" && CopyScrap && Capitalize && DimBackground && LogMessage
            && PopupLocation == null && nativeTeleport.Popup == null, "The original teleport changed its success popup options or order.");
        nativeTeleport.Calls.Add("popup");
        nativeTeleport.Popup = Message;
        nativeTeleport.Logged = LogMessage;
        return false;
    }

    private static void CaptureNativeTeleportMove(Physics __instance, Cell TargetCell, string Type, string PreEvent, string PostEvent,
        int? EnergyCost, bool IgnoreCombat, bool IgnoreGravity, bool UsePopups, string LeaveVerb, string ArriveVerb)
    {
        Check(__instance.ParentObject == nativeTeleport.ParentObject && TargetCell == nativeTeleport.Target && Type == "Teleporting"
            && PreEvent == "BeforeTeleport" && PostEvent == "AfterTeleport" && EnergyCost == 0 && IgnoreCombat && !IgnoreGravity && !UsePopups,
            "The native teleport changed its movement arguments.");
        nativeTeleport.Calls.Add("move");
        nativeTeleport.Leave = LeaveVerb;
        nativeTeleport.Arrive = ArriveVerb;
    }

    private static bool CaptureNativeTeleportZone(Zone Z, ref Zone __result)
    {
        Check(Z == nativeTeleport.Target.ParentZone && nativeTeleport.ParentObject.CurrentCell == nativeTeleport.Target,
            "The stock player teleport activated a different zone.");
        nativeTeleport.Calls.Add("activate-zone");
        __result = Z;
        return false;
    }

    private static bool CaptureNativeTeleportParty()
    {
        nativeTeleport.Calls.Add("party-leader");
        return false;
    }

    private static void VerifyNativeTeleportNotices(bool chinese, string directory)
    {
        var previous = (XRLCore.Core, Gender.Genders, Gender.DefaultNeuter, PronounSet.DefaultPlayer);
        var fixture = new Harmony("qudzh.verify.native-teleport");
        void Prefix(MethodBase method, string probe) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), probe)) { priority = Priority.First });
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        var game = core.Game;
        game.Player = new GamePlayer();
        game.IntGameState = new Dictionary<string, int>();
        game.StringGameState = new Dictionary<string, string>();
        game.RegisteredEvents = EventRegistry.Get();
        game.ZoneManager = new ZoneManager(game);
        var origin = new Zone(8, 8) { ZoneID = "JoppaWorld.3.4.1.1.10" };
        var destination = new Zone(8, 8) { ZoneID = "JoppaWorld.3.4.1.2.10" };
        game.ZoneManager.CachedZones.Add(origin.ZoneID, origin);
        game.ZoneManager.CachedZones.Add(destination.ZoneID, destination);
        GameObject Person(string name, Cell cell, bool visible)
        {
            var actor = CookbookObject(name, name);
            actor.GenderName = "neuter";
            actor.Physics = new Physics { ParentObject = actor, _CurrentCell = cell, Takeable = false };
            actor.Render.Visible = visible;
            cell.Objects.Add(actor);
            return actor;
        }
        try
        {
            XRLCore.Core = core;
            Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter = new Gender("neuter") };
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
            Prefix(AccessTools.DeclaredMethod(typeof(TutorialManager), nameof(TutorialManager.BeforePlayerEnterCell)), nameof(AllowConfiguredTeleport));
            Prefix(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.Show)), nameof(CaptureNativeTeleportPopup));
            Prefix(AccessTools.DeclaredMethod(typeof(Physics), nameof(Physics.ProcessTargetedMove)), nameof(CaptureNativeTeleportMove));
            Prefix(AccessTools.DeclaredMethod(typeof(ZoneManager), nameof(ZoneManager.SetActiveZone), new[] { typeof(Zone) }), nameof(CaptureNativeTeleportZone));
            Prefix(AccessTools.DeclaredMethod(typeof(ZoneManager), nameof(ZoneManager.ProcessGoToPartyLeader)), nameof(CaptureNativeTeleportParty));
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-native-teleport-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var (route, cross, player, visible, blocked, authored) in new[] {
                ("cell-visible", false, false, true, false, false), ("cell-hidden", false, false, false, false, false),
                ("cell-player", false, true, true, false, false), ("cell-blocked", false, false, true, true, false),
                ("zone-player", true, true, true, false, false), ("zone-authored", true, true, true, false, true),
                ("zone-blocked", true, true, true, true, false), ("zone-npc", true, false, false, false, false),
            })
            {
                const string custom = "Custom transport!";
                string name = player || chinese ? "{{Y|旅者}}" : "{{Y|Guide}}";
                var source = origin.GetCell(3, 2);
                var target = (cross ? destination : origin).GetCell(4, 3);
                var actor = Person(name, source, visible);
                var witness = Person("witness", origin.GetCell(3, 3), true);
                game.Player._Body = player ? actor : witness;
                nativeTeleport = new NativeTeleportFixture { ParentObject = actor, Source = source, Target = target, Block = blocked,
                    Device = CookbookObject("teleport fixture device", "device") };
                actor.AddPart(nativeTeleport, DoRegistration: false);
                foreach (string id in new[] { "InitiateRealityDistortionTransit", "BeforeTeleport", "AfterTeleport" })
                    actor.RegisterPartEvent(nativeTeleport, id);
                stepOutput.Clear();
                bool result = cross ? (authored
                    ? actor.ZoneTeleport(destination.ZoneID, target.X, target.Y, Device: nativeTeleport.Device, DeviceOperator: actor,
                        SuccessMessage: custom, VisualEffects: false)
                    : actor.ZoneTeleport(destination.ZoneID, target.X, target.Y, Device: nativeTeleport.Device, DeviceOperator: actor, VisualEffects: false))
                    : actor.CellTeleport(target, Device: nativeTeleport.Device, DeviceOperator: actor, VisualEffects: false);
                string popup = cross && player && !blocked ? (authored ? custom : chinese ? "你被传送了！" : "You are transported!") : null;
                var calls = new List<string> { "transit" };
                if (!blocked)
                {
                    if (popup != null)
                        calls.Add("popup");
                    calls.AddRange(new[] { "move", "before" });
                    if (player && cross)
                        calls.AddRange(new[] { "activate-zone", "party-leader" });
                    calls.Add("after");
                }
                var log = stepOutput.Select(row => row.Message).ToArray();
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route, result, popup = nativeTeleport.Popup, log,
                    leave = nativeTeleport.Leave, arrive = nativeTeleport.Arrive, calls = nativeTeleport.Calls, logged = nativeTeleport.Logged,
                    moved = actor.CurrentCell == target }));
                Check(result == !blocked && actor.CurrentCell == (blocked ? source : target)
                    && source.Objects.Contains(actor) == blocked && target.Objects.Contains(actor) == !blocked
                    && nativeTeleport.Popup == popup && nativeTeleport.Logged == (popup != null) && nativeTeleport.Calls.SequenceEqual(calls),
                    "The native teleport changed its result, cell, popup or event order: " + route + " / " + string.Join(" / ", nativeTeleport.Calls));
                if (blocked || player || !visible)
                    Check(log.Length == 0, "The original teleport emitted in a silent branch: " + route);
                else
                    Check(log.SequenceEqual(chinese ? new[] { name + "在北边消失了。" + StatusMark, name + "在东边出现了。" + StatusMark }
                        : new[] { "The " + name + " to the north appears.", "A " + name + " appears to the east." }),
                        "The visible original cell teleport lost its name, directions or movement message order: " + string.Join(" / ", log));
                if (!blocked)
                {
                    string leave = chinese ? (cross ? "出现" : "消失") : "appear";
                    string arrive = chinese && !cross ? "出现" : "appear";
                    Check(nativeTeleport.Leave == leave && nativeTeleport.Arrive == arrive,
                        "The original shared movement received unexpected translation or legacy English verbs: " + route);
                }
                actor.CurrentCell.Objects.Remove(actor);
                witness.CurrentCell.Objects.Remove(witness);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            nativeTeleport = null;
            stepOutput.Clear();
            (XRLCore.Core, Gender.Genders, Gender.DefaultNeuter, PronounSet.DefaultPlayer) = previous;
        }
        Console.WriteLine("Native teleport notices: cell departure and arrival, cross-zone popup, actual movement, rejection and visibility.");
    }

    private static void VerifyRecoilers(bool chinese, XRLCore core, string catalog)
    {
        const string mark = "〔第2轮〕";
        var staged = XDocument.Load(catalog).Descendants("string").Count(row =>
            ((string)row.Attribute("Context") ?? "").StartsWith("ITeleporter Fail ", StringComparison.Ordinal));
        if (staged == 0)
            return;
        Check(staged == 10, "The recoiler refresh should stage exactly ten improved templates.");
        var fixture = new Harmony("hallelujahjeff.qud.zh.recoiler.fixture");
        var emit = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.EmitMessage),
            new[] { typeof(char), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject), typeof(GameObject), typeof(string) });
        var threat = AccessTools.Method(typeof(ThreatLogProbe), "Prefix");
        var threatFixture = new Harmony(Harmony.GetPatchInfo(emit).Prefixes.Single(prefix => prefix.PatchMethod == threat).owner);
        void Prefix(MethodBase method, string name, int priority = Priority.Last)
            => fixture.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)) { priority = priority });
        string Text(string zh, string en, bool revised = false) => chinese ? zh + (revised ? mark : "") : en;
        var previous = core.Game;
        var previousPronouns = PronounSet.DefaultPlayer;
        PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
        var origin = new RecoilerZone("JoppaWorld.1.1.1.1.10");
        var destination = new RecoilerZone("JoppaWorld.1.1.1.2.10");
        const string sound = "test-recoil";
        const string dim = "The Realm of Viridian";
        int scenarios = 0;

        GameObject Person(string name, bool named, string genderset)
        {
            var obj = new GameObject { Render = new Render { DisplayName = name }, GenderName = genderset, PronounSetName = "" };
            GC.SuppressFinalize(obj);
            var blueprint = new GameObjectBlueprint { Name = name };
            AccessTools.Field(typeof(GameObjectBlueprint), "_Proper").SetValue(blueprint, (bool?)named);
            obj.SetBlueprint(blueprint);
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = origin.GetCell(0, 0) };
            return obj;
        }

        try
        {
            threatFixture.Unpatch(emit, threat);
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.AreHostilesNearby)), nameof(RecoilerHostility));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.QueryCharge)), nameof(RecoilerCharge));
            Prefix(AccessTools.Method(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus)), nameof(RecoilerStatus));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.PlayWorldOrUISound)), nameof(RecoilerSound));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.Show)), nameof(RecoilerPopup), Priority.First);
            Prefix(AccessTools.Method(typeof(Messaging), "HandleMessage",
                new[] { typeof(GameObject), typeof(string), typeof(char), typeof(bool), typeof(bool),
                    typeof(GameObject), typeof(GameObject), typeof(string), typeof(string) }), nameof(RecoilerLog));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.TeleportTo)), nameof(RecoilerMove));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.TeleportSwirl)), nameof(RecoilerSwirl));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event), typeof(IEvent) }), nameof(RecoilerTransit));

            var game = Blank<XRLGame>();
            var player = Person(chinese ? "旅人" : "Traveler", true, "neuter");
            game.Player = new GamePlayer { _Body = player };
            game.StringGameState = new Dictionary<string, string>();
            game.IntGameState = new Dictionary<string, int>();
            game.RegisteredEvents = EventRegistry.Get();
            game.ZoneManager = new ZoneManager(game);
            game.ZoneManager.CachedZones.Add(origin.ZoneID, origin);
            game.ZoneManager.CachedZones.Add(destination.ZoneID, destination);
            game.Turns = 42;
            game.TimeTicks = 4200;
            core.Game = game;

            var other = Person(chinese ? "商人" : "Merchant", true, "neuter");
            string commonName = chinese ? "{{G|回溯器}}" : "{{G|recoiler}}";
            string uniqueName = chinese ? "{{G|青铜钥}}" : "{{G|Bronze Key}}";
            var common = Person(commonName, false, "neuter");
            var unique = Person(uniqueName, true, "neuter");
            var sample = new RecoilerFixturePart {
                Origin = origin, DestinationX = 0, DestinationY = 0, Sound = sound, NameForStatus = "TestStatus", StatusStyle = "tech",
            };
            Check(new Teleporter().GetCustomTeleportFailure(player) == null
                && new CyberneticsOnboardRecoilerTeleporter().GetCustomTeleportFailure(player) == null
                && new TetheredOnboardRecoilerTeleporter().GetCustomTeleportFailure(player) == null,
                "An original recoiler now supplies dynamic custom failure text.");

            void Reset(GameObject device, GameObject actor, ActivePartStatus status = ActivePartStatus.Operational)
            {
                sample.Authorized = true;
                sample.ModFailure = null;
                sample.ParentObject = device;
                sample.LastTurnUsed = 19;
                sample.DestinationZone = destination.ZoneID;
                sample.Intraplanar = true;
                sample.Interplanar = true;
                sample.Interprotocol = true;
                sample.UsableInCombat = false;
                origin.World = new WorldBlueprint();
                destination.World = origin.World;
                actor.Physics._CurrentCell = origin.GetCell(0, 0);
                recoil = new RecoilerFixture { Device = device, Actor = actor, Status = status, Destination = destination.GetCell(0, 0) };
                stepOutput.Clear();
                scenarios++;
            }

            void Fail(string message)
            {
                Check(!sample.AttemptTeleport(recoil.Actor) && sample.LastTurnUsed == 19 && stepOutput.Count == 0
                    && recoil.Actor.CurrentCell == origin.GetCell(0, 0)
                    && (message == null ? recoil.Output.Count == 0 : recoil.Output.SequenceEqual(new[] { ("popup", message) })),
                    "Wrong recoiler failure popup, condition or visibility: expected " + message + " / actual " + string.Join(",", recoil.Output));
            }

            void Status(int failure, string en, string zh)
            {
                Check(sample.GetTeleportFailure() == failure, "A stock recoiler comparison used a display value.");
                var result = sample.GetStatusDescription();
                Check(result.StartsWith("{{C|[TestStatus", StringComparison.Ordinal) && result.EndsWith(Text(zh, en) + "]}}", StringComparison.Ordinal),
                    "Wrong original status or status display: " + result);
            }

            Reset(common, player);
            sample.DestinationZone = "";
            Fail(Text("什么也没有发生。", "Nothing happens."));
            Reset(common, other);
            sample.DestinationZone = "";
            Fail(null);
            Reset(player, player);
            recoil.Hostile = true;
            Fail(Text("附近有敌意者时无法回溯！", "You can't recoil with hostiles nearby!"));
            Reset(common, player);
            recoil.Hostile = true;
            Fail(Text($"附近有敌人，无法使用{commonName}！", "You can't use " + common.GetDisplayName(WithDefiniteArticle: true) + " with hostiles nearby!", true));
            Reset(common, other);
            recoil.Hostile = true;
            Fail(null);
            Reset(common, player);
            sample.Authorized = false;
            Fail(Text("什么也没有发生。", "Nothing happens."));
            Reset(common, player);
            sample.ModFailure = "{{W|A different mod's failure.}}";
            Fail(sample.ModFailure);

            Reset(common, player, ActivePartStatus.LocallyDefinedFailure);
            sample.Intraplanar = false;
            destination.World = new WorldBlueprint();
            Status(ITeleporter.FAIL_WORLD, "RelativityCompensationFailure", "相对性补偿失效");
            Fail(Text("你不能在这里这么做。", "You cannot do that here."));
            Reset(common, player, ActivePartStatus.LocallyDefinedFailure);
            sample.Interprotocol = false;
            origin.World = new WorldBlueprint { Protocol = "THIN" };
            Status(ITeleporter.FAIL_PROTOCOL, "ProtocolMismatch", "协议不匹配");
            Fail(Text("你没有可供回溯的血肉纽带。", "You have no bodily tether to recoil."));
            foreach (var (source, target, zh, en) in new[] {
                ((string)null, "THIN", "中存有一道薄界印记，在厚界派不上用场。", "an imprint of the Thin World that has no meaning in the Thick World."),
                ("THICK-OTHER", "THIN", "中存有一道薄界印记，在这里派不上用场。", "an imprint of the Thin World that has no meaning in your present context."),
                ("THIN-OTHER", "THICK-OTHER", "中存有一道印记，在这里派不上用场。", "an imprint that has no meaning in your present context."),
            })
            {
                Reset(unique, player, ActivePartStatus.LocallyDefinedFailure);
                sample.Interprotocol = false;
                origin.World = new WorldBlueprint { Protocol = source };
                destination.World = new WorldBlueprint { Protocol = target };
                Fail(Text(uniqueName + zh, "=subject.Does:are= encoded with ".StartReplace().SetSubject(unique).ToString() + en, true));
            }
            Reset(common, player, ActivePartStatus.LocallyDefinedFailure);
            sample.Interplanar = false;
            origin.World = new WorldBlueprint { Plane = dim };
            Status(ITeleporter.FAIL_PLANE, "QuantumPhaseMismatch", "量子相位失配");
            Fail(Text("你困在一处遥远的口袋维度中，无法回溯离开。", "You are stuck in a remote pocket dimension and cannot recoil out."));
            foreach (var (raw, displayed) in new[] { (dim, "翠绿之界域"), ("{{O|" + dim + "}}", "{{O|翠绿之界域}}"),
                ("Tzimtzlum", "茨姆茨卢姆"), ("NorthSheva", "北希瓦"), ("Private Annex", "Private Annex") })
            {
                Reset(common, player, ActivePartStatus.LocallyDefinedFailure);
                sample.Interplanar = false;
                destination.World = new WorldBlueprint { Plane = raw };
                Fail(Text($"{commonName}中存有遥远口袋维度「{displayed}」的印记。从你所在的振动平面无法抵达那里。",
                    "=subject.Does:are= encoded with the imprint of a remote pocket dimension, =plane=, that is inaccessible from your present vibrational plane."
                        .StartReplace().SetSubject(common).AddArgument("plane", raw).ToString(), true));
                Check(destination.World.Plane == raw, "The English dimension identity stored in the world was changed.");
            }
            foreach (var (status, before, after, zh, en) in new[] {
                (ActivePartStatus.Rusted, 0, 0, "的启动按钮锈死了，按不下去。", "=subject.The.name's:withTitles= activation button is rusted in place."),
                (ActivePartStatus.Broken, 0, 0, "已经损坏……", "=subject.Itis= broken..."),
                (ActivePartStatus.Booting, 0, 0, "仍在启动。", "=subject.Does:are= still starting up."),
                (ActivePartStatus.Unpowered, 0, 0, "电量不足，无法运转。", "=subject.Does:don't= have enough charge to function."),
                (ActivePartStatus.Unpowered, 250, 250, "电量不足，无法运转。", "=subject.Does:don't= have enough charge to function."),
                (ActivePartStatus.Unpowered, 250, 10, "嗡鸣片刻便停了下来，剩余电量已不足以维持运转。",
                    "=subject.Does:hum= for a moment, then powers down. =subject.It.does:don't= have enough charge to function."),
            })
            {
                Reset(common, player, status);
                recoil.Charge.Enqueue(before);
                if (before > 0)
                    recoil.Charge.Enqueue(after);
                Fail(Text(commonName + zh, en.StartReplace().SetSubject(common).ToString(), true));
                Check(recoil.Charge.Count == 0, "A power branch changed whether it rechecked remaining charge.");
            }

            foreach (var (actor, canMove, blocked, logThis) in new[] { (player, true, false, true), (player, false, false, true),
                (player, true, true, true), (other, true, false, false) })
            {
                Reset(common, actor);
                sample.UsableInCombat = true;
                recoil.Hostile = true;
                recoil.Move = canMove;
                recoil.Block = blocked;
                bool success = canMove && !blocked;
                var expected = new List<(string, string)> { ("sound", sound) };
                if (logThis)
                    expected.Add(("log", Text("你激活了回溯器。", "You activate the recoiler.")));
                expected.Add(("transit", null));
                if (!blocked)
                {
                    if (logThis)
                        expected.Add(("popup+log", Text("你被传送了！", "You are transported!")));
                    expected.Add(("move", null));
                    if (success)
                        expected.Add(("swirl", null));
                }
                Check(sample.AttemptTeleport(actor) == success && sample.LastTurnUsed == (success ? game.TimeTicks : 19)
                    && actor.CurrentCell == (success ? recoil.Destination : origin.GetCell(0, 0))
                    && recoil.Output.SequenceEqual(expected), "Recoiler activation or transit order changed: " + string.Join(",", recoil.Output));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            threatFixture.CreateClassProcessor(typeof(ThreatLogProbe)).Patch();
            recoil = null;
            stepOutput.Clear();
            core.Game = previous;
            PronounSet.DefaultPlayer = previousPronouns;
        }
        Console.WriteLine($"Recoilers: {scenarios} stock application scenarios, three status descriptions, original movement, timing, log and popup rules.");
    }
}
