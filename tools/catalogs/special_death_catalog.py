"""Stage reviewed special causes at the shared death display boundary."""

from xml.etree import ElementTree as ET

from .native_template_catalog import source_index, value
from .quest_catalog import CLEAN
from .status_notice_catalog import MARK


SCOPE = "QudL10n.RightPanelLog.DeathReason.Special"
SPECIAL = "QudL10n.RightPanelLog.SpecialDeath"
DAMAGE = "QudL10n.RightPanelLog.LegacyDamage"
SOURCES = "QudL10n.RightPanelLog.DamageSources"
RUN_OVER = "QudL10n.RightPanelLog.LOC-013313"
SLAM_IMPACT = "QudL10n.RightPanelLog.SlamImpact"
FABRICATION_ACTION = "QudL10n.RightPanelLog.FabricationAction"
EXPLOSION_DEATH = "QudL10n.CombatDamage.ExplosionDeath"
EXPLOSION_DEATH_KEYS = {"ExplodedBy", "Named", "NamedBy", "NamedSelf", "Unknown", "UnknownBy", "UnknownSelf"}
COLLISION = "QudL10n.RightPanelLog.Collision"
QUILL_DAMAGE = "QudL10n.RightPanelLog.Quills"
QUILL_FRAGMENT_CONTEXT = "Quills TakeDamage Message Fragment"
QUILL_FRAGMENT = "from %t =quillsName=!"
REALITY_INTERDICT = "QudL10n.RightPanelLog.RealityInterdict"
REALITY_INTERDICT_KEYS = {(REALITY_INTERDICT, region + variant) for region in ("Local", "Distant", "Dual")
                         for variant in ("", "WithPurpose")}
DAMAGE_TYPES_XML = "DamageTypes.zh.xml"
BLUEPRINT_DAMAGE = "QudNativeReview Damage Message"
DAMAGE_FIELDS = ("message", "messageWithOrigin", "terseMessage", "terseMessageWithOrigin")
GAS_TYPES = {
    "AcidGas": ("acid", "酸"),
    "DefoliantGas": ("defoliant", "脱叶剂"),
    "FungicideGas": ("fungicide", "杀真菌剂"),
    "NormalityGas": ("normality gas", "规常气体"),
    "Plasma": ("plasma", "等离子"),
}
GAS_NOUNS = {(DAMAGE, "GasNoun." + noun) for pair in GAS_TYPES.values() for noun in pair}
ROCKS = {(DAMAGE, "FallingRocks." + kind) for kind in ("Fragment", "Positive", "Zero")}
WAVEFORM = {(DAMAGE, "Waveform." + kind) for kind in ("Fragment", "Positive", "Zero")}
DAMAGE_FRAMES = {(DAMAGE, source + "." + kind)
                 for source in ("Cryokinesis", "Pyrokinesis", "Flames", "FlamingWeapon", "FlamingExamine", "Steam",
                                "AcidJet", "Gas", "Spacetime", "Discharge", "Defibrillator", "DefibMod",
                                "Detail", "Explosion", "Neutron", "Thorns", "Reflection", "Pummeling")
                 for kind in ("Fragment", "Positive", "Zero")}
