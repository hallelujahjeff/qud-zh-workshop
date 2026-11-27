"""Stage the remaining reviewed replica, ritual and reward resources."""

import re
from copy import deepcopy
from xml.etree import ElementTree as ET

from .native_template_catalog import merged_xml, source_index, value
from .quest_catalog import CLEAN
from .standalone_resources import PROJECTILE_MESSAGES, PROJECTILE_STOCK_MESSAGES
from .status_notice_catalog import MARK

PREFIX = "QudL10n.RightPanelLog."
PILGRIM_SCOPE = "QudL10n.DialogueFaction.Pilgrim"
VILLAGE_INTRODUCTIONS = "QudL10n.DialogueFaction.VillageIntroduction"
THAH_COMMENTARY = "QudL10n.DialogueFaction.Thah"
CULT_ROLES = "QudL10n.DialogueFaction.CultRole"
ASTERISK_NAME = "PointedAsteriskBuilder BuildAsteriskName"
REPUTATION_DESCRIPTION = "GivesRep Description Suffix"
DIALOGUE_TITLES = "QudL10n.DialogueFaction.Titles"
REPUTATION_REASONS = "QudNativeReview GivesRep Message"
REPUTATION_REASON_DISPLAY = "QudL10n.DialogueFaction.ReputationReason"
MERCHANT_DIALOGUE = {"Village merchant conversation intro", "Village merchant conversation prompt",
                     "VillageBase AddVillagerConversation default response"}
HERO_TITLES = "QudL10n.DialogueFaction.SavedHeroTitle"
GODHED_STYLES = {
    "QudNativeReview Name Style Godhed Hero " + part for part in ("Title", "Epithet", "Honorific")
}
TOMB_PILGRIM_NAME = "QudL10n.LOC-011632"
TOMB_GREETING = ("QudL10n.DialogueFaction.Generated", "TombCultistGreeting")
DANCE_CONVERSATION = ("QudL10n.DialogueFaction.DanceRitual", "BusyDancing")
FUNGAL_LIMB_SCOPES = {"QudL10n.Character.FungalInfection", "FungalSporeInfection Effect Choose Limb Prompt",
                      "FungalSporeInfection Effect Choose Limb No Options Player Popup"}
BERATE = "QudL10n.Character.Berate"
OPPORTUNE_ATTACKS = "QudL10n.Character.OpportuneAttacks"
CRYPT_WALL = "QudL10n.WorldExploration.CryptWall"
TRAVEL_ENCOUNTER = "QudL10n.WorldExploration.TravelEncounter"
REGIONAL_CREATURE = "QudL10n.WorldExploration.RegionalCreature."
EXPLORATION_FEEDBACK = "QudL10n.WorldExploration.Feedback"
RING_GATE = "QudL10n.WorldExploration.RingGate"
SHRINE_LIQUID = "QudL10n.WorldExploration.Desecration"
SHRINE_LIQUID_NEEDS = ("Shrine Desecrate needs liquids", "You need a dram of =liquids.either.or= to desecrate a shrine.")
JOURNAL_CATEGORIES = {"QudL10n.QuestJournal.JournalCategory", "QudL10n.QuestJournal.MissingCategory"}
RECLAMATION = "QudL10n.QuestJournal.Reclamation"
QUEST_REWARD = "QudL10n.QuestJournal.RewardChoice"
OPENING_COLOR = "QudL10n.QuestJournal.OpeningColor"
COMBAT_DISPLAY = {"QudL10n.CombatDamage.MissingLimbs", "QudL10n.CombatDamage.SeekerRank",
                  "QudL10n.CombatDamage.SeveredLimb"}
SULTAN_OBJECTS = {"QudL10n.HistoricalText.SultanSurface", "QudL10n.LOC-011637"}
SONNET = "QudL10n.HistoricalText.EskhindSonnet"
SONNET_INPUT = "EskhindSonnetBook "
CHECKPOINT_RETIRE = ("QudL10n.Results.CheckpointRetire", "Retire")
WORKSHOP_UPLOADER = "QudL10n.DebugTools.WorkshopUploader"
MAP_EDITOR = "QudL10n.DebugTools.MapEditor"
MAP_EDITOR_MENUS = "QudL10n.DebugTools.MapEditorMenus"
DIALOG_BUTTONS = "QudL10n.DebugTools.CommonDialogButton"
WISH_DISPATCH = "QudL10n.DebugTools.WishDispatch"
WISH_OPTION_TEST = WISH_DISPATCH + ".OptionTest"
WISH_REPORT = "QudL10n.RightPanelLog.Wish.Report"
WISH_DIAGNOSTICS = PREFIX + "Wish"
WISH_DIAGNOSTIC_KEYS = {
    "AddFollower", "AttachedBodyPart", "FixedBodyPart", "IntegralBodyPart", "RemoveFollower",
    "BlueprintDisplay", "BooleanState", "CalmNo", "CalmYes",
    "CellLiquid", "CoolmodeNo", "CoolmodeYes", "EmptyState",
    "ExcludedBlueprint", "FailedBodyRebuild", "GainMutationPointsNo", "GainMutationPointsYes",
    "GodmodeNo", "GodmodeYes", "IgnorePlayerNo", "IgnorePlayerYes",
    "InvalidRenderLayer", "ListTags", "MarkOfDeathNo", "MarkOfDeathValue",
    "MarkOfDeathYes", "MissingBodyPart", "MissingIntegerProperty", "MissingModification",
    "MissingStringProperty", "PartMissing", "PartPresent", "PlayerBlueprint",
    "PopulationStart", "PopulationWithHint", "PopulationWithoutHint", "RemovedPart",
    "RenderLayer", "StatBase", "StatBonus", "StatPenalty",
    "StringState", "ToggleState", "UnflaggedBlueprint", "ZoneCell",
}
WISH_DIAGNOSTIC_REPORTS = {
    "BodyParts", "Builders", "CP437", "FarmerBlueprints", "ZoneParts", "Cooldown", "EventPool", "FoundObject",
    "GrammarNumber", "GrammarSummary", "GrammarYes", "GrammarNo", "MissingObject", "ZoneName",
    "Destination", "Duplicate", "GateCount", "GateReport", "GateRing2", "GateRing3", "GateRing4", "MissingGateRing2",
    "MissingGateRing3", "MissingGateRing4", "ModInfo", "NamingChance", "NoDestination", "NoDuplicates", "NoGates", "NoSecants",
    "Recipe", "Secants", "Snapshot", "SnapshotLists", "SnapshotProperties", "SnapshotTitle", "Weather", "ZoneID",
    *(f"GrammarField{i}" for i in range(22)),
}
WISH_WORSHIP = WISH_DIAGNOSTICS + ".Worship"
WISH_DIAGNOSTIC_STATEMENTS = {1298, 1304, 1325, 1326, 1327, 1328, 1336, 1359, 1392, 1402, 1435, 1446, 1449, 1505, 1506}
DEBUG_TOOL_DISPLAYS = {"QudL10n.DebugTools.Touch", "QudL10n.DebugTools.GeometryExample",
                       "QudL10n.DebugTools.DeferredDisplay", "QudL10n.DebugTools.DeferredDisplay.WishOptions",
                       "QudL10n.DebugTools.Performance", "QudL10n.DebugTools.WishAndVariables",
                       "QudL10n.DebugTools.Population", "QudL10n.DebugTools.BlueprintFinder", PREFIX + "AudioDiagnostics"}
DEBUG_REPORTS = "QudL10n.DebugTools.Reports"
DEBUG_REPORT_KEYS = {
    "Hotloading game configuration...", "Ok", "Sonnet Test", "NoConnectionObject", "Reloading strings, please wait...",
    "Reload complete!", "Testing all replacers... please wait, this will take a second...",
    "Testing lang replacers... please wait, this will take a second...", "Temporarily Disabled",
}
ERROR_POPUP_CAPTIONS = {(PREFIX + "LOC-000078", "ModError"), (PREFIX + "LOC-000083", "StackError"),
                        (PREFIX + "LOC-000085", "ExceptionError"), (PREFIX + "LOC-000087", "LoggedException")}
FACTORY_STATISTIC_SCOPES = {f"{PREFIX}LOC-{loc:06d}" for loc in (835, 956, 957, 958, 993, 14442, 14443, 14444)}
WORLD_REPORT_SCOPES = {"QudL10n.DebugTools.BiomeDistribution",
                       *(f"{PREFIX}LOC-{loc:06d}" for loc in (1525, 1526, 1527, 1529, 1530, 1554, 1556))}
BRAIN_DIAGNOSTIC_SCOPES = {"QudL10n.DebugTools.Attitude", PREFIX + "LOC-002495", PREFIX + "LOC-002501"}
WARM_EFFECT_WISH_SCOPES = {PREFIX + "LOC-014408", PREFIX + "LOC-014412"}
DEBUG_DEATH_PROMPT = ("CheckpointingSystem ReallyWantToDie", "DEBUG: Do you really want to die?")
FINAL_WISH_SCOPES = {"QudL10n.DebugTools.Corpus",
                     *(f"{PREFIX}LOC-{loc:06d}" for loc in (1243, 2767, 2800, 4457, 6497, 6641))}
FINAL_DANCE_KEYS = ("RitualChoice", "Attack", "Mimic", "Mirror")
MAP_EDITOR_FORMATS = {
    "Brush": ("Brush: {0}", ("brush",)),
    "Hover": ("Mouse Position: {0}, {1}", ("x", "y")),
    "SelectionEmpty": ("Selected Cell: none", ()),
    "SelectedCell": ("Selected Cell: {0}, {1}", ("x", "y")),
    "SelectedRange": ("Selected Cell: {0}, {1} - {2}, {3}", ("left", "top", "right", "bottom")),
    "BrushRegion": ("{0}x{1} brush, {2} objects", ("width", "height", "count")),
}
MAP_BRUSH_FRAGMENTS = {(MAP_EDITOR, " objects"), (MAP_EDITOR, MAP_EDITOR_FORMATS["BrushRegion"][0])}
HISTORIC_OBJECT_GENERATION = {"HistoricEvent NewGovernment founderName",
                              "HistoricEntity BecomesKnownFor historic item name",
                              "HistoricEntity BecomesKnownFor item refname for spice"}
