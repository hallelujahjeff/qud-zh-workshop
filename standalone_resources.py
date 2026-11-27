"""Read the verified merged language bundle without consulting Steam."""

import hashlib
import json
from xml.etree import ElementTree as ET

PROJECTILE_DARKNESS = "黑暗吞噬了=subject.name=！〔第2轮〕"
PROJECTILE_NORMALITY = "=subject.name=在常态的压力下坍缩了。〔第2轮〕"
PROJECTILE_MESSAGES = {
    "黑暗吞噬了 =subject.t= ！": PROJECTILE_DARKNESS,
    "=subject.T= 在常规性的压力下坍缩了 =verb:崩塌= 。": PROJECTILE_NORMALITY,
}
PROJECTILE_STOCK_MESSAGES = {
    "The darkness consumes =subject.t=!": PROJECTILE_DARKNESS,
    "=subject.T= =verb:collapse= under the pressure of normality.": PROJECTILE_NORMALITY,
}

SULTAN_VISIT_CONTEXTS = {"SultanRegionSurface Visit Accomplishment", "SultanRegionSurface Mural", "SultanRegionSurface Gospel"}
STASIS_APPEARANCE = "DefensiveStasisGenerator Appear Message"
RUINS_NAME_CONTEXT = "QudHistoryFactory Name Chance"
LEGACY_RUINS_NAME_FRAMES = {
    "=article|spaceAfter==nameRoot|spaceAfter==spice:entity@siteTopology1.!random=":
        "=article|reviewZhArticle==nameRoot==spice:nativeTemplateReview.entity@siteTopology1.!random|reviewZhSiteModifier=",
    "=article|spaceAfter==spice:entity@siteTopology2.!random= =nameRoot=":
        "=article|reviewZhArticle==spice:nativeTemplateReview.entity@siteTopology2.!random|reviewZhSiteModifier==nameRoot=",
    "=spice:entity@siteTopology2.!random= =spice:entity@siteTopology1.!random= =nameRoot=":
        "=spice:nativeTemplateReview.entity@siteTopology2.!random|reviewZhSiteModifier="
        "=spice:nativeTemplateReview.entity@siteTopology1.!random|reviewZhSiteModifier==nameRoot=",
}


def stasis_appearance_caption(text):
    return (text.replace("=appearExtra|", "=reviewZhOptionalString:appearExtra|")
            .replace("=endmark|", "=reviewZhOptionalString:endmark|") + "〔第2轮〕")


def sultan_visit_caption(text):
    return text.replace("=regionName=", "=regionName|reviewZhGeneratedName|reviewZhWithoutMark=") + "〔第2轮〕"


MERCHANT_DISCOVERIES = {
    "OasisGlowpad": ("一株{{C|泛着异色光的}}光叶盘", "你得知了那株{{C|泛着异色光的}}光叶盘商人的位置。"),
    "Hamilcrab": ("哈米尔蟹的商店", "你得知了{{M|哈米尔蟹的商店}}的位置。"),
}

FACE_GOSPEL = ("=month=月=reviewZhMonthDay=，=name=在=landmark.nearest=附近的一家酒馆里遇见一群基珀人。"
               "蒙神启指点，=name=烹煮了=this.refname=，饱餐一顿。")
CODA_ITEM_GOSPELS = {
    "Kindrish": ("TakenAccomplishment", "在=terrain.t=的一家偏远酒馆里，=name=把心爱的手镯金德里什输给了当地一个窃贼。"
                 "=name=追杀了那贼，当即夺回这件传家宝。"),
    "SkybearJetpack": ("TakenAccomplishment", "整整一个=month=月，=name=背着喷气背包，"
                       "=spice:nativeTemplateReview.commonPhrases.ravaged.!random=拜塞斯达·苏萨。"
                       "沿途连=mostHatedFaction.name=和=secondMostHatedFaction.name=也未能幸免。"
                       "从此，=name=就被称作「拜塞斯达的=spice:nativeTemplateReview.commonPhrases.scourge.!random=」。"),
    **dict.fromkeys(("GenericFace", "PlantFace", "FungusFace"), ("EatenAccomplishment", FACE_GOSPEL)),
}


def load_bundle(merged):
    manifest = json.loads((merged / "merge-manifest.json").read_text(encoding="utf-8-sig"))
    if manifest["version"] != "2.0.212.32":
        raise ValueError("The merged language bundle targets a different game version.")
    directory = merged / "mod-data"
    xml, extras = {}, {}
    for row in manifest["xml_outputs"] + manifest["runtime_json_resources"]:
        name = row["file"]
        data = (directory / name).read_bytes()
        if hashlib.sha256(data).hexdigest() != row["sha256"]:
            raise ValueError(f"Language resource differs from the merge receipt: {name}")
        if "root" in row:
            root = ET.fromstring(data)
            if root.tag != row["root"] or root.get("Lang") != (None if root.tag == "languages" else "zh"):
                raise ValueError(f"Unexpected XML root or language: {name}")
            xml[name] = data
        else:
            extras[name] = data
    return xml, extras


