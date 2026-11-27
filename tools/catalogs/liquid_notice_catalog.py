"""Stage reviewed liquid and transmutation notices for their display paths."""

from xml.etree import ElementTree as ET

from .native_template_catalog import source_index, value
from .quest_catalog import CLEAN
from .status_notice_catalog import MARK


DRINK = "QudL10n.RightPanelLog.DrinkMessage"
SCALD = "QudNativeReview MessageOnDrink Message"
SLIP = "QudL10n.RightPanelLog.Narrative.slipperyMessage"
LIQUID_DAMAGE = "QudL10n.RightPanelLog.LiquidDamage"
SUNSLAG = "Native Review SunSlagOnDrink GospelText"
SUNSLAG_JOURNAL = "HallelujahJeff.QudZh.SunSlagJournal"
FRENZY = "QudL10n.RightPanelLog.LiquidProximityFrenzy"
TONGUE = "QudL10n.LOC-014510"
GLITCH = "QudL10n.RightPanelLog.WarmStatic"
GLITCH_JOURNAL = GLITCH + ".Journal"
GLITCH_BODY = {"QudL10n.LOC-014402", "QudL10n.LOC-014404"}
GLITCH_LIQUIDS = {"QudL10n.RightPanelLog.LOC-000505", "QudL10n.RightPanelLog.LOC-000506"}
PELLET = "QudNativeReview DesalinationPellet Message"
DROP = "QudL10n.RightPanelLog.LOC-002728"
SALT_ADJECTIVE = "QudL10n.RightPanelLog.Narrative.AltAdjectiveWhenPurityBelow.Alt"
FLUX_WARNING = "QudL10n.RightPanelLog.LOC-003888"
FLUX_TRAVEL = "QudL10n.LOC-003887"
FLUX_POUR = "QudL10n.ItemEquipment.Device.MagneticContainment"
FLUX_TRAVEL_SOURCE = "=beepAction= loudly and =flashVerb= a warning glyph. Do you want to stop travelling?"
CONTACT = {f"QudL10n.RightPanelLog.{part}.Message" for part in (
    "DiseaseOnGoingProne", "PoisonOnGoingProne", "RustOnGoingProne",
)}
SOUP = {f"QudL10n.RightPanelLog.SoupSludgeSpawner.{field}" for field in (
    "SpawnMessage", "StartMessage", "StopMessage",
)}
BOOST = "Brightness burns your mouth and inspirits you.\n\nYour Quickness is permanently increased by {{rules|=boost=}}."
SOURCE_ALIASES = {
    (GLITCH, "=subject.name=一阵闪烁，变成了=object.name=。"): (GLITCH, "=subject.T= =verb:glitch= into =object.an=."),
    (DRINK, "耀眼的光灼烧着你的嘴，也让你精神振奋。\n\n你的迅捷永久提高 {{rules|=boost=}}。"): (DRINK, BOOST),
    (SCALD, "{{G|好烫！}}"): (SCALD, "{{G|IT BURNS!}}"),
    (SCALD, "{{G|灼痛难忍！}}"): (SCALD, "{{G|IT BURNS!}}"),
    (SCALD, "{{K|好烫！}}"): (SCALD, "{{K|It burns!}}"),
    (SCALD, "{{lava|好烫！}}"): (SCALD, "{{lava|IT BURNS!}}"),
    ("QudL10n.RightPanelLog.SoupSludgeSpawner.StartMessage", "原生汤开始与=liquid.name=发生反应=subject.to.the.direction|wrap:（:）=。"): (
        "QudL10n.RightPanelLog.SoupSludgeSpawner.StartMessage", "The primordial soup =subject.to.the.direction= starts reacting with the =liquid.name=."),
    ("QudL10n.RightPanelLog.SoupSludgeSpawner.SpawnMessage", "发生反应的液体凝聚成了=object.name:withTitles=。"): (
        "QudL10n.RightPanelLog.SoupSludgeSpawner.SpawnMessage", "The reacting liquids congeal into =object.a.name:withTitles=."),
}
ACCOMPLISHMENT = "You drank the bright cream of the Palladium Reef and were quickened."
MURAL = "See =player.name= crack apart the bones of poleis and drink their marrow! Be quickened, our Saad, by the civic lifeblood!"
JOURNAL_ENTRIES = {
    (SUNSLAG_JOURNAL, ACCOMPLISHMENT): "你饮下了钯礁的明亮乳脂，变得迅捷。",
    (SUNSLAG_JOURNAL, MURAL): "看哪，=player.name=剖开列邦的骨骼，饮下它们的骨髓！愿城中百姓的鲜血赐予您迅捷，我们的萨阿德！",
    (GLITCH_JOURNAL, "You poured the raw entropy of the universe onto things and caused them to glitch into other things."):
        "你把宇宙的原始熵倒在物件上，使它们异变成了别的东西。",
    (GLITCH_JOURNAL, "你把宇宙的原始熵倒在了物件上，使它们故障成了其他物件。"):
        "你把宇宙的原始熵倒在物件上，使它们异变成了别的东西。",
    (GLITCH_JOURNAL, "You poured the raw entropy of the universe on the ground and caused the space around you to glitch."):
        "你把宇宙的原始熵倒在地上，使周围的空间开始错乱。",
    (GLITCH_JOURNAL, "你把宇宙的原始熵倒在地上，使你周围的空间开始故障。"):
        "你把宇宙的原始熵倒在地上，使周围的空间开始错乱。",
}
LIQUID_PRESENTATION = ("liquid volume - description clause", "liquid volume - description tag",
                       "liquid volume - auto collecting description tag")
