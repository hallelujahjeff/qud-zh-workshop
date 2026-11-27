"""Stage creature notices at their original notification and description paths."""

from xml.etree import ElementTree as ET

from .native_template_catalog import merged_xml, source_index, value
from .quest_catalog import CLEAN
from .status_notice_catalog import MARK

PREFIX = "QudL10n.RightPanelLog."
SLUDGE_CHRONICLE = "QudL10n.LOC-002985"
BELCH = {PREFIX + "LOC-005860", PREFIX + "Narrative.Belcher.BelchVerb", PREFIX + "Narrative.Belcher.BelchPreposition"}
FIELDS = {PREFIX + name for name in ("Consumer", "LootOnStep", "Nest.SpawnMessage", "Nest.CollapseMessage", "Scene.SpawnVessel", "Scene.FirstSeen",
                                    "Explores", "Fetches", "ChatSource", "ChatLine", "Pet")}
EITHER_OR_SCOPES = {PREFIX + f"LOC-{loc:06d}" for loc in range(4493, 4506)}
SERMON = PREFIX + "Sermon"
SCAVENGING = PREFIX + "Scavenging"
MAGNETIC_PULSE = PREFIX + "MagneticPulse"
EXTRADIMENSIONAL_LOOT = PREFIX + "LOC-004604"
PET_FAILURE = PREFIX + "PetFailure"
DEMEANOR = "QudL10n.Character.Demeanor"
TWIN_INSPECTION = "QudL10n.CombatDamage.TwinInspection"
CONSTRUCTION_UNIT = "QudL10n.QuestJournal.ConstructionUnit"
CURIO = {
    "SummoningCurio RulesPostfix ShortDescription": ("Rules", "Fabricates one =creature.displayNameOnlyDirect|strip=, cognitively altered to like you."),
    "SummoningCurio TargetPicker Label": ("Target", "Fabricate =creature.displayNameOnlyDirect|strip="),
    "SummoningCurio ActivateCurio Popup": ("Summoned", "You activate the curio and toss it on the ground. It erupts into a throng of tiny polygons, which amalgamate into a fully formed =creature.displayNameOnlyDirect|strip=."),
}
GLOAMING = {
    PREFIX + "LOC-004487": ("Statement",),
    PREFIX + "LOC-004488": ("MapNote", "OtherNote"),
    PREFIX + "LOC-004489": ("Statement",),
    PREFIX + "LOC-004490": ("Statement",),
}
RUNTIME_FIELDS = (FIELDS - {PREFIX + "Nest.SpawnMessage", PREFIX + "Nest.CollapseMessage"}) | {
    PREFIX + "LOC-002991", "QudL10n.LOC-002985.ordinary", SLUDGE_CHRONICLE, SERMON, SCAVENGING, MAGNETIC_PULSE,
    PET_FAILURE, DEMEANOR, EXTRADIMENSIONAL_LOOT, TWIN_INSPECTION, CONSTRUCTION_UNIT, *CURIO, *GLOAMING, *EITHER_OR_SCOPES,
}
SERMON_DEFAULTS = {
    "Say": ("QudL10n.LOC-011806", "=speaker.T= =speaker.verb:say= {{W|'=line='}}"),
    "Yell": ("QudL10n.LOC-011814", "=speaker.T= =speaker.verb:yell= {{W|'=line='}}"),
    "You hear inaudible mumbling.": ("QudL10n.LOC-011814", "You hear inaudible mumbling."),
}
TEMPERATURES = {
    "CryoZone Start Message": "The air =subject.generalDirectionIfAny= bursts into a field of frigid mist!",
    "CryoZone Stop Message": "The frigid mist =subject.generalDirectionIfAny= dissipates.",
    "PyroZone Start Message": "The air =subject.generalDirectionIfAny= starts to shimmer with heat!",
    "PyroZone Stop Message": "The air =subject.generalDirectionIfAny= ceases shimmering with heat.",
}
PET_LOOKS = "=subject.T= =verb:stare= at =object.t= blankly."
PET_LOOKS_LOADED = "=subject.name=呆呆地望着=object.name=。"
SHEKHINAH = ("[Shekhinah turns toward you, His arms wide.]", "［舍金纳转向你，双臂张开。］")
PET_RESPONSES = {
    "BaseAnimal": ("growl= softly.", "低吼= 低吼了一声。"),
    "BaseBird": ("chirp=.", "鸣叫= 了一声。"),
    "BaseCat": ("meow=.", "喵叫= 了一声。"),
    "BaseClam": ("shloop=.", "唰唰作响= 了一声。"),
    "BaseCrab": ("croak=.", "呱叫= 。"),
    "BaseDog": ("bark=.", "吠叫= 了一声。"),
    "BaseFish": ("gurgle=.", "咕噜= 了一声。"),
    "BaseInsect": ("buzz=.", "嗡鸣= 了一声。"),
    "BaseOoze": ("spurt=.", "喷涌= 了一下。"),
    "BaseReptile": ("hiss=.", "嘶嘶作响= 了一声。"),
    "BaseUrchin": ("undulate=.", "起伏波动= 了一下。"),
    "BaseWorm": ("slither=.", "滑行= 了一下。"),
    "Robot": ("beep= and =verb:boop=.", "哔哔作响= 又 =verb:嘟嘟作响= 。"),
    "BaseApe": ("gibber=.", "叽咕乱语= 了一串胡话。"),
    "BasePlant": ("sway= gently.", "摇摆= 轻轻摇曳。"),
    "BaseFungus": ("squish=.", "挤压作响=。"),
    "Sheyd": ("chirr=.", "唧唧作声=。"),
}


