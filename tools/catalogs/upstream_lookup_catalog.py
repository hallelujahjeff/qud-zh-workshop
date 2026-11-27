"""Build exact stock lookups and the localized history vocabulary."""

import csv
import hashlib
import json
from pathlib import Path
import re
from xml.etree import ElementTree as ET

from .native_template_catalog import source_index, value
from .quest_catalog import CLEAN
from .standalone_resources import STASIS_APPEARANCE, SULTAN_VISIT_CONTEXTS, sultan_visit_caption
from .status_notice_catalog import MARK


LAYOUT = Path(__file__).with_name("upstream_lookup_layout.csv")
STRATEGY = "upstream_display_lookup"
SPICE_INPUT = "HistorySpice.Review.json"
SPICE_OUTPUT = "historyspice.qudzh.json"
MENTAL_ARMOR_FOOD = "CookingDomainFear_UnitBonusMA Description"
TEMPLATE = re.compile(r"=[@A-Za-z][^=\n]{0,250}=|<(?:spice|entity|history)\.[^>]+>")
PRONOUN = re.compile(r"(=spice\.entity:(subject|object|possessive)Pronoun(?:\|capitalize)?)=")
CHRONICLE_TERMS = {"QudNativeReview Chronicle Color", "QudL10n.RightPanelLog.ChronicleWord"}
RAMPAGE_TOMB = "HistoricEvent RampageRegion tombInscription"
BLOODY_BATTLE_TOMB = "HistoricEvent BloodyBattle tombInscription"
CHALLENGE_TOMB = "HistoricEvent ChallengeSultan tombInscription"
LIBERATION_TOMB = "HistoricEvent LiberateCity tombInscription"
FAKED_DEATH_TOMB = "HistoricEvent FakedDeath tombInscription"
FAKED_DEATH_RETURN = "HistoricEvent FakedDeath return"
FAKED_DEATH_ENTROPY = "HistoricEvent FakedDeath gospel search for e'ntropic'"
FAKED_DEATH_PACT = "与高熵生命体订立的契约"
CORRUPT_TOMB = "HistoricEvent CorruptAdministrator tombInscription"
BATTLE_ITEM_NAME = "QudL10n Battle Item Name"
TAVERN_ITEM_NAME = "QudL10n Annal Tavern Name"
GOSSIP_FRAME = "Faction Gossip Two Faction"
TEMPERATURE_REACHED = "TemperatureController EquippedTargetReachedMessage DefaultTemplate"
HISTORY_LEAF = "QudL10n.RightPanelLog.HistoryLeaf"
HISTORY_LEAF_OUTPUTS = {
    "BeyLah Surface Gospel", "BodyPart Cybernetics Install Gospel",
    "CookingDomainDensity_UnitPermanentAV Accomplishment", "CookingDomainSpecial_UnitCrystalTransform muralText",
    "CookingDomainSpecial_UnitSlogTransform gospelText", "HistoricEntity Marry gospel appendix faction friend",
    "HistoricEntity Marry gospel faction friend", "HistoricEntity Marry gospel profession friend",
    "HistoricEvent Abdicate gospel", "HistoricEvent Abdicate tombInscription", "HistoricEvent BattleItem gospel",
    "HistoricEvent BornAsHeir gospel", "HistoricEvent BornAsHeir tombInscription",
    "HistoricEvent ChariotDrivesOffCliff Gospel", "HistoricEvent ChariotDrivesOffCliff tombInscription",
    "HistoricEvent CapturedByBandits gospel", "HistoricEvent CapturedByBandits tombInscription",
    "HistoricEvent FoundGuild tombInscription",
    "HistoricEvent FakedDeath gospel", "HistoricEvent FoundAsBabe Gospel (faction)",
    "HistoricEvent FoundAsBabe Gospel (profession)", "HistoricEvent FoundAsBabe Gospel (simple)",
    "HistoricEvent InspiringExperience gospel", "HistoricEvent LoseItemAtTavern gospel", "HistoricEvent RampageRegion gospel",
    "HistoricEvent ChallengeSultan gospel", CHALLENGE_TOMB,
    "HistoricEvent LiberateCity", "HistoricEvent LiberateCity gospel", LIBERATION_TOMB,
    FAKED_DEATH_TOMB, "HistoricEvent CorruptAdministrator gospel", CORRUPT_TOMB,
    RAMPAGE_TOMB, BLOODY_BATTLE_TOMB,
    "HistoricEvent Marry tombInscription", "HistoricEvent Marry tombInscription faction friend",
    "HistoricEvent MeetFaction gospel", "HistoricEvent MeetFaction tombInscription",
    "HistoricEvent SecretRitual Gospel", "HistoricEvent SecretRitual tombInscription",
}
HISTORY_INSCRIPTIONS = {
    RAMPAGE_TOMB: 1, BLOODY_BATTLE_TOMB: 1, CHALLENGE_TOMB: 3, LIBERATION_TOMB: 2,
    FAKED_DEATH_TOMB: 1, CORRUPT_TOMB: 4,
    "HistoricEvent BornAsHeir tombInscription": 1,
    "HistoricEvent SecretRitual tombInscription": 2,
    "HistoricEvent CapturedByBandits tombInscription": 2,
    "HistoricEvent FoundGuild tombInscription": 1,
    "HistoricEvent Abdicate tombInscription": 2, "HistoricEvent ChariotDrivesOffCliff tombInscription": 3,
    "HistoricEvent ChariotDriveOffCliff drivenReasonInscription": 2,
    "HistoricEvent ChariotDriveOffCliff drivenReasonInscriptionWithPronoun": 2,
    "HistoricEvent MeetFaction tombInscription": 1,
    "QudHistoryHelpers GenerateSultanYearName": 1, "QudHistoryHelpers GetMaskName": 6,
}
FORGE_INSCRIPTIONS = {
    "HistoricEvent ForgeItem tombInscription": 2,
    "HistoricEvent ForgeItem tombInscription appendix": 1,
    "QudHistoryHelpers NameItem": 2,
    "QudHistoryHelpers NameItemNounRoot": 2,
}
SUPPORT = {
    ("Calendar Year", "=year= AR"),
    ("MakeAndList Default two-word join", " and "),
    ("MakeAndList Final And", "and"),
    ("GenerateFriendOrFoe HEB", "=spice:friendOrFoe.$spiceKey.likeReasons.!random="),
}
MOVE_CONTEXTS = {"QudL10n.RightPanelLog.LOC-000846", "QudL10n.RightPanelLog.LOC-000849"}
MOVE_DIRECTION = "QudL10n.RightPanelLog.MoveConfirmation.DirectionInstruction"
MOVE_DIRECTIONS = {"north", "south", "east", "west", "northeast", "northwest", "southeast", "southwest",
                   "up", "down", "here", "somewhere"}
