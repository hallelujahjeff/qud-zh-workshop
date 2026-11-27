"""Select the verified title rows, cookbook frames and clue terms for generated book display."""

import hashlib
import json
import re
from xml.etree import ElementTree as ET

from .native_template_catalog import source_index, value
from .quest_catalog import CLEAN
from .status_notice_catalog import MARK


SCOPE = "HallelujahJeff.QudZh.MarkovTitle"
FOCAL = {"Cookbook Focus Name", "Cookbook Focus Name, not preserve or liquid"}
DECORATIONS = "QudNativeReview Markov title display"
CLUES = "QudL10n Markov Isner complete clue"
DIRECTIONS = "QudL10n Markov Isner direction"
LANDMARKS = "QudL10n Markov Isner landmark"
NAMES = "QudL10n Markov fixed world name"
READING = {
    "MarkovBook Popup Legible Excerpt", "MarkovBook Accomplishment text",
    "MarkovBook Accomplishment mural text", "MarkovBook Accomplishment gospel text",
}
NOTES = {"MarkovBook Long Book, Prefix Author's Note", "MarkovBook Long Book, Prefix Editor's Note"}
VOICES = "HallelujahJeff.QudZh.MarkovVoice"
INCANTATION_MODIFIER = "HallelujahJeff.QudZh.Incantation Modifier"
INGREDIENT_DESCRIPTION = "QudL10n.ItemEquipment.Crafting.SavedIngredient"
INGREDIENT_TERMS = INGREDIENT_DESCRIPTION + ".Term"
INGREDIENT_SOURCE = INGREDIENT_DESCRIPTION + ".Source"
INGREDIENT_SERVINGS = "PreparedCookingIngredient DisplayName Tag Serving Count"
INGREDIENT_STACK = "PreparedCookingIngredient Stacker Display"
SPEECH = {
    "Conversation Birds.Start.Text": ("MARKOVSENTENCE:reviewZh|corvid|reviewZhMarkov", "reviewZhMarkov:corvid"),
    "Conversation WaterBirds.Start.Text": ("MARKOVSENTENCE:reviewZh|waterbird|reviewZhMarkov", "reviewZhMarkov:waterbird"),
    "Conversation Euclid.Start.Text": ("MARKOVPARAGRAPH:reviewZh|reviewZhMarkov", "reviewZhMarkov:paragraph"),
    "Conversation TextPax.Start.Text": ("MARKOVSENTENCE:reviewZh|reviewZhMarkov", "reviewZhMarkov"),
}