def add_pet_responses(entries, merged):
    scope = PREFIX + "Pet"
    reviewed = {node.get("Name"): node.find("tag[@Name='PetResponse']").get("Value")
                for node in merged_xml(merged, "Objects.xml", "objects").iter("object")
                if node.get("Name") in PET_RESPONSES}
    for name, variants in PET_RESPONSES.items():
        text = CLEAN.sub("", reviewed[name]).replace("=subject.name=", "=subject.name|reviewZhWithoutMark=")
        for tail in variants:
            entries[scope, "=subject.T= =verb:" + tail] = text
    for raw in (PET_LOOKS, PET_LOOKS_LOADED, "=subject.T= =verb:凝视= 呆然望向 =object.t= 。"):
        entries[scope, raw] = "=subject.name|reviewZhWithoutMark=呆呆地望着=object.name|reviewZhPetTarget=。"
    for key in ("{{emote|*xxxff*}}", "{{emote|*克嘶夫*}}"):
        entries[scope, key] = entries[scope, key].replace("=pet=", "=subject.name|reviewZhWithoutMark=")
    for key in ("Action", "You lack the means to do that."):
        del entries[scope, key]


ARCHIVED_INTERACTIONS = {"QudL10n.LOC-" + loc: count for loc, count in (
    ("012073", 1), ("012273", 3), ("013748", 1), ("014658", 2), ("014667", 1),
)}


