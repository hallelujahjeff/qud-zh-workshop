"""Join the verified DLL diff to the archived localization records and Harmony evidence."""

import argparse
from base64 import b64decode
from collections import Counter, defaultdict
import csv
import json
from pathlib import Path
import re
from xml.etree import ElementTree as ET

from reconcile_archived_existing import (
    AND_LIST_SITES, ARC_AVOIDANCE_DETAIL, ARCHIVED_DAMAGE_SITES, AUTOEXPLORE_DISPATCH_DETAIL, BLACK_MOTE_SITES, CALL_TO_ARMS_WARNING_FRAME, CALL_TO_ARMS_WARNING_SCOPE,
    CALL_TO_ARMS_WARNING_SITES, CHALLENGE_DUEL_TYPES, CHALLENGE_LIBERATION_OUTPUTS, CHALLENGE_REVISIONS, CLASSIC_SKILL_MENU_SITES,
    CHIMERIC_GROWTH_DETAIL, CHIMERIC_GROWTH_KEY, CHIMERIC_GROWTH_SCOPE, DEVICE_STATUS_SITES, DISCOVERY_METHOD_OUTPUTS,
    DISCOVERY_PREFIX_EVIDENCE, DISCOVERY_PREFIX_LOC, MARRIAGE_GIFT_REVISION,
    CARAVAN_NOTE_DETAIL, OPENING_POPUP_DETAIL, SULTAN_SURFACE_DETAIL,
    DEATH_HEADING_DETAIL, FINALE_REWARD_DETAIL, FINALE_REWARD_HEADING, FINALE_REWARD_SCOPE, FINALE_SCRAP, FIND_SITE_SITES, WATER_CURSE_LOG_DETAIL,
    NATIVE_HARVEST_ARGS, NATIVE_HARVEST_DETAIL, NATIVE_HARVEST_SITES, SELF_WARMING_DETAIL,
    CONFIGURED_COMBAT_PROOF, CONFIGURED_NOTICE_OUTLETS, CONFIGURED_PHASE_SITES, FARM_NATIVE_PROOF, FARM_NATIVE_SITES, FARM_SOURCE_SITES,
    PROJECTILE_RAW_PROOF, SEVERED_ITEM_DETAIL,
    SKY_SOURCE_PROOF, SKY_SOURCE_SITES, THIRST_SITES, TRAUMA_PLATE_SITES,
    NATIVE_ABILITY_ACQUISITION_SITES, NATIVE_BAETYL_REWARD_DETAIL, NATIVE_BAETYL_REWARD_SITES, NATIVE_VEHICLE_DEVICE_METHODS, TONGUE_ON_EAT_SITES,
    ARCHIVE_EXISTING_DISPLAY_LOCS, ARCHIVE_PLAYER_DISPLAY_SITES, COMPOSITE_STATUS_PROBE, EFFECT_TITLE_ROUTES, HIT_VOMIT_VOLUME_PROBE, archive_entries,
    archive_fixed_outlet_evidence, archive_player_display_evidence, changed_methods, composite_effect_receipts,
    digest, dynamic_effect_title_evidence, effect_title_dispatch_evidence, fixed_mutation_evidence, fresh, hooks, json_read,
    mutation_details_evidence, mutation_text_evidence, native_mutation_argument_evidence, replace,
)
from reconcile_harmony_coverage import AUDIT, DEFAULT_RELEASE, ROOT, caller_name, csv_bytes, csv_rows
from catalogs.liquid_notice_catalog import TONGUE, TONGUE_MESSAGE
from catalogs.remaining_notice_catalog import POWER_STATES, POWER_STATUS
from catalogs.special_death_catalog import ARCHIVED_DAMAGE_CAUSES, BLUEPRINT_DAMAGE
from catalogs.status_notice_catalog import ACTIVE_PART_NAMES, ACTIVE_PART_TERM_REVISIONS, ARCHIVED_ACTIVE_PART_PREFIX

SITE_TOKEN = re.compile(r"^PANEL-([0-9A-F]{8})-[0-9A-F]+$")
SEMANTIC_TOKEN = re.compile(r"(?:^|[/\\])SemanticSources[/\\]([0-9A-F]{8})\.cs(?::|$)")
DAMAGE_BUILD_METHOD = "060045FD"
DAMAGE_ROUTE = "归档 IL 新增伤害日志查表"
DAMAGE_EVENT_METHOD = "06009217"
THIRST_METHOD = "06009D40"
THIRST_JOURNAL = "System.Void XRL.World.Parts.Physics::QudL10nSetThirstJournal(System.String,XRL.World.GameObject)"
SELF_WARMING_METHOD = "06009B5F"
SELF_WARMING_SCOPE = "QudL10n.LOC-003121"
SELF_WARMING_KEYS = {
    (SELF_WARMING_SCOPE, "You vibrate to warm =actor.exactLegacyItself=!"),
    (SELF_WARMING_SCOPE, "=actor.exactLegacyMessageSubject==actor.exactSpacedVerb:vibrate= to warm =actor.exactLegacyItself=!"),
}
SELF_WARMING_OPERANDS = {
    ("literal", "to warm", "1", "0"),
    ("literal", "!", "1", "0"),
    ("call", "System.Void XRL.World.Parts.HeatSelfOnFreeze::QudL10nWarmSelf(System.String,XRL.World.GameObject,XRL.World.GameObject)", "0", "1"),
    ("call", "System.Void XRL.World.IComponent`1<XRL.World.GameObject>::DidXToY("
             "System.String,System.String,XRL.World.GameObject,System.String,System.String,System.String,System.String,"
             "XRL.World.GameObject,XRL.World.GameObject,System.Boolean,System.Boolean,System.Boolean,System.Boolean,System.Boolean,"
             "XRL.World.GameObject,XRL.World.GameObject,XRL.World.GameObject,System.Boolean,System.Boolean,System.Boolean,"
             "System.Boolean,System.Boolean,XRL.World.GameObject,System.String)", "1", "0"),
}
NATIVE_HARVEST_METHOD = "0600A9BD"
NATIVE_HARVEST_OPERANDS = {
    ("call", "System.Void XRL.World.Parts.Harvestable/<>c__DisplayClass35_0::.ctor()", "1", "0"),
    ("call", "System.Void XRL.World.Parts.Harvestable/<>c__DisplayClass35_0__QudL10n::.ctor()", "0", "1"),
    ("call", "XRL.World.GameObject XRL.World.IPart::get_ParentObject()", "20", "28"),
    ("call", "XRL.World.Text.ReplaceBuilder XRL.World.Text.ReplaceBuilder::SetArgument(System.String,System.Object,System.Boolean)", "14", "42"),
    ("call", "System.Boolean Extensions::IsNullOrEmpty(System.String)", "0", "16"),
    ("literal", "harvest", "4", "8"),
    ("literal", "", "8", "24"),
    *(("literal", value, "0", "4") for value in ("default", "configured", "override", *NATIVE_HARVEST_ARGS)),
}
DRINK_MESSAGE_METHOD = "06003C24"
DRINK_MESSAGE_SCOPE = "QudL10n.RightPanelLog.DrinkMessage"
DRINK_SCALD_SCOPE = "QudNativeReview MessageOnDrink Message"
DRINK_MESSAGE_OPERANDS = {
    ("literal", DRINK_MESSAGE_SCOPE, "0", "1"),
    ("literal", DRINK_SCALD_SCOPE, "0", "1"),
    ("adjacent-literals", DRINK_SCALD_SCOPE, "0", "1"),
    ("call", "System.String XRL.Language.Strings::RightPanelLiteral(System.String,System.String)", "0", "1"),
    ("call", "System.String XRL.Language.Strings::NativeReviewDisplay(System.String,System.String)", "0", "1"),
}
COMPACT_STAT_TITLE_METHOD = "0600D2B5"
COMPACT_STAT_TITLE_OPERANDS = {
    ("literal", "reviewZh", "0", "1"),
    ("call", "System.Boolean XRL.World.Text.Delegates.VariableContext::HasParameter(System.String)", "0", "1"),
    ("call", "System.ReadOnlySpan`1<System.Char> System.String::op_Implicit(System.String)", "0", "1"),
    ("call", "System.Boolean XRL.Blueprints.StatisticBlueprint::TryGet(System.ReadOnlySpan`1<System.Char>,XRL.Blueprints.StatisticBlueprint&)", "0", "1"),
}
ABILITY_ACQUISITION_METHOD = "060097F1"
ABILITY_ACQUISITION_LOOKUP = "System.String XRL.World.Parts.ActivatedAbilityEntry::QudL10nAbilityName(System.Boolean)"
CALL_TO_ARMS_WARNING_METHOD = "06006E6A"
CALL_TO_ARMS_WARNING_OPERANDS = {
    ("literal", CALL_TO_ARMS_WARNING_FRAME, "1", "2"),
    ("call", "XRL.XRLGame XRL.The::get_Game()", "2", "3"),
    ("literal", CALL_TO_ARMS_WARNING_SCOPE, "0", "1"),
    ("adjacent-literals", CALL_TO_ARMS_WARNING_SCOPE, "0", "1"),
    ("call", "System.Boolean XRL.Language.Strings::TryRightPanel(System.String,System.String,System.String&)", "0", "1"),
    ("call", "XRL.World.Text.ReplaceBuilder XRL.GameText::StartReplace(System.String)", "0", "1"),
    ("literal", "name", "0", "1"),
    ("call", "System.String XRL.Language.Strings::RightPanelWithoutMark(System.String)", "0", "1"),
    ("call", "XRL.World.Text.ReplaceBuilder XRL.World.Text.ReplaceBuilder::SetArgument(System.String,System.Object,System.Boolean)", "0", "1"),
    ("call", "System.String System.Object::ToString()", "0", "1"),
}
BAETYL_REWARD_METHOD = "060094EB"
BAETYL_REWARD_SCOPE = "QudL10n.RightPanelLog.RandomAltarBaetyl"
BAETYL_REWARD_OPERANDS = {
    ("literal", BAETYL_REWARD_SCOPE + ".", "0", "1"),
    ("call", "System.String System.String::Concat(System.String,System.String)", "0", "1"),
    ("call", "System.Boolean XRL.Language.Strings::TryRightPanel(System.String,System.String,System.String&)", "0", "1"),
    ("call", "System.String XRL.Language.Strings::RightPanelWithoutMark(System.String)", "0", "2"),
    ("literal", BAETYL_REWARD_SCOPE, "0", "1"),
    ("adjacent-literals", BAETYL_REWARD_SCOPE, "0", "1"),
    ("call", "System.String XRL.Language.Strings::RightPanelLiteral(System.String,System.String)", "0", "1"),
}
TONGUE_METHOD = "0600A1D9"
TONGUE_OPERANDS = {
    ("literal", TONGUE_MESSAGE, "1", "2"),
    ("literal", TONGUE, "0", "1"),
    ("adjacent-literals", TONGUE, "0", "1"),
    ("call", "System.String XRL.Language.Strings::_S(System.String,System.String)", "0", "1"),
}
AND_LIST_METHOD = "06004420"
AND_LIST_OPERANDS = {
    ("call", "System.Int32 System.Collections.Generic.IReadOnlyCollection`1<System.String>::get_Count()", "6", "7"),
    ("call", "!0 System.Collections.Generic.IReadOnlyList`1<System.String>::get_Item(System.Int32)", "6", "8"),
    ("call", "System.Boolean System.String::Contains(System.Char)", "1", "2"),
    ("call", "XRL.World.Text.TextBuilder XRL.World.Text.TextBuilder::Append(System.String)", "3", "4"),
    ("call", "System.String XRL.Language.LanguageLoader::get_ActiveLanguage()", "0", "1"),
    ("literal", "zh", "0", "1"),
    ("call", "System.Boolean System.String::op_Equality(System.String,System.String)", "0", "1"),
}
DEVICE_STATUS_METHOD = "0600A570"
DEVICE_STATUS_HELPER = "System.String XRL.World.Parts.IActivePart::QudL10nStatusPhrase(XRL.World.Parts.ActivePartStatus,System.Int32&)"
DEVICE_STATUS_OPERANDS = {
    ("call", DEVICE_STATUS_HELPER, "0", "1"),
    ("call", "System.String XRL.World.IComponent`1<XRL.World.GameObject>::_S(System.String,System.String)", "7", "0"),
    ("call", "System.Boolean XRL.World.Parts.BootSequence::IsObvious()", "1", "0"),
    ("call", "T XRL.World.GameObject::GetPart<XRL.World.Parts.BootSequence>()", "1", "0"),
    ("call", "XRL.World.GameObject XRL.World.IPart::get_ParentObject()", "1", "0"),
    ("literal", POWER_STATUS, "7", "0"),
    ("adjacent-literals", POWER_STATUS, "1", "0"),
    *(("literal", phrase, "1", "0") for phrase in POWER_STATES),
}
MOTE_METHODS = {"0600A73F": ("CancelRangedAttacks", "LOC-015565"),
                "0600AC2B": ("RandomLongRangeTeleportOnDamage", "LOC-015566")}
