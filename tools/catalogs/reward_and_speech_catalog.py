"""Stage the reviewed reward lines and the zealot's two display paths."""

from xml.etree import ElementTree as ET

from .native_template_catalog import source_index, value
from .quest_catalog import CLEAN
from .status_notice_catalog import MARK

REWARD = "QudL10n.LOC-001658"
LINES = "SixDayZealot Declamation"
WRAPPER = "SixDayZealot Declamation Wrapper"
JOPPA_LINES = "Joppa Zealot Yells"
JOPPA_YELL = ("Joppa Zealot Yell", "=subject.Does:yell=, {{W|'=message='}}")
JOPPA_PARTICLE = "QudL10n.DialogueFaction.JoppaDeclaim"
CALL_TO_ARMS = "ScriptCallToArms Result Conversation "
FRAME = "The zealot yells {{W|'=speech='}}"
PICK_REWARD = ("QudL10n.LOC-013656", "Choose a reward")
RESHEPH_APPOINTMENT = "Resheph Gospel (appoints Rebekah)"
RECEIVE_ITEM = "QudL10n.RightPanelLog.LOC-001683"
RECEIPT = (RECEIVE_ITEM, "You receive =items.andList=!")
PSYCHE = "QudL10n.PsycheReward"
COUNCIL_MENU = "QudL10n.DialogueFaction.FirstCouncil"
COUNCIL = "QudL10n.RightPanelLog.SpindleCouncil"
DYNAMIC_QUEST = "DynamicQuestConversationHelper "
CONVERSATION_FAILURE = "ConversationScript Fail "
PRONOUN_EXCHANGE = "ConversationScript PronounExchange"
WATER_RITUAL_FAILURE = "QudL10n.DialogueFaction.WaterRitual.Begin"
WATER_RITUAL = "QudL10n.DialogueFaction.WaterRitual"
WATER_RITUAL_NARRATION = "QudL10n.RightPanelLog.WaterRitual"
WATER_RITUAL_JOURNAL = "QudL10n.QuestJournal.WaterRitual"
WATER_RITUAL_SCOPES = {
    WATER_RITUAL, WATER_RITUAL_JOURNAL, WATER_RITUAL_NARRATION,
    WATER_RITUAL + ".CookingOffer", WATER_RITUAL + ".MutationCategory",
    *(WATER_RITUAL_NARRATION + "." + kind for kind in ("Gift", "Joined", "Circle", "MutationLesson", "MentalMutationMessage", "SkillStory", "Craft", "Hermit")),
}
LIBRARY = "QudL10n.DialogueFaction.LibraryDonation"
LIBRARY_ACTIONS = "QudL10n.DialogueFaction.Actions"
TAKEN_ITEM = ("QudL10n.RightPanelLog.LOC-001687", "Taken")
MISSING_ITEM = (LIBRARY_ACTIONS, "=subject.T= =verb:do= not have =object.an=.")
CANNOT_GIVE_ITEM = (LIBRARY_ACTIONS, "CannotGive")
QUEST_TAGS = (
    "{{W|[Accept Quest - level-based reward]}}",
    "{{W|[Accept Quest]}}",
    "{{W|[Complete Quest Step]}}",
    "{{W|[Complete Quest - level-based reward]}}",
    "{{W|[Complete Quest]}}",
)
HANDOFF_KEYS = (TAKEN_ITEM, MISSING_ITEM, CANNOT_GIVE_ITEM, *((LIBRARY_ACTIONS, key) for key in QUEST_TAGS))
LIBRARY_FIXED = (
    "Choose books to give.",
    "You have no books to give.",
    "You only have books you've marked important. Unmark any you wish to donate.",
    "{{g|[Give Books]}}",
)
LIBRARY_CHRONICLE = "QudL10n.LOC-001665"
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


def water_ritual(root, inputs):
    menu, panel, journal = WATER_RITUAL, WATER_RITUAL_NARRATION, WATER_RITUAL_JOURNAL

    def write(scope, key, text, marked=True):
        text = CLEAN.sub("", text)
        if marked:
            body = text.rstrip("\n")
            text = body + MARK + text[len(body):]
        ET.SubElement(root, "string", Context=scope, ID=key, Value=text, QudL10nScoped="true")

    def reviewed(scope, key):
        return value(inputs[scope, key])

    summary = reviewed(menu, "Summary").replace("|reviewZhReference=", "=").replace("为 {{", "为{{").replace("授予 {{", "授予{{").replace("}} 点", "}}点")
    write(menu, "Summary", summary)
    for key in ("Cost", "NoSecrets", "NoReputation", "Incompatible", "You can't be mutated."):
        write(menu, key, reviewed(menu, key))
    write(menu, "ModOffer", "[{{W|物品改装}}] - {{C|=mod=}}")
    for (scope, key), node in inputs.items():
        if scope in {menu + ".CookingOffer", menu + ".MutationCategory", panel + ".MentalMutationMessage"}:
            write(scope, key, value(node).replace("=subject.name=", "=subject.name|reviewZhWithoutMark="),
                  marked=scope != menu + ".MutationCategory")
    village = reviewed("QudL10n.LOC-010932", "What a savory smell! Teach me to cook the favorite dish of =villageName=.\n")
    write(menu + ".CookingOffer", "Village", village)
    write(panel, "Ritual", reviewed(panel, "Ritual"))
    write(journal, "Shared", reviewed(journal, "Shared"))
    saga = "QudL10n.LOC-001691"
    mural = next(value(node) for (scope, key), node in inputs.items() if scope == saga and key.startswith("In sacred ritual =historyName="))
    gospel = next(value(node) for (scope, key), node in inputs.items() if scope == saga and key.startswith("<spice.elements."))
    write(journal, "Mural", mural)
    write(journal, "Gospel", gospel)
    write(journal, "GospelNoFaction", gospel.replace("，由此加深了与=factionName=的友谊", "，由此加深了彼此的情谊"))
    for loc, sub, source, key in (
        ("001697", "Gift", "Gift", "Gift"), ("001704", "MutationLesson", "Mutation", "Mutation"),
        ("001705", "Joined", "Joined", "Joined"), ("001707", "Circle", "You receive =item.a.name=!", "Received"),
        ("001714", "Craft", "Learned", "Mod"), ("001715", "Craft", "Learned", "Item"),
        ("003261", "Hermit", "You bothered =objectName1= again.", "Bothered"),
    ):
        write(panel + "." + sub, key, reviewed("QudL10n.RightPanelLog.LOC-" + loc, source))
    story = next(value(node) for (scope, _), node in inputs.items() if scope == "QudL10n.RightPanelLog.LOC-001712")
    write(panel + ".SkillStory", "Story", story)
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


