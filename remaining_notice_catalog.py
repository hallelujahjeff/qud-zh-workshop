"""Stage the remaining reviewed replica, ritual and reward resources."""

from xml.etree import ElementTree as ET

from native_template_catalog import source_index, value
from quest_catalog import CLEAN
from status_notice_catalog import MARK

PREFIX = "QudL10n.RightPanelLog."
RITUAL = {PREFIX + "LOC-001" + suffix for suffix in ("698", "699", "700", "701")}
LEAD = PREFIX + "GossipLeadIn"
BAETYL = PREFIX + "RandomAltarBaetyl"
BAETYL_FRAMES = {
    "RandomAltarBaetyl": "PETTY MORTAL! BRING ME =demand|upper=, AND I SHALL REWARD YOU WITH =reward|upper=.",
    "RandomAltarBaetyl Journal Entry": 'A baetyl demanding "=demand=" and promising "=reward=".',
}
REPLICA = {PREFIX + "EvilTwin.Miniature", PREFIX + "EvilTwin.Shadow"}
CONSUMED = PREFIX + "ConsumedDeath"
TINKERING = PREFIX + "Tinkering"
REPAIR = (
    "You're too confused to do that.", "You can't repair with hostile creatures nearby.",
    "OutOfReach", "OutOfPhase", "NotUnderstood", "CannotRepair", "InsufficientBits", "ConfirmCost",
    "Repaired", "Bits", "RepairProgress", "RepairFailed", "Broken",
)
DISASSEMBLY = "Disassembly"
DISASSEMBLY_ENTRY = "QudL10n.ItemEquipment.Disassembly"
MOD_SCHEMATIC = "QudL10n.ItemEquipment.Crafting.Schematic.Mod."
DISASSEMBLY_CONFIRMATIONS = {
    "OwnedByAnother": "=item=不属于你。确定要拆解吗？",
    "StackOwnedByAnother": "这 =count= 件=item=不属于你。确定要全部拆解吗？",
    "Confirm": "确定要拆解=item=吗？",
    "StackConfirm": "确定要拆解全部 =count= 件=item=吗？",
}
DISASSEMBLY_FRAGMENTS = {
    "Disassembly Item (fragment)", "Disassembly where(fragment)", "Disassembly Item Stack (fragment)",
    "Disassembly Report ItemsList Items (fragment)", "Disassembly Report ItemsList Items Where (fragment)",
    "Disassembly Report Items (fragment)", "Disassembly BitMessage (fragment)",
    "Disassembly BitMessage temporary (fragment)", "Disassembly learned message",
    "Disassembly learn to build ('You may now' fragment)", "Disassembly learn to mod ('You may now' fragment)",
}
RECHARGE = {
    "Tinker Recharge", "Tinker Recharge not recharge", "Thinker Recharge not recharge",
    "Tinker Recharge pick item title",
}
TINKER_ESTABLISHED = {
    ("Disassembly Complete Loading Status", "Finished disassembling."),
    ("Disassembly InterruptBecause", "you can no longer move your extremities"),
    ("Disassembly BitMessage (fragment)", "You receive tinkering bits <=bits.bits=>."),
    ("Disassembly BitMessage temporary (fragment)", "The parts crumble into dust."),
}
TINKER_REVISIONS = {
    ("Disassembly where(fragment)", "=subject.to.its.direction#object="):
        "=object.to.the.direction:reviewZhPlace=",
    ("Disassembly Item (fragment)", "=item.the.name:single="): "=item.name:single|reviewZhWithoutMark=",
    ("Disassembly Loading Status Bar", "Disassembled =done.things:item= of =wanted=..."):
        "已拆解 =done= 件，共 =wanted= 件……",
    ("Tinker Recharge", "You don't have any =bits.bitString= bits, which are required for recharging."):
        "你没有充能所需的 =bits.bitString= 工匠元件。",
    ("Tinker Recharge", "It would take {{C|=needed=}} =bits.bitString= =needed.ifplural:bits:bit= to fully recharge =object.the.name:single=. You have {{C|=available=}}. How many do you want to use?"):
        "为=object.name:single=充满电需要 {{C|=needed=}} 个 =bits.bitString= 工匠元件。你有 {{C|=available=}} 个，要用几个？",
    ("Tinker Recharge", "You have =partial.if:partially =recharged =object.the.name:single=."):
        "你已为=object.name:single==partial.if:充了一部分电。:充满电。=",
    ("Tinker Recharge not recharge", "That isn't an energy cell and does not have a rechargeable capacitor."):
        "这件物品既不是能量电池，也没有可充能的电容器。",
    ("Thinker Recharge not recharge", "=object.The.name= can't be recharged that way."):
        "无法以这种方式为=object.name=充能。",
    ("Tinker Recharge", "You have no items that require charging."): "你没有需要充能的物品。",
    ("Tinker Recharge pick item title", "Select an item to charge."): "选择要充能的物品。",
}
VENDOR_ACTIONS = "QudL10n Vendor Action"
VENDOR_TITLE = ("QudL10n.LOC-013783", "select an action")
TRADE_MOD_FILTER = "QudL10n.ItemEquipment.ModFilter"
ALL_FILTER = ("QudL10n.SystemUI.Filters", "ALL")
VENDOR_RECHARGE = {
    ("XRLUITradeUI Cant Recharge", "=trader.T= =trader.verb:do= not have the skill to recharge items."):
        "=trader.name|reviewZhWithoutMark=不会给物品充能。",
    ("XRLUITradeUI TooPoor For Recharge", "You need {{C|=cost.cardinal=}} =cost.pluralize:dram= of fresh water to charge =object.isplural:one of :==object.indicativeDistal=."):
        "给=object.reviewZhStackChoice:这叠物品中的一件:这件物品=充能需要 {{C|=cost=}} 特拉姆淡水。",
    ("XRLUITradeUI Recharge Cost", "You may recharge =object.isplural:one of :==object.indicativeDistal= for {{C|=cost.cardinal=}} =cost.pluralize:dram= of fresh water."):
        "要花 {{C|=cost=}} 特拉姆淡水，为=object.reviewZhStackChoice:这叠物品中的一件:这件物品=充能吗？",
    ("XRLUITradeUI Fully Charged", "=object.T= =object.verb:are= fully charged!"):
        "=object.name|reviewZhWithoutMark=已经充满电！",
}
TRADE_CATEGORY_UI = {
    ("TradeUI ConsoleUI CategoryName", "[{{y|=category=}}]"): "[{{y|=category|reviewZhTradeCategory=}}]",
    ("TradeLine Category and Collapse", "=collapsed.collapsed= =category="):
        "=collapsed.collapsed= =category|reviewZhTradeCategory=",
    ("TradeScreen sort name a-z", "A-Z"): "按名称",
    ("QudL10n.Trade.Filter", "*All"): "全部物品",
}


