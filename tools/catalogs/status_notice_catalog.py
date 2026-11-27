"""Stage the reviewed reasons for automatic actions and status messages."""

import json
import re
from xml.etree import ElementTree as ET

from .ability_status_catalog import SCOPE as EFFECTS, STAT_TERMS, part
from .native_template_catalog import source_index, value
from .quest_catalog import CLEAN, read_catalogs


SCOPE = "HallelujahJeff.QudZh.StatusNotices"
AUTOACT = "AutoAct Interrupt Message"
AUTOACT_FORM = "You stop =autoActDescription= because =because=."
TWO_HEADED = "TwoHeaded shake off effect message log"
TWO_HEADED_FORM = (
    "=subject.Poss#head= =head.isPlural:help:helps= =subject.them= "
    "shake off =effect.being.effected#definite=!"
)
SPOT = "spotmessage"
SPOT_PATCHED = {"LOC-014527", "LOC-014529"}
SPOT_REUSED = {"LOC-014530", "LOC-014531"}
SPOT_DEFAULT = "LOC-015538"
MEAL = "Campfire DescribeMeal"
MEAL_FORM = "=spice:cooking.cookTemplate.!random="
CAMPFIRE_PATCHED = {"LOC-019653", "LOC-019654"}
CAMPFIRE_REUSED = {"LOC-019656", "LOC-019657"}
CAMPFIRE_BOOK = "LOC-019655"
MARK = "〔第2轮〕"
CIRCULATORY_DAMAGE = "QudL10n.RightPanelLog.LOC-013176"
BLEEDING_DISPLAY = "QudL10n.RightPanelLog.Bleeding"
LIFE_DRAIN_FEEDBACK = {
    ("QudL10n.RightPanelLog.LifeDrainActions", "*bonded*"),
    ("QudL10n.RightPanelLog.LOC-002125", "Resisted"),
    ("QudL10n.RightPanelLog.LOC-002126", "Resisted"),
    ("QudL10n.RightPanelLog.LOC-014333", "you hear a cry of distress from =objectName1="),
}
SUBMERGED_DENIAL = ("QudL10n.RightPanelLog.Submerged", "You cannot do that while submerged.")
ACTIVE_PART_NAMES = "QudL10n.ItemEquipment.Device.StatusName"
ARCHIVED_ACTIVE_PART_PREFIX = "Active Part Status Name "
ARCHIVED_ACTIVE_PART_NAMES = {
    "BecomingNookInterface", "ChargingSystem", "DeploymentExpertSystem", "DischargeGenerator", "FoodProcessing",
    "GeospatialCore", "GritGateMainframeTerminalInterface", "MatterRecompositionSystem", "PhaseAdaptiveScope",
    "PhasedRadarArray", "ServoMechanisms", "StasisEntangler", "StasisProjector",
}
ACTIVE_PART_TERM_REVISIONS = {"GritGateMainframeTerminalInterface": "砂砾门主机终端接口", "StasisEntangler": "停滞缠结器"}
# Fixed type and source pairs extracted from the verified archive effect dispatcher.
ARCHIVED_EFFECT_TITLE_GAPS = (
    ("Immobilized", "Immobilized Effect Status", "immobilized"),
    ("Ubernostrum_Tonic", "QudL10n.LOC-007126", "{{ubernostrum|ubernostrum}} tonic"),
    ("Hoarshroom_Tonic", "QudL10n.LOC-006993", "{{C|illuminated}}"),
    ("HulkHoney_Tonic_Allergy", "QudL10n.LOC-006995", "{{R|enraged}}"),
    ("HulkHoney_Tonic", "QudL10n.LOC-006997", "{{G|hulk}} {{w|honey}} tonic"),
    ("LoveTonic", "QudL10n.LOC-007025", "{{amorous|love}} tonic"),
    ("Luminous", "QudL10n.LOC-007028", "{{m|phosphorescent}}"),
    ("PhasePoisoned", "QudL10n.LOC-007040", "{{g|phase spider venom}}"),
    ("Proselytized", "QudL10n.LOC-007051", "{{Y|proselytized}}"),
    ("Rubbergum_Tonic_Allergy", "QudL10n.LOC-007061", "{{W|floppy}}"),
    ("Salve_Tonic", "QudL10n.LOC-007069", "{{Y|salve}} tonic"),
    ("Scintillating", "QudL10n.LOC-007072", "{{rainbow|scintillating}}"),
    ("ShadeOil_Tonic", "QudL10n.LOC-007074", "{{shade|shade oil}} tonic"),
    ("ShieldWall", "QudL10n.LOC-007085", "{{g|shield wall}}"),
    ("Skulk_Tonic", "QudL10n.LOC-007092", "{{skulk|skulk}} tonic"),
    ("SphynxSalt_Tonic", "QudL10n.LOC-007097", "{{sphynx|sphynx}} {{Y|salt}} tonic"),
    ("Springing", "QudL10n.LOC-007101", "springing"),
    ("Stasis", "QudL10n.LOC-007103", "{{M|in stasis}}"),
    ("StunGasStun", "QudL10n.LOC-007110", "{{C|stunned by gas}}"),
    ("Swimming", "Swimming Effect DisplayName", "{{B|swimming}}"),
    ("DeepDream", "QudL10n.LOC-007585", "{{b|deep dreaming}}"),
    ("Frenzied", "QudL10n.LOC-007611", "{{B|frenzied}}"),
    ("Hampered", "Hampered Effect DisplayName", "{{w|hampered}}"),
    ("Lost", "QudL10n.LOC-007638", "lost"),
    ("Meditating", "QudL10n.LOC-007641", "meditating"),
    ("MobilityImpaired", "QudL10n.LOC-007642", "{{B|mobility impaired}}"),
    ("Mutating", "QudL10n.LOC-007643", "{{M|mutating}}"),
    ("NocturnalApexed", "QudL10n.LOC-007644", "{{r|prowling}}"),
    ("Nullphased", "QudL10n.LOC-007648", "{{g|nullphased}}"),
    ("Omniphase", "QudL10n.LOC-007649", "{{Y|omniphase}}"),
    ("Overburdened", "QudL10n.LOC-007650", "{{K|overburdened}}"),
    ("PoisonGasPoison", "QudL10n.LOC-007656", "{{G|poisoned by gas}}"),
    ("Poisoned", "QudL10n.LOC-007657", "{{G|poisoned}}"),
    ("QuantumStabilized", "QudL10n.LOC-007663", "{{m|quantum-locked}}"),
    ("Refresh", "QudL10n.LOC-007666", "{{G|refreshed}}"),
    ("LatchedOnto", "LatchedOnto Effect DisplayName", "{{r|latched onto}}"),
    ("ShieldWall", "ShieldWall Effect DisplayName", "shield wall"),
    ("SporeCloudPoison", "SporeCloudPoison Effect DisplayName", "{{W|covered in spores}}"),
    ("Stasis", "Stasis Effect DisplayName", "{{M|stasis}}"),
    ("Suppressed", "Suppressed Effect DisplayName", "suppressed"),
    ("ITimeDilated", "ITimeDilated Effect DisplayName", "time-dilated"),
    ("ToughnessBoosted", "ToughnessBoosted Effect DisplayName", "{{g|vitalized}}"),
    ("Spectacles", "Spectacles Effect DisplayName", "corrected vision"),
    ("ToughnessDrained", "ToughnessDrained Effect DisplayName", "{{r|drained}}"),
    ("Wading", "Wading Effect DisplayName", "{{B|wading}}"),
    ("Wakeful", "Wakeful Effect DisplayName", "{{W|wakeful}}"),
    ("MutationInfection", "QudL10n.LOC-007711", "&minhabited"),
    ("Cudgel_SmashingUp", "Cudgel_SmashingUp Effect DisplayName", "demolishing"),
    ("WarTrance", "WarTrance Effect DisplayName", "{{r|war trance}}"),
    ("Sitting", "QudL10n.LOC-007680", "{{C|sitting}}"),
    ("Unpiloted", "Unpiloted Effect DisplayName", "{{C|unpiloted}}"),
    ("VehicleUnpowered", "VehicleUnpowered Effect DisplayName", "{{K|unpowered}}"),
    ("WakingDream", "WakingDream Effect DisplayName", "waking dream"),
    ("IrisdualMolting", "IrisdualMolting Effect DisplayName", "{{rainbow|irisdual molting}}"),
    ("Wakeful", "QudL10n.LOC-007135", "{{W|safe mode}}"),
)
ARCHIVED_EFFECT_TITLE_TERMS = {"LoveTonic": "{{amorous|爱露}}药剂", "WarTrance": "{{r|战斗狂热}}"}
EQUIPMENT_POWER = "QudL10n.ItemEquipment.DeviceFeedback"
CHARGE_TAG = "QudL10n.ItemEquipment.Device.ChargeTag"
CHARGE_STATUS_PREFIX = "Energy Charge Status "
POWER_TRANSMISSION = "QudL10n.ItemEquipment.Device.Transmission"
POWER_ASSEMBLY = "QudL10n Power Readout Assembly"
SAVED_DEVICE_RULES = "QudL10n.ItemEquipment.Device.SavedRules."
SATELLITE = "QudL10n.ItemEquipment.Device.Satellite"
SAVED_SAP = "QudL10n.RightPanelLog.SapCharge"
RAPID_ADVANCEMENT = "QudL10n.Character.RapidAdvancement"
RAPID_ADVANCEMENT_EMPTY = "QudL10n.RightPanelLog.LOC-003147"
MODERN_ATTRIBUTE = "QudL10n.Character.Attribute."
MODERN_BASE_VALUE = "CharacterStatusScreen Statistic HelpText BaseValue"
MODERN_COMPUTE = "CharacterStatusScreen highlight cp"
FOLLOWER_TELEPORT_LABEL = "FollowersGetTeleport TeleportEffect DisplayName"
STAT_BOOST_LABEL = "BoostStatistic Effect DisplayName"
EXPERIENCE_MEAL = ("QudL10n.RightPanelLog.LOC-001847", "Gained")
TURRET_CHIRP = ("QudL10n.RightPanelLog.LOC-014497", "Chirp")
POWER_CELL_SLAG = ("QudL10n.RightPanelLog.LOC-004527", "=objectName1= burns into bright slag.")
CELL_SUPPLY_TITLE = ("EnergyAmmoLoader SupplyWithCell PickOption",
                     "Select =already.sign:one:another= of your cells to supply =object.the.name= with, if desired.")
