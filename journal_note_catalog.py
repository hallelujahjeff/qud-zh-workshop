"""Stage the reviewed observation and map-marker display strings."""

from xml.etree import ElementTree as ET
import re

from native_template_catalog import source_index, value
from quest_catalog import CLEAN
from status_notice_catalog import MARK


OBSERVATION = "QudL10n.RightPanelLog.LOC-000184"
REVEAL = "QudL10n.RightPanelLog.LOC-011414"
CARAVAN = "QudL10n.TMP-G300-030-DROMAD-NOTE"
SPOTTED = "QudL10n.TMP-G300-030-DROMAD-SPOTTED"
CHAVVAH = "ChavvahSystem - Reveal Popup"
SHARE = "JournalMapNote ShareText"
TAB = "QudL10n Journal Tab"
RUMOR = "Gossip and Lore"
CARAVAN_TEXT = "A {{w|dromad}} caravan"
MAQQOM_TEXT = "The Palladium Reef was once called Maqqom Yd, the Place outside Itself."
BRIGHTSHEOL_DREAM = "The shomer Rainwater claims that Brightsheol is the dream of a seraph who lives atop the Spindle."
CLASSIC = "QudL10n.QuestJournal.Journal"
PLACE_RENAMED = "QudL10n.RightPanelLog.LOC-006303"
PLACE_NAMED = "QudL10n.RightPanelLog.LOC-006310"
PLACE_NAME_RECORDS = "QudL10n.LOC-006305"
QUEST_NARRATIVE = "QudNativeReview Quest "
QUEST_NARRATIVE_ELEMENTS = "QudL10n.QuestJournal.Narrative Element Fallback"
FINALIZE_ENTRY = "Journal - Finalize entry text"
SPREAD_STEPS = "QudL10n.LOC-012325"
SPREAD_NOTICE = "QudL10n.RightPanelLog.SpreadKlanq"
SPREAD_STORY = "QudL10n.QuestJournal.SpreadKlanq"
CLASSIC_DISPLAYS = {
    CLASSIC: ("[ {{W|Journal}} ]", "Exit", "Tabs", "Delete", " {{W|del}} - Delete ", "AddDelete", "RenameAction",
              "RenamePlace", "Enter a name for this location.", "Entry text", "Are you sure you want to delete this entry?"),
    PLACE_RENAMED: ("Renamed",),
    PLACE_NAMED: ("Named",),
}
EPITAPH_TEXT = {
    "Rebekahs tombstone engraving", "RecomingPlaque Text",
    "EaterCryptPlaque EmptyText", "TempleDedication Plaque Inscription Text",
}
EPITAPH_BINDINGS = {
    "Rebekahs tombstone name", "Tombstone (part1)", "EaterCryptPlaque familyCognomen", "EaterCryptPlaque part1",
    "EaterCryptPlaque part2", "EaterCryptPlaque part3", "EaterCryptPlaque finalize", "EaterCryptPlaque finalize (empty)",
}