AUTOEXPLORE_DISPATCH_METHOD = "06006F17"
AUTOEXPLORE_INTERRUPT_METHOD = "06006EC7"
AUTOEXPLORE_DISPATCH_OPERANDS = {
    ("call", "System.String XRL.World.Capabilities.AutoexploreGuard::DoSanityCheck(XRL.World.Cell,XRL.World.Zone)", "1", "0"),
    ("call", "System.Void XRL.World.Capabilities.AutoAct::Interrupt(System.String,XRL.World.Cell,XRL.World.GameObject,System.Boolean)", "1", "0"),
    ("call", "System.String XRL.World.Capabilities.AutoexploreGuard::DoSanityCheck(XRL.World.Cell,XRL.World.Zone,XRL.World.Capabilities.AutoexploreGuard/QudL10nReason&)", "0", "1"),
    ("call", "System.Void XRL.World.Capabilities.AutoAct::QudL10nInterrupt(XRL.World.Capabilities.AutoexploreGuard/QudL10nReason,System.String,XRL.World.Cell,XRL.World.GameObject,System.Boolean,System.String,XRL.World.GameObject,System.String,System.String,System.String)", "0", "1"),
}
CHIMERIC_GROWTH_METHOD = "0600B6FB"
FIND_SITE_METHOD = "060070AE"
FIND_SITE_PRODUCER = "XRL.World.ZoneBuilders.FindASpecificSiteDynamicQuestTemplate_FabricateQuestGiver"
FIND_SITE_OPERANDS = {
    ("call", f"System.Void {FIND_SITE_PRODUCER}/<>c__DisplayClass13_0::.ctor()", "1", "0"),
    ("call", f"System.Void {FIND_SITE_PRODUCER}/<>c__DisplayClass14_0__QudL10n::.ctor()", "0", "1"),
    ("call", f"System.String {FIND_SITE_PRODUCER}::QudL10nPathKindDisplay(System.String)", "0", "1"),
    ("call", "XRL.World.Text.ReplaceBuilder XRL.World.Text.ReplaceBuilder::SetArgument(System.String,System.Object,System.Boolean)", "11", "12"),
    ("literal", "pathId", "0", "1"),
}
REPLAYED_DISPLAY_ROUTES = {
    "060037E6": ("LOC-015739", DEATH_HEADING_DETAIL, "CheckpointRetirePromptPatch", {"LOC-000443"},
                {("QudL10n.Results.CheckpointRetire", "Retire")},
                "归档退役提示与原版死亡标题经过双语回放"),
    "06009B13": ("LOC-015829", WATER_CURSE_LOG_DETAIL, "WaterRitualCursePopupPatch", {"LOC-003107", "LOC-016971", "LOC-016972"},
                {("QudL10n.RightPanelLog.LOC-003107", key) for key in ("Header", "Body")},
                "归档两处水礼查表经原弹窗和原日志通过"),
    "06007F15": ("LOC-001658", FINALE_REWARD_DETAIL, "KithAndKinRewardPatch",
                {"LOC-016029", "LOC-016030", "LOC-016031", "LOC-016032"},
                {(FINALE_REWARD_SCOPE, key) for key in (FINALE_REWARD_HEADING, *(f"{name} x=count=" for name in FINALE_SCRAP))},
                "四个归档奖励键和原给物品顺序经过双语回放"),
    "06009A2F": ("LOC-011468", CARAVAN_NOTE_DETAIL, "CaravanDiscoveryPatch", {"LOC-011465", "LOC-011466"},
                {("QudL10n.TMP-G300-030-DROMAD-NOTE", "A {{w|dromad}} caravan"),
                 ("QudL10n.TMP-G300-030-DROMAD-SPOTTED", "You spot a {{w|dromad}} caravan.")},
                "两个归档商队键经原首次观察、地图纪事和分享等出口通过"),
}
CAPTION_DISPLAY_ROUTES = {
    "0600A0EC": (
        "LOC-003329", OPENING_POPUP_DETAIL, {"LOC-015870", "LOC-015871"}, "OpeningStoryCaptionPatch",
        ("call", "System.String XRL.World.Zone::QudL10nPresentZoneCaption(System.String)", "0", "1"),
        "归档出生地名称已接入纪事，原开局顺序及两个地名视图通过",
    ),
    "0600C000": (
        "LOC-005114", SULTAN_SURFACE_DETAIL, {"LOC-016979", "LOC-016980"}, "SultanSurfaceMuralPatch",
        ("call", "System.String XRL.Names.NameStyle::PresentPlaceName(System.String)", "0", "5"),
        "归档领地名使用同一现有模板完成翻译，任务和经验两条原分支与揭示顺序通过",
    ),
}
REVIEW_DISPLAY = "System.String XRL.Language.Strings::NativeReviewDisplay(System.String,System.String)"
CONFIGURED_COMBAT_ROUTES = {
    "06009C27": ("QudNativeReview NephalProperties PhaseMessage", "1", {"LOC-003149", "LOC-015861", "LOC-015862"}),
    "06009D2F": ("QudNativeReview SplitOnDeath Message", "1", {"LOC-003212", "LOC-015716"}),
    "0600AA6F": ("QudNativeReview LifeSaver Message", "2", {"LOC-003882", "LOC-015864", "LOC-015865"}),
}
PROJECTILE_OBSTRUCTION_ROUTES = {
    site.split("-")[1]: (loc, f"{caller}。{evidence}" + PROJECTILE_RAW_PROOF)
    for loc, (site, caller, evidence) in CONFIGURED_NOTICE_OUTLETS.items()
    if caller.startswith("TreatAsSolid.")
}
CHALLENGE_METHOD = "06004495"
LIBERATION_METHOD = "060044A7"
ADMINISTRATOR_METHOD = "0600449B"
FAKED_DEATH_METHOD = "0600449D"
INSPIRATION_METHOD = "060044A5"
MARRIAGE_METHOD = "060044AE"
MARRIAGE_ARCHIVE_CALLS = {
    "System.String XRL.Names.NameStyle::PresentPlaceName(System.String)",
    ("System.String HistoryKit.HistoricStringExpander::ExpandRightPanelAnnal("
     "HistoryKit.HistoricEntitySnapshot,System.String,System.String,System.String,System.String,System.String,"
     "System.Boolean&,System.String)"),
}
CHRONICLE_SCOPE = "QudL10n.RightPanelLog.ChronicleDisplay"
SKY_METHOD = "060044EE"
SKY_OPERANDS = {
    ("call", "System.String XRL.Language.LanguageLoader::get_ActiveLanguage()", "0", "2"),
    ("literal", "zh", "0", "2"),
    ("call", "System.Boolean System.String::op_Equality(System.String,System.String)", "0", "2"),
    ("literal", "spice.nativeTemplateReview.elements", "0", "1"),
    ("literal", "spice.nativeTemplateReview.colors.!random", "0", "1"),
    ("literal", CHRONICLE_SCOPE, "0", "1"),
    ("literal", "StrangeSky", "0", "1"),
    ("adjacent-literals", CHRONICLE_SCOPE, "0", "1"),
    ("call", "System.Boolean XRL.Language.Strings::TryRightPanel(System.String,System.String,System.String&)", "0", "1"),
    ("call", "XRL.World.Text.ReplaceBuilder XRL.GameText::StartReplace(System.String)", "0", "1"),
}
FARM_METHOD = "06003DEB"
FARM_OPERANDS = {
    ("literal", "pig", "1", "2"),
    ("call", "System.Boolean System.String::op_Equality(System.String,System.String)", "1", "4"),
    ("call", "System.String System.String::Concat(System.String,System.String)", "4", "7"),
    ("literal", "spice.commonPhrases", "1", "0"),
    ("literal", "spice.commonPhrases.shire.!random", "1", "0"),
    ("literal", "spice.instancesOf", "1", "0"),
    ("call", "System.String XRL.Language.LanguageLoader::get_ActiveLanguage()", "0", "1"),
    ("literal", "zh", "0", "1"),
    ("literal", "starapple", "0", "1"),
    ("literal", "spice.", "0", "1"),
    ("literal", "spice.nativeTemplateReview.", "0", "1"),
    ("call", "System.Void XRL.Names.NameStyle::RememberComposedPlaceName(System.String,System.String,System.String)", "0", "3"),
    ("literal", "commonPhrases", "0", "1"),
    ("literal", "commonPhrases.shire.!random", "0", "1"),
    ("literal", "instancesOf", "0", "1"),
}
LIBERATION_KEYS = {(CHRONICLE_SCOPE, key) for key in ("LiberateRename", "LiberateCrown", "LiberateSack")}
INSPIRATION_KEYS = {(CHRONICLE_SCOPE, key) for key in ("InspiringObsession", "InspiringCarried")}
CHALLENGE_HELPERS = {f"XRL.World.Text.ReplaceBuilder XRL.Annals.ChallengeSultan::RightPanelGospel_{key}()"
                     for key in ("DisplacedSultan", "DefeatedChallenger", "DefeatedByChallenger")}
