"""Stage the reviewed reward lines and the zealot's two display paths."""

from xml.etree import ElementTree as ET

from native_template_catalog import source_index, value
from quest_catalog import CLEAN
from status_notice_catalog import MARK

REWARD = "QudL10n.LOC-001658"
LINES = "SixDayZealot Declamation"
WRAPPER = "SixDayZealot Declamation Wrapper"
FRAME = "The zealot yells {{W|'=speech='}}"
PICK_REWARD = ("QudL10n.LOC-013656", "Choose a reward")
RECEIVE_ITEM = "QudL10n.RightPanelLog.LOC-001683"
RECEIPT = (RECEIVE_ITEM, "You receive =items.andList=!")
PSYCHE = "QudL10n.PsycheReward"
COUNCIL_MENU = "QudL10n.DialogueFaction.FirstCouncil"
COUNCIL = "QudL10n.RightPanelLog.SpindleCouncil"
DYNAMIC_QUEST = "DynamicQuestConversationHelper "
CONVERSATION_FAILURE = "ConversationScript Fail "
PRONOUN_EXCHANGE = "ConversationScript PronounExchange"
WATER_RITUAL_FAILURE = "QudL10n.DialogueFaction.WaterRitual.Begin"
COUNCIL_LINES = {
    "DelegateAddress": (COUNCIL + ".DelegateAddress", "Statement"),
    "Heirloom": (COUNCIL + ".Heirloom", "Statement"),
    "DelegateBetrayed": (COUNCIL + ".DelegateBetrayed", "Statement"),
    "Accuse": (COUNCIL, "Accuse"),
    "React": (COUNCIL, "React"),
}
PSYCHE_JOURNAL = "QudL10n.LOC-002821"
PSYCHE_LINES = {
    "Offer": ("QudL10n.RightPanelLog.PsycheDecision", "Confirm"),
    "Encoded": ("QudL10n.RightPanelLog.LOC-002819", "Encoded"),
    "Vanished": ("QudL10n.RightPanelLog.LOC-002826", "Vanished"),
    "Encoded.Text": (PSYCHE_JOURNAL, "You slew =victimName= and encoded their psyche's psionic bits on the holographic boundary of your own psyche."),
    "Encoded.Mural": (PSYCHE_JOURNAL, "After a climactic battle of wills, =historyName= slew =victimName= and absorbed =possessive= psyche, thickening toward Godhood."),
    "Vanished.Text": (PSYCHE_JOURNAL, "You slew =victimName= and watched their psyche radiate into nothingness."),
    "Vanished.Mural": (PSYCHE_JOURNAL, "After a climactic battle of wills, =historyName= slew =victimName= and watched =possessive= psyche radiate into nothingness."),
    "Ordinary.Text": (PSYCHE_JOURNAL, "You slew =victimName=."),
    "Ordinary.Mural": (PSYCHE_JOURNAL, "After a climactic battle of wills, =historyName= slew =victimName=."),
}
PSYCHE_LINES.update({
    branch + ".Gospel": ("QudL10n.RightPanelLog.PsycheGospel", branch)
    for branch in ("Encoded", "Vanished", "Ordinary")
})
REWARD_KEYS = (
    "In return for your service, you receive:\n",
    "failed energy relay x=count=",
    "fried processing core x=count=",
    "cracked robotics housing x=count=",
)
SPEECH_KEYS = (
    "Make an offering at the Argent Well! Pay homage to your Fathers!",
    "Cast down your artifacts! You are not worthy of their make!",
    "Piety compels you to deliver your sacred relics to the priests in the cathedral! Cleanse them of your filth!",
    "The Machine commands that you exorcise robots and bring their sacred husks here!",
)
REVISED = {
    (REWARD, REWARD_KEYS[0]): "感谢你的帮助，你获得了以下奖励：\n",
    (LINES, SPEECH_KEYS[2]): "虔诚之人当把圣遗物交给大教堂的祭司！洗净你们留在上面的污秽！",
}