EQUIPMENT_POWER_REUSED = (
    (EQUIPMENT_POWER, "CellLocked"),
    (EQUIPMENT_POWER, "You are leaving the ambient broadcast power grid and transitioning to backup power. Are you sure?"),
    POWER_CELL_SLAG,
    CELL_SUPPLY_TITLE,
)
EQUIPMENT_POWER_TEXT = {
    "EquipInoperative": "=object=似乎无法运转。",
    "EquipStopped": "=object=停止运转，你卸下了这件装备。",
    "FuelConsumed": "你的=object=耗尽了全部=liquid=。",
    "CellSupplyNone": "不提供电池",
}
FORCED_PHASE_DAMAGE = {
    "ForcedPhase.Fragment": "，因被强行拉回原相位。",
    "ForcedPhase.Positive": "=target=被强行拉回原相位，受到了=amount=点=type|reviewZhDamageType=。",
    "ForcedPhase.Zero": "=target=被强行拉回原相位，未受伤。",
}
REALITY_STATUS_TEXT = (
    ("RealityStabilized Description (strength < 100)", "{{y|astrally burdened}}"),
    ("RealityStabilized Description", "{{Y|astrally tethered}}"),
    ("RealityStabilized Details (strength < 100)", "Has trouble distorting spacetime in the local region."),
    ("RealityStabilized Details", "Cannot distort spacetime in the local region."),
    ("AmbientRealityStabilized Effect StateDescription", "{{Y|subject to astral friction}}"),
    ("AmbientRealityStabilized Effect Removal Popup", "The astral friction diffuses."),
)
CHARGE_FAILURES = "QudL10n.RightPanelLog.ChargeActions"
CHARGE_DAMAGE = "QudL10n.RightPanelLog.ChargeDamage"
JUKE_FAILURES = "QudL10n.CombatDamage.Feedback"
REPUTATION_CHANGE = "QudL10n.RightPanelLog.Reputation"
REPUTATION_PROMOTION = "QudL10n.RightPanelLog.ReputationRank"
REPUTATION_SHRINES = ("QudL10n.RightPanelLog.LOC-000831", "QudL10n.RightPanelLog.LOC-000832")
MELEE_HIT = "QudL10n.RightPanelLog.MeleeHit"
MELEE_INTERRUPT = "QudL10n.RightPanelLog.MeleeInterrupt"
MELEE_OUTCOME = "QudL10n.RightPanelLog.MeleeOutcome"
MELEE_GUARD = "QudL10n.RightPanelLog.MeleeGuard"
MELEE_ABILITY = "QudL10n.RightPanelLog.MeleeAbility"
CUDGEL_FOLLOWUP = "QudL10n.RightPanelLog.CudgelFollowup"
GENOME_OUTCOME = "QudL10n.RightPanelLog.GenomeOutcome"
FLYWHEEL_BREAKAGE = "QudL10n.LOC-004548"
LONG_BLADES = "QudL10n.RightPanelLog.LongBlades"
KICKBACK = "QudL10n.RightPanelLog.Kickback"
STATUS_FEEDBACK = "QudL10n.Character.StatusFeedback"
CRIPPLE_NOTICE = "QudL10n.RightPanelLog.LOC-001883"
CRACKED_NOTICE = "QudL10n.RightPanelLog.LOC-002337"
RUSTED_NOTICE = "QudL10n.RightPanelLog.Rusted"
BROKEN_PARTICLE = "Broken Effect Particle Text"
BROKEN_EQUIP = "Broken Effect Equip Fail Player Message"
REALITY_CONTEST = "QudL10n.LOC-002262"
STUCK_STATE = "QudL10n.LOC-007688"
STUCK_DETAILS = "Stuck Effect Details"
STUCK_NAMED = "=adjective= in =dependency.exactIndefiniteName="
STUCK_MOVE = "QudL10n.RightPanelLog.Stuck"
STUCK_FALLBACK = "QudL10n.LOC-014641"
STUCK_PARTICLE = "QudL10n.LOC-002380"
COMPANION = "QudL10n.Character.CompanionStatus"
AUTO_EQUIP = "QudL10n.ItemEquipment.AutoEquip"
UNEQUIP = "QudL10n.RightPanelLog.LOC-000949"
DEVICE_FEEDBACK = "QudL10n.ItemEquipment.DeviceFeedback"
APPLICATOR = "QudL10n.ItemEquipment.Device.Applicator"
APPLICATION_FRAMES = {
    APPLICATOR: ("KnownNoEffect",),
    "QudL10n.RightPanelLog.LOC-002713": ("Recognized",),
    "QudL10n.RightPanelLog.LOC-002721": ("You imbue =objectName1= with life.",),
    "QudL10n.RightPanelLog.LOC-002731": ("Some sticky goop passes through =objectName1=.",),
    "QudL10n.RightPanelLog.LOC-002732": ("Some sticky goop mixes in with =objectName1=.",),
    "QudL10n.RightPanelLog.LOC-002734": ("Covered",),
    "QudL10n.RightPanelLog.LOC-002736": ("Magnetized",),
    "QudL10n.RightPanelLog.LOC-002737": ("Crumbled",),
    "QudL10n.RightPanelLog.LOC-002739": ("Recognized",),
    "QudL10n.RightPanelLog.LOC-002740": ("Duplicated",),
    "QudL10n.RightPanelLog.LOC-002741": ("Sprayed",),
}
ITEM_INTERACTION_NOTICES = {
    AUTO_EQUIP: ("CannotEquip",),
    UNEQUIP: ("=items.AndList:definiteArticles:asPossessed= =items.pluralize:was:were= unequipped.",),
    DEVICE_FEEDBACK: ("Choose an item to slot a cell into.", "You can't imprint yet.", "You can't recoil yet.", "MissingReceiver"),
    "QudL10n.ItemEquipment.Ammunition": ("You don't have a missile weapon equipped that uses that ammunition.",),
    "QudL10n.ItemEquipment.Interaction.Cells": ("You have no devices that use energy cells.",),
    "QudL10n.ItemEquipment.Interaction.CyberneticRules": (
        "Compute power on the local lattice increases this item's range.",
        "Compute power on the local lattice reduces this item's cooldown.",
    ),
}
RECOILER_LOCATION = "QudL10n.ItemEquipment.RecoilerLocation"
EQUIPMENT_STAT = "Statistic - Stat Adjust Description Line"
EQUIPMENT_STAT_KEY = "=adjust.signed==percent.if:%= =stat.title="
EQUIPMENT_EXAMINE = {
    "QudL10n.RightPanelLog.LOC-003750": "Malfunction",
    "QudL10n.RightPanelLog.LOC-003841": "Battered",
    "QudL10n.LOC-003841": "Two tubular sections of =deviceName= flail around and batter =victimName=!",
}
RENAME = "QudL10n.ItemEquipment.Rename"
RENAME_RESULT = "QudL10n.RightPanelLog.LOC-000892"
RENAME_ACHIEVEMENT = ("QudL10n.LOC-000894", "You started calling =targetName= by the name '=newName='.")
RENAME_MURAL = "=justice=! =historyName= brought enlightenment to a simple =targetName= and bestowed onto =targetPronoun= the name =newName=."
RENAME_GOSPEL = "=weddingCondition=, =historyName= cemented =playerPossessive= friendship with =factionName= by marrying =oldName=, who took the name =newName=."
BLUEPRINT_NAME = "QudL10n.ItemEquipment.GeneratedName.Blueprint."
LOADOUT_NAME = "QudL10n.ItemEquipment.LoadoutName."
NAMED_TITLES = {
    "novice of the Sightless Way": "Novice of the Sightless Way",
    "disciple of the Sightless Way": "Disciple of the Sightless Way",
    "dervish of the Sightless Way": "Dervish of the Sightless Way",
    "high dervish of the Sightless Way": "High Dervish of the Sightless Way",
    "arch dervish of the Sightless Way": "Arch Dervish of the Sightless Way",
    "Mechanimist paladin": "Mechanimist Temple Paladin",
    "warden of the Sanctum": "Mechanimist Warden",
    "protector of the Stilt": "Stilt Warden",
}
COMPANION_ABILITY = "QudL10n.Character.CompanionAbility"
COMPANION_DIRECTION = "QudL10n.Character.CompanionAndImplants"
COMPANION_FOLLOW = "QudL10n.ItemEquipment.Interaction.Follow"
COMPANION_ABILITY_LOGS = {
    "QudL10n.RightPanelLog.LOC-000904": ("Enabled", "Disabled"),
    "QudL10n.RightPanelLog.LOC-000905": ("Statement",),
    "QudL10n.RightPanelLog.LOC-000906": ("Allowed", "Forbidden"),
}
COMPANION_NATIVE_LABELS = {
    "asleep": "Asleep Effect Companion Status",
    "choking on ash": "AshPoison Effect Companion Status",
    "on fire": "Burning Effect Companion Status",
    "confused": "Confused Effect Companion Status",
    "immobilized": "Immobilized Effect Status",
    "desiccated": "Stomach Amphibious Minus Water",
    "dehydrated": "Stomach Not Amphibious Minus Water",
}
MENTAL_ARMOR_STATE = "LOC-016792"
ARMOR_PANEL_TEMPLATES = (
    ("ShatterArmor", "Description", "{{r|cleaved ({{C|-=penalty= AV}})}}"),
    ("ShatterArmor", "Details", "-=penalty= AV"),
    ("ShatterMentalArmor", "Description", "{{psionic|psionically cleaved (-=penalty= MA)}}"),
    ("ShatterMentalArmor", "Details", "-=penalty= MA"),
    ("ShatteredArmor", "Details", "-=amount= AV"),
)
ARMOR_PANEL_LABELS = (
    ("ShatterArmor", "QudL10n.LOC-007676", "{{r|cleaved}}"),
    ("ShatteredArmor", "QudL10n.LOC-007678", "cracked"),
    ("ShatteredArmor", "QudL10n.LOC-007084", "{{r|cracked}}"),
)
EFFECT_PANEL_SCOPE = "QudL10n.Character.ReviewedEffectPanels"
ENGULFMENT = "QudL10n.RightPanelLog.Engulfment"
CONTAINMENT_FEEDBACK = "QudL10n.Character.ContainmentFeedback"
ENCLOSURE = "QudL10n.RightPanelLog.Enclosure"
STASIS_ENTANGLER = "QudL10n.RightPanelLog.StasisEntangler"
STASIS_DEFLECTION = (
    ("QudL10n.RightPanelLog.LOC-002369", "Your attack bounces harmlessly off of =objectName1=."),
    ("QudL10n.RightPanelLog.LOC-002371", "Bounced"),
)
POWER_ACTION = "QudL10n.RightPanelLog.PowerAction"
WINDUP = "QudL10n.RightPanelLog.Windup"
EFFECT_PANELS = (
    ("Bleeding", "QudL10n.LOC-006830", "Details", "Dice", 4),
    ("ContainmentLines", "Enclosed Effect Details", "Details", "Stat", 13),
    ("ContainmentLines", "Engulfed Effect Details", "Details", "None", 1, "Cannot move until @they break free.\n"),
    ("EnergyCellChargeLevelEffect", "QudL10n.LOC-007149", "Details", "None", 1, "Nearly drained of core power."),
    ("ITimeDilated", "ITimeDilated Description", "Description", "Number", 1),
    ("ITimeDilated", "ITimeDilated Details", "Details", "Number", 1),
    ("LifeDrain", "LifeDrain Details", "Details", "Dice", 1),
    ("LiquidStained", "LiquidStained Effect Details", "Details", "Text", 2),
    ("Meditating", "Meditating Details", "Details", "Number", 1),
    ("MobilityImpaired", "MobilityImpaired Details", "Details", "Number", 2),
    ("Paralyzed", "Paralyzed Details", "Details", "Number", 2),
    ("PhasePoisoned", "PhasePoisoned Details", "Details", "Dice", 1),
    ("PoisonGasPoison", "PoisonGasPoison Details", "Details", "Number", 1),
    ("Poisoned", "Poisoned Details", "Details", "Dice", 1),
    ("Prone", "Prone Details", "Details", "Name", 2),
    ("RifleMark", "RifleMark Effect Description", "Description", "Name", 1),
    ("RifleMark", "RifleMark Effect Details", "Details", "Name", 2),
    ("RubbergumLines", "Rubbergum Tonic Details", "Details", "None", 9),
    ("RunningLines", "Running Details DV Penalty", "Details", "None", 1),
    ("Rusted", "QudL10n.RightPanelLog.Rusted", "Details", "None", 1, "-70 Quickness\nDoesn't function properly."),
    ("Rusted", "QudL10n.RightPanelLog.Rusted", "Details", "None", 1,
     "Doesn't function properly and can't be equipped.\nWill erode into dust if rusted again."),
    ("ShadeOil_Tonic", "QudL10n.LOC-007074", "Description", "None", 1),
    ("Shaken", "Shaken Details", "Details", "Number", 1),
    ("SporeCloudPoison", "SporeCloudPoison Details", "Details", "Number", 1),
    ("Stun", "Stun Details", "Details", "Number", 2),
    ("Submerged", "QudL10n.RightPanelLog.Submerged", "Details", "None", 1, "Staying underwater."),
    ("Swimming", "Swimming Details", "Details", "Number", 2),
    ("ToughnessBoosted", "ToughnessBoosted Details", "Details", "Number", 1),
    ("ToughnessDrained", "ToughnessDrained Details", "Details", "Number", 1),
    ("Unpiloted", "Unpiloted Details", "Details", "Number", 2, "Can't take actions.",
     "This creature performs non-movement actions at =percent.signedCost=% action cost."),
    ("Wading", "Wading Details", "Details", "Number", 2),
)