IDENTIFICATION = (PREFIX + "LOC-000819", PREFIX + "LOC-000820")
SAVE_MISSING = PREFIX + "LOC-006574"
PART_INTERACTIONS = {
    (PREFIX + "LOC-002685", "NoEffect"),
    (PREFIX + "LOC-002909", "Lost"),
    ("QudL10n.LOC-003068", "You melt through the floor and descend with your meal."),
    (PREFIX + "LOC-003100", "You step on =objectName1= and vibrate through spacetime."),
    (PREFIX + "LOC-003101", "Activated"),
    (PREFIX + "LOC-003253", "NoNeed"),
    (PREFIX + "LOC-003254", "NoStock"),
    (PREFIX + "LOC-003465", "Imploded"),
    (PREFIX + "EngulfingDescends", "Swallowed"),
}
CONFIGURED_COMBAT_SCOPES = {
    PREFIX + "BlowAwayGas", PREFIX + "TimeCubeProtection", PREFIX + "LOC-003937",
    "DestroyOnUnequip Default Message", "DestroyOnUnEquipMessage Popup Message",
    "QudNativeReview LifeSaver Message", "QudNativeReview NephalProperties PhaseMessage", "QudNativeReview SplitOnDeath Message",
    "PortableWall default Message",
    "PortableWall default DeployingWhat (used in title bar when picking tiles)",
}
BLACK_MOTE_MESSAGES = {
    "CancelRangedAttacks": (
        "=subject.T= =verb:swallow= =object.t=!", "=subject.T= =verb:吞下= =object.t=！",
        "=subject.name|reviewZhWithoutMark=吞没了=object.name|reviewZhWithoutMark=！",
    ),
    "RandomLongRangeTeleportOnDamage": (
        "=subject.T= =verb:stumble= into =object.t=!", "=subject.T= =verb:踉跄= 撞上了 =object.t=！",
        "=subject.name|reviewZhWithoutMark=踉跄着撞进了=object.name|reviewZhWithoutMark=！",
    ),
}
NECTAR_SCOPE = PREFIX + "Nectar"
NIGHT_VISION_SCOPE = PREFIX + "NightVisionInterrupted"
CLOCKWORK_SCOPE = PREFIX + "LOC-004523"
CLOCKWORK_COMPONENT = PREFIX + "ClockworkBreakage"
OVERLAND_BLOCK_SCOPE = PREFIX + "OverlandBlockMessage"
VILLAGE_SACRED_THING = PREFIX + "VillageSacredThing"
WATER_RITUAL_CURSE = PREFIX + "LOC-003107"
REGENERATION = PREFIX + "LOC-000870"
UBERNOSTRUM = "QudL10n.LOC-007126"
QUEST_STEP_ERROR = PREFIX + "LOC-000416"
LOAD_ERROR_SUMMARY = (
    "Popup DisplayLoadError OneError",
    "There =errorCount.ifPlural:were:was= =errorCount.things:error= while loading this =loadable=.",
)
BAETYL_OFFER = "RandomAltarBaetyl Offer Message"
EXPANDED_SLOTS = "QudL10n.ItemEquipment.RelicSlots"
DEVICE_MENU = "QudL10n.ItemEquipment.StockDeviceAction"
STATUE_NAME = "QudL10n.ItemEquipment.GeneratedName.Statue"
MINER_NAME = "QudL10n.ItemEquipment.GeneratedName.Miner"
REVEALED_TERRAIN = "QudL10n.ItemEquipment.GeneratedName.RevealedTerrain"
WALL_SNAPSHOT = "QudL10n.ItemEquipment.GeneratedName.WallSnapshot."
LIQUID_SURFACE = "QudL10n.ItemEquipment.Device.LiquidAdjective."
STRIDE_EXTRUSION = ("StrideMason (Step Sowers) Extrude", "=subject.Does:extrude= =object.a.name=!")
SLUDGE_NAME = "QudL10n SoupSludge complete name"
MINE_INTERACTION = "QudL10n.ItemEquipment.Crafting.Deployment"
INFLUENCE_FAILURE = "QudL10n.ItemEquipment.Interaction.Influence"
INVALID_OBJECT = "QudL10n.ItemEquipment.InvalidObject"
POLYP_LEGACY_NAME = "QudL10n.ItemEquipment.GeneratedName.Polyp"
POLYP_CLAUSE = "PluckablePolyp Display With Clause"
DESCRIPTION_WITH_CLAUSE = "DescriptionBuilder Multiple With Clause"
CHERUB_NAME = "QudL10n.LOC-011547"
CHERUB_BASE = "QudNativeReview Cherub Base Name"
CHERUB_DESC = "QudL10n.ItemEquipment.CherubDescription."
HEXACHERUB = "QudL10n.ItemEquipment.GeneratedName.Hexacherub."
CHERUB_RULES = "QudL10n.ItemEquipment.CherubRules"
ROBOTICIZED = "QudL10n.ItemEquipment.GeneratedName.Roboticized"
STORED_ADJECTIVE = "QudL10n.ItemEquipment.GeneratedName.StoredAdjective"
SIZE_ADJECTIVE = "QudL10n.ItemEquipment.SizeAdjective"
ELECTRICAL_SUPPLY_TITLE = (
    "ElectricalDischargeLoader SupplyWithCell PickOption",
    "Select =already.sign:one:another= of your cells to supply =object.the.name= with, if desired.",
)
ASCENSION_STORY = "QudL10n.QuestJournal.Ascension"
ASCENSION_WAIT = "Do you want to wait until the ascent is done?"
ASCENSION_PARTY = PREFIX + "LOC-001543"
ASCENSION_CONFIRM = PREFIX + "AscensionCableConfirmation"
ASCENSION_CABLE_FAILURES = {PREFIX + "LOC-" + loc for loc in ("003400", "003401", "003407", "003408")}
GOLEM_COMPLETION_RAW = "With the help of Pax Klanq and the Barathrumites, you constructed =golem.a.name= to climb the Spindle."
GOLEM_DESCRIPTION = "QudL10n.QuestJournal.GolemDescription"
GOLEM_FEATURES = GOLEM_DESCRIPTION + ".Features"
GOLEM_LIQUIDS = GOLEM_DESCRIPTION + ".Liquid."
GOLEM_SKILLS = GOLEM_DESCRIPTION + ".Skill."
GENERATED_BLUEPRINT_NAME = "QudL10n.ItemEquipment.GeneratedName.Blueprint."
DISGUISE = "QudL10n.ItemEquipment.GeneratedName.Disguise"
DISGUISE_SCOPES = {
    "ModDisguise Mod DisplayName", "ModDisguise Not Familiar", "ModDisguise Popup Title",
    "ModDisguise DisplayName Clause No Blueprint", "ModDisguise Already Wearing",
    "ModDisguise Description", "ModDisguise Instance Description Part1", "ModDisguise Instance Description Reputation Lines",
    "Disguise Blueprint Default Display",
}
TRAINING_BOOK = "QudL10n.ItemEquipment.TrainingBook"
GRAFT_ADJECTIVES = "QudL10n.ItemEquipment.GraftekGraft"
GRAFT_DETAILS = "QudL10n.LOC-007735"
TRANSMUTATION_TERM = "QudL10n.ItemEquipment.TransmutationTerm"
MUTATION_SNAPSHOT = "QudL10n.ItemEquipment.MutationSnapshot"
MUTATION_RULE = "ModImprovedMutationBase Description"
TRANSMUTATION_FRAMES = {"ModTransmuteOnHit Description", "ModTransmuteOnHit Description Small Chance"}
REACTION_SCOPES = {
    PREFIX + "LOC-" + loc for loc in
    ("002574", "003005", "003006", "003007", "003008", "003009", "003010", "003011", "003292", "003293")
} | {PREFIX + "MedassistLoad"}
CONK = PREFIX + "CudgelConk"
ADJUNCT = "GameObject.GetDisplayName adjunct noun "
ARTICLE = "GameObject.GetDisplayName prepend article-like "
DEPLOYMENT_SOURCE = "HallelujahJeff.QudZh.DeploymentSource."
TURRET_OVERRIDE = "QudL10n.ItemEquipment.GeneratedName.Turret.Override"
DEPLOYMENT_NAME_SCOPES = {
    "QudL10n.LOC-011610", "QudL10n.LOC-011619", PREFIX + "LOC-001211", "Mine State Adjective", "QudL10n.LOC-008124",
}
FOOD_RESULT = PREFIX + "FoodResult"
FOOD_FLAVOR = PREFIX + "FoodFlavor"
FOOD_BLUEPRINT_FLAVOR = "HallelujahJeff.QudZh.FoodFlavor."
FOOD_SCOPE = {
    FOOD_RESULT, FOOD_FLAVOR, "QudL10n Food Default Message", "QudL10n Food Eat Result",
    "QudL10n.ItemEquipment.Interaction.Food", "QudL10n.LOC-014689",
}
CATEGORY_FRAME = "Replacer =GameObject.this.category="
RECOVERY_HEAL = "GameObject Heal Message"
RECOVERY_LOSS = PREFIX + "LOC-000856"
RECOVERY_BLEED = PREFIX + "Bleeding"
RECOVERY_SCOPE = {RECOVERY_HEAL, RECOVERY_LOSS, RECOVERY_BLEED, "Firefighting On Self", "Firefighting On Other"}
RECOVERY_BLEED_ACTIONS = {"LOC-001774": "Start.Another", "LOC-001779": "Start.Single", "LOC-001785": "Stop.Single"}
RECOVERY_NARRATIVE = "HallelujahJeff.QudZh.Narrative"
SLEEP = "QudL10n.ItemEquipment.Sleep"
SLEEP_TITLE = "QudL10n.TMP-G300-001-BED-TITLE"
SLEEP_TIME = "QudL10n.TMP-G300-001-BED-TIME"
CHAIR = "QudL10n.ItemEquipment.Interaction.Chair"
CLONE = "QudL10n.ItemEquipment.Interaction.Clone"
CLONE_NAME = "QudL10n.ItemEquipment.GeneratedName.Clone"
FIREFIGHTING_ALERTS = "QudL10n.LOC-001161"
SURVIVAL_DISPLAY = {SLEEP: 11, SLEEP_TITLE: 1, SLEEP_TIME: 1, CHAIR: 10, FIREFIGHTING_ALERTS: 5, CLONE: 8}
POWER_SWITCH = PREFIX + "PowerSwitch"
POWER_DEVICE = "QudL10n.ItemEquipment.Device.PowerSwitch"
POWER_FAILURE = "QudL10n.ItemEquipment.Device.PowerFailure"
POWER_STATUS = "ActivePartStatus StatusPhrase"
POWER_STATES = (
    "{{W|disabled by electromagnetic pulse}}", "{{K|unpowered}}", "{{K|unfueled}}",
    "{{g|disabled by fuel contamination}}", "{{K|switched off}}", "{{b|still warming up}}", "{{r|nonfunctional}}",
)
PROCESSING = PREFIX + "ProcessingEquipment"
THROWN_IMPACT = PREFIX + "ThrownImpact"
TONIC_USE = PREFIX + "TonicUse"
TONIC_TARGET = "QudL10n.ItemEquipment.Interaction.Tonic"
TONIC_TARGET_KEYS = (
    "ApplySelf", "BrokenDose", "CannotConsume", "CannotReach", "FeedSelf", "NoOneToApplyTo", "NoOneToFeed",
    "OutOfPhase", "PickTonicTarget", "RefuseApplicator", "RefuseFood", "RobotImmune", "RustedDose",
)
PROCESSING_COUNTED = "=actorName==actorVerb= =sourceName= into =count= =serving= of =resultName=."
PROCESSING_KEYS = {
    "Preserve": ("QudL10n.LOC-003449", PROCESSING_COUNTED),
    "MillPreserve": ("QudL10n.LOC-003463", PROCESSING_COUNTED),
    "MillTransform": ("QudL10n.LOC-003463", "=actorName==actorVerb= =sourceName= into=resultName=."),
    "Reclaim": ("QudL10n.LOC-003466", "=reclaimerAction= =corpseName=."),
}
END_LOOKUPS = {
    CATEGORY_FRAME, "MainMenu Language", "MainMenu Version Label", "MainMenu Language Select Popup",
    "MainMenu Language Select Popup Intro", "FindASiteDynamicQuestTemplate locate step text",
    "FindASiteDynamicQuestTemplate located choice",
}
RELIC_NAMES = "HallelujahJeff.QudZh.RelicNames"
ITEM_NAMING = "QudL10n.ItemEquipment.Naming"
NAMING_KEYS = (
    "Enter a name.", "NameByQualities", "Choose a random name from your own culture.", "NameFromKillCulture",
    "NameFromInfluenceCulture", "RenameTitle", "EnterName", "ChooseNameColor", "NameOnlyItem",
    "You swell with the inspiration to name an item.", "What would you like to name?", "nothing",
)
RELIC_NAME_CONTEXTS = {
    "Faction Heirloom Name", "RelicGenerator Name", "RelicGenerator Name By Region",
    "RandomAltarBaetyl Bestowal Item Name (namedRuin)", "RandomAltarBaetyl Bestowal Item Name (creature/person)",
}
RITUAL = {PREFIX + "LOC-001" + suffix for suffix in ("698", "699", "700", "701")}
LEAD = PREFIX + "GossipLeadIn"
BAETYL = PREFIX + "RandomAltarBaetyl"
BAETYL_FRAMES = {
    "RandomAltarBaetyl": "PETTY MORTAL! BRING ME =demand|upper=, AND I SHALL REWARD YOU WITH =reward|upper=.",
    "RandomAltarBaetyl Journal Entry": 'A baetyl demanding "=demand=" and promising "=reward=".',
}
REPLICA = {PREFIX + "EvilTwin.Miniature", PREFIX + "EvilTwin.Shadow"}
CONSUMED = PREFIX + "ConsumedDeath"
TINKERING = PREFIX + "Tinkering"
REPAIR = (
    "You're too confused to do that.", "You can't repair with hostile creatures nearby.",
    "OutOfReach", "OutOfPhase", "NotUnderstood", "CannotRepair", "InsufficientBits", "ConfirmCost",
    "Repaired", "Bits", "RepairProgress", "RepairFailed", "Broken", "Disarmed", "DisarmProgress",
)
DISASSEMBLY = "Disassembly"
DISASSEMBLY_ENTRY = "QudL10n.ItemEquipment.Disassembly"
SCHEMATICS = tuple("QudL10n.ItemEquipment.Crafting.Schematic." + kind + "." for kind in ("Build", "Mod"))
DISK_SKILLS = "QudL10n DataDisk Skill Fallback"
DISK_DISPLAY = {
    ("QudL10n.LOC-007862", "\n\n{{rules|Requires:}} =skillName="): "\n\n{{rules|需要：}}=skillName=",
    ("QudL10n.ItemEquipment.DataDisk", "\n\n{{rules|You already know this recipe.}}"):
        "\n\n{{rules|你已掌握这张图纸上的技术。}}",
    ("QudL10n.ItemEquipment.Crafting.Navigation", "< {{W|7}} Journal | Skills {{W|9}} >"):
        "< {{W|7}} 日志 | 技能 {{W|9}} >",
    ("DataDisk GetDisplayNameEvent Item", ": {{C|=resultingitem=}} <=bitcost=>"):
        "：{{C|=resultingitem=}} <=bitcost=>",
    ("DataDisk GetDisplayNameEvent Mod", ": [{{W|Item mod}}] - {{C|=modname=}}"):
        "：[{{W|物品改装}}] {{C|=modname=}}",
    ("DataDisk GetShortDescriptionEvent Mod", "Adds item modification: =moddescription="):
        "可用于改装物品：=moddescription|reviewZhWithoutMark=",
    ("DataDisk GetShortDescriptionEvent Batch", "{{rules|Creates:}} =num.cardinal= =subject.pluralName="):
        "{{rules|可制作：}}=num= 件=subject.displayNameOnlyDirect|reviewZhWithoutMark=",
    ("DataDisk GetShortDescriptionEvent Batch", "{{rules|Creates:}} =subject.displayNameOnlyDirect="):
        "{{rules|可制作：}}=subject.displayNameOnlyDirect|reviewZhWithoutMark=",
    ("DataDisk InventoryActionEvent YouLearnMod", "You learn the item modification {{W|=modname=}}."):
        "你学会了「{{W|=modname=}}」改装。",
    ("DataDisk InventoryActionEvent AlreadyKnow", "You already know that recipe!"): "你已掌握这张图纸上的技术！",
    ("DataDisk InventoryActionEvent MissingSkill", "You don't have the required skill: =skill=!"):
        "你缺少所需技能：=skill|reviewZhWithoutMark=！",
    ("DataDisk InventoryActionEvent MissingRequiredBits", "You don't have the required <=bitcost=> bits! You have:\n\n=bits="):
        "你缺少所需的工匠元件 <=bitcost=>。目前拥有：\n\n=bits.replace:no bits:没有工匠元件=",
    ("Tinkering ConsoleUI Mod and Cost", "=modname= <=cost=>"): "=modname= <=cost=>",
}
TINKER_SNAPSHOT = "Tinkering Snapshot =oldname="
TINKER_ACTIONS = {
    ("Tinkering MissingIngredient", "You don't have the required ingredient: =ingredients.orList=!"):
        "你缺少所需材料：=ingredients.reviewZhEitherList=。",
    ("DataDisk InventoryActionsEvent MissingIngredientList", "You don't have the required ingredient: =ingredientList.orlist="):
        "你缺少所需材料：=ingredientList.reviewZhEitherList=。",
    ("Tinkering FakeIngredient", "You can't craft with that =object=."):
        "=object.name|reviewZhWithoutMark=不能用作制造材料。",
    ("Tinkering Don'tHaveRequiredSkill", "You don't have the required skill: =skill=!"):
        "你缺少所需技能：=skill|reviewZhWithoutMark=！",
    ("Tinkering CantTinkerWithHostiles", "You can't tinker with hostiles nearby!"):
        "附近有敌对生物，无法制造或改装！",
    ("DataDisk InventoryActionsEvent HostilesNearby", "You can't tinker with hostiles nearby!"):
        "附近有敌对生物，无法制造！",
    ("Tinkering Can'tUseTheIngredient", "You cannot use the ingredient!"): "这种材料无法使用！",
    ("DataDisk InventoryActionsEvent CannotUseIngredient", "You cannot use the ingredient!"): "这种材料无法使用！",
    (TINKER_SNAPSHOT, "=item.the.name|strip="): "=item.name|strip|reviewZhWithoutMark=",
    ("Tinkering Can'tUnequip", "You can't unequip =object.the.name=."):
        "你无法卸下=object.name|reviewZhWithoutMark=。",
    ("Tinkering YouTinkerUp", "You tinker up =num.a.or.x.things#object=!"):
        "你制造了 =num= 件=object.name:single|reviewZhWithoutMark=！",
    ("DataDisk You tinker up...", "=subject.Does:tinker= up =number.a.or.cardinal.names#object=!"):
        "=subject.name|reviewZhWithoutMark=制造了 =number= 件=object.name:single|reviewZhWithoutMark=！",
    ("Tinkering YouModXToBeY", "You mod =oldname= to be =modtype|color:C=."):
        "你改装了=oldname|reviewZhWithoutMark=（=modtype|reviewZhWithoutMark|color:C=）。",
}
BODY_PRESENTATION = {
    "Arms On Equip Description", "Arms On Equip Description With Hands", "Unit Add Body Part",
    "Flaming Ray Missing Limb Message", "Freezing Ray Missing Limb Message",
    "FlamingRay Chargen Variant", "FreezingRay Chargen Variant", "Mutation Use Fail BodyPart Too Damaged (null)",
}
FACTION_DETAILS = {"Faction Secret Description (fragment)", "Faction Secret Description Extra (fragment)"}
FACTION_RANKS = "QudL10n.DialogueFaction.Rank.Barathrumites"
FACTION_TERMS = "HallelujahJeff.QudZh.FactionTerm"
PRONOUN_PROMPTS = "QudL10n.LOC-006606"
GENDER_PROMPT = ("QudL10n.Character.Customize", "GenderName")
QUEST_INTERACTION = "InteractWithAnObjectDynamicQuestTemplate "
QUEST_ACTION = "QudL10n.RightPanelLog.VillageQuestAction"
QUEST_ACTION_DISPLAY = "HallelujahJeff.QudZh.VillageQuest"
QUEST_ACTION_COMPLETED = {
    "close": "关上了=target=", "cook at": "在=target=处做了饭", "desecrate": "亵渎了=target=",
    "drink from": "从=target=里喝了一口", "enter": "进入了=target=", "open": "打开了=target=",
    "pray at": "在=target=前祈祷过", "put something in": "往=target=里放了样东西",
    "put something on": "在=target=上放了样东西", "sit on": "在=target=上坐过",
    "sleep in": "在=target=里睡了一觉", "sleep on": "在=target=上睡了一觉", "smoke from": "用=target=抽了一口烟",
}
QUEST_COMPLETED_WRAPPERS = {
    "accomplishment": "你=verb|reviewZhQuestVerb:completed==item.name:long|reviewZhWithoutMark==verb|reviewZhQuestVerb:completed:suffix=。",
    "muralText": "=name=在探索=object.zone.name|reviewZhPlacePhrase=时，=verb|reviewZhQuestVerb:completed=传说中的机关=item.basename|reviewZhWithoutMark==verb|reviewZhQuestVerb:completed:suffix=。",
    "complete option": "我已经=verb|reviewZhQuestVerb:completed==item.basename|strip|reviewZhWithoutMark==verb|reviewZhQuestVerb:completed:suffix=。",
}
QUEST_PLANS = {
    "plan": "方案", "scheme": "图谋", "idea": "想法", "stratagem": "计策", "ploy": "计谋", "ruse": "诡计",
}
CODA_WORD = "HallelujahJeff.QudZh.CodaWord."
CODA_WORDS = {
    "material": {
        "annuli": "环纹", "branchiae": "鳃", "casing": "外壳", "shell": "外壳", "chassis": "底盘",
        "chitin": "几丁质", "cocoon": "茧壳", "cuticle": "表皮", "feathers": "羽毛", "flesh": "血肉",
        "fur": "毛皮", "glaze": "釉层", "keratin": "角质", "machinery": "机械", "membrane": "薄膜",
        "panel": "面板", "scale": "鳞片", "scales": "鳞片", "sheets": "布料", "skin": "皮",
        "spikes": "尖刺", "spines": "尖刺", "stem": "茎秆", "stipe": "茎秆", "texture": "表层",
        "tonguey flesh": "舌状肉质", "bone": "骨料", "stone": "石制", "wood": "木制",
        "marble": "大理石", "carving": "雕刻",
    },
    "divine": {"wisdom": "智慧", "prudence": "审慎", "judgement": "判断力", "love": "爱", "sanctity": "圣洁", "divinity": "神性"},
    "profane": {"profanity": "亵渎", "obscenity": "污秽", "blasphemy": "渎神", "impiety": "不虔", "irreverence": "不敬"},
}
CODA_SHRINE = "QudL10n.LOC-011668"
DISCHARGE = "Physics ApplyDischarge "
VILLAGE_WALL = "VillageBase getAVillageWall "
MATERIAL_NAME_PREFIXES = ("Replacer =GameObject.bone.of.name= ", "Replacer =GameObject.skin.of.name= ")
FIELD_PICKER = "PickTarget Pick Line Top Bar "
DEPLOYMENT = "DeployableInfrastructure "
DEPLOYMENT_LABEL = DEPLOYMENT + "TargetPicker Multi (with Noun)"
MINE_DEPLOYMENT = "QudL10n.ItemEquipment.Crafting.Deployment"
ITEM_RULES = {
    "AttackerElementalDamage Amplification of DamageDealt": "造成的=elementaltype|reviewZhGolemElement=伤害 =percent.signed=%",
    "RestoreOnDeath, AppendEffect": "死亡后以 =health=% 的生命值复活=amount.reviewZhCharges=",
    "GameObject ConfirmUseImportant ConfirmationPopup": "这是标为重要的物品。确定要=verb.reviewZhImportant#extra=吗？",
}
CODA_SHRINE_PREFIX = "This shrine depicts a significant event from the life of the ancient =sultan.term= =subject.name=:\n\n"
DISASSEMBLY_CONFIRMATIONS = {
    "OwnedByAnother": "=item=不属于你。确定要拆解吗？",
    "StackOwnedByAnother": "这 =count= 件=item=不属于你。确定要全部拆解吗？",
    "Confirm": "确定要拆解=item=吗？",
    "StackConfirm": "确定要拆解全部 =count= 件=item=吗？",
}
DISASSEMBLY_FRAGMENTS = {
    "Disassembly Item (fragment)", "Disassembly where(fragment)", "Disassembly Item Stack (fragment)",
    "Disassembly Report ItemsList Items (fragment)", "Disassembly Report ItemsList Items Where (fragment)",
    "Disassembly Report Items (fragment)", "Disassembly BitMessage (fragment)",
    "Disassembly BitMessage temporary (fragment)", "Disassembly learned message",
    "Disassembly learn to build ('You may now' fragment)", "Disassembly learn to mod ('You may now' fragment)",
}
RECHARGE = {
    "Tinker Recharge", "Tinker Recharge not recharge", "Thinker Recharge not recharge",
    "Tinker Recharge pick item title",
}
TINKER_ESTABLISHED = {
    ("Disassembly Complete Loading Status", "Finished disassembling."),
    ("Disassembly InterruptBecause", "you can no longer move your extremities"),
    ("Disassembly BitMessage (fragment)", "You receive tinkering bits <=bits.bits=>."),
    ("Disassembly BitMessage temporary (fragment)", "The parts crumble into dust."),
}
TINKER_REVISIONS = {
    ("Disassembly where(fragment)", "=subject.to.its.direction#object="):
        "=object.to.the.direction:reviewZhPlace=",
    ("Disassembly Item (fragment)", "=item.the.name:single="): "=item.name:single|reviewZhWithoutMark=",
    ("Disassembly Loading Status Bar", "Disassembled =done.things:item= of =wanted=..."):
        "已拆解 =done= 件，共 =wanted= 件……",
    ("Tinker Recharge", "You don't have any =bits.bitString= bits, which are required for recharging."):
        "你没有充能所需的 =bits.bitString= 工匠元件。",
    ("Tinker Recharge", "It would take {{C|=needed=}} =bits.bitString= =needed.ifplural:bits:bit= to fully recharge =object.the.name:single=. You have {{C|=available=}}. How many do you want to use?"):
        "为=object.name:single=充满电需要 {{C|=needed=}} 个 =bits.bitString= 工匠元件。你有 {{C|=available=}} 个，要用几个？",
    ("Tinker Recharge", "You have =partial.if:partially =recharged =object.the.name:single=."):
        "你已为=object.name:single==partial.if:充了一部分电。:充满电。=",
    ("Tinker Recharge not recharge", "That isn't an energy cell and does not have a rechargeable capacitor."):
        "这件物品既不是能量电池，也没有可充能的电容器。",
    ("Thinker Recharge not recharge", "=object.The.name= can't be recharged that way."):
        "无法以这种方式为=object.name=充能。",
    ("Tinker Recharge", "You have no items that require charging."): "你没有需要充能的物品。",
    ("Tinker Recharge pick item title", "Select an item to charge."): "选择要充能的物品。",
}
VENDOR_ACTIONS = "QudL10n Vendor Action"
VENDOR_TITLE = ("QudL10n.LOC-013783", "select an action")
TRADE_MOD_FILTER = "QudL10n.ItemEquipment.ModFilter"
ALL_FILTER = ("QudL10n.SystemUI.Filters", "ALL")
VENDOR_RECHARGE = {
    ("XRLUITradeUI Cant Recharge", "=trader.T= =trader.verb:do= not have the skill to recharge items."):
        "=trader.name|reviewZhWithoutMark=不会给物品充能。",
    ("XRLUITradeUI TooPoor For Recharge", "You need {{C|=cost.cardinal=}} =cost.pluralize:dram= of fresh water to charge =object.isplural:one of :==object.indicativeDistal=."):
        "给=object.reviewZhStackChoice:这叠物品中的一件:这件物品=充能需要 {{C|=cost=}} 特拉姆淡水。",
    ("XRLUITradeUI Recharge Cost", "You may recharge =object.isplural:one of :==object.indicativeDistal= for {{C|=cost.cardinal=}} =cost.pluralize:dram= of fresh water."):
        "要花 {{C|=cost=}} 特拉姆淡水，为=object.reviewZhStackChoice:这叠物品中的一件:这件物品=充能吗？",
    ("XRLUITradeUI Fully Charged", "=object.T= =object.verb:are= fully charged!"):
        "=object.name|reviewZhWithoutMark=已经充满电！",
}
VENDOR_REPAIR_IDENTIFY = {
    ("XRLUITradeUI Cant Repair", "=trader.T= =trader.verb:do= not have the skill to repair items."):
        "=trader.name|reviewZhWithoutMark=不会修理物品。",
    ("XRLUITradeUI RepairTooComplex", "=multiple.if:These items are:This item is= too complex for =trader.t= to repair."):
        "=multiple.if:这些物品:这件物品=太复杂，=trader.name|reviewZhWithoutMark=修不了。",
    ("XRLUITradeUI TooPoorToRepair", "You need {{C|=cost=}} =cost.pluralize:dram= of fresh water to repair =multiple.if:those:that=."):
        "修理=multiple.if:这些物品:这件物品=需要 {{C|=cost=}} 特拉姆淡水，你的淡水不够。",
    ("XRLUITradeUI RepairCost", "You may repair =multiple.if:those:this= for {{C|=cost=}} =cost.pluralize:dram= of fresh water."):
        "要花 {{C|=cost=}} 特拉姆淡水修理=multiple.if:这些物品:这件物品=吗？",
    ("XRLUITradeUI TraderIdentify Fail Dystechnia", "You can't understand =trader.the.name's|strip= explanation."):
        "你听不懂=trader.name|strip|reviewZhWithoutMark=的解释。",
    ("XRLUITradeUI TraderIdentify Fail Too Complex", "This item is too complex for =trader.the.name|strip= to identify."):
        "这件物品太复杂，=trader.name|strip|reviewZhWithoutMark=鉴定不了。",
    ("XRLUITradeUI TraderIdentify Fail Too Poor", "You do not have the required {{C|=cost=}} =cost.pluralize:dram= to identify this item."):
        "鉴定这件物品需要 {{C|=cost=}} 特拉姆淡水，你的淡水不够。",
    ("XRLUITradeUI TraderIdentify Confirm Cost", "You may identify this for =cost= =cost.pluralize:dram= of fresh water."):
        "要花 =cost= 特拉姆淡水鉴定这件物品吗？",
    ("XRLUITradeUI TraderIdentify Success", "=trader.Does:identify= =object.the.name:long:notAsPossessed= as =object.a.name:asIfKnown=."):
        "=trader.name|reviewZhWithoutMark=鉴定出=object.name:long|reviewZhWithoutMark=是=object.name:asIfKnown|reviewZhWithoutMark=。",
    ("XRLUITradeUI Trader Cant Identify", "=trader.Does:don't|strip= have the skill to identify artifacts."):
        "=trader.name|strip|reviewZhWithoutMark=不会鉴定古物。",
}
TRADE_SETTLEMENT = {
    ("XRLUITradeUI Pony Up", "You pony up =difference= =difference.pluralize:dram= of fresh water to even up the trade"):
        "你补付了 =difference= 特拉姆淡水。",
    ("XRLUITradeUI Have To Pony Up", "You'll have to pony up =difference= =difference.pluralize:dram= of fresh water to even up the trade. Agreed?"):
        "你还得补付 =difference= 特拉姆淡水。要继续交易吗？",
    ("XRLUITradeUI Pony Up Owe", "You pony up =available= =available.pluralize:dram= of fresh water, and now owe =trader.the.name|strip= =owe= =owe.pluralize:dram=."):
        "你补付了 =available= 特拉姆淡水，还欠=trader.name|strip|reviewZhWithoutMark= =owe= 特拉姆。",
    ("XRLUITradeUI Owe", "You now owe =trader.t= =owe= =owe.pluralize:dram= of fresh water."):
        "你现在欠=trader.name|strip|reviewZhWithoutMark= =owe= 特拉姆淡水。",
    ("XRLUITradeUI Trader Pony Up", "=trader.The.name= =trader.verb:pony= up =give= =give.pluralize:dram= of fresh water to even up the trade."):
        "=trader.name|strip|reviewZhWithoutMark=补付了 =give= 特拉姆淡水。",
    ("XRLUITradeUI Trader Pony Up Agreed", "=trader.T= will have to pony up =give= =give.pluralize:dram= of fresh water to even up the trade. Agreed?"):
        "=trader.name|strip|reviewZhWithoutMark=需要补付 =give= 特拉姆淡水。要继续交易吗？",
    ("XRLUITradeUI Trader Force", "=trader.T= =trader.verb:don't= have =give= =give.pluralize:dram= of fresh water to even up the trade!"):
        "=trader.name|strip|reviewZhWithoutMark=拿不出 =give= 特拉姆淡水补足差额！",
    ("XRLUITradeUI PoorTrader", "=trader.T= =trader.verb:don't= have =give= =give.pluralize:dram= of fresh water to even up the trade! Do you want to complete the trade anyway?"):
        "=trader.name|strip|reviewZhWithoutMark=拿不出 =give= 特拉姆淡水补足差额。仍要完成交易吗？",
    ("XRLUITradeUI TooMuchWater Force", "You don't have enough water containers to carry that many drams! You can store =storable= =storable.pluralize:dram=."):
        "你的容器装不下那么多淡水，只能再装 =storable= 特拉姆。",
    ("XRLUITradeUI TooMuchWater NoForce", "You don't have enough water containers to carry that many drams! Do you want to complete the trade for the =storable= =storable.pluralize:dram= you can store?"):
        "你的容器装不下那么多淡水。要按能装下的 =storable= 特拉姆完成交易吗？",
}
TRADE_DROP_REFUSAL = (
    "XRLUITradeUI TryRemove",
    "Trade could not be completed, =subject.the.name|strip= couldn't drop object: =object.name=",
)
TRADE_DROP_REFUSAL_TEXT = "交易未能完成。=subject.name|strip|reviewZhWithoutMark=无法放下=object.name|reviewZhWithoutMark=。"
TRADE_CATEGORY_UI = {
    ("TradeUI ConsoleUI CategoryName", "[{{y|=category=}}]"): "[{{y|=category|reviewZhTradeCategory=}}]",
    ("TradeLine Category and Collapse", "=collapsed.collapsed= =category="):
        "=collapsed.collapsed= =category|reviewZhTradeCategory=",
    ("TradeScreen sort name a-z", "A-Z"): "按名称",
    ("PickGameObjectScreen SortMode az", "A-Z"): "按名称",
    ("InventoryAndEquipmentStatusScreen A-Z sort mode name", "A-Z"): "按名称",
    ("PickGameObjectLine CategoryExpanderAndName", "=expand.expanded= =category|color:K="):
        "=expand.expanded= =category|reviewZhTradeCategory|color:K=",
    ("PickItem Category Name and Expander", "=start==keychar=) =expand.expanded= {{K|[{{|=category=}}]}}"):
        "=start==keychar=) =expand.expanded= {{K|[{{|=category|reviewZhTradeCategory=}}]}}",
    ("QudL10n.Trade.Filter", "*All"): "全部物品",
}
ITEM_PICKER_SCOPES = {"QudL10n.ItemEquipment.PickerLocation", "QudL10n.SystemUI.ObjectFinder"}
CAMPFIRE_MEAL = "QudL10n.RightPanelLog.CampfireMeal"
INVENTORY_ABILITY = ("QudL10n.ItemEquipment.InventoryAbility", "Access your =item=")
RECOIL_ABILITY_EMPTY = ("QudL10n.ItemEquipment.Interaction.Recoiler", "You do not have any recoilers.")
EQUIP_DROP_ERROR = "Inventory CommandEquipObject Error"
EQUIP_DROP_FRAME = "=subject.T=] Error dropping object, removing to graveyard zone! (Inventory.cs:CommandEquipObject)"