CHALLENGE_POOL = "spice.nativeTemplateReview.elements.entity@elements[random].practices.!random"


def method_caller(row):
    signature = row["signature"]
    declaring_type = row["declaring_type"]
    name = signature.split(declaring_type + "::", 1)[1].split("(", 1)[0]
    return caller_name(declaring_type + "::" + name)


def archive_route_index(release, master, exact, by_caller):
    coverage = json_read(release / "current-coverage.json")
    build = json_read(release / "build.json")
    routes = defaultdict(set)
    unresolved = defaultdict(set)
    keys = defaultdict(set)

    def register(loc, pairs):
        if loc in master:
            for pair in pairs:
                if len(pair) == 2:
                    keys[tuple(pair)].add(loc)

    def link(loc, site, caller, origin):
        if loc not in master:
            return
        if site in exact:
            routes[exact[site]].add((loc, origin))
            return
        if match := SITE_TOKEN.match(site):
            routes[match[1]].add((loc, origin))
            return
        candidates = by_caller.get(caller_name(caller), ())
        for token in candidates:
            unresolved[token].add(loc)

    for group in ("implemented", "round2"):
        for site, record in build[group].items():
            link(record["loc"], site, "", group)
            register(record["loc"], record.get("keys", ()))
    for entry in coverage["entries"]:
        loc = entry["loc"]
        if entry["method_unchanged"] is False and loc in master:
            link(loc, entry["site"], master[loc]["调用或输出"], "entries")
        register(loc, entry.get("installed_keys_in_method", ()))
    for group, records in coverage.items():
        if group != "outside_round2" and not group.endswith("_review"):
            continue
        for loc, record in records.items():
            if record.get("keys"):
                link(loc, "", record.get("caller", ""), group)
                register(loc, record["keys"])
    for loc, row in master.items():
        if not row["旧补丁关联单元数"].isdigit() or not int(row["旧补丁关联单元数"]):
            continue
        if match := SEMANTIC_TOKEN.search(row["来源文件与行号"]):
            token = match[1]
            if token in by_caller.get(caller_name(row["调用或输出"]), ()):
                routes[token].add((loc, "SemanticSources"))
    return routes, unresolved, keys