def add(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(node.get("Context") or "", node.get("ID")) for node in root.iter("string")}
    inputs = source_index(merged)
    keys = [(REWARD, raw) for raw in REWARD_KEYS] + [(LINES, raw) for raw in SPEECH_KEYS] + [(WRAPPER, FRAME), PICK_REWARD, RECEIPT]
    for context, raw in keys:
        if (context, raw) in existing:
            raise ValueError(f"Duplicate reward or speech entry: {context} / {raw}")
        archived = CLEAN.sub("", value(inputs[context, raw]))
        text = REVISED.get((context, raw), archived)
        if context == WRAPPER or (context, raw) in {PICK_REWARD, RECEIPT}:
            text += MARK
        ET.SubElement(root, "string", Context=context, ID=raw, Value=text, QudL10nScoped="true")
    ET.SubElement(root, "string", Context=RECEIVE_ITEM, ID="Item stack", Value="=name= ×=count=", QudL10nScoped="true")
    for key, source in PSYCHE_LINES.items():
        text = CLEAN.sub("", value(inputs[source])).replace("=victimName|reviewZhReference=", "=target=")
        text = text.replace("=pretenderZh|reviewZhDeferredHistory=", "=pretender|reviewZhDeferredHistory=")
        text = text.replace("=historyName=", "=name=")
        text = text.replace("要以决斗决定=factionName=的权利", "要通过决斗裁定=factionName=的权利")
        text = text.replace("出于怜悯，留下了对方的心灵", "出于怜悯，没有将对方的心灵打散")
        ET.SubElement(root, "string", Context=PSYCHE, ID=key, Value=text + MARK, QudL10nScoped="true")
    menu = {key: CLEAN.sub("", value(node)) for (context, key), node in inputs.items() if context == COUNCIL_MENU}
    if len(menu) != 9:
        raise ValueError(f"Expected nine reviewed council menu entries, got {len(menu)}.")
    for key, text in menu.items():
        ET.SubElement(root, "string", Context=COUNCIL_MENU, ID=key, Value=text + MARK, QudL10nScoped="true")
    for key, source in COUNCIL_LINES.items():
        text = CLEAN.sub("", value(inputs[source])).replace("=address.formalAddressTerm=", "=address=")
        ET.SubElement(root, "string", Context=COUNCIL, ID=key, Value=text + MARK, QudL10nScoped="true")
        if key == "Accuse":
            ET.SubElement(root, "string", Context=COUNCIL, ID="AccuseUnknown",
                          Value=text.replace("后者明明=reason", "=reason") + MARK, QudL10nScoped="true")
    dynamic_quest = [(context, key, node) for (context, key), node in inputs.items() if context.startswith(DYNAMIC_QUEST)]
    if len(dynamic_quest) != 10:
        raise ValueError(f"Expected ten stock quest completion entries, got {len(dynamic_quest)}.")
    for context, key, node in dynamic_quest:
        if key in {"Live and drink.", "My thanks, =pronouns.formalAddressTerm=."}:
            continue  # The dependency already supplies the complete farewell and address.
        reviewed = inputs.get(("QudL10n.DialogueFaction.QuestConversation", key), node)
        text = CLEAN.sub("", value(reviewed))
        ET.SubElement(root, "string", Context=context, ID=key, Value=text + MARK, QudL10nScoped="true")
    failures = [(context, key, node) for (context, key), node in inputs.items() if context.startswith(CONVERSATION_FAILURE)]
    if len(failures) != 12:
        raise ValueError(f"Expected twelve conversation failures, got {len(failures)}.")
    for context, key, node in failures:
        if context == CONVERSATION_FAILURE + "You Are Incapable":
            continue  # Already complete in the Workshop language pack.
        text = CLEAN.sub("", value(node)).replace("=subject.name=", "=subject.name|reviewZhWithoutMark=")
        if context == CONVERSATION_FAILURE + "Frozen":
            text = CLEAN.sub("", value(inputs["QudL10n.DialogueFaction.ConversationFailure", key]))
        ET.SubElement(root, "string", Context=context, ID=key, Value=text + MARK, QudL10nScoped="true")
    exchanges = [(context, key, node) for (context, key), node in inputs.items() if context.startswith(PRONOUN_EXCHANGE)]
    if len(exchanges) != 4:
        raise ValueError(f"Expected four conversation exchange texts, got {len(exchanges)}.")
    for context, key, node in exchanges:
        text = CLEAN.sub("", value(node)).replace("=subject.name=", "=subject.name|reviewZhWithoutMark=")
        text = text.replace("=subject.pronouns=", "=subject.reviewZhConversationPronouns=")
        if context == PRONOUN_EXCHANGE + " Text Prepend":
            text = text.rstrip("\n") + MARK + "\n\n"
        ET.SubElement(root, "string", Context=context, ID=key, Value=text, QudL10nScoped="true")
    for key in ("TooFar", "NeedLiquid"):
        text = CLEAN.sub("", value(inputs["QudL10n.DialogueFaction.WaterRitual", key]))
        ET.SubElement(root, "string", Context=WATER_RITUAL_FAILURE, ID=key, Value=text + MARK, QudL10nScoped="true")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
