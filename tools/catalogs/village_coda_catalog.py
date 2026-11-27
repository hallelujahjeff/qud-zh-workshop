"""Stage the village endings, discovery messages and generated structures."""

from xml.etree import ElementTree as ET

from .native_template_catalog import source_index, value
from .quest_catalog import CLEAN
from .status_notice_catalog import MARK

ENDING = "QudL10n.LOC-007969"
DISCOVERY = "QudL10n.RightPanelLog.VillageDiscovery"
STRUCTURES = "HallelujahJeff.QudZh.CodaStructure"
GENERATED_SPEECH = "QudL10n.DialogueFaction.Generated"
WARDEN_SPEECH = GENERATED_SPEECH + ".Warden"
STORY_PROMPT = "QudL10n.LOC-011023"
STORY_PROMPTS = {STORY_PROMPT, *(
    "VillageBase placeStories " + route for route in (
        "crier conversation default", "robot default conversation", "crier conversation prompt", "robot conversation prompt",
    )
)}
STORY_NOTES = {"Journal - Village Notes, " + village for village in ("Joppa", "Kyakukya", "Yd")}
VILLAGE_TRADE_SPEECH = {"Village " + route for route in (
    "apothecary conversation intro low tier", "apothecary conversation intro", "apothecary conversation prompt",
    "tinker conversation intro", "tinker conversation prompt",
)}
VILLAGE_BOOK_SCOPES = {
    "VillageBase generateHistoryBooks book title", "VillageBase generateHistoryBooks book content",
    "VillageBase generatePreacherBooks title", "VillageBase generatePreacherBook book text",
}
VILLAGE_TATTOO = "VillageBase placeStories tattoo"
INSCRIPTION_SCOPES = {"VillageStoryReveal AddStory " + style for style in ("Painting", "Engraving", "Monument", "Holographic")}
CODA_BOOK_SCOPES = {"QudL10n.LOC-011535", "QudL10n.LOC-011536"}
WALL_PLANKS = "{0} of {1} have been cut in a {2} style and bound together with {3} and "
WALL_BONE = "Crack-stuck {0} binds together the stiff and {1} {2} of "
CANVAS = "A leather wrought from the peeled and tanned {0} of {1} was hung in a fashion inspired by {2}."


def add_structures(root, inputs):
    names = {
        "=plantBaseName= hedge": ("011627", "=plantBaseName=篱墙"),
        "compacted =material= of =creatureName=": ("011627", "=creatureName=的=material=压成的墙"),
        "compacted =creatureName= =material=": ("011627", "=creatureName==material=压成的墙"),
        "=species= =skin= tent": ("011626", "=species==skin=帐篷"),
    }
    for original, (loc, _) in names.items():
        if not value(inputs[f"QudL10n.LOC-{loc}", original]):
            raise ValueError(f"Missing reviewed coda structure name: {original}")
    canvas_source = ("A leather wrought from the peeled and tanned =skin= of =creatureReference= "
                     "was hung in a fashion inspired by =inspiration=.")
    canvas = CLEAN.sub("", value(inputs["QudL10n.LOC-011669", canvas_source]))
    for suffix in ("|reviewZhReference|reviewZhWithoutMark", "|reviewZhCodaWord:material", "|reviewZhCanvasInspiration"):
        if suffix not in canvas:
            raise ValueError(f"Missing reviewed canvas placeholder suffix: {suffix}")
        canvas = canvas.replace(suffix, "")

    plank = "=plant=的=material==style=切割成形，"
    templates = {
        **{original: text for original, (_, text) in names.items()},
        CANVAS: canvas,
        WALL_PLANKS + "rope.": plank + "用=tar=与绳子绑在一起。",
        WALL_PLANKS + "{4} of {5} {6}.": plank + "用=tar=和=other=的=fiberMaterial=制成的=fiber=绑在一起。",
        WALL_PLANKS + "the {4} of {5}.": plank + "用=tar=与=other=的=skin=绑在一起。",
        WALL_PLANKS + "{4} {5}.": plank + "用=tar=与=other=的=skin=绑在一起。",
        WALL_BONE + "{3}.": "从=creatureName=身上取下的坚硬=material==style=拼接成墙，缝隙里填着=tar=。",
        WALL_BONE + "several slaughtered {3}.": "几只=creatureName=被宰杀后，取下的坚硬=material==style=拼接成墙，缝隙里填着=tar=。",
    }
    existing = {node.get("ID") for node in root.iter("string") if node.get("Context") == STRUCTURES}
    if existing:
        raise ValueError(f"Duplicate coda structure entries: {sorted(existing)}")
    for original, text in templates.items():
        ET.SubElement(root, "string", Context=STRUCTURES, ID=original, Value=text + MARK, QudL10nScoped="true")
    ET.SubElement(root, "string", Context=STRUCTURES, ID="Style", Value="按「=word=」式样", QudL10nScoped="true")


