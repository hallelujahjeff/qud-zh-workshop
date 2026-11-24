"""Build call-site scoped translations for the original DidXToY message path."""

import json
import re
from xml.etree import ElementTree as ET

from quest_catalog import CLEAN, read_catalogs


SCOPE = "HallelujahJeff.QudZh.Narrative"
STRATEGY = "localized_narrative_at_existing_visibility_boundary"
DESTINATION = "XRL.World.IComponent`1::DidXToY"
HEAD_NAMES = {
    "Head": "头部", "Blossom": "花朵", "Cap": "菌盖", "Centerpiece": "主饰件",
    "Central Lobe": "中央叶瓣", "Central Mass": "中央体块", "Central Node": "中央节点",
    "Control Unit": "控制单元", "Ear": "耳部", "Easel": "画架", "Head Section": "头部节段",
    "Header": "顶梁", "Neck": "颈部", "Nuclear Protrusion": "核质突起", "Pillow": "枕头",
    "Skull": "颅骨", "Top Rail": "上轨", "Top": "顶部", "Dome": "穹顶",
}
SUBJECT = {
    "actor", "actorName", "actorName|reviewZhReference", "actor.exactLegacyMessageSubject:reviewZh",
    "actor.reviewZhMessageSubject|reviewZhReference", "subject",
    "subject.exactLegacyMessageSubject:reviewZh|reviewZhWithoutMark", "device", "speaker", "engulfer", "machine",
}
OBJECT = {"object", "target", "targetName", "water", "projectile", "student", "source", "turretName",
          "projectileName", "obstacleName", "input"}


def normalize(value):
    def bind(match):
        argument = match[1]
        base = argument.split("|", 1)[0]
        if argument in SUBJECT:
            return "=actor="
        if base in OBJECT:
            return "=target="
        if base in {"location", "place", "direction"}:
            return "=direction="
        if base in {"recipe", "amount", "count", "shieldName"}:
            return f"={base}="
        if argument == "products.andList":
            return "=products="
        if argument in {"headParts.reviewZhPartTypeList", "headParts.reviewZhSinglePart"}:
            return "=head="
        raise ValueError(f"Unsupported narrative argument: {argument}")

    return re.sub(r"=([^=]+)=", bind, value)


def generate(release, audit, catalog):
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

    def register(loc, suffix, context, source):
        value = texts.get((context, source))
        if not value or CLEAN.search(value):
            raise ValueError(f"Missing reviewed narrative resource: {loc} {context}/{source}")
        ET.SubElement(overlay, "string", Context=SCOPE, ID=f"{SCOPE}:{loc}{suffix}", Value=normalize(value))

    def native_loc(loc, source_context, start, suffix=""):
        context = f"QudL10n.{source_context}"
        sources = [source for ctx, source in texts if ctx == context and source.startswith(start)]
        if len(sources) != 1:
            raise ValueError(f"Ambiguous native narrative source for {loc}: {sources}")
        register(loc, suffix, context, sources[0])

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
        "LOC-005594": ("LOC-005594", "=actorName==dropVerb="),
        "LOC-005905": ("LOC-005905", "=actorName==directionPrefix="),
        "LOC-005922": ("LOC-005922", "=actorName==takeVerb="),
    }
    rules = []
    with audit.open(encoding="utf-8-sig") as stream:
        for line in stream:
            row = json.loads(line)
            if row["destination"] != DESTINATION or row["id"] not in by_site:
                continue
            installed = by_site[row["id"]]
            loc = installed["loc"]
            options = row["source_contract"]["specified_arguments"]
            if any(arg["parameter"] == "ExpectMessage" and arg["expression"] != "null" for arg in options):
                raise ValueError(f"Narrative call already uses its expectation argument: {loc}")
            rules.append((row["token"], row["destination_token"], row["il_offset"], row["caller"].removeprefix("."), loc))
            if loc in native_overrides:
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
    if len(rules) != 53:
        raise ValueError("Narrative rules do not match the 53 audited DidXToY sites.")

    entries = "\n".join(f"            (0x{caller:08X}, 0x{destination:08X}, {offset}, {json.dumps(name)}, {json.dumps(loc)}),"
                        for caller, destination, offset, name, loc in rules)
    generated = f"""namespace HallelujahJeff.QudZhWorkshopProbe
{{
    internal static class NarrativeRouteRules
    {{
        internal static readonly (int Caller, int Destination, int Offset, string Name, string Loc)[] Rules =
        {{
{entries}
        }};
    }}
}}
"""
    return generated.encode("utf-8"), ET.tostring(overlay, encoding="utf-8", xml_declaration=True), len(rules)