ARCHIVED_DAMAGE_CAUSES = {
    "Poison": ("013184", "from =sourcePossessive= {{g|poison}}!"),
    "HulkHoney": ("013182", "from the {{G|hulk}} {{w|honey}}!"),
    "CryogenicMist": ("013327", "from the {{icy|cryogenic mist}}."),
    "MachinePress": ("013469", "from being crushed by a machine press."),
    "WallFlame": ("013484", "from a {{fiery|jet of flames}}!"),
    "ShieldSlam": ("013512", "from =sourcePossessive= shield slam!"),
}
ARCHIVED_DAMAGE_VARIANTS = {
    "Fragment": "",
    "Positive": "=victimName= =takeVerb= =amountText= =damageType= ",
    "Zero": "=victimName= =takeVerb= no damage ",
}
FIXED = {
    "You were destroyed": "Destroyed",
    "You were obliterated": "Obliterated",
    "Your mind winked out of existence.": "MindWinked",
    "You were crushed under the weight of a thousand suns.": "NeutronExplosion",
    "You exploded.": "Explosion",
    "Your heart stopped.": "Heart.Single",
    "Your hearts stopped.": "Heart.Multiple",
    "You violated the Pauli exclusion principle.": "Pauli",
    "Your dream collapsed.": "Dream",
    "You were vaporized.": "Vaporized",
    "You cooled into a block of shale.": "Shale",
    "You were stepped on.": "Trampled",
    "You dissipated.": "Dissipated",
    ("You had a dream, which was not all a dream. The bright sun was extinguish'd, "
     "and the stars did wander darkling in the eternal space."): "DarkenedStars",
    "You experienced a lack of existential support.": "ExistentialSupport",
    "You were cancelled from existence.": "Annihilated",
    "Faded from existence.": "Faded",
    "You broke apart.": "BrokeApart",
}
NATIVE = {
    "Phasing Into Walls Die Reason": "You violated the Pauli exclusion principle.",
    "WakingDream death by collapse (second person)": "Your dream collapsed.",
    "Temporary - Death Reason": "Faded from existence.",
    "DoubleContainer BeforeDeath": "You broke apart.",
    "Stomach died of thirst": "You died of thirst.",
}
OTHER = {
    "You died of thirst.": ("QudL10n.RightPanelLog.Thirst", "Death"),
    "You were crushed by falling rocks.": (DAMAGE, "FallingRocks.Death"),
    "You fell apart.": ("QudL10n.CombatDamage.Death", "Collapse"),
    "You were reduced to dust.": ("QudL10n.RightPanelLog.Rusted", "Death"),
    "You froze.": ("QudL10n.RightPanelLog.LiquidFreezeReason", "Frozen"),
    "@RealityFailure": ("QudL10n.CombatDamage.Death", "RealityFailure"),
    "@MassMind": ("QudL10n.CombatDamage.Death", "MassMind"),
    "@EncodedPsyche": ("QudL10n.CombatDamage.Death", "EncodedPsyche"),
}
TARGETED = ("Head", "VitalAnatomy", "Stone")
DEVICES = ("capacitor", "clockwork", "flywheel", "fusion reactor", "micro-fusion reactor")