def binary_key_evidence(inventory, changed, release):
    path = inventory / "方法IL调用与文本差异.csv"
    if not path.exists():
        return {}, False, {}
    receipt = json_read(inventory / "inventory.json")
    if receipt.get("method_operands_sha256") != digest(path):
        raise ValueError("Method operand evidence does not match the verified binary inventory.")
    archived = {(node.get("Context", ""), node.get("ID"))
                for catalog in ("Strings.RightPanelLog.zh.xml", "Strings.QudL10n.zh.xml")
                for node in ET.parse(release / catalog).iter("string")}
    found = defaultdict(set)
    damage_lookup = set()
    challenge_helpers = set()
    tradition_pools = set()
    marriage_calls = set()
    verified_operands = defaultdict(set)
    drink_pairs = set()
    reviewed_methods = {THIRST_METHOD: {("call", THIRST_JOURNAL, "0", "1")}, SELF_WARMING_METHOD: SELF_WARMING_OPERANDS,
                        NATIVE_HARVEST_METHOD: NATIVE_HARVEST_OPERANDS,
                        DRINK_MESSAGE_METHOD: DRINK_MESSAGE_OPERANDS,
                        AND_LIST_METHOD: AND_LIST_OPERANDS, DEVICE_STATUS_METHOD: DEVICE_STATUS_OPERANDS,
                        BAETYL_REWARD_METHOD: BAETYL_REWARD_OPERANDS, TONGUE_METHOD: TONGUE_OPERANDS,
                        CALL_TO_ARMS_WARNING_METHOD: CALL_TO_ARMS_WARNING_OPERANDS,
                        AUTOEXPLORE_DISPATCH_METHOD: AUTOEXPLORE_DISPATCH_OPERANDS,
                        FIND_SITE_METHOD: FIND_SITE_OPERANDS,
                        COMPACT_STAT_TITLE_METHOD: COMPACT_STAT_TITLE_OPERANDS, SKY_METHOD: SKY_OPERANDS, FARM_METHOD: FARM_OPERANDS,
                        ABILITY_ACQUISITION_METHOD: {("call", ABILITY_ACQUISITION_LOOKUP, "0", "1")}}
    device_status_keys = set()
    reviewed_methods.update({token: {("literal", f"QudNativeReview {part} Message", "0", "1"),
                                     ("call", REVIEW_DISPLAY, "0", "1")}
                             for token, (part, _) in MOTE_METHODS.items()})
    reviewed_methods.update({token: {("literal", scope, "0", count), ("call", REVIEW_DISPLAY, "0", count)}
                             for token, (scope, count, _) in CONFIGURED_COMBAT_ROUTES.items()})
    reviewed_methods.update({token: {("literal", "QudNativeReview TreatAsSolid Message", "0", "1"),
                                     ("call", REVIEW_DISPLAY, "0", "1")} for token in PROJECTILE_OBSTRUCTION_ROUTES})
    reviewed_methods.update({token: {operand} for token, (_, _, _, _, operand, _) in CAPTION_DISPLAY_ROUTES.items()})
    for row in csv_rows(path):
        token = row["stock_token"]
        if token not in changed:
            raise ValueError(f"Operand evidence points outside the binary method inventory: {token}")
        pair = row["first"], row["second"]
        if token in reviewed_methods:
            verified_operands[token].add((row["kind"], row["first"], row["stock_count"], row["archive_count"]))
        if token == DRINK_MESSAGE_METHOD and row["kind"] == "adjacent-literals":
            drink_pairs.add(pair)
        if token == DEVICE_STATUS_METHOD and row["kind"] == "adjacent-literals" and row["first"] == POWER_STATUS:
            device_status_keys.add(row["second"])
        if row["kind"] == "adjacent-literals" and int(row["archive_count"]) > int(row["stock_count"]) and pair in archived:
            found[token].add(pair)
        if token == DAMAGE_BUILD_METHOD and (row["stock_count"], row["archive_count"]) == ("0", "1"):
            damage_lookup.add((row["kind"], row["first"]))
        if token == CHALLENGE_METHOD and (row["stock_count"], row["archive_count"]) == ("0", "1"):
            if row["kind"] == "call" and row["first"] in CHALLENGE_HELPERS:
                challenge_helpers.add(row["first"])
        if (token in {CHALLENGE_METHOD, ADMINISTRATOR_METHOD} and row["kind"] == "literal"
                and (row["stock_count"], row["archive_count"]) == ("0", "1") and row["first"] == CHALLENGE_POOL):
            tradition_pools.add(token)
        if (token == MARRIAGE_METHOD and row["kind"] == "call"
                and (row["stock_count"], row["archive_count"]) == ("0", "1")
                and row["first"] in MARRIAGE_ARCHIVE_CALLS):
            marriage_calls.add(row["first"])
    display_routes = {
        CHALLENGE_METHOD: CHALLENGE_METHOD in tradition_pools and challenge_helpers == CHALLENGE_HELPERS,
        LIBERATION_METHOD: found[LIBERATION_METHOD] == LIBERATION_KEYS,
        ADMINISTRATOR_METHOD: ADMINISTRATOR_METHOD in tradition_pools,
        FAKED_DEATH_METHOD: found[FAKED_DEATH_METHOD] == {(CHRONICLE_SCOPE, "FakedDeath")},
        INSPIRATION_METHOD: found[INSPIRATION_METHOD] == INSPIRATION_KEYS,
        MARRIAGE_METHOD: marriage_calls == MARRIAGE_ARCHIVE_CALLS,
        **{token: changes == verified_operands[token] for token, changes in reviewed_methods.items()},
    }
    display_routes[DEVICE_STATUS_METHOD] &= device_status_keys == set(POWER_STATES)
    display_routes[BAETYL_REWARD_METHOD] &= found[BAETYL_REWARD_METHOD] == {(BAETYL_REWARD_SCOPE, "STUFF")} and {
        (context, key) for context, key in archived if context.startswith(BAETYL_REWARD_SCOPE + ".")
    } == {(BAETYL_REWARD_SCOPE + "." + kind, text) for kind in ("AttributePoints", "MutationPoints")
          for text in ("ENHANCED PROWESS", "武艺精进")}
    display_routes[TONGUE_METHOD] &= found[TONGUE_METHOD] == {(TONGUE, TONGUE_MESSAGE)}
    display_routes[CALL_TO_ARMS_WARNING_METHOD] &= found[CALL_TO_ARMS_WARNING_METHOD] == {(CALL_TO_ARMS_WARNING_SCOPE, CALL_TO_ARMS_WARNING_FRAME)}
    display_routes[SKY_METHOD] &= found[SKY_METHOD] == {(CHRONICLE_SCOPE, "StrangeSky")}
    display_routes[SELF_WARMING_METHOD] &= {(context, key) for context, key in archived if context == SELF_WARMING_SCOPE} == SELF_WARMING_KEYS
    display_routes[DRINK_MESSAGE_METHOD] &= drink_pairs == {(DRINK_SCALD_SCOPE, DRINK_MESSAGE_SCOPE)}
    display_routes[CHIMERIC_GROWTH_METHOD] = found[CHIMERIC_GROWTH_METHOD] == {
        (CHIMERIC_GROWTH_SCOPE, prefix + CHIMERIC_GROWTH_KEY) for prefix in ("", "A set of ", "Some ")
    }
    display_routes.update({token: found[token] == keys for token, (_, _, _, _, keys, _) in REPLAYED_DISPLAY_ROUTES.items()})
    return found, {
        ("literal", BLUEPRINT_DAMAGE),
        ("call", REVIEW_DISPLAY),
    } <= damage_lookup, display_routes


def drink_message_routes(local, master):
    staged = local / "workshop-stage"
    preview = staged / "QudZhHarmonyPreview"
    catalogs = (preview / "QudZhBase.Strings.zh.xml", preview / "Strings.Quests.zh.xml")
    stamp = max(path.stat().st_mtime_ns for path in (*catalogs, preview / "QuestDisplayPatch.cs"))
    log = fresh(staged / "verify-regression-both.log", stamp).read_text(encoding="utf-8", errors="replace")
    marker = "Drink messages: 24 original XML outputs, Workshop aliases, mixed order and deduplication, cloning and amphibious drinking."
    if log.count(marker) != 2 or log.count(HIT_VOMIT_VOLUME_PROBE) != 2:
        return set()
    scopes = defaultdict(dict)
    for path in catalogs:
        for row in ET.parse(path).iter("string"):
            context = row.get("Context")
            if context in {DRINK_MESSAGE_SCOPE, DRINK_SCALD_SCOPE}:
                scopes[context][row.get("ID")] = row.get("Value", row.text)
    drink, scald = (scopes[scope] for scope in (DRINK_MESSAGE_SCOPE, DRINK_SCALD_SCOPE))
    if not drink or not scald or any(scald.get(shown, shown) != shown for shown in drink.values()):
        raise ValueError("The staged drink lookups no longer preserve the archived order through the two scopes.")
    bindings = {loc for loc, row in master.items()
                if row["专项调用点"].startswith("PANEL-NARRATIVE-XML-Liquids.xml:")
                and row["专项调用点"].endswith(":MessageOnDrink.Message") and "Drank" in row["Harmony 验证"]}
    if len(bindings) != 11 or master["LOC-004158"]["专项调用点"] != "PANEL-0600AFD6-0108":
        raise ValueError("The archived drink builder lost its verified standard inputs or original hit caller.")
    return bindings | {"LOC-004158"}


def literal_insertions(inventory, methods):
    fingerprint = json_read(inventory / "inventory.json").get("literal_insertions_sha256")
    if fingerprint is None:
        return {}
    path = inventory / "归档固定查表原始调用.csv"
    if fingerprint != digest(path):
        raise ValueError("Literal insertion evidence does not match the verified binary inventory.")
    by_token = {method["stock_token"]: method for method in methods}
    by_method = defaultdict(dict)
    for row in csv_rows(path):
        token, offset = row["stock_token"], row["stock_offset"]
        method = by_token.get(token)
        if (method is None or method["change"] != "body" or method["stock_body_sha256"] != row["stock_body_sha256"]
                or offset in by_method[token]):
            raise ValueError(f"Literal proof does not identify a unique stock instruction: {token}:{offset}")
        by_method[token][offset] = row["scope"], row["key"], row.get("lookup", "RightPanelLiteral")
    return by_method


def fixed_literal_parity(insertions, local, archived, stamp, hooks_by_language):
    by_language = {}
    for language in ("zh", "en"):
        path = local / f"harmony-fixed-literals-{language}.tsv"
        if not path.exists() or path.stat().st_mtime_ns < stamp:
            return {}
        with path.open(encoding="utf-8-sig", newline="") as stream:
            calls = defaultdict(dict)
            for row in csv.DictReader(stream, delimiter="\t"):
                token, offset = row["stock_token"], row["stock_offset"]
                if offset in calls[token]:
                    raise ValueError(f"More than one fixed notice at {token}:{offset} in {language}")
                calls[token][offset] = (row["site"], *(b64decode(row[field], validate=True).decode("utf-8")
                                                      for field in ("original_base64", "output_base64")))
            by_language[language] = calls
    passed = {}
    for token, offsets in insertions.items():
        zh = by_language["zh"].get(token, {})
        en = by_language["en"].get(token, {})
        if zh.keys() != offsets.keys() or en.keys() != offsets.keys():
            continue
        if any(language_hooks.get(token) != "FixedNoticePatch" for language_hooks in hooks_by_language):
            continue
        sites = []
        for offset, (context, key, lookup) in offsets.items():
            zh_site, zh_original, translated = zh[offset]
            en_site, en_original, fallback = en[offset]
            if (lookup != "RightPanelLiteral" or zh_site != en_site or zh_original != en_original or en_original != fallback
                    or en_original != key or not translated or archived.get((context, key)) != translated):
                break
            sites.append(zh_site)
        if len(sites) == len(offsets):
            passed[token] = sorted(sites)
    return passed