def add(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(node.get("Context") or "", node.get("ID")): node for node in root.iter("string")}
    inputs = source_index(merged)
    entries = {key: CLEAN.sub("", value(node)) for key, node in inputs.items() if key[0] in FIELDS}
    if {key[0] for key in entries} != FIELDS:
        raise ValueError("Missing reviewed creature message scope.")
    entries.update({key: CLEAN.sub("", value(node)) for key, node in inputs.items()
                    if key[0] in {TWIN_INSPECTION, CONSTRUCTION_UNIT} | BELCH})
    entries[TWIN_INSPECTION, "It's refracted you."] = "那是你的折射分身。"
    for scope, count in ARCHIVED_INTERACTIONS.items():
        resources = {key: CLEAN.sub("", value(node)) for key, node in inputs.items() if key[0] == scope}
        if len(resources) != count:
            raise ValueError(f"The archived display inventory changed for {scope}.")
        for key, text in resources.items():
            entries[key] = text.replace("=target.exactDefiniteName|reviewZhReference=", "=target|reviewZhReference=").replace(" 枚电池", "枚电池")
    for context, (key, raw) in CURIO.items():
        text = CLEAN.sub("", value(inputs["QudL10n.ItemEquipment.GeneratedName.SummoningCurio", key]))
        frame = text.replace("=creature=", "=creature.basename:asIfKnown|strip|reviewZhWithoutMark=")
        if (context, raw) in existing:
            existing[context, raw].set("Value", frame + MARK)
        else:
            entries[context, raw] = frame
    for context, key in ((PREFIX + "LOC-002991", "Catalyzed"),
                         ("QudL10n.LOC-002985.ordinary", "The =liquidName= catalyzes =oldName= into =newReference=.")):
        entries[context, key] = CLEAN.sub("", value(inputs[context, key])).replace("|reviewZhReference|reviewZhWithoutMark", "")
        entries[context, key] = entries[context, key].replace("|reviewZhWithoutMark", "")
    for key, text in {
        "Text": "你目睹了一只由=components=种液体组成的软泥怪形成，这一幕极为罕见。",
        "Mural": "=historyName=有幸目睹了一只由=components=种液体组成的软泥怪形成。",
        "Gospel": "在=landmark=深处，=historyName=偶遇一只正在举行秘密仪式的浓汤软泥。软泥见=player=有着=quality|reviewZhDeferredHistory=，便向其传授了化作=components=组分形态的秘诀。",
    }.items():
        entries[SLUDGE_CHRONICLE, key] = text
    for key in ("You lack a liquid to spit!", "That is out of range! (8 squares)"):
        entries[PREFIX + "LiquidSpitter", key] = CLEAN.sub("", value(inputs[PREFIX + "LiquidSpitter", key]))
    entries[PREFIX + "LiquidSpitter", "Spit"] = "喷吐"
    for context, raw in TEMPERATURES.items():
        text = value(inputs[PREFIX + "ZoneTemperature", raw])
        entries[context, raw] = text.replace("=place=", "=subject.to.the.direction:reviewZhPlace:general|after::此处=")
    latch = CLEAN.sub("", value(inputs[PREFIX + "LatchesOn", "Latched"]))
    latch_key = ("LatchesOn WeaponHit Grab", "=subject.Does:latch= onto =object.the.name=!")
    if latch_key in existing:
        existing[latch_key].set("Value", latch + MARK)
    else:
        entries[latch_key] = latch
    add_pet_responses(entries, merged)
    for scope, key in (("QudL10n.ItemEquipment.Interaction.Pet", "You cannot do that."),
                       (PREFIX + "Pet", "You lack the means to do that.")):
        entries[PET_FAILURE, key] = CLEAN.sub("", value(inputs[scope, key]))
    entries[PET_FAILURE, "Shy"] = "=pet=躲开了=actor=。"
    for scope, keys in GLOAMING.items():
        for key in keys:
            entries[scope, key] = CLEAN.sub("", value(inputs[scope, key]))
    for (context, key), node in inputs.items():
        if context == DEMEANOR:
            entries[context, key] = CLEAN.sub("", value(node))
    entries[DEMEANOR, "Fighting"] = "\n正在与{{r|=target=}}交战。"
    either_or = {context: CLEAN.sub("", value(node)) for (context, key), node in inputs.items()
                 if context in EITHER_OR_SCOPES}
    if set(either_or) != EITHER_OR_SCOPES:
        raise ValueError("Missing reviewed Either/Or pet notices.")
    for context, text in either_or.items():
        entries[context, "Statement"] = text.replace("=objectName1=", "=pet=").replace("=objects.andList=", "=objects=")
    for key in ("Sermon", "Particle"):
        entries[SERMON, key] = CLEAN.sub("", value(inputs[SERMON, key]))
    for key, source in SERMON_DEFAULTS.items():
        entries[SERMON, key] = CLEAN.sub("", value(inputs[source]))
    for key in ("Empty", "Found", "LocationNote", "OtherNote", "Seen", "Unseen"):
        entries[SCAVENGING, key] = CLEAN.sub("", value(inputs[SCAVENGING, key]))
    drop = (EXTRADIMENSIONAL_LOOT, "Materialized")
    entries[drop] = CLEAN.sub("", value(inputs[drop]))
    for key in ("Cause", "Ripped", "VisiblePull", "HiddenPull"):
        entries[MAGNETIC_PULSE, key] = CLEAN.sub("", value(inputs[MAGNETIC_PULSE, key]))
    for key, loc, original_key in (("CompanionCause", "014359", "Cause"), ("CompanionRipped", "005944", "Statement")):
        entries[MAGNETIC_PULSE, key] = CLEAN.sub("", value(inputs[PREFIX + "LOC-" + loc, original_key]))
    for key in ("Direct", "Direction"):
        del entries[PREFIX + "ChatLine", key]
    for (context, raw), text in sorted(entries.items()):
        if (context, raw) in existing:
            raise ValueError(f"Duplicate creature notice: {context} / {raw}")
        if context == PREFIX + "ChatLine":
            text = text.replace("=speaker=", "=subject.name|reviewZhWithoutMark=")
        if context == PREFIX + "Scene.SpawnVessel":
            text = text.replace("=subject.name=", "=subject.name|reviewZhWithoutMark=")
        if context == PREFIX + "LootOnStep":
            for name in ("subject", "object"):
                text = text.replace(f"={name}.name=", f"={name}.name|reviewZhWithoutMark=")
        fragment = (context == PREFIX + "ChatSource" and raw == "Hi!"
                    or context == MAGNETIC_PULSE and raw in {"Cause", "CompanionCause"})
        if context == SCAVENGING and raw in {"LocationNote", "OtherNote"}:
            text = text.replace("\n\n=note=", MARK + "\n\n=note=")
            fragment = True  # The newly translated sentence comes before the separate journal entry.
        ET.SubElement(root, "string", Context=context, ID=raw, Value=text if fragment else text + MARK, QudL10nScoped="true")
    for raw in SHEKHINAH:
        ET.SubElement(root, "string", Context=PREFIX + "ChatSource", ID=raw,
                      Value=f"[{SHEKHINAH[1][1:-1]}{MARK}]", QudL10nScoped="true")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