def effect_panel_frames(inputs, write):
    by_context = {}
    for (context, raw), node in inputs.items():
        by_context.setdefault(context, {})[raw] = node
    rules = {}
    for kind, context, channel, parameter, count, *selected in EFFECT_PANELS:
        candidates = by_context[context]
        rows = [(raw, candidates[raw]) for raw in selected or sorted(candidates)]
        if len(rows) != count:
            raise ValueError(f"Unexpected effect panel forms: {context}")
        frames = rules.setdefault((kind, channel), [])
        for raw, node in rows:
            text = CLEAN.sub("", value(node))
            if kind.endswith("Lines"):
                raw, text = raw.rstrip("\n"), text.rstrip("\n")
            argument = re.search(r"=[^=]+=", raw)
            prefix, suffix = raw, ""
            format_kind = "None"
            if argument:
                slot = argument.group()
                localized_slot = re.search(r"=" + re.escape(slot[1:-1]) + r"(?:\|reviewZhReference)?(?:\|reviewZhWithoutMark)?=", text)
                if parameter == "None" or raw.count("=") != 2 or localized_slot is None or text.count(localized_slot.group()) != 1:
                    raise ValueError(f"Invalid effect panel argument: {context} / {raw}")
                translated_slot = localized_slot.group()
                format_kind = "Number" if slot == "=amount.signed=" else parameter
                target_slot = {"Name": "=name=", "Text": "=name=", "Stat": "=stat="}.get(format_kind, "=amount=")
                prefix, suffix = raw[:argument.start()], raw[argument.end():]
                text = (text.replace(f" {translated_slot} ", translated_slot).replace(f" {translated_slot}/", f"{translated_slot}/")
                        .replace(translated_slot, target_slot))
            if kind == "ITimeDilated":
                text = text.replace("行动速度", "迅捷")
            if kind == "RubbergumLines":
                text = text.replace("擒抱", "抓住")
            if kind == "Unpiloted":
                text = text.replace("非移动动作的消耗变动：", "非移动动作的行动力消耗 ")
            if kind in ("Poisoned", "PhasePoisoned"):
                text = text.replace("=amount=/2 ", "（=amount=）÷2")
            key = f"{kind}.{channel}.{len(frames) + 1}"
            write(EFFECT_PANEL_SCOPE, key, text + MARK)
            frames.append((prefix, suffix, key, format_kind))
    lines = []
    def encode(text):
        return json.dumps(text, ensure_ascii=False)

    for (kind, channel), frames in rules.items():
        is_description = str(channel == "Description").lower()
        lines.append(f'            [("{kind}", {is_description})] = new PanelFrame[] {{')
        for prefix, suffix, key, format_kind in sorted(frames, key=lambda frame: frame[3] != "None"):
            lines.append(f"                new PanelFrame({encode(prefix)}, {encode(suffix)}, {encode(key)}, PanelValue.{format_kind}),")
        lines.append("            },")
    source = """namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;

    internal static partial class AbilityStatusText
    {
        private const string ReviewedPanelScope = "QudL10n.Character.ReviewedEffectPanels";
        private static readonly Dictionary<(string Kind, bool Description), PanelFrame[]> ReviewedPanelFrames = new()
        {
%s
        };
    }
}
""" % "\n".join(lines)
    return source.encode("utf-8")