def add(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(node.get("Context") or "", node.get("ID")): node for node in root.iter("string")}
    inputs = source_index(merged)
    fragments = {LEAD, BAETYL, BAETYL + ".AttributePoints", BAETYL + ".MutationPoints"}
    scoped = RITUAL | REPLICA | fragments
    entries = {key: CLEAN.sub("", value(inputs[key])) for key in inputs if key[0] in scoped}
    for key in REPAIR:
        text = CLEAN.sub("", value(inputs[TINKERING, key]))
        entries[TINKERING, key] = text.replace("=item|reviewZhReference|reviewZhOwnedReference=", "=item=")
    entries[TINKERING, "EmptyBits"] = "没有工匠元件"
    for key, node in inputs.items():
        context, raw = key
        if context.startswith(MOD_SCHEMATIC):
            fragments.add(context)
        if key not in existing and key not in TINKER_ESTABLISHED and (
            context in RECHARGE or context in {DISASSEMBLY, DISASSEMBLY_ENTRY}
            or context.startswith((DISASSEMBLY + " ", MOD_SCHEMATIC))
        ):
            text = TINKER_REVISIONS.get(key, CLEAN.sub("", value(node)))
            if text != raw or context not in DISASSEMBLY_FRAGMENTS:
                entries[key] = text
    entries.update({(DISASSEMBLY_ENTRY, key): text for key, text in DISASSEMBLY_CONFIRMATIONS.items()})
    vendor_labels = ("Look", "Add to trade", "Identify", "Repair", "Recharge", "Read")
    vendor_keys = [VENDOR_TITLE, ALL_FILTER] + [(VENDOR_ACTIONS, label) for label in vendor_labels]
    entries.update({key: CLEAN.sub("", value(inputs[key])) for key in vendor_keys})
    entries[VENDOR_ACTIONS, "Recharge"] = "充能"
    entries.update({key: CLEAN.sub("", value(node)) for key, node in inputs.items() if key[0] == TRADE_MOD_FILTER})
    entries.update(VENDOR_RECHARGE)
    entries.update(TRADE_CATEGORY_UI)
    fragments.update(DISASSEMBLY_FRAGMENTS)
    swallowed = value(inputs[PREFIX + "SpecialDeath", "Consumed"]).replace("=source=", "=object.name|reviewZhWithoutMark=")
    entries[CONSUMED, "Player"] = swallowed.replace("=victim=", "你")
    entries[CONSUMED, "Dated"] = "=month==reviewZhMonthDay=，" + entries[CONSUMED, "Player"]
    entries[CONSUMED, "Companion"] = "你的同伴" + swallowed.replace("=victim=", "=subject.name|reviewZhWithoutMark=")
    for (context, raw), text in sorted(entries.items()):
        if (context, raw) in existing:
            raise ValueError(f"Duplicate remaining notice: {context} / {raw}")
        ET.SubElement(root, "string", Context=context, ID=raw,
                      Value=text if context in fragments or (context, raw) == (TINKERING, "EmptyBits") else text + MARK,
                      QudL10nScoped="true")
    for context, raw in BAETYL_FRAMES.items():
        node = existing.get((context, raw))
        text = CLEAN.sub("", value(node if node is not None else inputs[context, raw])) + MARK
        if node is None:
            ET.SubElement(root, "string", Context=context, ID=raw, Value=text, QudL10nScoped="true")
        else:
            node.set("Value", text)
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
