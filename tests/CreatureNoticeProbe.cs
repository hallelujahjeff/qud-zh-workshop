using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Xml.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using Qud.API;
using XRL;
using XRL.Core;
using XRL.Rules;
using XRL.World;
using XRL.World.AI;
using XRL.World.Parts;
using XRL.World.Text;

internal static partial class QuestPreviewProbe
{
    private static GameObject creatureNoticeActor;
    private static GameObject temperatureReference;
    private static GameObject creatureNoticeLoot;
    private static Zone creatureNoticeZone;
    private static readonly List<GameObject> creatureDestroyed = new List<GameObject>();
    private static readonly List<GameObject> creaturePlaced = new List<GameObject>();
    private static string expectedNestBlueprint;
    private static LiquidVolume eitherOrLiquid;
    private static int eitherOrBooms;

    private static bool EitherOrFixtureLiquid(LiquidVolume __instance, ref string __result)
    {
        if (__instance != eitherOrLiquid)
            return true;
        __result = "{{C|盐水}}〔本轮〕";
        return false;
    }

    private static bool CaptureEitherOrBoom(PetEitherOr __instance)
    {
        if (__instance.ParentObject != creatureNoticeActor)
            return true;
        eitherOrBooms++;
        return false;
    }

    private static IEnumerable<CodeInstruction> EitherOrTriggerLog(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var instruction in instructions)
        {
            yield return instruction;
            if (instruction.operand is MethodInfo method && method.Name == nameof(IComponent<GameObject>.AddPlayerMessage))
            {
                yield return new CodeInstruction(OpCodes.Ret);
                yield break;
            }
        }
    }

    private static bool CaptureCreatureSound(GameObject __instance) => __instance != creatureNoticeActor;

    private static bool RememberCreatureDestroy(GameObject __instance, ref bool __result)
    {
        if (__instance != creatureNoticeActor)
            return true;
        creatureDestroyed.Add(__instance);
        __result = true;
        return false;
    }

    private static bool TemperatureReference(ref GameObject __result)
    {
        __result = temperatureReference;
        return false;
    }

    private static bool SelectFetchFixture(Zone __instance, ref List<GameObject> __result)
    {
        if (__instance != creatureNoticeZone)
            return true;
        __result = creatureNoticeLoot == null ? new List<GameObject>() : new List<GameObject> { creatureNoticeLoot };
        return false;
    }

    private static bool SelectStepLoot(ref GameObject __result)
    {
        __result = creatureNoticeLoot;
        return false;
    }

    private static bool CreateNestCreature(string Blueprint, ref GameObject __result)
    {
        if (expectedNestBlueprint == null)
            return true;
        Check(Blueprint == expectedNestBlueprint, "Nest chose a different blueprint.");
        __result = creatureNoticeLoot;
        return false;
    }

    private static bool PlaceCreatureFixture(Cell __instance, GameObject Object, ref GameObject __result)
    {
        if (__instance.ParentZone != creatureNoticeZone || Object != creatureNoticeLoot)
            return true;
        creaturePlaced.Add(Object);
        __result = Object;
        return false;
    }

    private static IEnumerable<CodeInstruction> PetResponseSlice(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        int first = code.FindIndex(op => op.LoadsConstant("PetResponse")) - 2;
        int after = code.FindIndex(op => op.LoadsConstant("Petting")) - 2;
        var result = new CodeInstruction(OpCodes.Ldc_I4_1);
        result.labels.AddRange(code[after].labels);
        return code.Skip(first).Take(after - first).Append(result).Append(new CodeInstruction(OpCodes.Ret));
    }

    private static void VerifyCreatureNotices(bool chinese, XRLCore core, GameObject player, GameObject creature, string workshop)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var text = AccessTools.TypeByName(ns + "CreatureNoticeText");
        if (text == null)
            return;
        var lookup = AccessTools.Method(text, "Lookup");
        var petPatch = AccessTools.TypeByName(ns + "PetResponseNoticePatch");
        var eitherOrRender = AccessTools.Method(AccessTools.TypeByName(ns + "EitherOrPetNoticePatch"), "Render");
        var eitherOrTrigger = AccessTools.Method(typeof(PetEitherOr), nameof(PetEitherOr.trigger));
        var chatPatch = AccessTools.TypeByName(ns + "ChatSpeechNoticePatch");
        var fetchPatch = AccessTools.TypeByName(ns + "FetchItemNoticePatch");
        var petMethod = AccessTools.Method(typeof(Pettable), nameof(Pettable.Pet));
        var fetchMethod = AccessTools.Method(typeof(Fetches), nameof(Fetches.HandleEvent), new[] { typeof(AIBoredEvent) });
        void Binding(MethodBase method, MethodInfo processor, int count)
            => Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(processor)) == count,
                "Unbound creature notice: " + method + "/" + processor.Name);

        Binding(AccessTools.Method(typeof(Consumer), nameof(Consumer.Consume)), lookup, 1);
        Binding(AccessTools.Method(typeof(LootOnStep), nameof(LootOnStep.HandleEvent), new[] { typeof(ObjectEnteredCellEvent) }), lookup, 2);
        Binding(AccessTools.Method(typeof(Nest), nameof(Nest.TurnTick)), lookup, 2);
        Binding(AccessTools.Method(typeof(SpawnVessel), nameof(SpawnVessel.Spawn)), lookup, 1);
        Binding(AccessTools.Method(typeof(Explores), nameof(Explores.Explore)), lookup, 1);
        Binding(fetchMethod, lookup, 1);
        Binding(fetchMethod, AccessTools.Method(fetchPatch, "Render"), 1);
        Binding(petMethod, AccessTools.Method(petPatch, "Response"), 1);
        Binding(eitherOrTrigger, eitherOrRender, 1);
        Binding(AccessTools.Method(typeof(PetEitherOr), nameof(PetEitherOr.explode)), eitherOrRender, 12);
        var chatMethod = AccessTools.Method(typeof(Chat), nameof(Chat.PerformChat), new[] { typeof(GameObject), typeof(bool) });
        Binding(chatMethod, AccessTools.Method(chatPatch, "Source"), 1);
        Binding(chatMethod, AccessTools.Method(chatPatch, "Speech"), 2);

        var fixture = new Harmony("hallelujahjeff.qud.zh.creature.fixture");
        var targets = new List<MethodBase>();
        void Prefix(MethodBase target, string probe)
        {
            fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), probe)));
            targets.Add(target);
        }
        var priorPhysics = (player.Physics, creature.Physics);
        var priorBrain = creature.Brain;
        var priorZone = core.Game.ZoneManager;
        var priorRandom = (Stat.Rnd, Stat.Rand, Stat.Rnd4);
        var zone = new Zone(80, 25) { ZoneID = "JoppaWorld.10.10.1.1.10" };
        core.Game.ZoneManager = new ZoneManager();
        var loot = new GameObject { Render = new Render { DisplayName = "{{Y|石筹}}" }, PronounSetName = "" };
        GC.SuppressFinalize(loot);
        loot.SetBlueprint(new GameObjectBlueprint { Name = "Creature notice loot fixture" });
        loot.GenderName = "neuter";
        foreach (var (obj, x) in new[] { (player, 4), (creature, 4), (loot, 7) })
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = zone.GetCell(x, 4) };
        creatureNoticeActor = visibleNarrationFixture = creature;
        creatureNoticeZone = zone;
        narrativeNames = new Dictionary<GameObject, string> {
            [player] = "旅人", [creature] = "{{G|软泥怪}}", [loot] = "{{Y|石筹}}",
        };
        try
        {
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.PlayWorldSoundTag)), nameof(CaptureCreatureSound));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Destroy)), nameof(RememberCreatureDestroy));
            Prefix(AccessTools.Method(typeof(Zone), nameof(Zone.GetObjectsReadonly), new[] { typeof(Predicate<GameObject>) }), nameof(SelectFetchFixture));
            Prefix(AccessTools.Method(typeof(EncountersAPI), nameof(EncountersAPI.GetAnItem)), nameof(SelectStepLoot));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Create), new[] { typeof(string) }), nameof(CreateNestCreature));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Slimesplatter)), nameof(CaptureCreatureSound));
            Prefix(AccessTools.Method(typeof(Cell), nameof(Cell.AddObject), new[] { typeof(GameObject), typeof(bool), typeof(bool),
                typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(string), typeof(string),
                typeof(GameObject), typeof(GameObject), typeof(GameObject), typeof(GameObject), typeof(List<GameObject>), typeof(IEvent) }), nameof(PlaceCreatureFixture));
            foreach (Type part in new[] { typeof(CryoZone), typeof(PyroZone) })
                Prefix(AccessTools.Method(part, "GetDescriptionReference"), nameof(TemperatureReference));
            fixture.Patch(petMethod, transpiler: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(PetResponseSlice))) {
                priority = Priority.Last
            });
            targets.Add(petMethod);

            string RawFrame(string raw, string scope, GameObject subject, GameObject obj = null)
                => GameText.VariableReplace((string)lookup.Invoke(null, new object[] { raw, scope }), subject, obj);
            void Log(string expected) => Check(stepOutput.Count == 1 && stepOutput[0].Message == expected,
                "Wrong creature log: " + stepOutput.FirstOrDefault().Message + " / " + expected);
            void Reset()
            {
                lastPopup = lastThreat = null;
                stepOutput.Clear();
            }

            var puddle = new GameObject();
            GC.SuppressFinalize(puddle);
            eitherOrLiquid = puddle.LiquidVolume = new LiquidVolume { ParentObject = puddle };
            Prefix(AccessTools.Method(typeof(LiquidVolume), "GetLiquidName"), nameof(EitherOrFixtureLiquid));
            Prefix(AccessTools.Method(typeof(PetEitherOr), nameof(PetEitherOr.boom)), nameof(CaptureEitherOrBoom));
            fixture.Patch(eitherOrTrigger, transpiler: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(EitherOrTriggerLog))) {
                priority = Priority.Last,
            });
            targets.Add(eitherOrTrigger);

            var eitherOr = new PetEitherOr { ParentObject = creature };
            var namesWithMarks = (narrativeNames[creature], narrativeNames[loot]);
            narrativeNames[creature] = namesWithMarks.Item1 + "〔本轮〕";
            narrativeNames[loot] = namesWithMarks.Item2 + "〔第2轮〕";
            var eitherOrCases = new (string Tail, object Detail)[] {
                ("开始闪烁。", null), ("向内塌缩。", null), ("被时间的锉刀磨进了石头里。", null),
                ("崩散成了一群甲虫。", null),
                ("被吸入了另一处时空。你在某条平行人生中的三件重要物品填补了留下的空洞。", null),
                ("分解成微粒，又重新聚合成了{{Y|石筹}}。", loot), ("的意识消散了。", null),
                ("的意识散入了{{Y|石筹}}、木门与石墙之中。", new List<string> { narrativeNames[loot], "木门", "石墙" }),
                ("化成了几滩{{C|盐水}}&y。", puddle), ("在幽冥的重压下折叠了一万亿次，周围的时空因此断裂。", null),
                ("化为一条力线。", null), ("化为一条常态之线。", null), ("化为一列植物。", null),
            };
            for (int i = 0; i < eitherOrCases.Length; i++)
            {
                var (tail, detail) = eitherOrCases[i];
                string output = (string)eitherOrRender.Invoke(null, new[] { "stock log", eitherOr, $"LOC-{4493 + i:000000}", detail });
                Check(output == (chinese ? "{{G|软泥怪}}" + tail + StatusMark : "stock log"), "Wrong Either/Or branch: " + output);
            }
            narrativeNames[creature] = namesWithMarks.Item1;
            narrativeNames[loot] = namesWithMarks.Item2;
            Reset();
            eitherOr.trigger();
            Log(chinese ? "{{G|软泥怪}}开始闪烁。" + StatusMark : "{{G|软泥怪}} starts to flicker.");
            Reset();
            creature.Brain = new Brain { ParentObject = creature };
            creature.Brain.Goals = new GoalStack(creature.Brain);
            AccessTools.Field(typeof(PetEitherOr), "type").SetValue(eitherOr, 9);
            eitherOrBooms = 0;
            eitherOr.explode();
            Log(chinese ? "{{G|软泥怪}}化为一条力线。" + StatusMark : "{{G|软泥怪}} is vectorized into a line of force.");
            Check(eitherOrBooms == 1, "Either/Or changed the original cleanup count.");
            creature.Brain = priorBrain;
            Console.WriteLine("Either/Or pet: thirteen original log sites, all templates, original trigger log and explode cleanup passed.");
            VerifyScavengingNotices(chinese, player, creature, loot, zone);

            var consumer = new Consumer { ParentObject = creature, SuppressCorpseDrops = false };
            narrativeDeaths = new List<(GameObject, string, string)>();
            foreach (var (x, place) in new[] { (7, "在东边"), (4, "") })
            {
                loot.Physics._CurrentCell = zone.GetCell(x, 4);
                Reset();
                consumer.Consume(loot);
                Log(chinese ? "{{R|{{G|软泥怪}}" + place + "吞掉了{{Y|石筹}}！}}" + StatusMark
                    : GameText.VariableReplace(consumer.Message, creature, loot));
            }
            Check(narrativeDeaths.Count == 2 && narrativeDeaths.All(death => death.Object == loot)
                && consumer.Message.Contains("verb:consume"), "Consumption changed its victim or stored configuration.");
            narrativeDeaths = null;

            var stepped = new LootOnStep { ParentObject = creature, RequiresAllied = false, NotIfHostile = false };
            narrativeDeaths = new List<(GameObject, string, string)>();
            creatureNoticeLoot = loot;
            foreach (bool reveals in new[] { true, false })
            {
                string raw = reveals ? stepped.SuccessMessage : stepped.FailMessage;
                string display = RawFrame(raw, "LootOnStep", creature, reveals ? loot : player);
                Check(display == (chinese ? "{{G|软泥怪}}弯折崩裂" + (reveals ? "，露出了{{Y|石筹}}。" : "了。") + StatusMark
                    : GameText.VariableReplace(raw, creature, loot)), "Wrong stepped-on message and item: " + display);
                stepped.Chance = reveals ? 100 : 0;
                Reset();
                creaturePlaced.Clear();
                stepped.HandleEvent(new ObjectEnteredCellEvent { Object = player, Cell = zone.GetCell(4, 4) });
                Check((reveals ? lastPopup : stepOutput.FirstOrDefault().Message) == (reveals ? display.Strip() : display)
                    && creaturePlaced.Count == (reveals ? 1 : 0) && narrativeDeaths.Last().Object == creature,
                    "Wrong native step result, destination or number of dropped items: " + lastPopup + "/" + stepOutput.FirstOrDefault().Message);
            }
            narrativeDeaths = null;
            var nest = new Nest { ParentObject = creature, NumberToSpawn = 0 };
            foreach (var (raw, display) in new[] {
                ("The nest collapses.", "巢穴坍塌了。"), ("The mirror shatters.", "镜面碎裂了。"), ("Custom nest breaks.", null),
            })
            {
                Reset();
                nest.CollapseMessage = raw;
                nest.TurnTick(0, 1);
                Log(chinese && display != null ? display + StatusMark : raw);
                Check(nest.CollapseMessage == raw && creatureDestroyed.Last() == creature, "Nest collapse changed the original field or action.");
            }
            Check(creatureDestroyed.Count == 3, "Nest collapse count changed.");
            foreach (var (blueprint, raw, display) in new[] {
                ("Giant Centipede", nest.SpawnMessage, "一条巨型蜈蚣从巢里爬了出来。"),
                ("Giant Beetle", "A giant beetle crawls out of the nest.", "一只巨甲虫从巢里爬了出来。"),
                ("Mirror Bug", "A mirror bug crawls out of the mirror.", "一只镜虫从镜面里爬了出来。"),
            })
            {
                Reset();
                creaturePlaced.Clear();
                expectedNestBlueprint = nest.BlueprintSpawned = blueprint;
                nest.SpawnMessage = raw;
                nest.SpawnCooldown = 1;
                nest.NumberToSpawn = 1;
                nest.TurnsPerSpawn = "3";
                nest.TurnTick(0, 1);
                Log(chinese ? display + StatusMark : raw);
                Check(nest.NumberToSpawn == 0 && nest.SpawnCooldown == 3 && creaturePlaced.SequenceEqual(new[] { loot }),
                    "Nest spawn amount, cooldown or generated blueprint changed.");
            }
            expectedNestBlueprint = null;

            creatureNoticeLoot = loot;
            expectedNestBlueprint = "Creature notice loot fixture";
            var spawner = new Spawner { ParentObject = creature, SpawnBlueprint = expectedNestBlueprint,
                SpawnChance = 100, SpawnCooldown = "3", SpawnAdjacent = false, PassAttitudes = false };
            foreach (var (verb, localized, english) in new[] { ("lay", "产下了", "lays"), ("slough", "身上脱落了", "sloughs") })
            {
                Reset();
                creaturePlaced.Clear();
                spawner.CurrentCooldown = 0;
                spawner.SpawnVerb = verb;
                spawner.Spawn(creature.CurrentCell);
                Check(spawner.CurrentCooldown == 3 && creaturePlaced.SequenceEqual(new[] { loot }) && stepOutput.Count == 1
                    && (chinese ? stepOutput[0].Message == "{{g|{{G|软泥怪}}" + localized + "{{Y|石筹}}。" + StatusMark + "}}"
                        : stepOutput[0].Message.Contains(english) && stepOutput[0].Message.Contains("{{Y|石筹}}")),
                    "Wrong stock spawn, cooldown, name or color: " + string.Join(", ", stepOutput));
            }
            expectedNestBlueprint = null;

            const string crystalline = "The crystalline eggs of =subject.t= swell and pop!";
            var vessel = new SpawnVessel { ParentObject = creature, SpawnTurns = 2, SpawnMessage = crystalline,
                SpawnAmount = "1", SpawnChance = 0, SpawnSound = null };
            Reset();
            int destroyed = creatureDestroyed.Count;
            vessel.Spawn(creature.CurrentCell);
            Check(stepOutput.Count == 0 && vessel.SpawnTurns == 1 && creatureDestroyed.Count == destroyed,
                "The vessel emitted before its stock timer was due.");
            string stockVessel = GameText.VariableReplace(crystalline, creature, null);
            vessel.Spawn(creature.CurrentCell);
            Log(chinese ? "{{G|软泥怪}}的晶卵膨胀并爆裂！" + StatusMark : stockVessel);
            Check(vessel.SpawnMessage == crystalline && creatureDestroyed.Count == destroyed + 1,
                "The vessel changed configuration or destruction.");
            Reset();
            vessel.SpawnMessage = null;
            vessel.SpawnVerb = "hatch";
            vessel.SpawnTurns = 1;
            vessel.Spawn(creature.CurrentCell);
            Log(chinese ? "{{G|软泥怪}}孵化了。" + StatusMark : "{{G|软泥怪}} hatches.");

            var detonate = AccessTools.Method(typeof(DeploymentGrenade), "DoDetonate");
            var stockDeployment = XDocument.Load(Path.Combine(workshop, "Items.xml"))
                .Descendants("object")
                .SelectMany(obj => obj.Elements("part").Where(part => (string)part.Attribute("Name") == "DeploymentGrenade")
                    .Select(part => ((string)obj.Attribute("Name"), (string)part.Attribute("ActivationVerb"))))
                .ToDictionary(row => row.Item1, row => row.Item2);
            foreach (var (kind, verb, translated) in new[] {
                ("StasisGrenade", "detonate", "爆炸了"), ("FireSupportGrenade", "deploy", "展开部署了"),
            })
            for (int mark = 1; mark <= 3; mark++)
            {
                string name = kind + mark;
                Check(stockDeployment.ContainsKey(name), "The Chinese blueprint is missing: " + name);
                CheckDeployment(chinese ? stockDeployment[name] : verb, translated);
            }
            CheckDeployment(new DeploymentGrenade().ActivationVerb, "爆炸了");
            CheckDeployment("activate", "启动了");
            CheckDeployment("unfurl", null);
            Console.WriteLine("Grenade activation: installed Chinese blueprint values for six variants, native defaults and configured fallback.");

            void CheckDeployment(string verb, string translated)
            {
                Reset();
                var device = new DeploymentGrenade { ParentObject = creature, ActivationVerb = verb, Count = "0", DustPuff = false };
                Check((bool)detonate.Invoke(device, new object[] { creature.CurrentCell, player, null, false })
                    && device.ActivationVerb == verb && stepOutput.Count == 1 && (chinese && translated != null
                        ? stepOutput[0].Message == "{{G|软泥怪}}" + translated + "！" + StatusMark
                        : stepOutput[0].Message.Contains(verb + "s")),
                    "Wrong configured deployment output: " + string.Join(", ", stepOutput));
            }

            var projectile = new Projectile { ParentObject = loot };
            string passing = ProjectileFlightText.Passing("a projectile whizzes", " past ",
                "from nearby", ".", loot, projectile);
            Check(projectile.PassByVerb == (chinese ? "嗖" : "whiz")
                && passing == (chinese ? "{{Y|石筹}}从附近嗖地掠过。" + StatusMark : "a projectile whizzes past from nearby."),
                "The native projectile default did not reach the existing pass-by output: " + passing);

            var explores = new Explores { ParentObject = creature };
            Reset();
            Check(!explores.Explore() && stepOutput.Count == 0, "An explorer without a leader emitted a message.");
            core.Game.ZoneManager.ActiveZone = zone;
            creature.Brain = new Brain { ParentObject = creature };
            ((GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(creature.Brain)).Set(player);
            Check(explores.Explore() && creature.Brain.HasGoal<XRL.World.AI.GoalHandlers.MoveTo>()
                && creature.Brain.HasGoal<XRL.World.AI.GoalHandlers.DelegateGoal>(), "Exploration lost its two original goals.");
            Log(chinese ? "{{G|软泥怪}}飘走了。" + StatusMark : GameText.VariableReplace(explores.ExploreMessage, creature));
            creature.Brain = new Brain { ParentObject = creature };
            var fetches = new Fetches { ParentObject = creature, SniffMessageChance = 100 };
            int seed = Enumerable.Range(0, 1000).First(index => new Random(index).Next(1, 101) <= 7);
            foreach (bool found in new[] { false, true })
            {
                Reset();
                Stat.Rnd = new Random(seed);
                creatureNoticeLoot = found ? loot : null;
                fetches.HandleEvent(new AIBoredEvent());
                string sniff = chinese ? "{{G|软泥怪}}&y嗅了嗅空气。" + StatusMark : GameText.VariableReplace(fetches.SniffMessage, creature);
                string fetch = chinese ? "{{G|软泥怪}}&y跑去取{{Y|石筹}}！" + StatusMark
                    : GameText.VariableReplace(fetches.FetchMessage, creature) + loot.GetDisplayName(Short: true, WithIndefiniteArticle: true, SecondPerson: true) + "!";
                Check(stepOutput.Select(entry => entry.Message).SequenceEqual(found ? new[] { sniff, fetch } : new[] { sniff })
                    && (creature.Brain.HasGoal<XRL.World.AI.GoalHandlers.GoFetch>() == found),
                    "Wrong fetch log, inferred item, or goal: " + string.Join(" / ", stepOutput));
            }
            creature.Brain = null;

            var pet = new Pettable { ParentObject = creature };
            foreach (var (raw, actor, expected) in new[] {
                ((string)null, player, "软泥怪呆呆地望着你。"),
                ((string)null, creature, "软泥怪呆呆地望着自己。"),
                ("{{emote|*xxxff*}}", player, "软泥怪发出一声「克嘶夫」。"),
                ("=subject.T= =verb:growl= softly.", player, "软泥怪低低地咆哮了一声。"),
                ("=subject.T= =verb:beep= and =verb:boop=.", player, "软泥怪发出一阵哔哔嘟嘟声。"),
            }.Concat(chinese ? new[] { ("=subject.name=呆呆地望着=object.name=。", creature, "软泥怪呆呆地望着自己。") }
                : Array.Empty<(string, GameObject, string)>()))
            {
                creature.SetStringProperty("PetResponse", raw, RemoveIfNull: true);
                Reset();
                Check(pet.Pet(actor), "Pet response branch did not finish.");
                string display = lastPopup ?? stepOutput.FirstOrDefault().Message;
                Check(chinese ? display == expected + StatusMark : display == GameText.VariableReplace(
                    raw == "{{emote|*xxxff*}}" ? "=subject.T= {{emote|*xxxff*}}." : raw ?? "=subject.T= =verb:stare= at =object.t= blankly.",
                    creature, actor, StripColors: true),
                    "Wrong pet response, speaker, or reflexive: " + display);
            }
            if (chinese)
            {
                var configured = new[] { "Creatures.xml", "HiddenObjects.xml" }
                    .SelectMany(path => XDocument.Load(Path.Combine(workshop, path)).Descendants("tag"))
                    .Where(tag => (string)tag.Attribute("Name") == "PetResponse")
                    .Select(tag => (string)tag.Attribute("Value")).Distinct().ToArray();
                Check(configured.Length == 19, "The Workshop pet-response inventory changed.");
                foreach (string raw in configured)
                {
                    creature.SetStringProperty("PetResponse", raw);
                    Reset();
                    pet.Pet(player);
                    string display = lastPopup ?? stepOutput.FirstOrDefault().Message;
                    Check(display?.Contains("软泥怪") == true && !display.Any(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z'),
                        "Workshop pet response did not reach the stock display: " + raw + " / " + display);
                }
            }
            creature.SetStringProperty("PetResponse", null, RemoveIfNull: true);

            VerifyCreatureChat(chinese, player, creature, workshop);
            var fuss = new MakeFussOnTaken { ParentObject = loot };
            Check(fuss.Action == (chinese ? "已发现" : "found"), "Existing discovery verb was not loaded.");
            Reset();
            fuss.MakeFuss(player);
            string fussText = lastThreat;
            Check(chinese ? fussText == "你发现了{{Y|石筹}}！" : fussText?.StartsWith("You have found ", StringComparison.Ordinal) == true,
                "Existing pickup scope was not used: " + fussText);

            var cold = new CryoZone { ParentObject = creature };
            var hot = new PyroZone { ParentObject = creature };
            foreach (var (initial, ending, start, stop, positive, negative) in new (string, string, Action, Action, string, string)[] {
                (cold.StartMessage, cold.StopMessage, cold.Started, cold.Stopped, "骤然腾起一片寒雾！", "的寒雾散去了。"),
                (hot.StartMessage, hot.StopMessage, hot.Started, hot.Stopped, "的空气被热浪扭曲了！", "的热浪平息了。"),
            })
            {
                temperatureReference = null;
                Reset();
                start();
                stop();
                Check(lastThreat == null, "An unseen temperature change emitted a log.");
                temperatureReference = creature;
                foreach (var (x, place) in new[] { (4, "此处"), (7, "东边") })
                {
                    creature.Physics._CurrentCell = zone.GetCell(x, 4);
                    Reset();
                    start();
                    Check(lastThreat == (chinese ? place + positive + StatusMark : GameText.VariableReplace(initial, creature))
                        && lastThreatOptions.AlwaysVisible, "Wrong temperature start or display flags: " + lastThreat);
                    Reset();
                    stop();
                    Check(lastThreat == (chinese ? place + negative + StatusMark : GameText.VariableReplace(ending, creature))
                        && lastThreatOptions.AlwaysVisible, "Wrong temperature end or display flags: " + lastThreat);
                }
            }
        }
        finally
        {
            foreach (var method in targets)
                fixture.Unpatch(method, HarmonyPatchType.All, fixture.Id);
            (player.Physics, creature.Physics) = priorPhysics;
            creature.Brain = priorBrain;
            core.Game.ZoneManager = priorZone;
            (Stat.Rnd, Stat.Rand, Stat.Rnd4) = priorRandom;
            creatureNoticeActor = temperatureReference = creatureNoticeLoot = visibleNarrationFixture = null;
            creatureNoticeZone = null;
            expectedNestBlueprint = null;
            eitherOrLiquid = null;
            creatureDestroyed.Clear();
            creaturePlaced.Clear();
            narrativeNames = null;
            narrativeDeaths = null;
            stepOutput.Clear();
        }
        System.Console.WriteLine("Creature notices: consume, both step results, nest spawn and collapse, explores and fetch, pet, chat, pickup and four temperatures verified.");
    }

    private static void VerifyScavengingNotices(bool chinese, GameObject player, GameObject npc, GameObject loot, Zone zone)
    {
        var render = AccessTools.Method(typeof(ScavengingNoticePatch), "Render");
        var original = AccessTools.Method(typeof(Garbage), nameof(Garbage.AttemptRifle));
        var instructions = PatchProcessor.GetCurrentInstructions(original);
        var keys = instructions.Select((op, i) => (op, i)).Where(pair => pair.op.Calls(render))
            .Select(pair => (string)instructions[pair.i - 1].operand);
        Check(keys.SequenceEqual(new[] { "Note", "Found", "Found", "Empty", "Seen", "Unseen" }),
            "A scavenging renderer was not bound to its stock branch.");
        var location = zone.GetCell(7, 4);
        var from = zone.GetCell(6, 5);
        var map = new JournalMapNote { Text = "{{W|地点}}〔本轮〕" };
        var clue = new JournalObservation { Text = "{{W|线索}}〔第2轮〕" };
        string Message(GameObject actor, Cell origin, GameObject item, IBaseJournalEntry note, string key) =>
            ScavengingNoticePatch.Render("stock scavenging", actor, loot, location, origin, item, note, key);
        foreach (var (rendered, expected) in new[] {
            (Message(player, from, npc, null, "Found"), "你翻找了东北边的{{Y|石筹}}，找到了{{G|软泥怪}}。" + StatusMark),
            (Message(player, location, npc, null, "Found"), "你翻找了{{Y|石筹}}，找到了{{G|软泥怪}}。" + StatusMark),
            (Message(player, location, null, null, "Empty"), "{{K|你翻找了{{Y|石筹}}，什么也没找到。}}" + StatusMark),
            (Message(npc, from, null, null, "Seen"), "{{G|软泥怪}}翻找了自己东北边的{{Y|石筹}}。" + StatusMark),
            (Message(npc, from, null, null, "Unseen"), "有人翻找了东北边的{{Y|石筹}}。" + StatusMark),
            (Message(player, location, null, map, "Note"), "你翻找了{{Y|石筹}}，从零碎的线索中找到了这处地点。" + StatusMark + "\n\n{{W|地点}}"),
            (Message(npc, from, null, clue, "Note"), "{{G|软泥怪}}翻找了自己东北边的{{Y|石筹}}，从零碎的线索中得出了以下结论。" + StatusMark + "\n\n{{W|线索}}"),
        })
            Check(rendered == (chinese ? expected : "stock scavenging"), "Wrong scavenging result: " + rendered + " / " + expected);
        Console.WriteLine("Scavenging: six native display sites and found, empty, visible, hidden, directional and journal note rendering passed.");
    }

    private static void VerifyCreatureChat(bool chinese, GameObject player, GameObject creature, string workshop)
    {
        var chat = new Chat { ParentObject = creature };
        string NameLine(string line) => chinese ? "{{G|软泥怪}}说道：{{|「" + line + "」}}" + StatusMark
            : creature.Does("say") + ", '{{|" + line + "}}'.";
        void Speak(string raw, params string[] expected)
        {
            chat.Says = raw;
            stepOutput.Clear();
            chat.PerformChat(creature, false);
            Check(stepOutput.Select(entry => entry.Message).SequenceEqual(expected) && chat.Says == raw, "Wrong dialogue order or formatting: " + string.Join(" / ", stepOutput));
        }

        Speak("Hi!", NameLine(chinese ? "你好！" : "Hi!"));
        Speak("@first~[stage direction]~last", NameLine("first"), "stage direction", NameLine("last"));
        const string stageDirection = "[Shekhinah turns toward you, His arms wide.]";
        Speak(stageDirection, chinese ? "舍金纳转向你，双臂张开。" + StatusMark : stageDirection[1..^1]);
        if (chinese)
            Speak("［舍金纳转向你，双臂张开。］", "舍金纳转向你，双臂张开。" + StatusMark);
        const string clone = "*You make small talk with =player.reflexive=.";
        Speak(clone, chinese ? "你和自己闲聊了几句。" + StatusMark : GameText.VariableReplace(clone[1..], creature));
        chat.ShowInShortDescription = true;
        Speak("招牌内容", chinese ? "{{G|软泥怪}}上写着：{{|「招牌内容」}}" + StatusMark : NameLine("招牌内容"));
        foreach (int seed in new[] { 1, 2, 3, 4 })
        {
            Stat.Rand = new Random(seed);
            Stat.Rnd = new Random(seed);
            string line = new[] { "first", "last" }.GetRandomElement();
            var next = (Stat.Rand.Next(), Stat.Rnd.Next());
            Stat.Rand = new Random(seed);
            Stat.Rnd = new Random(seed);
            var description = new GetShortDescriptionEvent();
            chat.Says = "first~last";
            chat.HandleEvent(description);
            string displayed = description.Infix.ToString();
            Check(chinese ? displayed == "\n上面写着「" + line + "」" + StatusMark + "\n" : displayed.Contains("'" + line + "'"),
                "Chat description picked or rendered a different line: " + displayed);
            Check(next == (Stat.Rand.Next(), Stat.Rnd.Next()), "Chat description changed the original random draw.");
        }
        chat.ShowInShortDescription = false;
        lastPopup = null;
        chat.Says = "Hi!";
        chat.PerformChat(player, true);
        Check(lastPopup == NameLine(chinese ? "你好！" : "Hi!"), "Chat popup did not reuse the log translation: " + lastPopup);
        if (chinese)
        {
            var assets = new[] { "Furniture.xml", "HiddenObjects.xml", "Walls.xml" }.SelectMany(name =>
                XDocument.Load(Path.Combine(workshop, name)).Descendants("part")
                    .Where(node => (string)node.Attribute("Name") == "Chat" && node.Attribute("Says") != null)).ToArray();
            Check(assets.Length == 85, "The Workshop object chat inventory changed.");
            foreach (var asset in assets)
            {
                chat.Says = (string)asset.Attribute("Says");
                chat.ShowInShortDescription = (bool?)asset.Attribute("ShowInShortDescription") == true;
                stepOutput.Clear();
                chat.PerformChat(creature, false);
                Check(stepOutput.Count > 0 && stepOutput.All(line => !line.Message.Contains(" says, ") && !line.Message.Contains(" reads, ")),
                    "Workshop object text kept an English wrapper: " + chat.Says);
                if (chat.ShowInShortDescription)
                {
                    var description = new GetShortDescriptionEvent();
                    chat.HandleEvent(description);
                    var display = description.Infix.ToString();
                    Check(display.Length > 0 && !display.Contains("It reads") && !display.Contains("It bears"),
                        "Workshop object inspection kept an English wrapper: " + display);
                }
            }
        }
    }
}