def effect_panel_contexts(inputs, write):
    covered = "Covered in =volume.things:dram= of =liquid.exactMixtureName=."
    unknown = "Covered in liquid."
    write(EFFECT_PANEL_SCOPE, "LiquidCovered.Unknown", CLEAN.sub("", value(inputs["LiquidCovered Effect Details", unknown])) + MARK)
    text = CLEAN.sub("", value(inputs["LiquidCovered Effect Details", covered]))
    text = text.replace(" =volume= ", "=volume=").replace("=liquid.exactMixtureName|reviewZhWithoutMark=", "=name=")
    if text.count("=volume=") != 1 or text.count("=name=") != 1:
        raise ValueError("Liquid covering details lost their volume or name.")
    write(EFFECT_PANEL_SCOPE, "LiquidCovered.Volume", text + MARK)

    for key, context, source in (
        ("Unknown", "of unknown liquid", "stained"),
        ("Single", "with liquid", "=volume.liquid.stain.name#primary=-stained"),
        ("Mixed", "with two liquids", "=volume.liquid.stain.name#primary=-and-=volume.liquid.stain.name#secondary=-stained"),
    ):
        text = CLEAN.sub("", value(inputs["Liquid Volume - Stain " + context, source]))
        if text == source:
            raise ValueError(f"Missing reviewed stain name: {key}")
        write(EFFECT_PANEL_SCOPE, "LiquidStained.Title." + key, text.removesuffix("的") + MARK)

    caught = CLEAN.sub("", value(inputs["Stuck Details Adjective", "stuck"]))
    for key, text in (
        ("Stuck.WithSource", caught + "在=name=中。"),
        ("Stuck.WithoutSource", caught + "在原地，无法移动。"),
        ("Stuck.GrabbedWithSource", "被=name=抓住。"),
        ("Stuck.GrabbedWithoutSource", "被抓住了，无法移动。"),
    ):
        write(EFFECT_PANEL_SCOPE, key, text + MARK)
    source_scope = "QudL10n.LOC-007688"
    for key, raw in (
        ("Stuck.LabelWithSource", "stuck in =sourceName="),
        ("Stuck.GrabbedLabelWithSource", "grabbed by =sourceName="),
        ("Stuck.GrabbedLabel", "grabbed"),
    ):
        text = CLEAN.sub("", value(inputs[source_scope, raw])).replace("=sourceName|reviewZhReference=", "=name=")
        write(EFFECT_PANEL_SCOPE, key, text.replace("擒住", "抓住") + MARK)

    for key, text in (
        ("Enclosed.Label", "{{C|被关在=name=中}}"),
        ("Engulfed.Label", "{{B|被=name=吞没}}"),
    ):
        write(EFFECT_PANEL_SCOPE, key, text + MARK)
    psi_amp = "Adds 10 levels to mental mutations."
    write(EFFECT_PANEL_SCOPE, "Enclosed.PsiAmp", CLEAN.sub("", value(inputs["QudL10n.ItemEquipment.Enclosure", psi_amp])) + MARK)

    for key, context, raw in (
        ("Cooking.TriggeredAction", "QudL10n.Character.CookingFallback", "[action takes place]"),
        ("Cooking.Unit", "QudL10n.Character.CookingFallback", "[effect]"),
        ("Granted.Teleportation", "QudL10n.Character.GrantedMutation", "Teleportation"),
        ("Granted.Added", "FollowersGetTeleport GetDetails MutationWasAdded", "Can use =mutation= at level =tier=."),
        ("Granted.Improved", "FollowersGetTeleport GetDetails MutationImproved", "=tier.signed= =tier.pluralize:level= to =mutation=."),
        ("Unpiloted.Multiplier", "Unpiloted Details", "This creature performs non-movement actions =multiplier.multiplicative= as slowly."),
    ):
        text = CLEAN.sub("", value(inputs[context, raw]))
        if key == "Unpiloted.Multiplier":
            text = text.replace("此生物执行非移动动作所需的时间为平时的 =multiplier= 倍。", "非移动动作的耗时为平时的 =amount= 倍。")
        write(EFFECT_PANEL_SCOPE, key, text + MARK)

    shamed = "=penalty= DV\n=penalty= to-hit\n=penalty= Willpower\n=penalty= Ego\n"
    for suffix, key in (("", "Base"), ("=speed= Quickness", "Speed"), ("=speedPercent=% Quickness", "Preview")):
        text = CLEAN.sub("", value(inputs["Shamed Details", shamed + suffix])).rstrip("\n")
        write(EFFECT_PANEL_SCOPE, "Shamed." + key, text.replace("行动速度", "迅捷").replace("=speedPercent=", "=speed=") + MARK)
STATUS_PARTICLES = {
    "*crippled*", "*knocked prone*", "*made save vs. stun*", "*mobility impaired*", "*overburdened*",
    "*paralyzed*", "*remains stunned*", "*scintillating*", "*stunned*", "*suppressed*",
    "*synapse snap wore off*", "*synapse snap*",
}
PARALYZED_POPUP = "You are {{C|paralyzed}}!"
MELEE_OUTCOMES = (2858, *range(2860, 2868))
DAMAGE_DEFAULT = "QudL10n.RightPanelLog.Damage.DefaultAttack"
DAMAGE_COLD = "QudL10n.RightPanelLog.ColdDamage"
DAMAGE_IMPALEMENT = "HallelujahJeff.QudZh.Damage.Impalement"
DAMAGE_SHRAPNEL = "HallelujahJeff.QudZh.Damage.Shrapnel"
TRAP_CAUSE = "QudL10n.RightPanelLog.AutowalkCause"
IMPALER = "QudL10n.RightPanelLog.Impaler"
IMPALED_FLOAT = "QudL10n.CombatDamage.Impaler.Float"
CARDIAC_ILL = "QudL10n.RightPanelLog.CardiacArrest.Ill"
LATCH = "QudL10n.RightPanelLog.LatchedOnto"
LATCH_DETAILS = "LatchedOnto Effect Details"
HOOKED_BREAK = {"Hooked Effect Break Free Message", "Hooked Effect Break Free Message No Weapon"}
GUARD = {"LOC-014398", "LOC-014399", "LOC-014400"}
GENERIC = {"LOC-016793", "LOC-016794"}
LITERAL = {"LOC-007565", "LOC-007615", "LOC-007674", "LOC-007675", "LOC-007710"}
DESCRIPTIONS = {"LOC-016792", "LOC-007107", "LOC-007119"}
NATIVE = {"LOC-007546", "LOC-007584", "LOC-007594", "LOC-007595", "LOC-007640"}
CAUSE_ALIASES = {
    "LOC-007546": ("{{c|熟睡}}",),
    "LOC-007595": ("被假目标分散了注意",),
}


def audited_notices(release, audit):
    coverage = json.loads((release / "current-coverage.json").read_text(encoding="utf-8-sig"))
    receipt = json.loads((release / "verification.json").read_text(encoding="utf-8-sig"))
    if coverage["xml_sha256"] != receipt["xml_sha256"] or coverage["assembly_sha256"] != receipt["patch_sha256"]:
        raise ValueError("Status notice coverage does not match the verified DLL release.")
    locations = (GUARD | GENERIC | LITERAL | DESCRIPTIONS | NATIVE | SPOT_PATCHED | SPOT_REUSED | {SPOT_DEFAULT}
                 | CAMPFIRE_PATCHED | CAMPFIRE_REUSED | {CAMPFIRE_BOOK})
    rows = {row["site"]: row["loc"] for row in coverage["entries"]
            if row["strategy"] == "upstream_display_lookup" and row["loc"] in locations}
    result = {}
    with audit.open(encoding="utf-8-sig") as typed:
        for line in typed:
            call = json.loads(line)
            loc = rows.get(call["id"])
            if loc is None:
                continue
            design = call["design"]
            variant, = design["variants"]
            if loc in result or not variant["id"] or not variant["zh"]:
                raise ValueError(f"Invalid status notice audit entry: {loc}")
            result[loc] = call, variant["id"], CLEAN.sub("", variant["zh"])
    if result.keys() != locations:
        raise ValueError("Missing reviewed status notices.")
    return result


