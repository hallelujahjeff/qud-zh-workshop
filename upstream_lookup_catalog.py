"""Build exact stock lookups and the localized history vocabulary."""

import csv
import hashlib
import json
from pathlib import Path
import re
from xml.etree import ElementTree as ET

from native_template_catalog import source_index, value
from quest_catalog import CLEAN
from status_notice_catalog import MARK


LAYOUT = Path(__file__).with_name("upstream_lookup_layout.csv")
STRATEGY = "upstream_display_lookup"
SPICE_INPUT = "HistorySpice.Review.json"
SPICE_OUTPUT = "historyspice.qudzh.json"
MENTAL_ARMOR_FOOD = "CookingDomainFear_UnitBonusMA Description"
TEMPLATE = re.compile(r"=[@A-Za-z][^=\n]{0,250}=|<(?:spice|entity|history)\.[^>]+>")
PRONOUN = re.compile(r"(=spice\.entity:(subject|object|possessive)Pronoun(?:\|capitalize)?)=")
CHRONICLE_TERMS = {"QudNativeReview Chronicle Color", "QudL10n.RightPanelLog.ChronicleWord"}
GOSSIP_FRAME = "Faction Gossip Two Faction"
TEMPERATURE_REACHED = "TemperatureController EquippedTargetReachedMessage DefaultTemplate"
HISTORY_LEAF = "QudL10n.RightPanelLog.HistoryLeaf"
HISTORY_LEAF_OUTPUTS = {
    "BeyLah Surface Gospel", "BodyPart Cybernetics Install Gospel",
    "CookingDomainDensity_UnitPermanentAV Accomplishment", "CookingDomainSpecial_UnitCrystalTransform muralText",
    "CookingDomainSpecial_UnitSlogTransform gospelText", "HistoricEntity Marry gospel appendix faction friend",
    "HistoricEntity Marry gospel faction friend", "HistoricEntity Marry gospel profession friend",
    "HistoricEvent Abdicate gospel", "HistoricEvent Abdicate tombInscription", "HistoricEvent BattleItem gospel",
    "HistoricEvent BornAsHeir gospel", "HistoricEvent ChariotDrivesOffCliff Gospel", "HistoricEvent ChariotDrivesOffCliff tombInscription",
    "HistoricEvent FakedDeath gospel", "HistoricEvent FoundAsBabe Gospel (faction)",
    "HistoricEvent FoundAsBabe Gospel (profession)", "HistoricEvent FoundAsBabe Gospel (simple)",
    "HistoricEvent InspiringExperience gospel", "HistoricEvent LoseItemAtTavern gospel", "HistoricEvent RampageRegion gospel",
    "HistoricEvent Marry tombInscription", "HistoricEvent Marry tombInscription faction friend",
    "HistoricEvent MeetFaction gospel", "HistoricEvent MeetFaction tombInscription", "HistoricEvent SecretRitual Gospel",
}
HISTORY_INSCRIPTIONS = {
    "HistoricEvent Abdicate tombInscription": 2, "HistoricEvent ChariotDrivesOffCliff tombInscription": 3,
    "HistoricEvent ChariotDriveOffCliff drivenReasonInscription": 2,
    "HistoricEvent ChariotDriveOffCliff drivenReasonInscriptionWithPronoun": 2,
    "HistoricEvent MeetFaction tombInscription": 1,
    "QudHistoryHelpers GenerateSultanYearName": 1, "QudHistoryHelpers GetMaskName": 6,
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
    if context == "BeyLah Surface Gospel":
        text = text.replace("贝拉赫村", "贝拉村")
    if context in {"BeyLah Surface Gospel", "HistoricEvent RampageRegion gospel"}:
        return text.replace("历经整个", "在整个", 1).replace("纵观", "整个", 1)
    if context in {"HistoricEvent Abdicate gospel", "CookingDomainSpecial_UnitCrystalTransform muralText"}:
        return re.sub(r"让摄政者代[他她它]?治理朝政", "交由摄政者代理朝政", text).replace("存在主义的绝望", "存在性的绝望")
    if context == "HistoricEvent ChariotDriveOffCliff drivenReason":
        return text.replace("结成的同伴", "结成的团伙")
    if context.startswith("HistoricEvent ChariotDriveOffCliff drivenReasonInscription"):
        return text.replace("背信弃义的同伴", "背信弃义的团伙")
    if context == "HistoricEvent LoseItemAtTavern gospel":
        return text.replace("赌局里输了出去", "赌局中被输掉了")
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
        text = text.replace("{{g|=villageZeroName=}}。", "{{g|=villageZeroName=}}村。")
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
        text = text.replace("=itemDescriptionNoun=", "=itemDescriptionNoun|reviewZhAnnalNoun=")
    if context == "HistoricEvent LoseItemAtTavern gospel":
        text = text.replace("=itemDescription=", "=itemDescription|reviewZhAnnalAdjective=")
        text = text.replace("=itemType=", "=itemType|reviewZhChronicleWord=")
    if context in {"HistoricEvent UnderWeirdSky Gospel", "HistoricEvent UnderWeirdSky cognomen"}:
        text = text.replace("=elementNoun=", "=elementNoun|reviewZhAnnalNoun=")
        text = text.replace("=elementNoun|randomMeaningfulWord=", "=elementNoun|randomMeaningfulWord|reviewZhAnnalNoun=")
    if context.startswith(("HistoricEntity ", "HistoricEvent ")) and (
        " gospel" in context.lower() or " tombinscription" in context.lower()
    ):
        text = text.replace("=spice.entity:name=", "=spice.entity:name|reviewZhNarratedEntityName=")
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
    return [ET.Element("string", dict(node.attrib, Value=CLEAN.sub("", value(node)), QudL10nScoped="true"))
            for _, node in sorted((selected | move).items())]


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
    for context, count in HISTORY_INSCRIPTIONS.items():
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
                if not key[0]:
                    attrs["QudNativeContextless"] = "true"
                ET.SubElement(root, "string", attrs)
            selected.add(key)

    for node in reviewed_support(inputs):
        key = node.get("Context"), node.get("ID")
        if key not in existing and key not in selected:
            root.append(node)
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
    for node in dimension_entries(inputs) + historic_entries(inputs) + fixed_recipe_entries(inputs):
        key = node.get("Context"), node.get("ID")
        if key not in existing and key not in selected:
            root.append(node)
    for node in recoiler_entries(inputs, merged):
        key = node.get("Context"), node.get("ID")
        if key in existing or key in selected:
            raise ValueError(f"Recoiler template would shadow another staged entry: {key}")
        root.append(node)
    return ET.tostring(root, encoding="utf-8", xml_declaration=True), len(visited), len(selected)