def add_speech_and_battle_report(root, inputs):
    existing = {(node.get("Context"), node.get("ID")): node for node in root.iter("string")}

    def stage(context, key, text):
        marked = CLEAN.sub("", text) + MARK
        if (context, key) in existing:
            existing[context, key].set("Value", marked)
        else:
            ET.SubElement(root, "string", Context=context, ID=key, Value=marked, QudL10nScoped="true")

    for (context, key), node in inputs.items():
        if context == JOPPA_LINES:
            stage(context, key, value(node))
        if context == CALL_TO_ARMS + "Start":
            stage(context, key, value(inputs["QudL10n.DialogueFaction.CallToArms", "Start"]))
        if context == CALL_TO_ARMS + "Killed List":
            stage(context, key, value(inputs["QudL10n.DialogueFaction.CallToArms", "Casualties"])
                  .replace("=names=", "=killedList.reviewZhList|reviewZhWithoutMark="))
        if context == CALL_TO_ARMS + "Damage Report":
            stage(context, key, value(node))
    stage(*JOPPA_YELL, value(inputs[JOPPA_PARTICLE, "Yell"]).replace("=speaker=", "=subject.name|reviewZhWithoutMark=")
          .replace("=line=", "=message|reviewZhWithoutMark="))
    stage(JOPPA_PARTICLE, "Particle", value(inputs[JOPPA_PARTICLE, "Particle"]))


def add(catalog, merged):
    root = ET.fromstring(catalog)
    appointment, = (node for node in root.iter("string") if node.get("Context") == RESHEPH_APPOINTMENT)
    appointment.set("Value", CLEAN.sub("", value(appointment)) + MARK)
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
    add_speech_and_battle_report(root, inputs)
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
        if key == "Live and drink.":
            continue  # The bundled language pack already supplies the farewell.
        if key == "My thanks, =pronouns.formalAddressTerm=.":
            text = "多谢，=pronouns.formalAddressTerm=。"
        else:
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
    water_ritual(root, inputs)
    for context, key in HANDOFF_KEYS:
        text = CLEAN.sub("", value(inputs[context, key]))
        ET.SubElement(root, "string", Context=context, ID=key, Value=text + MARK, QudL10nScoped="true")
    for key in (*LIBRARY_FIXED, "BookChoice", "DonationXP"):
        text = CLEAN.sub("", value(inputs[LIBRARY_ACTIONS, key]))
        ET.SubElement(root, "string", Context=LIBRARY, ID=key, Value=text + MARK, QudL10nScoped="true")
    for key in ("Commentary", "CommentaryNoBooks"):
        text = CLEAN.sub("", value(inputs["QudL10n.RightPanelLog.LOC-001670", key])).replace("=books.andList=", "=books=")
        ET.SubElement(root, "string", Context=LIBRARY, ID=key, Value=text + MARK, QudL10nScoped="true")
    for target, prefix in (("Journal", "=librarianName="), ("Mural", "Remember the kindness"), ("Gospel", "At a remote library")):
        resource = next(node for (context, key), node in inputs.items() if context == LIBRARY_CHRONICLE and key.startswith(prefix))
        text = CLEAN.sub("", value(resource)).replace("示巴·哈加迪亚斯", "=librarianName=")
        text = text.replace("=creatureType|reviewZhReference=图书管理员", "图书管理员")
        if target == "Gospel":
            text = text.replace("=librarianName=。", "=librarianName==species=。")
        ET.SubElement(root, "string", Context=LIBRARY, ID=target, Value=text + MARK, QudL10nScoped="true")
    ET.SubElement(root, "string", Context=LIBRARY, ID="Sheba Hagadias", Value="希巴·哈加迪亚斯", QudL10nScoped="true")
    raw_title = "librarian of the Stilt"
    title = CLEAN.sub("", value(inputs["QudL10n.DialogueFaction.Titles", raw_title]))
    ET.SubElement(root, "string", Context=LIBRARY, ID=raw_title, Value=title, QudL10nScoped="true")
    (biography,) = [(key, node) for (context, key), node in inputs.items()
                    if context == "QudL10n.DialogueFaction.Librarian" and key.startswith("In the narthex of the Stilt,")]
    raw, node = biography
    text = CLEAN.sub("", value(node)).replace("示巴·哈加迪亚斯", "希巴·哈加迪亚斯")
    ET.SubElement(root, "string", Context=LIBRARY, ID=raw, Value=text + MARK, QudL10nScoped="true")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