def effect_detail_parity(insertions, methods, local, archived, stamp):
    default_scope = "QudL10n.Character.CustomEffectDetails"
    scopes = {"06008C81": "QudL10n.RightPanelLog.Rusted", "06008E23": "QudL10n.RightPanelLog.Submerged"}
    stage_log = local / "workshop-stage/verify-regression-both.log"
    marker = "Archived fixed effect details: original descriptions, current effect screen and active effect book replayed."
    if (not stage_log.exists() or stage_log.stat().st_mtime_ns < stamp
            or stage_log.read_text(encoding="utf-8", errors="replace").count(marker) != 2):
        return {}
    candidates = {row["stock_token"] for row in methods if row["declaring_type"].startswith("XRL.World.Effects.")
                  and "::GetDetails()!" in row["signature"]}
    receipts = {}
    for language in ("zh", "en"):
        path = fresh(local / f"harmony-archived-effect-details-{language}.jsonl", stamp)
        by_method = defaultdict(dict)
        for line in path.read_text(encoding="utf-8-sig").splitlines():
            row = json.loads(line)
            options = by_method[row["token"]]
            if row["variant"] in options:
                raise ValueError(f"Duplicate effect detail fixture for {row['token']}:{row['variant']}")
            options[row["variant"]] = row
        receipts[language] = by_method

    def multiline(text):
        return text.replace("\r\n", "\n").replace("\n", "\n  ").rstrip()

    passed = {}
    for token in candidates & insertions.keys():
        scope = scopes.get(token, default_scope)
        pairs = set(insertions[token].values())
        if any(context != scope or lookup != "RightPanelLiteral" or not archived.get((context, key))
               for context, key, lookup in pairs):
            continue
        en = receipts["en"].get(token, {})
        zh = receipts["zh"].get(token, {})
        if en.keys() != zh.keys() or {row["raw"] for row in en.values()} != {key for _, key, _ in pairs}:
            continue
        for variant, source in en.items():
            localized = zh[variant]
            raw = source["raw"]
            expected = multiline(archived[scope, raw])
            if token == "06008AB7" and raw == "Lunge and Swipe have no cooldown.":
                expected = "突刺和挥击无需冷却。"
            detail = localized["detail"] or ""
            if (localized["raw"] != raw or source["detail"] != multiline(raw)
                    or detail.removesuffix("〔第2轮〕") != expected or multiline(raw) not in source["book"]
                    or detail not in localized["book"]):
                break
        else:
            passed[token] = len(en)
    return passed


def terminal_page_parity(insertions, local, archived, stamp):
    terminals = {
        "grit-gate": ("QudL10n.DialogueFaction.Terminal", {"0600D473", "0600D476", "0600D479", "0600D47C", "0600D47F", "0600D488"}),
        "cybernetics": ("QudL10n.Character.Cybernetics", {"0600D433", "0600D435", "0600D438", "0600D43C", "0600D44A", "0600D450"}),
    }
    passed = {}
    for family, (scope, candidates) in terminals.items():
        cases = {}
        for language in ("zh", "en"):
            path = local / f"harmony-terminal-{family}-{language}.jsonl"
            if not path.exists() or path.stat().st_mtime_ns < stamp:
                break
            by_method = defaultdict(list)
            for line in path.read_text(encoding="utf-8-sig").splitlines():
                row = json.loads(line)
                by_method[row["token"]].append((row["raw"], row["shown"]))
            cases[language] = by_method
        if cases.keys() != {"zh", "en"}:
            continue
        for token in candidates & insertions.keys():
            rows = set(insertions[token].values())
            if any(context != scope or lookup not in {"RightPanelLiteral", "RightPanelLiteralUnmarked"} or not archived.get((scope, key))
                   for context, key, lookup in rows):
                continue
            en, zh = (cases[lang].get(token, ()) for lang in ("en", "zh"))
            if not en or len(en) != len(zh):
                continue
            keys = {key for _, key, _ in rows}
            pending = set(keys)
            for (en_raw, en_shown), (zh_raw, zh_shown) in zip(en, zh):
                if en_raw != en_shown or en_raw != zh_raw or len(zh_raw) != len(zh_shown):
                    break
                for source, displayed in zip(zh_raw, zh_shown):
                    if (source in keys and displayed is not None
                            and displayed.removesuffix("〔第2轮〕") == archived[scope, source].removesuffix("〔第2轮〕")):
                        pending.discard(source)
            else:
                if not pending:
                    passed[token] = len(rows)
    return passed


def active_part_name_parity(insertions, local, preview, archived, stamp):
    catalog = preview / "Strings.Quests.zh.xml"
    stage_keys = {row.get("ID"): row.get("Value", row.text) for row in ET.parse(catalog).iter("string")
                  if row.get("Context") == ACTIVE_PART_NAMES}
    receipts = {}
    for language in ("zh", "en"):
        path = local / f"harmony-active-part-names-{language}.jsonl"
        if not path.exists() or path.stat().st_mtime_ns < stamp:
            return {}
        rows = defaultdict(dict)
        for line in path.read_text(encoding="utf-8-sig").splitlines():
            row = json.loads(line)
            options = rows[row["token"]]
            if row["style"] in options:
                raise ValueError(f"Duplicate active status style: {row['token']}:{row['style']}")
            options[row["style"]] = row
        receipts[language] = rows
    styles = {"plain": "Operational", "tech": "RealityStabilized", "structure": "Unpowered"}
    passed = {}
    for token, offsets in insertions.items():
        if len(offsets) != 1:
            continue
        [(context, key, lookup)] = offsets.values()
        original = archived.get((context, key))
        if lookup != "_S" or context != ARCHIVED_ACTIVE_PART_PREFIX + key or not original:
            continue
        en, zh = (receipts[lang].get(token, {}) for lang in ("en", "zh"))
        expected = ACTIVE_PART_TERM_REVISIONS.get(key, original)
        if en.keys() != styles.keys() or zh.keys() != styles.keys() or stage_keys.get(key) != expected + "〔第2轮〕":
            continue
        if all(en[style]["status"] == zh[style]["status"] == status and en[style]["original"] == zh[style]["original"] == key
               and en[style]["name"] == key and zh[style]["name"] == expected and key in en[style]["shown"]
               and expected in zh[style]["shown"] and zh[style]["shown"].endswith("〔第2轮〕") for style, status in styles.items()):
            passed[token] = key
    return passed