GLASS_SCOPE = "QudL10n.RightPanelLog.GlassArmorDamage"
GLASS_SITES = {"LOC-016186", "LOC-016187", "LOC-016188", "LOC-016189"}
DIMENSION_SCOPE = "QudNativeReview Dimension "
DIMENSION_TERMS = Path(__file__).with_name("dimension_terms.csv")
DIMENSION_COUNTS = {"Quality": 19, "Shape": 82, "Region": 28, "Material": 54}
DIMENSION_IDENTITIES = {"DimensionManager faction.dimensionName", "DimensionManager dimension.name"}
DIMENSION_DISPLAY = {"DimensionManager Journal Observation",
                     "Extradimensional Creature Short Description", "ModExtraDimensional Description", "Dimension unset"}
REGION_IDOL_SCOPE = "HistoricEvent InitializeRegion orgPrincipleStash"
REGION_NAME_SCOPE = "HistoricEvent InitializeRegion Name"
REGION_IDOL_RAW = "=spice:elements.$organizingPrincipleType.nouns.!random="
REGION_WORSHIP = "the =idol|randomMeaningfulWord=-worshipping =governmentType|titleCaseWithArticle= of =generatedName|title="
RECIPE_SCOPE = "HallelujahJeff.QudZh.Recipes"
RECIPE_INGREDIENT_SCOPE = RECIPE_SCOPE + ".IngredientLabel"
RECIPE_KEY = "=spice:cooking.recipeNames.$ingredientCount.!random|title="
FIXED_RECIPE = "QudL10n.RightPanelLog.FixedRecipe"
RECIPE_DESCRIPTION = "QudL10n.RightPanelLog.RecipeDescription"
RECIPE_LESSON = "QudL10n.RightPanelLog.RecipeLesson"
RECIPE_OFFER = "QudL10n.LOC-010933"
RECIPE_FORGET = "QudL10n.QuestJournal.Journal"
RECOILER_REVIEWED = {
    "ITeleporter Fail Booting": 3,
    "ITeleporter Fail Broken": 1,
    "ITeleporter Fail Hostiles": 1,
    "ITeleporter Fail NoMeaningPresentContext": 1,
    "ITeleporter Fail PLANE ImprintOfRemotePocketDimension": 1,
    "ITeleporter Fail Rusted": 1,
    "ITeleporter Fail THIN NoMeaningPresentContext": 1,
    "ITeleporter Fail THIN NoMeaningThick": 1,
}
RECOILER_NAMED_PLANES = {"NorthSheva", "Tzimtzlum"}
HISTORIC_SCOPE = "HallelujahJeff.QudZh.HistoricJournal"
HISTORIC_ORDINAL = "QudL10n.RightPanelLog.HistoricSultanName"
HISTORIC_NOTICE_SCOPES = {"QudL10n.LOC-011417", "QudL10n.LOC-011418"}
HISTORIC_EXAMPLES = {HISTORIC_SCOPE, HISTORIC_ORDINAL} | HISTORIC_NOTICE_SCOPES
MARRIAGE_BLESSING = "HistoricEvent Marry blessing"
MARRIAGE_TOMBS = {"HistoricEvent Marry tombInscription", "HistoricEvent Marry tombInscription faction friend"}
HISTORIC_TERMS = {
    "QudL10n.RightPanelLog.HistoricEntityName": {"Joppa", "Kyakukya", "the Yd Freehold", "unknown"},
    "QudL10n Journal Tab": {"Sultan Histories", "Freeholder Histories", "Resheph Histories", "Village Histories"},
    HISTORIC_ORDINAL: {"=basename= =suffix.roman="},
    "JournalStatusScreen History Of Sultan Category Label": {"{{W|HISTORY OF =sultan|upper=}}"},
}


def chronicle_pronouns(text):
    return PRONOUN.sub(lambda match: match[1] + "|reviewZhChroniclePronoun"
                       + (":possessive" if match[2] == "possessive" else "") + "=", text)