def stock_blueprints(stock_data):
    # The game permits character 15 in AmmoChar. The name index only needs object and part identities.
    return {
        node.get("Name"): node
        for path in sorted((stock_data / "ObjectBlueprints").glob("*.xml"))
        for node in ET.fromstring(path.read_text(encoding="utf-8-sig").replace("&#15;", "")).findall("object")
        if node.get("Name")
    }


def deployment_sources(inputs, blueprints):
    sources = {"MineShell"}
    checked = {}

    def deployable(name):
        if not name or name not in blueprints:
            return False
        if name not in checked:
            node = blueprints[name]
            checked[name] = False
            checked[name] = any(part.get("Name") in {"MissileWeapon", "Tinkering_Layable"} for part in node.findall("part")) \
                or deployable(node.get("Inherits"))
        return checked[name]

    for name in blueprints:
        if deployable(name):
            sources.add(name)
    prefix = "QudL10n.ItemEquipment.GeneratedName.Blueprint."
    reviewed = {(DEPLOYMENT_SOURCE + context[len(prefix):], raw): CLEAN.sub("", value(node))
                for (context, raw), node in inputs.items() if context.startswith(prefix) and context[len(prefix):] in sources}
    for blueprint, node in blueprints.items():
        tag = node.find('tag[@Name="TurretName"]')
        if tag is not None and (TURRET_OVERRIDE, tag.get("Value")) in inputs:
            raw = tag.get("Value")
            reviewed[TURRET_OVERRIDE + "." + blueprint, raw] = CLEAN.sub("", value(inputs[TURRET_OVERRIDE, raw]))
    return reviewed