def add_speech(root, inputs):
    terms = {"恶麦": "苦麦", "补剂": "补药", "刺果": "刺芒", "谦卑派": "苦荞派", "追猎心灵的家伙": "猎心者"}
    lines = {}
    for (scope, raw), node in inputs.items():
        if scope == GENERATED_SPEECH and raw != "TombCultistGreeting":
            text = CLEAN.sub("", value(node))
            for original, reviewed in terms.items():
                text = text.replace(original, reviewed)
            lines[raw] = text
    opener = "I know a lot about the town!"
    lines[opener] = CLEAN.sub("", value(inputs["VillageBase placeStories crier conversation default", opener]))
    entries = {(GENERATED_SPEECH, key): text + MARK for key, text in lines.items()}
    entries.update({(scope, raw): CLEAN.sub("", value(node)) + MARK for (scope, raw), node in inputs.items()
                    if scope in STORY_NOTES | STORY_PROMPTS | {WARDEN_SPEECH}})
    question = entries[STORY_PROMPT, "Tell me about {{=color=|=snippet=}}..."]
    for scope in STORY_PROMPTS:
        if scope.endswith("conversation prompt"):
            entries[scope, "Tell me about {{=mainColor=|=snippet=}}..."] = question.replace("=color=", "=mainColor=")
    for scope, raw in inputs:
        if scope in VILLAGE_TRADE_SPEECH:
            entries[scope, raw] = "~".join(lines[part] + MARK for part in raw.split("~"))
    for (scope, raw), text in sorted(entries.items()):
        ET.SubElement(root, "string", Context=scope, ID=raw, Value=text, QudL10nScoped="true")


def add_books_and_inscriptions(root, inputs):
    entries = {}
    for (scope, raw), node in inputs.items():
        if scope not in VILLAGE_BOOK_SCOPES | INSCRIPTION_SCOPES | {VILLAGE_TATTOO}:
            continue
        text = CLEAN.sub("", value(node)).replace("=villageName=", "=villageName|reviewZhCodaPlace=")
        text = text.replace("=event=", "=event|reviewZhWithoutMark=").replace("=story=", "=story|reviewZhWithoutMark=")
        if scope == "VillageBase generateHistoryBooks book title":
            text = text.replace("=num=", "=num.roman=")
        entries[scope, raw] = text + MARK
    content_scope = "VillageBase generateHistoryBooks book content"
    for layout, scope in (("Volume", content_scope), ("Collection", "VillageBase generatePreacherBook book text")):
        text = next(text for (context, _), text in entries.items() if context == scope)
        entries[content_scope, f"Coda{layout}Preface"] = text.split("\n\n", 1)[0] + MARK + "\n\n"
    volume_title = entries["VillageBase generateHistoryBooks book title", "History of =villageName=, Vol. =num.roman="]
    entries["QudL10n.LOC-011535", "History of =villageName=, Vol. =volumeRoman="] = volume_title.replace("=num.roman=", "=volumeRoman=")
    entries["QudL10n.LOC-011536", "History of =villageName="] = entries["VillageBase generatePreacherBooks title", "History of =villageName="]
    for (scope, raw), text in sorted(entries.items()):
        ET.SubElement(root, "string", Context=scope, ID=raw, Value=text, QudL10nScoped="true")


def add(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(node.get("Context") or "", node.get("ID")) for node in root.iter("string")}
    inputs = source_index(merged)
    endings = {key: node for key, node in inputs.items() if key[0] == ENDING}
    keys = {**endings, **{(DISCOVERY, raw): inputs[DISCOVERY, raw] for raw in ("Abandoned", "Inhabited")}}
    if len(endings) != 5:
        raise ValueError(f"Expected five village endings, found {len(endings)}.")
    for (context, raw), node in sorted(keys.items()):
        if (context, raw) in existing:
            raise ValueError(f"Duplicate village coda entry: {context} / {raw}")
        text = CLEAN.sub("", value(node))
        if context == ENDING:
            text = (text.replace("=event.year.number=", "=event.year|reviewZhCodaYear=")
                    .replace("reviewZhCodaWord:region", "reviewZhCodaTerm")
                    .replace("reviewZhCodaWord:crop", "reviewZhCodaTerm")
                    .replace("=subject.personTerm:reviewZhDescription=", "=subject.personTerm|reviewZhCodaTerm=")
                    .replace("仿佛是个=subject.personTerm|reviewZhCodaTerm=", "看起来像=subject.personTerm|reviewZhCodaTerm=")
                    .replace("=subject.name=", "=subject.name|reviewZhWithoutMark=")
                    .replace("=village.name=", "=village.name|reviewZhCodaPlace=")
                    .replace("并在砂砾门工匠修士的指导下教会=mayor.name=沿肥沃的道路播种",
                             "并在砂砾门工匠修士的指导下，教=mayor.name|reviewZhCodaPlace=在疫病留下的肥沃地带种植"))
        ET.SubElement(root, "string", Context=context, ID=raw, Value=text + MARK, QudL10nScoped="true")
    add_structures(root, inputs)
    add_speech(root, inputs)
    add_books_and_inscriptions(root, inputs)
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