def fixed_pet_and_status_parity(insertions, local, archived, stamp):
    log_path = local / "workshop-stage/verify-regression-both.log"
    log = fresh(log_path, stamp).read_text(encoding="utf-8", errors="replace")
    if any(log.count(f"Stock DLL with applied Harmony patches: {language} ") != 1 for language in ("en", "zh")):
        return {}

    def received(name):
        paths = [local / f"harmony-{name}-{language}.jsonl" for language in ("en", "zh")]
        if not all(path.exists() and path.stat().st_mtime_ns >= stamp for path in paths):
            return [], []
        return tuple([json.loads(line) for line in path.read_text(encoding="utf-8-sig").splitlines()] for path in paths)

    def single(token, scope, key, lookup="RightPanelLiteral"):
        return set(insertions.get(token, {}).values()) == {(scope, key, lookup)}

    mark = "〔第2轮〕"
    passed = {}
    pet_scope, pet_key = "QudL10n.ItemEquipment.Interaction.Pet", "You cannot do that."
    if single("06009C83", pet_scope, pet_key):
        en, zh = ({row["route"]: row["message"] for row in rows} for rows in received("petting-failures"))
        wanted = archived.get((pet_scope, pet_key))
        if wanted and all(en.get(route) == pet_key and zh.get(route) == wanted.removesuffix(mark) + mark
                          for route in ("forbidden", "no-brain")):
            passed["06009C83"] = "抚摸动作原拒绝链实跑禁止抚摸和无大脑两路，验证共用失败提示和英文回退"

    effects = "QudL10n.Character.EffectName.XRL.World.Effects."
    stain_scope, stain_key = effects + "LiquidStained", "stained by liquid"
    if single("06008AA5", stain_scope, stain_key):
        en, zh = received("stain-headline")
        expected = archived.get((stain_scope, stain_key))
        if len(en) == len(zh) == 1 and expected and all(row["original"] == stain_key and row["title"] == shown
                and "{{Y|\n" + shown + "\n}}" in row["book"] for row, shown in ((en[0], stain_key), (zh[0], expected))):
            passed["06008AA5"] = "无液体实例的原默认污渍标题在效果书中实跑，中英文及原遮蔽条件通过"

    en, zh = ({row["token"]: row for row in rows if row["variant"] == "headline"}
              for rows in received("archived-effect-details"))
    for token, scope, key, lookup in (
        ("06008EC2", effects + "Trance", "entranced", "RightPanelLiteral"),
        ("06008CD3", "QudL10n.LOC-002328", "{{shade|shade oil}} tonic", "_S"),
    ):
        expected = archived.get((scope, key))
        if single(token, scope, key, lookup) and token in zh and token in en and expected:
            en_title = en[token]["book"].split("\n", 2)[1]
            zh_title = zh[token]["book"].split("\n", 2)[1]
            if en[token]["raw"] == zh[token]["raw"] == en_title == key and zh_title.removesuffix(mark) == expected:
                passed[token] = "原效果标题由现有共用出口进入生效效果书，颜色和英文回退逐项通过"

    synapse_scope, synapse_key = effects + "SynapseSnap", "synaptically snappy"
    if single("06008E58", synapse_scope, synapse_key):
        expected = archived.get((synapse_scope, synapse_key))
        en, zh = ({row["definite"]: row for row in rows if row["raw"] == synapse_key}
                  for rows in received("two-headed-causes"))
        if expected and en.keys() == zh.keys() == {False, True} and all(
            en[mode]["state"] == zh[mode]["state"] == synapse_key and en[mode]["color"] == zh[mode]["color"] == "g"
            and en[mode]["text"] == "Your head helps you shake off being " + synapse_key + "!"
            and zh[mode]["text"] == "多亏了头部，你摆脱了" + expected + "！" + mark for mode in en
        ):
            passed["06008E58"] = "突触状态的两种原双头日志句式实跑，绿色日志、名称和英文回退通过"

    if log.count(COMPOSITE_STATUS_PROBE) != 2 or not received("composite-fixed-details")[0]:
        return passed
    cases = composite_effect_receipts(local, stamp)
    running_scope, running_key = "Running Details DV Penalty", "-5 DV"
    running = archived.get((running_scope, running_key))
    if running and single("06008C6E", running_scope, running_key, "_S") and all(
        cases["en"]["running", n]["detail"].startswith(running_key + "\n")
        and cases["zh"]["running", n]["detail"].startswith(running + "\n")
        and cases["zh"]["running", n]["detail"].endswith(f"还剩 {n} 回合。" + mark) for n in (1, 3)
    ) and all(cases[lang]["running", 9999]["hurdle"] and not cases[lang]["running", 9999]["detail"].startswith(text)
              for lang, text in (("en", running_key), ("zh", running))):
        passed["06008C6E"] = "疾跑原闪避分支、手枪例外、有限与无限持续在两个效果界面双语通过"

    token, scope = "06008C5A", "Rubbergum Tonic Details"
    locations = set(insertions.get(token, {}).values())
    keys = {key for context, key, lookup in locations if context == scope and lookup == "_S" and archived.get((context, key))}
    if len(keys) == len(locations) == 9:
        checked = set()
        for kin in (False, True):
            en = cases["en"]["rubbergum", kin]["raw"].splitlines()
            zh = [line.strip().removesuffix(mark) for line in cases["zh"]["rubbergum", kin]["detail"].splitlines()]
            if len(en) != len(zh):
                break
            translations = {key: archived[scope, key].replace("擒抱", "抓住") for key in en if key in keys}
            if any(line != translations[key] for key, line in zip(en, zh) if key in translations):
                break
            checked.update(translations)
        else:
            if checked == keys:
                passed[token] = "胶齿药剂的两个原血统分支共九处归档文字进入两个效果界面，中英文和数值通过"
    return passed


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("master", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--local", type=Path, default=ROOT / "local")
    parser.add_argument("--release", type=Path, default=DEFAULT_RELEASE)
    parser.add_argument("--inventory", type=Path, default=ROOT / "local/dll-inventory-0.262")
    args = parser.parse_args()
    archived = archive_entries(args.release)
    changed = changed_methods(args.inventory, args.release)
    inventory = [row for row in csv_rows(args.inventory / "DLL代码变更清单.csv") if row["stock_token"] in changed]
    master = {row["LOC 编号"]: row for row in csv_rows(args.master)}
    by_caller = defaultdict(list)
    for row in inventory:
        by_caller[method_caller(row)].append(row["stock_token"])
    with AUDIT.open(encoding="utf-8-sig") as stream:
        exact = {row["id"]: f"{row['token']:08X}" for row in map(json.loads, stream)}
    routes, unresolved, keys = archive_route_index(args.release, master, exact, by_caller)
    binary_keys, damage_lookup, display_routes = binary_key_evidence(args.inventory, changed, args.release)
    literal_sites = literal_insertions(args.inventory, inventory)
    for token, offsets in literal_sites.items():
        for scope, key, _ in offsets.values():
            locs = keys.get((scope, key), ())
            if len(locs) == 1:
                loc, = locs
                routes[token].add((loc, "归档固定查表原指令"))
    drink_routes = drink_message_routes(args.local, master) if display_routes.get(DRINK_MESSAGE_METHOD) else set()
    for loc in drink_routes:
        routes[DRINK_MESSAGE_METHOD].add((loc, "原液体配置和空液体受击调用共用饮用组句"))
    for token, pairs in binary_keys.items():
        for pair in pairs:
            locs = keys.get(pair, ())
            if len(locs) == 1:
                loc, = locs
                routes[token].add((loc, "归档 IL 新增字面量对"))
    damage_locs = {loc for loc, entry in archived.items() if loc in master
                   and entry["strategy"] == "existing_parameterized_damage_definition"}
    if damage_lookup:
        routes[DAMAGE_BUILD_METHOD].update((loc, DAMAGE_ROUTE) for loc in damage_locs)
    for loc, (site, cause, _) in ARCHIVED_DAMAGE_SITES.items():
        entry = archived.get(loc)
        if loc not in master or entry is None or entry["site"] != site or entry["strategy"] != "damage_source_arguments":
            continue
        archive_loc, raw = (("013269", "from =sourcePossessive= explosion!") if cause == "Explosion"
                            else ARCHIVED_DAMAGE_CAUSES[cause])
        if (f"QudL10n.LOC-{archive_loc}", raw) in binary_keys.get(DAMAGE_EVENT_METHOD, ()):
            routes[DAMAGE_EVENT_METHOD].add((loc, "归档 IL 共用伤害日志出口"))
    if display_routes.get(BAETYL_REWARD_METHOD):
        for loc, kind in NATIVE_BAETYL_REWARD_SITES.items():
            expected_site = f"PANEL-ASSET-XML-SparkingBaetyls.xml:{kind}:Description:1"
            row = master.get(loc, {})
            if row.get("专项调用点") == expected_site and BAETYL_REWARD_METHOD in by_caller.get(caller_name(row["调用或输出"]), ()):
                routes[BAETYL_REWARD_METHOD].add((loc, "原生奖励文件共用 GetRewardDescription"))
    configured = CONFIGURED_PHASE_SITES | TRAUMA_PLATE_SITES
    for token, (_, _, locs) in CONFIGURED_COMBAT_ROUTES.items():
        if display_routes.get(token):
            for loc in locs:
                if master.get(loc, {}).get("专项调用点") == configured[loc][0]:
                    routes[token].add((loc, "原配置字段实际进入归档查表出口"))
    method_outputs = defaultdict(dict)
    if display_routes.get(COMPACT_STAT_TITLE_METHOD):
        for loc, (site, detail) in CLASSIC_SKILL_MENU_SITES.items():
            if master.get(loc, {}).get("专项调用点") == site:
                routes[COMPACT_STAT_TITLE_METHOD].add((loc, "原技能菜单共用前置属性参数"))
                method_outputs[COMPACT_STAT_TITLE_METHOD][loc] = detail
    for loc, (site, evidence) in (CHALLENGE_LIBERATION_OUTPUTS | DISCOVERY_METHOD_OUTPUTS | THIRST_SITES
                                  | AND_LIST_SITES | BLACK_MOTE_SITES | DEVICE_STATUS_SITES | TONGUE_ON_EAT_SITES
                                  | CALL_TO_ARMS_WARNING_SITES | NATIVE_ABILITY_ACQUISITION_SITES).items():
        if match := SITE_TOKEN.fullmatch(site):
            method_outputs[match[1]][loc] = evidence
    if method_outputs:
        method_outputs[FAKED_DEATH_METHOD]["LOC-016881"] += "原版事件已完成中英文离线回放。"
        method_outputs[INSPIRATION_METHOD][DISCOVERY_PREFIX_LOC] = DISCOVERY_PREFIX_EVIDENCE
    previous_routes = defaultdict(list)
    for row in csv_rows(ROOT / "docs/harmony-archive-display-routes.csv"):
        previous_routes[row["原版方法标识"]].append(row["Harmony 版本"] + " " + row["迁移方式"])
    if drink_routes:
        previous_routes[DRINK_MESSAGE_METHOD].append("两级查表的现有中文结果等价，正常饮用已回放，受击空容器在进入日志前发生空引用")
    zh = hooks(args.local / "harmony-targets-zh.tsv")
    en = hooks(args.local / "harmony-targets-en.tsv")
    preview = args.local / "workshop-stage/QudZhHarmonyPreview"
    stamp = max((preview / name).stat().st_mtime_ns for name in
                ("QuestDisplayPatch.cs", "QudZhBase.Strings.zh.xml", "Strings.Quests.zh.xml"))
    archive_text = {(row.get("Context", ""), row.get("ID")): row.get("Value", row.text)
                    for name in ("Strings.RightPanelLog.zh.xml", "Strings.QudL10n.zh.xml")
                    for row in ET.parse(args.release / name).iter("string")}
    literal_passed = fixed_literal_parity(literal_sites, args.local, archive_text, stamp, (zh, en))
    effect_passed = effect_detail_parity(literal_sites, inventory, args.local, archive_text, stamp)
    terminal_passed = terminal_page_parity(literal_sites, args.local, archive_text, stamp)
    device_passed = active_part_name_parity(literal_sites, args.local, preview, archive_text, stamp)
    notices_passed = fixed_pet_and_status_parity(literal_sites, args.local, archive_text, stamp)
    effect_labels, effect_sources = effect_title_dispatch_evidence(args.inventory, args.release, args.local, stamp)
    fixed_mutations = fixed_mutation_evidence(args.inventory, args.local, preview, stamp)
    mutation_texts = mutation_text_evidence(args.inventory, args.local, preview, stamp)
    native_mutation_arguments = native_mutation_argument_evidence(args.inventory, args.local, preview, stamp)
    mutation_details = mutation_details_evidence(args.inventory, args.local, preview, stamp)
    fixed_outlets = archive_fixed_outlet_evidence(args.inventory, args.local, preview, stamp)
    player_display = archive_player_display_evidence(args.inventory, args.local, preview, stamp)
    for token, (_, _, locs) in NATIVE_VEHICLE_DEVICE_METHODS.items():
        if token in player_display:
            routes[token].update((loc, "蓝图原生载具名称经此原版菜单或消息") for loc, (source, detail) in locs.items()
                                 if (master[loc]["来源文件与行号"], master[loc]["Harmony 验证"]) == (source, detail))
    for token, (loc, *_) in ARCHIVE_PLAYER_DISPLAY_SITES.items():
        if token in player_display and master.get(loc, {}).get("Harmony 验证") == player_display[token]:
            routes[token].add((loc, "归档显示分支经原方法双语实跑"))
    for token, (loc, source) in ARCHIVE_EXISTING_DISPLAY_LOCS.items():
        row = master.get(loc, {})
        if token in player_display and row.get("Harmony 状态") and row.get("来源文件与行号") == source:
            routes[token].add((loc, "归档输出经既有补丁双语实跑"))
    if "06008001" in fixed_outlets and master.get("LOC-013726", {}).get("Harmony 验证") == fixed_outlets["06008001"]:
        routes["06008001"].add(("LOC-013726", "归档水礼标题和原选择窗"))
    if "0600CDF5" in native_mutation_arguments:
        routes["0600CDF5"].update((loc, "原生犄角名称的显示模板") for loc in ("LOC-007426", "LOC-007427")
                                  if loc in master and master[loc]["Harmony 验证"] == native_mutation_arguments["0600CDF5"])
    for loc, row in master.items():
        mutation = re.fullmatch(r"ReturnSources/([0-9A-F]{8})\.cs:3", row["来源文件与行号"])
        if mutation and caller_name(row["调用或输出"]) == fixed_mutations.get(mutation[1]):
            routes[mutation[1]].add((loc, "归档固定变异文本与原返回位置绑定"))
        mutation_text = re.fullmatch(r"ReturnSources/([0-9A-F]{8})\.cs(?::\d+)?", row["来源文件与行号"])
        if mutation_text and caller_name(row["调用或输出"]) == mutation_texts.get(mutation_text[1]):
            routes[mutation_text[1]].add((loc, "归档变异模板与原返回位置绑定"))
    if effect_labels:
        dynamic_effects = dynamic_effect_title_evidence(args.local, stamp)
        archive_sink = "System.String XRL.World.Effect::QudL10nLocalizeDisplayText(System.String)"
        binary_effect_consumers = {row["stock_token"] for row in csv_rows(args.inventory / "方法IL调用与文本差异.csv")
                                   if row["kind"] == "call" and row["first"] == archive_sink
                                   and (row["stock_count"], row["archive_count"]) == ("0", "1")}
        for token, hook in EFFECT_TITLE_ROUTES.items():
            if token not in binary_effect_consumers or any(hook not in target.get(token, "").split("|") for target in (zh, en)):
                continue
            note = f"归档共用效果译名的 {len(effect_labels)} 个固定分支通过双语"
            if dynamic_effects:
                note += f"，另有 {dynamic_effects} 个动态和回退场景通过状态界面、生效效果书、HUD 及文本变量回放"
            previous_routes[token].append(note)
            member = ".ctor" if token in {"06002AF4", "0600D0B5"} else "GetDescription"
            for loc, sources in effect_sources.items():
                if loc in master and caller_name(master[loc]["调用或输出"]) in sources and any(
                    source.endswith("::" + member) for source in sources
                ):
                    routes[token].add((loc, "归档固定效果名称经此原显示出口"))
    report = []
    for method in inventory:
        token = method["stock_token"]
        grouped = defaultdict(set)
        for loc, group in routes[token]:
            grouped[loc].add(group)
        open_locs = sorted(loc for loc in grouped if not master[loc]["Harmony 状态"])
        proven_locs = sorted(grouped.keys() - set(open_locs))
        candidates = sorted(unresolved[token] - grouped.keys())
        pending_candidates = sorted(loc for loc in candidates if not master[loc]["Harmony 状态"])
        if open_locs or pending_candidates:
            priority = "1 已关联 LOC 有待核对"
        elif token in fixed_mutations and all("ArchivedMutationFixedTextPatch" in target.get(token, "").split("|") for target in (en, zh)):
            priority = "4 按方法核对通过"
            previous_routes[token].append("归档固定变异查表已接入。原返回句式、归档资源及当前双语实跑一致")
        elif token in mutation_texts:
            priority = "4 按方法核对通过"
            previous_routes[token].append("变异原方法在归档和 Harmony 两套 DLL 下双语实际输出一致")
        elif token in native_mutation_arguments:
            priority = "4 按方法核对通过"
            previous_routes[token].append(native_mutation_arguments[token])
        elif token in mutation_details:
            priority = "4 按方法核对通过"
            previous_routes[token].append(mutation_details[token])
        elif token in fixed_outlets:
            priority = "4 按方法核对通过"
            previous_routes[token].append(fixed_outlets[token])
        elif token == "06009261" and player_display.get(token) == ARC_AVOIDANCE_DETAIL:
            priority = "3 仍须按方法核对完整性"
            previous_routes[token].append(player_display[token] + "归档还在递归前保存来源显示名与方向，待核对前一目标失效后的下一跳。")
        elif token == "06009606" and player_display.get(token) == SEVERED_ITEM_DETAIL:
            priority = "3 仍须按方法核对完整性"
            previous_routes[token].append(player_display[token] + "待核对原断肢弹窗和功绩。")
        elif token in player_display:
            priority = "4 按方法核对通过"
            previous_routes[token].append(player_display[token])
        elif token in literal_passed:
            priority = "4 按方法核对通过"
            previous_routes[token].append("归档与 Harmony 的固定译文使用同一原版指令，双语输出已逐处核对")
        elif token in effect_passed:
            priority = "4 按方法核对通过"
            previous_routes[token].append(f"归档效果细节的 {effect_passed[token]} 个分支在状态界面及生效效果书中逐条核对，中英文通过")
        elif token in terminal_passed:
            priority = "4 按方法核对通过"
            previous_routes[token].append(f"归档终端的 {terminal_passed[token]} 处文字经原版页面进入两套终端界面，选项身份、顺序及中英文通过")
        elif token in device_passed:
            priority = "4 按方法核对通过"
            previous_routes[token].append(f"补齐 {device_passed[token]} 的共用设备状态资源，原构造和三个样式中英文实跑通过")
        elif token in notices_passed:
            priority = "4 按方法核对通过"
            previous_routes[token].append(notices_passed[token])
        elif not grouped:
            priority = "2 缺少精确 LOC 关联"
        elif token == DAMAGE_BUILD_METHOD and damage_lookup and len(damage_locs) == 45 and all(
            "同名原版伤害字段经中文 XML 合并" in master[loc]["Harmony 验证"] for loc in damage_locs
        ):
            priority = "4 按方法核对通过"
            previous_routes[token].append("原版 XML 合并覆盖归档查表的 45 个伤害字段，双语实际日志通过")
        elif (token == MARRIAGE_METHOD and display_routes.get(token) and "ChronicleSpicePatch" in zh.get(token, "")
                and {"LOC-017949", "LOC-021054", "LOC-021055"} <= set(proven_locs)
                and all(master[loc]["Harmony 验证"] == evidence + "原版事件已完成中英文离线回放。"
                        for loc, (_, evidence) in MARRIAGE_GIFT_REVISION.items())):
            priority = "4 按方法核对通过"
        elif (token == SELF_WARMING_METHOD and display_routes.get(token)
                and {"LOC-003120", "LOC-003121"} <= set(proven_locs)
                and all(master[loc]["Harmony 验证"] == SELF_WARMING_DETAIL for loc in ("LOC-003120", "LOC-003121", "LOC-015498"))
                and all("NarrativeRoutePatch" in patches.get(token, "") for patches in (zh, en))):
            priority = "4 按方法核对通过"
            previous_routes[token].append("归档振动助手的两个显示分支由原叙述出口承接，双语实跑温度与冷却")
        elif (token == NATIVE_HARVEST_METHOD and display_routes.get(token)
                and NATIVE_HARVEST_SITES.keys() <= set(proven_locs)
                and all(master[loc]["Harmony 验证"] == NATIVE_HARVEST_DETAIL for loc in NATIVE_HARVEST_SITES)):
            priority = "4 按方法核对通过"
            previous_routes[token].append("归档四处新增动作元数据的显示仍使用原 verb，五个原查表出口均实跑独立包中英文本")
        elif (token == SKY_METHOD and display_routes.get(token)
                and set(SKY_SOURCE_SITES) | {"LOC-016926", "LOC-016927", "LOC-016928"} <= set(proven_locs)
                and all(master[loc]["Harmony 验证"] == SKY_SOURCE_PROOF.format(evidence)
                        for loc, (_, evidence) in SKY_SOURCE_SITES.items())):
            priority = "4 按方法核对通过"
            previous_routes[token].append("原生纪事和称号模板承接归档 StrangeSky 及两处词库出口，双语回放通过")
        elif (token == FARM_METHOD and display_routes.get(token)
                and {f"LOC-{n:06d}" for n in range(20617, 20629)} <= set(proven_locs)
                and all(master[loc]["Harmony 验证"] == proof + FARM_NATIVE_PROOF for loc, (_, _, proof) in FARM_NATIVE_SITES.items())
                and all(proof in master[loc]["Harmony 验证"] for loc, (_, proof) in FARM_SOURCE_SITES.items())
                and all("FarmNamePatch" in patches.get(token, "") for patches in (zh, en))):
            priority = "4 按方法核对通过"
            previous_routes[token].append("原词库抽取和地名记忆由三种地图名称组合承接，双语原生回退与冠词通过")
        elif (token in CONFIGURED_COMBAT_ROUTES and display_routes.get(token)
                and CONFIGURED_COMBAT_ROUTES[token][2] <= set(proven_locs)
                and all(master[loc]["Harmony 验证"] == configured[loc][1] + CONFIGURED_COMBAT_PROOF for loc in CONFIGURED_COMBAT_ROUTES[token][2])
                and all("ConfiguredCombatNoticePatch" in patches.get(token, "") for patches in (zh, en))):
            priority = "4 按方法核对通过"
            previous_routes[token].append("归档查表调用、原配置字段、显示条件和执行顺序的双语回放通过")
        elif (token in PROJECTILE_OBSTRUCTION_ROUTES and display_routes.get(token)
                and PROJECTILE_OBSTRUCTION_ROUTES[token][0] in proven_locs
                and master[PROJECTILE_OBSTRUCTION_ROUTES[token][0]]["Harmony 验证"] == PROJECTILE_OBSTRUCTION_ROUTES[token][1]
                and all("ConfiguredCombatNoticePatch" in patches.get(token, "") for patches in (zh, en))):
            priority = "4 按方法核对通过"
            previous_routes[token].append("原始消息和合并蓝图实际通过原命中条件与显示出口")
        elif (token == AUTOEXPLORE_DISPATCH_METHOD and display_routes.get(token) and "LOC-014327" in proven_locs
                and master["LOC-014327"]["Harmony 验证"] == AUTOEXPLORE_DISPATCH_DETAIL
                and all("ThreatCauseBindingPatch" in hooks.get(AUTOEXPLORE_INTERRUPT_METHOD, "") for hooks in (zh, en))):
            priority = "4 按方法核对通过"
            previous_routes[token].append("三个原探索中断经 AutoAct 显示，保留原存储键与停止条件")
        elif (token == CHIMERIC_GROWTH_METHOD and display_routes.get(token) and "LOC-004454" in proven_locs
                and master["LOC-004454"]["Harmony 验证"] == CHIMERIC_GROWTH_DETAIL
                and all("ChimericGrowthMessagePatch" in hooks.get(token, "") for hooks in (zh, en))):
            priority = "4 按方法核对通过"
            previous_routes[token].append("归档三个句式实际经原增生显示出口，双语挂接与静默回放通过")
        elif token in REPLAYED_DISPLAY_ROUTES:
            loc, detail, hook, related, _, note = REPLAYED_DISPLAY_ROUTES[token]
            if (display_routes.get(token) and related | {loc} <= set(proven_locs) and master[loc]["Harmony 验证"] == detail
                    and all(hook in hooks.get(token, "") for hooks in (zh, en))):
                priority = "4 按方法核对通过"
                previous_routes[token].append(note)
            else:
                priority = "3 仍须按方法核对完整性"
        elif token in CAPTION_DISPLAY_ROUTES:
            loc, detail, related, hook, _, note = CAPTION_DISPLAY_ROUTES[token]
            if (display_routes.get(token) and related | {loc} <= set(proven_locs) and master[loc]["Harmony 验证"] == detail
                    and all(hook in hooks.get(token, "") for hooks in (zh, en))):
                priority = "4 按方法核对通过"
                previous_routes[token].append(note)
            else:
                priority = "3 仍须按方法核对完整性"
        elif (token == FIND_SITE_METHOD and display_routes.get(token) and set(FIND_SITE_SITES) <= set(proven_locs)
                and all(master[loc]["Harmony 验证"] == detail for loc, (_, detail) in FIND_SITE_SITES.items())):
            priority = "4 按方法核对通过"
            previous_routes[token].append("原生成方法的道路和河流从中文模板渲染，地图标记、任务名和步骤通知双语通过")
        elif (token not in {MARRIAGE_METHOD, AUTOEXPLORE_DISPATCH_METHOD, CHIMERIC_GROWTH_METHOD, FIND_SITE_METHOD}
                and token not in CONFIGURED_COMBAT_ROUTES and token not in PROJECTILE_OBSTRUCTION_ROUTES
                and display_routes.get(token)
                and all(master[loc]["Harmony 验证"] == evidence
                for loc, evidence in method_outputs[token].items())
                and (token != CHALLENGE_METHOD or (
                    set(CHALLENGE_DUEL_TYPES) | set(CHALLENGE_REVISIONS) | {"LOC-017940"} <= set(proven_locs)
                    and "ChronicleSpicePatch" in zh.get(token, "")))
                and (token != ADMINISTRATOR_METHOD or (
                    "LOC-017942" in proven_locs and "ChronicleSpicePatch" in zh.get(token, "")))
                and (token != THIRST_METHOD or (
                    "LOC-013648" in proven_locs and "经 CheckHP 进入死亡显示" in master["LOC-013648"]["Harmony 验证"]))
                and (token != AND_LIST_METHOD or (
                    {"LOC-019639", "LOC-019643"} <= set(proven_locs) and "ChineseAndListPatch" in zh.get(token, "")))
                and (token != COMPACT_STAT_TITLE_METHOD or set(CLASSIC_SKILL_MENU_SITES) <= set(proven_locs))
                and (token != ABILITY_ACQUISITION_METHOD or (
                    set(NATIVE_ABILITY_ACQUISITION_SITES) <= set(proven_locs)
                    and all("AbilityGainedPatch" in routes.get(token, "") for routes in (zh, en))))
                and (token != CALL_TO_ARMS_WARNING_METHOD or (
                    set(CALL_TO_ARMS_WARNING_SITES) | {"LOC-001138"} <= set(proven_locs)
                    and all("CallToArmsWarningPatch" in routes.get(token, "") for routes in (zh, en))))
                and (token != BAETYL_REWARD_METHOD or (
                    set(NATIVE_BAETYL_REWARD_SITES) | {"LOC-016230"} <= set(proven_locs)
                    and all(master[loc]["Harmony 验证"] == NATIVE_BAETYL_REWARD_DETAIL for loc, kind in NATIVE_BAETYL_REWARD_SITES.items()
                            if kind not in {"AttributePoints", "MutationPoints"})
                    and all("BaetylRewardDescriptionPatch" in hooks.get(token, "") for hooks in (zh, en))))
                and (token != TONGUE_METHOD or (
                    set(TONGUE_ON_EAT_SITES) <= set(proven_locs)
                    and all("LiquidPartNoticePatch" in routes.get(token, "") for routes in (zh, en))))
                and (token != DEVICE_STATUS_METHOD or (
                    {"LOC-015675", "LOC-015676", "LOC-015678"} <= set(proven_locs)
                    and "七种着色状态" in master["LOC-014680"]["Harmony 验证"]))
                and (token not in MOTE_METHODS or (
                    "ConfiguredCombatNoticePatch" in zh.get(token, "")
                    and master[MOTE_METHODS[token][1]]["Harmony 验证"] == BLACK_MOTE_SITES[MOTE_METHODS[token][1]][1]))):
            priority = "4 按方法核对通过"
        else:
            priority = "3 仍须按方法核对完整性"
        if zh.get(token) or en.get(token):
            migration_evidence = "有直接挂钩"
        elif proven_locs or previous_routes[token]:
            migration_evidence = "有已验证 LOC 或方法回执"
        else:
            migration_evidence = "暂无上述证据"
        report.append({
            "核对顺序": priority,
            "既有迁移证据": migration_evidence,
            "原版方法令牌": token,
            "原版方法": method["signature"],
            "DLL 变更": method["change"],
            "关联 LOC": " | ".join(sorted(grouped)),
            "关联方式": " | ".join(sorted({source for sources in grouped.values() for source in sources})),
            "总表已验证 LOC": " | ".join(proven_locs),
            "待核对 LOC": " | ".join(open_locs),
            "仅匹配方法名的候选 LOC": " | ".join(candidates),
            "候选待核对 LOC": " | ".join(pending_candidates),
            "归档 IL 新增中文键数": len(binary_keys.get(token, ())),
            "归档效果出口结构": method.get("effect_projection_change", ""),
            "归档固定查表原位置": " | ".join(f"0x{offset} {lookup} {scope}"
                                               for offset, (scope, _, lookup) in sorted(literal_sites.get(token, {}).items())),
            "已逐处核对的固定查表": " | ".join(literal_passed.get(token, ())),
            "既有方法回执": " | ".join(previous_routes[token]),
            "中文挂钩线索": zh.get(token, ""),
            "英文挂钩线索": en.get(token, ""),
        })
    if len(report) != len(changed):
        raise ValueError("The crosswalk dropped or duplicated a changed method.")
    report.sort(key=lambda row: (row["核对顺序"], bool(row["中文挂钩线索"]), row["原版方法令牌"]))
    replace(args.output, csv_bytes(report, list(report[0])))
    print(f"{len(report)} DLL methods. " + str(dict(Counter(row["核对顺序"] for row in report))))
    pending_evidence = Counter(row["既有迁移证据"] for row in report if row["核对顺序"] != "4 按方法核对通过")
    print(f"待完成方法级验证 {dict(pending_evidence)}")
    print(args.output)


if __name__ == "__main__":
    main()