def reviewed_food_flavors(blueprints, objects):
    flavors = {}
    for node in objects.findall("object"):
        blueprint = node.get("Name")
        food = node.find('part[@Name="Food"]')
        if food is None or not food.get("Message") or blueprint not in blueprints:
            continue
        original = blueprints[blueprint].find('part[@Name="Food"]')
        if original is not None and original.get("Message"):
            raw = original.get("Message").split("~", 1)[0]
            flavors[FOOD_BLUEPRINT_FLAVOR + blueprint, raw] = CLEAN.sub("", food.get("Message").split("~", 1)[0])
    return flavors


def golem_descriptions(blueprints, objects, liquids, skills, stock_data):
    localized = {node.get("Name"): node for node in objects.findall("object")}
    descriptions = {}
    for name in ("BaseVehicleGolem", "Mechanical Golem"):
        raw = blueprints[name].find("part[@Name='Description']").attrib["Short"]
        translated = localized[name].find("part[@Name='Description']").attrib["Short"]
        descriptions[GOLEM_DESCRIPTION, raw] = CLEAN.sub("", translated)
    features = {(GOLEM_FEATURES, "artfulness,gentle stillness,childlike wonder"): "灵巧的神态,恬静的姿态,孩童般的好奇"}
    for name, obj in localized.items():
        shown = obj.find("xtagTextFragments[@PoeticFeatures]")
        if shown is None or name not in blueprints:
            continue
        source = blueprints[name].find("xtagTextFragments[@PoeticFeatures]")
        if source is not None:
            key = (GOLEM_FEATURES, source.attrib["PoeticFeatures"])
            translated = CLEAN.sub("", shown.attrib["PoeticFeatures"])
            if key in features and features[key] != translated:
                raise ValueError(f"Conflicting golem features for {name}")
            features[key] = translated
    stock = {node.get("Name"): node for node in ET.parse(stock_data / "Liquids.xml").getroot()}
    for node in liquids:
        name = node.attrib["Name"]
        raw = stock[name].findtext("displayName")
        shown = node.findtext("displayName")
        if raw and shown:
            descriptions[GOLEM_LIQUIDS + name, raw] = CLEAN.sub("", shown)
    localized_skills = {node.attrib["Name"]: node for node in skills.findall("skill")}
    weapons = {"Axe", "Cudgel", "HeavyWeapons", "LongBlades", "Pistol", "Rifles", "ShortBlades"}
    for original in ET.parse(stock_data / "Skills.xml").getroot().findall("skill"):
        skill = original.attrib["Class"]
        if skill not in weapons:
            continue
        raw = original.attrib["Name"]
        shown = localized_skills[raw].attrib["DisplayName"]
        descriptions[GOLEM_SKILLS + skill, raw] = shown
        descriptions[GOLEM_SKILLS + skill, original.attrib["Snippet"]] = shown
    return descriptions, features


def village_dialogue(entries, merged, inputs):
    introductions = ("FindASiteDynamicQuestTemplate quest intro dialog", "FindASpecificItemDynamicQuestTemplate dialog text",
                     "Village Warden Conversation dialog")
    thah = "Conversation Thah.LandingPadsCommentary.ThahDynamicCommentary"
    for node in merged_xml(merged, "Strings.zh.xml", "strings").iter("string"):
        context, raw = node.get("Context", ""), node.get("ID", "")
        if context.startswith(introductions) and raw.startswith("=spice:"):
            translated = CLEAN.sub("", value(inputs[context, raw]))
            for key in (raw, CLEAN.sub("", value(node))):
                entries[VILLAGE_INTRODUCTIONS, key] = translated
        if context in {thah, thah + ".Dynamic.Text"}:
            translated = CLEAN.sub("", value(inputs[context, raw]))
            for slot in ("name", "sacred", "profane", "activity"):
                translated = translated.replace(f"=village.{slot}=", f"=village.{slot}|reviewZhVillageDetail=")
            for key in (raw, CLEAN.sub("", value(node))):
                entries[THAH_COMMENTARY, key] = translated
    for key, text in (
        ("a village", "一座村庄"), ("roaming around idly", "随意走动"), ("the act of procreating", "繁衍后代"),
        ("those who oppose arable land and the act of procreating", "反对耕作和繁衍的人"),
    ):
        entries[THAH_COMMENTARY + ".Detail", key] = text
    for key, text in (
        ("sanctity", "神圣"), ("divinity", "神性"), ("purity", "纯洁"), ("goodness", "善"),
        ("virtue", "美德"), ("wisdom", "智慧"), ("knowledge", "学识"), ("enlightenment", "启迪"),
    ):
        entries[VILLAGE_INTRODUCTIONS + ".Sanctity", key] = text


def hero_naming_overlay(stock_data):
    """Restore the native pools used by the original hero builder checks."""
    styles = {"Baboon Hero Title", "Crab Hero Title", "Goatfolk Hero Epithet", "Goatfolk Hero Title",
              "Snapjaw Hero Title", "Troll Hero Title"}
    original = ET.parse(stock_data / "Naming.xml")
    root = ET.Element("naming", Lang="zh", Encoding="utf-8", Load="Merge")
    names = ET.SubElement(root, "namestyles")
    found = set()
    for source in original.iter("namestyle"):
        name = source.get("Name")
        if name in styles:
            target = ET.SubElement(names, "namestyle", Name=name)
            pool = deepcopy(source.find("templatevars"))
            pool.set("Load", "Replace")
            target.append(pool)
            found.add(name)
    if found != styles:
        raise ValueError(f"Missing native hero naming pools: {styles - found}")
    ET.indent(root, space="  ")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)