def overlay_xml(data, *, harmony_preview=False):
    root = ET.fromstring(data)
    if root.tag == "objects":
        for part in root.findall("object/part[@Name='TreatAsSolid']"):
            if part.get("Message") in PROJECTILE_MESSAGES:
                part.set("Message", PROJECTILE_MESSAGES[part.get("Message")])
        for blueprint, (title, message) in MERCHANT_DISCOVERIES.items():
            obj = root.find(f"object[@Name='{blueprint}']")
            part = obj.find("part[@Name='SecretObjectTalk']")
            if part is None:
                part = ET.SubElement(obj, "part", Name="SecretObjectTalk")
            part.set("text", title + "〔第2轮〕")
            part.set("message", message + "〔第2轮〕")
        for blueprint, (part_name, gospel) in CODA_ITEM_GOSPELS.items():
            part = root.find(f"object[@Name='{blueprint}']/part[@Name='{part_name}']")
            if part is None or "entity@elements[random]" not in part.get("Gospel", ""):
                raise ValueError(f"Missing the inherited Coda query for {blueprint}")
            part.set("Gospel", gospel + "〔第2轮〕")
    elif root.tag == "sparkingbaetyls":
        for reward in root.findall("rewards/reward"):
            reward.set("Load", "Merge")
    elif root.tag == "strings":
        if harmony_preview:
            # Harmony translates the chosen ruins words at display time. Keep the
            # original pool draws and word boundaries used by RuinsNamePatch.
            for node in root.findall(f"string[@Context='{RUINS_NAME_CONTEXT}'][@QudL10nScoped='true']"):
                reviewed = LEGACY_RUINS_NAME_FRAMES.get(node.get("ID"))
                if reviewed is not None and node.get("Value", node.text) == reviewed:
                    root.remove(node)
            # Dimension renderers localize the name after generation. Preserve
            # the stock article in the name stored by both native producers.
            frame = "the =spice:extradimensional.dimensionNames.!random|title="
            for context in ("DimensionManager dimension.name", "DimensionManager faction.dimensionName"):
                node = root.find(f"string[@Context='{context}'][@ID='{frame}']")
                if node is not None and node.get("Value", node.text) == frame.removeprefix("the "):
                    root.remove(node)
        for key, label in (("Unbound", "未绑定"), ("NeedUIContext", "按键暂不可用")):
            ET.SubElement(root, "string", Context="QudL10n.Keybind.Availability", ID=key,
                          Value=label + "〔第2轮〕", QudL10nScoped="true")
        mutation_details = {"CharacterStatusScreen MutationDetails": "=mutation.details=",
                            "CharacterStatusScreen MutationDetailsShort": "=mutation.details:short="}
        for context, key in mutation_details.items():
            [node] = [item for item in root.iter("string") if (item.get("Context"), item.get("ID")) == (context, key)]
            text = node.get("Value", node.text)
            if not text or text.count(key) != 1:
                raise ValueError(f"Missing the original mutation details alias: {context}")
            localized = text.replace("=mutation.details", "=mutation.reviewZhDetails")
            if "Value" in node.attrib:
                node.set("Value", localized)
            else:
                node.text = localized
        follower_audible = "Physics Hurt Follower Audible AutoAct Interrupt 'because' (clause)"
        follower_source = "you hear =object.the.name:baseOnly= being injured =object.to.the.direction="
        navigation_delta = {
            "MultiNavigationBonus LostIncreased ": ("提高 =min.range:～:ascending#max=%", "=min.reviewZhNavigationDelta:negated#max="),
            "MultiNavigationBonus LostRandom ": ("的相对变动为 =min.range:～#max=%", "=min.reviewZhNavigationDelta#max="),
        }
        saving_list = root.find(".//string[@Context='Saving Throw Vs (List)'][@ID='List']")
        if saving_list is not None:
            text = saving_list.get("Value", saving_list.text)
            saving_list.set("Value", text.removesuffix("〔第2轮〕") + "〔第2轮〕")
            saving_list.set("QudL10nScoped", "true")
            saving_list.text = None
        for node in root.iter("string"):
            if (node.get("Context"), node.get("ID"), node.get("QudL10nScoped")) == (follower_audible, follower_source, "true"):
                node.set("Value", "你听见=object.to.the.direction:reviewZhLocation==object.name:baseOnly=受伤的声响〔第2轮〕")
            context = node.get("Context", "")
            if (context, node.get("ID")) == (STASIS_APPEARANCE,
                    "=subject.A.name= =subject.verb#appearVerb= =appearExtra==endmark="):
                node.set("Value", stasis_appearance_caption(node.attrib["Value"]))
            if (context, node.get("ID"), node.get("QudL10nScoped")) == ("Cookbook Finalize Name", "{{g|=name|title=}}", "true"):
                node.set("Value", "{{g|《=name|reviewZhWithoutMark|reviewZhBookTitle=》}}〔第2轮〕")
                node.text = None
            if context == "QudL10n.LOC-002784" or (context == "QudL10n.LOC-003388" and node.get("ID") != "You ate =foodName=."):
                node.set("Value", node.attrib["Value"] + "〔第2轮〕")
            if context == "QudL10n.LOC-001255" and not node.attrib["ID"].startswith("{{K|What you understood"):
                node.set("Value", node.attrib["Value"] + "〔第2轮〕")
            if context == "QudL10n.LOC-014676" and node.attrib["ID"] in (
                    "=moduleName==moduleIs= full.", "=moduleName==moduleIs= empty.", "You have no tonics to load."):
                text = node.attrib["Value"].replace("已清空。", "里没有注射器。")
                node.set("Value", text + "〔第2轮〕")
            if context in ("QudL10n.LOC-001546", "QudL10n.LOC-002257", "QudL10n.LOC-002282", "QudL10n.LOC-002723", "QudL10n.LOC-002917") or (
                    context == "QudL10n.LOC-001903" and not node.attrib["ID"].startswith("You woke")):
                text = node.attrib["Value"]
                if context == "QudL10n.LOC-002723":
                    text = text.replace("又赐给它=trait=", "又让它=trait=")
                node.set("Value", text + "〔第2轮〕")
            if (context, node.get("ID")) == ("QudL10n.LOC-011649", "mural of =playerName="):
                node.set("Value", node.attrib["Value"] + "〔第2轮〕")
            if (context, node.get("ID")) == ("QudL10n.LOC-014746", "That is out of range! (=range= squares)"):
                node.set("Value", "目标超出斥责范围（最远 =range= 格）。〔第2轮〕")
            if context == "QudL10n.LOC-010914":
                node.set("Value", node.attrib["Value"] + "〔第2轮〕")
            if context.startswith("QudL10n T300-058 DeathJournal sunder:"):
                node.set("Value", node.attrib["Value"].replace("=day|reviewZhDateSuffix=", "=reviewZhMonthDay=") + "〔第2轮〕")
            if context == "QudL10n T300-058 DeathJournal initial-quit":
                node.set("Value", node.attrib["Value"] + "〔第2轮〕")
            if (context, node.get("ID")) == ("QudL10n.LOC-011545", "=ownerName|possessive= =colorOpen==partName==colorClose="):
                node.set("Value", node.attrib["Value"].replace("=part.name:reviewZh=", "=partName=") + "〔第2轮〕")
            if node.get("Context") in SULTAN_VISIT_CONTEXTS and node.get("QudL10nScoped") == "true":
                node.set("Value", sultan_visit_caption(node.attrib["Value"]))
            if node.get("QudL10nScoped") == "true":
                for prefix, (original, revised) in navigation_delta.items():
                    if context.startswith(prefix):
                        text = node.attrib["Value"]
                        if text.count(original) != 1:
                            raise ValueError(f"Missing the original navigation range: {context}")
                        node.set("Value", text.replace(original, revised) + "〔第2轮〕")
        for key, text in (("Increase", "提高 =range=%"), ("Adjustment", "的相对变动为 =range=%")):
            ET.SubElement(root, "string", Context="QudL10n.WorldExploration.NavigationDelta", ID=key,
                          Value=text + "〔第2轮〕", QudL10nScoped="true")
        for node in root.findall(".//string[@Context='QudNativeReview CustomDeathMessage Value']"):
            if node.get("ID") == "{{W|=subject.T= =verb:dissipate= into a cloud of reproductive spores.}}":
                node.set("Value", node.attrib["Value"] + "〔第2轮〕")
        for node in root.findall(".//string[@Context='QudL10n.LOC-004454']"):
            text = node.attrib["Value"].replace("=newPart.name:reviewZh=", "=newPart.name|reviewZhSlot=")
            text = text.replace("一组=newPart.name|reviewZhSlot=", "=newPart.name|reviewZhSlot|reviewZhChimericGroup=")
            node.set("Value", text.replace("上长出了一个", "上新长出了") + "〔第2轮〕")
    elif root.tag == "statistics":
        ego = root.find("statistic[@Name='Ego']")
        if ego is not None:
            for title, name in (("displayTitle", "displayName"), ("displayTitleSingular", "displayNameSingular")):
                label = ego.findtext(name)
                if label and ego.find(title) is None:
                    ET.SubElement(ego, title).text = label
    # Data files sort by descending priority within a mod. The base translation
    # must load before this project's incremental overlays (default -1000).
    root.set("LoadPriority", "-900")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