def add(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(node.get("Context") or "", node.get("ID")): node for node in root.iter("string")}
    inputs = source_index(merged)
    for key, text in {
        "Spores": "=owner=孢子",
        "Adrenal": "肾上腺压力",
        "Projectile": "=owner=投射物",
        "Disintegration": "=owner=崩解",
        "Concussion": "=owner=震慑冲击",
        "PsychicTrauma": "=owner=精神攻击累积的创伤",
        "Contents": "=item=",
        "Elemental": "=owner==item=",
        "Fragment": "，源于=cause=。",
        "Positive": "=target=因=cause=受到=amount=点=damageType|reviewZhDamageType=。",
        "Zero": "=target=没有因=cause=受到伤害。",
    }.items():
        ET.SubElement(root, "string", Context=SOURCES, ID=key, Value=text + MARK, QudL10nScoped="true")
    for key in ("Positive", "Zero"):
        scope = DAMAGE + ".Generic"
        text = CLEAN.sub("", value(inputs[scope, key]))
        ET.SubElement(root, "string", Context=scope, ID=key, Value=text + MARK, QudL10nScoped="true")
    for cause, (loc, fragment) in ARCHIVED_DAMAGE_CAUSES.items():
        for shape, prefix in ARCHIVED_DAMAGE_VARIANTS.items():
            frame = CLEAN.sub("", value(inputs[f"QudL10n.LOC-{loc}", prefix + fragment]))
            frame = (frame.replace("=victimName|reviewZhReference=", "=target=")
                     .replace("=sourcePossessive|reviewZhPossessive=", "=owner=")
                     .replace(" =amountText= 点", "=amount=点")
                     .replace("=damageType|reviewZhDamageType=", "=type|reviewZhDamageType=")
                     .replace("{{G|巨力}}{{w|蜂蜜}}", "{{G|巨躯}}{{w|蜂蜜}}"))
            ET.SubElement(root, "string", Context=DAMAGE, ID=f"{cause}.{shape}",
                          Value=frame + MARK, QudL10nScoped="true")
    for (scope, key), node in inputs.items():
        if scope in {RUN_OVER, FABRICATION_ACTION, "FabricateFromSelf Ability DisplayName"} and (scope, key) not in existing:
            ET.SubElement(root, "string", Context=scope, ID=key, Value=CLEAN.sub("", value(node)) + MARK,
                          QudL10nScoped="true")
    ET.SubElement(root, "string", Context=FABRICATION_ACTION, ID="Damage", Value="将=source=用作原料" + MARK,
                  QudL10nScoped="true")
    for key, text in {
        "Direct": "=owner=猛击",
        "Wall": "撞上=walls=堵墙",
        "Weapon": "用=weapon=",
        "Death": "=victim=被=attacker==weapon=猛击致死。",
        "Death.Wall": "=victim=被=attacker==weapon=打得撞上=walls=堵墙，因而丧命。",
    }.items():
        ET.SubElement(root, "string", Context=SLAM_IMPACT, ID=key, Value=text + MARK, QudL10nScoped="true")
    entries = {key: (SPECIAL, slot) for key, slot in FIXED.items()}
    entries.update(OTHER)
    entries.update({"@" + key: (SPECIAL, key) for key in TARGETED})
    entries.update({f"Your {name} failed catastrophically.": (SPECIAL, f"Device.{name}") for name in DEVICES})
    for context, raw in NATIVE.items():
        for resource in (inputs, existing):
            node = resource.get((context, raw))
            if node is not None:
                alias = CLEAN.sub("", value(node))
                if alias and "=" not in alias:
                    entries[alias] = entries[raw]
                    entries[alias + MARK] = entries[raw]
    scoped = {(SCOPE, raw): source for raw, source in entries.items()}
    scoped.update({key: key for key in ROCKS | WAVEFORM | DAMAGE_FRAMES | REALITY_INTERDICT_KEYS})
    scoped.update({(EXPLOSION_DEATH, key): (EXPLOSION_DEATH, key) for key in EXPLOSION_DEATH_KEYS})
    for scope, raw in sorted(GAS_NOUNS):
        node = inputs[scope, raw]
        if (scope, raw) in existing:
            raise ValueError(f"Duplicate gas noun: {raw}")
        ET.SubElement(root, "string", Context=scope, ID=raw, Value=CLEAN.sub("", value(node)), QudL10nScoped="true")
    ET.SubElement(root, "string", Context="QudL10n.ItemEquipment.Defib", ID="{{love|defib}}",
                  Value="{{love|除颤型}}" + MARK, QudL10nScoped="true")
    for key, text in {"quill": "棘刺", "quills": "棘刺", "羽刺": "棘刺", "Damage": "，被=owner==quills=刺伤！"}.items():
        ET.SubElement(root, "string", Context=QUILL_DAMAGE, ID=key, Value=text, QudL10nScoped="true")
    if (QUILL_FRAGMENT_CONTEXT, QUILL_FRAGMENT) not in existing:
        ET.SubElement(root, "string", Context=QUILL_FRAGMENT_CONTEXT, ID=QUILL_FRAGMENT,
                      Value="from %t =quillsName|reviewZhWithoutMark=!", QudL10nScoped="true")
    for key, detail in {
        "Impact": "，因撞上=obstacle=所致。=penetrations=",
        "Struck": "，因=mover=撞上=obstacle=所致。=penetrations=",
    }.items():
        ET.SubElement(root, "string", Context=COLLISION, ID=key,
                      Value=detail, QudL10nScoped="true")
    for (scope, raw), source in sorted(scoped.items()):
        if (scope, raw) in existing:
            raise ValueError(f"Duplicate special death translation: {raw}")
        frame = CLEAN.sub("", value(inputs[source]))
        if raw == "@EncodedPsyche":
            frame = frame.replace("=source=心灵", "=source=的心灵")
        elif scope == EXPLOSION_DEATH and raw == "NamedBy":
            frame = "=victim=被=owner=引爆的=source=炸死了。"
        elif scope == EXPLOSION_DEATH and raw == "ExplodedBy":
            frame = "=victim=被=owner=引爆了。"
        ET.SubElement(root, "string", Context=scope, ID=raw, Value=frame + MARK, QudL10nScoped="true")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)


