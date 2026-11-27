"""Build call-site scoped translations for the original action messages."""

import hashlib
import json
import re
from xml.etree import ElementTree as ET

from .quest_catalog import CLEAN, read_catalogs


SCOPE = "HallelujahJeff.QudZh.Narrative"
STRATEGY = "localized_narrative_at_existing_visibility_boundary"
DESTINATION = "XRL.World.IComponent`1::DidXToY"
ACTOR_DESTINATION = "XRL.World.IComponent`1::DidX"
EXPLICIT_ACTOR = {"XRL.World.IComponent`1::XDidY", "XRL.World.Capabilities.Messaging::XDidY"}
EXPLICIT_TARGET = {"XRL.World.IComponent`1::XDidYToZ", "XRL.World.Capabilities.Messaging::XDidYToZ"}
TARGET_DESTINATIONS = {DESTINATION, *EXPLICIT_TARGET}
ACTOR_DESTINATIONS = {ACTOR_DESTINATION, *EXPLICIT_ACTOR}
DUAL_DESTINATIONS = {"XRL.World.IComponent`1::DidXToYWithZ", "XRL.World.IComponent`1::WDidXToYWithZ"}
RELEASE_DESTINATION = "XRL.World.IComponent`1::AddPlayerMessage"
RELEASE_LOCS = {"LOC-002105", "LOC-002106"}
BREATH_TYPES = {
    "fire": "FireBreather", "ice": "IceBreather", "confusion gas": "ConfusionBreather",
    "acid gas": "CorrosiveBreather", "normality gas": "NormalityBreather", "poison gas": "PoisonBreather",
    "shame gas": "ShameBreather", "sleep gas": "SleepBreather", "stun gas": "StunBreather",
}
HEAD_NAMES = {
    "Head": "头部", "Blossom": "花朵", "Cap": "菌盖", "Centerpiece": "主饰件",
    "Central Lobe": "中央叶瓣", "Central Mass": "中央体块", "Central Node": "中央节点",
    "Control Unit": "控制单元", "Ear": "耳部", "Easel": "画架", "Head Section": "头部节段",
    "Header": "顶梁", "Neck": "颈部", "Nuclear Protrusion": "核质突起", "Pillow": "枕头",
    "Skull": "颅骨", "Top Rail": "上轨", "Top": "顶部", "Dome": "穹顶",
    "Grasp": "手中", "Hand": "手", "Hands": "双手", "Left Hand": "左手", "Right Hand": "右手",
    "Arm": "手臂", "Fist": "拳头", "Fists": "双拳",
    "Claw": "爪", "Claws": "双爪", "Wing": "翅膀", "Tentacle": "触手", "Pseudopod": "伪足",
}
SUBJECT = {
    "actor", "actorName", "actorName|reviewZhReference", "actor.exactLegacyMessageSubject:reviewZh",
    "actor.reviewZhMessageSubject|reviewZhReference", "subject",
    "subject.exactLegacyMessageSubject:reviewZh|reviewZhWithoutMark", "device", "speaker", "engulfer", "machine", "field",
}
OBJECT = {"object", "target", "targetName", "water", "projectile", "student", "source", "turretName",
          "projectileName", "obstacleName", "input", "deviceName", "mineName", "enclosureName"}


def normalize(value, actor_only=False, dual=False):
    def bind(match):
        argument = match[1]
        base = argument.split("|", 1)[0]
        if argument in SUBJECT or base == "actor.exactLegacyMessageSubject:reviewZh":
            return "=actor="
        if dual:
            if base in {"input", "direct", "target", "item"}:
                return "=direct="
            if base in {"products.andList", "indirect", "tool", "container"}:
                return "=indirect="
            if base == "where":
                return "=direction="
            if base == "verb.reviewZhConversion#preposition":
                return "=conversion="
        if actor_only and (base in {"source", "constraint", "liquidName", "webName", "targets", "loss", "state", "rank",
                                    "rewards", "projectile", "object", "mutation", "skill", "tool", "act", "breathName"}
                           or argument == "projectiles.andList"):
            return "=detail="
        if actor_only and base in {"faction", "count", "topic"}:
            return "=detail2="
        if base in OBJECT or base == "object.name":
            return "=target="
        if base in {"location", "place", "direction"}:
            return "=direction="
        if base in {"recipe", "amount", "count", "shieldName", "style", "tool"}:
            return f"={base}="
        if base in {"liquid", "handsName", "bodyPart", "extra"}:
            return "=detail="
        if argument == "products.andList":
            return "=products="
        if argument in {"headParts.reviewZhPartTypeList", "headParts.reviewZhSinglePart"}:
            return "=head="
        raise ValueError(f"Unsupported narrative argument: {argument}")

    return re.sub(r"=([^=]+)=", bind, value)