def add(catalog, spice, merged, stock_data):
    root = ET.fromstring(catalog)
    current = {(node.get("Context"), node.get("ID")): node for node in root.iter("string")}
    inputs = source_index(merged)

    def write(context, id_, text, **attributes):
        if (context, id_) in current:
            raise ValueError(f"Duplicate generated book resource: {context} / {id_}")
        current[context, id_] = ET.SubElement(root, "string", Context=context, ID=id_, Value=text, QudL10nScoped="true", **attributes)

    def setting(key, text):
        write(SCOPE, SCOPE + ":" + key, str(text))

    ingredient_prefix = "ProceduralCookingIngredient_"
    stock_ingredients = ET.parse(stock_data / "ObjectBlueprints" / "Data.xml").getroot()
    stock_terms = {
        item.get("Name").removeprefix(ingredient_prefix): tag.get("Value")
        for item in stock_ingredients.findall("object")
        if item.get("Name", "").startswith(ingredient_prefix) and (tag := item.find('tag[@Name="Description"]')) is not None
    }
    if stock_terms.keys() != {key for scope, key in inputs if scope == INGREDIENT_TERMS}:
        raise ValueError("Prepared ingredient domain identifiers do not match the stock blueprint data.")
    for key, raw in stock_terms.items():
        write(INGREDIENT_SOURCE, key, raw, **({"QudL10nBindIdentity": "true"} if key == raw else {}))
        write(INGREDIENT_TERMS, key, CLEAN.sub("", value(inputs[INGREDIENT_TERMS, key])))
    write(INGREDIENT_DESCRIPTION, "SavedEffects", CLEAN.sub("", value(inputs[INGREDIENT_DESCRIPTION, "SavedEffects"])) + MARK)
    write(INGREDIENT_DESCRIPTION, "EmptyEffects", "可作为烹饪用料。" + MARK)
    servings = "[=charges|color:C= cooking =charges.pluralize:serving=]"
    write(INGREDIENT_SERVINGS, servings, CLEAN.sub("", value(inputs[INGREDIENT_SERVINGS, servings])) + MARK)
    write(INGREDIENT_STACK, "[=servings|color:C= =servings.pluralize:serving=] =times.x.multiple=",
          "[=servings|color:C= 份]=times.x.multiple|before: =" + MARK)

    manifest = json.loads((merged / "merge-manifest.json").read_text(encoding="utf-8-sig"))
    source, = (entry for entry in manifest["runtime_json_resources"] if entry["file"].startswith("qudl10n.markov.zh."))
    payload = (merged / "mod-data" / source["file"]).read_bytes()
    if hashlib.sha256(payload).hexdigest() != source["sha256"]:
        raise ValueError("The reviewed title corpus does not match the merge receipt.")
    asset = json.loads(payload)
    fingerprint = hashlib.sha256((stock_data / "LibraryCorpus.json").read_bytes().removeprefix(b"\xef\xbb\xbf")).hexdigest()
    graph = asset["Title"]
    rows = graph["Rows"]
    if (asset["SchemaVersion"] != 1 or asset["Locale"] != "zh" or asset["SourceDigest"] != fingerprint
            or graph["Order"] != 2 or graph["MaxSteps"] < 2 or len(rows) != 48
            or any(len(row) != 2 or not all(row) for row in rows) or len({row[0] for row in rows}) != len(rows)
            or graph["Plain"] != "[[body]]" or graph["WithNames"] != "[[names]]·[[body]]"
            or graph["WithClues"] != "[[body]]（[[clues]]）" or graph["WithBoth"] != "[[names]]·[[body]]（[[clues]]）"
            or graph["NamesSeparator"] != "、"):
        raise ValueError("The reviewed title graph no longer has one complete path for each first-token choice.")
    setting("SourceDigest", fingerprint)
    setting("Revision", asset["Revision"])
    setting("Rows", len(rows))
    for index, row in enumerate(rows):
        setting(f"Row:{index}", graph["Separator"].join(row))

    sentence = asset["Sentence"]
    rows = sentence["Rows"]
    if (sentence["Order"] != 2 or not 1 <= sentence["MaxSteps"] <= 256 or len(rows) != 189
            or any(not row or len(row) > sentence["MaxSteps"] or any(not token or "|" in token for token in row)
                   for row in rows)
            or sentence["Separator"] != "" or sentence["NamesSeparator"] != "、" or sentence["CluesSeparator"] != "\n"
            or sentence["Plain"] != "[[body]]" or sentence["WithNames"] != "（[[names]]）[[body]]"
            or sentence["WithClues"] != "[[body]]\n[[clues]]" or sentence["WithBoth"] != "（[[names]]）[[body]]\n[[clues]]"):
        raise ValueError("Unexpected reviewed Markov sentence corpus.")
    setting("SentenceRows", len(rows))
    setting("SentenceSteps", sentence["MaxSteps"])
    for index, row in enumerate(rows):
        setting(f"Sentence:{index}", "|".join(row))

    grouped = {
        scope: sorted((id_, CLEAN.sub("", value(node))) for (ctx, id_), node in inputs.items() if ctx == scope)
        for scope in FOCAL | READING | NOTES | {DECORATIONS, CLUES, DIRECTIONS, LANDMARKS, NAMES}
    }
    if ({key: len(data) for key, data in grouped.items()}
            != {**dict.fromkeys(FOCAL | READING | NOTES | {NAMES}, 1),
                DECORATIONS: 3, CLUES: 84, DIRECTIONS: 4, LANDMARKS: 10}):
        raise ValueError("Some reviewed cookbook title resources are missing.")
    for context, entries in sorted(grouped.items()):
        for index, (id_, text) in enumerate(entries):
            if context in FOCAL:
                text = "《" + text + "》" + MARK
            elif context in READING:
                if (context, id_) in current:
                    node = current[context, id_]
                    if value(node) != text:
                        raise ValueError(f"Existing Markov reading text diverges from the verified source: {context}")
                    node.set("Value", text + MARK)
                    continue
                text += MARK
            elif context == CLUES:
                setting(f"Clue:{index}", id_)
                text = text.replace(".replace:=", "=").replace("法尔桑", "帕拉桑")
            write(context, id_, text)
    setting("Clues", len(grouped[CLUES]))
    setting("Landmarks", "|".join(key for key, _ in grouped[LANDMARKS]))

    spices = json.loads(spice)
    review = spices["spice"]["nativeTemplateReview"]
    stock_spice = (stock_data / "HistorySpice.jsonc").read_text(encoding="utf-8-sig")
    for voice in ("corvid", "waterbird"):
        match = re.search(rf'"{voice}"\s*:\s*(?=\[)', stock_spice)
        if match is None:
            raise ValueError(f"Missing stock Markov voice: {voice}")
        original, _ = json.JSONDecoder().raw_decode(stock_spice, match.end())
        localized = review["textFilters"][voice]
        if len(original) != len(localized):
            raise ValueError(f"Markov voice list changed length: {voice}")
        sounds = {}
        for raw, text in zip(original, localized):
            if sounds.setdefault(raw, text) != text:
                raise ValueError(f"Markov voice has conflicting translations: {raw}")
        for raw, text in sounds.items():
            write(VOICES, raw, text)
    for context, (source, alias) in SPEECH.items():
        (key,) = [key for key in inputs if key[0] == context]
        text = CLEAN.sub("", value(inputs[key]))
        if text.count(f"={source}=") != 1:
            raise ValueError(f"Unexpected reviewed Markov dialogue: {context}")
        write(*key, text.replace(f"={source}=", f"={alias}=") + MARK)
    for condition, prefix in (("Aflame", "While on fire, "), ("Frozen", "While frozen solid, ")):
        raw = prefix + "=text|initLower="
        reviewed = CLEAN.sub("", value(inputs["JournalAPI Accomplishment Modifier " + condition, raw]))
        if not reviewed.endswith("=text="):
            raise ValueError(f"Unexpected incantation modifier: {condition}")
        write(INCANTATION_MODIFIER, prefix, reviewed.removesuffix("=text="))
    lovesick = "=spice:lovesick.!random="
    write(INCANTATION_MODIFIER, lovesick, CLEAN.sub("", value(inputs["JournalAPI Accomplishment Modifier Lovesick", lovesick])))

    cooking = review["cooking"]
    focal = cooking["cookbooks"]["focalName"]
    if len(focal) != 8 or sum("=MARKOVTITLE:reviewZh=" in row for row in focal) != 3:
        raise ValueError("Unexpected reviewed focal cookbook branches.")
    cooking["cookbooks"]["focalName"] = [row.replace("=focus=", "=focus|reviewZhCookbookFocus=") for row in focal]
    ingredients = cooking["terrain"]["General"]["aInedible"]
    if sum("=bookName=" in row for row in ingredients) != 1:
        raise ValueError("Unexpected reviewed book ingredient wrapper.")
    cooking["terrain"]["General"]["aInedible"] = [
        row.replace("=bookName=", "=bookName|reviewZhMealBook=") for row in ingredients
    ]
    return (ET.tostring(root, encoding="utf-8", xml_declaration=True),
            (json.dumps(spices, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8"))