def add(catalog, merged, release, audit):
    root = ET.fromstring(catalog)
    current = {(node.get("Context") or "", node.get("ID")): node for node in root.iter("string")}
    inputs = source_index(merged)
    reviewed = audited_notices(release, audit)

    def write(context, id_, text):
        existing = current.get((context, id_))
        if existing is not None:
            if value(existing) != text:
                raise ValueError(f"Conflicting status notice: {context} / {id_}")
            return
        current[context, id_] = ET.SubElement(root, "string", Context=context, ID=id_, Value=text,
                                              QudL10nScoped="true")

    def state(kind, raw, text):
        write(EFFECTS, EFFECTS + ":EffectName:" + part(kind) + raw, text)

    for scope, keys in ITEM_INTERACTION_NOTICES.items():
        for key in keys:
            write(scope, key, CLEAN.sub("", value(inputs[scope, key])) + MARK)
    for scope, keys in {
        "QudL10n.RightPanelLog.LightManipulation": ("Waiting", "PlayerBeam", "HostileBeam"),
        "QudL10n.ItemEquipment.Interaction.Lathe": ("NoRoom", "NoRoomForProduct", "Something went wrong."),
        "QudL10n.RightPanelLog.LOC-002157": ("GlowEnded",),
        "QudL10n.RightPanelLog.CudgelBludgeon": ("Reel",),
        "QudL10n.XRL.World.Parts.Mutation.Decarbonizer.AlertBeamCells.Because.LOC-014354": (
            "you are in the path of a decarbonizer's molecular cannon",),
    }.items():
        for key in keys:
            write(scope, key, CLEAN.sub("", value(inputs[scope, key])) + MARK)
    for scope, keys in {
        DEVICE_FEEDBACK: ("The sprayer head won't move.", "There's nothing viable to animate here.",
                          "Choose a piece of furniture or other viable object to animate.",
                          "You can't animate an object that already has a brain.", "You can't repair that.",
                          "It doesn't seem to do anything."),
        APPLICATOR: ("You have no items that can be magnetized.", "Nothing happens.",
                     "A loud buzz is emitted. The unauthorized glyph flashes on the side of the applicator."),
    }.items():
        for key in keys:
            write(scope, key, CLEAN.sub("", value(inputs[scope, key])) + MARK)
    for scope, keys in APPLICATION_FRAMES.items():
        for key in keys:
            text = CLEAN.sub("", value(inputs[scope, key])).replace("聚合凝胶", "变形聚合胶")
            for argument in ("item", "target", "objectName1"):
                text = text.replace(f"={argument}=", "=name=")
            write(scope, key, text + MARK)
    write(APPLICATOR, "EmptySpraybottle", "=name=是空的。" + MARK)
    recoiler_key = "=locationNameCache= recoiler"
    write(RECOILER_LOCATION, recoiler_key,
          CLEAN.sub("", value(inputs["ProgrammableRecoiler GetDisplayName", recoiler_key])).replace("= 回溯器", "=回溯器") + MARK)
    strata_key = "=level.things:stratum= =underground.if:deep:high="
    write("ZoneManager StrataText", strata_key, CLEAN.sub("", value(inputs["ZoneManager StrataText", strata_key])) + MARK)
    for scope, key in ((EQUIPMENT_STAT, EQUIPMENT_STAT_KEY),
                       (EQUIPMENT_STAT + " - Activated", "When activated, " + EQUIPMENT_STAT_KEY)):
        text = CLEAN.sub("", value(inputs[scope, key])).replace("=stat.name=", "=stat.reviewZhEquipmentStat=")
        write(scope, key, text + MARK)
    for scope, key in EQUIPMENT_EXAMINE.items():
        text = CLEAN.sub("", value(inputs[scope, key])).replace("= 的", "=的").replace("击 =", "击=")
        write(scope, key, text + MARK)
    for scope, keys in {
        RENAME: ("RefuseRename", "ManualRenameOption", "EnterNewName", "RandomOwnCulture", "RandomOtherCulture",
                 "Choose a random name from your own culture."),
        RENAME_RESULT: ("Companion", "Self"),
        "GameObject Rename Prompt": ("Rename yourself", "Rename your companion"),
        RENAME_ACHIEVEMENT[0]: (RENAME_ACHIEVEMENT[1], RENAME_MURAL, RENAME_GOSPEL),
    }.items():
        for key in keys:
            write(scope, key, CLEAN.sub("", value(inputs[scope, key])) + MARK)
    write(RENAME_ACHIEVEMENT[0], "GospelWithoutFaction",
          "=weddingCondition|reviewZhDeferredHistory=，=historyName=与后来改名为「=newName=」的=oldName|reviewZhReference=成婚，由此加深了彼此的友谊。" + MARK)
    for title, blueprint in NAMED_TITLES.items():
        write("QudL10n.Character.NamedTitle", title, CLEAN.sub("", value(inputs[BLUEPRINT_NAME + blueprint, title])) + MARK)
    for (scope, key), node in sorted(inputs.items()):
        if scope.startswith(BLUEPRINT_NAME):
            text = CLEAN.sub("", value(node))
            if scope == BLUEPRINT_NAME + "ForceKnife":
                text = text.replace("{{C|力}}刀", "{{C|力场}}刀")
            write(LOADOUT_NAME + scope.removeprefix(BLUEPRINT_NAME), key, text + MARK)
        elif (scope.startswith(("EquipmentLoadoutSystem ", "EquipmentLoadoutManager ")) or scope == "Manage Equipment Set Header") \
                and (scope, key) not in current and value(node) != key:
            text = CLEAN.sub("", value(node)).replace("装备配置", "装备方案").replace("装备套装", "装备方案").replace("装备组", "装备方案")
            if scope == "EquipmentLoadoutSystem pick a loadout to activate":
                text = "切换到哪个装备方案？"
            if scope.endswith(" default name"):
                # These values initialize the name that the player may save.
                write(scope, key, text)
            else:
                write(scope, key, text + MARK)

    for scope, keys in {
        **COMPANION_ABILITY_LOGS,
        COMPANION_ABILITY: ("Prompt", " {{g|[toggled on]}}", " {{y|[toggled off]}}",
                            " {{K|[forbidden]}}", " {{Y|[allowed]}}"),
        COMPANION_DIRECTION: ("CannotHear",),
        COMPANION_FOLLOW: ("DistancePrompt",),
    }.items():
        for key in keys:
            write(scope, key, CLEAN.sub("", value(inputs[scope, key])) + MARK)
    for key, text in (("close", "近"), ("medium", "中"), ("far", "远")):
        write(COMPANION_FOLLOW, key, text + MARK)

    for scope, key in REALITY_STATUS_TEXT:
        write(scope, key, CLEAN.sub("", value(inputs[scope, key])) + MARK)
    for scope, key in EQUIPMENT_POWER_REUSED:
        write(scope, key, CLEAN.sub("", value(inputs[scope, key])) + MARK)
    for key, text in EQUIPMENT_POWER_TEXT.items():
        write(EQUIPMENT_POWER, key, text + MARK)
    charge_labels = {key: value(node) for key, node in inputs.items() if key[0].startswith(CHARGE_STATUS_PREFIX)}
    if len(charge_labels) != 42:
        raise ValueError("The stock seven-style charge table is incomplete")
    for (scope, key), text in charge_labels.items():
        write(scope, key, CLEAN.sub("", text) + MARK)
    for (scope, key), node in inputs.items():
        if scope == CHARGE_TAG or scope == POWER_ASSEMBLY or scope.startswith(POWER_TRANSMISSION):
            write(scope, key, CLEAN.sub("", value(node)) + MARK)
        if scope in {SAVED_SAP, SATELLITE, SATELLITE + ".Reason", "QudL10n.LOC-008075"} or scope.startswith(SAVED_DEVICE_RULES):
            write(scope, key, CLEAN.sub("", value(node)) + MARK)
        if scope.startswith(MODERN_ATTRIBUTE) or scope in {MODERN_BASE_VALUE, MODERN_COMPUTE, FOLLOWER_TELEPORT_LABEL, STAT_BOOST_LABEL}:
            chosen = STAT_TERMS.get(scope.removeprefix(MODERN_ATTRIBUTE))
            write(scope, key, (chosen or CLEAN.sub("", value(node))) + MARK)
    write("QudL10n.Character.Status", "Psychic Glimmer", CLEAN.sub("", value(inputs["QudL10n.Character.Status", "Psychic Glimmer"])) + MARK)
    write(SATELLITE, "OccludedUnknown", "\n{{rules|卫星供电信号受到遮挡。}}" + MARK)
    for key in ("Offer", "PickPhysical"):
        write(RAPID_ADVANCEMENT, key, CLEAN.sub("", value(inputs[RAPID_ADVANCEMENT, key])) + MARK)
    write(RAPID_ADVANCEMENT, "Advanced", "「=mutation=」快速提升了 =amount= 级，达到 {{C|=rank=}} 级！" + MARK)
    write(RAPID_ADVANCEMENT, "None", "你没有可以快速提升的身体=term=！" + MARK)
    for key in ("Mutation", "Module", "Other"):
        write(RAPID_ADVANCEMENT_EMPTY, key, CLEAN.sub("", value(inputs[RAPID_ADVANCEMENT_EMPTY, key])) + MARK)
    write(*EXPERIENCE_MEAL, CLEAN.sub("", value(inputs[EXPERIENCE_MEAL])) + MARK)
    write(*TURRET_CHIRP, CLEAN.sub("", value(inputs[TURRET_CHIRP])) + MARK)
    for (scope, key), node in inputs.items():
        if scope in (ACTIVE_PART_NAMES, ACTIVE_PART_NAMES + ".ButcheryTool"):
            write(scope, key, CLEAN.sub("", value(node)))
        if (scope, key) not in current and scope != "Active Part Local Failure RegenTank" and (scope == ARCHIVED_ACTIVE_PART_PREFIX + "SolarArray"
                or scope.startswith(("QudL10n.ItemEquipment.Device.ConfiguredStatus.", "Active Part Local Failure ",
                                     "SlottedCellCharger Status "))):
            write(scope, key, CLEAN.sub("", value(node)) + MARK)
    _, archived = read_catalogs(release)
    archived_names = {node.get("ID"): value(node) for node in archived.iter("string")
                      if node.get("Context") == ARCHIVED_ACTIVE_PART_PREFIX + node.get("ID", "")}
    for key in sorted(ARCHIVED_ACTIVE_PART_NAMES):
        text = ACTIVE_PART_TERM_REVISIONS.get(key, CLEAN.sub("", archived_names[key]))
        write(ACTIVE_PART_NAMES, key, text + MARK)
    for kind, lookup, raw in ARCHIVED_EFFECT_TITLE_GAPS:
        text = ARCHIVED_EFFECT_TITLE_TERMS.get(kind, CLEAN.sub("", value(inputs[lookup, raw])))
        write(EFFECTS, EFFECTS + ":ArchivedEffectName:" + part("XRL.World.Effects." + kind) + raw, text + MARK)
    for key, text in FORCED_PHASE_DAMAGE.items():
        write("QudL10n.RightPanelLog.LegacyDamage", key, text + MARK)

    for scope, key in sorted(LIFE_DRAIN_FEEDBACK | {SUBMERGED_DENIAL, ("QudL10n.LOC-007540", "&Cmotivated")}):
        text = CLEAN.sub("", value(inputs[scope, key]))
        # The interrupt's complete message already carries a revision marker.
        write(scope, key, text if scope.endswith("LOC-014333") else text + MARK)
    for kind, scope, raw in (
        ("LifeDrain", "QudL10n.LOC-007631", "syphoned"),
        ("Submerged", "Submerged Effect DisplayName", "{{B|submerged}}"),
    ):
        state("XRL.World.Effects." + kind, raw, CLEAN.sub("", value(inputs[scope, raw])) + MARK)
    state("XRL.World.Effects.Rubbergum_Tonic", "{{rubbergum|rubbergum}} tonic", "{{rubbergum|胶齿}}药剂" + MARK)
    write("Run Duration Left", "=duration= =duration.pluralize:round= left.", "还剩 =duration= 回合。" + MARK)

    for key in ("TagProne", "[{{B|prone}}]"):
        write(STATUS_FEEDBACK, key, CLEAN.sub("", value(inputs[STATUS_FEEDBACK, key])) + MARK)
    for key in ("You cannot charge while flying.", "You cannot charge while overburdened.",
                "You cannot charge while in melee combat.", "You cannot charge a flying target.", "You must charge at a target!"):
        write(CHARGE_FAILURES, key, CLEAN.sub("", value(inputs[CHARGE_FAILURES, key])) + MARK)
    write(CHARGE_FAILURES, "Charge", CLEAN.sub("", value(inputs["Charge ActivatedAbility Name", "Charge"])) + MARK)
    minimum = value(inputs["QudL10n.LOC-014765", "You must charge at least =count.cardinal= spaces."])
    maximum = value(inputs[JUKE_FAILURES, "ChargeRange"])
    write(CHARGE_FAILURES, "MinimumRange", CLEAN.sub("", minimum).replace(" =count= ", "=count=") + MARK)
    write(CHARGE_FAILURES, "MaximumRange", CLEAN.sub("", maximum).replace("=range=", "=count=") + MARK)
    for cause in ("Charge", "WallOne", "WallTwo", "Walls"):
        for shape in ("Fragment", "Hit", "Zero"):
            key = cause + shape
            write(CHARGE_DAMAGE, key, CLEAN.sub("", value(inputs[CHARGE_DAMAGE, key])) + MARK)
    for key in ("JukeRooted", "JukeOccupied"):
        write(JUKE_FAILURES, key, CLEAN.sub("", value(inputs[JUKE_FAILURES, key])) + MARK)
    juke_solid = value(inputs["QudL10n.LOC-014778", "You cannot juke into =target.exactDefiniteName=."])
    write(JUKE_FAILURES, "JukeSolid", CLEAN.sub("", juke_solid).replace("=target.exactDefiniteName|reviewZhReference=", "=target=") + MARK)
    write(JUKE_FAILURES, "Juke where?", "往哪个方向闪避？" + MARK)
    missing_throw_weapon = "You do not have a thrown weapon equipped."
    write(JUKE_FAILURES, missing_throw_weapon, CLEAN.sub("", value(inputs[JUKE_FAILURES, missing_throw_weapon])) + MARK)

    loss_context = "QudL10n.RightPanelLog.CirculatoryLoss"
    for key in ("bleeding", "leaking", "oozing", "fluxing", "hemorrhaging"):
        text = CLEAN.sub("", value(inputs[loss_context, key])).replace("渗出通量液", "逸流")
        write(BLEEDING_DISPLAY, "Term." + key, "大出血" if key == "hemorrhaging" else text)
    for key, text in (("bleeding", "鼻出血"), ("leaking", "鼻部泄漏"), ("oozing", "鼻部渗液"), ("fluxing", "鼻部逸流")):
        write(BLEEDING_DISPLAY, "Term.nasal-" + key, text)
    write(BLEEDING_DISPLAY, "State.Nasal", "鼻部=loss=" + MARK)
    write(BLEEDING_DISPLAY, "State.Cerebral", "脑部=loss=" + MARK)
    write("QudL10n.LOC-007646", "nose=lossNoun=", CLEAN.sub("", value(inputs["QudL10n.LOC-007646", "nose=lossNoun="])) + MARK)
    for action in ("Start", "Stop"):
        for count in ("nose", "noses"):
            for wound in (0, 1):
                key = f"Nasal.{action}.{count}.{wound}"
                write(BLEEDING_DISPLAY, key, CLEAN.sub("", value(inputs[BLEEDING_DISPLAY, key])) + MARK)
    for kind in ("bleeding", "leaking", "oozing", "fluxing", "hemorrhaging",
                 "nasal-bleeding", "nasal-leaking", "nasal-oozing", "nasal-fluxing",
                 "SunderNosebleed", "SunderProcessor", "SunderHemorrhage", "SunderPsychic"):
        scope = "QudL10n.RightPanelLog.LegacyDamage" if kind.startswith("Sunder") else CIRCULATORY_DAMAGE
        for shape in ("Fragment", "Positive", "Zero"):
            key = kind + "." + shape
            if kind == "hemorrhaging":
                text = value(inputs[scope, "bleeding." + shape]).replace("流血", "大出血")
            else:
                text = value(inputs[scope, key])
            text = CLEAN.sub("", text).replace("渗出通量液", "逸流")
            write(CIRCULATORY_DAMAGE, key, text.replace("=type|", "=damageType|") + MARK)

    for scope, expected in ((REPUTATION_CHANGE, 14), (REPUTATION_PROMOTION, 1),
                            (REPUTATION_SHRINES[0], 9), (REPUTATION_SHRINES[1], 10)):
        frames = {key: node for (context, key), node in inputs.items() if context == scope}
        if len(frames) != expected:
            raise ValueError(f"Unexpected reputation notice count: {scope}")
        for key, node in sorted(frames.items()):
            text = CLEAN.sub("", value(node))
            if scope in REPUTATION_SHRINES:
                text = text.replace("库德", "卡德")
            write(scope, key, text if key.startswith("WaterRitual") else text + MARK)

    panel_rules = effect_panel_frames(inputs, write)
    effect_panel_contexts(inputs, write)
    contest_frames = sorted(key for key in inputs if key[0] == REALITY_CONTEST)
    if len(contest_frames) != 6:
        raise ValueError("Expected six reviewed reality contest prompts.")
    for key in contest_frames:
        write(*key, CLEAN.sub("", value(inputs[key])) + MARK)
    for raw in ("=adjective= =sourceName=", "=adjective= =preposition= =sourceName="):
        write(STUCK_STATE, raw, CLEAN.sub("", value(inputs[STUCK_STATE, raw])) + MARK)
    write(STUCK_DETAILS, STUCK_NAMED, "=adjective|reviewZhStuckAdjective=（=name.reviewZhSpatialLocation#preposition=）")
    raw = "=adjective= where =subject.exactItIs=."
    write(STUCK_DETAILS, raw, CLEAN.sub("", value(inputs[STUCK_DETAILS, raw]))
          .replace("=subject.name=", "=subject.name|reviewZhWithoutMark="))
    for raw in ("Grabbed", "Stuck"):
        write(STUCK_MOVE, raw, CLEAN.sub("", value(inputs[STUCK_MOVE, raw])) + MARK)
    raw = "You are =adjective=!"
    write(STUCK_FALLBACK, raw, CLEAN.sub("", value(inputs[STUCK_FALLBACK, raw])) + MARK)
    for raw in ("*grabbed*", "*stuck*"):
        write(STUCK_PARTICLE, raw, CLEAN.sub("", value(inputs[STUCK_PARTICLE, raw])).replace("擒住", "抓住") + MARK)
    for (context, raw), node in sorted(inputs.items()):
        if context == COMPANION:
            text = CLEAN.sub("", value(node)).replace("被吞覆", "被吞没")
            write(context, raw, text + MARK)
    for raw, context in COMPANION_NATIVE_LABELS.items():
        text = CLEAN.sub("", value(inputs[context, raw]))
        if raw == "dehydrated":
            text = text.removesuffix("的")
        write(COMPANION, raw, text + MARK)
        # Producers using a native lookup may already have received this label from the language pack.
        write(COMPANION, text, text + MARK)
    write(COMPANION, "脱水的", "脱水" + MARK)
    write(COMPANION, "干瘪的", "严重脱水" + MARK)
    blocked = CLEAN.sub("", value(inputs[ENGULFMENT, "Blocked"]))
    write(ENGULFMENT, "Blocked", blocked + MARK)
    for kind, context, raw in (
        ("LiquidCovered", "QudL10n.LOC-007632", "covered in liquid"),
        ("RifleMark", "QudL10n.LOC-007667", "{{R|marked}}"),
    ):
        state("XRL.World.Effects." + kind, raw, CLEAN.sub("", value(inputs[context, raw])) + MARK)
    low_power = "{{r|low power}}"
    state("XRL.World.Effects.EnergyCellChargeLevelEffect", low_power,
          CLEAN.sub("", value(inputs["QudL10n.LOC-007149", low_power])) + MARK)

    melee_hits = {
        f"{side}.{mode}.{damage}.{critical}"
        for side in ("attack", "defend")
        for mode in ("terse", "verbose.armed", "verbose.unarmed")
        for damage in ("positive", "zero")
        for critical in ("critical", "normal")
    }
    for key in sorted(melee_hits):
        text = CLEAN.sub("", value(inputs[MELEE_HIT, key])).replace("［=roll=］", "［命中检定 =roll=］")
        write(MELEE_HIT, key, text + MARK)
    for key in ("Direct", "Heard", "HeardDirection", "Seen", "SeenDirection"):
        text = CLEAN.sub("", value(inputs[MELEE_INTERRUPT, key])).replace("=actor=在=direction=", "=actor==direction=")
        write(MELEE_INTERRUPT, key, text + MARK)
    for loc in MELEE_OUTCOMES:
        key = f"LOC-{loc:06d}"
        [node] = [node for (scope, _), node in inputs.items() if scope == f"QudL10n.RightPanelLog.{key}"]
        text = CLEAN.sub("", value(node)).replace("［=roll=］", "［命中检定 =roll=］")
        write(MELEE_OUTCOME, key, text + MARK)
    critical = inputs["QudL10n.CombatDamage.Feedback", "*critical hit*"]
    write(MELEE_OUTCOME, "LOC-002859", CLEAN.sub("", value(critical)) + MARK)
    for loc in (2852, 2854, 2855, 2856, 2857):
        key = f"LOC-{loc:06d}"
        [node] = [node for (scope, _), node in inputs.items() if scope == f"QudL10n.RightPanelLog.{key}"]
        text = CLEAN.sub("", value(node)).replace("+=av=", "=armor=")
        write(MELEE_GUARD, key, text + MARK)
    shield = inputs["QudL10n.CombatDamage.Feedback", "ShieldBlock"]
    write(MELEE_GUARD, "LOC-002853", CLEAN.sub("", value(shield)).replace(" =armor=", "=armor=") + MARK)
    for key, text in {
        "Resisted": "*抵住了*",
        "ResistTarget": "=target=抵住了你的盾击。",
        "ResistPlayer": "你抵住了=target=的盾击。",
        "NeedsShield": "必须装备盾牌才能使用盾击。",
        "ShieldTitle": "盾击",
        "ShieldReach": "你够不到=target=，无法发动盾击。",
        "NoShieldTarget": "那个方向没有可以盾击的目标。",
        "ShieldSelf": "不能盾击自己。",
        "SlamTitle": "要猛击哪里？",
        "SlamSelf": "确定要猛击自己吗？",
    }.items():
        write(MELEE_ABILITY, key, text + MARK)
    for key, source in {
        "CannotSlam": "NoTarget", "SlamReach": "OutOfReach", "NoSlamTarget": "There's nothing there to slam.",
        "NoWeapon": "You have no weapon!", "NotStrongEnough": "NotStrongEnough", "DoorOpen": "DoorOpen",
    }.items():
        text = CLEAN.sub("", value(inputs["QudL10n.RightPanelLog.CudgelSlam", source]))
        write(MELEE_ABILITY, key, text + MARK)
    for scope, loc, key in (
        (CUDGEL_FOLLOWUP, "LOC-005311", "Backswing"), (CUDGEL_FOLLOWUP, "LOC-005312", "Backswing"),
        (CUDGEL_FOLLOWUP, "LOC-005370", "Prepare"), (GENOME_OUTCOME, "LOC-002165", "Statement"),
        (GENOME_OUTCOME, "LOC-002168", "Statement"),
    ):
        text = CLEAN.sub("", value(inputs["QudL10n.RightPanelLog." + loc, key]))
        if loc == "LOC-005370":
            text = text.replace("你做好了拆砸的准备。", "你做好了发动拆毁的准备。")
        write(scope, loc, text + MARK)
    points = {CLEAN.sub("", value(inputs["QudL10n.LOC-002171", "Your genome destabilizes and you gain =count.cardinal= mutation " + suffix]))
              for suffix in ("point.", "points.")}
    [point_text] = points
    food_points = {CLEAN.sub("", value(inputs["QudL10n.LOC-003384", "Your genome destabilizes and you gain =count.cardinal= mutation " + suffix]))
                   for suffix in ("point.", "points.")}
    if food_points != points:
        raise ValueError("The two original mutation point displays no longer share the same translation.")
    write(GENOME_OUTCOME, "LOC-002171", point_text.replace(" =count= 个", "=count=个") + MARK)
    for key in ("=devicePossessive= flywheel tears itself apart!", "=devicePossessive= =componentDescription= tears itself apart!"):
        write(FLYWHEEL_BREAKAGE, key, CLEAN.sub("", value(inputs[FLYWHEEL_BREAKAGE, key])) + MARK)
    timer = CLEAN.sub("", value(inputs["QudL10n.LOC-002487", "=remaining= turns remain until you stop demolishing."]))
    write(CUDGEL_FOLLOWUP, "LOC-002487", timer.replace("还有 =remaining= 回合停止拆毁。", "拆毁状态还会持续=remaining=回合。") + MARK)
    for key in ("AggressiveSwipe", "Blocked", "DefensiveSwipe", "Interrupted", "Through", "En garde!",
                "There's nothing there to lunge at.", "There's nothing there to lunge away from.",
                "There's nothing there to swipe at.", "There's nothing there you can lunge at.",
                "There's nothing there you can swipe at."):
        text = CLEAN.sub("", value(inputs[LONG_BLADES, key])).replace("挥斩", "挥击")
        write(LONG_BLADES, key, text + MARK)
    for key, text in {
        "GuardRemaining": "备战姿态还会持续=turns=回合。",
        "Lunge": "突刺",
        "Swipe": "挥击",
        "You must be in a long blade stance to use that ability.": "必须摆出长刃架势才能使用这项能力。",
        "You must have a long blade equipped to switch stances.": "必须装备长刃才能切换架势。",
        "You must have a long blade equipped in your primary hand to lunge.": "主手必须装备长刃才能突刺。",
        "You must have a long blade equipped in your primary hand to swipe.": "主手必须装备长刃才能挥击。",
        "You must have a long blade equipped to effectively yell out 'En garde!'": "必须装备长刃才能进入备战姿态。",
    }.items():
        write(LONG_BLADES, key, text + MARK)
    for key in ("HeldGround", "Pushed", "Resisted", "Through"):
        text = CLEAN.sub("", value(inputs[KICKBACK, key]))
        if key == "Through":
            text = text.replace("却直接穿了过去", "这一脚却穿了过去")
        write(KICKBACK, key, text + MARK)
    for key in sorted(STATUS_PARTICLES | {PARALYZED_POPUP, "{{y|[{{B|swimming}}]}}", "{{y|[{{B|wading}}]}}",
                "Your {{sphynx|sphynx}} {{Y|salt}} is about to run out. Would you like to return to the start of your vision?"}):
        text = CLEAN.sub("", value(inputs[STATUS_FEEDBACK, key]))
        if key == "*paralyzed*" or key == PARALYZED_POPUP:
            text = text.replace("瘫痪", "麻痹")
        write(STATUS_FEEDBACK, key, text + MARK)
    paralysis_name = "{{C|paralyzed}}"
    state("XRL.World.Effects.Paralyzed", paralysis_name, CLEAN.sub("", value(inputs["QudL10n.LOC-007651", paralysis_name])) + MARK)
    cripple = CLEAN.sub("", value(inputs[CRIPPLE_NOTICE, "Crippled"]))
    write(CRIPPLE_NOTICE, "Crippled", cripple.replace("持续 =rounds= 回合", "持续=rounds=回合") + MARK)
    for key in ("ExistingArmorPenalty", "NewArmorPenalty", "ExistingMentalArmorPenalty", "NewMentalArmorPenalty",
                "CrackedEquipment"):
        text = CLEAN.sub("", value(inputs[STATUS_FEEDBACK, key]))
        write(STATUS_FEEDBACK, key, text.replace(" -=amount=", "-=amount=") + MARK)
    cracked = CLEAN.sub("", value(inputs[CRACKED_NOTICE, "Cracked"]))
    write(CRACKED_NOTICE, "Cracked", cracked.replace("裂开", "开裂") + MARK)
    cracked_tag = "[{{r|cracked}}]"
    tag = CLEAN.sub("", value(inputs["ShatteredArmor Display Name Tag", cracked_tag]))
    write(STATUS_FEEDBACK, cracked_tag, tag.replace("破裂", "开裂") + MARK)
    rusted_name = "{{r|rusted}}"
    rusted_tag = f"[{rusted_name}]"
    state("XRL.World.Effects.Rusted", rusted_name, CLEAN.sub("", value(inputs["QudL10n.LOC-007672", rusted_name])) + MARK)
    for key in ("DustParticle", "RustParticle", rusted_tag):
        text = CLEAN.sub("", value(inputs[RUSTED_NOTICE, key]))
        write(STATUS_FEEDBACK, key, text.replace("生锈", "锈蚀") + MARK)
    write(STATUS_FEEDBACK, "RustedEquip", "=item=锈蚀严重，无法装备！" + MARK)
    broken_particle = "*=subject.name:withTitles|strip= broken*"
    write(BROKEN_PARTICLE, broken_particle, "*=subject.name:withTitles|strip=已损坏*" + MARK)
    broken_equip = "You can't equip =object.the.name=, =object.itis= broken!"
    write(BROKEN_EQUIP, broken_equip, "=object.name|reviewZhWithoutMark=已损坏，无法装备！" + MARK)
    for key in ("Self", "TooLarge", "Sealed", "EnterFailed.Player", "EnterFailed.Other", "ExitFailed.Player", "ExitFailed.Other", "Exited"):
        text = CLEAN.sub("", value(inputs[ENCLOSURE, key]))
        write(CONTAINMENT_FEEDBACK, key, text.replace("=place=", "=target=") + MARK)
    resisted = CLEAN.sub("", value(inputs[ENGULFMENT, "Resisted"])).replace("=engulfer=", "=actor=")
    write(CONTAINMENT_FEEDBACK, "Resisted", resisted + MARK)
    for key in ("TagEnclosed", "TagEngulfed"):
        text = CLEAN.sub("", value(inputs[STATUS_FEEDBACK, key]))
        write(CONTAINMENT_FEEDBACK, key, text.replace("=object=", "=target=").replace("吞裹", "吞没") + MARK)
    for key, text in {
        "EngulfTooLarge": "=actor=的体型太大，你吞不下。",
        "EngulfBlocked": "=actor=目前的状态使你无法将其吞下。",
        "EngulfFailed": "你没能吞下=target=。",
        "AlreadyIn": "你已经在=target=里了。",
        "NotEnclosed": "你现在没被关在里面。",
        "WrongEnclosure": "你被关在别处，没被关在=target=里。",
        "ExitBlocked": "你被关在=target=里，无法这么做。",
    }.items():
        write(CONTAINMENT_FEEDBACK, key, text + MARK)
    for key in ("AllAround", "Nearby", "There is no one there for you to entangle."):
        text = CLEAN.sub("", value(inputs[STASIS_ENTANGLER, key]))
        write(STASIS_ENTANGLER, key, text.replace("静滞力场", "停滞力场") + MARK)
    write(STASIS_ENTANGLER, "Stasis Entangler", "停滞缠结器" + MARK)
    for key in ("stasis field", "静滞力场", "停滞场"):
        write(STASIS_ENTANGLER, "Name:" + key, "停滞力场")
    for scope, key in STASIS_DEFLECTION:
        write(scope, key, CLEAN.sub("", value(inputs[scope, key])) + MARK)
    for key, text in {
        "Control": "=actor==tool==action=了=target=的=control==detail=。",
        "Device": "=actor==tool==action=了=target==detail=。",
        "Wind": "=actor==tool=给=target=上了发条=detail=。",
    }.items():
        write(POWER_ACTION, key, text + MARK)
    for verbs, text in (
        (("press", "click"), "按下"), (("flip", "toggle"), "拨动"), (("pull",), "拉动"), (("push",), "推动"),
        (("switch on", "turn on", "activate"), "开启"), (("switch off", "turn off", "deactivate"), "关闭"),
        (("wind", "wind up"), "上发条"),
    ):
        for verb in verbs:
            write(POWER_ACTION, "Verb:" + verb, text)
    for key, text in {
        "the power button on": "电源按钮", "the switch on": "开关", "a switch on": "开关", "the lever on": "操纵杆",
    }.items():
        write(POWER_ACTION, "Control:" + key, text)
    write(POWER_ACTION, "key", "钥匙")
    for group, name in (("Default wind", "Default"), ("Configured action", "Configured")):
        for outcome, raw in (
            ("failure", "=actorAction= to =actionVerb= =deviceName=, but =deviceIs= unresponsive."),
            ("success", "=actorAction= =deviceName=."),
        ):
            text = CLEAN.sub("", value(inputs[f"Windup {group} {outcome}", raw]))
            text = (text.replace("=actor.exactLegacyMessageSubject:reviewZh=", "=actor=")
                    .replace("=deviceName|reviewZhReference|reviewZhOwnedReference|reviewZhWithoutMark=", "=device=")
                    .replace("=actionId|reviewZhAction:device|reviewZhWithoutMark=", "=action="))
            write(WINDUP, name + outcome.title(), text + MARK)
    scope = "QudL10n.ItemEquipment.StockDeviceAction"
    for key in ("WindUp", "CookWhipUp", "CookPreserve", "CookPreserveExotic",
                "ToggleForceEmitterDeactivate", "PowerSwitchOff", "RemotePowerSwitchOff"):
        write(scope, key, CLEAN.sub("", value(inputs[scope, key])) + MARK)
    for kind, group, raw in ARMOR_PANEL_TEMPLATES:
        text = CLEAN.sub("", value(inputs[f"{kind} {group}", raw])).replace("=penalty=", "=amount=")
        if text.count("=amount=") != 1:
            raise ValueError(f"Invalid armor status number: {kind} {group}")
        text = (text.replace("护甲破损", "破甲") if kind == "ShatterArmor"
                else text.replace("心灵护甲破损", "灵能破甲").replace("心灵护甲", "精神护甲"))
        key = f"Armor{group}:" + part("XRL.World.Effects." + kind) + raw.replace("=penalty=", "=amount=")
        write(EFFECTS, EFFECTS + ":" + key, text.replace(" -=amount=", "-=amount=") + MARK)
    for kind, context, raw in ARMOR_PANEL_LABELS:
        text = CLEAN.sub("", value(inputs[context, raw])).replace("护甲破损", "破甲").replace("破裂", "开裂")
        state("XRL.World.Effects." + kind, raw, text + MARK)

    frame = current[AUTOACT, AUTOACT_FORM]
    previous = value(frame)
    if previous.count("=because=") != 1:
        raise ValueError("The original AutoAct cause placeholder was not found.")
    frame.set("Value", previous.replace("=because=", "=because|reviewZhExploreReason=")
              + "=because|reviewZhExploreStamp=")
    frame.set("QudL10nScoped", "true")
    for loc in sorted(GUARD):
        _, raw, text = reviewed[loc]
        write(SCOPE, SCOPE + ":Explore:" + raw, text)

    for loc in sorted(GENERIC):
        _, raw, text = reviewed[loc]
        write(SCOPE, SCOPE + ":Effect:" + raw, text)

    for loc in sorted(LITERAL | DESCRIPTIONS):
        call, raw, text = reviewed[loc]
        kind = call["caller"].split("::", 1)[0]
        if loc == MENTAL_ARMOR_STATE:
            text = text.replace("灵能撕裂", "灵能破甲") + MARK
        state(kind, raw, text)
    # The archived Two-Headed examples also use the stock default restraint adjective.
    state("XRL.World.Effects.Stuck", "stuck", "束缚")

    for loc in sorted(NATIVE):
        call, raw, text = reviewed[loc]
        key = call["design"]["context"], raw
        if key not in inputs:
            raise ValueError(f"Missing native effect display resource: {loc}")
        if loc in CAUSE_ALIASES:
            kind = call["caller"].split("::", 1)[0]
            observed = {raw, CLEAN.sub("", value(inputs[key])), *CAUSE_ALIASES[loc]}
            for source in sorted(observed - {text}):
                write(EFFECTS, EFFECTS + ":EffectCause:" + part(kind) + source, text)

    fallback = "=effect.being.effected:reviewZh#definite|reviewZhEffectCause="
    original = value(inputs[TWO_HEADED, TWO_HEADED_FORM])
    if original.count(fallback) != 1:
        raise ValueError("The reviewed Two-Headed cause placeholder was not found.")
    write(TWO_HEADED, TWO_HEADED_FORM,
          CLEAN.sub("", original).replace(fallback, "=effect.reviewZhEffectCause#definite=") + MARK)
    for loc in sorted(SPOT_PATCHED | SPOT_REUSED | {SPOT_DEFAULT}):
        call, raw, text = reviewed[loc]
        context = call["design"]["context"]
        if (context, raw) not in inputs:
            raise ValueError(f"Missing native hostile perception lookup: {loc}")
        if loc not in SPOT_REUSED:
            write(context, raw, text)

    for visibility in ("", ":notvisible"):
        for action in (", so you refrain from", " and stop"):
            raw = ("=subject.Does#verb= =object.an:withTitles" + visibility
                   + "= =subject.generalDirection:noHere#object=" + action + " =autoActDescription=.")
            text = CLEAN.sub("", value(inputs[SPOT, raw]))
            direction = "=subject.generalDirection:noHere:reviewZhLocation#object="
            target = "=object.name:withTitles" + visibility + "="
            if text.count(direction) != 1 or text.count(target) != 1:
                raise ValueError(f"Unexpected direction or target in reviewed {SPOT} template: {raw}")
            text = text.replace(direction, "=subject.to.its.direction:general:reviewZhLocation#object=")
            text = text.replace(target, "=object.an:withTitles" + visibility + "|reviewZhReference=")
            write(SPOT, raw, text + MARK)

    for loc in sorted(CAMPFIRE_PATCHED):
        call, raw, text = reviewed[loc]
        write(call["design"]["context"], raw, text)
    for loc in sorted(CAMPFIRE_REUSED | {CAMPFIRE_BOOK}):
        _, raw, text = reviewed[loc]
        if text != "{{|=" + raw + "=}}":
            raise ValueError(f"Unexpected stock ingredient name wrapper: {loc}")
    meal = current[MEAL, MEAL_FORM]
    meal.set("Value", value(meal) + MARK)
    native_effects = {
        "Hooked Effect Move Failure Message", "Hooked Effect Break Free Particle Text",
        "Ill Effect Apply Default Player Message", "Ill Effect Remove Player Message",
    } | HOOKED_BREAK
    for scope in sorted(native_effects):
        (key,) = [key for key in inputs if key[0] == scope]
        write(*key, CLEAN.sub("", value(inputs[key])) + (MARK if scope in HOOKED_BREAK else ""))
    for context, raw in ((IMPALED_FLOAT, "*impaled*"), (LATCH, "*broke free*"),
                         (CARDIAC_ILL, "You feel shaken and infirm."), (TRAP_CAUSE, "Trap")):
        write(context, raw, CLEAN.sub("", value(inputs[context, raw])) + MARK)
    for (context, raw), node in inputs.items():
        if context == IMPALER:
            write(context, raw, CLEAN.sub("", value(node)) + MARK)
    latch_unknown = "Has been latched onto.\nCan't move without breaking free first."
    latch_with_weapon = "Has been latched onto by =weapon.exactAShort=.\nCan't move without breaking free first."
    write(LATCH_DETAILS, latch_unknown, CLEAN.sub("", value(inputs[LATCH_DETAILS, latch_unknown])) + MARK)
    write(LATCH_DETAILS, "Named", CLEAN.sub("", value(inputs[LATCH_DETAILS, latch_with_weapon]))
          .replace("=weapon.exactAShort|reviewZhReference|reviewZhWithoutMark=", "=source=") + MARK)
    for shape in ("Fragment", "Positive", "Zero"):
        for source in ("Named", "Unknown"):
            key = shape + "." + source
            text = CLEAN.sub("", value(inputs[DAMAGE_DEFAULT, key])) + MARK
            write(DAMAGE_DEFAULT, key, text)
            if "攻击" not in text:
                raise ValueError(f"The reviewed attack frame changed: {key}")
            write(DAMAGE_IMPALEMENT, key, text.replace("攻击", "穿刺"))
            write(DAMAGE_SHRAPNEL, key, text.replace("攻击", "破片"))
    for (context, key), node in sorted(inputs.items()):
        if context == DAMAGE_COLD:
            write(context, key, CLEAN.sub("", value(node)) + MARK)
    return ET.tostring(root, encoding="utf-8", xml_declaration=True), panel_rules