def sonnet_catalog(root, existing, inputs):
    choices = {}
    verses = {}
    for (scope, raw), node in inputs.items():
        if not scope.startswith(SONNET_INPUT):
            continue
        text = CLEAN.sub("", value(node))
        if (scope, raw) in existing:
            raise ValueError(f"Duplicate sonnet line: {scope}")
        entry = ET.SubElement(root, "string", Context=scope, ID=raw, Value=text, QudL10nScoped="true")
        if text == raw:
            entry.set("QudL10nBindIdentity", "true")
        if match := re.fullmatch(r"Scheme (A/B|[C-G]) Choice ([1-6]) Line ([12])", scope.removeprefix(SONNET_INPUT)):
            group, pick, line = match.groups()
            choices[group, int(pick), int(line)] = raw, text
        elif match := re.fullmatch(r"Verse ([1-4]) Line ([1-4])", scope.removeprefix(SONNET_INPUT)):
            verses[tuple(map(int, match.groups()))] = raw, text
    if len(verses) != 14 or len(choices) != 62:
        raise ValueError(f"Unexpected sonnet input: {len(verses)} verse templates and {len(choices)} rhyme lines")
    pairs = (
        ("A/B", (1, 1), (1, 3)), ("A/B", (1, 2), (1, 4)), ("C", (2, 1), (2, 3)),
        ("D", (2, 2), (2, 4)), ("E", (3, 1), (3, 3)), ("F", (3, 2), (3, 4)), ("G", (4, 1), (4, 2)),
    )
    token = re.compile(r"=[a-g][12]=")
    for index, (group, first, second) in enumerate(pairs):
        scope = f"{SONNET}.Pair.{index}"
        for choice in range(1, 7 if group == "A/B" else 6):
            def render(language):
                return "\n".join(token.sub(lambda _: choices[group, choice, line][language], verses[position][language])
                                 for line, position in enumerate((first, second), 1))
            reviewed = render(1)
            for raw in dict.fromkeys((render(0), reviewed)):
                ET.SubElement(root, "string", Context=scope, ID=raw, Value=f"{choice}\n{reviewed}", QudL10nScoped="true")


