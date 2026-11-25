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
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