PRESERVE_ITEM = "Campfire PreserveItem item "
PRESERVE_MEASURE = ("Campfire PreserveItems default ServingType", "serving")
SEVERED_LIMB = "Body Severed Limb Description"
CONTAINER_STORE = "Container Has Nothing, Confirm Store"
CONTAINER_PROMPTS = {
    CONTAINER_STORE, "Container Not Yours, Confirm Open", "Container Opening Picker Title",
    "Inventory Container Not Owned Confirm Popup", "Inventory Unowned Container Confirm",
}
TONGUE_MESSAGE = "A trio of tongues vegetate from =subject.t's= =bodypart:Face=!"
CONVERT_MESSAGE = "=object.T= =object.verb:react= strangely with =subject.t= and =object.verb:convert= =pronouns.objective= to =volume.drams.of.liquid|strip=."
CONVERT_ALIAS = "=object.T= 与 =subject.t= 发生了奇怪的 =object.verb:反应=，并将 =pronouns.objective= =object.verb:转化= 为 =volume.drams.of.liquid|strip=。"


def add(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(node.get("Context") or "", node.get("ID")): node for node in root.iter("string")}
    inputs = source_index(merged)
    complete = CONTACT | SOUP | GLITCH_LIQUIDS | GLITCH_BODY | {DRINK, SCALD, SLIP, LIQUID_DAMAGE, SUNSLAG, FRENZY, GLITCH, FLUX_WARNING, FLUX_POUR, SALT_ADJECTIVE}
    keys = {key for key in inputs if key[0] in complete}
    keys |= {key for key in inputs if key[0] == PELLET and key[1] not in {CONVERT_MESSAGE, CONVERT_ALIAS}}
    aliases = dict(SOURCE_ALIASES)
    for key in sorted(keys):
        if key[0] in {DRINK, SCALD}:
            alias = key[0], CLEAN.sub("", value(inputs[key]))
            if alias not in inputs and "=" not in alias[1]:
                aliases.setdefault(alias, key)
    keys |= {(TONGUE, TONGUE_MESSAGE), (DROP, "Drop")}
    keys |= aliases.keys() | JOURNAL_ENTRIES.keys()
    keys |= {(context, raw) for context, raw in inputs if context.lower().startswith(LIQUID_PRESENTATION)
             or context.startswith(PRESERVE_ITEM) or context in CONTAINER_PROMPTS | {SEVERED_LIMB}}
    keys.add(PRESERVE_MEASURE)
    if any(not any(key[0] == context for key in keys) for context in complete):
        raise ValueError("Missing reviewed liquid notice scope.")
    for context, raw in sorted(keys):
        key = context, raw
        if (context.lower().startswith(LIQUID_PRESENTATION) or context.startswith(PRESERVE_ITEM)) and key in existing:
            continue
        text = CLEAN.sub("", value(inputs[aliases.get(key, key)])) if key not in JOURNAL_ENTRIES else JOURNAL_ENTRIES[key]
        if context.startswith(PRESERVE_ITEM):
            text = (text.replace("=item.name=", "=item.name|reviewZhWithoutMark=")
                    .replace("=item.name:single=", "=item.name:single|reviewZhWithoutMark=")
                    .replace("=servingName=", "=servingName|reviewZhWithoutMark="))
        if context == SEVERED_LIMB:
            text = text.replace("=subject.name:single:withTitles|strip=", "=subject.name:single:withTitles|strip|reviewZhWithoutMark=")
            text = text.replace("=limb.name:reviewZh=", "=limb.name|reviewZhBodySlot:concise=")
        if context in CONTAINER_PROMPTS:
            text = (text.replace("=object.name|strip=", "=object.name|strip|reviewZhWithoutMark=")
                    .replace("=object.name=", "=object.name|reviewZhWithoutMark=")
                    .replace("=container.name=", "=container.name|reviewZhWithoutMark="))
        if context in {DRINK, SLIP}:
            text = text.replace("=subject.name=", "=subject.name|reviewZhWithoutMark=")
        if context == TONGUE:
            text = "=subject.name|reviewZhWithoutMark=的=bodypart:Face|reviewZhSlot=长出了三条舌头！"
        if key != PRESERVE_MEASURE:
            text += MARK
        if (context, raw) in existing:
            if value(existing[context, raw]) != text:
                raise ValueError(f"Conflicting liquid notice: {context} / {raw}")
            continue
        ET.SubElement(root, "string", Context=context, ID=raw, Value=text, QudL10nScoped="true")
    question = CLEAN.sub("", value(inputs[FLUX_TRAVEL, FLUX_TRAVEL_SOURCE])).rpartition("。")[2]
    ET.SubElement(root, "string", Context=FLUX_TRAVEL, ID="StopTravel", Value="=warning=" + question + MARK, QudL10nScoped="true")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