def add(catalog, merged, stock_data):
    root = ET.fromstring(catalog)
    existing = {(node.get("Context") or "", node.get("ID")): node for node in root.iter("string")}
    inputs = source_index(merged)
    fragments = {LEAD, BAETYL, BAETYL + ".AttributePoints", BAETYL + ".MutationPoints", CLONE_NAME}
    scoped = (RITUAL | REPLICA | fragments | JOURNAL_CATEGORIES | COMBAT_DISPLAY | SULTAN_OBJECTS | DEBUG_TOOL_DISPLAYS
              | FACTORY_STATISTIC_SCOPES | WORLD_REPORT_SCOPES | BRAIN_DIAGNOSTIC_SCOPES | WARM_EFFECT_WISH_SCOPES | FINAL_WISH_SCOPES
              | {RECLAMATION, QUEST_REWARD, OPENING_COLOR, SONNET, WORKSHOP_UPLOADER, MAP_EDITOR, MAP_EDITOR_MENUS,
                 DIALOG_BUTTONS, WISH_DISPATCH, WISH_OPTION_TEST})
    entries = {key: CLEAN.sub("", value(inputs[key])) for key in inputs if key[0] in scoped}
    entries[CHECKPOINT_RETIRE] = CLEAN.sub("", value(inputs[CHECKPOINT_RETIRE]))
    entries[DEBUG_DEATH_PROMPT] = CLEAN.sub("", value(inputs[DEBUG_DEATH_PROMPT]))
    entries["QudL10n.DebugTools.Attitude", "Date"] = "\n=time.month=月=time.reviewZhMonthDay= "
    for key in FINAL_DANCE_KEYS:
        scope = PREFIX + "DanceRitual"
        entries[scope, key] = CLEAN.sub("", value(inputs[scope, key]))
    for key in ERROR_POPUP_CAPTIONS | {(DEBUG_REPORTS, label) for label in DEBUG_REPORT_KEYS}:
        entries[key] = CLEAN.sub("", value(inputs[key]))
    for key in ("Quest", "QuestStep"):
        entries[WISH_REPORT, key] = CLEAN.sub("", value(inputs[WISH_REPORT, key]))
    wish_frames = {(WISH_DIAGNOSTICS, key) for key in WISH_DIAGNOSTIC_KEYS}
    wish_frames.update((WISH_REPORT, key) for key in WISH_DIAGNOSTIC_REPORTS)
    wish_frames.update((WISH_WORSHIP, key) for key in ("Being", "Record"))
    wish_frames.update((f"{PREFIX}LOC-{loc:06d}", "Statement") for loc in WISH_DIAGNOSTIC_STATEMENTS)
    wish_frames.update((f"{PREFIX}LOC-{loc:06d}", "Mismatch") for loc in (6642, 6643))
    wish_frames.update((f"{PREFIX}LOC-{loc:06d}", "Statement") for loc in (472, 473))
    for key in wish_frames:
        entries[key] = CLEAN.sub("", value(inputs[key]))
    warning = (PREFIX + "CallToArms.WarningName", "Otho yells, '{{W|=name=! Come back here!}}'")
    entries[warning] = CLEAN.sub("", value(inputs[warning]))
    for key, (source, parameters) in MAP_EDITOR_FORMATS.items():
        template = entries.pop((MAP_EDITOR, key))
        if set(re.findall(r"=([a-z]+)=", template)) != set(parameters) or "{" in template or "}" in template:
            raise ValueError(f"Map editor template parameters changed for {key}: {template}")
        for index, parameter in enumerate(parameters):
            template = template.replace(f"={parameter}=", "{" + str(index) + "}")
        entries[MAP_EDITOR, source] = template
    count_template = entries.pop((MAP_EDITOR, "BrushSingleCell"))
    if not count_template.startswith("=count=") or "=" in count_template[len("=count="):]:
        raise ValueError("Map editor single-cell brush must retain its leading count.")
    entries[MAP_EDITOR, " objects"] = count_template.removeprefix("=count=")
    entries.update({key: CLEAN.sub("", value(node)) for key, node in inputs.items()
                    if key[0] == "CheckpointingSystem RetireDisappointmentWarning"})
    for (scope, raw), node in inputs.items():
        if scope in HISTORIC_OBJECT_GENERATION and (scope, raw) not in existing:
            ET.SubElement(root, "string", Context=scope, ID=raw, Value=CLEAN.sub("", value(node)), QudL10nScoped="true")
    sonnet_catalog(root, existing, inputs)
    entries[QUEST_REWARD, "Group"] = entries[QUEST_REWARD, "Group"].replace("=items.join:", "=entries.join:")
    village_dialogue(entries, merged, inputs)
    entries[CULT_ROLES, "Member"] = "=cultName=的成员"
    entries[CULT_ROLES, "Leader"] = "{{W|=cultName=的首领}}"
    asterisk = "=points=-pointed asterisk of =useArticle.if:the= {{=color=|=factionName=}}"
    entries[ASTERISK_NAME, asterisk] = "{{=color=|=factionName|reviewZhAsteriskFaction=}}的=points=角星号"
    for (context, raw), node in inputs.items():
        if context == REPUTATION_DESCRIPTION:
            entries[context, raw] = CLEAN.sub("", value(node)).rstrip("。") + "。"
        if context == REPUTATION_REASONS:
            entries[REPUTATION_REASON_DISPLAY, raw] = CLEAN.sub("", value(node))
        if context in MERCHANT_DIALOGUE | {DIALOGUE_TITLES, DIALOGUE_TITLES + ".FactionAdjective"}:
            entries[context, raw] = CLEAN.sub("", value(node))
        if context in GODHED_STYLES | {HERO_TITLES} or (context, raw) in {TOMB_GREETING, DANCE_CONVERSATION}:
            entries[context, raw] = CLEAN.sub("", value(node))
        if context in FUNGAL_LIMB_SCOPES or (context, raw) == ("QudL10n.Character.Gigantism", "gigantic"):
            entries[context, raw] = CLEAN.sub("", value(node))
        if context in {BERATE, OPPORTUNE_ATTACKS}:
            entries[context, raw] = CLEAN.sub("", value(node)).replace("=subject.name=", "=subject.name|reviewZhWithoutMark=")
        if context in {CRYPT_WALL, TRAVEL_ENCOUNTER}:
            entries[context, raw] = CLEAN.sub("", value(node))
        if context.startswith("Crypt of Warriors - wall description ") and (CRYPT_WALL, raw) in inputs:
            entries[CRYPT_WALL, value(node)] = CLEAN.sub("", value(inputs[CRYPT_WALL, raw]))
        if context.startswith(REGIONAL_CREATURE) or context in {RING_GATE, SHRINE_LIQUID}:
            entries[context, raw] = CLEAN.sub("", value(node))
        if (context, raw) == (EXPLORATION_FEEDBACK, "RefreshedAbilities"):
            entries[context, raw] = CLEAN.sub("", value(node)).replace("=abilities=", "=cooldowns.join:、=")
    entries[SHRINE_LIQUID_NEEDS] = CLEAN.sub("", value(inputs[SHRINE_LIQUID_NEEDS]))
    entries[BERATE, "Tongue"] = "{{r|你没有舌头，无法斥责=target=。}}"
    entries[TOMB_PILGRIM_NAME, "=baseName= and death pilgrim of the {{Y|=cultName=}}"] = "=baseName=，{{Y|=cultName=}}的死亡朝圣者"
    entries.update({key: CLEAN.sub("", value(node)) for key, node in inputs.items() if key[0] in REACTION_SCOPES})
    entries.update({key: CLEAN.sub("", value(inputs[key])) for key in PART_INTERACTIONS})
    for key, node in inputs.items():
        context, raw = key
        if context not in CONFIGURED_COMBAT_SCOPES:
            continue
        text = CLEAN.sub("", value(node))
        for token in ("subject", "object"):
            for parameter in ("", ":withTitles"):
                name = f"={token}.name{parameter}"
                text = text.replace(name + "=", name + "|reviewZhWithoutMark=")
        entries[key] = text
    for raw, text in (PROJECTILE_STOCK_MESSAGES | PROJECTILE_MESSAGES).items():
        entries["QudNativeReview TreatAsSolid Message", raw] = text.removesuffix(MARK).replace(
            "=subject.name=", "=subject.name|reviewZhWithoutMark=")
    for part, (stock_message, configured_message, translation) in BLACK_MOTE_MESSAGES.items():
        scope = f"QudNativeReview {part} Message"
        for source in (stock_message, configured_message):
            entries[scope, source] = translation
    for name in ("Experience", "AttributePoints", "Stat", "MutationPoints", "WithResult"):
        entries[NECTAR_SCOPE, name] = CLEAN.sub("", value(inputs[NECTAR_SCOPE, name])).replace("=stat.statDisplayName=", "=attribute=")
    entries[NIGHT_VISION_SCOPE, "StoppedWorking"] = CLEAN.sub("", value(inputs[NIGHT_VISION_SCOPE, "StoppedWorking"]))
    entries.update({key: CLEAN.sub("", value(node)) for key, node in inputs.items()
                    if key[0] in {CLOCKWORK_SCOPE, CLOCKWORK_COMPONENT, OVERLAND_BLOCK_SCOPE, VILLAGE_SACRED_THING, WATER_RITUAL_CURSE,
                                  PREFIX + "ReputationReason"}})
    for context, key in ((REGENERATION, "Recovered"),
                         (UBERNOSTRUM, "The {{ubernostrum|ubernostrum}} tonic cures you of =maladyName=."),
                         (UBERNOSTRUM, "The {{ubernostrum|ubernostrum}} tonic cures you of a malady.")):
        entries[context, key] = CLEAN.sub("", value(inputs[context, key]))
    entries[REGENERATION, "Metabolism"] = "你的再生代谢"
    entries[REGENERATION, "Malady"] = "一种病症"
    entries["Engraver Part Picker Title", "Choose a body part to engrave."] = "选择要镌刻的身体部位。"
    entries["TattooGun Part Picker Title", "Choose a body part to tattoo."] = "选择要纹身的身体部位。"
    entries[ELECTRICAL_SUPPLY_TITLE] = "如需给=object.name|reviewZhWithoutMark=供电，可以=already.sign:选一块:再选一块=电池。"
    entries[EXPANDED_SLOTS, "Additional equipment slots"] = (
        CLEAN.sub("", value(inputs[EXPANDED_SLOTS, "Additional equipment slots"]))
        .replace("=slots.orList=", "=slots.reviewZhEitherList=")
    )
    for slot in ("Arm", "Face", "Hand", "Tail"):
        entries[EXPANDED_SLOTS, slot] = CLEAN.sub("", value(inputs[EXPANDED_SLOTS, slot]))
    for key in ("chime", "enter", "golem"):
        entries[DEVICE_MENU, key] = CLEAN.sub("", value(inputs[DEVICE_MENU, key]))
    entries[DEVICE_MENU, "vehicle"] = "载具"
    entries[DEVICE_MENU, "DeployInfrastructure"] = "布设=deployNoun|reviewZhAction:deployInfrastructureNoun|reviewZhWithoutMark="
    entries[DEVICE_MENU, "RecallVehicle"] = "召回=vehicleTerm|reviewZhAction:vehicleNoun|reviewZhWithoutMark="
    entries[DEVICE_MENU, "RepairVehicle"] = "修理=vehicleTerm|reviewZhAction:vehicleNoun|reviewZhWithoutMark="
    for key, node in inputs.items():
        if key[0].startswith((WALL_SNAPSHOT, LIQUID_SURFACE)):
            entries[key] = CLEAN.sub("", value(node))
    entries[LIQUID_SURFACE + "Smear", "沾满液体"] = entries[LIQUID_SURFACE + "Smear", "liquid-covered"]
    entries[LIQUID_SURFACE + "Stain", "污渍"] = entries[LIQUID_SURFACE + "Stain", "stained"]
    entries[POLYP_CLAUSE, "coral growth"] = CLEAN.sub("", value(inputs[POLYP_CLAUSE, "coral growth"]))
    with_clause = (DESCRIPTION_WITH_CLAUSE, "with =withClauses.andList=")
    entries[with_clause] = CLEAN.sub("", value(inputs[with_clause])).replace(
        "withClauses.andList", "withClauses.reviewZhList|reviewZhWithoutMark")
    for key, node in inputs.items():
        context, raw = key
        if context in {INVALID_OBJECT, POLYP_LEGACY_NAME}:
            entries[key] = CLEAN.sub("", value(node))
        if context == SLUDGE_NAME:
            entries[context, raw.removeprefix("=prefix=").removesuffix("=suffix=")] = CLEAN.sub("", value(node)).removeprefix("=prefix=").removesuffix("=suffix=")
        if context == INFLUENCE_FAILURE:
            entries[key] = CLEAN.sub("", value(node)).replace("=subject.name=", "=subject.name|reviewZhWithoutMark=")
    entries[MINE_INTERACTION, "ReachInteraction"] = "你够不到=mine=。"
    entries[MINE_INTERACTION, "PhaseInteraction"] = CLEAN.sub("", value(inputs[MINE_INTERACTION, "PhaseInteraction"])).replace(
        "=hand=", "=hand|reviewZhBodySlot=")
    extrusion = CLEAN.sub("", value(existing[STRIDE_EXTRUSION]))
    existing[STRIDE_EXTRUSION].set("Value",
        extrusion.replace("=subject.name=", "=subject.name|reviewZhWithoutMark=")
        .replace("=object.name=", "=object.name|reviewZhWithoutMark=") + MARK)
    for key, node in inputs.items():
        context, raw = key
        if context in {STATUE_NAME, STATUE_NAME + ".Shape", REVEALED_TERRAIN} or (context == MINER_NAME and raw in {"Miner", "Bomber"}):
            entries[key] = CLEAN.sub("", value(node))
        if context == STATUE_NAME + ".SubjectDetail.Unimax":
            entries[key] = ("白雨般的马鬃披在独马健美的身躯上，仿佛雨落苍海。它又有一绺绺品红长鬃，翻卷着抽打身躯。"
                            "长鬃与尾巴飘扬，宛如那个「失落且永不」的王国的旗帜。额顶仿佛许诺着一场梦，"
                            "骨质向虚无的一点延伸，外面裹着时间以吐息凝成的闪亮角质。")
    for key, node in inputs.items():
        context, raw = key
        if context in {CHERUB_NAME, CHERUB_BASE} or context.startswith((CHERUB_DESC, HEXACHERUB, "QudL10n Cherub Rules ")):
            original = CLEAN.sub("", value(node))
            text = original.replace("小天使", "智天使").replace("基路伯", "智天使")
            if context.startswith("QudL10n Cherub Rules "):
                entries[CHERUB_RULES, raw] = text.replace("光线操纵", "光之操控").replace("冰息 10 级", "冷冻吐息 10 级")
            else:
                entries[key] = text
            if context == CHERUB_BASE:
                entries[context, original] = text
            if context.startswith(CHERUB_DESC):
                entries.setdefault((context, "Generated"), text)
        if context in {ROBOTICIZED, STORED_ADJECTIVE, SIZE_ADJECTIVE}:
            entries[key] = CLEAN.sub("", value(node))
    fragments.update({STORED_ADJECTIVE, SIZE_ADJECTIVE, POLYP_LEGACY_NAME, POLYP_CLAUSE})
    entries[QUEST_STEP_ERROR, "Failed"] = CLEAN.sub("", value(inputs[QUEST_STEP_ERROR, "Failed"]))
    summary = CLEAN.sub("", value(inputs[PREFIX + "LoadError", "Summary"]))
    summary = summary.replace("=loadable=", "=loadable|reviewZhLoadable=").replace("=count=", "=errorCount=")
    existing[LOAD_ERROR_SUMMARY].set("Value", summary + MARK)
    entries["Popup DisplayLoadError Loadable", "save"] = "存档"
    entries["Popup DisplayLoadError Loadable", "zone"] = "区域"
    for key in (("Popup DisplayLoadError MissingMods", "Missing mods: "),
                ("Popup DisplayLoadError DoYouWantToExamineErrors", "Do you want to examine these errors in the Player.log?"),
                ("RandomAltarBaetyl", "I AM SATED, MORTAL. BEGONE.")):
        if key not in existing:
            entries[key] = CLEAN.sub("", value(inputs[key]))
    for (context, raw), node in inputs.items():
        if context != BAETYL_OFFER:
            continue
        text = CLEAN.sub("", value(node)).replace(" =needed= 件", "=needed=件")
        for name in ("nearby", "inventory"):
            text = text.replace(f"={name}.andList=", f"={name}.reviewZhList|reviewZhWithoutMark=")
        entries[context, raw] = text.replace("=subject.name=", "=subject.name|reviewZhWithoutMark=")
    notice_scopes = {PREFIX + scope for scope in (
        "LOC-002479", "LOC-003003", "LOC-003004", "LOC-003126", "LOC-003150", "LOC-003151",
        "LOC-004130", "LOC-004636", "LOC-005643", "LOC-005880", "DanceRitual",
    )}
    entries.update({key: CLEAN.sub("", value(node)) for key, node in inputs.items()
                    if key[0] in notice_scopes and (key[0] != PREFIX + "DanceRitual"
                                                   or key[1] not in {"Attack", "Mimic", "Mirror", "RitualChoice"})})
    for scope, raw in (
        ("QudL10n.QuestJournal.MutationInfection", "Mutation"), ("QudL10n.QuestJournal.Eating", "Meal"),
        (PREFIX + "CudgelSlam", "You must have a cudgel equipped in order to use slam."),
    ):
        entries[scope, raw] = CLEAN.sub("", value(inputs[scope, raw]))
    entries[PREFIX + "LOC-003004", "UnknownAdaptation"] = "白板族适应了一种新的伤害。"
    interaction_scopes = {
        "QudL10n.LOC-003478", "QudL10n.LOC-008074", "QudL10n.LOC-013704", "QudL10n.LOC-013851",
        "QudL10n.ItemEquipment.Interaction.RelicRules", "QudL10n.ItemEquipment.Interaction.Robot",
        "QudL10n.QuestJournal.BeyLah", "QudL10n.QuestJournal.DeepDream",
        PREFIX + "LOC-000471", PREFIX + "LOC-001123", PREFIX + "LOC-002684",
        MINER_NAME + ".Payload",
    }
    interaction_keys = {
        ("QudL10n.SystemUI.Accessibility", "Keyboard_Letters"),
        ("QudL10n.SystemUI.ControlLabels", "space"),
        ("QudL10n.DialogueFaction.Actions", "I have more to ask."),
        ("QudL10n.DialogueFaction.Actions", "{{R|[Fight]}}"),
        ("QudL10n.DialogueFaction.Actions", "{{g|[Select limb to infect]}}"),
        ("QudL10n.ItemEquipment.Interaction.CyberneticRules",
         "For mutants, the first communications interlock allows the use of Rebuke Robot at a level of ability comparable to that of a True Kin with no communications interlock."),
        ("QudL10n.WorldExploration.Obstructions", "This zone didn't build properly, do you wish to rebuild it?"),
        (MINER_NAME, "Ability"),
        ("QudL10n.ItemEquipment.GeneratedName.Blueprint.Cave Spider", "cave spider"),
        ("QudL10n.ItemEquipment.GeneratedName.Blueprint.GiantAmoeba", "giant amoeba"),
        ("QudL10n.ItemEquipment.GeneratedName.Blueprint.Glowfish", "glowfish"),
    }
    entries.update({key: CLEAN.sub("", value(node)) for key, node in inputs.items() if key not in existing
                    and (key[0] in interaction_scopes or key in interaction_keys)})
    equipment_notices = {PREFIX + name for name in ("LOC-003098", "LOC-003099", "LOC-003272", "LOC-003273",
                                                    "LOC-003450", "LOC-003451", "Scene.Interactable", "LOC-014356", "LOC-014357")}
    equipment_notices.update(f"{part} Default Message" for part in ("HealMedication", "RegenMedication", "StatBoostMedication"))
    entries.update({key: CLEAN.sub("", value(node)).replace("德拉姆", "特拉姆") for key, node in inputs.items()
                    if key[0] in equipment_notices and key not in existing})
    entries["Irisdual Beam Display Name", "irisdual beam"] = "双虹膜射束"
    entries.update({(scope, "Statement"): CLEAN.sub("", value(inputs[scope, "Statement"])) for scope in IDENTIFICATION})
    entries[SAVE_MISSING, "Missing"] = CLEAN.sub("", value(inputs[SAVE_MISSING, "Missing"]))
    entries.update({key: CLEAN.sub("", value(node)) for key, node in inputs.items() if key[0] == PILGRIM_SCOPE})
    entries[PREFIX + "LOC-002685", "NoEffect"] = "=target=上下打量了你一番，体内的{{love|爱露}}已被代谢，毫无效果。"
    entries["QudL10n.LOC-003068", "You melt through the floor and descend with your meal."] = "你熔穿地板，带着猎物下到下一层。"
    entries[PREFIX + "EngulfingDescends", "Swallowed"] = "吞没你的=engulfer=&y熔穿了地板！你掉到了下一层。"
    entries.update({
        (PREFIX + "MedassistLoad", "Statement"): "你把=injector=装入了=module=。",
        (PREFIX + "LOC-003292", "One"): "你从=module=取出了=injector=。",
        (PREFIX + "LOC-003292", "Multiple"): "你从=module=取出了多支注射器。",
    })
    item_scopes = {TRAINING_BOOK, GRAFT_ADJECTIVES, GRAFT_DETAILS, MUTATION_RULE, PREFIX + "LOC-002802",
                   "QudL10n.LOC-008475"} | TRANSMUTATION_FRAMES
    ascent_scopes = ASCENSION_CABLE_FAILURES | {ASCENSION_STORY, ASCENSION_PARTY, ASCENSION_CONFIRM}
    for (context, raw), node in inputs.items():
        if context in ascent_scopes and (context, raw) not in existing:
            text = CLEAN.sub("", value(node))
            if context == ASCENSION_STORY and raw.endswith("\n\n" + ASCENSION_WAIT):
                question = CLEAN.sub("", value(inputs[ASCENSION_STORY, ASCENSION_WAIT]))
                text = text.removesuffix(question) + "=wait=" if text.endswith(question) else text
            entries[context, raw] = text
    for (context, raw), node in inputs.items():
        if context.startswith(MUTATION_SNAPSHOT + "."):
            entries[MUTATION_SNAPSHOT, raw] = CLEAN.sub("", value(node))
        elif context in item_scopes and (context, raw) not in existing:
            shown = CLEAN.sub("", value(node))
            if context in TRANSMUTATION_FRAMES:
                shown = shown.replace("=descriptionTerm=", "=descriptionTerm|reviewZhTransmutationTerm=")
            elif context == MUTATION_RULE:
                shown = shown.replace("=mutationName=", "=mutationName|reviewZhMutationSnapshot=")
            entries[context, raw] = shown
    entries[TRANSMUTATION_TERM, "a gemstone"] = CLEAN.sub("", value(inputs["ModTransmute =descriptionTerm=", "a gemstone"]))
    entries[TRAINING_BOOK, "Attribute"] = "阅读后可提高=attribute=。"
    fragments.update({MUTATION_SNAPSHOT, TRANSMUTATION_TERM})
    construction_scopes = {
        "QudL10n.ItemEquipment.Crafting.MakerMark", "QudL10n.ItemEquipment.Crafting.Loading",
        "QudL10n.QuestJournal.GolemArmament", "QudL10n.QuestJournal.GolemRules",
        "QudL10n.QuestJournal.GolemChassis", "QudL10n.QuestJournal.GolemMound",
        "QudL10n.TMP-G300-007-CLONING-AGGREGATE",
        "QudL10n.LOC-008168",
    }
    entries.update({key: CLEAN.sub("", value(node)) for key, node in inputs.items() if key[0] in construction_scopes})
    raw = GOLEM_COMPLETION_RAW
    frame = value(inputs["QudL10n.QuestJournal.GolemCompletion", raw])
    frame = CLEAN.sub("", frame).replace("=golem.name=", "=golem.name|reviewZhWithoutMark=")
    if ("", raw) in existing:
        existing["", raw].set("Value", frame + MARK)
    else:
        ET.SubElement(root, "string", Context="", ID=raw, Value=frame + MARK, QudL10nScoped="true", QudNativeContextless="true")
    displacer = "Displacer: When powered, this weapon randomly teleports its target =min=-=max= tiles away on a successful hit."
    frame = CLEAN.sub("", value(inputs["ModDisplacer Description", displacer]))
    if ("ModDisplacer Description", displacer) in existing:
        existing["ModDisplacer Description", displacer].set("Value", frame + MARK)
    else:
        entries["ModDisplacer Description", displacer] = frame
    for scope, count in SURVIVAL_DISPLAY.items():
        texts = {(context, raw): CLEAN.sub("", value(node)) for (context, raw), node in inputs.items()
                 if context == scope and (scope != FIREFIGHTING_ALERTS
                     or raw == "You cannot reach =article==targetName=!" or raw.startswith("You have no hands to beat at the flames"))}
        if len(texts) != count:
            raise ValueError(f"Expected {count} survival displays in {scope}, found {len(texts)}.")
        entries.update(texts)
    entries[CHAIR, "Self"] = "你不能坐在自己身上。"
    entries[CHAIR, "OtherSeat"] = "你现在没坐在=seat=上。"
    entries[CLONE, "NoFuel"] = "你的机载系统已耗尽=liquid=。"
    entries[CLONE, "NoResupplyLiquid"] = "你的=liquid=不足 1 特拉姆。"
    reach = "You cannot reach =target.the.name:noReflexive=."
    entries[CLONE, "OutOfReach"] = CLEAN.sub("", value(inputs["Cloneling Reach Failure", reach])).replace(
        "=target.the.name:noReflexive|reviewZhReference=", "=target=")
    for key in ("TagSitting", "[{{B|sitting}}]"):
        entries[CHAIR, key] = CLEAN.sub("", value(inputs["QudL10n.Character.StatusFeedback", key]))
    for raw in ("You must have a cudgel equipped in your primary hand to conk.",
                "There's nothing there you can conk.", "Headless", "Self"):
        entries[CONK, raw] = CLEAN.sub("", value(inputs[CONK, raw]))
    entries[CONK, "DirectionTitle"] = "敲头"
    for raw in ("Select an explosive to lay as a mine:\n\n", "Select an explosive to set as a bomb:\n\n",
                "You have no explosives to deploy!", "You can't deploy there!",
                "For how many rounds would you like to set the timer? (max=10)"):
        text = CLEAN.sub("", value(inputs[MINE_DEPLOYMENT, raw]))
        if raw.endswith("\n\n"):
            ET.SubElement(root, "string", Context=MINE_DEPLOYMENT, ID=raw,
                          Value=text.rstrip() + MARK + "\n\n", QudL10nScoped="true")
        else:
            entries[MINE_DEPLOYMENT, raw] = text
    entries[MINE_DEPLOYMENT, "Lay Mine"] = "选择布设位置"
    relics = {(context + "\n" + raw): CLEAN.sub("", value(node)) for (context, raw), node in inputs.items()
              if context in RELIC_NAME_CONTEXTS}
    if len(relics) != 6 or any("=spice:" not in text or "nativeTemplateReview" not in text for text in relics.values()):
        raise ValueError("Expected six reviewed relic, heirloom and bestowal name templates.")
    entries.update({(RELIC_NAMES, raw): text for raw, text in relics.items()})
    for (context, raw), node in inputs.items():
        if context.startswith(ADJUNCT):
            entries[context, raw] = CLEAN.sub("", value(node)).replace("=name=", "=name|reviewZhWithoutMark=")
        elif context.startswith(ARTICLE):
            entries[context, raw] = CLEAN.sub("", value(node))
            fragments.add(context)
        elif context in DEPLOYMENT_NAME_SCOPES:
            entries[context, raw] = CLEAN.sub("", value(node)).replace("=explosive.name|", "=sourceName|")
            if context == PREFIX + "LOC-001211":
                entries[context, raw] = entries[context, raw].replace("=turret=", "=turret|reviewZhReference|reviewZhWithoutMark=")
        elif context in END_LOOKUPS or context in FOOD_SCOPE or context.startswith((
            "GameObject GetDescriptiveCategory - ", "VillageHistory PopulationInflux Immigrant villageActivity",
        )):
            if (context, raw) in existing:
                continue
            text = CLEAN.sub("", value(node))
            if context == FOOD_RESULT:
                text = text.replace("=food.exactDefiniteName:single|", "=foodName|")
            entries[context, raw] = text
            if context.startswith(("GameObject GetDescriptiveCategory - ", "VillageHistory PopulationInflux Immigrant villageActivity")) \
                    or context == CATEGORY_FRAME:
                fragments.add(context)
        elif context.startswith("Stomach ") and raw.startswith("{{") and "=" not in raw and (context, raw) not in existing:
            entries[context, raw] = CLEAN.sub("", value(node))
            fragments.add(context)
    entries["GameObject adjunct noun default", "set"] = "套"
    fragments.add("GameObject adjunct noun default")
    entries["Mine State Adjective", "Timer"] = "{{y|[{{R|=seconds= 秒}}]}}"
    heal = "=subject.Does:heal= for =amount= hit =amount.pluralize:point=."
    text = CLEAN.sub("", value(inputs[RECOVERY_HEAL, heal]))
    entries[RECOVERY_HEAL, heal] = text
    entries[RECOVERY_HEAL, "FromStockName"] = text.replace("=subject.exactLegacyMessageSubject:reviewZh=", "=actorName=")
    entries[RECOVERY_LOSS, "Statement"] = CLEAN.sub("", value(inputs[RECOVERY_LOSS, "Statement"]))
    for loc, key in RECOVERY_BLEED_ACTIONS.items():
        scope = RECOVERY_NARRATIVE
        source = CLEAN.sub("", value(inputs[RECOVERY_BLEED, key]))
        entries[scope, scope + ":" + loc] = source.replace("=actorName=", "=actor=").replace("=loss=", "=detail=")
    entries[RECOVERY_BLEED, "Stop.Another"] = CLEAN.sub("", value(inputs[RECOVERY_BLEED, "Stop.Another"])).replace(
        "=actorName=", "=actor.exactLegacyMessageSubject:reviewZh=")
    for context, key in (("Firefighting On Self", "PatSelf"), ("Firefighting On Other", "PatOther")):
        frame, = [raw for ctx, raw in inputs if ctx == context]
        source = CLEAN.sub("", value(inputs[PREFIX + "Firefighting", key]))
        entries[context, frame] = source.replace("=handsName|", "=hands.name|")
    entries[POWER_FAILURE, "Statement"] = "=device==status=。"
    for raw in POWER_STATES:
        entries[POWER_FAILURE, raw] = CLEAN.sub("", value(inputs[POWER_STATUS, raw]))
    for (context, raw), node in inputs.items():
        if context == POWER_SWITCH and raw not in {"EquipInactive", "UnequipInactive"}:
            entries[context, raw] = CLEAN.sub("", value(node))
        elif context == POWER_DEVICE:
            text = CLEAN.sub("", value(node))
            for name in ("device", "operator"):
                text = text.replace(f"={name}=", f"={name}.exactLegacyMessageSubject:reviewZh=")
            text = text.replace("=key=", "=key.displayNameOnlyDirect|reviewZhWithoutMark=")
            entries[context, raw] = text
    entries[PROCESSING, "SourceAmount"] = "=sourceCount= 份"
    entries[THROWN_IMPACT, "ConfirmSelf"] = CLEAN.sub("", value(inputs[THROWN_IMPACT, "ConfirmSelf"]))
    entries[RECOVERY_NARRATIVE, RECOVERY_NARRATIVE + ":LOC-000937"] = CLEAN.sub("", value(inputs[THROWN_IMPACT, "Impact"])).replace(
        "=owner=的=weapon=", "=actor=")
    for raw, node in ((raw, node) for (ctx, raw), node in inputs.items() if ctx == "QudL10n.LOC-000942"):
        key = "Player" if raw.startswith("You hit ") else "Observed" if "=targetName=" in raw else "AgainstPlayer"
        text = CLEAN.sub("", value(node)).replace("=actor.exactLegacyMessageSubject:reviewZh=", "=actor=")
        text = text.replace("=weaponName|reviewZhReference|reviewZhOwnedReference|reviewZhWithoutMark=", "=weaponName=")
        entries[THROWN_IMPACT, key] = text.replace("=targetName|reviewZhReference|reviewZhWithoutMark=", "=targetName=")
    for verb in ("apply", "eat"):
        raw = f"=actor.Does:{verb}= =source.exactSingleTonicName=."
        text = CLEAN.sub("", value(inputs["QudL10n.LOC-004117", raw])).replace("=actor.exactLegacyMessageSubject:reviewZh=", "=actor=")
        entries[TONIC_USE, verb.title()] = text.replace("=source.exactSingleTonicName|reviewZhReference|reviewZhWithoutMark=", "=item=")
    for key in TONIC_TARGET_KEYS:
        entries[TONIC_TARGET, key] = CLEAN.sub("", value(inputs[TONIC_TARGET, key]))
    for key, source in PROCESSING_KEYS.items():
        text = CLEAN.sub("", value(inputs[source]))
        for role in ("actor", "reclaimer"):
            text = text.replace(f"={role}.exactLegacyMessageSubject:reviewZh=", "=deviceName=")
        for name in ("sourceName", "resultName", "corpseName"):
            text = text.replace(f"={name}|reviewZhReference|reviewZhWithoutMark=", f"={name}=")
        if key in {"Preserve", "MillPreserve"}:
            text = text.replace("=sourceName=", "=sourceAmount==sourceName=")
        entries[PROCESSING, key] = text
    butcher = {raw: CLEAN.sub("", value(node)) for (context, raw), node in inputs.items() if context == "QudL10n.LOC-003262"}
    for raw, text in butcher.items():
        recovered = " from " in raw
        player = raw.startswith("{{")
        key = "Butcher." + ("Recovered" if recovered else "Ruined") + (".Player" if player else ".Witness")
        if "=direction=" in raw:
            key += ".Direction"
        text = text.replace("=actor.exactLegacyMessageSubject:reviewZh=", "=actorName=")
        for name in ("implantName", "corpseName"):
            text = text.replace(f"={name}|reviewZhReference|reviewZhWithoutMark=", f"={name}=")
        entries[PROCESSING, key] = text
    for code, raw in zip(("N", "S", "E", "W", "NW", "NE", "SW", "SE"),
                         ("north", "south", "east", "west", "northwest", "northeast", "southwest", "southeast")):
        compass = CLEAN.sub("", value(inputs[f"direction.expanded ({code})", raw]))
        entries[PROCESSING, f"Butcher.Direction.{code}"] = "在" + compass + "边"
    for code, raw in (("U", "above"), ("D", "below"), (".", "here"), ("?", "somewhere")):
        place = CLEAN.sub("", value(inputs[f"direction.description ({code})", raw]))
        entries[PROCESSING, f"Butcher.Direction.{code}"] = "在" + place
    blueprints = stock_blueprints(stock_data)
    objects = merged_xml(merged, "Objects.xml", "objects")
    descriptions, features = golem_descriptions(blueprints, objects, merged_xml(merged, "Liquids.xml", "liquids"),
                                                merged_xml(merged, "Skills.xml", "skills"), stock_data)
    entries.update(descriptions | features)
    fragments.update(context for context, _ in descriptions if context.startswith((GOLEM_LIQUIDS, GOLEM_SKILLS)))
    fragments.add(GOLEM_FEATURES)
    entries.update({key: CLEAN.sub("", value(node)) for key, node in inputs.items()
                    if key[0] in DISGUISE_SCOPES or key[0] == DISGUISE})
    fragments.add("Disguise Blueprint Default Display")
    entries[DISGUISE, "TargetClause"] = "、=appearance|reviewZhWithoutMark=伪装"
    for key, text in (deployment_sources(inputs, blueprints) | reviewed_food_flavors(blueprints, objects)).items():
        entries[key] = text
        fragments.add(key[0])
    for key, node in inputs.items():
        if key[0].startswith(GENERATED_BLUEPRINT_NAME) and key not in existing:
            text = CLEAN.sub("", value(node))
            if key[0] == GENERATED_BLUEPRINT_NAME + "ForceKnife":
                text = text.replace("{{C|力}}刀", "{{C|力场}}刀") + MARK
                entries[key[0], "{{C|力}}刀"] = text
            entries[key] = text
            fragments.add(key[0])
    narrative = "HallelujahJeff.QudZh.Narrative"
    for blueprint, raw in (("Web", "web"), ("PhaseWeb", "phase web")):
        render = objects.find(f"object[@Name='{blueprint}']/part[@Name='Render']")
        ET.SubElement(root, "string", Context=narrative, ID=narrative + ":Web:" + raw,
                      Value=CLEAN.sub("", render.attrib["DisplayName"]))
    for key in NAMING_KEYS:
        entries[ITEM_NAMING, key] = value(inputs[ITEM_NAMING, key])
    for question in ("RenameTitle", "EnterName", "ChooseNameColor", "NameOnlyItem"):
        entries[ITEM_NAMING, question] = entries[ITEM_NAMING, question].replace("=item=", "=item|reviewZhReference|reviewZhWithoutMark=")
    for culture in ("NameFromKillCulture", "NameFromInfluenceCulture"):
        entries[ITEM_NAMING, culture] = entries[ITEM_NAMING, culture].replace("=source=的", "=source|reviewZhOwnedReference|reviewZhWithoutMark=")
    entries[ITEM_NAMING, "Named"] = value(inputs["QudL10n.RightPanelLog.LOC-001235", "Statement"]).replace(
        "=item=", "=item|reviewZhReference|reviewZhWithoutMark=").replace("=name=", "=name|reviewZhWithoutMark=")
    entries[ITEM_NAMING, "NewQualities"] = value(inputs["QudL10n.RightPanelLog.LOC-001242", "Statement"]).replace(
        "=item=", "=item|reviewZhReference|reviewZhWithoutMark=")
    entries[ITEM_NAMING, "LegacyLocation"] = (
        "=region|reviewZhReference|reviewZhWithoutMark=之=spice:nativeTemplateReview.elements.$element.adjectives.!random="
        "=spice:nativeTemplateReview.itemTypes.$itemType.!random="
    )
    entries[ITEM_NAMING, "LegacyHistory"] = "=spice:nativeTemplateReview.history.relics.names.!random|reviewZhRelicName="
    for key, raw in {
        "Journal": "You named =oldItemReference= '=newName='.",
        "Mural": "Blessed by divine beings, =historyName= discovered the legendary =oldItemName= known as '=newName='.",
        "Gospel": "At a remote =guildhall= near =landmarkName=, =historyName= met with a group of =professionPlural= and commissioned =oldItemReference= named =newName=.",
    }.items():
        text = value(inputs["QudL10n.LOC-001237", raw])
        entries[ITEM_NAMING, key] = (text.replace("=newName=", "=newName|reviewZhWithoutMark=")
            .replace("=oldItemName=", "=oldItemName|reviewZhWithoutMark=")
            .replace("=oldItemReference|reviewZhReference=", "=oldItemReference|reviewZhReference|reviewZhWithoutMark=")
            .replace("=landmarkName=", "=landmarkName|reviewZhWithoutMark="))
    for key in REPAIR:
        text = CLEAN.sub("", value(inputs[TINKERING, key]))
        entries[TINKERING, key] = text.replace("=item|reviewZhReference|reviewZhOwnedReference=", "=item=")
    entries[TINKERING, "EmptyBits"] = "没有工匠元件"
    for key, node in inputs.items():
        context, raw = key
        if context.startswith(SCHEMATICS):
            fragments.add(context)
        if key not in existing and key not in TINKER_ESTABLISHED and (
            context in RECHARGE or context in {DISASSEMBLY, DISASSEMBLY_ENTRY, DISK_SKILLS}
            or context.startswith((DISASSEMBLY + " ",) + SCHEMATICS)
        ):
            text = TINKER_REVISIONS.get(key, CLEAN.sub("", value(node)))
            if text != raw or context not in fragments | DISASSEMBLY_FRAGMENTS:
                entries[key] = text
    fragments.add(DISK_SKILLS)
    for key, translation in (DISK_DISPLAY | TINKER_ACTIONS).items():
        context, raw = key
        node = existing.get(key)
        if node is None:
            node = ET.SubElement(root, "string", Context=context, ID=raw, QudL10nScoped="true")
            source = inputs.get(key)
            if source is not None and source.get("OrderAdjust") is not None:
                node.set("OrderAdjust", source.get("OrderAdjust"))
        node.set("Value", translation if context == TINKER_SNAPSHOT else translation + MARK)
    for key, source in inputs.items():
        context, raw = key
        if context not in BODY_PRESENTATION | FACTION_DETAILS | {FACTION_RANKS, PRONOUN_PROMPTS, "Faction Rank Text"}:
            continue
        if context == PRONOUN_PROMPTS and "=what=" not in raw:
            continue
        translation = CLEAN.sub("", value(source))
        if context in FACTION_DETAILS:
            translation = translation.replace(".andList=", ".reviewZhList=")
        if context == "Faction Rank Text":
            translation = "你在=faction.name=的=faction.rankTerm|reviewZhFactionTerm=是「=rank=」。"
        node = existing.get(key)
        if node is None:
            node = ET.SubElement(root, "string", Context=context, ID=raw, QudL10nScoped="true")
        node.set("Value", translation if context in FACTION_DETAILS or context == FACTION_RANKS else translation + MARK)
    for key, translation in {
        "rank": "阶位", "sultan": "苏丹", "freeholder": "自由民",
        "interested in the resources necessary for building new societies:": "想了解建立新社会所需的资源：",
    }.items():
        ET.SubElement(root, "string", Context=FACTION_TERMS, ID=key, Value=translation, QudL10nScoped="true")
    ET.SubElement(root, "string", Context=GENDER_PROMPT[0], ID=GENDER_PROMPT[1],
                  Value=CLEAN.sub("", value(inputs[GENDER_PROMPT])) + MARK, QudL10nScoped="true")
    ET.SubElement(root, "string", Context="Faction Secret Description (extras)", ID="=fragments.join: =",
                  Value="=fragments.join: |reviewZhFactionParagraph=", QudL10nScoped="true")
    for (context, raw), source in inputs.items():
        if not context.startswith(QUEST_INTERACTION) and context not in {QUEST_ACTION, "QudNativeReview Apparent Species"}:
            continue
        translation = CLEAN.sub("", value(source))
        if context == QUEST_ACTION:
            ET.SubElement(root, "string", Context=context, ID=raw, Value=translation, QudL10nScoped="true")
        elif context.startswith(QUEST_INTERACTION) and context != QUEST_INTERACTION + "gospelText":
            if context == QUEST_INTERACTION + "quest intro":
                context = QUEST_ACTION_DISPLAY
            translation = QUEST_COMPLETED_WRAPPERS.get(context.removeprefix(QUEST_INTERACTION), translation)
            translation = (translation.replace("=item.basename|strip=", "=item.basename|strip|reviewZhWithoutMark=")
                           .replace("=item.name:long=", "=item.name:long|reviewZhWithoutMark=")
                           .replace("=item.name=", "=item.name|reviewZhWithoutMark=")
                           .replace("=item.basename=", "=item.basename|reviewZhWithoutMark=")
                           .replace("=deliveryTargetName=", "=deliveryTargetName|reviewZhCodaPlace=")
                           .replace("=originZoneName=", "=originZoneName|reviewZhCodaPlace=")
                           .replace("=object.zone.name|reviewZhReference=", "=object.zone.name|reviewZhPlacePhrase=")
                           .replace("=giver.displayNameOnlyDirect|strip=", "=giver.displayNameOnlyDirect|strip|reviewZhWithoutMark="))
            ET.SubElement(root, "string", Context=context, ID=raw, Value=translation + MARK, QudL10nScoped="true")
        elif context == "QudNativeReview Apparent Species" and (context, raw) not in existing:
            ET.SubElement(root, "string", Context=context, ID=raw, Value=translation, QudL10nScoped="true")
    if {raw for context, raw in inputs if context == QUEST_ACTION} != QUEST_ACTION_COMPLETED.keys():
        raise ValueError("Completed actions must match the reviewed village quest action keys.")
    for raw, frame in QUEST_ACTION_COMPLETED.items():
        ET.SubElement(root, "string", Context=QUEST_ACTION + ".Completed", ID=raw, Value=frame, QudL10nScoped="true")
    for (context, raw), source in inputs.items():
        if not context.startswith(DISCHARGE) or (context, raw) in existing:
            continue
        translation = CLEAN.sub("", value(source)).replace("=target.from.its.direction#source=", "=target.reviewZhArcOrigin#source=")
        for alias in ("source", "target", "alternate", "becauseObject"):
            translation = translation.replace(f"={alias}.name=", f"={alias}.name|reviewZhWithoutMark=")
        translation = translation.replace("=sourceSnapshotDesc|reviewZhReference=", "=sourceSnapshotDesc|reviewZhReference|reviewZhWithoutMark=")
        ET.SubElement(root, "string", Context=context, ID=raw, Value=translation + MARK, QudL10nScoped="true")
    for (context, raw) in sorted(key for key in inputs if key[0] in ITEM_RULES):
        node = existing.get((context, raw))
        if node is None:
            node = ET.SubElement(root, "string", Context=context, ID=raw, QudL10nScoped="true")
        node.set("Value", ITEM_RULES[context] + MARK)
    for (context, raw), source in sorted(inputs.items()):
        if not context.startswith((FIELD_PICKER, DEPLOYMENT)) or context.startswith(DEPLOYMENT + "Default "):
            continue
        translation = CLEAN.sub("", value(source))
        if context == DEPLOYMENT + "TargetPicker Label (no Noun)":
            translation = "=deployVerb|reviewZhAction:deployInfrastructure="
        translation = (translation.replace("=subject.name=", "=subject.name|reviewZhWithoutMark=")
                       .replace("=object.name:single=", "=object.name:single|reviewZhWithoutMark="))
        if (context, raw) in existing:
            raise ValueError(f"Unexpected duplicate field picker or deployment frame: {context}")
        ET.SubElement(root, "string", Context=context, ID=raw,
                      Value=translation + ("" if context == DEPLOYMENT_LABEL else MARK), QudL10nScoped="true")
    for (context, raw), source in sorted(inputs.items()):
        wall = context.startswith(VILLAGE_WALL) and not context.endswith("finalizer")
        if not wall and not context.startswith(MATERIAL_NAME_PREFIXES):
            continue
        translation = CLEAN.sub("", value(source)).replace("=subject.refname=", "=subject.refname|reviewZhWithoutMark=")
        translation = translation.replace("=subject.fragment:Skin:皮=", "=subject.fragment:Skin:skin|reviewZhCodaWord:material=")
        if context == VILLAGE_WALL + "bone display name animal":
            translation = "=primaryAnimal.bone.of.name|strip=压成的墙"
        for name in ("primaryPlant", "secondaryPlant", "primaryAnimal"):
            translation = translation.replace(f"={name}.refname|strip=", f"={name}.refname|strip|reviewZhWithoutMark=")
        if (context, raw) in existing:
            raise ValueError(f"Unexpected duplicate village wall or material name frame: {context}")
        ET.SubElement(root, "string", Context=context, ID=raw, Value=translation + (MARK if wall else ""), QudL10nScoped="true")
    for key, translation in QUEST_PLANS.items():
        ET.SubElement(root, "string", Context=QUEST_ACTION_DISPLAY, ID=key, Value=translation, QudL10nScoped="true")
    for kind, terms in CODA_WORDS.items():
        for key, translation in terms.items():
            ET.SubElement(root, "string", Context=CODA_WORD + kind, ID=key, Value=translation, QudL10nScoped="true")
    ET.SubElement(root, "string", Context=CODA_SHRINE, ID=CODA_SHRINE_PREFIX, QudL10nScoped="true",
                  Value="这座神龛描绘了古代=sultan.term|reviewZhCodaWord:title==subject.name|reviewZhWithoutMark=生平中的一件大事：\n\n")
    entries.update({(DISASSEMBLY_ENTRY, key): text for key, text in DISASSEMBLY_CONFIRMATIONS.items()})
    vendor_labels = ("Look", "Add to trade", "Identify", "Repair", "Recharge", "Read")
    vendor_keys = [VENDOR_TITLE, ALL_FILTER] + [(VENDOR_ACTIONS, label) for label in vendor_labels]
    entries.update({key: CLEAN.sub("", value(inputs[key])) for key in vendor_keys})
    entries[VENDOR_ACTIONS, "Recharge"] = "充能"
    entries.update({key: CLEAN.sub("", value(node)) for key, node in inputs.items() if key[0] == TRADE_MOD_FILTER})
    entries.update(VENDOR_RECHARGE)
    entries.update(VENDOR_REPAIR_IDENTIFY)
    entries["QudL10n.ItemEquipment.VehiclePowerCell", "energy cell"] = "电池"
    entries["QudL10n.ItemEquipment.VehiclePowerCell", "power core"] = "动力核心"
    entries["QudL10n.ItemEquipment.ChargeCondition", "BlastCannonRecharge"] = "能为爆破炮供能"
    entries["QudL10n.ItemEquipment.ChargeCondition", "LightRondureRecharge"] = "能为光轮供能"
    entries["QudL10n.ItemEquipment.ChargeCondition", "Other"] = "具备供能能力"
    entries.update(TRADE_SETTLEMENT)
    if TRADE_DROP_REFUSAL in existing:
        existing[TRADE_DROP_REFUSAL].set("Value", TRADE_DROP_REFUSAL_TEXT + MARK)
    else:
        entries[TRADE_DROP_REFUSAL] = TRADE_DROP_REFUSAL_TEXT
    entries.update(TRADE_CATEGORY_UI)
    entries.update({key: CLEAN.sub("", value(inputs[key])) for key in inputs if key[0] in ITEM_PICKER_SCOPES})
    for key in (INVENTORY_ABILITY, RECOIL_ABILITY_EMPTY):
        entries[key] = CLEAN.sub("", value(inputs[key]))
    entries.update({(CAMPFIRE_MEAL, key): CLEAN.sub("", value(inputs[CAMPFIRE_MEAL, key]))
                    for key in ("InvalidMeal", "InvalidIngredient")})
    unknown_ingredient = ("Campfire DescribeMeal fallback default ingredients", "unknown")
    entries[unknown_ingredient] = CLEAN.sub("", value(inputs[unknown_ingredient]))
    drop_text = CLEAN.sub("", value(inputs[EQUIP_DROP_ERROR, "DropError"]))
    drop_text = drop_text.replace("=subject=", "=subject.name|reviewZhWithoutMark=")
    drop_text = drop_text.replace("=object=", "=object.name|reviewZhWithoutMark=")
    existing[EQUIP_DROP_ERROR, EQUIP_DROP_FRAME].set("Value", drop_text + MARK)
    fragments.update(DISASSEMBLY_FRAGMENTS)
    swallowed = value(inputs[PREFIX + "SpecialDeath", "Consumed"]).replace("=source=", "=object.name|reviewZhWithoutMark=")
    entries[CONSUMED, "Player"] = swallowed.replace("=victim=", "你")
    entries[CONSUMED, "Dated"] = "=month==reviewZhMonthDay=，" + entries[CONSUMED, "Player"]
    entries[CONSUMED, "Companion"] = "你的同伴" + swallowed.replace("=victim=", "=subject.name|reviewZhWithoutMark=")
    for (context, raw), text in sorted(entries.items()):
        if (context, raw) in existing:
            raise ValueError(f"Duplicate remaining notice: {context} / {raw}")
        ET.SubElement(root, "string", Context=context, ID=raw,
                      Value=text if context in fragments or (context, raw) in MAP_BRUSH_FRAGMENTS
                      or (context, raw) in {(TINKERING, "EmptyBits"), (ROBOTICIZED, "{{c|mechanical}}")} else text + MARK,
                      QudL10nScoped="true")
    for context, raw in BAETYL_FRAMES.items():
        node = existing.get((context, raw))
        text = CLEAN.sub("", value(node if node is not None else inputs[context, raw])) + MARK
        if node is None:
            ET.SubElement(root, "string", Context=context, ID=raw, Value=text, QudL10nScoped="true")
        else:
            node.set("Value", text)
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