def add(catalog, merged):
    root = ET.fromstring(catalog)
    current = {(node.get("Context") or "", node.get("ID")): node for node in root.iter("string")}
    source = source_index(merged)

    def write(context, key, text):
        node = current.get((context, key))
        if node is not None:
            if value(node) != text:
                raise ValueError(f"Conflicting journal display text: {context} / {key}")
            return
        ET.SubElement(root, "string", Context=context, ID=key, Value=text, QudL10nScoped="true")

    def reviewed(scope, key):
        return CLEAN.sub("", value(source[scope, key]))

    reviewed_species = reviewed("", "a {{w|dromad}} caravan").split("{{w|", 1)[1].split("}}", 1)[0]
    write(CARAVAN, CARAVAN_TEXT, reviewed(CARAVAN, CARAVAN_TEXT).replace("单峰商旅", reviewed_species))
    spotted = "You spot a {{w|dromad}} caravan."
    write(SPOTTED, spotted, reviewed(SPOTTED, spotted).replace("单峰商旅", reviewed_species) + MARK)
    write(OBSERVATION, MAQQOM_TEXT, reviewed(OBSERVATION, MAQQOM_TEXT))
    write("Journal - Observations", BRIGHTSHEOL_DREAM, reviewed("QudL10n.QuestJournal.SavedObservation", BRIGHTSHEOL_DREAM) + MARK)
    write(FINALIZE_ENTRY, "=text|capitalize=", reviewed(FINALIZE_ENTRY, "=text|capitalize="))
    for key, text in (("weddingConditions", "在众人的祝福中"), ("adjectives", "过人"), ("practices", "举行仪式")):
        write(QUEST_NARRATIVE_ELEMENTS, key, text)
    for scope, key in source:
        if scope.startswith(QUEST_NARRATIVE):
            text = reviewed(scope, key).replace("贝拉赫", "贝拉")
            if scope == QUEST_NARRATIVE + "Gospel Kith and Kin":
                text = text.replace("=historyName=", "=name=").replace(
                    "=quality=", "=spice:nativeTemplateReview.elements.entity@elements[random].adjectives.!random=")
            text = re.sub(r"=spice:nativeTemplateReview\.elements\.entity@elements\[random\]\.([a-zA-Z]+)\.!random=",
                          r"=spice.reviewZhQuestElement:\1=", text)
            write(scope, key, text + MARK)
        elif scope.startswith("KithAndKinGameState"):
            original = reviewed(scope, key)
            text = original.replace("贝拉赫", "贝拉").replace("凯塞金德", "凯塞欣德").replace("贝拉城外", "贝拉以外")
            trimmed = text.rstrip()
            write(scope, key, trimmed + MARK + text[len(trimmed):] if text != original else text)
        elif scope in {SPREAD_STEPS, SPREAD_NOTICE, SPREAD_STORY}:
            text = reviewed(scope, key)
            if scope == SPREAD_STORY:
                text = text.replace("=historyName=", "=name=")
            if scope == SPREAD_STEPS and "=depth=" in text:
                text = "在地下至少 =depth= 层的位置喷洒克兰克孢子。"
            write(scope, key, text.rstrip() + MARK + text[len(text.rstrip()):])
    for label in ("Locations", RUMOR, "Chronology", "General Notes", "Recipes"):
        write(TAB, label, reviewed(TAB, label))
    for scope, raw in ((REVEAL, "Observation"), (CHAVVAH, "You discover =note.text|initLowerIfArticle=!"),
                       (SHARE, "The location of =note.text|lowerArticles=")):
        write(scope, raw, reviewed(scope, raw) + MARK)
    for scope, keys in CLASSIC_DISPLAYS.items():
        for key in keys:
            text = reviewed(scope, key)
            trimmed = text.rstrip()
            write(scope, key, trimmed + MARK + text[len(trimmed):])
    for scope, key in source:
        if scope in EPITAPH_BINDINGS or scope.startswith("Tombstone (part3) "):
            text = reviewed(scope, key)
            if scope.startswith("EaterCryptPlaque finalize"):
                text = text.replace("|eaterPlaque", "|reviewZhInscriptionLines|eaterPlaque")
            write(scope, key, text)
        elif scope in EPITAPH_TEXT:
            text = reviewed(scope, key)
            if scope == "RecomingPlaque Text":
                text = reviewed("QudL10n.HistoricalText.RecomingPlaque", key)
            elif scope == "EaterCryptPlaque EmptyText":
                text = "〈匾上没有铭文。〉"
            write(scope, key, text + MARK)
    write("Tombstone Engraving", "=part1=\n\n=part2=\n\n=part3=", "=part1=\n\n=part2=\n\n=part3=" + MARK)
    write("EaterCryptPlaque engraving", "=part1=\n\n=part2=\n\n=part3=", "=part1=\n\n=part2=\n\n=part3=" + MARK)
    write("Tombstone (part2)", "=name=", "=name|reviewZhCodaPlace=")
    write("IPlaquePart Inscription", "=baseInscription|varyPlaque#wordWrap#cornerColor#edgeColor#darkColor=",
          "=baseInscription|reviewZhInscriptionLines#wordWrap|varyPlaque#wordWrap#cornerColor#edgeColor#darkColor=")
    names = [key for scope, key in source if scope == PLACE_NAME_RECORDS]
    if len(names) != 5:
        raise ValueError(f"Expected five chronicle templates for naming a location, found {len(names)}.")
    for key in names:
        write(PLACE_NAME_RECORDS, key, reviewed(PLACE_NAME_RECORDS, key) + MARK)
    write(PLACE_NAME_RECORDS, "an unnamed place", "一处无名之地" + MARK)
    write(PLACE_NAME_RECORDS, "Outskirts", "=place=郊外" + MARK)
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