def generate(release, audit, catalog, native_review=None):
    panel, native = read_catalogs(release)
    texts = {(node.get("Context"), node.get("ID")): node.get("Value") or node.text
             for source in (panel, native) for node in source.iter("string")}
    status = json.loads((release / "current-coverage.json").read_text(encoding="utf-8-sig"))
    receipt = json.loads((release / "verification.json").read_text(encoding="utf-8-sig"))
    if status["xml_sha256"] != receipt["xml_sha256"] or status["assembly_sha256"] != receipt["patch_sha256"]:
        raise ValueError("Narrative coverage does not match the verified translations.")
    by_site = {row["site"]: row for row in status["entries"] if row["strategy"] == STRATEGY}
    overlay = ET.fromstring(catalog)
    for part, value in HEAD_NAMES.items():
        ET.SubElement(overlay, "string", Context=SCOPE, ID=f"{SCOPE}:Head:{part.lower()}", Value=value)

    for context, keys in {
        "QudL10n.LOC-005583": ("You have no missile weapons to deploy.", "You can't deploy there!",
                              "[Select a weapon to deploy on the turret]\n\n", "Deploy =weaponName="),
        "QudL10n.ItemEquipment.Crafting.Disarm": ("Below estimate", "Approximate estimate"),
    }.items():
        for key in keys:
            value = CLEAN.sub("", texts[context, key])
            label = value.rstrip("\n")
            ET.SubElement(overlay, "string", Context=context, ID=key,
                          Value=label + "〔第2轮〕" + value[len(label):], QudL10nScoped="true")

    def add(loc, suffix, value, actor_only=False, dual=False):
        if not value or CLEAN.search(value):
            raise ValueError(f"Missing reviewed narrative resource: {loc}{suffix}")
        display = normalize(value, actor_only, dual)
        if loc in {"LOC-003452", "LOC-003457"} and suffix == ":strip":
            input_arg, output_arg = ("direct", "indirect") if dual else ("target", "products")
            display = f"=actor=把={input_arg}=拉成了={output_arg}=。"
        revised = (loc in {"LOC-000814", "LOC-000916", "LOC-001811", "LOC-001816", "LOC-001823", "LOC-002625", "LOC-002868", "LOC-002944", "LOC-002949", "LOC-002993", "LOC-002996",
                           "LOC-002412", "LOC-002417", "LOC-003002", "LOC-003310", "LOC-003317",
                           "LOC-003322", "LOC-003452", "LOC-003457", "LOC-003500", "LOC-003645", "LOC-003652", "LOC-004280", "LOC-004865", "LOC-004876",
                           "LOC-004885", "LOC-004900", "LOC-004921", "LOC-004926",
                           "LOC-004932", "LOC-005313", "LOC-005320", "LOC-005477", "LOC-005583", "LOC-005594",
                           "LOC-005900", "LOC-005905", "LOC-005922", "LOC-005997", "LOC-006001", "LOC-006007", "LOC-006012",
                           "LOC-006017", "LOC-006073", "LOC-006148"}
                   or suffix == ":custom" and loc in {"LOC-005862", "LOC-005867"}
                   or suffix == ":unknown" and loc == "LOC-002100"
                   or suffix == ":extra" and loc in {"LOC-004560", "LOC-004568", "LOC-004576", "LOC-004584"})
        ET.SubElement(overlay, "string", Context=SCOPE, ID=f"{SCOPE}:{loc}{suffix}",
                      Value=display + "〔第2轮〕" if revised else display)

    def register(loc, suffix, context, source, actor_only=False):
        add(loc, suffix, texts.get((context, source)), actor_only)

    def native_loc(loc, source_context, start, suffix="", actor_only=False):
        context = f"QudL10n.{source_context}"
        sources = [source for ctx, source in texts if ctx == context and source.startswith(start)]
        if len(sources) != 1:
            raise ValueError(f"Ambiguous native narrative source for {loc}: {sources}")
        register(loc, suffix, context, sources[0], actor_only)

    def design_variants(loc, row, actor_only=False):
        variants = row["design"]["variants"]
        for variant in variants:
            suffix = "" if len(variants) == 1 else ":" + variant["id"].split(" ")[-1]
            add(loc, suffix, variant["zh"], actor_only)

    def actor_resource(row, installed, loc):
        keys = installed.get("verified_round2_keys") or installed["installed_keys_in_method"]
        raw = lambda ctx, key, suffix="": register(loc, suffix, ctx, key, True)
        native_actor = lambda ctx, start, suffix="": native_loc(loc, ctx, start, suffix, True)
        explosion = {"LOC-002954", "LOC-002965", "LOC-003025", "LOC-003036"}
        prone = {"LOC-002221": ("LOC-002222", "lie= down"),
                 "LOC-002226": ("LOC-002222", "are= knocked prone"), "LOC-002244": ("LOC-002232", "stand= up.")}
        if loc in explosion:
            native_actor("LOC-003025", "=actorName==explodeVerb=!")
        elif loc in prone:
            context, start = prone[loc]
            native_actor(context, "=actor.exactLegacyMessageSubject==actor.exactSpacedVerb:" + start)
        elif loc in {"LOC-002031", "LOC-002036", "LOC-002041", "LOC-002046"}:
            fallback = row["design"]["variants"][0]["english_player_body"].removeprefix("realize ")
            native_actor("LOC-002031", "=actor.exactLegacyMessageSubject==actor.exactSpacedVerb:realize= " + fallback)
        elif loc in {"LOC-006023", "LOC-006029"}:
            movement = "down" if loc == "LOC-006023" else "up"
            native_actor("LOC-006024", "=actor.exactLegacyMessageSubject==actor.exactSpacedVerb:dig= a passage " + movement)
        elif loc == "LOC-000926":
            raw("QudL10n.RightPanelLog.CustomDeathVerb", "die")
        elif loc == "LOC-000932":
            native_actor("LOC-005361", "=actorName==areVerb= destroyed!")
        elif loc == "LOC-002625":
            for key in ("Disappear", "Appear"):
                selected = next(variant["zh"] for variant in row["design"]["variants"] if variant["id"] == key)
                add(loc, ":" + key.lower(), selected, True)
            add(loc, ":custom", "=actor==direction==extra=。", True)
        elif loc == "LOC-004853":
            for stance in ("aggressive", "defensive", "dueling"):
                identity = stance.capitalize() + "Stance"
                name = texts["QudL10n.Character.AbilityName.Command" + identity, stance.capitalize() + " Stance"]
                reviewed = texts["QudL10n.LOC-004853",
                                 f"=actor.exactLegacyMessageSubject==actor.exactSpacedVerb:switch= to {stance} stance."]
                add(loc, ":" + stance, re.sub(r"切换到.*姿态。$", "切换到" + name + "。", reviewed), True)
        elif loc == "LOC-005599":
            native_actor("LOC-005594", "=actorName==dropVerb= something")
        elif loc in {"LOC-000916", "LOC-003500"}:
            for context, source in keys:
                raw(context, source, ":" + source)
            if loc == "LOC-003500":
                add(loc, ":activate", "=actor=启动了！", True)
        elif loc == "LOC-002499":
            context = keys[0][0]
            raw(context, "Statement 1", ":disable")
            raw(context, "Statement 2", ":enable")
        elif loc == "LOC-003256":
            for kind, lexeme in (("steam", "steam"), ("mist", "cryogenic mist")):
                source = next(source for _, source in keys if source.startswith("=actor.") and lexeme in source)
                raw(keys[0][0], source, ":" + kind)
        elif loc == "LOC-002380":
            raw("QudL10n.LOC-002380", "=actor.exactLegacyMessageSubject==actor.exactSpacedVerb:are= =state=!")
            raw("QudL10n.LOC-002380", "=actor.exactLegacyMessageSubject==actor.exactSpacedVerb:are=!", ":empty")
        elif loc == "LOC-002868":
            context, source = keys[0]
            add(loc, "", texts[context, source].replace("俯冲下来发动攻击", "俯冲出击"), True)
        elif loc in {"LOC-002944", "LOC-002949"}:
            add(loc, "", "=actor=冷却成了一块页岩。", True)
        elif loc == "LOC-002993":
            raw(keys[0][0], "Other")
        elif loc == "LOC-005984":
            value = texts[keys[0][0], keys[0][1]].replace(" 在 =direction= ", "=direction=")
            add(loc, "", value, True)
        elif loc == "LOC-000814":
            raw(keys[0][0], "Player", ":player")
            raw(keys[0][0], "Device")
        elif loc == "LOC-003310":
            raw(keys[0][0], "Single")
            raw(keys[0][0], "SingleLocated", ":located")
        elif loc in {"LOC-003317", "LOC-003322"}:
            context, source = keys[0]
            add(loc, "", texts[context, source].replace("静滞力场", "停滞力场"), True)
        elif loc == "LOC-004477":
            for context, source in keys:
                raw(context, source, "" if source == "Statement" else ":" + source)
        elif loc == "LOC-005313":
            context, source = keys[0]
            text = texts[context, source].replace("=target=", "=actor=").replace("=source=的", "=source=")
            add(loc, "", text, True)
        elif loc in {"LOC-005361", "LOC-005365"}:
            native_actor("LOC-005361", "=actorName==areVerb= destroyed!")
        elif loc in {"LOC-005862", "LOC-005867"}:
            for breath, name in BREATH_TYPES.items():
                context = "QudL10n.RightPanelLog.ObservedBreath"
                if loc == "LOC-005867":
                    raw(context, name, ":" + breath)
                else:
                    term = texts[context, name].split("呈扇形喷出", 1)[1].removesuffix("！")
                    variant = row["design"]["variants"][0]["zh"].replace("=breath=", term)
                    add(loc, ":" + breath, variant, True)
            raw("QudL10n.RightPanelLog.ObservedBreath", "BreatherBase")
            raw("Breather Cone Custom", "=actorName==directionPrefix==breathVerb= a cone of =breathName=!", ":custom")
        elif loc == "LOC-005938":
            native_actor("LOC-005938", "=actor.exactLegacyMessageSubject=")
        elif loc == "LOC-005997":
            add(loc, "", "=actor=织出了=webName=。", True)
        elif loc == "LOC-006017":
            add(loc, "", "=actor==direction=冲过了时空隧道。", True)
        elif loc == "LOC-006148":
            add(loc, "", "=actor=吐出了一滩=liquidName=！", True)
        else:
            context, source = keys[0]
            raw(context, source)

    def explicit_target_resource(row, installed, loc):
        keys = installed.get("verified_round2_keys") or installed["installed_keys_in_method"]
        if loc == "LOC-003165":
            native_loc(loc, "LOC-003160", "=actorName==verb= to stand")
        elif loc == "LOC-005323":
            native_loc(loc, loc, "=actorName==tryVerb=")
        elif loc in {"LOC-004560", "LOC-004568", "LOC-004576", "LOC-004584"}:
            context = "LOC-004560" if loc in {"LOC-004560", "LOC-004576"} else "LOC-004568"
            native_loc(loc, context, "=actorName==actionVerb= the power button on =deviceName=.")
            source = "=actorName==actionVerb= the power button on =deviceName==extraSpacing==extra=."
            text = texts[f"QudL10n.{context}", source].replace(":reviewZh=按下", ":reviewZh==tool=按下")
            add(loc, ":extra", text)
        elif loc == "LOC-004280":
            for context, source in keys:
                add(loc, ":" + source, texts[context, source].replace("=source=", "=actor="))
        elif loc == "LOC-005900":
            for variant in row["design"]["variants"]:
                verb = {"Statement 1": "refract", "Statement 2": "reflect"}[variant["id"]]
                add(loc, ":" + verb, variant["zh"])
        elif loc == "LOC-005556":
            for context, source in keys:
                register(loc, ":" + source, context, source)
        elif loc == "LOC-004926":
            mine_deployment(loc, "Existing Mine Placement")
        elif loc in {"LOC-004921", "LOC-004932"}:
            verb = "启动" if loc == "LOC-004921" else "解除"
            add(loc, "", f"=actor={verb}了=target=的引信。")
        elif loc in {"LOC-006001", "LOC-006007", "LOC-006012"}:
            add(loc, "", {
                "LOC-006001": "=actor=想把=target=拉到身边，却没能拉动！",
                "LOC-006007": "=actor=把=target=拉到了身边！",
                "LOC-006012": "=actor=把=target=往自己身边拉！",
            }[loc])
        elif keys:
            context, source = keys[0]
            register(loc, "", context, source)
        else:
            design_variants(loc, row)

    def dual_resource(installed, loc):
        keys = installed.get("verified_round2_keys") or installed["installed_keys_in_method"]
        for context, source in keys:
            add(loc, ":" + source.lower() if len(keys) > 1 else "", texts[context, source], dual=True)

    def mine_deployment(loc, scope):
        source = "=actorName==actionVerb= =mineName=."
        for number, verb in enumerate(("set", "lay"), 1):
            register(loc, f":{number}", f"{scope} {verb}", source)

    native_overrides = {
        "LOC-002215": ("LOC-002215", "=actorName==verb= down on"),
        "LOC-002232": ("LOC-002232", "=actorName==verb= from"),
        "LOC-002238": ("LOC-002232", "=actorName==verb= up from"),
        "LOC-003060": ("LOC-003055", "=actorName==verb= to refract"),
        "LOC-003120": ("LOC-003121", "=actor.exactLegacyMessageSubject="),
        "LOC-005420": ("LOC-005418", "=actorName==verb= at =targetName="),
        "LOC-005320": ("LOC-005320", "=actorName==attemptVerb= to conk =targetName= on one of"),
        "LOC-005477": ("LOC-005477", "=actorName==tryVerb="),
        "LOC-005583": ("LOC-005583", "=actorName==deployVerb="),
        "LOC-005922": ("LOC-005922", "=actorName==takeVerb="),
    }
    rules = []
    target_count = 0
    actor_count = 0
    explicit_count = 0
    dual_count = 0
    release_rules = []
    with audit.open(encoding="utf-8-sig") as stream:
        for line in stream:
            row = json.loads(line)
            destination = row["destination"]
            if row["id"] not in by_site:
                continue
            installed = by_site[row["id"]]
            loc = installed["loc"]
            if destination == RELEASE_DESTINATION and loc in RELEASE_LOCS:
                release_rules.append((row["token"], row["destination_token"], row["il_offset"], row["caller"].removeprefix("."), loc))
                continue
            if destination not in TARGET_DESTINATIONS | ACTOR_DESTINATIONS | DUAL_DESTINATIONS:
                continue
            actor_only = destination in ACTOR_DESTINATIONS
            options = row["source_contract"]["specified_arguments"]
            if any(arg["parameter"] == "ExpectMessage" and arg["expression"] != "null" for arg in options):
                raise ValueError(f"Narrative call already uses its expectation argument: {loc}")
            rules.append((row["token"], row["destination_token"], row["il_offset"], row["caller"].removeprefix("."), loc))
            if destination in DUAL_DESTINATIONS:
                dual_count += 1
                dual_resource(installed, loc)
                continue
            if destination in EXPLICIT_ACTOR | EXPLICIT_TARGET:
                explicit_count += 1
            elif actor_only:
                actor_count += 1
            else:
                target_count += 1
            if actor_only:
                actor_resource(row, installed, loc)
                continue
            if destination in EXPLICIT_TARGET:
                explicit_target_resource(row, installed, loc)
                continue
            if loc == "LOC-005594":
                mine_deployment(loc, "Mine Skill Deployment")
            elif loc == "LOC-005905":
                add(loc, "", "=actor==direction=蓄势，准备施放=target=。")
            elif loc in native_overrides:
                native_loc(loc, *native_overrides[loc])
                if loc == "LOC-005320":
                    native_loc(loc, loc, "=actorName==attemptVerb= to conk =targetName= on the", ":single")
            else:
                keys = installed.get("verified_round2_keys") or installed["installed_keys_in_method"]
                context, source = keys[0]
                register(loc, "", context, source)
                if loc == "LOC-002996":
                    register(loc, ":slough", context, "Statement 2")
                elif loc == "LOC-002417":
                    register(loc, ":self", context, "EmergeSelf")
                    register(loc, ":player", context, "EmergeFromPlayer")
                elif loc == "LOC-003452":
                    register(loc, ":strip", context, "Strip")
                    register(loc, ":spin", context, "Spin")
    if (target_count, actor_count, explicit_count, dual_count, len(release_rules)) != (53, 114, 77, 8, 2):
        raise ValueError("Narrative rules do not match the audited action messages.")
    for loss in ("bleeding", "leaking", "oozing", "fluxing"):
        register("Loss", ":" + loss, "QudL10n Circulatory Loss Term", loss)
    for state in ("grabbed", "stuck"):
        add("State", ":" + state, texts["QudL10n.LOC-002380", "*" + state + "*"].strip("*"))
    add("State", ":stuck in", "困在=target=里")
    add("State", ":grabbed by", "被=target=抓住")
    register("Constraint", "", "QudL10n.RightPanelLog.LatchedOnto", "being latched onto")
    register("LOC-002100", ":unknown", "QudL10n.RightPanelLog.LatchedOnto", "Blocked.Unknown", actor_only=True)
    release_text = texts["QudL10n.RightPanelLog.LatchedOnto", "Release"]
    for suffix, value in (("Other", release_text), ("Player", release_text.replace("=subject==color=。", "=subject=。"))):
        ET.SubElement(overlay, "string", Context=SCOPE, ID=f"{SCOPE}:Release:{suffix}", Value=value)
    for (context, source), value in texts.items():
        if context in {"QudL10n.RightPanelLog.NoTeleport", "QudNativeReview FallsApart Message"}:
            ET.SubElement(overlay, "string", Context=context, ID=source, Value=value)
    reward_context = "RandomAltarBaetyl Reward List"
    if native_review:
        native_file = native_review / "Strings.NativeTemplateReview.zh.xml"
        content = native_file.read_bytes()
        installed = json.loads((native_review / "render-audit/last-installed-audit.json").read_text(encoding="utf-8-sig"))
        if hashlib.sha256(content).hexdigest() != installed["inputs"][native_file.name]:
            raise ValueError("Baetyl reward terms do not match the verified native catalog.")
        reviewed = list(ET.fromstring(content).iter("string"))
        reward_terms = [node for node in reviewed if node.get("Context") == reward_context]
        if len(reward_terms) != 7:
            raise ValueError("Expected seven native Baetyl reward term templates.")
        for node in reward_terms:
            ET.SubElement(overlay, "string", Context=reward_context, ID=node.get("ID"), Value=node.get("Value") or node.text)
        for node in reviewed:
            if node.get("Context") == "QudNativeReview FallsApart Message":
                ET.SubElement(overlay, "string", Context=node.get("Context"), ID=node.get("ID"),
                              Value=node.get("Value") or node.text)
    list_value = texts["QudL10n.RightPanelLog.LOC-001125", "List"]
    ET.SubElement(overlay, "string", Context=reward_context, ID="=list.andList=", Value=list_value)

    entries = "\n".join(f"            (0x{caller:08X}, 0x{destination:08X}, {offset}, {json.dumps(name)}, {json.dumps(loc)}),"
                        for caller, destination, offset, name, loc in rules)
    release_entries = "\n".join(
        f"            (0x{caller:08X}, 0x{destination:08X}, {offset}, {json.dumps(name)}, {json.dumps(loc)}),"
        for caller, destination, offset, name, loc in release_rules)
    generated = f"""namespace HallelujahJeff.QudZhWorkshopProbe
{{
    internal static class NarrativeRouteRules
    {{
        internal static readonly (int Caller, int Destination, int Offset, string Name, string Loc)[] Rules =
        {{
{entries}
        }};
        internal static readonly (int Caller, int Destination, int Offset, string Name, string Loc)[] ReleaseRules =
        {{
{release_entries}
        }};
    }}
}}
"""
    return (generated.encode("utf-8"), ET.tostring(overlay, encoding="utf-8", xml_declaration=True),
            target_count, actor_count, explicit_count, dual_count + len(release_rules))