def damage_message_overlay(merged, stock):
    originals = {node.get("Name"): node for node in ET.parse(stock / "DamageTypes.xml").getroot().findall("damage")}
    inputs = source_index(merged)
    overlay = ET.Element("damageTypes", Lang="zh", Encoding="utf-8")
    for name, (noun, _) in GAS_TYPES.items():
        original = originals[name]
        cause = original.findtext("assert/message").removeprefix("from the ").removesuffix("!")
        stock_text = "=target.Does:take= =amount= damage from the " + cause + "!"
        if (not cause.endswith("|" + noun + "}}") or original.findtext("message") != stock_text
                or original.findtext("messageWithOrigin") != stock_text
                or any(original.find(tag) is not None for tag in ("terseMessage", "terseMessageWithOrigin", "inherits"))):
            raise ValueError(f"Unexpected stock gas damage blueprint: {name}")
        translated = CLEAN.sub("", value(inputs[DAMAGE, "GasNoun." + noun]))
        colored = cause.removesuffix(noun + "}}") + translated + "}}"
        template = ("=target.name|reviewZhReference|reviewZhWithoutMark=因" + colored
                    + "=amount.absOrEmpty|wrap:受到:点伤害|after::没有受到伤害=！" + MARK)
        node = ET.SubElement(overlay, "damage", Name=name, Load="Merge")
        for tag in ("message", "messageWithOrigin"):
            ET.SubElement(node, tag).text = template
    drain = originals["LifeDrain"]
    if (drain.findtext("message") != "=target.Does:take= =amount= damage."
            or drain.findtext("messageWithOrigin") != "=target.Does:take= =amount= damage from =origin.the.name's= life drain."
            or any(drain.find(tag) is not None for tag in ("terseMessage", "terseMessageWithOrigin", "inherits"))):
        raise ValueError("Unexpected stock life-drain blueprint.")
    node = ET.SubElement(overlay, "damage", Name="LifeDrain", Load="Merge")
    for tag, owner in (("message", ""),
                       ("messageWithOrigin", "=origin.name|reviewZhReference|reviewZhWithoutMark=的")):
        ET.SubElement(node, tag).text = ("=target.name|reviewZhReference|reviewZhWithoutMark=因" + owner + "生命汲取"
                                        + "=amount.absOrEmpty|wrap:受到:点伤害|after::没有受到伤害=。" + MARK)
    migrated = 0
    for name, original in originals.items():
        if name in GAS_TYPES or name == "LifeDrain":
            continue
        messages = [(tag, original.findtext(tag)) for tag in DAMAGE_FIELDS if original.find(tag) is not None]
        if not messages:
            continue
        node = ET.SubElement(overlay, "damage", Name=name, Load="Merge")
        for tag, raw in messages:
            template = CLEAN.sub("", value(inputs[BLUEPRINT_DAMAGE, raw]))
            template = (template
                        .replace("|reviewZhReference=", "|reviewZhReference|reviewZhWithoutMark=")
                        .replace("=origin.the.name's.item:reviewZh#source=", "=origin.reviewZhDamageItem=")
                        .replace(" =amount= 点", "=amount=点"))
            ET.SubElement(node, tag).text = template.rstrip() + MARK
            migrated += 1
    if migrated != 33:
        raise ValueError(f"Expected 33 remaining archive damage fields, found {migrated}")
    return ET.tostring(overlay, encoding="utf-8", xml_declaration=True)