def localize_spice_text(node):
    if isinstance(node, dict):
        return {key: localize_spice_text(value) for key, value in node.items()}
    if isinstance(node, list):
        return [localize_spice_text(value) for value in node]
    return chronicle_pronouns(node) if isinstance(node, str) else node


def replay_expected(context, text):
    text = CLEAN.sub("", text)
    if context == "Opening Story Dialog - Alternate":
        return re.sub(r"你来到了(\{\{g\|[^{}]+\}\})村。", r"你来到名为\1的村庄。", text) + MARK
    if context == STASIS_APPEARANCE or context in SULTAN_VISIT_CONTEXTS:
        return text + MARK
    if context == "BeyLah Surface Gospel":
        text = text.replace("贝拉赫村", "贝拉村")
    if context in {"BeyLah Surface Gospel", "HistoricEvent RampageRegion gospel"}:
        return text.replace("历经整个", "在整个", 1).replace("纵观", "整个", 1)
    if context in {"HistoricEvent Abdicate gospel", "CookingDomainSpecial_UnitCrystalTransform muralText"}:
        return re.sub(r"让摄政者代[他她它]?治理朝政", "交由摄政者代理朝政", text).replace("存在主义的绝望", "存在性的绝望")
    if context == CHALLENGE_TOMB:
        return (re.sub(r"凭着([^，]+)的权利，", r"以\1之名，", text)
                .replace("，为", "，因", 1).replace("的传统向", "这一传统而向"))
    if context == LIBERATION_TOMB:
        return re.sub(r"。人们([^。]+之名。)", r"。他们\1", text)
    if context == "HistoricEntity ChallengeSultan duelReason" and text.startswith("能否继续"):
        return text.removesuffix("的争端")
    if context == "HistoricEvent ChariotDriveOffCliff drivenReason":
        return text.replace("结成的同伴", "结成的团伙")
    if context.startswith("HistoricEvent ChariotDriveOffCliff drivenReasonInscription"):
        return text.replace("背信弃义的同伴", "背信弃义的团伙")
    if context == "HistoricEvent LoseItemAtTavern gospel":
        return text.replace("赌局里输了出去", "赌局中被输掉了")
    if context == "HistoricEvent Marry itemName":
        return text.replace("，", "纪念，", 1).replace("的", "敬献的", 1)
    if context in MARRIAGE_TOMBS:
        return text.replace("愿天下许婚的人都受祝福！", "愿天下订婚的人都受尊崇！", 1)
    if context == "HistoricEntity Marry gospel appendix faction friend":
        return re.sub(r"(为(?:纪念|庆贺|庆祝))这[场次](?:场合|仪式|事件|结合)", r"\1这场婚礼", text)
    if context == "CookingDomainDensity_UnitPermanentAV Accomplishment":
        return text.replace("在余生里，", "此后余生，")
    return text


def apply_history_leaf_revisions(reviewed, inputs):
    revisions = [(raw, node) for (context, raw), node in inputs.items() if context == HISTORY_LEAF]
    if len(revisions) != 24:
        raise ValueError("Expected the 24 verified historical vocabulary revisions.")
    for key, node in revisions:
        position, original = key.split("|", 1)
        path, index_text = position.removesuffix("]").rsplit("[", 1)
        pool = reviewed
        for segment in path.split("."):
            pool = pool[segment]
        index = int(index_text)
        if pool[index] != original:
            raise ValueError(f"Reviewed historical leaf no longer matches the verified pool: {position}")
        pool[index] = CLEAN.sub("", value(node))


def spice_payload(merged):
    manifest = json.loads((merged / "merge-manifest.json").read_text(encoding="utf-8-sig"))
    expected = next(entry["sha256"] for entry in manifest["runtime_json_resources"] if entry["file"] == SPICE_INPUT)
    source = (merged / "mod-data" / SPICE_INPUT).read_bytes()
    if hashlib.sha256(source).hexdigest() != expected:
        raise ValueError("Reviewed history vocabulary does not match the merge receipt.")
    reviewed = json.loads(source)
    if not isinstance(reviewed, dict) or not {"elements", "history", "villages", "cooking"} <= reviewed.keys():
        raise ValueError("Malformed reviewed history vocabulary.")
    # The game's normal mod loader registers this namespace under the stock spice root.
    recipes = reviewed["cooking"]["cookTemplate"]
    reviewed["cooking"]["cookTemplate"] = [text.replace(".andList=", ".reviewZhList=") for text in recipes]
    for element in reviewed["elements"].values():
        if "mythicalEvent" in element:
            element["mythicalEvent"] = [text.replace("=var=", "=var|reviewZhAnnalNoun=")
                                        for text in element["mythicalEvent"]]
    reviewed["instancesOf"]["observeInWonder"][0] = "=reviewZhAnnalObserveInWonder="
    for domain in ("might", "chance", "circuitry", "travel"):
        pool = reviewed["elements"][domain]["murdermethods"]
        prefix = f"=spice:nativeTemplateReview.elements.{domain}."
        if pool[0] != f"用{prefix}materials.!random=制成的{prefix}nouns.!random=":
            raise ValueError(f"The reviewed annal weapon no longer matches its original structure: {domain}")
        pool[0] = f"=reviewZhAnnalMurderWeapon:{domain}="
    for profession in reviewed["professions"].values():
        if "foundingVerbTombInscription" in profession:
            profession["foundingVerbTombInscription"] = [
                text.replace("=var=", "=var|reviewZhGuildStudyNoun=")
                for text in profession["foundingVerbTombInscription"]
            ]
    ingredients = reviewed["cooking"]["recipeNames"]["ingredients"]
    dust = "苋紫之尘"
    ingredients["Amaranthine Dust"] = {
        "adj": [dust + "调味的"], "adj1": [dust], "adj2": [dust], "noun": [dust], "nounPlural": [dust],
    }
    inputs = source_index(merged)
    apply_history_leaf_revisions(reviewed, inputs)
    common = reviewed["commonPhrases"]
    common["tamed"] = ["招降了" if text == "令其归顺" else text for text in common["tamed"]]
    common["wild"] = ["野性未驯" if text == "野生" else text for text in common["wild"]]
    # ForgeItem draws the discovery verb before the description and location.
    discovery = reviewed["history"]["gospels"]["ObjectFoundBy"]["EarlySultanate"]
    verb = "=spice:nativeTemplateReview.commonPhrases.found.!random="
    location = ("=spice:nativeTemplateReview.history.gospels.EarlySultanate.adjective.!random="
                "=spice:nativeTemplateReview.history.gospels.EarlySultanate.location.!random=")
    for index in (2, 3):
        if discovery[index] != f"曾在{location}里被人{verb}":
            raise ValueError("ForgeItem discovery no longer matches the reviewed pool")
        discovery[index] = f"曾被人{verb}，地点就在{location}中"
    # The stock blessing draws the adjective before the word for the couple.
    reviewed["instancesOf"]["marriageBlessing"][0] = "=reviewZhMarriageBlessing="
    reviewed["instancesOf"]["lifeSaveReasons"][2] = FAKED_DEATH_PACT
    reviewed["elements"]["might"]["weddingConditions"][0] = (
        "=spice:nativeTemplateReview.elements.might.murdermethods.!random|reviewZhWeddingMethod=后"
    )
    reviewed["cooking"]["fromThenOn"] = [text.replace("在=spice.entity:name=的余生里", "此后余生")
                                         for text in reviewed["commonPhrases"]["fromThenOn"]]
    rumors = {raw: CLEAN.sub("", value(node)).replace("=item.name|strip=", "=item.name|strip|reviewZhWithoutMark=")
              for (context, raw), node in inputs.items() if context == "QudL10n.RightPanelLog.GossipPool"}
    actors = {raw: CLEAN.sub("", value(node)) for (context, raw), node in inputs.items()
              if context == "QudL10n.RightPanelLog.GossipActor"}
    pool = reviewed["gossip"]["twoFaction"]
    people = reviewed["commonPhrases"]["someone"]
    if len(rumors) != 3 or not rumors.keys() <= set(pool) or len(actors) != 1 or not actors.keys() <= set(people):
        raise ValueError("Reviewed gossip variants must match their original pool entries.")
    reviewed["gossip"]["twoFaction"] = [rumors.get(text, text) for text in pool]
    reviewed["commonPhrases"]["someone"] = [actors.get(text, text) for text in people]
    interaction = reviewed["quests"]["InteractWithAnObject"]
    for stage in interaction.values():
        for key, phrases in stage.items():
            stage[key] = [text.replace("=item.name|strip=", "=item.name|strip|reviewZhWithoutMark=")
                          .replace("=item.name=", "=item.name|reviewZhWithoutMark=")
                          .replace("=deliveryTarget=", "=deliveryTarget|reviewZhCodaPlace=") for text in phrases]
    strange_plan = interaction["strangeplan"]
    strange_plan["intro"] = ["{{emote|" + text[1:-1] + "}}" if text.startswith("*") and text.endswith("*") else text
                             for text in strange_plan["intro"]]
    return (json.dumps({"lang": "zh", "spice": {"nativeTemplateReview": localize_spice_text(reviewed)}},
                       ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")


def lookup_key(design):
    variants = design.get("variants", ())
    if len(variants) != 1 or variants[0].get("id") is None:
        raise ValueError("Expected one literal stock lookup per audit site.")
    return design.get("context") or "", variants[0]["id"]


def adapt(context, text):
    text = chronicle_pronouns(CLEAN.sub("", text))
    if context == REGION_IDOL_SCOPE and text == REGION_IDOL_RAW.replace("=spice:", "=spice:nativeTemplateReview."):
        # The original randomMeaningfulWord must see the same words in both languages.
        text = REGION_IDOL_RAW
    if context == REGION_NAME_SCOPE:
        text = text.replace("=idol|randomMeaningfulWord=", "=idol|randomMeaningfulWord|reviewZhAnnalNoun=") + MARK
    if context == MENTAL_ARMOR_FOOD:
        text = text.replace("心灵护甲", "精神护甲") + MARK
    if context == TEMPERATURE_REACHED:
        text = text.replace("=object.name=", "=object.name|reviewZhWithoutMark=") + MARK
    for original, replacement in (
        ("=day:reviewZh:afterMonth=", "=reviewZhMonthDay="),
        ("=longDate:reviewZh=", "=reviewZhLongDate="),
        ("=longTime:reviewZh=", "=reviewZhLongTime="),
    ):
        text = text.replace(original, replacement)
    if context == "Opening Story Dialog - Alternate":
        text = text.replace("你来到了{{g|=villageZeroName=}}。", "你来到名为{{g|=villageZeroName|reviewZhOpeningZone=}}的村庄。") + MARK
    if context in SULTAN_VISIT_CONTEXTS:
        text = sultan_visit_caption(text)
    if context in {"RandomAltarBaetyl Journal Accomplishment", "AnimateObject Gospel", "LocationFinder Discovery Gospel"}:
        text = text.replace(".prosaic=", ".prosaic|reviewZhPlacePhrase=")
    if context == "LocationFinder Discovery Gospel":
        text = text.replace(".terrain.t=", ".terrain.t|reviewZhReference=")
    if context in {"CookingDomainAttributes_UnitPermanentAllStats_25Percent Journal gospelText",
                   "CookingDomainDensity_UnitPermanentAV Accomplishment"}:
        text = text.replace("|reviewZhReference=", "|reviewZhPlacePhrase=")
    if context == "CookingDomainDensity_UnitPermanentAV Accomplishment":
        text = text.replace("nativeTemplateReview.commonPhrases.fromThenOn.", "nativeTemplateReview.cooking.fromThenOn.")
    if context == "Saving Throw Description: Highlight Number":
        text = text.replace(".saveBonusTypeDescription=", ".saveBonusTypeDescription|reviewZhSaveLabel=")
    if context == "Saving Throw Vs (List)":
        text = text.replace(".andList=", ".reviewZhList=")
    if context == "Inventory CommandEquipObject Error":
        text = text.replace("=subject.T=", "=subject.name:withTitles|strip=")
    if context in {"HistoricEvent BattleItem itemName", "HistoricEvent LoseItemAtTavern item"}:
        text = re.sub(r"(=spice\.nameItemAdjectiveRoot[^=]+)=", r"\1|reviewZhChronicleNameSuffix=", text)
    if context == "HistoricEvent ForgeItem gospel":
        text = text.replace("=itemDescriptionAdjective=", "=itemDescriptionAdjective|reviewZhAnnalAdjective=")
    if context in {"HistoricEvent ForgeItem gospel", "HistoricEvent ForgeItem tombInscription"}:
        text = text.replace("=itemDescriptionNoun=", "=itemDescriptionNoun|reviewZhAnnalNoun=")
    if context == "HistoricEvent ForgeItem tombInscription":
        inspired = "=spice:nativeTemplateReview.commonPhrases.inspired.!random="
        # Keep the three random spice calls in the original order in both tomb frames.
        before, middle, after = text.partition("。=spice.entity:name=受它" + inspired + "，")
        if not middle:
            raise ValueError("ForgeItem tomb frame no longer matches the reviewed template")
        text = f"{inspired}=spice.entity:name=的，是{before}。=spice.entity:name=受此感召，{after}"
    if context in {"QudHistoryHelpers NameItem", "QudHistoryHelpers NameItemNounRoot"}:
        text = text.replace("=object|wordRoot|capitalize=", "=object|wordRoot|reviewZhAnnalNoun|capitalize=")
        text = text.replace("=object|randomMeaningfulWord=", "=object|randomMeaningfulWord|reviewZhAnnalNoun=")
    if context in {"HistoricEvent ForgeItem gospel appendix", "HistoricEvent ForgeItem tombInscription appendix"}:
        text += MARK
    if context == "HistoricEvent LoseItemAtTavern gospel":
        text = text.replace("=itemDescription=", "=itemDescription|reviewZhAnnalAdjective=")
        text = text.replace("=itemType=", "=itemType|reviewZhChronicleWord=")
    if context in {"HistoricEvent UnderWeirdSky Gospel", "HistoricEvent UnderWeirdSky cognomen"}:
        text = text.replace("=elementNoun=", "=elementNoun|reviewZhAnnalNoun=")
        text = text.replace("=elementNoun|randomMeaningfulWord=", "=elementNoun|randomMeaningfulWord|reviewZhAnnalNoun=")
    if context == "HistoricEvent FoundAsBabe faction cognomen":
        text = "=coinflip.if=" + text
    if context == "HistoricEvent BornAsHeir tombInscription":
        text = (text.replace("=miracle|giveFamousPersonAName:reviewZh=", "=miracle|reviewZhBirthMiracleName=")
                .replace("=yearName=", "=reviewZhBirthYearName="))
    if context == "HistoricEvent BornAsHeir cognomen":
        text = (text.replace("=var=", "=var|reviewZhAnnalNoun=")
                .replace("=var|randomMeaningfulWord=", "=var|randomMeaningfulWord|reviewZhAnnalNoun="))
    if context == "HistoricEvent CapturedByBandits cognomen":
        text = text.replace("=spice:nativeTemplateReview.elements.$element.nouns.!random|randomMeaningfulWord=",
                            "=reviewZhBanditCognomenNoun=")
    if context == "HistoricEvent ChariotDrivesOffCliff Gospel":
        text = text.replace("=spice:nativeTemplateReview.commonPhrases.in.!random==region="
                            "=spice:nativeTemplateReview.commonPhrases.whileTraveling.!random=",
                            "=region|reviewZhChariotRoute=")
    if context == "HistoricEvent CapturedByBandits tombInscription":
        text = (text.replace("=spice:nativeTemplateReview.commonPhrases.foes.!random=的"
                             "=spice:nativeTemplateReview.commonPhrases.fate.!random=", "=reviewZhBanditFate=")
                .replace("在=spice:nativeTemplateReview.instancesOf.commonFolk.!random=中"
                         "=spice:nativeTemplateReview.instancesOf.dwellOrWork.!random=", "=reviewZhBanditDwelling=")
                .replace("=gospel=", "=gospel|reviewZhWithoutMark="))
    if context == "HistoricEntity ChallengeSultan duelReason":
        text = text.replace("能否继续=oldTradition=的争端", "能否继续=oldTradition=")
    if context == CHALLENGE_TOMB:
        text = (text.replace("凭着=spice:nativeTemplateReview.commonPhrases.sacred.!random=的权利",
                             "以=spice:nativeTemplateReview.commonPhrases.sacred.!random=之名")
                .replace("为=oldTradition=的传统向", "因=oldTradition=这一传统而向"))
    if context == FAKED_DEATH_TOMB:
        text = text.replace("从=spice:nativeTemplateReview.history.gospels.entity@era.adjective.!random="
                            "=spice:nativeTemplateReview.history.gospels.entity@era.location.!random="
                            "=spice:nativeTemplateReview.commonPhrases.emerged.!random=", "=reviewZhFakedDeathReturn=")
    if context == LIBERATION_TOMB:
        text = text.replace("人们=spice:nativeTemplateReview.instancesOf.chantedOrSang.!random=",
                            "他们=spice:nativeTemplateReview.instancesOf.chantedOrSang.!random=")
    if context == RAMPAGE_TOMB:
        text = text.replace("=remember=", "=remember|reviewZhChronicleWord=")
    if context == BLOODY_BATTLE_TOMB:
        challenge = "=spice:nativeTemplateReview.commonPhrases.challenge.!random="
        warning = "=spice:nativeTemplateReview.commonPhrases.warning.!random="
        text = text.replace(f"，也为仍敢{challenge}的人留下{warning}。",
                            f"，也留下{warning}，奉劝后人莫要{challenge}。")
    if context.startswith(("HistoricEntity ", "HistoricEvent ")) and (
        " gospel" in context.lower() or " tombinscription" in context.lower()
    ):
        text = text.replace("=spice.entity:name=", "=spice.entity:name|reviewZhNarratedEntityName=")
    if context == "HistoricEvent Marry itemName":
        # Keep the native color pattern at its ten-character limit in both languages.
        text = ("=spice:nativeTemplateReview.commonPhrases.marriage.!random=纪念，"
                "=faction.reviewZhWeddingGiftFaction=敬献的=spice:nativeTemplateReview.commonPhrases.gift.!random=")
    if context.startswith(("HistoricEntity Marry ", "HistoricEvent Marry ")):
        text = text.replace("=spouseName=", "=spouseName|reviewZhGeneratedName=")
        if context.startswith("HistoricEntity Marry gospel appendix "):
            text = (text.replace("=gospel=", "=gospel|reviewZhWithoutMark=")
                    .replace("commonPhrases.inHonorOf.!random=", "commonPhrases.inHonorOf.!random|reviewZhWeddingOccasion="))
    if context == "Campfire RollIngredients ingredient name":
        text = text.replace(".cookingIngredientName=", ".cookingIngredientName|reviewZhLiquidIngredient=")
    if context == GOSSIP_FRAME or context in HISTORY_LEAF_OUTPUTS:
        text += MARK
    return text


def reviewed_support(inputs):
    selected = {key: node for key, node in inputs.items() if key in SUPPORT or key[0] in CHRONICLE_TERMS}
    if not SUPPORT <= selected.keys() or not CHRONICLE_TERMS <= {key[0] for key in selected}:
        raise ValueError("Missing scoped history vocabulary dependencies.")
    move = {key: node for key, node in inputs.items() if key[0] in MOVE_CONTEXTS or key[0] == MOVE_DIRECTION}
    if ({key[1] for key in move if key[0] == MOVE_DIRECTION} != MOVE_DIRECTIONS
            or {key[0] for key in move if key[0] in MOVE_CONTEXTS} != MOVE_CONTEXTS or len(move) != 14):
        raise ValueError("Missing directional movement confirmations.")
    return [ET.Element("string", Context=MARRIAGE_BLESSING, ID="The =couple= are =blessing=",
                       Value="愿天下=couple=的人都=blessing=", QudL10nScoped="true"),
            ET.Element("string", Context=FAKED_DEATH_RETURN, ID="=emerged= from the =place=",
                       Value="从=place=中=emerged=", QudL10nScoped="true"),
            ET.Element("string", Context=FAKED_DEATH_ENTROPY, ID="ntropic",
                       Value=FAKED_DEATH_PACT, QudL10nScoped="true"),
            *(ET.Element("string", dict(node.attrib, Value=CLEAN.sub("", value(node)), QudL10nScoped="true"))
              for _, node in sorted((selected | move).items()))]


def reflected_armor_entries(sites, calls, inputs):
    verified = set()
    keys = set()
    for site, row in sites.items():
        if row["loc"] not in GLASS_SITES:
            continue
        call = calls[site]
        _, original = lookup_key(call["design"])
        expected = {(GLASS_SCOPE, original), (GLASS_SCOPE, original.replace("glass", "玻璃"))}
        if (row["status"] != "installed_round2"
                or expected != {tuple(key) for key in row["verified_round2_keys"]}
                or not expected <= inputs.keys()):
            raise ValueError(f"Reflected armor templates do not match their verified source: {row['loc']}")
        verified.add(row["loc"])
        keys.update(expected)
    if verified != GLASS_SITES or len(keys) != 4:
        raise ValueError("Expected four stock glass armor templates and their language variants.")
    materials = {(context, raw.replace("glass", material)) for context, raw in keys if "glass armor." in raw
                 for material in ("quartz", "toothed")}
    return [ET.Element("string", dict(inputs[key].attrib,
                   Value=CLEAN.sub("", value(inputs[key])) + (MARK if key in materials else ""), QudL10nScoped="true"))
            for key in sorted(keys | materials)]


def dimension_entries(inputs):
    resources = [ET.Element("string", dict(node.attrib, Value=CLEAN.sub("", value(node)), QudL10nScoped="true"))
                 for (context, _), node in inputs.items() if context in DIMENSION_DISPLAY]
    if len(resources) != 5 or {node.get("Context") for node in resources} != DIMENSION_DISPLAY:
        raise ValueError("Expected all reviewed dimension displays.")
    counts = dict.fromkeys(DIMENSION_COUNTS, 0)
    keys = set()
    with DIMENSION_TERMS.open(encoding="utf-8", newline="") as source:
        for row in csv.DictReader(source):
            kind, en, zh = row["Category"], row["English"], row["Chinese"]
            if kind not in counts or (kind, en) in keys or not en or not zh or en != en.lower():
                raise ValueError(f"Invalid reviewed dimension term: {kind}/{en}")
            counts[kind] += 1
            keys.add((kind, en))
            resources.append(ET.Element("string", Context=DIMENSION_SCOPE + kind, ID=en, Value=zh, QudL10nScoped="true"))
    if counts != DIMENSION_COUNTS:
        raise ValueError(f"Incomplete dimension vocabulary: {counts}")
    return resources


def historic_entries(inputs):
    keys = {(scope, id_) for scope, values in HISTORIC_TERMS.items() for id_ in values}
    notice = "You note this piece of information in the {{W|=categoryName= > =entityName=}} section of your journal."
    keys.update((scope, notice) for scope in HISTORIC_NOTICE_SCOPES)
    nodes = [ET.Element("string", dict(inputs[key].attrib, Value=CLEAN.sub("", value(inputs[key])), QudL10nScoped="true"))
             for key in sorted(keys)]
    for context, count in (HISTORY_INSCRIPTIONS | FORGE_INSCRIPTIONS).items():
        matches = [node for (scope, _), node in inputs.items() if scope == context]
        if len(matches) != count:
            raise ValueError(f"Missing reviewed historical inscription text: {context}")
        nodes.extend(ET.Element("string", dict(node.attrib, Value=adapt(context, value(node)), QudL10nScoped="true"))
                     for node in matches)
    nodes.append(ET.Element("string", Context=HISTORIC_SCOPE, ID="Heading", Value="【=entityName=的历史】",
                            QudL10nScoped="true"))
    return nodes


def recoiler_entries(inputs, merged):
    nodes = []
    for context, count in RECOILER_REVIEWED.items():
        candidates = [(id_, node) for (scope, id_), node in inputs.items() if scope == context]
        if len(candidates) != count:
            raise ValueError(f"Incomplete reviewed recoiler templates: {context}")
        nodes.extend(ET.Element("string", Context=context, ID=id_,
                                Value=CLEAN.sub("", value(node)) + MARK, QudL10nScoped="true")
                     for id_, node in sorted(candidates))
    worlds = ET.parse(merged / "mod-data" / "Worlds.xml").getroot()
    for name in sorted(RECOILER_NAMED_PLANES):
        world = worlds.find(f"./world[@Name='{name}']")
        if world is None or not world.get("DisplayName"):
            raise ValueError(f"Missing reviewed world label for the plane {name}")
        nodes.append(ET.Element("string", Context=DIMENSION_SCOPE + "Plane", ID=name.lower(),
                                Value=CLEAN.sub("", world.get("DisplayName")), QudL10nScoped="true"))
    return nodes


def fixed_recipe_entries(inputs):
    groups = {FIXED_RECIPE: 10, RECIPE_DESCRIPTION: 8}
    fixed = {key for key in inputs if key[0] in groups}
    if any(sum(context == scope for context, _ in fixed) != count for scope, count in groups.items()):
        raise ValueError("The fixed recipe titles and descriptions do not match the reviewed resource counts.")
    frames = {
        (RECIPE_FORGET, "ForgetRecipe"),
        (RECIPE_OFFER, "{{=lowlight=|[learn to cook {{W|=recipeName=}}: {{=numeric=|=cost=}} reputation]}}"),
        (RECIPE_LESSON, "Learned"),
        (RECIPE_LESSON, "Shared"),
    }
    return [ET.Element("string", Context=scope, ID=key,
                       Value=CLEAN.sub("", value(inputs[scope, key])) + (MARK if (scope, key) in frames else ""),
                       QudL10nScoped="true") for scope, key in sorted(fixed | frames)]


def annal_item_entries(merged):
    stock_path = Path(__file__).resolve().parents[3] / "CoQ_Data/StreamingAssets/Base/Factions.xml"
    stock = {row.get("Name"): row.get("DisplayName") for row in ET.parse(stock_path).iter("faction")}
    translated = ET.parse(merged / "mod-data/Factions.xml").iter("faction")
    entries = [ET.Element("string", Context=BATTLE_ITEM_NAME, ID=key, Value=label, QudL10nScoped="true")
               for key, label in (
                   ("Compact", "=root==faction=之=liberate.if:恩泽:灾厄="),
                   ("Epithet", "=root=，=faction=的=liberate.if:恩泽:灾厄="),
               )]
    entries.append(ET.Element("string", Context=TAVERN_ITEM_NAME, ID="Present", Value="=root==sultan=之=boon=",
                              QudL10nScoped="true"))
    for row in translated:
        key, display = row.get("Name"), row.get("DisplayName")
        original = stock.get(key)
        if original and display and original != display:
            entries.append(ET.Element("string", Context=f"{BATTLE_ITEM_NAME} Faction {key}", ID=display,
                                      Value=original, QudL10nScoped="true"))
    return entries


def add(catalog, merged, release, audit):
    coverage = json.loads((release / "current-coverage.json").read_text(encoding="utf-8-sig"))
    receipt = json.loads((release / "verification.json").read_text(encoding="utf-8-sig"))
    if coverage["xml_sha256"] != receipt["xml_sha256"] or coverage["assembly_sha256"] != receipt["patch_sha256"]:
        raise ValueError("Upstream lookup coverage does not match the verified DLL release.")
    by_site = {entry["site"]: entry for entry in coverage["entries"] if entry["strategy"] == STRATEGY}
    with audit.open(encoding="utf-8-sig") as source:
        calls = {row["id"]: row for line in source if (row := json.loads(line))["id"] in by_site}

    inputs = source_index(merged)
    root = ET.fromstring(catalog)
    existing = {(node.get("Context") or "", node.get("ID")): node for node in root.iter("string")}
    visited = set()
    selected = set()
    with LAYOUT.open(encoding="utf-8", newline="") as source:
        for row in csv.DictReader(source):
            site = row["Site"]
            call = calls.get(site)
            if (site in visited or call is None or by_site[site]["loc"] != row["LOC"]
                    or call["destination"].rsplit("::", 1)[-1] not in {"_S", "_T"}):
                raise ValueError(f"Invalid upstream lookup site: {row['LOC']} / {site}")
            visited.add(site)
            key = lookup_key(call["design"])
            node = inputs.get(key)
            if node is None or hashlib.sha256(CLEAN.sub("", value(node)).encode("utf-8")).hexdigest() != row["ReviewedValueSHA256"]:
                raise ValueError(f"Upstream lookup resource changed or is missing: {row['LOC']} / {key}")
            if key in selected:
                continue
            if key in existing:
                if adapt(key[0], value(node)) != value(existing[key]):
                    raise ValueError(f"Upstream lookup conflicts with a verified preview key: {row['LOC']} / {key}")
            else:
                attrs = dict(node.attrib, Value=adapt(key[0], value(node)), QudL10nScoped="true")
                if key == (REGION_IDOL_SCOPE, REGION_IDOL_RAW):
                    attrs["QudL10nBindIdentity"] = "true"
                if not key[0]:
                    attrs["QudNativeContextless"] = "true"
                ET.SubElement(root, "string", attrs)
            selected.add(key)

    for node in reviewed_support(inputs):
        key = node.get("Context"), node.get("ID")
        if key not in existing and key not in selected:
            root.append(node)
    for raw, text in (("remember", "记住"), ("recall", "追忆")):
        key = "QudL10n.RightPanelLog.ChronicleWord", raw
        if key not in inputs and key not in existing:
            root.append(ET.Element("string", Context=key[0], ID=raw, Value=text, QudL10nScoped="true"))
    key = REGION_NAME_SCOPE, REGION_WORSHIP
    if key not in existing and key not in selected:
        node = inputs[key]
        root.append(ET.Element("string", dict(node.attrib, Value=adapt(key[0], value(node)), QudL10nScoped="true")))
    root.extend(reflected_armor_entries(by_site, calls, inputs))
    for raw in ("vinewafer sheaf", "一束藤 wafer"):
        ET.SubElement(root, "string", Context=RECIPE_INGREDIENT_SCOPE, ID="Vinewafer Sheaf:" + raw,
                      Value="一叠藤皮薄饼" + MARK, QudL10nScoped="true")
    recipe = inputs["CookingRecipe Name Generator", RECIPE_KEY]
    ET.SubElement(root, "string", Context=RECIPE_SCOPE, ID=RECIPE_KEY,
                  Value=CLEAN.sub("", value(recipe)), QudL10nScoped="true")
    marriage = [(key, node) for key, node in inputs.items() if key[0] in MARRIAGE_TOMBS and "=spouseName=" in key[1]]
    if {key[0] for key, _ in marriage} != MARRIAGE_TOMBS or len(marriage) != 2:
        raise ValueError("The two reviewed marriage inscription templates are missing.")
    for key, node in marriage:
        if key not in existing and key not in selected:
            ET.SubElement(root, "string", dict(node.attrib, Value=adapt(key[0], value(node)), QudL10nScoped="true"))
    for node in dimension_entries(inputs) + historic_entries(inputs) + fixed_recipe_entries(inputs) + annal_item_entries(merged):
        key = node.get("Context"), node.get("ID")
        if key not in existing and key not in selected:
            root.append(node)
    for node in recoiler_entries(inputs, merged):
        key = node.get("Context"), node.get("ID")
        if key in existing or key in selected:
            raise ValueError(f"Recoiler template would shadow another staged entry: {key}")
        root.append(node)
    return ET.tostring(root, encoding="utf-8", xml_declaration=True), len(visited), len(selected)
