"""Track the archived round-two coverage cohort against the staged Harmony build."""

import argparse
import csv
from base64 import b64decode
from collections import Counter
import hashlib
import json
from pathlib import Path
import re
from tempfile import NamedTemporaryFile
from xml.etree import ElementTree as ET

from reconcile_harmony_coverage import AUDIT, DEFAULT_RELEASE, MARKUP, ROOT, caller_name, complete_chinese, csv_bytes, csv_rows, reconcile
from catalogs.ability_lifecycle_catalog import SCOPE as ABILITY_SCOPE, TUTORIAL_APPENDIX
from catalogs.chronicle_spice_catalog import MEAL_SITES
from catalogs.journal_note_catalog import ABANDON_HOPE_ENTRY, BUDDED_CLONE_ENTRY, BUDDED_CLONE_GOSPEL
from catalogs.liquid_notice_catalog import TONGUE, TONGUE_MESSAGE
from catalogs.map_secret_catalog import MAP_SECRET_REVISIONS
from catalogs.native_template_catalog import value
from catalogs.place_catalog import SCOPE as PLACE_SCOPE
from catalogs.quest_catalog import CLEAN, part
from catalogs.remaining_notice_catalog import FOOD_BLUEPRINT_FLAVOR
from catalogs.special_death_catalog import ARCHIVED_DAMAGE_VARIANTS, DAMAGE, DAMAGE_FIELDS, DAMAGE_TYPES_XML, GAS_TYPES
from catalogs.standalone_resources import CODA_ITEM_GOSPELS, PROJECTILE_MESSAGES, PROJECTILE_STOCK_MESSAGES
from catalogs.status_notice_catalog import ARCHIVED_EFFECT_TITLE_GAPS, ARCHIVED_EFFECT_TITLE_TERMS, MARK, SCOPE as STATUS_SCOPE, TWO_HEADED, TWO_HEADED_FORM
from catalogs.upstream_lookup_catalog import DIMENSION_SCOPE, FAKED_DEATH_PACT

COHORT = "已有覆盖，第2轮证实"
PENDING = "待核对"
VERIFIED = "证实现有覆盖"
NEW = "新补丁离线通过"
PRESERVED = "按归档保留原值"
NO_DISPLAY = "已核实原路径无输出"
DOOR_PROBE = "Door notices: eight original failure branches with localization, colored names, popup and silent routes."
DOOR_UNLOCK_PROBE = "Door unlock callbacks: all three original notices, localized pronouns, open state, popup and silent routes."
DOOR_SITES = {
    "open-rule": ("LOC-003426", "PANEL-0600A29E-00BB"),
    "open-phase": ("LOC-003427", "PANEL-0600A29E-012C"),
    "open-flight": ("LOC-003428", "PANEL-0600A29E-01A6"),
    "unlock-distance": ("LOC-003429", "PANEL-0600A29E-02B7"),
    "unlock-key": ("LOC-003430", "PANEL-0600A29E-057D"),
    "close-rule": ("LOC-003431", "PANEL-0600A2A3-0049"),
    "close-actor": ("LOC-003432", "PANEL-0600A2A3-00CE"),
    "close-obstruction": ("LOC-003433", "PANEL-0600A2A3-015C"),
}
THIRST_PROBE = "Thirst: actual local and travel warnings, original health and death state, and red companion notices."
THIRST_SITES = {
    "LOC-003244": ("PANEL-06009D40-0681", "两栖角色脱水时命中原中文弹窗。核对停止旅行、不重复提示、生命值和缺水死因。"),
    "LOC-003245": ("PANEL-06009D40-06A2", "非两栖角色缺水时命中原中文弹窗。核对停止旅行、不重复提示、生命值和缺水死因。"),
    "LOC-003251": ("PANEL-06009D4A-01AF", "原高优先级弹窗保留伙伴名称、红色、饮水或浇水条件及提醒冷却。"),
    "LOC-003252": ("PANEL-06009D4A-01B9", "原低优先级日志保留伙伴名称、红色、饮水或浇水条件及提醒冷却。"),
}
SUNDER_PROBE = "Sunder Mind: actual three circulatory causes, the initial lookup, damage flags, penetration and bilingual rendering."
SUNDER_DEATH_PROBE = "Sunder Mind death: original final-tick player and observer channels, three circulatory causes and four dated journal variants."
SUNDER_TICK_DETAIL = "心灵撕裂结算的两条玩家弹窗和旁观日志已双语核对，保留可见性、伤害和结算顺序。爆头纪事复用归档日期模板。"
SUNDER_BLEED_DEATH_DETAIL = "原鼻出血、处理器泄漏和脑出血均通过真实伤害和死亡纪事调用，保留原死因、伤害和日期。"
SUNDER_TICK_OUTLETS = {
    "LOC-005793": ("PANEL-0600C9A9-0255", "XRL.UI.Popup::Show", "SunderMind death by head explode pt.1"),
    "LOC-005794": ("PANEL-0600C9A9-0274", "XRL.UI.Popup::Show", "SunderMind death by head explode pt.2"),
    "LOC-005795": ("PANEL-0600C9A9-02D2", "XRL.World.IComponent`1::AddPlayerMessage", "SunderMind head explode witnessed"),
}
SUNDER_SITES = {
    "LOC-016439": ("PANEL-0600C9AA-002D", "psychic attack", "原方法在三个生理分支前均命中中文初始查表，随后按原规则由具体伤因覆盖。"),
    "LOC-016440": ("PANEL-0600C9AA-008A", "nosebleed", "原鼻出血伤因进入实际受伤日志和死亡原因。"),
    "LOC-016441": ("PANEL-0600C9AA-00F2", "processor leak", "原机器处理器泄漏伤因进入实际受伤日志和死亡原因。"),
    "LOC-016442": ("PANEL-0600C9AA-014F", "hemorrhage", "原脑出血伤因进入实际受伤日志和死亡原因。"),
    "LOC-015491": ("PANEL-0600C9AD-026C", "blast", "原精神攻击日志命中中文参数模板，双语回放核对穿透、着色、实际伤害和所有者。"),
}
BLACK_MOTE_PROBE = "Black Mote: original deflection and teleport, XML and raw sources, visibility, markup and action order verified."
BLACK_MOTE_SITES = {
    "LOC-015554": ("PANEL-0600A73F-0099", "原远程拦截事件对配置字段查表，保留扣能、可见性和销毁投射物的先后。"),
    "LOC-015555": ("PANEL-0600AC2B-0069", "原受击传送输出对配置字段查表，弹窗去色、日志留色，保留目的地判定和传送请求。"),
    "LOC-015565": ("PANEL-NARRATIVE-XML-Items.xml:Black Mote:CancelRangedAttacks.Message",
                   "原拦截事件实际消费独立包黑微粒字段及原版英文键，两个来源产出同一完整译文。"),
    "LOC-015566": ("PANEL-NARRATIVE-XML-Items.xml:Black Mote:RandomLongRangeTeleportOnDamage.Message",
                   "原传送分支实际消费独立包黑微粒字段及原版英文键，两个来源产出同一完整译文。"),
}
AND_LIST_PROBE = "List display: six original list variants, with both serial flags."
AND_LIST_SITES = {
    "LOC-019640": ("PANEL-06004420-0055", "原 MakeAndList 双语回放验证三项使用顿号，保留首末项颜色、顺序及英文串列逗号。"),
    "LOC-019641": ("PANEL-06004420-0085", "原 MakeAndList 双语回放验证项内英文逗号和中文顿号均触发中文分号。"),
    "LOC-019642": ("PANEL-06004420-00D6", "原 MakeAndList 双语回放验证中文用‘与’直接连接末项，英文保留原复合追加。"),
}
DEVICE_STATUS_PROBE = "Standalone device status: seven native phrases through energy and discharge notices, and original hidden or visible boot readouts."
DEVICE_STATUS_SITES = {
    "LOC-015677": ("PANEL-0600A570-0038", "原状态入口返回带 K 色的无燃料词组，独立包在能量与放电供弹两条原整句中均调用同一译文。"),
    "LOC-015679": ("PANEL-0600A570-0061", "原状态入口返回带 K 色的已关闭词组，独立包在能量与放电供弹两条原整句中均调用同一译文。"),
    "LOC-015680": ("PANEL-0600A570-008C", "原状态入口只在无预热组件或预热可察觉时返回蓝色预热词组。独立包两条供弹原句都保留此分支。"),
    "LOC-015681": ("PANEL-0600A570-009C", "原状态入口在其他故障或预热不可察觉时返回红色无法运作词组。两条供弹原句保留颜色和英文回退。"),
}
FIXIT_PROBE = "Repair spray identification: the stock Examiner produces the second popup after repair and consumption only once."
FIXIT_SITE = "PANEL-0600949B-02D3"
WORLD_SECRET_PROBE = "World builder secrets: original lairs, forts, villages, static encounters, Great Machine draws, caravans, biomes, bracelet and weep."
WORLD_SECRET_SITES = {
    "LOC-020549": ("PANEL-06006D2D-009E", "oboroqoru"),
    "LOC-020550": ("PANEL-06006D2F-0072", "shug-mouth"),
    "LOC-020551": ("PANEL-06006D2F-0558", "shug-cradle"),
    "LOC-020552": ("PANEL-06006D30-0075", "qasqon"),
    "LOC-020553": ("PANEL-06006D31-0075", "rermadon"),
    "LOC-020554": ("PANEL-06006D32-00A9", "agolgot"),
    "LOC-020555": ("PANEL-06006D33-00A9", "bethsaida"),
    "LOC-020556": ("PANEL-06006D34-0246", "mamon"),
    "LOC-020557": ("PANEL-06006D38-04CE", "bey-lah"),
    "LOC-020558": ("PANEL-06006D39-01DE", "hydropon"),
    "LOC-020559": ("PANEL-06006D3A-007D", "hamilcrab"),
    "LOC-020560": ("PANEL-06006D3F-00EA", "skref"),
    "LOC-020561": ("PANEL-06006D3F-029A", "phyta"),
    "LOC-020562": ("PANEL-06006D3F-03C0", "isner"),
    "LOC-020563": ("PANEL-06006D3F-0474", "gyl"),
    "LOC-020564": ("PANEL-06006D40-0082", "caravan"),
    "LOC-020565": ("PANEL-06006D40-0158", "kindrish"),
    "LOC-020566": ("PANEL-06006D40-04BE", "weep"),
    "LOC-020567": ("PANEL-06006D5C-00AA", "shield-bearer"),
    "LOC-020568": ("PANEL-06006D5D-0078", "snapjaw-fort"),
}
WORLD_BIOME_SITES = {"LOC-020601": "Fungal", "LOC-020602": "Slimy", "LOC-020603": "Tarry", "LOC-020604": "Rusty"}
MERCHANT_LAIR_PROBE = "Merchant lairs: original builder used five native merged tags and the ordinary fallback, preserving notes, encounters and placement."
MERCHANT_LAIR_SITES = dict(zip((f"LOC-{num:06d}" for num in range(20612, 20617)),
                              ("BaseMerchant", "Scribe", "Chef", "IchorMerchant", "Gutsmonger")))
JOURNAL_TAB_PROBE = "Standalone journal tabs: stock filter keys, seven translated captions, dynamic history terms, and observation reveal."
HISTORIC_JOURNAL_PROBE = "Historic journal: original Roman identity, three ordinals, three fixed villages, missing names and original reveals."
JOURNAL_TAB_SITES = {
    "LOC-015745": ("PANEL-0600D4EF-0005", "保留 Locations 原筛选键。独立包实际页签和各类地图揭晓日志均使用‘地点’。"),
    "LOC-015746": ("PANEL-0600D4EF-0019", "保留 Gossip and Lore 原筛选键。独立包实际页签及见闻首次揭晓事件均使用‘传闻与见闻’。"),
    "LOC-015747": ("PANEL-0600D4EF-0023", "保留 Sultan Histories 原筛选键。独立包实际页签及苏丹纪事使用‘苏丹史’，同时双语验证自由民与瑞舍夫动态页签。"),
    "LOC-015748": ("PANEL-0600D4EF-002D", "保留 Village Histories 原筛选键。独立包实际页签和村庄纪事的首次揭晓事件均使用‘村庄史’。"),
}
STOCK_LIQUID_ACTION_PROBE = "Stock liquid actions: original block outputs, stopping and temporary liquids, both constructor phrases, and visible or silent dousing."
STOCK_LIQUID_ACTION_SITES = {
    "LOC-002524": ("PANEL-06009163-019B", "实跑原饮用临时液体分支，清空容器并写入冒泡日志，原界面与后续处理条件保持一致。"),
    "LOC-002526": ("PANEL-06009163-0367", "原饮用分支按组分顺序遇到拒绝后提前退出。累积的中文味觉正文进块弹窗，空正文静默，容器容量不变。"),
    "LOC-002527": ("PANEL-06009163-049A", "双语实跑饥饿、口渴和两项同时改变的块弹窗。原顺序先饥渴值再食物状态，NPC 不弹窗，无变化时始终只显示已有味觉正文。"),
    "LOC-002561": ("PANEL-060091C6-0501", "实跑玩家给自己泼洒一或三特拉姆淡水的原弹窗及日志标志，保留第二人称、色标和后续接触调用。"),
    "LOC-002562": ("PANEL-060091C6-05D8", "实跑可见及不可见 NPC 给自己泼洒一或三特拉姆的日志，保留带色角色名、数量和不可见静默。"),
    "LOC-015882": ("PANEL-06003C63-0006", "使用 WaterHydration 原构造默认模板实跑两栖玩家饮用。弹窗保留‘自己’并先于清爽感和口渴状态。"),
    "LOC-015883": ("PANEL-06003C63-0011", "使用 WaterHydration 原构造默认清爽提示实跑纯水和混合液体。双语保留纯水辨别、实际补水和输出先后。"),
}
CONVERSATION_TAKE_LIQUID_PROBE = "Take liquid: original Klanq conversation XML, refusal popup and confirmed twenty-dram consumption."
GOLEM_MATERIALS_PROBE = "Golem materials: standalone Klanq dialogue refusal, original mound lookup and three-day build dispatch."
CONFIGURED_DEATH_PROBE = "Configured death: native Klanq blueprint inheritance, visible NPC death log, precedence and stock silence."
AUTOEXPLORE_DISPATCH_PROBE = "Autoexplore dispatch: original blocked, cyclic and stalled FindAutoexploreStep exits."
AUTOEXPLORE_DISPATCH_DETAIL = ("原版 FindAutoexploreStep 的堵塞、绕圈和停滞分支均进入原 AutoAct。"
                               "既有中文层翻译显示原因，双语回放保留存储原因、回合、通道、颜色和自动行动停止条件。")
CHIMERIC_GROWTH_PROBE = "Chimeric growth: stock eligible anatomy, singular/plural/mass, player and NPC text, silent growth and attachment order."
CHIMERIC_GROWTH_SCOPE = "QudL10n.LOC-004454"
CHIMERIC_GROWTH_KEY = "=partReference= grows out of =possessive= =attachmentName=!"
CHIMERIC_GROWTH_DETAIL = ("原版可抽取的嵌合肢体均经实际增生调用回放，单数、成组和物质三种句式从内置中文层渲染。"
                          "双语回放保留玩家及非玩家分支、静默条件、挂接和随机状态。")
DEATH_HEADING_PROBE = "Death heading: standalone original popup, illustrated title, native log and checkpoint choice order."
DEATH_HEADING_DETAIL = ("原版死亡弹窗无图时把内置标题写进正文和日志，有图时保留独立标题。"
                        "双语回放通过标题开关、音效、回档菜单的两种排序和原恢复请求。")
WATER_CURSE_LOG_PROBE = "Water curse log: standalone localized header and faction rows through native Popup.Show."
WATER_CURSE_LOG_DETAIL = ("原破誓事件经既有 Header 和 Body 资源，按原顺序附加两条带颜色的派系声望并由原弹窗写入日志。"
                          "双语回放实扣相同声望，隐藏与仇视派系跳过，重复事件静默。")
FINALE_REWARD_PROBE = "Finale reward: original grant and popup with ordinary items, three scrap rows and an appended disk."
FINALE_REWARD_DETAIL = ("原调查结案回放命中既有奖励标题、三条数量模板和最终弹窗。"
                        "双语核对普通奖励、部件数量、数据盘追加和给物品顺序。")
FINALE_REWARD_SCOPE = "QudL10n.LOC-001658"
FINALE_REWARD_HEADING = "In return for your service, you receive:\n"
FINALE_SCRAP = ("failed energy relay", "fried processing core", "cracked robotics housing")
TONGUE_ON_EAT_PROBE = "Tongue on eat: original stored template, native colored body slot and random selection, visibility and exit."
TONGUE_ON_EAT_DETAIL = ("共用食用提示恢复原部位参数，实跑单脸、左右脸随机选择与无脸时的躯干回退。"
                        "保留原字段、角色名、日志及可见性、玩家退出界面行为和两套随机序列。")
TONGUE_ON_EAT_SITES = {"LOC-014510": ("PANEL-0600A1D9-0032", TONGUE_ON_EAT_DETAIL),
                       "LOC-014528": ("PANEL-0600A1D9-0023", TONGUE_ON_EAT_DETAIL)}
GREAT_MACHINE_SITES = dict(zip((f"LOC-{loc:06d}" for loc in range(20608, 20612)),
                               (f"{item} from the Great Machine" for item in ("Flange", "Sail", "Gear", "Gauge"))))
PURE_WATER_PROBE = "Pure water name: native pure and mixed names, original primary recalculation, and isolated defensive naming branch."
CLASSIC_SKILL_MENU_PROBE = "Native classic skill menu: original skill and power detail popups, accepted purchases and exact point deductions, and both refusals."
CLASSIC_SKILL_MENU_SITES = {
    "LOC-006336": ("PANEL-0600D565-0CDD", "补齐共用的中文属性简称解析后，原窄屏技能窗口可按详情键打开斧技能说明弹窗。双语核对原节点、日志标志、关闭和点数不变。"),
    "LOC-006337": ("PANEL-0600D565-0D05", "补齐共用的中文属性简称解析后，原窄屏技能窗口可选中劈裂并打开能力说明弹窗。实跑原购买扣费、两种拒绝和英文回退。"),
}
NATIVE_TELEPORT_PROBE = "Native teleport notices: cell departure and arrival, cross-zone popup, actual movement, rejection and visibility."
NATIVE_ABILITY_ACQUISITION_PROBE = "Native ability acquisition: original popup, first-use tutorial and binding states, unchanged ability identity, and silent branches."
NATIVE_ABILITY_ACQUISITION_SITES = {
    "LOC-002839": ("PANEL-060097F1-0201", "原 AddAbility 实跑新增能力弹窗及日志选项。带色能力名称为中文，原命令、分类、存储名称保持一致，静默和 NPC 不弹窗。"),
    "LOC-015885": ("PANEL-060097F1-019C", "保留原能力获得模板及取用点。实际弹窗填入带色中文能力名称，原能力身份、命令和分类不变。"),
    "LOC-015886": ("PANEL-060097F1-01DE", "原 AddAbility 仅在接触主动能力菜单不足三次时附上原教程。独立包实际读取原生按键模板，双语验证单键、组合键及未绑定。"),
}
CALL_TO_ARMS_WARNING_PROBE = "Call to Arms warnings: all three native popups, player markup and order before stock interruption, faction goals and power."
CALL_TO_ARMS_BREACH_PROBE = "Call to Arms breach: the original spawn branch used the native collapse popup before the shaft and shake, and normal arrival stayed silent."
CALL_TO_ARMS_WARNING_SCOPE = "QudL10n.RightPanelLog.CallToArms.WarningName"
CALL_TO_ARMS_WARNING_FRAME = "Otho yells, '{{W|=name=! Come back here!}}'"
CALL_TO_ARMS_WARNING_SITES = {
    "LOC-001136": ("PANEL-06006E6A-0031", "原首个地震警告按原生键取内置译文，仍先于尘土警告和奥索喊话。双语核对弹窗选项、中断和电力顺序。"),
    "LOC-001137": ("PANEL-06006E6A-0050", "原第二个尘土警告按原生键取内置译文，仍在地震警告和奥索喊话之间。双语核对弹窗选项、派系目标与电力。"),
}
HOSTILE_SPOTS_PROBE = "Hostile spots: four stock sensors, both visibility and notification modes, threat colors, and inactive silence."
BURNING_ILLNESS_PROBE = "Burning and illness lifecycle: native activity interruption, colored logs, popup, recovery, and silent branches."
SLEEP_LIFECYCLE_PROBE = "Sleep lifecycle: stock organic and robot apply, remove, manual and emergency wake, visibility and state."
EXAMINER_PROGRESS_PROBE = "Examiner progress: original before and after snapshots, variant disposal, knowledge, and popup choices."
CONFIGURED_PHASE_PROBE = "Configured creature phases: original HP gates, action before log, visible and hidden output, and offspring placement."
TRAUMA_PLATE_PROBE = "Trauma plate configuration: native stock and bundled lethal and severe damage, threshold and cleanup order."
CONFIGURED_PHASE_SITES = {
    "LOC-003149": ("PANEL-06009C27-00E5", "原转阶段伤害事件在 PhaseAction 后、可见且消息非空时显示中文。"),
    "LOC-015861": ("PANEL-NARRATIVE-XML-Creatures.xml:BaseNephal:NephalProperties.PhaseMessage", "原 BaseNephal 的 Beam 阶段显示晶壳分形译文。"),
    "LOC-015862": ("PANEL-NARRATIVE-XML-Creatures.xml:Bethsaida:NephalProperties.PhaseMessage", "原 Bethsaida 的 Split 阶段显示镜面晶壳译文。"),
    "LOC-003212": ("PANEL-06009D2F-0050", "原死亡分裂方法查表后显示中文，保持先日志后出生顺序，其他配置和动态原生译文按原方式渲染。"),
    "LOC-015716": ("PANEL-NARRATIVE-XML-Creatures.xml:Conjoined Girshling:SplitOnDeath.Message", "原连体幼体的蓝图分裂提示已进入中文日志，仍生成两只幼体。"),
}
TRAUMA_PLATE_SITES = {
    "LOC-003882": ("PANEL-0600AA6F-0118", "原 LifeSaver 选择致命或重创日志，先输出防护和耗尽提示，再销毁护板。"),
    "LOC-015864": ("PANEL-NARRATIVE-XML-Items.xml:ReactiveTraumaPlate:LifeSaver.LethalMessage", "原创伤护板致命防护字段和合并 XML 字段均实际送到同一完整译文。"),
    "LOC-015865": ("PANEL-NARRATIVE-XML-Items.xml:ReactiveTraumaPlate:LifeSaver.MaxHitpointsThresholdMessage", "原创伤护板血量阈值字段和合并 XML 字段均实际送到同一重创译文。"),
}
CONFIGURED_COMBAT_PROOF = "原版 DLL 双语回放确认。"
EXAMINER_PROGRESS_SITES = {
    "LOC-002645": ("PANEL-06009370-0051", "原 MakeUnderstood 在完全辨认前保留旧名。中文弹窗依据辨认前后名字相同或不同选用对应句式。"),
    "LOC-002648": ("PANEL-06009372-0053", "原 MakePartiallyUnderstood 部分辨认与记忆提示均使用完整中文，保留鉴定程度和原物品颜色。"),
    "LOC-002660": ("PANEL-06009377-050E", "原 ResultPartialSuccess 普通分支的同名、改名及达到完全辨认的弹窗均显示中文，NPC 仍静默。"),
    "LOC-002657": ("PANEL-06009377-0375", "原 ResultPartialSuccess 的两种特殊变体辨认弹窗使用中文，临时样品仍按原方式清理。"),
    "LOC-002663": ("PANEL-06009378-0094", "原普通鉴定失败弹窗显示完整中文和物品标色，未增加理解程度。"),
    "LOC-002666": ("PANEL-06009379-0072", "原混乱误判弹窗显示完整中文和物品标色，未改变物品理解程度。"),
}
SLEEP_LIFECYCLE_SITES = {
    "LOC-015458": ("PANEL-060082B1-0120", "原 Asleep.Apply 的玩家、可见旅伴入睡和机械休眠显示中文，保留标色、DV、回合消耗及不可见静默。"),
    "LOC-015459": ("PANEL-060082B2-009D", "原 Asleep.Remove 的自然醒和退出睡眠模式显示中文，恢复 DV，隐蔽旅伴保持静默。"),
    "LOC-015460": ("PANEL-060082BD-02DD", "原交互的摇醒、按压启动面板和缺少维修技能弹窗均使用中文，保留技能门槛、行动消耗和输出顺序。英文原模板的机械唤醒占位符缺陷原样复现。"),
    "LOC-015461": ("PANEL-060082C1-010C", "原受伤与 WakeUp 事件均显示中英文对应的紧急唤醒提示，保持同回合屏蔽、眩晕和清除效果。"),
}
BURNING_ILLNESS_SITES = {
    "LOC-014330": ("PANEL-06008392-004F", "原 Burning.Apply 在玩家着火时中止探索，黄字日志读取现有中文原因。"),
    "LOC-014331": ("PANEL-06008392-0137", "原 Burning.Apply 的可见与仅可听见分支均使用中文原因，保留旅伴标色、方向和威胁指示。"),
    "LOC-015552": ("PANEL-06008A1D-0017", "原无参 Ill 构造函数读取中文默认中毒消息，Apply 发送红字日志，重复效果只续时。"),
    "LOC-015328": ("PANEL-06008A24-002D", "原 Ill.Remove 读取中文恢复消息，保留绿色日志或弹窗和非玩家静默。"),
}
TWO_HEADED_REASONS_PROBE = "Two-Headed reasons: original singular, plural and companion logs, named effect colors, and both unspecified-state fallbacks."
NATIVE_BAETYL_REWARD_PROBE = "Native Baetyl rewards: original language index and merge preserve all reward fields, and six configured descriptions reach the actual demand popup."
NATIVE_BAETYL_REWARD_SITES = dict(zip((f"LOC-{loc:06d}" for loc in range(16383, 16391)),
                                     ("MeleeWeapon", "Armor", "MissileWeapon", "Artifact", "AttributePoints", "MutationPoints",
                                      "SkillPoints", "Reputation")))
NATIVE_BAETYL_REWARD_DETAIL = ("自带 SparkingBaetyls.xml 改用原生 Merge，保留原物品生成、权重、点数及派系条件。"
                              "该奖励中文描述经 GetRewardDescription 进入原索要弹窗，中英文回放通过。")
WARM_STATIC_POINTS_PROBE = "Warm static drink: native MP and SP tables reach the original success popup, with paired random, player visual and NPC silence."
WATER_CLEANING_PROBE = "Water and cleaning: ten original routes with registered liquids, stains, empty-type fallback, hydration, vomit and channel receipts."
WATER_CLEANING_SITES = {
    "LOC-016725": ("PANEL-06008A94-001F", "clean-unknown", "未知液体进入原清洗日志"),
    "LOC-016729": ("PANEL-06008AAB-0017", "clean-stain", "原污渍清除事件登记污渍名称，原清洗日志使用该名称"),
    "LOC-016726": ("PANEL-06008A94-0052", "clean-mixture", "主成分进入原清洗日志"),
    "LOC-016727": ("PANEL-06008A94-007B", "clean-mixture", "次成分进入原清洗日志"),
    "LOC-016728": ("PANEL-06008A94-00C2", "clean-mixture", "余下成分进入原清洗日志"),
    "LOC-003246": ("PANEL-06009D46-007B", "loss-body", "两栖角色失水使用体表提示"),
    "LOC-003247": ("PANEL-06009D46-012C", "loss-throat", "非两栖角色失水使用喉部提示"),
    "LOC-015904": ("PANEL-06009D3C-004F", "vomit-holder", "原呕吐事件取到中文提示"),
    "LOC-015469": ("PANEL-06009D3C-0054", "vomit-holder", "原呕吐事件将同一中文写入消息容器"),
    "LOC-015905": ("PANEL-06009D46-01F9", "vomit-notice", "饮水过量先绑定中文提示再拼接呕吐结果"),
    "LOC-003249": ("PANEL-06009D46-0245", "vomit-notice", "饮水过量原发送调用输出同一合成消息"),
}
PELLET_PROBE = "Desalination: authored and constructor templates, actual identification and application, and original liquid quantities passed."
PELLET_SITES = {
    "LOC-002730": ("PANEL-06009496-03A1", "原鉴定提示在净化结果之后发送"),
    "LOC-011790": ("PANEL-06009497-001C", "原构造器反应模板形成保留液体的提示"),
    "LOC-011791": ("PANEL-06009497-0027", "原构造器蒸发模板形成耗尽液体的提示"),
    "LOC-015702": ("PANEL-NARRATIVE-XML-Items.xml:Desalination Pellet:DesalinationPellet.Message",
                   "独立包蓝图的反应模板经原净化动作实际执行"),
    "LOC-015703": ("PANEL-NARRATIVE-XML-Items.xml:Desalination Pellet:DesalinationPellet.DestroyMessage",
                   "独立包蓝图的蒸发模板经原净化动作实际执行"),
}
ITEM_QUEST_PROBE = "Village specific-item quests: 128 original quest builds with native titles, steps, inventory gates and narrative receipts."
FIND_SITE_PROBE = "Village find-site quests: original generator, both paths, map-note gates, names and seven native quest notices."
FURNITURE_SOURCE_PROBE = "Village furniture sources: standalone native data, both original selectors and all 26 action slots."
NATIVE_EFFECT_NOTICES_PROBE = "Native effect notices: both glotrot cure popups and original adrenaline onset, expiry, modifiers and NPC silence."
SALUM_OBSERVATION_PROBE = "Salum observation: three stock entries, the native conversation reveal, untouched identity and one output."
PAIRED_CONTAINER_CAUSE_PROBE = "Paired containers: all three stock reason arguments use the shared cause, with Die and Destroy displays verified."
BUDDED_CLONE_PROBE = "Budded clone notices: original popup and journal order, visible parent and clone logs, hidden and invalid silence."
BUDDED_CLONE_JOURNAL_FIXES = {
    "LOC-001141": ("", "原克隆纪事改用中文日期参数。原回合实跑每月首日、月中节和十六日，英文日期、显示顺序和纪事标志保持一致。"),
    "LOC-016948": ("PANEL-06006EE5-011B", "原克隆圣传保留有颜色的地标名称和角色名，去除地标内嵌批次标记，双语原调用回放通过。"),
}
PRECOG_REVERT_PROBE = "Precognition revert: shared stock key, manual and near-death log, original load request and cancellation."
AMBIENT_STABILIZATION_PROBE = "Ambient stabilization: original zone activation and end turn, initial popup, effect request and repeat silence."
SPONTANEOUS_COMBUSTION_PROBE = "Spontaneous combustion: original seeded trigger, heat request, movement stop, colored subject and silent branches."
HIT_VOMIT_VOLUME_PROBE = "Hit-induced vomit volume: stock putrid XML and native drink components reached the no-volume builder before logging."
DEPARTED_STARSHIP_PROBE = "Departed starship: original takeoff sets the blocker, player popup and unchanged entrance status."
RIFLE_RELOAD_PROBE = "Rifle reload notices: real alternate-fire events, native failure priority, both bindings, sound and uninterrupted firing choice."
COOKING_TRIGGER_PROBE = "Cooking trigger outlet: original protective effect, player and NPC notifications, null stop and empty continuation."
COOKING_FIXED_PROBE = "Cooking fixed notices: native transformation popups, repeat gate, base constructor and seven fresh meal effects."
INVALID_REDEMPTION_PROBE = "Invalid code redemption: both stock async entry points used the native getter and stopped before downloads."
SAVE_FAILURE_PROBE = "Save failure notification: original diagnostic and three backup routes reach the scoped async popup in order."
OLD_SAVE_WARNING_PROBE = "Old-save warning: both original state machines call the shared stock template, and its runtime text preserves the version and markup."
LOAD_ERROR_POPUP_PROBE = "Load error popups: original corrupt, mod, older and newer format branches, with popup and silent variants."
FIXED_MUTATION_PROBE = "Fixed mutation text: the original mutation getters reached each binary-matched scoped lookup and preserved English."
MUTATION_LEVEL_PROBE = ": original getters rendered current and preview levels, optional text and configured range and cooldown."
MUTATION_DESCRIPTION_PROBE = ": original getters preserve custom descriptions, liquid markup and saved fields."
NATIVE_MUTATION_ARGUMENT_PROBE = "Native mutation arguments: original beak and horns names, plural variants, and Sunder Mind range reached the mutation templates."
SUNDER_ABILITY_RANGE_PROBE = "Sunder Mind ability: native collected range reached the original ability template, preserving the custom fallback."
MUTATION_DETAILS_PROBE = ": native and test mutation fallbacks reached the original short and full display templates."
ARCHIVE_FIXED_OUTLETS_PROBE = "Archive fixed outlets: both shrine tie branches, four suspect names, secret and gossip selection, and the engulf direction prompt."
ARCHIVE_SKILL_ITEM_PROBE = "Archive skill and item outlets: skill range and duplicate failures, both cancellations, food articles, and elemental rules."
ARCHIVE_TONIC_REPUTATION_PROBE = "Archive tonic and reputation: four sources, phase answer and expiry, five reputation levels and both sanctuary candidate rows."
ARCHIVE_WATER_RITUAL_TAG_PROBE = "Archive water ritual tags: both liquid branches, item and mutation costs, oath, all six skill lessons, four secret bonuses and skill points."
ARCHIVE_EQUIPMENT_RULE_PROBE = "Archive equipment rules: five native modifiers in singular and plural, plus the installed visage and its silent branch."
ARCHIVE_ADAPTIVE_SCOPE_VEHICLE_PROBE = "Archive adaptive scope and vehicle: five phase producers reached the original popups, plus four vehicle power states and silent guards."
ARCHIVE_NAVIGATION_WEAPONS_PROBE = "Archive navigation and weapons: 33 navigation templates, hidden and zero rules, five precision tiers and three horn damage levels."
ARCHIVE_EQUIP_CHARGE_PROBE = "Archive equip charge: 21 native templates, all ordered conditions, both stock charge properties, unknown property, and hidden rule."
NATIVE_MULTI_NAVIGATION_PROBE = "Native multi-navigation: four original terrain selectors, signed ranges and zero endpoint, data-only Chinese rendering and stock English."
MUTATION_HIGHLIGHT_PROBE = "Archived mutation highlight: final rank and both native detail headings, capped and hidden states, and cleared selection."
NATIVE_INVENTORY_FAILURE_PROBE = "Native inventory ability failure: original command, native XML, log color and unrelated command silence."
ARCHIVE_CHARGEN_ATTRIBUTES_PROBE = "Archived chargen attributes: six short labels, unrecognized ID and original score fields."
ARCHIVE_TURRET_TINKER_PROBE = "Archived turret tinker: ability registration and refresh, original direction picker, cancellation and depletion."
ARCHIVE_JUMP_ABILITY_PROBE = "Archived jump names: default, rocket skates, wings and grounded, title refresh, authored identity and recycled events."
ARCHIVE_JUMP_ABILITY_METHODS = {
    "06005258": "原跳跃事件回收时清除本轮的名称身份，复用事件时不会带入上一双火箭滑鞋的身份。",
    "06005259": "跳跃事件保留原中文名称、动词、派发顺序和默认参数，能力同步读取同一次派发的固定身份。",
    "0600AC92": "火箭滑鞋在原优先级、射程和越过生物条件下继续使用中文火箭跳，同步使用稳定的英文身份。",
    "0600CF30": "翅膀通过固定跳跃身份恢复原越障判定，中文名称、禁飞和自定义动作在原事件双语通过。",
    "0600C30F": "原跳跃、火箭跳和自定义动作按固定能力身份更新。仅改显示名时保留能力 ID、命令和冷却。",
}
ARCHIVE_CHARGEN_ATTRIBUTES_DETAIL = "建角的六项属性简称接入归档中文资源。原界面离线核对英文简称、自定义属性、属性值和加点成本。"
REWARD_MENU_PROBE = "Reward and zealot: stock reward menu, item and scrap grants, 4 declamations, dialogue, log and particle channels, audibility, frozen branch and RNG verified."
REWARD_MENU_DETAIL = "原共用奖励选择窗已读取现有中文标题。双语核对选中同一物品，以及允许取消时返回空结果。"
QUEST_STEP_FINISH_DETAIL = "原任务步骤完成弹窗和经验后缀已由现有 Harmony 模板覆盖。双语验证 0、1、25 点经验、彩色名称、弹窗与日志顺序。"
ARCHIVE_SIDE_CATEGORY_PROBE = "Archived side categories: fourteen raw keybinding rows, custom and authored labels, help and options."
ARCHIVE_SIDE_CATEGORY_DETAIL = "左侧栏为仍显示原 ID 的十四个快捷键分类读取归档中文。双语验证帮助、设置、自定义分类和已有标题。"
EFFECT_BOOK_TITLE_PROBE = "Legacy effect book: both empty branches and a visible colored effect reached the original title and page."
EFFECT_BOOK_TITLE_DETAIL = "现有状态册已覆盖三处标题和两处空页提示。原玩家与非玩家空页、可见状态、彩色名称和详情经双语回放通过。"
NATIVE_SCORE_GLYPH_PROBE = "Native score glyph: original score lookup with both ending flags and both stock colored glyphs."
ENDING_SCORE_PROBE = "Ending displays: 21 stock credits, 20 summary fallbacks, score details, entombment, both confirmations, Brightsheol, exit and Coda faction verified."
ENDING_SCORE_DETAIL = "成绩报告沿用原结局旗标和彩色符号。现有补丁已在原成绩生成方法核对终局与普通死亡文字及独立的原始死因。"
ARCHIVE_LOVED_PROBE = "Archived beloved reputation: actual transition, three chronicle frames, one draw and unchanged event popup."
ARCHIVE_LOVED_DETAIL = "达到爱戴时进入原成就、壁画与史诗。沿用原派系、地名、一次品质抽取和延后展开的史诗查询，双语核对阈值和去重。"
ARCHIVE_REPUTATION_EVENT_DETAIL = "原声望事件提供的自定义弹窗正文按原样显示，回放核对原消息顺序与原参数传递。"
ARCHIVE_JOURNAL_GROUP_PROBE = "Archived journal groups: original section assembly, missing Sultan and village, locations and observations, and authored headings."
ARCHIVE_JOURNAL_GROUP_DETAIL = "已在原日志分组代码核对缺失苏丹、村庄、地点与观察、维度分类和自定义分类，保留分组键、展开和条目顺序。"
ARCHIVE_CHAVVAH_PROBE = "Journal notes: seven tab identities, stock observations, caravan create and reveal, Chavvah flags and notices."
ARCHIVE_CHAVVAH_DETAIL = "原查瓦发现和调谐独立加载中文资源。实际地图笔记保留 ID 与类别，发现弹窗引用同一笔记标题，原事件顺序和去重通过。"
ARCHIVE_COMBAT_OUTPUTS = {
    "060089B9": ("LOC-002011", "SemanticSources/060089B9.cs", "Holographic wounds: eight original cases with start/stop order, visibility and analgesia.",
                 "幻觉伤口的原开始日志经现有适配层显示，双语核对单伤口、多伤口、玩家和可见同伴。",
                 ("HolographicBleeding::QudL10nHoloStart(", "HolographicBleeding::BuildRightPanelHoloBleeding(")),
    "060089BA": ("LOC-002037", "SemanticSources/060089BA.cs:8", "Holographic wounds: eight original cases with start/stop order, visibility and analgesia.",
                 "幻觉伤口的原结束日志经现有适配层显示，双语核对镇痛、可见性、单伤口与多伤口。",
                 ("HolographicBleeding::QudL10nHoloStop(",)),
    "06008BD8": ("LOC-002222", "SemanticSources/06008BD8.cs:23", "Archived prone messages: player, named support, companion, hidden branches and original knockdown particle.",
                 "原倒地流程由现有资源覆盖起卧、击倒、支撑物和粒子，验证中英文、可见性及战斗数值。",
                 ("Prone::QudL10nProneTargetMessage(",)),
    "06008D4D": ("LOC-002344", "SemanticSources/06008D4D.cs:13", "Archived shield wall: original named and unnamed shields, both subjects, visibility, veto and duplicate gates.",
                 "原盾墙流程的指名盾牌和普通举盾已有中文，双语核对颜色、可见性、取消及重复触发。",
                 ("ShieldWall::QudL10nRaiseShield(",)),
    "0600CB4C": ("LOC-005901", "SemanticSources/0600CB4C.cs:36", "Archived beam rebound: actual reflection and default refraction, both actors, original path, RNG and visibility.",
                 "原光束反弹走现有反射、折射译文，双语核对角色、光束颜色、路径、可见性和原随机调用。",
                 ("Messaging::EmitMessage(",)),
}
ARCHIVE_RECORD_PROBE = "Reading and eating records: stock first read, stat gain, journal and mural and gospel, order, color and guards."
ARCHIVE_MARKOV_RECORD_PROBE = "Markov books: stock item name, excerpt popup and full pages; cache, special clues, RNG and fallback."
ARC_AVOIDANCE_PROBE = "Electrical arc avoidance: original eight reason and direction branches, hidden alternatives, order, color and popup flags."
ARC_AVOIDANCE_DETAIL = "原放电绕行保留共用模板。八个理由与方向分支的双语实跑保留物品归属、颜色、可见性、伤害和弹窗参数。"
ARC_CHAIN_PROBE = "Chained electrical arcs: two native next hops after invalidation, name, direction, path and damage falloff."
ARC_CHAIN_DETAIL = "补齐前一目标失效后的方位渲染，清理原生方向短语的英文代词。下一跳的可见与隐藏分支均经双语实跑，保留来源名、方位、路径和伤害递减。"
SEVERED_ITEM_PROBE = "Severed limb names: original assignment, both title builders, palette, stored identity and renaming passed."
SEVERED_ITEM_DETAIL = "断肢原生成出口记录原名、归属及颜色。单项和带后缀的显示均经双语核对，保留身体部位、自定义名称和原英文。"
DISMEMBER_NOTICE_PROBE = "Dismember notices: original singular, plural, silent and obliterate branches, popup before chronicle."
DISMEMBER_NOTICE_DETAIL = "原断肢弹窗和功绩复用原生模板，已通过单双数、静默与消失分支的双语实跑，保留原弹窗和功绩顺序。"
ARCHIVE_RECORD_OUTPUTS = {
    "06009676": (NEW, "固定书籍沿用原首次阅读判定，接入功绩、壁画和尾声译文。书名颜色、地标和日期经双语实跑。", {
        "LOC-002784": ("SemanticSources/06009676.cs:12", ""),
        "LOC-002785": ("SemanticSources/06009676.cs:12", "PANEL-06009676-010F"),
    }),
    "06009689": (VERIFIED, "随机书籍复用原阅读模板和现有书名适配。首读功绩、壁画及尾声引用同一书名，缓存和长书分支经双语实跑。", {
        "LOC-002795": ("SemanticSources/06009689.cs", ""),
    }),
    "0600A1CB": (NEW, "食物加属性沿用原功绩短句，补齐壁画和尾声。双语实跑核对物品、地标颜色、数值变化和日志开关。", {
        "LOC-003388": ("SemanticSources/0600A1CB.cs:16", ""),
        "LOC-003389": ("SemanticSources/0600A1CB.cs:16", "PANEL-0600A1CB-01AB"),
    }),
}
NATIVE_VEHICLE_DEVICE_PROBE = "Native vehicle device: loaded blueprint noun, recall and repair menus, failures, cancel, transport and reshape."
RECOILER_ROUTE_PROBE = "Recoilers: 28 stock application scenarios, three status descriptions, original movement, timing, log and popup rules."
RECOILER_ACTIVATION_DETAIL = "原回溯器启动日志和手持装置的弹窗顺序已双语实跑。归档额外处理的位面名由现有中文模板绑定，保留名称颜色及自定义名称。"
NATIVE_VEHICLE_DEVICE_METHODS = {
    "0600C13D": ("VehicleRecall", 1, {
        "LOC-009025": ("SemanticSources/0600C13D.cs:3", "原召回菜单读取蓝图中的载具名称，核对中英文、热键和自定义名称。")}),
    "0600C13E": ("VehicleRecall", 3, {
        "LOC-014572": ("EmissionReceiverSources/0600C13E.cs", "无召回落点时，原提示读取中文蓝图的魔像名称并保留英文回退。"),
        "LOC-014577": ("EmissionReceiverSources/0600C13E.cs", "原召回选择窗读取中文蓝图的魔像名称，保留选项顺序与取消行为。"),
        "LOC-015480": ("EmissionReceiverSources/0600C13E.cs:64", "原召回日志的传送和重塑两支均读取中文模板，核对有色名称、原参数和英文回退。")}),
    "0600C146": ("VehicleRepair", 1, {
        "LOC-009026": ("SemanticSources/0600C146.cs:3", "原维修菜单读取蓝图中的载具名称，核对中英文、热键和自定义名称。")}),
    "0600C148": ("VehicleRepair", 1, {
        "LOC-014573": ("EmissionReceiverSources/0600C148.cs", "原维修失败提示读取蓝图的载具名称，保留有色平台名称与英文回退。")}),
}
MUTATION_HIGHLIGHT_LOCS = {
    "LOC-000261": (16, VERIFIED, "变异名称仍取原变异条目的显示名，角色面板保留蓝色标记。"),
    "LOC-000263": (21, NEW, "角色面板最终等级使用原生中文模板。双语实跑普通、达上限、隐藏和取消选择。"),
}
ARCHIVE_SKILL_ITEM_SITES = {
    "0600C4CE": ("LOC-014750", "SemanticSources/0600C4CE.cs:11", "XRL.World.Parts.Skill.Persuasion_MenacingStare::PickStare",
                 ("1", "3", "cancel"), "原技能选点双语实跑单格、多格超距提示和取消，保留原距离比较及失败返回。"),
    "0600C4E3": ("LOC-014751", "SemanticSources/0600C4E3.cs:45", "XRL.World.Parts.Skill.Persuasion_Proselytize::AttemptProselytization",
                 ("repeat", "cancel"), "原劝化流程双语实跑重复劝化与取消，核对同一目标、有色称呼和失败返回。"),
    "0600A1BD": ("LOC-007803", "DescriptionSources/0600A1BD.cs:8", "XRL.World.Parts.RefreshAllCooldownsOnEat::HandleEvent",
                 ("100", "50", "80"), "原物品说明双语实跑必定及两种英文冠词对应的概率分支，保留规则标记。"),
    "0600AF22": ("LOC-007949", "DescriptionSources/0600AF22.cs:11", "XRL.World.Parts.ElementalDamage::HandleEvent",
                 ("Electric-100", "Heat-35", "none-100", "none-35", "Modded-50"),
                 "原武器说明双语实跑有无元素名称、必定及概率分支、未知类型，核对伤害骰、概率和规则标记。"),
}
ARCHIVE_TONIC_REPUTATION_SITES = {
    "06008CDF": ("LOC-002328", "SemanticSources/06008CDF.cs:32", "XRL.World.Effects.ShadeOil_Tonic::FireEvent",
                 ("none", "proper", "held", "remote", "expired"),
                 "原影油药剂提示双语实跑四种施用来源，核对名称颜色、冠词、领属、肯定答复触发相位路径及药效结束时的静默。"),
    "06007F49": ("LOC-010908", "ConversationSources/06007F49.cs:15", "XRL.World.Conversations.Parts.RequireReputation::HandleEvent",
                 tuple(f"{level}-{state}" for level in range(-2, 3) for state in ("met", "unmet")),
                 "原对话选项双语实跑五档声望，核对派系名称、满足与未满足的颜色及选项可进入状态。"),
    "06007569": ("LOC-012357", "QuestDisplaySources/06007569.cs:22", "XRL.World.Quests.LandingPadsSystem::updateQuestStatus",
                 ("empty", "mixed"), "原庇护候选任务双语实跑空列表和两种声望结果，核对图标、颜色、派系顺序及原阶段更新条件。"),
}
ARCHIVE_WATER_RITUAL_TAG_SITES = {
    token: (f"LOC-{loc}", f"ConversationSources/{token}.cs:{line}",
            f"XRL.World.Conversations.Parts.WaterRitual{part}::HandleEvent", cases, detail)
    for token, loc, line, part, cases, detail in (
        ("06007FAB", "010929", 3, "Begin", ("dry", "enough"), "原水礼选项双语实跑缺液、液体充足及名称颜色分支。"),
        ("06007FB3", "010930", 3, "BuyItem", ("purchase",), "原水礼买物标签双语核对原声望消耗和颜色。"),
        ("06007FCC", "010934", 3, "FungusColonize", ("default", "named"), "原水礼真菌标签双语实跑默认称呼和有色名称，核对原费用。"),
        ("06007FD2", "010935", 3, "GainMutation", ("learn",), "原水礼指定变异标签双语核对变异名称、声望费用和颜色。"),
        ("06007FD9", "010938", 3, "HermitOath", ("oath",), "原水礼隐士誓约标签双语核对奖励类型、数值、正号和颜色。"),
        ("06007FE9", "010943", 20, "LearnSkill", tuple(f"{mode}-{points}" for mode in ("unnamed", "named", "parent") for points in (0, 5)),
         "原水礼学技能标签双语实跑六种组合，核对技能、上级技能、声望及可选技能点费用。"),
        ("06007FF8", "010945", 3, "RandomMutation", ("learn",), "原水礼随机变异标签双语核对本地化变异名、原费用和颜色。"),
        ("06008007", "010947", 19, "SellSecret", ("base", "positive", "negative", "exhausted"),
         "原水礼分享奖励标签双语实跑基础值、正负加成和额度耗尽，核对原颜色及预览不扣额度。"),
        ("0600800C", "010948", 3, "SkillPoint", ("grant",), "原水礼技能点标签双语核对获得点数及消耗声望的原数值和颜色。"),
    )
}
ARCHIVE_EQUIPMENT_RULE_SITES = {
    token: (f"LOC-{loc}", f"DescriptionSources/{token}.cs:{line}", f"XRL.World.Parts.{part}::HandleEvent", cases, detail)
    for token, loc, line, part, cases, detail in (
        ("0600AB8A", "007933", 5, "NoteImprovedArmorValue", ("singular", "plural"), "原护甲值修正说明双语核对正负值、装备名称和单复数。"),
        ("0600AB8D", "007934", 5, "NoteImprovedDodgeValue", ("singular", "plural"), "原闪避值修正说明双语核对正负值、装备名称和单复数。"),
        ("0600AB90", "007935", 5, "NoteImprovedSpeedPenalty", ("singular", "plural"), "原速度惩罚说明双语核对正负值、装备名称和单复数。"),
        ("0600AB93", "007936", 5, "NoteReducedWeight", ("singular", "plural"), "原减重说明双语核对 1 磅与多磅、装备名称和英语单位。"),
        ("0600A044", "007792", 5, "NoteReducedLicensePoints", ("singular", "plural"), "原义体许可减免说明双语核对 1 点与多点、装备名称和英语单复数。"),
        ("06009E5D", "007783", 4, "CyberneticsCustomVisage", ("faction", "none"), "原定制面容说明双语核对有色派系名、声望正号和未选派系时的静默。"),
    )
}
ARCHIVE_EXISTING_DISPLAY_LOCS = {
    "06007FC7": ("LOC-010933", "ConversationSources/06007FC7.cs:3"),
    "0600A040": ("LOC-007791", "DescriptionSources/0600A040.cs:6"),
    "06009FB1": ("LOC-011575", "RenderNameSources/06009FB1.cs:23"),
    "06009FBD": ("LOC-011576", "RenderNameSources/06009FBD.cs:13"),
    "0600A03B": ("LOC-011577", "RenderNameSources/0600A03B.cs:19"),
    "06009F73": ("LOC-002263", "SemanticSources/06008C1C.cs:8"),
    "06009F74": ("LOC-002263", "SemanticSources/06008C1C.cs:8"),
}
ARCHIVE_VEHICLE_POWER_SITE = {
    "06008EF4": ("LOC-002459", "SemanticSources/06008EF4.cs:25", "XRL.World.Effects.VehicleUnpowered::PreventActionMessage",
                 ("no-socket", "missing-cell", "missing-core", "drained"),
                 "原载具行动弹窗双语实跑有槽无电池、缺动力核心、有电池但电量耗尽和无电源槽。检查有色名称、两段结构、静默和行动限制。"),
}
ARCHIVE_NAVIGATION_WEAPON_SITES = {
    "0600AB62": ("LOC-007873", "DescriptionSources/0600AB62.cs:13", "XRL.World.Parts.NavigationBonus::HandleEvent",
                 tuple(f"{terrain}-{direction}" for terrain in range(3) for direction in ("up", "down", "mixed")) + ("hidden", "zero", "precinct"),
                 "原导航说明双语核对四类规则和 33 种模板，保留正负区间、地形、遗迹、城区导航仪算力附注、顺序及隐藏和零值分支。"),
    "0600B129": ("LOC-007953", "DescriptionSources/0600B125.cs:3", "XRL.World.Parts.MissileWeapon::HandleEvent",
                 ("pistol", "rifle", "heavy", "custom", "empty"),
                 "原武器检视双语核对武器类别、五档精度、弹药与弹丸数量、扫射、重武器速度和穿透属性。"),
    "0600BAB2": ("LOC-008120", "DescriptionSources/0600BAB2.cs:12", "XRL.World.Parts.HornsProperties::HandleEvent",
                 ("0", "5", "12"), "原犄角检视双语核对三档命中、流血伤害骰与豁免难度，保留说明顺序。"),
}
ARCHIVE_EQUIP_CHARGE_SITE = {
    "0600B8A3": ("LOC-008424", "DescriptionSources/0600B8A3.cs:9", "XRL.World.Parts.EquipCharge::HandleEvent",
                 tuple(f"{property_case}-{combat_case}" for property_case in ("none", "description", "property")
                       for combat_case in ("equal", "combat-only", "out-of-combat", "much-faster", "faster", "much-slower", "slower"))
                 + ("all", "indeterminate", "light", "other", "hidden"),
                 "原装备充能说明双语核对 21 个模板、八种穿戴及环境条件的顺序、两种原版供能属性和隐藏分支。"),
}
ARCHIVE_TURRET_TINKER_SITE = {
    "060099EC": ("LOC-011363", "SemanticSources/060099EC.cs", "XRL.World.Parts.TurretTinker::FireEvent",
                 ("registered", "picker", "updated", "empty"),
                 "工匠炮塔的初始与更新计数、方向选择和耗尽提示已接入归档资源。双语回放核对取消、冷却和能力 ID。"),
}
ARCHIVE_PLAYER_DISPLAY_SITES = (ARCHIVE_SKILL_ITEM_SITES | ARCHIVE_TONIC_REPUTATION_SITES | ARCHIVE_WATER_RITUAL_TAG_SITES
                                | ARCHIVE_EQUIPMENT_RULE_SITES | ARCHIVE_VEHICLE_POWER_SITE | ARCHIVE_NAVIGATION_WEAPON_SITES
                                | ARCHIVE_EQUIP_CHARGE_SITE | ARCHIVE_TURRET_TINKER_SITE)
LEVEL_UP_PROBE = "Detailed level up: original stat gains, attribute point and all-attribute branches reached the popup."
COMPOSITE_STATUS_PROBE = "Composite status panels: containment branches, sprint skills, both tonic genotypes, shame, vehicle, mutation grants and cooking fallbacks passed."
EFFECT_TITLE_HUD_PROBE = "Effect titles HUD: actual stage output, description variables, visibility, order and stable cache passed."
DYNAMIC_EFFECT_TITLE_PROBE = "Dynamic effect titles: original furniture, auras, power guards, nasal states and statistic labels reached the status panel, book, HUD and variables."
EFFECT_TITLE_ROUTES = {"0600D0B5": "EffectVariableDisplayPatch", "0600D0B6": "EffectVariableDisplayPatch",
                       "06002AF4": "EffectDisplayPatch", "06002D71": "EffectDisplayPatch", "0600609A": "EffectDisplayPatch"}
REVIEWED_EFFECT_TITLES = {
    ("Rubbergum_Tonic", "{{rubbergum|rubbergum}} tonic"): "{{rubbergum|胶齿}}药剂",
    ("ShatteredArmor", "cracked"): "开裂",
    ("ShatteredArmor", "{{r|cracked}}"): "{{r|开裂}}",
    ("Stun", "{{C|stunned}}"): "{{C|震慑}}",
    ("Confused", "{{R|confused}}"): "{{R|困惑}}",
    ("LongbladeEffect_EnGarde", "{{G|En garde!}}"): "{{G|备战姿态}}",
    ("LongbladeStance_Aggressive", "{{R|aggressive stance}}"): "{{R|进攻架势}}",
    ("LongbladeStance_Defensive", "{{G|defensive stance}}"): "{{G|防御架势}}",
    ("LongbladeStance_Dueling", "{{W|dueling stance}}"): "{{W|决斗架势}}",
    ("Shaken", "shaken"): "惊惶",
    ("Shamed", "{{r|shamed}}"): "{{r|羞愧}}",
    ("ShatterArmor", "{{r|cleaved}}"): "{{r|破甲}}",
    ("ShatterMentalArmor", "{{psionic|psionically cleaved}}"): "{{psionic|灵能破甲}}",
    ("WarmingUp", "{{C|warming up}}"): "{{C|蓄势状态}}",
}
BLINK_ESCAPE_LOG_PROBE = "Blink escape log: original charge and random gates, player-only notice, damage cancellation and teleport request."
ABANDON_HOPE_PROBE = "Abandon hope: original exit reason, final score text, native dated journal and unchanged running state."
ABANDON_HOPE_DATE_DETAIL = "原放弃希望的纪事经现有中文日期参数实跑首日、月中节和十六日。英文序数、原退出分类和显示顺序保持。"
MARK_OF_DEATH_PROBE = "Quest and journal display: pin and row locations, player names, category keys and missing journal sources."
SELF_WARMING_PROBE = "Self-warming: original default verb, player and witness logs, visibility, thawing and cooldown."
SELF_WARMING_DETAIL = "原受冻回合读取默认振动动词并进入同一叙述出口。双语回放玩家及可见角色、隐藏角色、原温度变化、冷却和自定义动词回退。"
NATIVE_HARVEST_PROBE = "Native harvest notices: four original templates, default and configured actions, override, quantity and empty return."
NATIVE_HARVEST_DETAIL = "双语实跑原采集方法的随机表和直接蓝图分支、有无来源、动作配置和覆盖，以及无产出提示。核对原显示选项、物品数量、提取标志与行动能量请求。"
NATIVE_HARVEST_ARGS = ("actionKind", "defaultActionId", "actionOverride", "configuredAction", "actionProvider", "actionProviderObject", "actionProviderBlueprint")
NATIVE_HARVEST_SITES = {
    "LOC-003829": "",
    "LOC-015341": "PANEL-0600A9BD-0B04",
    "LOC-015470": "PANEL-0600A9BD-0310",
}
FABRICATION_DEFAULT_PROBE = "Fabrication default: stock getter and action, unset and empty configured verbs, material variants and English fallback."
FLYWHEEL_DISPLAY_PROBES = (
    "Clockwork and flywheel breakage: stock visibility, charge threshold, original explosion owner and force.",
    "Charge and transmission: 42 cached status labels, six stock tag events and sort keys, and sixteen behavior descriptions.",
)
CARAVAN_NOTE_PROBE = "Caravan note: standalone discover and reveal, stock identity, display, share and silent routes."
CARAVAN_NOTE_DETAIL = ("原版商队在首次创建或揭示时按原顺序发出日志。独立包在地图纪事和分享视图显示中文，"
                        "保留原地图索引、商人标签与重复显示条件，英文回退通过。")
OPENING_POPUP_PROBE = "Opening popup: native Joppa, alternate, tutorial, legacy and explicit text, localized journal caption and one-time order."
OPENING_POPUP_DETAIL = ("乔帕、替代村庄、教程、旧文本和显式正文均经原开局回合。"
                         "替代村名与纪事使用译名，原储存值保留，教程通知与部件移除的顺序通过双语回放。")
SULTAN_SURFACE_PROBE = "Sultan surface: stock enter, quest and XP paths, localized visit labels, conditional popup and secret order."
SULTAN_SURFACE_DETAIL = ("原到访任务和经验分支把苏丹领地译名送入纪事、壁画和圣传。"
                         "中文补上原经验分支壁画缺失的领地参数。双语回放核对地图拒绝、空正文、原标记和揭示顺序。")
FIND_SITE_SITES = {
    "LOC-012338": ("PANEL-060070AE-04A9", "原版生成器从带色地图地点创建任务名，双语回放确认接取、失败和完成通知均实际读取该名称。"),
    "LOC-012339": ("PANEL-060070AE-051C", "原版生成器用内置地点名称创建寻找步骤。道路和河流的指引、地图标记条件及步骤成功和失败的通知通过双语回放。"),
    "LOC-012341": ("PANEL-060070AE-06B6", "原版生成器用村名创建返回步骤。任务正文引用委托人，成功和失败的通知读取同一内置名称，双语回放通过。"),
}
ITEM_QUEST_SITES = {
    "LOC-012343": ("PANEL-060070BB-0093", "圣物任务以物品名作标题"),
    "LOC-012344": ("PANEL-060070BB-00CF", "圣物任务以崇敬对象和品德作标题"),
    "LOC-012345": ("PANEL-060070BB-0145", "私事任务三种标题均命中，分别包含道具、委托人或两者"),
    "LOC-012347": ("PANEL-060070BB-01F8", "寻找步骤使用绑定石筹的中文标题"),
    "LOC-012349": ("PANEL-060070BB-02A0", "送回步骤使用绑定石筹和青苇村的中文标题"),
    "LOC-016682": ("PANEL-060070BB-0038", "六个崇敬词条进入圣物任务，保留原对象抽取与智慧子词库"),
}
FLEE = "LOC-014496"
FLEE_SITE = "PANEL-06007947-0091"
FLEE_PROBE = "Flee: the original goal emitted the localized danger log once, preserving color, duration and silent branches."
MUTATION_FOOD_PROBE = "Mutation-point food: the original OnEat handler granted points before the popup, with singular, plural and silent NPC cases."
GLIMMER_PROBE = "Psychic glimmer: the original extradimensional threshold emitted its popup with color and did not repeat."
GLIMMER_FULL_PROBE = "Psychic glimmer: both original thresholds, both concealment popups, and six historic record fields."
SEEKER_PROBE = "Psychic hunter: original rank binding and both native ambush lookups."
MOVEMENT_PARITY_PROBE = "Movement and travel parity: four swimming frames, two encounter routes, the lost popup, and the original descent menu."
ARCHIVE_JOURNAL_PROBE = "Dream and clam archive: original journal expression slices preserved all three fields and deferred history expansion."
ANIMATOR_HISTORY_PROBE = "Animator archive: original popup, three journal fields and two ordered trait draws before effect and consumption."
ANIMATOR_SPICE_PROBE = "Animator archive spice: 165 real trait draws reused the stock random stream and the standalone Chinese vocabulary."
WAKING_DREAM_PROBE = "Waking dream archive: original peaceful wake and fitful penalty lookups, decrement, and native death arguments."
APPLICATOR_ARCHIVE_PROBE = "Applicators: animator targeting, repair phases, magnetic modification, duplication, spray coating and dry pellet passed."
PSYCHE_ARCHIVE_PROBE = "Psyche rewards: 36 stock events with repeat dispatch, three history outlets, original random choices, and unmodified reward order."
MEDASSIST_ARCHIVE_PROBE = "Medassist archive: original full loading, empty ejection, and no eligible tonics reach the bilingual failure output."
FUNGAL_LIMB_ARCHIVE_PROBE = "Fungal infection archive: original selected, cancelled, custom and no-contact limb choices."
QUICKEN_ARCHIVE_PROBE = "Quicken Mind: real single, multiple, all and no cooldown branches, with preserved names."
REPLICA_ARCHIVE_PROBE = "Remaining notices: stock missing location labels, 2 replica popups, baetyl reward types and compound promises verified."
HISTORIC_NAME_ARCHIVE_PROBE = "Historic name archive: original region idol and ruins article lookup and independent Chinese resource."
MUTABLE_SETTLEMENT_ARCHIVE_PROBE = "Mutable settlement archive: both native encounter names reach the original map registration, entry and reveal displays."
MOVEMENT_ROUTE_ARCHIVE_PROBE = "Archived movement routes: three native player-turn sinks, firefighting dodge, both digging directions, and spawner text order."
RUN_SEGMENT_ARCHIVE_PROBE = "Run segment archive: nine native prompts and logs preserve templates, names, direction, and original outlets."
REBUKE_ARCHIVE_PROBE = "Rebuke archive: original three journal fields with preserved pre-journal randomness and deferred historical names."
SETTLEMENT_SHRINE_ARCHIVE_PROBE = "Archived settlement and shrine: three landing record fields, original quest order, and generated and pregenerated shrine names."
RESHEPH_ARCHIVE_PROBE = "Resheph feedback archive: stock refusal, singular and plural success, color, shared flags, and XP order."
PLAYER_MURAL_ARCHIVE_PROBE = "Player mural archive: stock engraving, author identity, sort fallback, and fresh, fixed and dated inscriptions."
PROSELYTIZED_ARCHIVE_PROBE = "Archived proselytized journal: original accomplishment bindings, Chinese date and names, and deferred wedding history."
FORCED_COLLISION_ARCHIVE_PROBE = "Forced collision archive: native wall and proper name, color, NPC silence, and LastLine suppression."
INITIAL_DEATH_JOURNAL_PROBE = "Archived initial death journal: native new-game identity, numeric and Ides dates, and original fallback."
INVENTORY_DROP_ERROR_PROBE = "Inventory drop error archive: stock lookup with owner, item, color and English fallback."
CRYPT_CONFIRMATION_ARCHIVE_PROBE = "Crypt confirmation archive: stock keyword, singular and plural reflexives, cancel and blocked entry."
INTERACTION_GUARDS_ARCHIVE_PROBE = "Interaction guards: original flight, phase, holder and four influence templates with custom and NPC fallback."
BERATE_RANGE_ARCHIVE_PROBE = "Berate range archive: original failure call, distance argument and English fallback."
NAMED_LOCATION_ARCHIVE_PROBE = "Named location archive: original journal naming route adds its revealed, non-silent note."
HISTORY_TEST_ARCHIVE_PROBE = "History test archive: five original async reports and English fallback."
WORKSHOP_SUBMISSION_ARCHIVE_PROBE = "Workshop submission archive: both original branches reach shared progress translation."
AUDIO_DIAGNOSTICS_ARCHIVE_PROBE = "Audio diagnostics: original soundlog in ring order, exact clip and track frames, and native missing sound exits."
MAP_EDITOR_ARCHIVE_PROBE = "Map editor: original brushes, coordinate and selection cases, title, reload statuses, 25 menu labels and seven default dialog buttons."
WORKSHOP_CREATION_ARCHIVE_PROBE = "Workshop uploader: native create and submit callbacks, 64-bit ID, error order, nine progress labels and file picker title."
LEADERBOARD_ARCHIVE_PROBE = "Leaderboards: classic sites, dynamic titles, original modern menus and detail popup, records and English fallback verified."
SPEECH_ACCESSIBILITY_ARCHIVE_PROBE = "Archived accessibility selector: 46 scoped keys, speech substitutions, marker removal and stock fallback."
DISGUISE_ARCHIVE_PROBE = "Archived disguise and skill dialogs: empty picker, translated labels, original blueprint selection and missing-class fallback."
SLUDGE_NAME_ARCHIVE_PROBE = "Catalyzed names: original empty, common and successive proper-name branches, roles, pronouns and sort values."
BERATE_FAILURE_ARCHIVE_PROBE = "Berate: native tongue, freezing and contact failures retained target color and player-only popups."
MODERN_REBIND_ARCHIVE_PROBE = "Modern rebind archive: both original conflict prompt arguments, shared command labels and stock fallback."
MODERN_KEYBIND_ARCHIVE_PROBE = "Modern keybind prompts: original protected binding and conflict list, color, input identity, and decision."
ENDING_SUMMARY_ARCHIVE_PROBE = "Ending displays: 21 stock credits, 20 summary fallbacks, score details, entombment, both confirmations, Brightsheol, exit and Coda faction verified."
HISTORY_VOCABULARY_ARCHIVE_PROBE = "History vocabulary revisions: 24 stock indices, recursive parameters and original random draws rendered."
ABILITY_LIFECYCLE_ARCHIVE_PROBE = "Ability lifecycle: gained and silent registration, cooldown and disabled branches, modern display, 21 warnings and two self-target prompts passed."
VILLAGE_GOSPEL_ARCHIVE_PROBE = "Archived village gospel importer: colored body, trailing event ID, invalid and missing suffixes, and original English split."
HISTORIC_EVENT_SETTER_PROBE = "Archived historic event setter: all visible review markers preserved in stored gospel and inscription text."
ABILITY_KEY_CONFLICT_PROBE = "Archived ability key conflict: original async consumer, unmarked translated insertion and English raw fallback."
INVENTORY_OPTIONS_ARCHIVE_PROBE = "Inventory options: stock popup title, three native choices, unchanged modes after cancel."
INVENTORY_LABEL_ARCHIVE_PROBE = "Inventory display archive: original modern picker category and inventory sort name in both languages."
MODERN_STATIC_CONFLICT_PROBE = "Archived static key conflict: original async popup, ordered translated conflicts, color and English fallback."
JOURNAL_SORT_ARCHIVE_PROBE = "Archived journal sort popup: scoped title, four stock options, unchanged availability, selection and cancellation."
OPTION_ROW_ARCHIVE_PROBE = "Archived options search: original keywords and IDs, native and translated titles, custom label and English parity."
ITEM_PICKER_ARCHIVE_PROBE = "Item pickers: both location exits, original category and weight layout, and modern sort choices verified."
LOADING_ARCHIVE_PROBE = "Loading: cache-independent labels, original progress buffer, nested save status, missing save and original language option."
LANDMARK_DIRECTIONS_ARCHIVE_PROBE = "Journal landmark directions: native nearest landmark, ties, alternate start, direction, distance and strata."
ABILITY_COLLECTOR_ARCHIVE_PROBE = "Ability collector archive: raw value, boolean and numeric overwrites, and clear keep the current display."
MODERN_SKILL_STAT_ARCHIVE_PROBE = "Archived modern skill stat header: six named native slots, original values, colors and English abbreviations."
MOD_MENU_ARCHIVE_PROBE = "Menu labels: classic mouse targets, native hold buttons, both mod-menu bindings, side categories, and modern keybinding rows."
ALTERNATIVE_LIST_ARCHIVE_PROBE = "Alternative list archive: six original sizes and grouping cases, both serial flags and original markup."
CHARGEN_ARCHIVE_PROBE = "Character creation: original embark loader, 17 changed options, five inherited types, four selector paths, saved identities and summary displays passed."
MUTATION_MENU_ARCHIVE_PROBE = "Mutation variant menus: nine translated and ten inherited variant displays, acceptance, rejection, cancel, chargen summary and custom labels passed."
CODA_WORSHIP_ARCHIVE_PROBE = "Coda worship archive: original gospel and proverb slots, random draws, event ID, markup and fallback."
PROSAIC_ZONE_ARCHIVE_PROBE = "Archived prosaic zone names: original proper name, colored outskirts and unnamed terrain fallback."
ARTICLE_ARCHIVE_PROBE = "Archived article inserter: original translator dispatch, seven article shapes, proper names, colors and English parity."
VILLAGE_FOUNDER_ARCHIVE_PROBE = "Village founder name: native signature-item gospel and possessive placeholder, raw fallback, village identity and RNG."
VILLAGE_SACRED_NAME_ARCHIVE_PROBE = "Village quest sacred name archive: original fallback draw, reviewed adjective and item color."
SUNDER_ABILITY_RANGE_ARCHIVE_PROBE = "Sunder Mind ability: native collected range reached the original ability template, preserving the custom fallback."
JOURNAL_ROW_ARCHIVE_PROBES = {
    "06002BDC": "Journal category row reuse: original set clears the prior display label while retaining group identity.",
    "06002BDD": "Journal category release: original free clears the prior display label and returns the row to its pool.",
}
WISH_DIAGNOSTIC_PROBE = "Wish diagnostics: 60 native outputs, both state and optional branches, and the five-choice council demo passed."
WISH_PRESERVED_OFFSETS = {
    "LOC-001300": "0C9A", "LOC-001306": "1D18", "LOC-001332": "3134",
    "LOC-001345": "5AAA", "LOC-001346": "5AEB", "LOC-001347": "5B2C",
    "LOC-001348": "5B6D", "LOC-001349": "5BAE", "LOC-001350": "5BEF",
    "LOC-001398": "99FD", "LOC-001426": "B2F9", "LOC-001445": "CAD4",
    "LOC-001507": "DD33",
}
DECAPITATION_ARCHIVE_PROBE = "Decapitation archive: original weapon, self and attacker logs and both targeted death inputs."
WATER_RITUAL_ARCHIVE_PROBE = "Water ritual: native opening, journal, both faction summaries, four price tags, refusal routes, recipe text, and reward bindings passed."
WORLDGEN_DISPLAY_PROBE = "Archived world generation: five stock producers, seven adjective variants, raw identity, RNG, and final display order."
WORLDGEN_ARCHIVE_SOURCES = {
    "06007079": ("FungusColonizedTemplate", "QudL10n.LOC-012035", ("fungus-ridden",)),
    "060071C0": ("AgolgotColumn", "QudL10n.LOC-012044", ("rank",)),
    "060071C7": ("BethsaidaColumn", "QudL10n.LOC-012045", ("conjoined",)),
    "060071EF": ("QasQonLair", "QudL10n.LOC-012047", ("dazzling", "polarized", "cryptic")),
    "060071FC": ("RermadonLair", "QudL10n.LOC-012050", ("plasmatic",)),
}
VERIFIED_ARCHIVE_OUTPUTS = {
    **{loc: ("06006FE2", offset, PRESERVED, "原版与归档保留相同的调试值、原输出和数据格式，沿用专项的原值保留设计。")
       for loc, offset in WISH_PRESERVED_OFFSETS.items()},
    "LOC-000843": ("06005ED0", "05C8", VERIFIED, "原版移动的普通、危险水池与水平、上下楼四种模板从独立中文 XML 加载，核对方向、颜色及代词。"),
    "LOC-013704": ("06006025", "", VERIFIED, "双语实跑原版下降菜单，覆盖归档十四键、九方位、注记、颜色、热键、顺序及取消。"),
    "LOC-002679": ("0600939F", "01C4", VERIFIED, "原版、归档和 Harmony 均原样渲染非可选遭遇的作者正文。十三处原版遭遇使用可选确认出口，既有中文提示已回放。"),
    "LOC-002681": ("060093A2", "019F", VERIFIED, "原版迷路分支保留其原生模板和展示出口，双语验证独立包加载完整中文及英文回退。"),
    "LOC-000458": ("06003827", "0420", VERIFIED, "原版多名心灵猎手接近弹窗直取独立中文键。归档新增阶名绑定已核对七种阶名及英文回退。"),
    "LOC-000459": ("06003827", "0440", VERIFIED, "原版单名心灵猎手接近弹窗直取独立中文键。归档新增阶名绑定已核对七种阶名及英文回退。"),
    "LOC-001253": ("06006FA7", "005B", NEW, "普通灵光阈值双语回放原弹窗，核对反身代词、换行、颜色和重复抑制。"),
    "LOC-001255": ("06006FA7", "", NEW, "首次跨过普通灵光阈值，原生纪事入口收到中文摘要、日期画像和地名传记，保留二次姓名占位。"),
    "LOC-001256": ("06006FA7", "0130", NEW, "普通灵光纪事双语回放原入口，核对原弹窗在前、日期、地名、传记槽位及只记一次。"),
    "LOC-001260": ("06006FA7", "01A1", NEW, "低于普通灵光阈值时双语回放原隐藏提示，验证颜色、反身代词与阈值写回。"),
    "LOC-001263": ("06006FA7", "", NEW, "首次跨过异维灵光阈值，原生纪事入口收到中文摘要、日期画像和地名传记，保留二次姓名占位。"),
    "LOC-001264": ("06006FA7", "02B6", NEW, "异维灵光纪事双语回放原入口，核对原弹窗在前、日期、地名、传记槽位及只记一次。"),
    "LOC-001268": ("06006FA7", "030B", NEW, "低于异维灵光阈值时双语回放原隐藏提示，验证颜色、反身代词与阈值写回。"),
    "LOC-001903": ("060087BF", "", NEW, "沿原梦醒纪事的组句指令双语回放。壁画和传记复用归档模板，保留供原生历史展开的姓名及随机词槽。"),
    "LOC-001904": ("060087BF", "0272", NEW, "梦醒的摘要、壁画和传记三字段均进入原纪事出口，验证彩色名字、物种、延后展开和英文回退。"),
    "LOC-002257": ("06008BEF", "", NEW, "劝服成功的原纪事追加入口收到归档中文摘要、画像和传记，保留角色名、日期、派系和后续历史展开。"),
    "LOC-002258": ("06008BEF", "0202", NEW, "劝服原纪事调用的三种显示字段复用归档中文，核对嵌套颜色、称谓和英文回退。"),
    "LOC-002603": ("06009276", "0198", VERIFIED, "强制撞墙沿用原生模板。双语回放普通墙、专名、颜色、非玩家静默与重复抑制。"),
    "LOC-002977": ("060099A0", "0094", VERIFIED, "原布道随机抽取与可听性保持原样，四条布道经独立中文发送对话、日志和浮字，保留冻结分支。"),
    "LOC-003599": ("0600A5DB", "189B", VERIFIED, "归档丢放失败提示由先前合入的原生独立中文模板提供，绑定真实拥有者、装备和颜色，英文按原断言路径输出。"),
    "LOC-003478": ("0600A392", "", VERIFIED, "原石棺输入提示使用独立中文，保留确认词、英文单复数反身代词、取消和三种受阻情况。"),
    "LOC-014739": ("0600BD30", "", VERIFIED, "归档地雷无法触及提示复用原检查出口，验证对象颜色、相位优先级及持有时跳过。"),
    "LOC-014746": ("0600C4AC", "", NEW, "在原斥责超距离的失败调用前补上归档译文，保留原有效距离、失败分支和英文。"),
    "LOC-006318": ("0600D4ED", "0912", VERIFIED, "命名地点按原顺序登记并触发中文日志，保留玩家原名、地点分类、颜色、显示条件及英文。"),
    "LOC-005563": ("0600C646", "", VERIFIED, "归档两个变向步句型由既有位移叙述处理，沿原日志出口核对主体、方向、挪开对象、颜色及回退。"),
    "LOC-011635": ("060099B5", "", VERIFIED, "软泥催化原名称、逐条头衔和排序与归档三处记录路径一致，覆盖连续催化和称谓变化。"),
    "LOC-004411": ("0600B1FD", "00D9", VERIFIED, "伪装空列表继续走原生独立中文。候选显示另补归档通用种族和蓝图译名回退，保留选择值。"),
    "LOC-005396": ("0600C4AE", "", VERIFIED, "三种前置失败留用既有显示，原叙述共用路径覆盖已蒙羞、成功和失败的完整归档句式。"),
    "LOC-006334": ("0600D563", "0224", VERIFIED, "原失败弹窗的独立中文精确绑定缺少实现的类名，保留日志和点数；购买确认已有覆盖。"),
    "LOC-013851": ("06002B81", "", NEW, "在背包与装备的原异步选项弹窗补齐标题，保留三项原生选项和取消结果。"),
    "LOC-000910": ("060062FB", "", VERIFIED, "既有吞食纪事及伴侣出口已双语回放。归档方法另有新档初始死因日期组句，已补齐并验证身份和回退。"),
    "LOC-002460": ("06008F28", "0114", VERIFIED, "核对原版安睡弹窗的原生作用域、颜色和双语文案。惊醒分支的归档固定弹窗已由既有补丁覆盖。"),
    "LOC-002478": ("06008F29", "00B2", VERIFIED, "双语实跑原梦境奖励确认扣除一点意志并显示原生提示。保留两种原生死因及既有纪事、结算验证。"),
    "LOC-002723": ("0600948A", "", NEW, "实跑原喷剂赋生成功分支，中文摘要、壁画、传记均在赋生和消耗前写入，保留原先两次独立随机取词。"),
    "LOC-002724": ("0600948A", "041E", NEW, "原纪事出口验证彩色物件、地点、两个独立特征、姓名二次展开占位、顺序及英文原文。"),
    "LOC-014649": ("0600949F", "", VERIFIED, "原磁化涂剂失败与无法选物的两个出口复用中文物品名；已回放损坏、无目标、失败、成功和销毁顺序。"),
    "LOC-002821": ("060097CD", "", VERIFIED, "既有补丁回放三种心灵纪事及奖励分支。核对双语名称、日期、派系颜色、历史随机及重复派发。"),
    "LOC-002917": ("06009925", "01D0", NEW, "在原蛤蜊维度首访分支的纪事组句内补齐三个归档字段，保留历史姓名槽和原成就／传送流程。"),
    "LOC-012035": ("06007079", "", NEW, "原生真菌感染保留感染蓝图和未经翻译的形容词键，名称显示再应用归档中文，双语校验原样式。"),
    "LOC-012044": ("060071C0", "", NEW, "复现并修复阿戈尔戈特的同权形容词提前翻译并合并。原词先完成排序和去重，再按归档显示「腐臭」。"),
    "LOC-012045": ("060071C7", "", NEW, "原生贝塞斯达生成保留分裂蓝图及数量，双语确认合体形容词使用归档来源及显示模板。"),
    "LOC-012047": ("060071EF", "", NEW, "原生卡斯孔生成的三种归档形容词统一在最终名称投影，双语校验取值、原始词键及随机数消耗。"),
    "LOC-012048": ("060071EF", "", NEW, "在原生卡斯孔分支复用三种归档短词和完整模板，双语校验技能、颜色、名称顺序和英文回退。"),
    "LOC-012050": ("060071FC", "", NEW, "原生雷尔马登生成保留独立形容词键及状态，彩色名称确认使用对应归档显示词与套句。"),
    "LOC-014676": ("06009EFB", "", NEW, "补齐原医疗辅助模块的四个失败出口，双语回放两处装满、空载荷弹出和无适用药剂，保留颜色、原 Fail 调用和物品数量。"),
    "LOC-015295": ("060087D4", "0085", VERIFIED, "原生感染选单按归档渲染选项，回放可接触肢体、原生返回名、自定义部位、取消和无可用肢体提示。"),
    "LOC-015343": ("0600AC09", "0181", VERIFIED, "原活化提示复用归档复数模板和能力显示名，回放单项、多项、全部和无待刷新技能，核对状态及英文。"),
    "LOC-005632": ("0600C767", "0421", VERIFIED, "原生分身近身弹窗保留自定义正文，已回放归档新增微小存在及现有同出口变体。"),
    "LOC-021119": ("06004471", "0097", VERIFIED, "保留原生苏丹称呼查表。归档生成地名显示由同名根的既有登记承接，核对原存值及随机分支。"),
    "LOC-020631": ("060044BD", "007B", VERIFIED, "保留原生遗迹冠词查表并核对独立中文资源。既有遗迹显示登记保留原版根名、身份和随机数。"),
    "LOC-020637": ("06006D14", "06CD", VERIFIED, "原遗迹 AddSecret 保留原名称及标识，显示沿既有遗迹名称登记、纪事和揭示出口。"),
    "LOC-020638": ("06006D14", "0835", VERIFIED, "两种遗迹来源保留各自原 AddSecret 参数，共用中文登记及揭示出口。"),
    "LOC-020547": ("06006D14", "09C5", NEW, "原生羊民村落括号模板进入原登记后补译已生成根名。纪事与揭示沿共用显示出口，保留原名字及身份。"),
    "LOC-020548": ("06006D14", "0B19", NEW, "原生羊民出没地括号模板进入原登记后补译已生成根名。验证英文与自定义名称。"),
    "LOC-021132": ("06006D24", "0416", VERIFIED, "按原村落初始化登记缺少名称字段的地图秘密，正常原生模板及自定义 unknown 保持原显示。"),
    "LOC-021134": ("06006D25", "04EE", VERIFIED, "原历史地点缺字段登记与区域揭示先定位原生显示出口，再使用共用中文地点译名。"),
    "LOC-001168": ("06006F1E", "", VERIFIED, "归档闪避余句由原拍火尝试动作同一个 XDidYToZ 合成，应用整句中文、名词和闪避结果。"),
    "LOC-006024": ("0600CC82", "", VERIFIED, "上下挖掘的两处原动作出口已绑定归档整句，保留原版原生模板路径。"),
    "LOC-002995": ("060099C5", "011F", VERIFIED, "原版与归档一致保留调用方自备的生成正文及输出顺序。原版使用的产卵与蜕落已在动作出口译为中文。"),
    "LOC-000588": ("0600457B", "01D2", VERIFIED, "内存警告沿原版模板读取独立中文资源，保留实际用量和显示出口。"),
    "LOC-000660": ("0600457B", "42A1", VERIFIED, "附近无敌对目标沿原版查表与消息队列，独立包具有完整中文。"),
    "LOC-014805": ("0600457B", "013E", VERIFIED, "背包完整性检测沿原版模板，独立中文提示保留原诊断对象标识。"),
    "LOC-000574": ("06004547", "091B", VERIFIED, "原版无法抵达物件的提示使用原中文模板，保留目标参数与弹窗。"),
    "LOC-000575": ("06004547", "095A", VERIFIED, "原版无法抵达目的地的提示使用独立中文模板。"),
    "LOC-000576": ("06004547", "0A45", VERIFIED, "原版无法朝目标方向前进的提示使用中文方向及弹窗。"),
    "LOC-000577": ("06004547", "0D42", VERIFIED, "原版没有其他探索地点的弹窗从独立包查表。"),
    "LOC-000578": ("06004547", "0D67", VERIFIED, "原版仅剩异常黑暗的探索弹窗从独立包查表。"),
    "LOC-000579": ("06004547", "0D88", VERIFIED, "原版从当前位置停止探索的弹窗从独立包查表。"),
    "LOC-000581": ("06004547", "0F43", VERIFIED, "原版无法安全抵达楼梯的提示仍送进消息队列。"),
    "LOC-000583": ("06004547", "1A90", VERIFIED, "原版看不见目标的自动攻击打断消息从独立包查表。"),
    "LOC-014427": ("06004547", "0190", VERIFIED, "原版回合分隔条仍按原条件触发并读取中文资源。"),
    "LOC-002282": ("06008C32", "0200", NEW, "斥责纪事的摘要、壁画、传记均复用归档模板，保留原历史随机、派系颜色及延后展开的人名。"),
    "LOC-001546": ("06007571", "00BB", NEW, "着陆平台原任务完成流程写入三段中文纪事，保持原纪事分类、阶段和派系声望变化顺序。"),
    "LOC-011637": ("0600A3A9", "", VERIFIED, "原版神龛初始化通过揭示事件读取苏丹身份，既有翻译覆盖普通、带绰号与预生成名称。"),
    "LOC-001647": ("06007EB8", "0059", VERIFIED, "原版无可交付秘闻分支读取独立中文资源，原颜色与游戏状态保持。"),
    "LOC-001653": ("06007EB8", "01E3", VERIFIED, "原版秘闻交付结果的单复数、颜色、分享标记及经验顺序已有中文。原始新档秘闻已有中文来源。"),
    "LOC-011649": ("0600BFE6", "", NEW, "壁画按刻制时的作者身份渲染中文名称及归档碑文，保留原始名字、排序和玩家自定义内容。"),
    "LOC-015481": ("0600C339", "0145", VERIFIED, "武器斩首仍走原生模板，核对角色、武器、目标与部位。两种死因继续由原版死亡出口显示中文。"),
    "LOC-015482": ("0600C339", "0183", VERIFIED, "自己的肢体被斩断时使用原生中文反身句，保留原名、部位和显示出口。"),
    "LOC-015483": ("0600C339", "01FA", VERIFIED, "攻击者斩断目标的原生模板从独立包显示名称及部位，保留颜色和英文回退。"),
    "LOC-001691": ("06007FA0", "", VERIFIED, "原水礼纪事的摘要、壁画、传记三段均已有中文，原始人名、液体、派系和历史词池保留。"),
    "LOC-001692": ("06007FA0", "0160", VERIFIED, "水礼纪事原版双语回归覆盖三个原字段、颜色和未来姓名展开。"),
}
GLITCH_BODY_PROBE = "Warm static skill and mutation text: five stock anchors and bilingual builder, markup, and journal replays verified."
PAX_LIMB_PROBE = "Pax limb infection: original infection, failed equip, cure and repeated cure with eight bilingual outputs and stock journal ordering."
CAMPFIRE_PROBE = "Campfire spice pool audit: native meal descriptions captured their original terrain, weighted picks and random streams."
REPUTATION_REASON_PROBE = "Reputation reasons: stock creature generation and description, native deed and council frames, and paired spice draws."
MUTATION_BEARER_PROBE = "Mutation bearers: standalone native mutation XML, selected snippets and Coda journal registration."
CODA_ITEMS_PROBE = "Coda configured items: stock taken and eaten handlers, one-time accomplishments, and native journal events."
CODA_DRINK_STILT_PROBE = "Coda drink and Stilt: native lava resource, first visit and repeat quest gates, and paired Coda records."
CAMPFIRE_INGREDIENT_PROBE = "Campfire ingredients: 192 seeds, five names, original draw order, cleanup, and three random streams."
CAMPFIRE_SALT_PROBE = "Campfire stock salt fallback: original failed ingredient selection, cleanup, and bilingual text."
CAMPFIRE_POPUP_PAIRS = "Campfire completion: all nine audited expansion-to-popup pairs preserved their native arguments."
CAMPFIRE_COOKING_PROBE = "Campfire cooking routes: original preset, ingredient and recipe guards, missing counts, meal completion and application order."
RECIPE_INGREDIENT_PROBE = "Stock solid recipes: 72 mixed and solid cases confirmed display, ingredient label, original name and random streams."
RECIPE_INGREDIENT_DETAIL = "原菜名生成器仍读取食材短名并去色。双语实跑核对固体、混合食材及缺少词库的分支，保留原配方名、图块和随机序列。"
CAMPFIRE_NATIVE_GUARDS = {
    "0600BC5E": (1, "预设餐的饱腹、荤食者不适及进食顺序已双语实跑。", {
        "LOC-004727": ("0026", "Campfire CookPreseMeal error"),
        "LOC-004729": ("00D2", "Campfire CookPresetMeal Carnivorous Sick"),
    }),
    "0600BC61": (6, "按食材做饭的饱腹、技能限制及随机进食路径已双语实跑，六处共用进食出口绑定已核对。", {
        "LOC-004730": ("0026", "Campfire CookFromIngredients error"),
        "LOC-004731": ("01FA", "Campfire CookFromIngredients Error"),
    }),
    "0600BC62": (2, "按食谱做饭的技能、饱腹、空食谱、缺食材数量和成功路径已双语实跑。", {
        "LOC-004771": ("0021", "Campfire CookFromRecipe Error"),
        "LOC-004772": ("004E", "Campfire CookFromRecipe Error"),
        "LOC-004773": ("015B", "Campfire CookFromRecipe Error"),
    }),
}
INGREDIENT_SITES = {
    "LOC-019653": ("PANEL-0600BC6D-00C3", "creaturePossessive"),
    "LOC-019654": ("PANEL-0600BC6D-00DA", "creatureBodyPart"),
    "LOC-019655": ("PANEL-0600BC6D-00F9", "bookName"),
    "LOC-019656": ("PANEL-0600BC6D-0125", "gasName"),
    "LOC-019657": ("PANEL-0600BC6D-0151", "tonicName"),
}
ANNAL_PROBE = "Annal spice pool audit: actual inspiration, sky and forge generators captured incoming pools, final narratives and random streams."
SKY_SOURCE_SITES = {
    "LOC-017951": ("PANEL-060044EE-004E", "抽中的元素名词实际进入纪事、墓铭和两种称号，包含嵌套的骰子面数。"),
    "LOC-017952": ("PANEL-060044EE-00A9", "抽中的 34 种颜色均进入纪事、墓铭和称号，历史 colors 列表仍保存原颜色键。"),
}
SKY_SOURCE_PROOF = ("原 UnderWeirdSky.Generate 在 11 个元素领域共完成 1,408 次双语回放。{}"
                    "原事件类别、地点、纪念碑登记、抽词顺序及四路随机序列一致，男女代词均已核对。")
BIRTH_PROBE = "Annal births: 1,584 original birth and foundling events, with paired draw and display receipts."
RITUAL_PROBE = "Annal ritual: 792 original events and native fixed spice field reads."
BANDIT_PROBE = "Annal bandits: 792 original capture events with the native result and entropy-state receipts."
FORGE_ITEM_PROBE = "Annal forge items: both surfaces consume the same recorded original item."
FORGE_NAME_PROBE = "Forge item naming: 1,536 stock forge events with both profession paths and paired color inputs."
FORGE_DISPLAY_SITES = {
    "LOC-017943": ("PANEL-0600449F-006E", "原法先抽描述形容词，遗物保存原值，正文呈现同词条的中文。"),
    "LOC-017944": ("PANEL-0600449F-0090", "同一名词供原命名和历史属性使用，正文与墓铭实际显示对应中文。"),
    "LOC-017945": ("PANEL-0600449F-00DC", "有原职业时，原职业词库的同一器物实际进入纪事与墓铭。"),
    "LOC-017946": ("PANEL-0600449F-0295", "无原职业时，原版先抽职业，再从同一职业抽器物，两个表面显示同一译名。"),
}
FORGE_NAME_REVISIONS = {
    "LOC-016890": ("PANEL-0600449F-043E", "锻造纪事与墓铭复用登记译名，原版名称及冠词用于生成相同色序。"),
}
ROAD_PROBE = "Annal chariot and guild: 2,624 original events with fate, profession and location receipts."
RAMPAGE_PROBE = "Annal battle and rampage: 1,760 original events with item, faction, location and title receipts."
BATTLE_ITEM_PROBE = "Battle item naming: 1,012 stock battles with preserved item registration, paired color inputs and faction articles."
TAVERN_PROBE = "Tavern relics: 704 original events covering purchased and already owned items."
ABDICATION_PROBE = "Annal abdication: 880 original events covering accession and a reigning sultan's refusal."
BLOODY_BATTLE_PROBE = "Bloody battle: 880 original events with regional records, renamed locations and lost-item production."
CHALLENGE_LIBERATION_PROBE = "Sultan challenges and liberation: 3,328 original events with two narratives, survival and city records."
CHALLENGE_DUEL_TYPES = {
    "LOC-016852": ("PANEL-06004495-0157", "challenged the sultan of Qud to a duel", "向卡德的苏丹发起决斗挑战"),
    "LOC-016853": ("PANEL-06004495-016F", "challenged the legitimacy of the sultan of Qud", "质疑卡德苏丹的合法性"),
    "LOC-016854": ("PANEL-06004495-0182", "assassinated the sultan of Qud", "刺杀卡德的苏丹"),
}
CHALLENGE_LIBERATION_OUTPUTS = {
    "LOC-016858": ("PANEL-06004495-0305", "夺位分支沿用原纪事模板，年龄、传统词条和登基措辞已双语回放。"),
    "LOC-016867": ("PANEL-06004495-0606", "击败挑战者沿用原纪事模板，核对苏丹存活、墓铭和地区揭示。"),
    "LOC-016868": ("PANEL-06004495-06DC", "败给挑战者沿用原纪事模板，核对苏丹死亡写入、墓铭与年龄。"),
    "LOC-016904": ("PANEL-060044A7-02D1", "在位苏丹解放城市沿用原纪事模板，核对更名、地点登记和墓铭。"),
    "LOC-016905": ("PANEL-060044A7-039C", "解放城市后加冕沿用原纪事模板，核对面具、更名、君主登记和墓铭。"),
    "LOC-016906": ("PANEL-060044A7-0499", "洗劫城镇沿用原纪事模板，核对伤亡用语、城市登记和墓铭。"),
}
DISCOVERY_PROBE = "Historical discovery: 2,904 original inspiration, false death and administrator events."
DISCOVERY_METHOD_OUTPUTS = {
    "LOC-016881": ("PANEL-0600449D-010B", "诈死纪事与墓铭均使用原称号。中文契约措辞触发原高熵态度，墓铭保持原抽词次序。"),
    "LOC-016874": ("PANEL-0600449B-012B", "原禁绝习俗分支使用中文传统，核对原地区揭示、流亡地和墓铭。"),
    "LOC-016875": ("PANEL-0600449B-020C", "原强制习俗分支使用同一中文传统，核对在位苏丹、地区登记和墓铭。"),
    "LOC-016876": ("PANEL-0600449B-0379", "原禁止往来分支沿用派系名，核对流亡地、地区揭示和墓铭。"),
    "LOC-016877": ("PANEL-0600449B-045A", "原强制往来分支沿用派系名，核对在位苏丹、地区登记和墓铭。"),
    "LOC-016897": ("PANEL-060044A5-0106", "痴迷分支的纪事与墓铭来自同一中文句式，保留新元素登记及原随机序列。"),
    "LOC-016898": ("PANEL-060044A5-0151", "随身携带分支的纪事与墓铭来自同一中文句式，保留新元素登记及原随机序列。"),
}
DISCOVERY_PREFIX_LOC = "LOC-016896"
DISCOVERY_PREFIX_SITE = "PANEL-060044A5-00F1"
DISCOVERY_PREFIX_EVIDENCE = "原灵感事件在 968 组双语回放中同时命中吉日和地区两类开场，吉日使用原中文查表且保持静默揭示。"
CHALLENGE_REVISIONS = {
    "LOC-016864": ("PANEL-06004495-0547", "挑战缘由使用原版抽中的同一传统。修订了纪事组合句式和墓铭人称。"),
}
TAVERN_NAME_REVISIONS = {
    "LOC-016907": ("PANEL-060044AC-0149", "新购遗物按原名检查重名及生成色序，再用同一色序登记中文名。原携带遗物保持原名和颜色。"),
}
BATTLE_ITEM_REVISIONS = {
    "LOC-016825": ("PANEL-06004484-0133", "原器物形容词按相同词库位置提供给命名和战役正文。"),
    "LOC-016826": ("PANEL-06004484-016A", "短式命名保留原形容词词根、派系选词及着色调用。"),
    "LOC-016827": ("PANEL-06004484-01B9", "称号式命名保留原词根、派系选词和冠词解析。"),
}
CHARIOT_TEMPLATE_REVISIONS = {
    "LOC-016871": ("PANEL-06004498-01FF", "原派系救援分支保留先抽行程、再抽介词的顺序，双语核对救援及派系关系。"),
    "LOC-016872": ("PANEL-06004498-0333", "原拜师分支保留行程与介词抽取次序，21 个职业等级实跑并核对所存原值和中文显示。"),
    "LOC-016873": ("PANEL-06004498-0451", "原遇难分支保留行程与介词抽取次序，核对年龄、墓铭及生存状态。"),
}
BANDIT_TEMPLATE_REVISIONS = {
    "LOC-016845": ("PANEL-06004493-0165", "原名词和词根先按原顺序抽取，中文称号显示其译名，武器词库与随机序列均已核对。"),
    "LOC-016846": ("PANEL-06004493-01A0", "击杀分支已双语回放，纪事与墓铭使用完整中文，原熵崇拜状态写入一致。"),
    "LOC-016847": ("PANEL-06004493-0285", "逃脱分支已双语回放，纪事与墓铭保留原囚禁时长、逃往地点及随机序列。"),
}
BIRTH_TEMPLATE_REVISIONS = {
    "LOC-016830": ("PANEL-06004486-0048", "原元素名词先抽取，中文奇迹模板在显示时绑定对应译名。"),
    "LOC-016831": ("PANEL-06004486-0087", "保留原词语随机选择，再由中文称号模板转换所选名词。"),
    "LOC-016832": ("PANEL-06004486-009A", "中文称号绑定原抽取的形容词和名词，保留原顺序及随机序列。"),
    "LOC-016836": ("PANEL-06004488-0176", "中文派系称号恢复原冠词分支的抽取，显示时省略冠词，两种语言随机序列一致。"),
}
DIMENSION_PROBE = "Dimension vocabulary: 512 native worlds with journal, equipment and creature consumers and full random traces."
PSYCHIC_FACTION_DIMENSION_PROBE = "Psychic faction dimensions: native faction initialization and journal observation replayed across 128 seeds."
RUINS_NAME_PROBE = "Ruins vocabulary: 3,072 original name generations across six stock pool combinations, map note and random traces."
FARM_NAME_PROBE = "Farm vocabulary: 768 stock generated farms, all three frames, map note, and random traces."
FARM_FALLBACK_PROBE = "Farm fallbacks: stock mutant and sultan names, original article, and rendered map in both languages."
FARM_NATIVE_PROOF = "双语回放核对原诊断分支、地图名称、抽词顺序和随机序列。"
SPREAD_PAX_GENERATION_PROBE = "Spread Klanq generation: 128 stock seeds, both starts, every depth and place title in the log and completion."
SPREAD_PAX_GENERATION_SITES = {
    "LOC-012323": ("PANEL-06006E13-0080", "原 Init 生成深度 20 层的原目标，任务日志与完成提示实际显示中文标题。"),
    "LOC-012329": ("PANEL-06006E13-0234", "原 Init 生成 11 个地点的原目标，标题与正文进入中文任务日志，完成提示也读取标题。"),
}
FARM_NATIVE_SITES = {
    "LOC-020617": ("PANEL-06003DEB-0042", "XRL.Language.Strings::_S",
                   "变异人造名返回空值或空串时，原分支读取「乌里斯特」，并送到中文地图标记。"),
    "LOC-020620": ("PANEL-06003DEB-00CE", "XRL.Language.Strings::_T",
                   "原冠词分支读取「该」，地名模板按中文语序省略冠词，英文保留 the。"),
    "LOC-020622": ("PANEL-06003DEB-016B", "XRL.Language.Strings::_S",
                   "苏丹名根为空时，原分支读取「乌里斯特」，并送到中文地图标记。"),
}
FARM_SOURCE_SITES = {
    "LOC-020623": ("PANEL-06003DEB-01B1", "猪场和星苹果园各自从原类别词库抽取后缀，含嵌套的通用农场后缀。"),
    "LOC-020624": ("PANEL-06003DEB-01C8", "原 shire 分支抽中的后缀进入中文地图标记。"),
    "LOC-020625": ("PANEL-06003DEB-01FC", "两类农场按原分支抽取前缀，含嵌套的通用前缀。"),
    "LOC-020626": ("PANEL-06003DEB-020C", "前缀和 shire 后缀按原模板分支进入同一个完整中文地图标记。"),
}
REGION_NAME_PROBE = "Region vocabulary: 3,072 original region generations, four principles, both map names and random traces."
MARRIAGE_GENERATOR_PROBE = "Marriage alliances: 1,920 original weddings with faction gifts, professions and bilingual display receipts."
MARRIAGE_GIFT_REVISION = {
    "LOC-016910": ("PANEL-060044AE-0128", "婚礼贺礼沿用原派系词和祝词的抽取顺序，派系名在中文中完整显示。"
                   "原器物类型、历史登记、着色与随机序列均已双语验证。"),
}
MARRIAGE_NAME_PROBE = "Marriage titles: 384 original marriages, male, female and fallback, and the original cognomen display."
FOOD_FLAVOR_PROBE = "Food flavor vocabulary: 89 stock blueprint messages through the original eating popup and ordered consume flow."
LIQUID_VOCABULARY_PROBE = "Liquid vocabulary: native language index and blueprint merge, 27 liquids, exact names, adjectives and physical fields."
CONFIGURED_NOTICE_PROBE = ("Configured discovery and projectile notices: 28 render discoveries, "
                           "2 conversation discoveries and 20 projectile blueprint routes.")
CONFIGURED_PET_PROBE = "Pet blueprint responses: 23 native tags entered Pettable.Pet and emitted language-specific text."
PREACHER_PROBE = "Preacher: 102 native book pages and six frozen branches through original dialogue, log and particle routes."
PREACHER_WRAPPERS = "Preacher wrappers: default shout, custom say, unrecognized wrapper and default frozen message."
PREACHER_SITES = {
    "LOC-003177": ("PANEL-06009CAF-004B", "原 PreacherHomily 冻结出口已回放默认和五个蓝图覆盖。核对主动交谈仍走日志、听不见时静默和英文回退。"),
    "LOC-016232": ("PANEL-06009CB2-0041", "原 Preacher 构造默认 Prefix，经父对象名称替换进入中文喊话。默认 Quotes 的 34 页均实跑。"),
    "LOC-016233": ("PANEL-06009CB2-004C", "原 Preacher 构造默认 Frozen，在原冻结出口显示完整中文并保留英文回退。"),
    "LOC-016234": ("PANEL-06009CB2-0057", "原 Preacher 构造默认 Postfix，中文引用在原日志、主动对话和浮字中完成标色和引号闭合。"),
}
CONFIGURED_NOTICE_OUTLETS = {
    "LOC-004404": ("PANEL-0600B151-0063", "TreatAsSolid.Match(Cell, …)", "按原命中与可见性输出地格阻挡提示。"),
    "LOC-004405": ("PANEL-0600B154-0091", "TreatAsSolid.Match(GameObject, …, out …)", "原带复查参数的对象出口核对常态场阻挡、静默和去重。"),
    "LOC-004406": ("PANEL-0600B155-0089", "TreatAsSolid.Match(GameObject, …)", "原对象出口核对常态场阻挡、静默和去重。"),
    "LOC-011472": ("PANEL-0600BC18-0048", "SecretObject.Render", "28 个原生对象的初次发现消息先于登记提示。"),
    "LOC-004700": ("PANEL-0600BC20-007D", "SecretObjectTalk.HandleEvent", "两条原对话结束事件透传中文弹窗及地图登记。"),
}
PROJECTILE_RAW_PROOF = "原版 DLL 双语回放验证中文蓝图与未合并的原始文本均可经原出口显示。"
CONFIGURED_NARRATION_PROBE = "Configured growth and mirrorshades: baked blueprint fields, original expiration and seeded reflection."
CONFIGURED_NARRATION_SITES = {
    "LOC-015530": ("PANEL-NARRATIVE-XML-Items.xml:Mirrorshades:RefractLight.Verb", "Mirrorshades.RefractLight",
                   "原对象加载器读取镜面墨镜的反射动词。双语用同一初始种子和偏转角，中文由原射弹叙述出口输出。"),
    "LOC-015578": ("PANEL-NARRATIVE-XML-Creatures.xml:Gorged Growth:FallsApart.Message", "Gorged Growth.FallsApart",
                   "原对象加载器读取饱胀增生体的崩解配置。原倒计时耗尽时把完整中文送给死亡输出，保持英文回退。"),
}
DIMENSION_NAME_POOL = "spice.extradimensional.dimensionNames"
DIMENSION_KINDS = {
    "3Dshapes": "Shape",
    "2Dshapes": "Shape",
    "geometricPatterns": "Shape",
    "colors": "Material",
    "metals": "Material",
    "realm": "Region",
    "void": "Region",
    "vacuous": "Quality",
    "immense": "Quality",
}
DAMAGE_PROBE = "Damage deaths: 336 stock built-in inputs, 22 blueprint branches, 2 health fallbacks"
DAMAGE_MESSAGE_PROBE = "Blueprint damage messages: 45 stock fields, native log, player and observer, zero, one, twelve, and English fallback."
BLUEPRINT_DAMAGE_SINK_PROBE = "Blueprint damage sink: all 45 configured fields through native player log, popup, observer and visibility gates."
COMPLETED_DAMAGE_SINK_PROBE = "Completed damage sink: native Sunder Mind, popup, visibility, diagnostic, silent zero and configured output order."
FOLLOWER_DAMAGE_INTERRUPT_PROBE = "Follower damage interrupt: actual seen and heard injury routes, direction, threat indicator, silence and HP."
ARCHIVED_DAMAGE_PROBE = "Archived damage causes: twelve stock sites, five native producers, seven bilingual log families, unchanged HP and silence."
ARCHIVED_DAMAGE_SITES = {
    "LOC-013182": ("PANEL-060089E5-008F", "HulkHoney", True),
    "LOC-013184": ("PANEL-06008B82-00BA", "Poison", True),
    "LOC-013193": ("PANEL-06008BBA-005B", "Poison", True),
    "LOC-013197": ("PANEL-06008BC9-0074", "Poison", True),
    "LOC-013327": ("PANEL-0600A420-00BE", "CryogenicMist", True),
    "LOC-013335": ("PANEL-0600A45A-00D7", "Poison", False),
    "LOC-013469": ("PANEL-0600BEC0-0773", "MachinePress", False),
    "LOC-013484": ("PANEL-0600C05B-00EB", "WallFlame", False),
    "LOC-013512": ("PANEL-0600C5A0-0380", "ShieldSlam", False),
    "LOC-013269": ("PANEL-06009901-01EF", "Explosion", False),
    "LOC-015489": ("PANEL-06009259-027B", "Explosion", False),
    "LOC-015490": ("PANEL-06009259-0439", "Explosion", False),
}
NEW_LOG_RECEIPTS = {
    "LOC-001127": ("PANEL-06006E17-009A", PAX_LIMB_PROBE,
                   "原 SpreadPax.Finish 的解除感染弹窗双语实跑，保留原部位和弹窗先于纪事的顺序。"),
    "LOC-001681": ("PANEL-06007F34-02C3", PAX_LIMB_PROBE,
                   "原 InfectLimb 成功感染弹窗实跑，保留原部位、感染名称、记录顺序和失败分支。"),
    "LOC-004548": ("PANEL-0600B8C3-00A5", "Clockwork and flywheel breakage:",
                   "原 Flywheel.FireEvent 经 AddPlayerMessage 输出，默认与配置描述、中英文、颜色、可见性及原爆炸参数通过。"),
    "LOC-014498": ("PANEL-060079F6-0155", "Stolen goods: the native drop-off goal",
                   "原 MoveToDropoff 的出口双语通过，确认可见分支、同一件物品转移、原颜色及英文回退。"),
    "LOC-014402": ("PANEL-06003BC2-025D", GLITCH_BODY_PROBE,
                   "原 GlitchSkills 的技能转换正文和纪事入口核对精确挂钩，双语回放所有格、两个技能名、颜色和换行。"),
    "LOC-014404": ("PANEL-06003BC3-00FF", GLITCH_BODY_PROBE,
                   "实跑原 GlitchMutations 的无变异提前返回及无可替换变异分支，核对开头提示、原 UsePopup 值和纪事。"),
    "LOC-014406": ("PANEL-06003BC3-0434", GLITCH_BODY_PROBE,
                   "原 GlitchMutations 的结果构造以及送入弹窗的调用已定位。双语回放变异名和换行，实跑空结果并核对原开关。"),
}
ITEM_AND_COMBAT_PROBE = "Archived item and combat displays: quantum adjective, energy rack counts, both missile failures and the engulfed flight gate."
OUTSIDE_RECEIPTS = {
    "LOC-001129": ("06006E17", PAX_LIMB_PROBE,
                   "原解除感染正文、壁画、圣传和弹窗双语实跑，核对日期、部位、历史占位符、词库及原触发条件。"),
    "LOC-001130": ("06006E17", PAX_LIMB_PROBE,
                   "原解除感染圣传进入纪事入口，保留原神话领域只取一次及后续历史词库展开。"),
    "LOC-001676": ("06007F34", PAX_LIMB_PROBE,
                   "原感染正文、壁画、圣传和弹窗双语实跑，核对感染及部位名称、原地标、历史占位符和顺序。"),
    "LOC-001677": ("06007F34", PAX_LIMB_PROBE,
                   "原感染圣传进入纪事入口，双语核对原地标、历史占位符以及失败时静默。"),
    "LOC-012073": ("06008BFA", ITEM_AND_COMBAT_PROBE,
                   "原量子稳定名称事件的普通显示及引用分支均以双语重放，保留原引用排除条件。"),
    "LOC-012273": ("0600B879", ITEM_AND_COMBAT_PROBE,
                   "原电池架名称事件实跑 0、1、2、3 枚电池，核对颜色、数量和工艺界面的隐藏条件。"),
    "LOC-013748": ("06009E5F", "Custom visage: 2 native faction selector paths",
                   "原面部重塑选择器双语实跑手选和取消分支，核对派系顺序、选中 ID 和随机序列。"),
    "LOC-014658": ("06009841", ITEM_AND_COMBAT_PROBE,
                   "原 FireMissileWeapon 的无装备与无合适武器失败分支均实跑，核对原返回值和双语弹窗。"),
    "LOC-014667": ("06009A5D", ITEM_AND_COMBAT_PROBE,
                   "原吞裹飞行限制事件双语实跑有提示及静默分支，核对原返回值和当前被吞裹对象。"),
}
OLD_ROUTE_RECEIPTS = {
    "reward-and-speech-0.41": ("Reward and zealot: stock reward menu", {"new Harmony display"}),
    "journal-notes-0.36": ("Journal notes: seven tab identities", {"new Harmony display"}),
    "village-coda-0.42": ("Village Coda: 5 stock endings", {"new Harmony display"}),
    "special-deaths-0.47": ("Special deaths:", {"existing native lookup verified"}),
}


def json_read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def archive_entries(release):
    coverage = json_read(release / "current-coverage.json")
    receipt = json_read(release / "verification.json")
    actual = (
        digest(release / "Assembly-CSharp.dll"),
        digest(release / "Strings.RightPanelLog.zh.xml"),
    )
    if actual != (coverage["assembly_sha256"], coverage["xml_sha256"]) or actual != (
        receipt["patch_sha256"], receipt["xml_sha256"],
    ):
        raise ValueError("Archived coverage manifest does not match the archived DLL and XML.")
    return {row["loc"]: row for row in coverage["entries"] if row["status"] == "existing_confirmed_round2"}


def changed_methods(inventory, release):
    table = inventory / "DLL代码变更清单.csv"
    receipt = json_read(inventory / "inventory.json")
    stock = json_read(AUDIT.parent / "coverage-proof.json")
    archived = json_read(release / "verification.json")
    if (receipt["stock_sha256"], receipt["patch_sha256"], receipt["catalog_sha256"], receipt["inventory_sha256"]) != (
        stock["stock_sha256"], archived["patch_sha256"], archived["xml_sha256"], digest(table),
    ):
        raise ValueError("The binary method inventory does not match the archive and stock call audit.")
    return {row["stock_token"].upper() for row in csv_rows(table)
            if row["kind"] == "method" and row["change"] in ("body", "body-and-metadata")}


def gospel_producers():
    producers = {}
    for source in json_read(AUDIT.parent / "history-gospel-spice-sources.json")["sources"]:
        for site in source.get("asset_sites", ()):
            producers.setdefault(site, set()).update(source.get("producer_sites", ()))
    return producers


def hooks(path):
    return {token: names for token, names in
            (line.split("\t", 1) for line in path.read_text(encoding="utf-8-sig").splitlines()[1:])}


def fresh(path, stamp):
    if path.stat().st_mtime_ns < stamp:
        raise ValueError(f"Receipt predates the staged build: {path}")
    return path


def chat_evidence(local, preview, stamp):
    assets = {}
    for obj in ET.parse(preview / "QudZhBase.Objects.xml").iter("object"):
        part = obj.find("part[@Name='Chat']")
        if part is not None and part.get("Says") is not None:
            assets[obj.get("Name")] = part.get("Says")
    pairs = [{row["Blueprint"]: row for row in csv_rows(fresh(local / f"harmony-object-chat-{lang}.csv", stamp))}
             for lang in ("zh", "en")]
    if assets.keys() != pairs[0].keys() or assets.keys() != pairs[1].keys():
        raise ValueError("The bilingual chat receipts do not match the staged object identities.")
    return {key for key, text in assets.items() if text == pairs[0][key]["Says"] and pairs[1][key]["Log"]
            and all(map(complete_chinese, pairs[0][key]["Log"].splitlines()))
            and (not pairs[0][key]["Inspection"] or complete_chinese(pairs[0][key]["Inspection"]))}


def chronicle_evidence(selected, entries, local, log, stamp):
    results = {}
    if log.count("Annal and meal spice: 16 original call sites, 336 annal samples, 48 meals") == 2:
        meal_sources = json_read(AUDIT.parent / "meal-text-sources.json")["eating"]
        for loc in (MEAL_SITES | {"LOC-019658"}) & selected.keys():
            site = entries[loc]["site"]
            if site in meal_sources or site == "PANEL-MEAL-SPICE-cooking.ate:0":
                results[loc] = (VERIFIED, "Campfire 的 9 个原版进食出口已核对挂钩。cooking.ate 唯一位置经过 "
                                          "48 次双语渲染，原扩展的选择及随机序列保持一致。")
        if log.count(CAMPFIRE_POPUP_PAIRS) == 2 and log.count(CAMPFIRE_COOKING_PROBE) == 2:
            origins = {popup: producer for producer, popup in meal_sources.items()}
            verified_producers = {entries[loc]["site"] for loc in MEAL_SITES & entries.keys()}
            if set(meal_sources) != verified_producers or len(origins) != 9:
                raise ValueError("The nine audited native campfire popup routes do not match their archived producers.")
            for loc in selected:
                entry = entries[loc]
                producer = origins.get(entry["site"])
                if entry["strategy"] != "existing_localized_spice_lookup" or producer is None:
                    continue
                if entry["site"] == "PANEL-0600BC5E-005C":
                    proof = "原 CookPresetMeal 双语实跑，进食弹窗先于效果、保留日志开关，饱腹分支继续沿用原提示。"
                else:
                    proof = "本调用的完整 IL 已核对，已验证的中英文共用正文直接传入原 Popup.Show，保留原弹窗参数。"
                results[loc] = (VERIFIED, f"{producer} → {entry['site']}。{proof}")
        rows = [csv_rows(fresh(local / f"harmony-chronicle-spice-{lang}.csv", stamp)) for lang in ("zh", "en")]
        accepted_en = {(row["LOC"], row["Seed"], row["Original"]) for row in rows[1] if row["Displayed"] == row["Original"]}
        counts = Counter(row["LOC"] for row in rows[0] if (row["LOC"], row["Seed"], row["Original"]) in accepted_en
                         and complete_chinese(row["Displayed"]))
        for loc in selected.keys() & counts.keys():
            if counts[loc] == 48:
                results[loc] = (VERIFIED, "原版 HistoricEvent.Expand 的精确调用锚点及当前 Harmony 挂钩已核对。"
                                          "对应 LOC 的 48 个中英文样例及原随机序列均通过。")
    return results


def campfire_evidence(selected, entries, local, preview, stamp):
    prefix = "spice.nativeTemplateReview."
    resource_path = preview / "historyspice.qudzh.json"
    spice = json_read(resource_path)["spice"]["nativeTemplateReview"]
    stamp = max(stamp, resource_path.stat().st_mtime_ns)
    design = {row["id"]: row["design"] for row in json_read(AUDIT.parent / "loc-design-marks.json")
              if row["id"].startswith("PANEL-MEAL-SPICE-")}
    paired = []
    for lang in ("en", "zh"):
        receipt = fresh(local / f"harmony-campfire-spice-{lang}.jsonl", stamp)
        with receipt.open(encoding="utf-8-sig") as stream:
            rows = list(map(json.loads, stream))
        by_seed = {(row["terrain"], row["seed"]): row for row in rows}
        if len(by_seed) != len(rows) or not by_seed:
            raise ValueError(f"Missing or duplicate native campfire samples: {receipt}")
        paired.append(by_seed)
    english, chinese = paired
    if english.keys() != chinese.keys():
        raise ValueError("The bilingual campfire terrain and seed sets differ.")

    seen = {}
    for sample, zh in chinese.items():
        en = english[sample]
        if en.get("target") != zh.get("target"):
            raise ValueError(f"The directed meal fixture selected a different target: {sample}")
        display = zh["display"]
        if (not complete_chinese(display) or re.search(r"[A-Za-z]", MARKUP.sub("", display))
                or "<spice" in display or "<undefined" in display or not zh["picks"] or "〔第2轮〕" in en["display"]
                or any(en[stream] != zh[stream] for stream in ("world", "choice", "history"))):
            continue
        en_paths = [pick["path"].removeprefix("spice.") for pick in en["picks"]]
        zh_paths = [pick["path"].removeprefix("spice.").removeprefix("nativeTemplateReview.") for pick in zh["picks"]]
        if en_paths != zh_paths:
            continue
        for path, stock, reviewed in zip(en_paths, en["picks"], zh["picks"]):
            if reviewed["path"].startswith(prefix):
                identity = path, stock["raw"], reviewed["raw"]
                seen.setdefault(identity, sample)

    verified = {}
    for loc in selected:
        entry = entries[loc]
        if entry["strategy"] != "localized_campfire_spice":
            continue
        site = entry["site"]
        pool, index = site.removeprefix("PANEL-MEAL-SPICE-").rsplit(":", 1)
        expected = design[site]["variants"][0]["id"]
        parent = pool.rpartition(".")[0]
        expanded = expected.replace("=^:", "=spice:" + parent + ".")
        resource = spice
        for segment in pool.split("."):
            resource = resource.get(segment) if isinstance(resource, dict) else None
        if not isinstance(resource, list) or int(index) >= len(resource):
            continue
        key = f"{pool}[{index}]", expanded, resource[int(index)]
        if key in seen:
            terrain, seed = seen[key]
            mode = "受控随机回放" if chinese[terrain, seed].get("target") else "原随机回放"
            verified[loc] = (VERIFIED,
                f"原 DescribeMeal 在 {terrain} 地形的{mode} {seed} 命中 {pool}[{index}]。"
                "中英文词库位置、命中次序和三套随机序列一致。中文词条与发布资源一致，整段菜单文本通过残留检查。")
    return verified


def reputation_reason_evidence(selected, entries, local, preview, stamp):
    prefix = "spice.nativeTemplateReview."
    resource = preview / "historyspice.qudzh.json"
    overlay = json_read(resource)["spice"]["nativeTemplateReview"]["friendOrFoe"]
    stamp = max(stamp, *(path.stat().st_mtime_ns for path in (
        resource, preview / "Strings.Quests.zh.xml", preview / "QudZhBase.Strings.zh.xml", preview / "QudZhBase.Factions.xml")))
    design = {row["id"]: row for row in json_read(AUDIT.parent / "loc-design-marks.json")
              if row["design"]["strategy"] == "localized_reputation_reason_choice"}
    paired = []
    for lang in ("en", "zh"):
        receipt = fresh(local / f"harmony-reputation-reasons-{lang}.jsonl", stamp)
        with receipt.open(encoding="utf-8-sig") as stream:
            rows = list(map(json.loads, stream))
        keyed = {(row["pool"], row["index"], row["status"], row["seed"]): row for row in rows}
        if not rows or len(keyed) != len(rows):
            raise ValueError(f"Missing or duplicate reputation reason samples: {receipt}")
        paired.append(keyed)
    english, chinese = paired
    if english.keys() != chinese.keys():
        raise ValueError("The bilingual reputation reason selections differ.")

    verified = {}
    verified_heb_hate = set()
    for loc in selected:
        entry = entries[loc]
        if entry["strategy"] != "localized_reputation_reason_choice":
            continue
        anchor = design[entry["site"]]
        _, namespace, group, family, index = anchor["definition"]["json_path"]
        requested = f"{namespace}.{group}.{family}"
        path = f"{requested}[{index}]"
        stock = anchor["design"]["variants"][0]["id"]
        reviewed = overlay[group][family][index]
        statuses = ("friend",) if family == "likeReasons" else ("dislike", "hate")
        for status in statuses:
            for seed in range(8):
                key = requested, index, status, seed
                en, zh = english[key], chinese[key]
                if (not en["picks"] or not zh["picks"]
                        or en["picks"][0] != {"path": f"spice.{path}", "raw": stock}
                        or zh["picks"][0] != {"path": prefix + path, "raw": reviewed}
                        or [item["path"].removeprefix("spice.") for item in en["picks"]]
                        != [item["path"].removeprefix("spice.").removeprefix("nativeTemplateReview.") for item in zh["picks"]]
                        or any(en[field] != zh[field] for field in ("feeling", "world", "choice", "history", "text"))
                        or any("〔第2轮〕" in en[field] for field in ("reason", "look", "popup", "accusation"))
                        or any(not complete_chinese(zh[field]) or re.search(r"[A-Za-z=]|<spice|<undefined", MARKUP.sub("", zh[field]))
                               for field in ("reason", "look", "popup", "accusation") if zh[field])):
                    break
            else:
                continue
            break
        else:
            displays = "生物声望说明、派系契据模板" if group == "default" else "生物声望说明"
            if family == "hateReasons":
                displays += "、议会喊话模板"
            verified[loc] = (VERIFIED, f"原 GivesRep.FillInRelatedFactions 命中归档的 {path} 并写入原派系关系。"
                                        f"已渲染{displays}，核对内层抽样位置、颜色及四套随机序列。")
            if group == "HEB" and family == "hateReasons":
                verified_heb_hate.add(index)
    heb = "LOC-016497"
    if (heb in selected and entries[heb]["site"] == "PANEL-06009B29-000A"
            and verified_heb_hate == set(range(len(overlay["HEB"]["hateReasons"])))):
        source = "=spice:friendOrFoe.$spiceKey.hateReasons.!random="
        replacements = {value(node) for node in ET.parse(preview / "Strings.Quests.zh.xml").iter("string")
                        if node.get("Context") == "GenerateFriendOrFoe HEB" and node.get("ID") == source}
        if replacements != {"=spice:nativeTemplateReview.friendOrFoe.$spiceKey.hateReasons.!random="}:
            raise ValueError("The original HEB hate lookup lost its scoped pool selector.")
        verified[heb] = (VERIFIED, "原 HEB 仇视查表的六个词槽均经生物派系关系进入显示。双语核对讨厌、仇视、议会文本和四套随机序列。")
    return verified


def mutation_bearer_evidence(selected, entries, local, preview, stamp):
    source = preview / "QudZhBase.Mutations.xml"
    stamp = max(stamp, source.stat().st_mtime_ns, (preview / "Mutations.QudZh.zh.xml").stat().st_mtime_ns,
                (preview / "historyspice.qudzh.json").stat().st_mtime_ns,
                (preview / "Strings.Quests.zh.xml").stat().st_mtime_ns)
    configured = {row.get("Name"): row.get("BearerDescription") for row in ET.parse(source).iter("mutation")
                  if row.get("BearerDescription")}
    design = {row["id"]: row for row in json_read(AUDIT.parent / "loc-design-marks.json")
              if row["id"].startswith("PANEL-CODA-mutation-")}
    paired = []
    for lang in ("en", "zh"):
        receipt = fresh(local / f"harmony-mutation-bearers-{lang}.jsonl", stamp)
        with receipt.open(encoding="utf-8-sig") as stream:
            rows = list(map(json.loads, stream))
        keyed = {row["Name"]: row for row in rows}
        if not rows or len(keyed) != len(rows):
            raise ValueError(f"Missing or duplicate mutation bearers: {receipt}")
        paired.append(keyed)
    english, chinese = paired
    verified = {}
    for loc in selected:
        entry = entries[loc]
        anchor = design.get(entry["site"])
        if entry["strategy"] != "localized_coda_configuration" or anchor is None:
            continue
        name = anchor["definition"]["name"]
        variant = anchor["design"]["variants"][0]
        en, zh = english.get(name), chinese.get(name)
        if (not en or not zh or en["bound"] != name or zh["bound"] != name
                or en["snippet"] != variant["id"] or zh["snippet"] != configured.get(name)
                or any(en[field] != zh[field] for field in (
                    "domain", "year", "ID", "world", "choice", "history", "text", "muralRandom"))):
            continue
        displays = (zh["snippet"], zh["revealed"], zh["journal"], zh["mural"])
        if any(not complete_chinese(line) or re.search(r"[A-Za-z=]|<spice|<undefined", MARKUP.sub("", line))
               for line in displays):
            continue
        verified[loc] = (VERIFIED, f"独立发布资源经原 MutationFactory 加载，原 GetBearerDescription 读取 {name} 的归档字段。"
                                      "以返回值回放基因组失稳模板，实跑原 AddAccomplishment 和 GenerateSultanEntity，"
                                      "比对尾声事件、日志 ID、年份及双语随机状态。")
    return verified


def coda_item_evidence(selected, entries, local, preview, stamp):
    source = preview / "QudZhBase.Objects.xml"
    stamp = max(stamp, source.stat().st_mtime_ns, (preview / "historyspice.qudzh.json").stat().st_mtime_ns,
                (preview / "QudZhBase.Strings.zh.xml").stat().st_mtime_ns)
    configured = {obj.get("Name"): part.get("Gospel")
                  for obj in ET.parse(source).iter("object") for part in obj.findall("part")
                  if part.get("Name") in {"TakenAccomplishment", "EatenAccomplishment"} and part.get("Gospel")}
    design = {row["id"]: row for row in json_read(AUDIT.parent / "loc-design-marks.json")
              if row["id"].startswith(("PANEL-CODA-taken-", "PANEL-CODA-eaten-"))}
    paired = []
    for lang in ("en", "zh"):
        receipt = fresh(local / f"harmony-coda-items-{lang}.jsonl", stamp)
        with receipt.open(encoding="utf-8-sig") as stream:
            rows = list(map(json.loads, stream))
        keyed = {row["name"]: row for row in rows}
        if len(rows) != 9 or len(keyed) != len(rows):
            raise ValueError(f"Missing or duplicate Coda item cases: {receipt}")
        paired.append(keyed)
    english, chinese = paired
    if english.keys() != chinese.keys():
        raise ValueError("The bilingual Coda item sets differ.")
    verified = {}
    verified_names = Counter()
    for loc in selected:
        entry = entries[loc]
        anchor = design.get(entry["site"])
        if entry["strategy"] != "localized_coda_configuration" or anchor is None:
            continue
        name = anchor["definition"]["name"]
        en, zh = english[name], chinese[name]
        revised = name in CODA_ITEM_GOSPELS
        if (en["template"] != anchor["design"]["variants"][0]["id"] or zh["template"] != configured.get(name)
                or en["codaDeferredQueries"] != int(revised) or zh["codaDeferredQueries"]
                or any(en[field] != zh[field] for field in ("year", "ID", "world", "choice", "history", "text"))
                or any(not complete_chinese(zh[field]) or re.search(r"[A-Za-z=]|<undefined", MARKUP.sub("", zh[field]))
                       for field in ("gospel", "Text", "MuralText"))):
            continue
        mode = "原词库查询无法解析玩家元素，按原分支写成完整中文，不增加随机抽取。" if revised else "原版对象加载器读取归档配置。"
        verified[loc] = (NEW if revised else VERIFIED, f"{name}。{mode}双语实跑拾取或进食功绩，确认仅玩家首次触发，"
                         "并核对同一尾声事件与日志所见正文、颜色、年份和随机状态。")
        verified_names["eaten" if entry["site"].startswith("PANEL-CODA-eaten-") else "taken"] += 1
    for loc, (site, source, count) in {
        "LOC-002690": ("PANEL-06009423-00C2", "taken", 6),
        "LOC-002696": ("PANEL-06009427-00E5", "eaten", 3),
    }.items():
        if (loc in selected and entries[loc]["site"] == site and verified_names[source] == count
                and entries[loc]["strategy"] == "existing_configured_coda_gospel"):
            verified[loc] = (VERIFIED, f"原功绩共用出口已双语实跑全部 {count} 个归档对象。"
                                      "玩家首次触发时记录选中正文，NPC 和重复动作保持原行为。")
    return verified


def coda_drink_stilt_evidence(selected, entries, local, preview, stamp):
    quest_name = "O Glorious Shekhinah!"
    quest_path = f"quest[@Name='{quest_name}']"
    lava_path = "liquid[@Name='Lava']/part[@Name='AccomplishmentOnDrink']/gospelText"
    staged_liquid = preview / "QudZhBase.Liquids.xml"
    staged_quest = preview / "QudZhBase.Quests.xml"
    staged_strings = preview / "Strings.Quests.zh.xml"
    stamp = max(stamp, *(path.stat().st_mtime_ns for path in (staged_liquid, staged_quest, staged_strings)))
    stock = ROOT.parent / "CoQ_Data/StreamingAssets/Base"
    templates = {
        "Lava": (ET.parse(stock / "Liquids.xml").findtext(lava_path), ET.parse(staged_liquid).findtext(lava_path)),
        "SixDayStilt": (ET.parse(stock / "Quests.xml").find(quest_path).get("Gospel"),
                        ET.parse(staged_quest).find(quest_path).get("Gospel")),
    }
    paired = []
    for lang in ("en", "zh"):
        receipt = fresh(local / f"harmony-coda-drink-stilt-{lang}.jsonl", stamp)
        with receipt.open(encoding="utf-8-sig") as stream:
            rows = list(map(json.loads, stream))
        keyed = {row["route"]: row for row in rows}
        if len(rows) != len(templates) or keyed.keys() != templates.keys():
            raise ValueError(f"Missing or duplicate Coda drink and Stilt cases: {receipt}")
        paired.append(keyed)
    english, chinese = paired
    verified = {}
    routes = {
        "Lava": ("饮用岩浆的原 AccomplishmentOnDrink.Drank 从原生液体部件读取正文，双语实跑保留饮用者、容器、体积和第三人称。"
                 "原功绩、尾声事件与日志正文一致，地名、角色名、分类及随机序列已核对。",
                 {"LOC-000489": "PANEL-06003BAA-0054", "LOC-017016": "PANEL-CODA-lava-Liquids.xml:Lava:gospelText"},
                 ("雾岬", "石堤", "旅人", "一特拉姆岩浆")),
        "SixDayStilt": ("原 FinishQuest 使用独立任务资源，双语实跑首次六日高跷到访、已到访和重复完成分支。"
                        "核对成就触发、到访状态及尾声事件和日志使用同一正文。",
                        {"LOC-000406": "PANEL-060036F2-01DC"}, ("六日高跷", "旅人", "圣井")),
    }
    for route, (evidence, ids, words) in routes.items():
        en, zh = english[route], chinese[route]
        if ((en["template"], zh["template"]) != templates[route]
                or any(en[field] != zh[field] for field in (
                    "year", "ID", "category", "weight", "world", "choice", "history", "text"))
                or not all(word in zh["gospel"] for word in words)
                or any(not complete_chinese(zh[field]) or re.search(r"[A-Za-z=]|<undefined", MARKUP.sub("", zh[field]))
                       or "〔第2轮〕" in en[field] for field in ("gospel", "Text", "MuralText"))):
            continue
        for loc, site in ids.items():
            if loc in selected and entries[loc]["site"] == site:
                verified[loc] = (VERIFIED, evidence)
    return verified


def annal_evidence(selected, entries, local, preview, stamp, *, verify_births, verify_ritual, verify_bandits, verify_forge_items,
                   verify_forge_names,
                   verify_roads, verify_rampage, verify_battle, verify_tavern, verify_abdication, verify_bloody,
                   verify_challenge_liberation, verify_marriage, verify_discovery):
    prefix = "spice.nativeTemplateReview."
    resource_path = preview / "historyspice.qudzh.json"
    spice = json_read(resource_path)["spice"]["nativeTemplateReview"]
    stamp = max(stamp, resource_path.stat().st_mtime_ns)
    design = {row["id"]: row for row in json_read(AUDIT.parent / "loc-design-marks.json")
              if row["id"].startswith("PANEL-GOSPEL-SPICE-")}
    paired = []
    for lang in ("en", "zh"):
        receipt = fresh(local / f"harmony-annal-spice-{lang}.jsonl", stamp)
        with receipt.open(encoding="utf-8-sig") as stream:
            rows = list(map(json.loads, stream))
        by_seed = {(row["producer"], row["domain"], row["profession"], row["seed"]): row for row in rows}
        if len(by_seed) != len(rows) or not by_seed:
            raise ValueError(f"Missing or duplicate native annal samples: {receipt}")
        paired.append(by_seed)
    english, chinese = paired
    if english.keys() != chinese.keys():
        raise ValueError("The bilingual annal fixture identities differ.")

    routed = {}
    fixed = {}
    projected = {}
    forged = {}
    ranks = {}
    births = {"BornAsHeir", "FoundAsBabe"}
    roads = {"ChariotDrivesOffCliff", "FoundGuild"}
    sample_counts = Counter()
    bandit_results = set()
    chariot_results = set()
    rampage_results = set()
    tavern_paths = Counter()
    abdication_paths = Counter()
    bloody_paths = Counter()
    challenge_paths = Counter()
    liberation_paths = Counter()
    marriage_paths = Counter()
    discovery_producers = {"FakedDeath", "CorruptAdministrator", "InspiringExperience"}
    death_paths = Counter()
    administrator_paths = Counter()
    inspiration_paths = Counter()
    wedding_gift_factions = set()
    challenge_duel_types = set()
    sky_colors = set()
    sky_titles = Counter()
    sky_dice = 0
    city_suffixes = {"platz": "广场", "abad": "阿巴德", "grad": "格勒", " City": "城"}
    challenge_liberation = {"ChallengeSultan", "LiberateCity"}
    forge_paths = Counter()
    forge_terms = {(node.get("Context"), node.get("ID")): node.get("Value")
                   for node in ET.parse(preview / "Strings.Quests.zh.xml").iter("string")
                   if node.get("Context") in {"QudNativeReview Annal adjective", "QudNativeReview Annal noun"}}

    def identity(path):
        return re.sub(r"\['([^']+)'\]", r".\1", path.removeprefix("spice.").removeprefix("nativeTemplateReview."))

    def reviewed_pick(path):
        key, slot = path.removesuffix("]").rsplit("[", 1)
        values = spice
        for component in key.split("."):
            values = values[component]
        return values[int(slot)].removesuffix(MARK).removesuffix("〔本轮〕")

    for sample, zh in chinese.items():
        en = english[sample]
        producer = sample[0]
        strict = producer in (births | roads | challenge_liberation | discovery_producers | {
            "SecretRitual", "CapturedByBandits", "RampageRegion", "BattleItem", "LoseItemAtTavern", "Abdicate", "BloodyBattle",
            "Marry", "UnderWeirdSky",
        })
        strict = strict or (producer == "ForgeItem" and verify_forge_names)
        if ((producer in births and not verify_births) or (producer == "SecretRitual" and not verify_ritual)
                or (producer == "CapturedByBandits" and not verify_bandits) or (producer in roads and not verify_roads)
                or (producer == "RampageRegion" and not verify_rampage) or (producer == "BattleItem" and not verify_battle)
                or (producer == "LoseItemAtTavern" and not verify_tavern) or (producer == "Abdicate" and not verify_abdication)
                or (producer == "BloodyBattle" and not verify_bloody)
                or (producer in challenge_liberation and not verify_challenge_liberation)
                or (producer == "Marry" and not verify_marriage)
                or (producer in discovery_producers and not verify_discovery)):
            continue
        outputs = (zh["display"], zh["tomb"])
        if (not all(complete_chinese(value) and not re.search(r"[A-Za-z]", MARKUP.sub("", value))
                    for value in outputs)
                or any("〔第2轮〕" in en[field] for field in ("display", "tomb"))
                or any(en[stream] != zh[stream] for stream in ("world", "choice", "history"))
                or strict and en["eventRandom"] != zh["eventRandom"]):
            if strict:
                raise ValueError(f"The original annal lost Chinese text or changed a bilingual random stream: {sample}")
            continue
        en_paths = [identity(pick["path"]) for pick in en["picks"]]
        zh_paths = [identity(pick["path"]) for pick in zh["picks"]]
        if en_paths != zh_paths:
            if strict:
                raise ValueError(f"The original annal changed its pool selection or evaluation order: {sample}")
            continue
        sample_counts[producer] += 1
        if producer == "UnderWeirdSky":
            color_index = 1
            if not re.fullmatch(rf"elements\.{re.escape(zh['domain'])}\.nouns\[\d+\]", en_paths[0]):
                raise ValueError(f"The sky event skipped its original element noun: {sample}")
            noun = reviewed_pick(en_paths[0])
            number = "=spice:nativeTemplateReview.numbers.!random="
            if number in noun:
                if not re.fullmatch(r"numbers\[\d+\]", en_paths[1]):
                    raise ValueError(f"The sky event lost its nested dice number: {sample}")
                noun = noun.replace(number, reviewed_pick(en_paths[1]))
                color_index += 1
                sky_dice += 1
            if not re.fullmatch(r"colors\[\d+\]", en_paths[color_index]):
                raise ValueError(f"The sky event skipped its original color pool: {sample}")
            color = reviewed_pick(en_paths[color_index])
            color_key = en["picks"][color_index]["raw"]
            source_title, = en["relations"]["cognomen"]
            display_title, = zh["relations"]["cognomen"]
            immersed = "-in-" in source_title
            if immersed:
                head = source_title.split("-in-", 1)[0].lower()
                display_head = forge_terms.get(("QudNativeReview Annal noun", head), noun)
                expected_title = display_head + "·浸于" + color
            else:
                expected_title = color + "之" + noun
            pronoun = "she" if zh["seed"] % 2 else "he"
            displayed_pronoun = "她" if pronoun == "she" else "他"
            if (display_title != expected_title or any(
                    f"宛如浸在{color}中的{noun}。" not in output or f"「{display_title}」" not in output
                    or f"{displayed_pronoun}曾到过" not in output for output in outputs)
                    or any(en[field] != zh[field] for field in ("category", "duration", "location", "skyPronoun"))
                    or zh["skyPronoun"] != pronoun
                    or en["relations"]["colors"] != zh["relations"]["colors"] or zh["relations"]["colors"] != [color_key]
                    or any(source_title not in en[field] for field in ("display", "tomb"))):
                raise ValueError(f"The sky event changed its history or lost the displayed noun, color or title: {sample}")
            sky_titles[immersed] += 1
            sky_colors.add(en_paths[color_index])
        if producer == "CapturedByBandits":
            keys = ("category", "duration", "attitude", "location")
            if any(en[key] != zh[key] for key in keys):
                raise ValueError(f"The localized capture changed a persisted historical result: {sample}")
            bandit_results.add((zh["category"], zh["attitude"]))
        if producer == "RampageRegion":
            if (any(en[field] != zh[field] for field in ("category", "duration", "reveal"))
                    or en["relations"]["hatedFactions"] != zh["relations"]["hatedFactions"]
                    or "%0%" in zh["display"] or not zh["tomb"].endswith("〔第2轮〕")):
                raise ValueError(f"The localized rampage changed the regional reveal, rivals or saved date: {sample}")
            rampage_results.add((bool(zh["seed"] & 8), bool(zh["seed"] & 2)))
        if producer == "BattleItem":
            keys = ("category", "duration", "location", "warItem", "warFaction", "colorName", "colorArticle", "colorOutput")
            relations = ("likedFactions", "hatedFactions")
            if (any(en[field] != zh[field] for field in keys)
                    or any(en["relations"].get(key) != zh["relations"].get(key) for key in relations)
                    or MARKUP.findall(en["colorOutput"]) != MARKUP.findall(zh["recordedName"])):
                raise ValueError(f"The localized battle changed its item, factions, color input or resulting colors: {sample}")
        if producer == "LoseItemAtTavern":
            keys = ("category", "duration", "location", "warItem", "reveal", "revealedItemLocation",
                    "existingTavernItem", "colorName", "colorArticle", "colorOutput")
            if (any(en[field] != zh[field] for field in keys)
                    or (en["existingTavernItem"] and en["recordedName"] != zh["recordedName"])
                    or (not en["existingTavernItem"]
                        and MARKUP.findall(en["colorOutput"]) != MARKUP.findall(zh["recordedName"]))):
                raise ValueError(f"The localized tavern changed the item identifier, colors or revelation: {sample}")
            tavern_paths[zh["existingTavernItem"]] += 1
        if producer == "Abdicate":
            if (any(en[field] != zh[field] for field in ("reigning", "crowned", "category", "duration"))
                    or "%" in zh["display"] or not all(value.endswith("〔第2轮〕") for value in outputs)):
                raise ValueError(f"The localized abdication changed the sultan or the rendered era: {sample}")
            abdication_paths[zh["reigning"]] += 1
        if producer == "BloodyBattle":
            keys = ("category", "duration", "reveal", "lostInBattle", "recordedName")
            if (any(en[field] != zh[field] for field in keys) or "%" in zh["display"]
                    or not zh["tomb"].endswith("〔第2轮〕")
                    or (zh["lostInBattle"] and zh["revealedItemLocation"] != zh["renamedLocation"])):
                raise ValueError(f"The localized bloody battle changed the regional or item revelation: {sample}")
            bloody_paths[zh["lostInBattle"], zh["reveal"]] += 1
        if producer in challenge_liberation:
            keys = ("category", "duration", "reigning", "crowned", "alive", "reveal", "relations")
            if (any(en[key] != zh[key] for key in keys)
                    or any(value.count("〔第2轮〕") != 1 or not value.endswith("〔第2轮〕") or "%" in value for value in outputs)):
                raise ValueError(f"The localized challenge or liberation changed its outcome or lost a narrative: {sample}")
        if producer == "ChallengeSultan":
            challenge_paths[zh["category"], zh["reveal"]] += 1
            for loc, (_, english_duel, chinese_duel) in CHALLENGE_DUEL_TYPES.items():
                if zh["category"] == "CrownedSultan" and english_duel in en["display"] and chinese_duel in zh["display"]:
                    challenge_duel_types.add(loc)
        if producer == "LiberateCity":
            suffix = en["renamedLocation"].removeprefix("霜叶")
            if city_suffixes.get(suffix) is None or zh["renamedLocation"] != "霜叶" + city_suffixes[suffix]:
                raise ValueError(f"The localized liberation selected a different place name form: {sample}")
            narrative = "sack" if "sacked 苇村" in en["display"] else "crown" if en["crowned"] else "rename"
            reason = next((reason for prefix, reason in (
                ("Acting against the prohibition on the color", "color"),
                ("Acting against the persecution", "liked faction"),
                ("Acting against the enfranchisement", "hated faction"),
                ("Acting against labor laws", "profession"),
                ("Acting against the prohibition on the practice", "practice"),
            ) if en["display"].startswith(prefix)), None)
            if reason is None:
                raise ValueError(f"Unknown original liberation reason: {sample}")
            liberation_paths[narrative, reason] += 1
        if producer == "Marry":
            keys = ("category", "duration", "warFaction", "warItem", "professionKey", "professionRank", "colorArticle",
                    "weddingSpouse", "weddingFactionMember")
            if (any(en[field] != zh[field] for field in keys)
                    or any(value.count("〔第2轮〕") != 1 or not value.endswith("〔第2轮〕") for value in outputs)
                    or en["relations"].get("likedFactions") != zh["relations"].get("likedFactions")
                    or len(en["relations"]["cognomen"]) != len(zh["relations"]["cognomen"])
                    or not complete_chinese(zh["relations"]["cognomen"][0])):
                raise ValueError(f"The localized marriage changed its faction, profession or marriage record: {sample}")
            if zh["warItem"] is not None:
                if (min(len(en["weddingName"]), len(zh["weddingName"])) < 10
                        or zh["colorOutput"] != zh["recordedName"] or zh["recordedName"] not in zh["display"]
                        or MARKUP.findall(en["colorOutput"]) != MARKUP.findall(zh["colorOutput"])):
                    raise ValueError(f"The original wedding gift did not preserve its color pattern or name: {sample}")
                wedding_gift_factions.add(zh["warFaction"])
            if not any(pick["path"].startswith(f"{prefix}elements.{sample[1]}.weddingConditions[")
                       for pick in zh["projection"]):
                raise ValueError(f"The original wedding conditions did not reach the reviewed element pool: {sample}")
            marriage_paths[bool(zh["warFaction"]), bool(zh["warItem"]), zh["weddingFactionMember"]] += 1
        if producer in discovery_producers:
            keys = ("category", "duration", "attitude", "location", "reveal", "reigning", "alive", "nextRegion", "inspiredElement")
            if (any(en[field] != zh[field] for field in keys)
                    or any(value.count("〔第2轮〕") != 1 or not value.endswith("〔第2轮〕") or "%" in value for value in outputs)):
                raise ValueError(f"The localized discovery changed a history result or lost text: {sample}")
        if producer == "FakedDeath":
            pact = "by a pact with highly entropic beings" in en["display"]
            if (en["attitude"] != ("50" if pact else None) or pact != (FAKED_DEATH_PACT in zh["display"])
                    or (" of 盐丘" in en["recordedName"]) != zh["recordedName"].startswith("盐丘·")):
                raise ValueError(f"The faked death lost its pact trigger or cognomen suffix: {sample}")
            death_paths[pact] += 1
        if producer == "CorruptAdministrator":
            faction = "association with" in en["display"]
            administrator_paths[zh["reigning"], zh["reveal"], faction] += 1
            if not faction and not any(pick["path"].startswith(f"{prefix}elements.{sample[1]}.practices[")
                                       for pick in zh["projection"]):
                raise ValueError(f"The original administrator did not use the localized traditional practice: {sample}")
        if producer == "InspiringExperience":
            carried = "hidden on" in en["display"]
            if carried != ("随身藏着" in zh["display"]) or (zh["reveal"] is None) != zh["display"].startswith("在一个吉日"):
                raise ValueError(f"The original inspiration selected another opening or resolution: {sample}")
            inspiration_paths[carried, zh["reveal"]] += 1
        if producer == "ForgeItem" and verify_forge_names:
            keys = ("category", "duration", "forgedItem", "forgedAdjective", "forgedNoun", "colorName", "colorArticle", "colorOutput")
            adjective = forge_terms.get(("QudNativeReview Annal adjective", zh["forgedAdjective"]))
            noun = forge_terms.get(("QudNativeReview Annal noun", zh["forgedNoun"]))
            if (any(en[field] != zh[field] for field in keys) or not adjective or not noun
                    or adjective not in zh["display"] or any(noun not in output for output in outputs)
                    or MARKUP.findall(en["colorOutput"]) != MARKUP.findall(zh["forgedName"])
                    or not zh["itemProjection"] or any(zh["itemProjection"] not in displayed for displayed in outputs)):
                raise ValueError(f"The localized forge changed its item, text or resulting colors: {sample}")
            profession_pools = [path for path in en_paths if path.startswith("professions.") and ".items[" in path]
            if not profession_pools or (zh["profession"] != "unknown"
                    and not profession_pools[0].startswith(f"professions.{zh['profession']}.items[")):
                raise ValueError(f"The original forge item did not come from the selected profession: {sample}")
            forge_paths[zh["profession"] == "unknown"] += 1
        if producer in roads:
            keys = ("category", "duration", "relations", "professionKey", "professionRank")
            if any(en[key] != zh[key] for key in keys):
                raise ValueError(f"The localized travel or guild event changed a historical outcome: {sample}")
            if producer == "ChariotDrivesOffCliff":
                rank = zh["professionRank"]
                chariot_results.add((zh["category"], rank is not None))
                if rank:
                    path = f"professions.{zh['professionKey']}.training"
                    projection = zh["rankProjection"]
                    if not projection or projection not in zh["display"] or not complete_chinese(projection):
                        raise ValueError(f"The chariot apprenticeship omitted the stored profession rank: {sample}")
                    if any(identity(pick["path"]) == path and pick["raw"] == rank for pick in en["fixedReads"]):
                        ranks.setdefault((path, rank, projection), sample)
        if ((producer in {"FoundAsBabe", "ForgeItem"} and verify_ritual and "fixedReads" in zh)
                or producer in roads or producer == "BloodyBattle"):
            stock_reads = en["fixedReads"]
            reviewed_reads = zh["fixedReads"]
            if [identity(pick["path"]) for pick in stock_reads] != [identity(pick["path"]) for pick in reviewed_reads]:
                if strict:
                    raise ValueError(f"The original annal selected different fixed vocabulary: {sample}")
            else:
                for stock, reviewed in zip(stock_reads, reviewed_reads):
                    if reviewed["path"].startswith(prefix) and any(reviewed["raw"] in text for text in outputs):
                        fixed.setdefault((identity(stock["path"]), stock["raw"], reviewed["raw"]), sample)
        if (producer in {"BornAsHeir", "BattleItem", "LoseItemAtTavern", "Abdicate", "ChallengeSultan", "Marry",
                         "CorruptAdministrator"} or (producer == "ForgeItem" and verify_forge_names)):
            for choice in zh.get("projection") or ():
                if not choice["path"].startswith(prefix):
                    continue
                path = choice["path"].removeprefix(prefix)
                for stock in (pick for pick in en["picks"] if pick["path"] == f"spice.{path}"):
                    routed.setdefault((path, stock["raw"], choice["raw"]), sample)
        for path, stock, reviewed in zip(en_paths, en["picks"], zh["picks"]):
            if reviewed["path"].startswith(prefix):
                if (producer in challenge_liberation and re.fullmatch(
                        r"commonPhrases\.(ascended|killed|pretender|crowned|slaughtered)\[\d+\]", path)
                        and not any(all(part in output for part in re.split(r"=[^=]+=", reviewed["raw"]) if part)
                                    for output in outputs)):
                    raise ValueError(f"The selected Chinese phrase did not reach its narrative: {sample} / {path}")
                if producer == "Marry":
                    term = reviewed["raw"]
                    if re.fullmatch(r"commonPhrases\.(?:marriage|gift)\[\d+\]", path) and term not in (zh["weddingName"] or ""):
                        raise ValueError(f"The original gift label missed its selected Chinese term: {sample} / {path}")
                    if path == "commonPhrases.inHonorOf[2]" and term not in zh["display"]:
                        raise ValueError(f"The original gift appendix missed its selected Chinese term: {sample}")
                routed.setdefault((path, stock["raw"], reviewed["raw"]), sample)
            elif sample[0] in {"UnderWeirdSky", "BornAsHeir"} and re.fullmatch(r"(?:colors|elements\.[^.]+\.nouns)\[\d+\]", path):
                projected.setdefault((path, stock["raw"]), []).append((sample, outputs))
            if (verify_forge_items and producer == "ForgeItem" and re.fullmatch(r"professions\.[^.]+\.items\[\d+\]", path)
                    and en["eventRandom"] == zh["eventRandom"] and en["forgedItem"] == zh["forgedItem"]
                    and zh["itemProjection"] and complete_chinese(zh["itemProjection"])):
                forged.setdefault((path, stock["raw"]), (sample, zh["forgedItem"], zh["itemProjection"]))

    verified = {}
    for loc in selected:
        entry = entries[loc]
        if entry["strategy"] not in ("localized_gospel_spice", "localized_gospel_domain_spice"):
            continue
        row = design[entry["site"]]
        _, *path, index = row["definition"]["json_path"]
        variant = row["design"]["variants"][0]
        if not isinstance(index, int):
            key = ".".join((*path, index))
            resource = spice
            for segment in (*path, index):
                resource = resource.get(segment) if isinstance(resource, dict) else None
            sample = fixed.get((key, variant["id"], resource)) if isinstance(resource, str) else None
            if sample and resource == variant["zh"]:
                verified[loc] = (VERIFIED, f"原 {sample[0]}.Generate 在 {sample[1]}、种子 {sample[3]} 同步读取 {key}。"
                                          "中英文使用相同职业字段，确认译文已进入原纪事或墓铭。")
            elif (sample := ranks.get((key, variant["id"], variant["zh"]))) is not None:
                verified[loc] = (VERIFIED, f"原 ChariotDrivesOffCliff.Generate 在种子 {sample[3]} 读取 {key}，"
                                          f"史册保存 {variant['id']}，纪事实际显示「{variant['zh']}」。")
            continue
        pool = ".".join(path)
        location = f"{pool}[{index}]"
        parent = ".".join(path[:-1])
        expected = (variant["id"].replace("=^:", f"=spice:{parent}.")
                    .replace("=^.set:", f"=spice.set:{parent}."))
        resource = spice
        for segment in path:
            resource = resource.get(segment) if isinstance(resource, dict) else None
        localized_value = resource[index] if isinstance(resource, list) and index < len(resource) else ""
        match = routed.get((location, expected, localized_value))
        evidence = "中文词条与发布资源一致，传记和墓铭均通过残留检查。"
        forged_item = forged.get((location, expected))
        if match is None and forged_item:
            sample, raw_item, shown_item = forged_item
            # ForgeItem stores the unlocalized type for gameplay. Its two display templates call ChronicleWord afterward.
            if shown_item == variant["zh"] or variant["zh"].startswith("=spice:nativeTemplateReview."):
                match = sample
                evidence = f"原史册保留器物类型 {raw_item}，同一中文转换器在纪事与墓铭中实际显示「{shown_item}」。"
        if match is None and complete_chinese(variant["zh"]):
            literal = variant["zh"]
            match = next((sample for sample, outputs in projected.get((location, expected), ())
                          if all(literal in value for value in outputs)), None)
            evidence = f"原词条经判明的中文变量处理器进入传记和墓铭，两处均出现归档译文「{literal}」。"
        if match is not None:
            producer, domain, _, seed = match
            status = NEW if producer == "BornAsHeir" and pool.endswith(".mythicalEvent") and index == 1 else VERIFIED
            if status == NEW:
                evidence += "墓铭按原行为生成并显示一位具名工匠。"
            if localized_value.startswith("=reviewZhAnnalMurderWeapon:"):
                status = NEW
                evidence += "中文保持原先抽武器再抽材质的顺序。"
            if producer == "ChariotDrivesOffCliff" and pool in {"commonPhrases.whileTraveling", "commonPhrases.in"}:
                status = NEW
                evidence += "中文保留原版先抽行程、再抽介词的顺序。"
            if producer == "BattleItem":
                evidence += "原游戏器物类型、派系和着色参数一致，译名与实际登记名相符。"
            if producer == "FakedDeath" and location == "instancesOf.backToLife[2]":
                status = NEW
                evidence += "中文契约措辞触发原高熵生命体态度，三种救援理由均已回放。"
            if producer == "Marry" and pool in {"commonPhrases.marriage", "commonPhrases.gift"}:
                status = NEW
                evidence += "原版抽中的词条进入历史登记名和婚礼纪事，原派系抽词及贺礼色序一致。"
            verified[loc] = (status,
                f"原 {producer}.Generate 在 {domain}、种子 {seed} 命中 {location}。"
                f"中英文位置、命中次序及随机序列一致。{evidence}")
    if (sample_counts["UnderWeirdSky"] != 1408 or sky_titles != {True: 704, False: 704}
            or len(sky_colors) != len(spice["colors"]) or not sky_dice):
        raise ValueError(f"Missing sky samples, titles, colors or nested dice: {sky_titles} / {len(sky_colors)} / {sky_dice}")
    for loc, (site, evidence) in SKY_SOURCE_SITES.items():
        if loc in selected and entries[loc]["site"] == site and entries[loc]["strategy"] == "upstream_display_lookup":
            verified[loc] = (VERIFIED, SKY_SOURCE_PROOF.format(evidence))
    if verify_births and any(sample_counts[producer] != 792 for producer in births):
        raise ValueError(f"Missing paired birth and foundling narratives: {sample_counts}")
    if verify_ritual and sample_counts["SecretRitual"] != 792:
        raise ValueError(f"Missing paired SecretRitual narratives: {sample_counts}")
    if verify_bandits and (sample_counts["CapturedByBandits"] != 792
            or bandit_results != {("Slays", None), ("Slays", "-50"), ("EnduresHardship", None)}):
        raise ValueError(f"Missing paired capture narratives or outcomes: {sample_counts} / {bandit_results}")
    if verify_roads and (sample_counts["ChariotDrivesOffCliff"] != 1568 or sample_counts["FoundGuild"] != 1056
            or chariot_results != {("DoesSomethingHumble", False), ("DoesSomethingHumble", True), ("BodyExperienceBad", False)}
            or len({path for path, _, _ in ranks}) != 21):
        raise ValueError(f"Missing paired chariot and guild outcomes: {sample_counts} / {chariot_results}")
    if verify_rampage and (sample_counts["RampageRegion"] != 880 or len(rampage_results) != 4):
        raise ValueError(f"Missing paired rampage region and color variants: {sample_counts} / {rampage_results}")
    if verify_battle and sample_counts["BattleItem"] != 1012:
        raise ValueError(f"Missing paired battles and translated faction variants: {sample_counts}")
    if verify_tavern and tavern_paths != {True: 352, False: 352}:
        raise ValueError(f"Missing paired tavern purchase and original items: {tavern_paths}")
    if verify_abdication and abdication_paths != {True: 440, False: 440}:
        raise ValueError(f"Missing paired accession and refusal outcomes: {abdication_paths}")
    if verify_bloody and (sample_counts["BloodyBattle"] != 880 or len(bloody_paths) != 4 or sum(bloody_paths.values()) != 880):
        raise ValueError(f"Missing paired bloody battle region and relic variants: {bloody_paths}")
    if verify_challenge_liberation and (
            sample_counts["ChallengeSultan"] != 1920 or sample_counts["LiberateCity"] != 1408
            or len(challenge_paths) != 6 or len(liberation_paths) != 15 or set(CHALLENGE_DUEL_TYPES) != challenge_duel_types):
        raise ValueError(f"Missing paired crown, challenge or liberation variants: {challenge_paths} / {liberation_paths}")
    if verify_marriage and (sample_counts["Marry"] != 1920
            or set(marriage_paths) != {(False, False, False), (True, False, False), (True, True, False),
                                       (True, False, True), (True, True, True)}
            or len(wedding_gift_factions) != 38):
        raise ValueError(f"Missing original marriage or faction gift paths: {marriage_paths} / {wedding_gift_factions}")
    if verify_discovery and (
            any(sample_counts[producer] != 968 for producer in discovery_producers)
            or set(death_paths) != {True, False} or len(administrator_paths) != 8 or len(inspiration_paths) != 4):
        raise ValueError(f"Missing original false death, administrator or inspiration variants: "
                         f"{death_paths} / {administrator_paths} / {inspiration_paths}")
    if verify_forge_names:
        if sample_counts["ForgeItem"] != 1536 or forge_paths != {False: 1467, True: 69}:
            raise ValueError(f"Missing paired forge and profession variants: {sample_counts} / {forge_paths}")
        for loc, (site, evidence) in FORGE_DISPLAY_SITES.items():
            if loc in selected and entries[loc]["site"] == site and entries[loc]["strategy"] == "upstream_display_lookup":
                verified[loc] = (VERIFIED, evidence + "1,536 次双语原事件回放核对词库次序、存储字段、色序与随机状态。")
    if verify_roads and "LOC-017941" in selected and entries["LOC-017941"]["site"] == "PANEL-06004498-0315":
        verified["LOC-017941"] = (VERIFIED, "原 ChariotDrivesOffCliff.Generate 按原职业键读取并保存等级。"
                                         "21 个原职业的训练等级均经过原版拜师分支，纪事实际显示对应中文。")
    if "LOC-017939" in selected and entries["LOC-017939"]["site"] == "PANEL-06004486-0038" and verify_births:
        verified["LOC-017939"] = (VERIFIED, "原 BornAsHeir.Generate 保留原元素名词抽取，中文通过称号和奇迹模板显示名词。"
                                         "已核对 11 个元素、男女墓铭及四套随机序列。")
    return verified


def world_name_evidence(selected, entries, local, preview, stamp, log):
    catalog = preview / "Strings.Quests.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns)
    prefix = PLACE_SCOPE + ":"
    places = {node.get("ID").removeprefix(prefix): node.get("Value")
              for node in ET.parse(catalog).iter("string") if node.get("Context") == PLACE_SCOPE}
    seen = {}
    verified = {}

    def paired(kind, expected_count, identity, index="seed"):
        samples = []
        for lang in ("en", "zh"):
            receipt = fresh(local / f"harmony-{kind}-{lang}.jsonl", stamp)
            with receipt.open(encoding="utf-8-sig") as stream:
                rows = list(map(json.loads, stream))
            indexed = {(row[identity], row[index]): row for row in rows}
            if len(rows) != expected_count or len(indexed) != expected_count:
                raise ValueError(f"Missing or duplicate world name samples: {receipt}")
            samples.append(indexed)
        en, zh = samples
        if en.keys() != zh.keys():
            raise ValueError(f"World name sample identities differ for {kind}.")
        return ((en[sample], chinese) for sample, chinese in zh.items())

    if log.count(RUINS_NAME_PROBE) == 2:
        for en, zh in paired("ruins-vocabulary", 3072, "pair"):
            if any(en[field] != zh[field] for field in ("first", "second", "proper", "root", "picks", "next")):
                raise ValueError(f"Ruins generation diverged between languages: {zh['pair']}/{zh['seed']}")
            if en["display"] != en["raw"]:
                raise ValueError(f"English ruins map changed its stored name: {en['display']}")
            if not zh["picks"]:
                continue
            root = zh["rootDisplay"]
            picks = [(pick["path"].removeprefix("spice.").split("[", 1)[0], pick) for pick in zh["picks"]]
            labels = [places.get("Ruins:" + part(pool) + pick["raw"].lower()) for pool, pick in picks]
            if not all(labels) or len(labels) not in (1, 2):
                raise ValueError(f"Missing exact ruins term for {zh['picks']}")
            label = root + labels[0] if len(labels) == 1 and picks[0][0] == zh["first"] else "".join(labels) + root
            if zh["display"] != label or not complete_chinese(label):
                raise ValueError(f"Incomplete ruins map name: {zh['raw']} -> {zh['display']}, expected {label}")
            for (_, pick), word in zip(picks, labels):
                seen.setdefault((pick["path"], pick["raw"]), ("NameRuinsSite", zh["seed"], zh["display"], word))

    if log.count(FARM_NAME_PROBE) == 2:
        resource = preview / "historyspice.qudzh.json"
        for lang in ("en", "zh"):
            fresh(local / f"harmony-farm-vocabulary-{lang}.jsonl", resource.stat().st_mtime_ns)
        spice = json_read(resource)["spice"]["nativeTemplateReview"]
        farms = Counter()
        nested = set()
        for en, zh in paired("farm-vocabulary", 768, "type"):
            if en["next"] != zh["next"] or en["display"] != en["raw"] or not complete_chinese(zh["display"]):
                raise ValueError(f"Farm generation or display diverged at {zh['type']}/{zh['seed']}")
            paths = [pick["path"].replace("spice.nativeTemplateReview.", "spice.", 1) for pick in zh["picks"]]
            if [pick["path"] for pick in en["picks"]] != paths:
                raise ValueError(f"Farm spice selections differ at {zh['type']}/{zh['seed']}")
            producer = "GeneratePigFarmName" if zh["type"] == "pig" else "GenerateStarappleFarmName"
            if paths and paths[-1].startswith("spice.commonPhrases.secluded["):
                pick = en["picks"][-1]
                slot = int(paths[-1].rsplit("[", 1)[1].removesuffix("]"))
                word = spice["commonPhrases"]["secluded"][slot]
                expected = word + ("养猪场" if zh["type"] == "pig" else "星苹果园")
                if zh["picks"][-1]["raw"] != word or zh["display"] != expected:
                    raise ValueError(f"The original secluded farm did not render its reviewed descriptor: {zh['display']}")
                farms[zh["type"], "secluded"] += 1
                seen.setdefault((pick["path"], pick["raw"]), (producer, zh["seed"], zh["display"], word))
                continue
            tails = [pick for pick in en["picks"] if pick["path"].startswith("spice.commonPhrases.")]
            if not tails:
                raise ValueError(f"The farm did not draw its original suffix: {zh['type']}/{zh['seed']}")
            tail_pool = tails[0]["path"].rsplit("[", 1)[0].removeprefix("spice.commonPhrases.")
            if tail_pool not in {zh["type"] + "farm", "shire"}:
                raise ValueError(f"Unexpected suffix pool for the original farm: {tails}")
            suffix = places.get("Farm:Suffix:" + tails[-1]["raw"].lower())
            if not suffix or not zh["display"].endswith(suffix):
                raise ValueError(f"The original farm suffix did not reach the map label: {tails} / {zh['display']}")
            farms[zh["type"], tail_pool] += 1
            if len(tails) > 1 and tails[-1]["path"].startswith("spice.commonPhrases.farm["):
                nested.add((zh["type"], "suffix"))
            for pick in en["picks"]:
                pool = pick["path"].rsplit("[", 1)[0]
                if pool in {"spice.commonPhrases.pigfarm", "spice.commonPhrases.starapplefarm"}:
                    seen.setdefault((pick["path"], pick["raw"]), (producer, zh["seed"], zh["display"], suffix))
            heads = [pick for pick in en["picks"] if pick["path"].startswith("spice.instancesOf.")
                     and pick["path"].rsplit("[", 1)[0].endswith("farmyPrefixes")]
            if heads:
                leaf = heads[-1]
                word = places.get("Farm:Prefix:" + leaf["raw"].lower())
                expected = (places["Farm:Name"].replace("=prefix=", word).replace("=suffix=", suffix) if word else None)
                if (tail_pool != "shire" or not heads[0]["path"].startswith(f"spice.instancesOf.{zh['type']}farmyPrefixes[")
                        or zh["display"] != expected):
                    raise ValueError(f"The original short farm frame lost its prefix or suffix: {heads} / {zh['display']}")
                farms[zh["type"], "short frame"] += 1
                if len(heads) > 1 and leaf["path"].startswith("spice.instancesOf.farmyPrefixes["):
                    nested.add((zh["type"], "prefix"))
                for pick in heads:
                    if pick is leaf or pick["raw"] == "=spice:instancesOf.farmyPrefixes.!random=":
                        seen.setdefault((pick["path"], pick["raw"]), (producer, zh["seed"], zh["display"], word))
        for kind in ("pig", "starapple"):
            if (any(not farms[kind, branch] for branch in ("secluded", kind + "farm", "shire", "short frame"))
                    or any((kind, term) not in nested for term in ("prefix", "suffix"))):
                raise ValueError(f"Missing original farm branch or nested selection: {farms} / {nested}")
        for loc, (site, evidence) in FARM_SOURCE_SITES.items():
            if loc in selected and entries[loc]["site"] == site and entries[loc]["strategy"] == "upstream_display_lookup":
                verified[loc] = (VERIFIED, f"原农场命名方法完成 768 次双语回放。{evidence}原抽词顺序和三路随机序列一致。")

    if log.count(REGION_NAME_PROBE) == 2:
        resource = preview / "historyspice.qudzh.json"
        fresh(local / "harmony-region-vocabulary-en.jsonl", resource.stat().st_mtime_ns)
        fresh(local / "harmony-region-vocabulary-zh.jsonl", resource.stat().st_mtime_ns)
        spice = json_read(resource)["spice"]["nativeTemplateReview"]
        translated_prefix = "spice.nativeTemplateReview."
        for en, zh in paired("region-vocabulary", 3072, "principle"):
            if any(en[field] != zh[field] for field in ("type", "root", "next")):
                raise ValueError(f"Region name inputs or RNG diverged at {zh['principle']}/{zh['seed']}")
            if en["display"] != en["raw"] or en["alternateDisplay"] != en["alternate"]:
                raise ValueError(f"English region map display changed at {en['principle']}/{en['seed']}")
            paths = [re.sub(r"\['([^']+)'\]", r".\1", pick["path"].replace(translated_prefix, "spice.", 1))
                     for pick in zh["picks"]]
            stock_paths = [re.sub(r"\['([^']+)'\]", r".\1", pick["path"]) for pick in en["picks"]]
            if stock_paths != paths:
                raise ValueError(f"Region name pool selections changed at {zh['principle']}/{zh['seed']}")
            outputs = (zh["display"], zh["alternateDisplay"])
            if not all(complete_chinese(value) and zh["rootDisplay"] in value for value in outputs):
                raise ValueError(f"Region map names have untranslated parts at {zh['principle']}/{zh['seed']}: {outputs}")
            for path, stock, localized in zip(paths, en["picks"], zh["picks"]):
                key, index = path.removeprefix("spice.").removesuffix("]").rsplit("[", 1)
                if not localized["path"].startswith(translated_prefix) or not (
                    key.startswith("history.regions.organizingPrinciple.") and key.endswith(".titles")
                    or key in {"commonPhrases.shortHearth", "commonPhrases.yard"}
                ):
                    continue
                leaf = spice
                for segment in key.split("."):
                    leaf = leaf[segment]
                word = leaf[int(index)]
                label = next((value for value in outputs if word in value), None)
                if word == localized["raw"] and label is not None:
                    seen.setdefault((path, stock["raw"]), ("InitializeRegion.Generate", zh["seed"], label, word))

    if log.count(MARRIAGE_NAME_PROBE) == 2:
        resource = preview / "historyspice.qudzh.json"
        for lang in ("en", "zh"):
            fresh(local / f"harmony-marriage-titles-{lang}.jsonl", resource.stat().st_mtime_ns)
        phrases = json_read(resource)["spice"]["nativeTemplateReview"]["commonPhrases"]
        zh_prefix = "spice.nativeTemplateReview.commonPhrases."
        for en, zh in paired("marriage-titles", 384, "gender", "sample"):
            paths = [pick["path"].replace(zh_prefix, "spice.commonPhrases.", 1) for pick in zh["picks"]]
            if (en["seed"] != zh["seed"] or [pick["path"] for pick in en["picks"]] != paths
                    or not all(complete_chinese(zh[field]) for field in ("title", "display"))
                    or zh["title"] not in zh["display"] or en["title"] not in en["display"]):
                raise ValueError(f"Marriage title selection or display differs at {zh['gender']}/{zh['sample']}")
            word = None
            staged = []
            for stock, localized in zip(en["picks"], zh["picks"]):
                if not localized["path"].startswith(zh_prefix + "spouse"):
                    continue
                key, index = localized["path"].removeprefix(zh_prefix).removesuffix("]").rsplit("[", 1)
                pool = phrases
                for segment in key.split("."):
                    pool = pool[segment]
                term = pool[int(index)]
                if localized["raw"] != term:
                    raise ValueError(f"Marriage title did not use the staged term: {localized}")
                staged.append((stock, term))
                if "=" not in term:
                    word = term
            if word is None or word not in zh["title"]:
                raise ValueError(f"The original Marriage title missed its selected word: {zh['title']}")
            for stock, term in staged:
                seen.setdefault((stock["path"], stock["raw"]), ("Marry.Generate", zh["seed"], zh["display"], term))

    design = {row["id"]: row for row in json_read(AUDIT.parent / "loc-design-marks.json")
              if row["id"].startswith("PANEL-MAP-NAME-SPICE-")}
    for loc in selected:
        entry = entries[loc]
        if entry["strategy"] != "localized_world_name_spice":
            continue
        row = design[entry["site"]]
        *path, index = row["definition"]["json_path"]
        variant = row["design"]["variants"][0]
        key = ".".join(path)
        raw = variant["id"].replace("=^:", "=spice:" + ".".join(path[1:-1]) + ".")
        sample = seen.get((f"{key}[{index}]", raw))
        if sample is None:
            continue
        producer, seed, label, word = sample
        expected = variant["zh"]
        if key == "spice.ordinal" and re.fullmatch(r"第 -?\d+", expected):
            expected = f"第{expected[2:]}号"
        if "=" not in expected and expected != word:
            continue
        status = NEW if key == "spice.commonPhrases.yard" else VERIFIED
        if producer == "Marry.Generate":
            proof = f"原婚姻事件在种子 {seed} 实际抽中 {key}[{index}]，苏丹历史称号显示「{label}」。中英文抽取位置和次序一致。"
        else:
            proof = (f"原 {producer} 在种子 {seed} 实际抽中 {key}[{index}]，"
                     f"中文地图标记显示「{label}」。词库位置与顺序、原版英文回退及随机序列均已核对。")
        verified[loc] = (status, proof)
    final_region = "LOC-021129"
    if (final_region in selected and entries[final_region]["site"] == "PANEL-06004471-06DD"
            and any(path.startswith("spice.commonPhrases.yard[") for path, _ in seen)):
        verified[final_region] = (VERIFIED, "原 InitializeRegion.NameRegion 的信仰分支实跑到 Name Finalize，"
                                           "确认替代地名写入 newName 后能在地图纪事中按当前语言呈现。")
    return verified


def food_flavor_evidence(selected, entries, local, preview, stamp):
    catalog = preview / "Strings.Quests.zh.xml"
    stage = {(node.get("Context").removeprefix(FOOD_BLUEPRINT_FLAVOR), node.get("ID")): node.get("Value")
             for node in ET.parse(catalog).iter("string") if node.get("Context", "").startswith(FOOD_BLUEPRINT_FLAVOR)}
    pairs = []
    for lang in ("en", "zh"):
        receipt = fresh(local / f"harmony-food-flavor-{lang}.jsonl", max(stamp, catalog.stat().st_mtime_ns))
        with receipt.open(encoding="utf-8-sig") as stream:
            rows = list(map(json.loads, stream))
        samples = {(row["file"], row["blueprint"]): row for row in rows}
        if len(samples) != 89 or len(rows) != 89:
            raise ValueError(f"Missing or duplicate stock Food.Message receipts: {receipt}")
        pairs.append(samples)
    en, zh = pairs
    if en.keys() != zh.keys():
        raise ValueError("The bilingual food popup fixtures differ.")
    design = {row["id"]: row for row in json_read(AUDIT.parent / "loc-design-marks.json")
              if row["id"].startswith("PANEL-NARRATIVE-XML-") and row["id"].endswith(":Food.Message")}
    results = {}
    for loc in selected:
        entry = entries[loc]
        if entry["strategy"] != "localized_narrative_configuration" or entry["site"] not in design:
            continue
        row = design[entry["site"]]
        source = row["definition"]
        variant = row["design"]["variants"][0]
        key = Path(source["path"]).name, source["name"]
        if key not in en:
            continue
        raw = variant["id"].split("~", 1)[0]
        display = variant["zh"].split("~", 1)[0]
        original, localized = en[key], zh[key]
        if (original["raw"] != raw or localized["raw"] != raw or localized["localized"] != display
                or stage.get((source["name"], raw)) != display or raw not in original["popup"]
                or display not in localized["popup"] or not complete_chinese(localized["popup"])
                or "〔第2轮〕" in original["popup"]):
            raise ValueError(f"The original eating popup failed to resolve the archived flavor: {entry['site']}")
        results[loc] = (VERIFIED, f"原 {key[0]} 的「{key[1]}」Food.Message 进入 Food.HandleEvent 的实际进食弹窗。"
                                  "核对原首个选项、完整中文、英文回退和原消耗顺序。")
    return results


def liquid_vocabulary_evidence(selected, entries, local, preview, stamp):
    overlay = preview / "QudZhBase.Liquids.xml"
    data = {node.get("Name"): node for node in ET.parse(overlay).getroot().findall("liquid")}
    pairs = []
    for lang in ("en", "zh"):
        receipt = fresh(local / f"harmony-liquid-vocabulary-{lang}.jsonl", max(stamp, overlay.stat().st_mtime_ns))
        with receipt.open(encoding="utf-8-sig") as stream:
            rows = list(map(json.loads, stream))
        samples = {row["id"]: row for row in rows}
        if len(samples) != 27 or len(rows) != 27 or samples.keys() != data.keys():
            raise ValueError(f"The native liquid receipt does not match the indexed overlay: {receipt}")
        pairs.append(samples)
    en, zh = pairs
    for identity in data:
        if any(en[identity][field] != zh[identity][field] for field in ("slug", "type", "properties")):
            raise ValueError(f"The liquid translation changed stock configuration: {identity}")
    design = {row["id"]: row for row in json_read(AUDIT.parent / "loc-design-marks.json")
              if row["id"].startswith("PANEL-NARRATIVE-XML-Liquids.xml:")
              and row["definition"]["field"] in {"displayName", "adjective"}}
    results = {}
    for loc in selected:
        entry = entries[loc]
        if entry["strategy"] != "localized_narrative_configuration" or entry["site"] not in design:
            continue
        row = design[entry["site"]]
        identity = row["definition"]["name"]
        field = row["definition"]["field"]
        getter, result = ("GetName", "name") if field == "displayName" else ("GetAdjective", "adjective")
        variant = row["design"]["variants"][0]
        shown = zh[identity][result]
        if (en[identity][result] != variant["id"] or shown != data[identity].findtext(field)
                or shown != variant["zh"] or not complete_chinese(shown)):
            continue
        results[loc] = (VERIFIED, f"原版液体工厂加载 {identity} 的 {field} 字段，BaseLiquid.{getter} 实际返回「{shown}」。"
                                  "核对颜色、英文回退及液体类型和物理字段。")
    return results


def configured_blueprint_evidence(selected, entries, local, preview, stamp, notices, pets):
    if not notices and not pets:
        return {}
    overlay = preview / "QudZhBase.Objects.xml"
    stamp = max(stamp, overlay.stat().st_mtime_ns)
    objects = {obj.get("Name"): obj for obj in ET.parse(overlay).getroot().findall("object")}
    receipts = {}
    for label, enabled, count in (("notices", notices, 50), ("pet", pets, 23)):
        if not enabled:
            continue
        for lang in ("en", "zh"):
            source = fresh(local / f"harmony-configured-{label}-{lang}.jsonl", stamp)
            rows = [json.loads(line) for line in source.read_text(encoding="utf-8-sig").splitlines()]
            samples = {(row.get("part", "PetResponse"), row["blueprint"]): row for row in rows}
            if len(samples) != count or len(rows) != count:
                raise ValueError(f"Incomplete or duplicate native blueprint receipts: {source}")
            receipts[label, lang] = samples
    design = {row["id"]: row for row in json_read(AUDIT.parent / "loc-design-marks.json")
              if row["id"].startswith(("PANEL-NARRATIVE-XML-", "PANEL-MAP-XML-"))}
    results = {}
    for loc in selected:
        entry = entries[loc]
        if (entry["strategy"] not in {"localized_narrative_configuration", "localized_map_note_configuration"}
                or entry["site"] not in design):
            continue
        row = design[entry["site"]]
        definition = row["definition"]
        part = definition.get("part") or definition.get("tag")
        label = "pet" if part == "PetResponse" else "notices"
        key = part, definition["name"]
        english = receipts.get((label, "en"), {}).get(key)
        if english is None:
            continue
        chinese = receipts[label, "zh"][key]
        variant, = row["design"]["variants"]
        element = "tag" if part == "PetResponse" else "part"
        field = definition["field"]
        staged = objects[key[1]].find(f"{element}[@Name='{part}']").get(field)
        receipt_field = "text" if field == "text" else "raw"
        if english[receipt_field] != variant["id"] or chinese[receipt_field] != staged:
            raise ValueError(f"The native object loader selected different blueprint text: {entry['site']}")
        if part == "PetResponse":
            expected = {
                "BaseStar": "软泥怪发出一声「克嘶夫」。",
                "Creature": "软泥怪呆呆地望着你。",
            }.get(key[1], variant["zh"].replace("=subject.name=", "软泥怪"))
            output = chinese["display"].removesuffix("〔第2轮〕")
            if output != expected or not complete_chinese(output):
                raise ValueError(f"Native pet response differs from the archived rendering: {key[1]} / {output}")
            results[loc] = (VERIFIED, f"原对象加载器读入 {key[1]} 的 PetResponse；Pettable.Pet 按原 tag 取值"
                                      "并输出完整中文，核对主体名、英文回退及标点。")
        elif part in {"SecretObject", "SecretObjectTalk"}:
            suffix = "〔第2轮〕" if part == "SecretObjectTalk" else ""
            index = 1 if field == "text" else 0
            if (staged != variant["zh"] + suffix or len(chinese["display"]) != 2 or len(english["display"]) != 2
                    or variant["zh"] not in chinese["display"][index] or variant["id"] not in english["display"][index]
                    or not complete_chinese(chinese["display"][index])
                    or any(english[key] != chinese[key] for key in ("category", "adjectives"))):
                raise ValueError(f"Native discovery differed from the archive: {key[1]}")
            if part == "SecretObjectTalk":
                if any(english[key] != chinese[key] for key in ("id", "achievement")):
                    raise ValueError(f"Native merchant identity or achievement differs: {key[1]}")
                results[loc] = (NEW, f"原对话结束事件经 {key[1]} 的 SecretObjectTalk 触发发现弹窗和登记地图条目。"
                                     "验证称谓、标色、成就、英文回退、重复与 NPC 静默。")
            else:
                results[loc] = (VERIFIED, f"原对象加载器读入 {key[1]} 的 SecretObject.{field}；首次 Render "
                                          "先输出发现提示再登记地图条目，玩家困惑时和重复 Render 静默。"
                                          "已核对颜色和英文回退。")
        elif part == "TreatAsSolid":
            flags = ("blocked", "GazeBased", "LightBased", "RealityDistortionBased", "Hits", "RequiresPhaseMatch")
            if any(english[flag] != chinese[flag] for flag in flags) or staged not in PROJECTILE_MESSAGES.values():
                raise ValueError(f"The localized projectile changed its archive or physical fields: {key[1]}")
            fallback = english["fallbackRaw"]
            enabled = chinese["controlledGate"]
            if (any(chinese[field] != english[field] for field in ("fallbackRaw", "controlledGate"))
                    or fallback != variant["id"] or staged != PROJECTILE_STOCK_MESSAGES[fallback]):
                raise ValueError(f"The projectile lookup did not use the original configuration: {key[1]}")
            fallback_display = staged.replace("=subject.name=", "试验光束")
            count = 2 if chinese["RealityDistortionBased"] or enabled else 0
            if (chinese["fallbackCell"] != fallback_display or not english["fallbackCell"]
                    or any(sample["fallbackObjects"] != [sample["fallbackCell"]] * count for sample in (english, chinese))):
                raise ValueError(f"The original raw projectile branches did not render their full bilingual fallback: {key[1]}")
            if enabled:
                if chinese["blocked"] or english["display"]:
                    raise ValueError(f"The stock inactive projectile changed its obstruction gate: {key[1]}")
                if key[1] not in {"ProjectileIrisdualBeam", "ProjectileFromShunter"} or chinese["display"]:
                    raise ValueError(f"Unexpected configuration with no native projectile notice: {key[1]}")
                results[loc] = (NEW, f"原对象加载器读入 {key[1]} 的完整中文 Message。原命中配置双语均静默；"
                                     "离线夹具开启常态场命中分支，证实三个原出口均能显示该译文。")
                continue
            output, = chinese["display"]
            wanted = variant["zh"].replace("=subject.name=", "试验光束") + "〔第2轮〕"
            if output != wanted or not complete_chinese(output) or not english["display"]:
                raise ValueError(f"Incorrect native projectile output: {key[1]} / {output}")
            if chinese["RealityDistortionBased"] and any(
                sample["objectOutputs"] != sample["display"] * 2 for sample in (english, chinese)
            ):
                raise ValueError(f"The two native object overloads did not emit the expected message: {key[1]}")
            results[loc] = (NEW, f"原对象加载器读入 {key[1]} 的 Message；TreatAsSolid.Match 按原命中和可见性"
                                 "输出「" + output + "」。已核对占位符、英文回退和静默条件。")
    if notices:
        for loc, (site, caller, evidence) in CONFIGURED_NOTICE_OUTLETS.items():
            if loc in selected and entries[loc]["site"] == site and entries[loc]["strategy"] == "upstream_localized_passthrough":
                if caller.startswith("TreatAsSolid."):
                    results[loc] = (NEW, f"{caller}。{evidence}" + PROJECTILE_RAW_PROOF)
                else:
                    results[loc] = (VERIFIED, f"{caller} 保留原版实现并消费已验证的中文蓝图字段。{evidence}双语回放通过。")
    return results


def configured_narration_evidence(selected, entries, local, preview, stamp):
    overlay = preview / "QudZhBase.Objects.xml"
    stamp = max(stamp, overlay.stat().st_mtime_ns, (preview / "Strings.Quests.zh.xml").stat().st_mtime_ns)
    rows = {lang: csv_rows(fresh(local / f"harmony-didxtoy-{lang}.csv", stamp)) for lang in ("en", "zh")}
    mirrors = {lang: json_read(fresh(local / f"harmony-mirrorshades-{lang}.jsonl", stamp)) for lang in ("en", "zh")}
    en, zh = mirrors["en"], mirrors["zh"]
    if ((en["verb"], zh["verb"]) != ("reflect", "反射") or any(en[field] != zh[field] for field in ("seed", "angle"))
            or " reflects " not in en["display"] or not complete_chinese(zh["display"])):
        raise ValueError("The loaded mirrorshades changed the original chance, direction or translated reflection.")
    results = {}
    for loc, (site, caller, evidence) in CONFIGURED_NARRATION_SITES.items():
        if loc not in selected or entries[loc]["site"] != site or entries[loc]["strategy"] != "localized_narrative_configuration":
            continue
        pair = [[row["Display"] for row in rows[lang]
                 if row["LOC"] == loc and row["Caller"] == caller and row["Status"] == "verified configured"]
                for lang in ("en", "zh")]
        if any(len(matches) != 1 for matches in pair):
            raise ValueError(f"Missing or duplicate original configured narration receipt: {loc}")
        (stock,), (chinese,) = pair
        if loc == "LOC-015530" and (stock, chinese) != (en["display"], zh["display"]):
            raise ValueError("The original missile reflection receipt disagrees with the staged narration.")
        if loc == "LOC-015578" and (stock, chinese) != (
                "=subject.T= =verb:dehydrate= and =verb:crumble= apart.", "{{r|裂角}}脱水干枯，碎裂开来。"):
            raise ValueError("The loaded growth message disagrees with the original expiration outlet.")
        results[loc] = (VERIFIED, evidence)
    return results


def preacher_evidence(selected, entries, local, preview, stamp):
    overlay = preview / "QudZhBase.Books.xml"
    objects = preview / "QudZhBase.Objects.xml"
    stamp = max(stamp, overlay.stat().st_mtime_ns, objects.stat().st_mtime_ns)
    books = {book.get("ID"): book.findall("page") for book in ET.parse(overlay).getroot().findall("book")}
    parts = {obj.get("Name"): obj.find("part[@Name='Preacher']")
             for obj in ET.parse(objects).getroot().findall("object")}
    pairs = []
    for lang in ("en", "zh"):
        source = fresh(local / f"harmony-preacher-books-{lang}.jsonl", stamp)
        rows = [json.loads(line) for line in source.read_text(encoding="utf-8-sig").splitlines()]
        pages = {(row["book"], row["index"]): row for row in rows if "index" in row}
        frozen = {row["blueprint"]: row for row in rows if "blueprint" in row}
        if len(rows) != 108 or len(pages) != 102 or len(frozen) != 6:
            raise ValueError(f"Incomplete or duplicate native sermon receipts: {source}")
        pairs.append((pages, frozen))
    (original_pages, original_frozen), (localized_pages, localized_frozen) = pairs
    if original_pages.keys() != localized_pages.keys() or original_frozen.keys() != localized_frozen.keys():
        raise ValueError("The bilingual sermon fixtures differ.")
    default = localized_frozen[None]
    if (default["raw"] != original_frozen[None]["raw"] or original_frozen[None]["output"] != default["raw"]
            or not complete_chinese(default["output"]) or not default["output"].endswith("〔第2轮〕")):
        raise ValueError("The original initialized frozen default did not resolve through the scoped template.")

    design = {row["id"]: row for row in json_read(AUDIT.parent / "loc-design-marks.json")
              if row["id"].startswith(("PANEL-ASSET-XML-Books.xml:", "PANEL-NARRATIVE-XML-Creatures.xml:"))}
    results = {}

    def normalized_page(text):
        return re.sub(r"\s+", "", text.replace("[[", "").replace("]]", ""))

    for loc in selected:
        entry = entries[loc]
        if loc in PREACHER_SITES and entry["site"] == PREACHER_SITES[loc][0]:
            results[loc] = (VERIFIED, PREACHER_SITES[loc][1])
        row = design.get(entry["site"])
        if not row:
            continue
        definition = row["definition"]
        if row["caller"] == "XRL.World.Parts.Preacher::GetLineText":
            book, index = definition["name"], definition["index"]
            key = book, index
            if key not in localized_pages:
                continue
            variant, = row["design"]["variants"]
            if books[book][index - 1].text.strip() != variant["zh"]:
                raise ValueError(f"The staged page did not match the archived sermon: {key}")
            for receipts, value in ((original_pages, variant["id"]), (localized_pages, variant["zh"])):
                sample = receipts[key]
                if (normalized_page(sample["raw"]) != normalized_page(value)
                        or normalized_page(sample["line"]) != normalized_page(value)
                        or sample["popup"] != sample["log"] or sample["line"] not in sample["log"]):
                    raise ValueError(f"The native book loader or sermon changed the page: {key} / {sample}")
            sample = localized_pages[key]
            if not all(complete_chinese(sample[field]) for field in ("line", "log", "popup", "particle")):
                raise ValueError(f"The native sermon left untranslated text: {key} / {sample}")
            results[loc] = (VERIFIED, f"原 BookUI 载入 {book} 第 {index} 页。原 Preacher.GetLineText 读出整页，"
                                      "经 PreacherHomily 进入日志、主动对话及浮字。已核对英文回退、抽取与顺序。")
        elif definition.get("part") == "Preacher" and definition["field"] == "Frozen":
            blueprint = definition["name"]
            variant, = row["design"]["variants"]
            shown = localized_frozen[blueprint]
            if (parts[blueprint].get("Frozen") != variant["zh"] or shown["raw"] != variant["zh"]
                    or shown["output"] != variant["zh"] or original_frozen[blueprint]["raw"] != variant["id"]
                    or original_frozen[blueprint]["output"] != variant["id"] or not complete_chinese(shown["output"])):
                raise ValueError(f"The original frozen field differed for {blueprint}")
            results[loc] = (VERIFIED, f"原对象加载器读入 {blueprint} 的 Frozen。环境和主动交谈中的冻结分支"
                                      "均走原日志出口，核对英文回退和听不见时静默。")
    return results


def dimension_name_sample(terms, sample):
    def reviewed(pick):
        category = pick["path"].rpartition(".")[2].split("[", 1)[0]
        return terms.get((DIMENSION_KINDS.get(category), pick["raw"].lower()))

    name = sample["name"]
    picks = sample["picks"]
    start = max(i for i, pick in enumerate(picks) if pick["path"].startswith(DIMENSION_NAME_POOL + "["))
    branch, *leaves = picks[start:]
    variant = int(branch["path"].removeprefix(DIMENSION_NAME_POOL + "[").removesuffix("]"))
    if variant <= 5:
        region = reviewed(leaves[0])
        if variant <= 3:
            descriptor = reviewed(leaves[1])
        else:
            descriptor = re.split(r" of ", name, maxsplit=1, flags=re.IGNORECASE)[1]
            if descriptor not in (sample["glyph"], sample["glyph"].title()):
                raise ValueError(f"Dimension symbol does not match the original glyph: {name}")
        label = descriptor + "之" + region if descriptor and region else None
    elif variant <= 12:
        quality, shape = map(reviewed, leaves)
        label = quality + shape if quality and shape else None
    else:
        label = "".join(pick["raw"] for pick in leaves if pick["path"].startswith("spice.digits["))
        if not re.fullmatch(r"[0-9A-F]{8,12}", label) or name.split()[-1] != label:
            raise ValueError(f"Dimension code does not match the original hexadecimal draws: {name}")
    if not label:
        raise ValueError(f"No staged translation matched the dimension name: {name}")
    return label, picks[start:], variant


def dimension_evidence(selected, entries, local, preview, stamp, psychic_factions):
    catalog = preview / "Strings.Quests.zh.xml"
    terms = {(node.get("Context").removeprefix(DIMENSION_SCOPE), node.get("ID")): node.get("Value")
             for node in ET.parse(catalog).iter("string")
             if node.get("Context", "").startswith(DIMENSION_SCOPE) and node.get("QudL10nScoped") == "true"}
    paired = []
    for lang in ("en", "zh"):
        receipt = fresh(local / f"harmony-dimension-words-{lang}.jsonl", max(stamp, catalog.stat().st_mtime_ns))
        with receipt.open(encoding="utf-8-sig") as stream:
            rows = list(map(json.loads, stream))
        by_seed = {row["seed"]: row for row in rows}
        if len(rows) != 512 or by_seed.keys() != set(range(512)):
            raise ValueError(f"Missing or duplicate dimension samples: {receipt}")
        paired.append(by_seed)

    seen = {}
    english, chinese = paired
    for seed, zh in chinese.items():
        en = english[seed]
        if len(en["dimensions"]) != 8 or len(zh["dimensions"]) != 8 or any(
            en[stream] != zh[stream] for stream in ("world", "choice", "history")
        ):
            raise ValueError(f"Dimension generation diverged between languages at seed {seed}.")
        for index, (raw, current) in enumerate(zip(en["dimensions"], zh["dimensions"])):
            if any(raw[field] != current[field] for field in ("name", "symbol", "glyph", "data", "picks")):
                raise ValueError(f"Dimension identities or selection sequence differ at {seed}/{index}.")
            name = raw["name"]
            markup = "{{O|" + name + "}}"
            if (raw["journal"] != f"There exists a dimension known as {markup}."
                    or markup not in raw["equipment"] or name not in raw["creature"]):
                raise ValueError(f"Original dimension does not reach all displays at {seed}/{index}: {name}")
            label, picks, _ = dimension_name_sample(terms, raw)
            color_name = "{{O|" + label + "}}"
            if (current["journal"] != f"有一个维度名为{color_name}。"
                    or color_name not in current["equipment"]
                    or not current["creature"].rstrip().endswith(f"来自名为{label}的维度。")
                    or not all(complete_chinese(current[output].replace(label, ""))
                               for output in ("journal", "equipment", "creature"))):
                raise ValueError(f"Dimension name is incomplete in one or more Chinese displays at {seed}/{index}: {name}")
            for pick in picks:
                seen.setdefault((pick["path"], pick["raw"]), (seed, index, label))

    design = {row["id"]: row for row in json_read(AUDIT.parent / "loc-design-marks.json")
              if row["id"].startswith("PANEL-OBSERVATION-DIMENSION-")}
    verified = {}
    for loc in selected:
        entry = entries[loc]
        if entry["strategy"] != "dimension_display_only":
            continue
        row = design[entry["site"]]
        *path, index = row["definition"]["json_path"]
        variant = row["design"]["variants"][0]
        literal = variant["id"].replace("=^:", "=spice:extradimensional.")
        if path[-1] != "dimensionNames" and terms.get((DIMENSION_KINDS[path[-1]], literal.lower())) != variant["zh"]:
            continue
        sample = seen.get((f"{'.'.join(path)}[{index}]", literal))
        if sample is not None:
            seed, position, label = sample
            verified[loc] = (VERIFIED, f"原 GenerateMoreDimensions 在种子 {seed} 的第 {position + 1} 项实际选中该词库位置，"
                                      f"纪事、装备说明和生物描述均呈现「{label}」。中英文原名称、选择顺序、生成属性和随机序列一致。")
    generator = "LOC-018197"
    if generator in selected and entries[generator]["site"] == "PANEL-06007041-00D0":
        verified[generator] = (VERIFIED, "原 GenerateMoreDimensions 的名称查表实跑 512 个种子，每次生成八个维度。"
                                         "纪事、装备和生物说明均显示中文，名称身份、训练、装备序号和随机流保持一致。")
    faction_loc = "LOC-018196"
    if psychic_factions and faction_loc in selected and entries[faction_loc]["site"] == "PANEL-0600703F-0308":
        cases = {(seed,) for seed in range(128)}
        variants = set()
        for (seed,), en, zh in paired_display_receipts(local, max(stamp, catalog.stat().st_mtime_ns),
                                                       "psychic-faction-dimension", ("seed",), cases):
            label, _, variant = dimension_name_sample(terms, en)
            variants.add(variant)
            if (any(en[key] != zh[key] for key in en.keys() - {"journal"})
                    or en["journal"] != f"There exists a dimension known as {{{{O|{en['name']}}}}}."
                    or zh["journal"] != f"有一个维度名为{{{{O|{label}}}}}。" or not complete_chinese(zh["journal"].replace(label, ""))):
                raise ValueError(f"Psychic faction changed its dimension name, journal or generation at seed {seed}.")
        verified[faction_loc] = (VERIFIED, f"原 InitializeFaction 以 128 个种子生成名称和异维秘密，覆盖 {len(variants)} 种名称句式。"
                                          "原身份、词库抽取、随机流和英文一致，纪事消费位置使用现有带颜色的中文模板。")
    return verified


def blueprint_damage_evidence(selected, entries, preview):
    definitions = ROOT.parent / "CoQ_Data/StreamingAssets/Base/DamageTypes.xml"
    original = {f"PANEL-DAMAGE-{node.get('Name')}.{field}": node.findtext(field)
                for node in ET.parse(definitions).getroot().findall("damage") for field in DAMAGE_FIELDS
                if node.find(field) is not None}
    translated = {f"PANEL-DAMAGE-{node.get('Name')}.{field}": (node.get("Name"), node.findtext(field))
                  for node in ET.parse(preview / DAMAGE_TYPES_XML).getroot().findall("damage") for field in DAMAGE_FIELDS
                  if node.find(field) is not None}
    if original.keys() != translated.keys():
        raise ValueError("Localized damage merge does not preserve all original message variants.")
    verified = {}
    for loc in selected:
        entry = entries[loc]
        if entry["strategy"] != "existing_parameterized_damage_definition" or entry["site"] not in original:
            continue
        name, template = translated[entry["site"]]
        if template == original[entry["site"]] or not template.endswith("〔第2轮〕"):
            continue
        status = VERIFIED if name in GAS_TYPES or name == "LifeDrain" else NEW
        verified[loc] = (status, f"{entry['site']} 的同名原版伤害字段经中文 XML 合并。"
                                  "实际调用 Damage.BuildMessage 和 Physics.ProcessTakeDamage，"
                                  "确认该分支的显示、0/1/12 点伤害、静默、颜色和英文回退。")
    return verified


def damage_sink_evidence(selected, entries, local, preview, stamp):
    bundle = preview / DAMAGE_TYPES_XML
    stamp = max(stamp, bundle.stat().st_mtime_ns)
    originals = {(node.get("Name") + "." + field, field) for node in ET.parse(bundle).iter("damage")
                 for field in DAMAGE_FIELDS if node.find(field) is not None}
    if len(originals) != 45:
        raise ValueError("The configured damage outlet inventory no longer covers all original fields.")
    routes = {(site, "player", amount) for site, _ in originals for amount in (0, 1, 12)}
    routes.update((site, route, 1) for site, _ in originals for route in ("popup", "observer", "hidden"))
    fields = dict(originals)
    for (site, route, amount), en, zh in paired_display_receipts(local, stamp, "blueprint-damage-sink",
                                                               ("site", "route", "amount"), routes):
        field = fields[site]
        for row in (en, zh):
            expected = ("{{R|" + row["rendered"] + "}}" if route in {"player", "popup"}
                        else row["rendered"] if route == "observer" else None)
            if ((row["terse"], row["withOrigin"]) != (field.startswith("terse"), field.endswith("WithOrigin"))
                    or row["hp"] != 100 - amount or row["text"] != expected):
                raise ValueError(f"The configured damage output changed its field, visibility, HP or channel: {site} / {route}")
        if not complete_chinese(zh["rendered"]) or not zh["rendered"].endswith(MARK) or MARK in en["rendered"]:
            raise ValueError(f"The configured damage template did not retain its bilingual rendering: {site}")
    loc = "LOC-015488"
    detail = ("45 个原版伤害字段进入同一个实际显示出口。中英文回放验证简略和普通模板、来源、"
              "0/1/12 点伤害、原颜色、弹窗、可见 NPC 日志及不可见时静默。")
    return {loc: (VERIFIED, detail)} if loc in selected and entries[loc]["site"] == "PANEL-06009217-11D8" else {}


def completed_damage_sink_evidence(selected, entries, local, preview, stamp):
    base = preview / "QudZhBase.Strings.zh.xml"
    bundle = preview / DAMAGE_TYPES_XML
    stamp = max(stamp, base.stat().st_mtime_ns, bundle.stat().st_mtime_ns)
    [frame] = [node for node in ET.parse(base).iter("string") if node.get("Context") == "SunderMind Blast Damage Message"
               and node.get("QudL10nScoped") == "true"]
    if "%d" not in value(frame) or "%d" not in frame.get("ID", ""):
        raise ValueError("The original Sunder Mind amount placeholder is missing.")
    outlets = {"sunder": "log", "popup": "popup", "observer": "log", "then-blueprint": "log",
               "asserted": None, "hidden": None, "silent-zero": None}
    for (route,), en, zh in paired_display_receipts(local, stamp, "completed-damage-sink",
                                                   ("route",), {(route,) for route in outlets}):
        if en["amount"] != zh["amount"] or not complete_chinese(zh["source"].replace("%d", "1")):
            raise ValueError(f"The completed caller input or damage changed: {route}")
        for row in (en, zh):
            amount = row["amount"]
            outlet = outlets[route]
            text = row["source"].replace("%d", str(amount)) if outlet is not None else None
            asserted = "Physics TakeDamage Message - Pre-Completed" if route == "asserted" else None
            if ("%d" not in row["source"] or row["hp"] != 100 - amount or row["outlet"] != outlet
                    or row["assertion"] != asserted or row["text"] != text
                    or (route == "then-blueprint") != bool(row["secondary"])):
                raise ValueError(f"The original pre-completed message dispatch or assertion changed: {route}")
        if route == "then-blueprint" and not complete_chinese(zh["secondary"]):
            raise ValueError("The ordered second damage notice is missing its Chinese template.")
    loc = "LOC-002576"
    detail = ("原版心智撕裂把完整正文传给 NoDamageMessage 分支，原位置替换伤害数值并写入日志。"
              "双语回放覆盖原弹窗、断言记录、可见性、零伤害静默及与配置消息共存时的先后顺序。")
    return {loc: (VERIFIED, detail)} if loc in selected and entries[loc]["site"] == "PANEL-06009217-0FBC" else {}


def follower_damage_interrupt_evidence(local, preview, stamp):
    base = preview / "QudZhBase.Strings.zh.xml"
    stamp = max(stamp, base.stat().st_mtime_ns)
    native = {node.get("Context"): value(node) for node in ET.parse(base).iter("string")
              if (node.get("Context") or "").startswith("Physics Hurt Follower ")
              and node.get("QudL10nScoped") == "true"}
    visible = native["Physics Hurt Follower Visible AutoAct Interrupt 'because' (clause)"]
    audible = native["Physics Hurt Follower Audible AutoAct Interrupt 'because' (clause)"]
    direction = "=object.to.the.direction:reviewZhLocation="
    if "=object.name:baseOnly=" not in visible or "=object.name:baseOnly=" not in audible or direction not in audible or not audible.endswith(MARK):
        raise ValueError("The standalone follower injury templates lost the subject or direction.")
    routes = {(route,) for route in ("visible", "audible", "audible-nearby", "hidden", "trifling", "zero", "inactive")}
    for (route,), en, zh in paired_display_receipts(local, stamp, "follower-damage", ("route",), routes):
        notified = route in {"visible", "audible", "audible-nearby"}
        amount = 0 if route == "zero" else 1
        for row in (en, zh):
            if ((row["indicated"], row["amount"], row["hp"], row["active"], row["color"])
                    != (notified, amount, 100 - amount, not notified and route != "inactive", "r" if notified else None)
                    or bool(row["text"]) != notified):
                raise ValueError(f"The original follower injury interruption changed its conditions or damage: {route}")
        if notified:
            english = "You stop exploring because you " + ("see" if route == "visible" else "hear")
            reason = visible if route == "visible" else audible
            localized = ("因为" + reason.removesuffix(MARK).replace("=object.name:baseOnly=", "{{g|盐背龟}}")
                         .replace(direction, "东边的" if route == "audible" else "") + "，你停止了探索。"
                         + (MARK if reason.endswith(MARK) else ""))
            if (not en["text"].startswith(english) or (route == "audible" and "to the east" not in en["text"])
                    or localized != zh["text"] or not complete_chinese(zh["text"])):
                raise ValueError(f"The original follower injury lost its subject, sense, direction or English fallback: {route}")
    return ("原版同伴受伤沿内置模板触发 AutoAct，听觉译文改按声音来源渲染位置。"
            "双语核对同伴名、东侧方位、红色警示、指示器，以及不可察觉、无伤、无关紧要与未自动行动时的静默。")


def paired_display_receipts(local, stamp, file, keys, expected):
    samples = []
    for language in ("en", "zh"):
        receipt = fresh(local / f"harmony-{file}-{language}.jsonl", stamp)
        with receipt.open(encoding="utf-8-sig") as source:
            rows = list(map(json.loads, source))
        indexed = {tuple(row[k] for k in keys): row for row in rows}
        if len(rows) != len(indexed) or set(indexed) != expected:
            raise ValueError(f"The executed display combinations do not match the expected routes: {receipt}")
        samples.append(indexed)
    en, zh = samples
    return ((identity, en[identity], zh[identity]) for identity in zh)


def dynamic_effect_title_evidence(local, stamp):
    log = fresh(local / "workshop-stage/verify-regression-both.log", stamp).read_text(encoding="utf-8", errors="replace")
    if log.count(DYNAMIC_EFFECT_TITLE_PROBE) != 2 or any(
        log.count(f"Stock DLL with applied Harmony patches: {lang} ") != 1 for lang in ("en", "zh")
    ):
        return 0
    expected = set("""prone sitting piloting engulfed enclosed stuck grabbed overclock touchkept golem low-power
        wrong-power-level custom-power-text nasal-bleed nasal-leak nasal-ooze nasal-flux cerebral nasal-custom boost""".split())
    custom = {"wrong-power-level", "custom-power-text"}
    display = ("title", "field", "name", "description")
    for (route,), en, zh in paired_display_receipts(local, stamp, "dynamic-effect-titles", ("route",), {(route,) for route in expected}):
        if (any(en[key] != en[source] for key, source in zip(display, ("raw", "stored", "stored", "raw")))
                or any(CLEAN.sub("", zh[key]) != CLEAN.sub("", zh["expected"]) or "〔本轮〕" in zh[key] for key in display)
                or any(row["visible"] != (row["hud"] is not None) for row in (en, zh)) or en["visible"] != zh["visible"]
                or en["visible"] and (en["hud"] != en["raw"] or CLEAN.sub("", zh["hud"]) != CLEAN.sub("", zh["expected"]))
                or route == "touchkept" and zh["visible"]
                or any(row["synchronized"] != (route == "nasal-custom") for row in (en, zh))
                or route in custom and any(zh[key] != en[key] for key in (*display, "hud"))
                or route not in custom and not complete_chinese(zh["expected"])):
            raise ValueError(f"Dynamic effect title differs from its bilingual display and visibility receipt: {route}")
    return len(expected)


def fixed_mutation_evidence(inventory, local, preview, stamp):
    catalog = preview / "QudZhBase.Strings.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns)
    log = fresh(local / "workshop-stage/verify-regression-both.log", stamp).read_text(encoding="utf-8", errors="replace")
    if log.count(FIXED_MUTATION_PROBE) != 2 or any(
        log.count(f"Stock DLL with applied Harmony patches: {lang} ") != 1 for lang in ("en", "zh")
    ):
        return {}
    source = ROOT.parent / "LocalizationResearch/LocalizationResearch/NativeTemplateReview/2.0.212.32/Strings.NativeTemplateReview.zh.xml"
    archived, staged = ({(node.get("Context"), node.get("ID")): value(node) for node in ET.parse(path).iter("string")
                         if node.get("Context", "").startswith("QudNativeReview Mutation ")}
                        for path in (source, catalog))
    bindings = {}
    cases = set()
    for row in csv_rows(inventory / "DLL代码变更清单.csv"):
        scope = row.get("mutation_lookup_scope")
        if not scope:
            continue
        token = row["stock_token"]
        raw = b64decode(row["mutation_lookup_key_base64"], validate=True).decode("utf-8")
        localized = staged[scope, raw]
        if token in bindings or localized != archived[scope, raw] or not complete_chinese(localized):
            raise ValueError(f"The original fixed mutation row differs from the archived text: {scope}.")
        method = "GetLevelText" if scope.endswith(" LevelText") else "GetDescription"
        bindings[token] = (scope, raw, localized, f"{row['declaring_type']}::{method}")
        cases.update((token, level) for level in ((1, 9) if method == "GetLevelText" else (0,)))
    if not bindings:
        raise ValueError("The fixed mutation probe has no verified archived bindings.")
    for (token, level), en, zh in paired_display_receipts(local, stamp, "archived-mutation-fixed", ("token", "level"), cases):
        scope, raw, localized, _ = bindings[token]
        if ((en["shown"], zh["shown"]) != (raw, localized) or any((row["scope"], row["raw"]) != (scope, raw) for row in (en, zh))):
            raise ValueError(f"The exact native mutation getter did not present the archived localization: {token}/{level}.")
    return {token: caller for token, (_, _, _, caller) in bindings.items()}


def mutation_text_evidence(inventory, local, preview, stamp):
    catalog = preview / "QudZhBase.Strings.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns)
    log = fresh(local / "workshop-stage/verify-regression-both.log", stamp).read_text(encoding="utf-8", errors="replace")
    if any(log.count(f"Stock DLL with applied Harmony patches: {lang} ") != 1 for lang in ("en", "zh")):
        return {}
    operands = inventory / "方法IL调用与文本差异.csv"
    if json_read(inventory / "inventory.json").get("method_operands_sha256") != digest(operands):
        raise ValueError("The mutation level operands do not match the archive inventory.")
    changed = {row["stock_token"]: row["declaring_type"] for row in csv_rows(inventory / "DLL代码变更清单.csv") if row["stock_token"]}
    original = {(row["stock_token"], row["first"], row["second"]) for row in csv_rows(operands)
                if row["kind"] == "adjacent-literals" and (row["stock_count"], row["archive_count"]) == ("0", "1")
                and row["first"].startswith("QudNativeReview Mutation ")}
    hooks_by_language = [hooks(fresh(local / f"harmony-targets-{lang}.tsv", stamp)) for lang in ("zh", "en")]
    verified = {}
    description_cases = {"Belcher": ("stock", "custom", "unset"), "LeyShifting": ("stock",), "LiquidSpitter": ("plain", "colored", "nested")}
    for field, suffix, probe in (("level", "LevelText", "mutation level text" + MUTATION_LEVEL_PROBE),
                                 ("description", "Description", "mutation descriptions" + MUTATION_DESCRIPTION_PROBE)):
        if any(log.count(host + " " + probe) != 2 for host in ("Archive", "Harmony")):
            continue
        patch = "ArchivedMutation" + suffix + "Patch"
        tokens = [{token for token, names in targets.items() if patch in names.split("|")} for targets in hooks_by_language]
        if not tokens[0] or tokens[0] != tokens[1]:
            raise ValueError(f"The mutation {field} patch target set changed between languages.")
        pairs = [(token, scope, key) for token, scope, key in original if token in tokens[0] and scope.endswith(" " + suffix)]
        bindings = {token: (scope, key) for token, scope, key in pairs}
        if (bindings.keys() != tokens[0] or len(pairs) != len(bindings)
                or any(scope != f"QudNativeReview Mutation {changed[token].rsplit('.', 1)[1]} {suffix}"
                       for token, (scope, _) in bindings.items())):
            raise ValueError(f"The active mutation methods do not match the archived {field} template sites.")
        if field == "level":
            cases = {(token, scenario, level) for token in bindings for scenario in ("default", "configured")
                     for level in (range(13) if changed[token].endswith(".MultiHorns") else (1, 2, 3, 7, 10))}
            keys = ("token", "scenario", "level")
        else:
            cases = {(token, scenario) for token in bindings for scenario in description_cases[changed[token].rsplit(".", 1)[1]]}
            keys = ("token", "scenario")
        archive = {}
        for lang in ("en", "zh"):
            path = fresh(local / f"archive-mutation-{field}-{lang}.jsonl", stamp)
            rows = list(map(json.loads, path.read_text(encoding="utf-8-sig").splitlines()))
            archive[lang] = {tuple(row[key] for key in keys): row for row in rows}
            if len(rows) != len(archive[lang]) or archive[lang].keys() != cases:
                raise ValueError(f"The archived mutation DLL did not exercise the same {field} scenarios: {lang}.")
        for identity, en, zh in paired_display_receipts(local, stamp, "mutation-" + field, keys, cases):
            token, scenario, *_ = identity
            scope, key = bindings[token]
            fallback = field == "description" and scenario in ("custom", "unset")
            if (en != archive["en"][identity] or zh != archive["zh"][identity]
                    or any((row["scope"], row["key"]) != (scope, key) for row in (en, zh))
                    or field == "level" and any(row["current"] != (3 if scenario == "default" else 7) for row in (en, zh))
                    or fallback and (zh["shown"] != en["shown"] or zh["shown"] != zh["input"])
                    or not fallback and (zh["shown"] == en["shown"] or not complete_chinese(zh["shown"])
                                         or re.search(r"=\w+[.=|]", zh["shown"]))):
                raise ValueError(f"Original and archived mutation output diverged at {scope}/{identity}: {en['shown']!r} / {zh['shown']!r}.")
        verified.update({token: changed[token] + "::Get" + suffix for token in bindings})
    return verified


def native_mutation_argument_evidence(inventory, local, preview, stamp):
    stamp = max(stamp, *((preview / file).stat().st_mtime_ns for file in
                         ("QudZhBase.Strings.zh.xml", "Mutations.QudZh.zh.xml", "ActivatedAbilities.QudZh.zh.xml")))
    log = fresh(local / "workshop-stage/verify-regression-both.log", stamp).read_text(encoding="utf-8", errors="replace")
    if any(log.count(marker) != 2 for marker in (NATIVE_MUTATION_ARGUMENT_PROBE, SUNDER_ABILITY_RANGE_PROBE)) or any(
            log.count(f"Stock DLL with applied Harmony patches: {lang} ") != 1 for lang in ("en", "zh")):
        return {}
    source = inventory / "归档固定查表原始调用.csv"
    if json_read(inventory / "inventory.json").get("literal_insertions_sha256") != digest(source):
        raise ValueError("Native mutation arguments did not use the verified literal insertion table.")
    bindings = {"0600C73B": ("002D", "Beak BeakName", "beak"), "0600C9A5": ("002C", "SunderMind Range", "sight"),
                "0600CDF5": ("000A", "Horns Name", "Horns")}
    sites = [(row["stock_token"], row["stock_offset"], row["scope"], row["key"], row["lookup"])
             for row in csv_rows(source) if row["stock_token"] in bindings]
    if len(sites) != len(bindings) or set(sites) != {(token, offset, "QudNativeReview Mutation " + scope, raw, "_S")
                                                     for token, (offset, scope, raw) in bindings.items()}:
        raise ValueError("The archived mutation argument changes no longer match their fixed stock instructions.")
    for lang in ("en", "zh"):
        hooked = hooks(fresh(local / f"harmony-targets-{lang}.tsv", stamp))
        if any(hooked.get(token) for token in bindings):
            raise ValueError(f"A native mutation argument source acquired a Harmony hook: {lang}.")
    cases = {("beak", False), ("beak", True), ("horns", False), ("horns", True), ("sunder", False)}
    for (route, variant), en, zh in paired_display_receipts(local, stamp, "native-mutation-arguments", ("route", "variant"), cases):
        if route == "beak":
            expected = ("duck bill", "扁喙") if variant else ("beak", "beak")
            displayed = (expected[0], "扁喙" if variant else "鸟喙")
            if (en["raw"], zh["raw"]) != expected or any(text not in row["description"] for row, text in zip((en, zh), displayed)):
                raise ValueError("The native beak template lost the default or variant display.")
        elif route == "horns":
            expected = ("amber prong", "琥珀角") if variant else ("Horns", "Horns")
            displayed = expected[1] if variant else "犄角"
            if ((en["raw"], zh["raw"]) != expected or any(row["plural"] == variant for row in (en, zh))
                    or any(en[key] != zh[key] for key in ("dice", "av"))
                    or any(displayed not in zh[key] or not complete_chinese(zh[key]) for key in ("description", "current", "next"))):
                raise ValueError("The native horn templates changed the variant, plurality or rank values.")
        else:
            if (any(row["raw"] != "sight" or "{{G|fixture range}}" not in row["custom"] for row in (en, zh))
                    or any(en[key] != zh[key] for key in ("dice", "cooldown"))
                    or "Range: sight" not in en["level"] or "范围：视野内" not in zh["level"]):
                raise ValueError("The native mutation range did not reach Sunder Mind's level template.")
    for lang, label in (("en", "Range: sight"), ("zh", "范围：视野内")):
        path = fresh(local / f"harmony-sunder-ability-range-{lang}.jsonl", stamp)
        [ability] = list(map(json.loads, path.read_text(encoding="utf-8-sig").splitlines()))
        if ability["raw"] != "sight" or label not in ability["shown"] or "{{G|fixture range}}" not in ability["custom"]:
            raise ValueError(f"The original Sunder Mind ability range or its fallback changed: {lang}.")
    return {"0600C73B": "归档默认鸟喙经中文描述模板显示，原变体和取值不变。",
            "0600C9A5": "归档视野范围经变异与能力两种中文模板显示，保留原数值与自定义范围。",
            "0600CDF5": "归档默认犄角名经原描述与等级模板显示，保留变体、复数及等级数值。"}


def mutation_details_evidence(inventory, local, preview, stamp):
    catalog = preview / "QudZhBase.Strings.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns)
    log = fresh(local / "workshop-stage/verify-regression-both.log", stamp).read_text(encoding="utf-8", errors="replace")
    if any(log.count(host + " mutation details" + MUTATION_DETAILS_PROBE) != 2 for host in ("Archive", "Harmony")) or any(
        log.count(f"Stock DLL with applied Harmony patches: {lang} ") != 1 for lang in ("en", "zh")
    ):
        return {}
    token = "0600D1FF"
    operands = inventory / "方法IL调用与文本差异.csv"
    if json_read(inventory / "inventory.json").get("method_operands_sha256") != digest(operands):
        raise ValueError("The mutation details replay is missing its archive operand proof.")
    archive_keys = {(row["first"], row["second"]) for row in csv_rows(operands) if row["stock_token"] == token
                    and row["kind"] == "adjacent-literals" and row["stock_count"] == "0"}
    if ("QudNativeReview Mutation Empty Description", "No mutation description.") not in archive_keys:
        raise ValueError("The original details delegate did not introduce the archived empty description key.")
    texts = {(node.get("Context"), node.get("ID")): value(node) for node in ET.parse(catalog).iter("string")}
    for context, key in (("CharacterStatusScreen MutationDetails", "=mutation.details="),
                         ("CharacterStatusScreen MutationDetailsShort", "=mutation.details:short=")):
        if texts[context, key] != key.replace(".details", ".reviewZhDetails"):
            raise ValueError(f"The original Chinese status template did not select the mutation details alias: {context}.")
    missing = texts["QudNativeReview Mutation Empty Description", "No mutation description."]
    cases = {(route, short) for route in ("native fallback", "complete", "next only", "current only", "null title")
             for short in (False, True)}
    keys = ("route", "shortView")
    archived = {}
    for lang in ("en", "zh"):
        path = fresh(local / f"archive-mutation-details-{lang}.jsonl", stamp)
        rows = list(map(json.loads, path.read_text(encoding="utf-8-sig").splitlines()))
        archived[lang] = {tuple(row[key] for key in keys): row for row in rows}
        if len(rows) != len(cases) or archived[lang].keys() != cases or hooks(fresh(local / f"harmony-targets-{lang}.tsv", stamp)).get(token):
            raise ValueError(f"The stock mutation details scenarios or native status delegate changed: {lang}.")
    for (route, short), en, zh in paired_display_receipts(local, stamp, "mutation-details", keys, cases):
        shown = zh["shown"]
        empty = route == "native fallback" or route == "next only" and short
        if (en != archived["en"][route, short] or zh != archived["zh"][route, short]
                or re.search(r"〔(?:本轮|第[23]轮)〕|<description>|<Does level", shown)
                or (shown.rstrip() == missing) != empty
                or ("{{Y|3}}" in shown) != (route in ("complete", "current only"))
                or ("{{G|4}}" in shown) != (not short and route in ("complete", "next only", "null title"))):
            raise ValueError(f"The original mutation details lost their fallback, color or preview visibility: {route}/{short}.")
    return {token: "短版与完整版状态详情经原中文模板进入归档等价的备用文案。双语实跑空说明、缺级、预览颜色和批次标记。"}


def archive_fixed_outlet_evidence(inventory, local, preview, stamp):
    catalog = preview / "QudZhBase.Strings.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns)
    log = fresh(local / "workshop-stage/verify-regression-both.log", stamp).read_text(encoding="utf-8", errors="replace")
    if log.count(ARCHIVE_FIXED_OUTLETS_PROBE) != 2 or any(
        log.count(f"Stock DLL with applied Harmony patches: {lang} ") != 1 for lang in ("en", "zh")
    ):
        return {}
    shrine_scope = "QudL10n.WorldExploration.PointOfInterest"
    suspect_scope = "Kith and Kin Suspect Display Name"
    ritual_scope = "WaterRitual Sell Secret Prompt"
    engulf_scope = "QudL10n.Character.AbilityName.CommandEngulf"
    plain, unmarked = "_S", "RightPanelLiteralUnmarked"
    choices = {False: "Choose some gossip to share:", True: "Choose a secret to share:"}
    suspects = {"kendren": "a kendren", "esk": "Eskhind", "kese": "Kesehind", "keh": "Keh", "unknown": "Keh"}
    bindings = {
        "0600A396": {(offset, shrine_scope, "nearest", unmarked) for offset in ("0079", "0085")},
        "0600A3A4": {(offset, shrine_scope, "nearest", unmarked) for offset in ("0064", "0070")},
        "06007ED4": {(offset, suspect_scope, key, plain) for offset, key in zip(("0030", "0038", "0040", "0048"), tuple(suspects.values())[:4])},
        "06008001": {(offset, ritual_scope, choices[secret], plain) for offset, secret in (("001B", False), ("0022", True))},
        "06009A5C": {("001D", engulf_scope, "Engulf", unmarked)},
    }
    source = inventory / "归档固定查表原始调用.csv"
    if json_read(inventory / "inventory.json").get("literal_insertions_sha256") != digest(source):
        raise ValueError("The fixed output routes lack the verified archive literal proof.")
    observed = [(row["stock_token"], row["stock_offset"], row["scope"], row["key"], row["lookup"])
                for row in csv_rows(source) if row["stock_token"] in bindings]
    expected = {(token, *site) for token, sites in bindings.items() for site in sites}
    if set(observed) != expected or len(observed) != len(expected):
        raise ValueError("The fixed output routes changed in the archived binary.")
    texts = {(node.get("Context"), node.get("ID")): value(node) for node in ET.parse(catalog).iter("string")}

    fields = {"shrine": ("nearestFirst",), "sultan": ("nearestFirst",), "suspect": ("suspect",),
              "ritual": ("secret", "choice"), "engulf": ("command",)}
    cases = ({(route, case) for route in ("shrine", "sultan", "engulf") for case in (True, False)}
             | {("suspect", key) for key in suspects} | {("ritual", secret, choice) for secret in choices for choice in (-1, 1)})
    paired = {}
    for lang in ("en", "zh"):
        path = fresh(local / f"harmony-archived-fixed-outlets-{lang}.jsonl", stamp)
        rows = list(map(json.loads, path.read_text(encoding="utf-8-sig").splitlines()))
        indexed = {(row["route"], *(row[key] for key in fields[row["route"]])): row for row in rows}
        if len(rows) != len(cases) or indexed.keys() != cases:
            raise ValueError(f"The fixed output replay did not exercise all original choices: {lang}.")
        paired[lang] = indexed
    for case, en in paired["en"].items():
        zh = paired["zh"][case]
        route = case[0]
        if route in ("shrine", "sultan"):
            expected_zh = texts[shrine_scope, "nearest"]
            if (any((row["raw"], row["distance"], row["radius"]) != ("nearest", 1, 1) for row in (en, zh))
                    or en["shown"] != en["alone"] + " [nearest]" or en["here"] != en["alone"] + " [nearest, here]"
                    or any(not zh[key].startswith(zh["alone"]) or expected_zh not in zh[key] or "nearest" in zh[key] for key in ("shown", "here"))):
                raise ValueError(f"The original shrine choice or annotation changed: {case}.")
            continue
        if route == "suspect":
            raw = suspects[case[1]]
            shown = (f"Suspect: {raw}.", f"嫌疑人为{texts[suspect_scope, raw]}。")
        elif route == "ritual":
            raw = choices[case[1]]
            shown = (raw, texts[ritual_scope, raw])
            if en["options"] != zh["options"] or len(en["options"]) != 2 or any(row["sold"] != (case[2] >= 0) for row in (en, zh)):
                raise ValueError(f"The original ritual selection changed order or cancellation: {case}.")
        else:
            shown = ("Engulf", texts[engulf_scope, "Engulf"]) if case[1] else (None, None)
            if en["result"] != zh["result"] or en["result"] == case[1]:
                raise ValueError(f"The original engulf direction picker changed its return: {case}.")
        if (en["shown"], zh["shown"]) != shown:
            raise ValueError(f"The archived display phrase did not reach the original output: {case}.")
    shrine = "原神龛兴趣点双语实跑单处、先遇近处和先遇远处。现有最近标签进入列表，保留原距离、键和取舍。"
    return {"0600A396": shrine, "0600A3A4": shrine,
            "06007ED4": "原亲朋嫌疑人四个名字及未知键回退进入排除嫌疑对话。原动机键与英文保留。",
            "06008001": "原水礼分享选择窗的秘密、传闻两种标题已接入，双语验证纪事顺序、选中项和取消。",
            "06009A5C": "吞覆能力的原方向选择复用现有称呼，双语保持未触发、选择取消与吞覆状态。"}


def archive_fixed_display_evidence(literals, local, stamp, log):
    sites = Counter(row["stock_token"] for row in csv_rows(literals))
    bindings = Counter(re.findall(r"^Archive fixed literal bindings ([0-9A-F]{8}) ([0-9]+)\r?$", log, flags=re.MULTILINE))
    evidence = {}
    for (token, count), runs in bindings.items():
        if runs != 2 or sites[token] != int(count) or token in evidence:
            raise ValueError(f"The verified fixed display does not match its archived coordinates: {token}.")
        evidence[token] = f"归档改动仅有 {count} 处固定查表，原版字面坐标、实际显示出口、中文资源及英文回退双语核验。"

    checks = (
        ("CloneUnitDescriptionPatch", "Reviewed descriptions:", "06006DB2"),
        ("ConversationQuestTagPatch", "Conversation quest tags: all five original branches", "06007F3B"),
        ("CookingFallbackPatch", "Composite status panels:", "06008250 0600865A"),
        ("ClassicFactionHeaderPatch", "Factions: native classic keyboard/controller", "0600D56A"),
        ("AbilityWarningPatch", "Movement restrictions: five original event gates", "06008964 06008B62 06008B71 06008E4B 06008F07"),
        ("AbilityWarningPatch", "Archived ability warnings: seven exact stock display bindings", "06008ADE 0600CACC 0600CD67"),
        ("StatusFeedbackPatch", "Status feedback:", "06008D3F 06008B1E 06008B5F 06008B77 06008C85 06008E5B 06008E5C"),
        ("StatusFeedbackPatch", "Movement restrictions: five original event gates", "06008E4E 06008F0A"),
        ("InteractionDisplayLiteralPatch", "Archived item and combat displays: quantum adjective", "06008BFA"),
        ("PartNoticeDisplayPatch", "Part notices: 17 stock bindings", "0600C3F3"),
        ("MutationFallbackPatch", "Mutation workflow:", "0600C706"),
    )
    lines = log.splitlines()
    loaded = [hooks(fresh(local / f"harmony-targets-{language}.tsv", stamp)) for language in ("en", "zh")]
    for patch, marker, ids in checks:
        if sum(line.startswith(marker) for line in lines) != 2:
            continue
        for token in ids.split():
            if not sites[token] or any(patch not in targets.get(token, "").split("|") for targets in loaded):
                raise ValueError(f"The verified fixed display no longer has its archived method identity or original binding: {token}.")
            evidence[token] = f"归档仅插入 {sites[token]} 处固定查表。目前由 {patch} 承接，已有原版双语分支回归。"

    if sum(line.startswith("Status feedback:") for line in lines) == 2 and sites["06008D9C"] == 2:
        for language, expected in (("en", "Your mind clouds over once again."), ("zh", None)):
            receipt = fresh(local / f"harmony-fixed-literals-{language}.tsv", stamp)
            with receipt.open(encoding="utf-8-sig", newline="") as stream:
                matching = [row for row in csv.DictReader(stream, delimiter="\t")
                            if (row["stock_token"], row["stock_offset"]) == ("06008D9C", "0043")]
            if len(matching) != 1:
                raise ValueError("The sphynx salt expiry lost its second archived literal coordinate.")
            text = b64decode(matching[0]["output_base64"], validate=True).decode("utf-8")
            if expected is None and not complete_chinese(text) or expected is not None and text != expected:
                raise ValueError(f"The archived sphynx-salt recovery line changed in {language}.")
        evidence["06008D9C"] = "归档含斯芬克斯药效到期询问与恢复提示。原分支回归和第二句偏移 0x0043 的双语收据均通过。"

    if sites["0600CB0D"] == 1 and all("ThreatNoticePatch" in lane.get("0600CB0D", "").split("|") for lane in loaded) and all(
        any(row["site"] == "PANEL-0600CB0D-021B" and row["status"] == "verified-threat"
            for row in csv_rows(fresh(local / f"harmony-fixed-{language}.csv", stamp))) for language in ("en", "zh")
    ):
        evidence["0600CB0D"] = "归档仅查表脱碳器瞄准原因。原版打断入口及共用自动行动显示已核对双语，保留原始原因。"
    return evidence


def archive_player_display_evidence(inventory, local, preview, stamp):
    catalog = preview / "QudZhBase.Strings.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns)
    log = fresh(local / "workshop-stage/verify-regression-both.log", stamp).read_text(encoding="utf-8", errors="replace")
    if any(
        log.count(f"Stock DLL with applied Harmony patches: {lang} ") != 1 for lang in ("en", "zh")
    ):
        return {}
    signed = json_read(inventory / "inventory.json")
    operands = inventory / "方法IL调用与文本差异.csv"
    literals = inventory / "归档固定查表原始调用.csv"
    if signed.get("method_operands_sha256") != digest(operands) or signed.get("literal_insertions_sha256") != digest(literals):
        raise ValueError("The archived player display evidence needs the verified IL tables.")
    scopes = {(token, "QudL10n." + info[0]) for token, info in ARCHIVE_PLAYER_DISPLAY_SITES.items() if token != "0600AB62"}
    changes = csv_rows(operands)
    observed = {(row["stock_token"], row["first"]) for row in changes if row["kind"] == "literal"
                and row["stock_count"] == "0" and (row["stock_token"], row["first"]) in scopes}
    if observed != scopes:
        raise ValueError("The archive no longer adds the audited player display lookups.")
    evidence = archive_fixed_display_evidence(literals, local, stamp, log)
    for receipt, marker, sites, silent in (
        ("archived-skill-item", ARCHIVE_SKILL_ITEM_PROBE, ARCHIVE_SKILL_ITEM_SITES, "cancel"),
        ("archived-tonic-reputation", ARCHIVE_TONIC_REPUTATION_PROBE, ARCHIVE_TONIC_REPUTATION_SITES, "expired"),
        ("archived-water-ritual-tags", ARCHIVE_WATER_RITUAL_TAG_PROBE, ARCHIVE_WATER_RITUAL_TAG_SITES, None),
        ("archived-equipment-rules", ARCHIVE_EQUIPMENT_RULE_PROBE, ARCHIVE_EQUIPMENT_RULE_SITES, "none"),
    ):
        if log.count(marker) != 2:
            continue
        cases = {(loc, case) for loc, _, _, samples, _ in sites.values() for case in samples}
        for (loc, case), en, zh in paired_display_receipts(local, stamp, receipt, ("loc", "test"), cases):
            en, zh = en["shown"], zh["shown"]
            if case == silent and en is None and zh is None:
                continue
            if not en or not zh or en == zh or case == silent or re.search(r"=[\w.]+(?:\|[^=]*)?=", zh):
                raise ValueError(f"The archived path lost its localized output or silent branch: {loc}/{case}.")
        evidence.update((token, info[4]) for token, info in sites.items())
    expected_progress = {
        "060005AF": ("QudL10n.DebugTools.WorkshopUploader", {"Committing changes...", "Item invalid ... dunno why! :(",
                    "Uploading preview image...", "Uploading content...", "Preparing configuration...", "Preparing content..."},
                    "Workshop uploader: native create and submit callbacks, 64-bit ID, error order, nine progress labels and file picker title.",
                    "既有工坊进度出口已覆盖归档 Update 的六个分支，双语回放同一 SetProgress 入口和原百分比。"),
        "0600D644": ("QudL10n.SystemUI.Progress", {"initializing..."},
                    "Loading: cache-independent labels, original progress buffer, nested save status, missing save and original language option.",
                    "既有进度显示出口已覆盖构造时的初始化文字，双语实跑原控制台缓冲区并核对自定义进度不变。"),
    }
    archived_progress = {(row["stock_token"], row["scope"], row["key"]) for row in csv_rows(literals)
                         if row["stock_token"] in expected_progress and row["lookup"] == "RightPanelLiteral"}
    for token, (scope, keys, marker, detail) in expected_progress.items():
        if log.count(marker) == 2 and {site for site in archived_progress if site[0] == token} == {(token, scope, key) for key in keys}:
            evidence[token] = detail
    cost_sites = {"06007FBE", "06007FDE", "06007FF1", "06008012"}
    helper = "System.String XRL.World.Conversations.Parts.IWaterRitualPart::DialogueReputationTag(System.String,System.String,System.Int32)"
    archived_cost_sites = {row["stock_token"] for row in changes if row["kind"] == "call" and row["first"] == helper
                           and (row["stock_count"], row["archive_count"]) == ("0", "1") and row["stock_token"] in cost_sites}
    if archived_cost_sites == cost_sites and log.count("Water ritual: native opening, journal, both faction summaries, four price tags, refusal routes, recipe text, and reward bindings passed.") == 2:
        evidence.update(dict.fromkeys(cost_sites, "既有水礼费用出口已覆盖归档的共用声望标签，双语实跑原费用和两层颜色。"))
    if log.count("Fixed recipes: ten stock names, eight descriptions, menu order, colored and silent lessons, and unmodified identities.") == 2 and any(
        row["stock_token"] == "06007FC7" and row["kind"] == "literal" and row["first"] == "QudL10n.LOC-010933"
        and (row["stock_count"], row["archive_count"]) == ("0", "1") for row in changes
    ):
        evidence["06007FC7"] = "既有水礼烹饪选项已覆盖归档句式，双语实跑菜名、原费用和颜色。"
    if log.count("Equipment captions: two native inscription selectors, primary hand glyph, and four relic rule cases.") == 2 and any(
        row["stock_token"] == "0600A040" and row["kind"] == "adjacent-literals"
        and (row["first"], row["second"], row["stock_count"], row["archive_count"])
        == ("QudL10n.ItemEquipment.RelicSlots", "Additional equipment slots", "0", "1") for row in changes
    ):
        evidence["0600A040"] = "既有额外装备部位说明双语覆盖原空列表、单部位、多部位与自定义部位，并保留说明顺序。"
    if log.count("Generated software names: 27 original category/tier combinations, all seven blueprints, costs, colors, name guards and random state.") == 2:
        software = {
            "06009FB1": ("call", "System.String XRL.World.Parts.CyberneticsSchemasoft::QudL10nSchemasoftTitle(System.String,System.String)",
                         "既有名称出口覆盖原图纸软件的 27 种类别与阶级组合，保留原随机序列和鉴定及改名规则。"),
            "06009FBD": ("literal", "QudL10n.LOC-011576", "既有名称出口覆盖原单项技能软件、生成开关及未鉴定显示，原许可费用双语通过。"),
            "0600A03B": ("literal", "QudL10n.LOC-011577", "既有名称出口覆盖原强化技能软件、生成开关、专名及两种许可计算，双语通过。"),
        }
        for token, (kind, operand, detail) in software.items():
            if any(row["stock_token"] == token and row["kind"] == kind and row["first"] == operand
                   and (row["stock_count"], row["archive_count"]) == ("0", "1") for row in changes):
                evidence[token] = detail
    if log.count("Dynamic implants: 54 schematic cases, skill software, 13 native attributes in two modes, social power, four stasis branches and original event order.") == 2:
        description = "System.String XRL.World.Parts.CyberneticsBaseItem::QudL10nSkillsoftDescription(System.String,System.Boolean)"
        for token, label in (("06009FB5", "单项技能软件"), ("0600A033", "强化技能软件")):
            if any(row["stock_token"] == token and row["kind"] == "call" and row["first"] == description
                   and (row["stock_count"], row["archive_count"]) == ("0", "1") for row in changes):
                evidence[token] = f"既有义体说明出口覆盖原{label}的替换和附加分支，双语保留原名称、行顺序及额外同名来源。"
        if any(row["stock_token"] == "06009FAA" and row["kind"] == "adjacent-literals"
               and (row["first"], row["second"], row["stock_count"], row["archive_count"])
               == ("QudL10n.ItemEquipment.CyberneticRules", "Schema", "0", "1") for row in changes):
            evidence["06009FAA"] = "既有义体说明出口双语覆盖九类图纸、三阶等级、替换与附加共 54 种组合及未知类别回退。"
    if log.count(ARCHIVE_ADAPTIVE_SCOPE_VEHICLE_PROBE) == 2:
        token = "06008EF4"
        loc, _, _, vehicle_tests, detail = ARCHIVE_VEHICLE_POWER_SITE[token]
        quest_strings = preview / "Strings.Quests.zh.xml"
        vehicle_stamp = max(stamp, quest_strings.stat().st_mtime_ns)
        phase_sites = {"06009F73": "3", "06009F74": "2"}
        phase_tests = ("desync-omni", "desync-add", "desync-remove", "sync-remove", "sync-add", "sync-silent")
        cases = {(loc, case) for case in vehicle_tests} | {("LOC-002263", case) for case in phase_tests}
        for (source, case), en, zh in paired_display_receipts(local, vehicle_stamp, "archived-adaptive-scope-and-vehicle", ("loc", "test"), cases):
            en, zh = en["shown"], zh["shown"]
            if case == "sync-silent" and en is None and zh is None:
                continue
            if not en or not zh or en == zh or case == "sync-silent" or re.search(r"=[\w.]+(?:\|[^=]*)?=", zh):
                raise ValueError(f"The original phase or vehicle warning lost its localized output or silent branch: {source}/{case}.")
        evidence[token] = detail
        added = {row["stock_token"]: row["archive_count"] for row in changes if row["stock_token"] in phase_sites
                 and row["kind"] == "adjacent-literals" and (row["first"], row["second"]) == ("Purpose", "QudL10n.LOC-002263")
                 and row["stock_count"] == "0"}
        if added != phase_sites:
            raise ValueError("The recorded phase interdict producers do not match the original archive call counts.")
        for token, count in phase_sites.items():
            evidence[token] = f"原瞄具的 {count} 处相位动作子句由既有拦截弹窗中文模板完整渲染。双语实跑弹丸名、颜色、原消费顺序和拦截返回。"
    if log.count(ARCHIVE_NAVIGATION_WEAPONS_PROBE) == 2:
        helper = "System.String XRL.World.Parts.NavigationBonus::QudL10nNavigationLine(System.Int32,System.Int32,System.String,System.String,System.Int32,System.Int32)"
        if not any(row["stock_token"] == "0600AB62" and row["kind"] == "call" and row["first"] == helper
                   and (row["stock_count"], row["archive_count"]) == ("0", "4") for row in changes):
            raise ValueError("The four navigation rules no longer match their archived shared renderer.")
        cases = {(loc, case) for loc, _, _, samples, _ in ARCHIVE_NAVIGATION_WEAPON_SITES.values() for case in samples}
        for (loc, case), en, zh in paired_display_receipts(local, stamp, "archived-navigation-weapons", ("loc", "test"), cases):
            en, zh = en["shown"], zh["shown"]
            if case in {"zero", "hidden"} and en == zh == "Earlier rule.":
                continue
            if en == zh or case in {"zero", "hidden"} or re.search(r"=[\w.]+(?:\|[^=]*)?=", zh):
                raise ValueError(f"The archived inspection lost its localized output or silent state: {loc}/{case}.")
        evidence.update((token, info[4]) for token, info in ARCHIVE_NAVIGATION_WEAPON_SITES.items())
    if log.count(ARCHIVE_EQUIP_CHARGE_PROBE) == 2:
        token = "0600B8A3"
        loc, _, _, tests, detail = ARCHIVE_EQUIP_CHARGE_SITE[token]
        charge_context = "QudL10n.LOC-008424"
        archived = {row["second"] for row in changes if row["stock_token"] == token and row["kind"] == "adjacent-literals"
                    and row["first"] == charge_context and row["stock_count"] == "0"}
        present = {node.get("ID") for node in ET.parse(catalog).iter("string") if node.get("Context") == charge_context}
        if len(archived) != 21 or archived != present:
            raise ValueError("The original equipment charge templates do not match the archived set.")
        stamp_charge = max(stamp, (preview / "Strings.Quests.zh.xml").stat().st_mtime_ns)
        cases = {(loc, test) for test in tests}
        for (_, case), en, zh in paired_display_receipts(local, stamp_charge, "archived-equip-charge", ("loc", "test"), cases):
            en, zh = en["shown"], zh["shown"]
            if case == "hidden" and en == zh == "Existing rule.":
                continue
            if not en or not zh or en == zh or case == "hidden" or "Regains charge when" in zh:
                raise ValueError(f"The original equipment charge rule lost its localized text or hidden state: {case}.")
        evidence[token] = detail
    if log.count(NATIVE_MULTI_NAVIGATION_PROBE) == 2:
        token = "0600AB3C"
        if not any(row["stock_token"] == token and row["kind"] == "call" and (row["first"], row["stock_count"], row["archive_count"])
                   == ("System.String XRL.Language.LanguageLoader::get_ActiveLanguage()", "0", "1") for row in changes):
            raise ValueError("The native multi-terrain range no longer matches its archived language-dependent renderer.")
        expected_zh = {"reduced": "降低 2～5%", "increased": "提高 4～7%", "zero-max": "提高 0～3%", "cross-zero": "的相对变动为 -5～2%"}
        cases = {(terrain, sample) for terrain in ("all", "other", "certain", "specific") for sample in expected_zh}
        for (_, case), en, zh in paired_display_receipts(local, stamp, "native-multi-navigation", ("terrain", "test"), cases):
            if expected_zh[case] not in zh["shown"] or "Chance of becoming lost" not in en["shown"]:
                raise ValueError(f"The native multi-terrain template lost its original range or fallback: {case}.")
        evidence[token] = "沿用原多地形查表，以中文资源和数值变量处理增加、降低、跨零区间及上限为零，四种地形选择和英文回退均已实跑。"
    if log.count(MUTATION_HIGHLIGHT_PROBE) == 2:
        token = "06002B0C"
        replacements = {(row["kind"], row["first"], row["second"], row["stock_count"], row["archive_count"])
                        for row in changes if row["stock_token"] == token}
        if not {
            ("literal", "{{{{G|RANK {0}/10}}}}", "", "1", "0"),
            ("adjacent-literals", "CharacterStatusScreen MutationRankText", "{{G|RANK =level=/10}}", "1", "2"),
            ("adjacent-literals", "QudL10n.Character.Mutations", "{{w|This rank}}:\n", "0", "1"),
            ("adjacent-literals", "QudL10n.Character.Mutations", "\n\n{{w|Next rank}}:\n", "0", "1"),
        } <= replacements:
            raise ValueError("The original mutation highlight differs from the archived rank and heading sites.")
        cases = {(case,) for case in ("levelable", "capped", "hidden-rank", "cleared")}
        for (case,), en, zh in paired_display_receipts(local, stamp, "archived-mutation-highlight", ("test",), cases):
            if case in {"levelable", "capped"}:
                level = 4 if case == "levelable" else 10
                if en["rank"] != "{{G|RANK %s/10}}" % level or zh["rank"] != "{{G|等级 %s/10}}" % level:
                    raise ValueError(f"The original mutation card lost its final rank: {case}.")
                if case == "levelable" and (not en["name"].startswith("{{B|") or not zh["name"].startswith("{{B|")
                        or "{{w|当前等级}}" not in zh["details"] or "{{w|下一级}}" not in zh["details"]):
                    raise ValueError("The original mutation card lost the native name or comparison headings.")
            else:
                field = "rank" if case == "hidden-rank" else "details"
                if en[field] != "" or zh[field] != "":
                    raise ValueError(f"The original mutation card displayed a hidden field: {case}.")
        evidence[token] = "变异卡片保留原名称与展示条件，最终等级和对比标题在原角色界面通过中英文离线回放。"
    if log.count(NATIVE_INVENTORY_FAILURE_PROBE) == 2:
        token = "06009B9A"
        delta = [(row["kind"], row["first"], row["stock_count"], row["archive_count"])
                 for row in changes if row["stock_token"] == token]
        closure = "System.Void XRL.World.Parts.InventoryAbilitySystem/<>c__DisplayClass"
        if set(delta) != {("call", closure + "22_0::.ctor()", "1", "0"),
                          ("call", closure + "25_0__QudL10n::.ctor()", "0", "1")}:
            raise ValueError("The original inventory command receipt needs the archived closure-only difference.")
        [(_, en, zh)] = paired_display_receipts(local, stamp, "native-missing-inventory-ability", ("test",), {("missing-command",)})
        if (en["shown"], zh["shown"]) != ("{{R|[Inventory Abilities] - Can't find ability for item!}}",
                                         "{{R|[物品栏技能] 找不到该物品对应的技能！}}"):
            raise ValueError("The original inventory command did not load its native bilingual log entry.")
        evidence[token] = "归档方法仅换用了命令匹配闭包。缺失技能的原生中文日志、英文回退、红色标记及无关命令静默均通过原事件回放。"
    if log.count(NATIVE_VEHICLE_DEVICE_PROBE) == 2:
        blueprint = preview / "QudZhBase.Objects.xml"
        noun = ET.parse(blueprint).find("object[@Name='Reshaping Nook']/property[@Name='VehicleTerm']")
        if noun is None or noun.get("Value") != "魔像":
            raise ValueError("The standalone native vehicle noun is missing from the stock blueprint identity.")
        samples = ("RecallVehicle", "RepairVehicle", "no-place", "no-record", "no-repair-target")
        terms = {"stock": ("golem", "魔像"), "custom-golem": ("golem", "golem"),
                 "custom-colored": ("{{C|sky skiff}}", "{{C|sky skiff}}")}
        displays = {f"{label}-{sample}": pair for label, pair in terms.items() for sample in samples}
        cases = {(case,) for case in (*displays, "picker-cancel", "transported", "reshaped")}
        for (case,), en, zh in paired_display_receipts(local, max(stamp, blueprint.stat().st_mtime_ns), "native-vehicle-device", ("test",), cases):
            en, zh = en["shown"], zh["shown"]
            pair = displays.get(case)
            if en == zh or pair and (pair[0] not in en or pair[1] not in zh):
                raise ValueError(f"The native vehicle output lost its language or original noun: {case}.")
        for token, (part, sites, locs) in NATIVE_VEHICLE_DEVICE_METHODS.items():
            prefix = f"System.String XRL.World.Parts.{part}::get_"
            offsets = {(row["kind"], row["first"], row["stock_count"], row["archive_count"])
                       for row in changes if row["stock_token"] == token}
            if offsets != {("call", prefix + "VehicleTerm()", str(sites), "0"),
                           ("call", prefix + "QudL10nVehicleTerm()", "0", str(sites))}:
                raise ValueError(f"The archived vehicle caller differs beyond the verified display argument: {token}.")
            evidence[token] = " ".join(detail for _, detail in locs.values())
    if log.count(RECOILER_ROUTE_PROBE) == 2:
        token = "0600AA1B"
        scope = "QudL10n.WorldExploration.Feedback"
        changes_for_recoiler = {(row["kind"], row["first"], row["second"], row["stock_count"], row["archive_count"])
                                for row in changes if row["stock_token"] == token}
        if changes_for_recoiler != {
            ("literal", scope, "", "0", "1"),
            ("adjacent-literals", "plane", scope, "0", "1"),
            ("call", "System.String XRL.Language.Strings::RightPanelLiteralUnmarked(System.String,System.String)", "", "0", "1"),
        }:
            raise ValueError("The archive recoiler method differs beyond the localized plane argument.")
        supplemental = fresh(local / "workshop-stage/verify-regression-both.log",
                             (preview / "Strings.Quests.zh.xml").stat().st_mtime_ns)
        frame = ET.parse(preview / "Strings.Quests.zh.xml").find("string[@Context='ITeleporter Fail PLANE ImprintOfRemotePocketDimension']")
        if frame is None or "=plane|reviewZhDimension=" not in value(frame):
            raise ValueError(f"The recoiler run at {supplemental} needs the verified Chinese plane postprocessor.")
        evidence[token] = RECOILER_ACTIVATION_DETAIL
    if log.count(ARCHIVE_CHARGEN_ATTRIBUTES_PROBE) == 2:
        token = "0600400B"
        calls = {(row["first"], row["stock_count"], row["archive_count"]) for row in changes
                 if row["stock_token"] == token and row["kind"] == "call"}
        if calls != {("System.String System.String::Substring(System.Int32,System.Int32)", "1", "0"),
                     ("System.String System.String::ToUpper()", "1", "0"),
                     ("System.String XRL.CharacterBuilds.Qud.UI.AttributeSelectionControl::QudL10nAttributeShortLabel(System.String)", "0", "1")}:
            raise ValueError("The archived attribute selector differs beyond the verified short label call.")
        labels = {"Strength": ("STR", "力"), "Agility": ("AGI", "敏"), "Toughness": ("TOU", "体"),
                  "Intelligence": ("INT", "智"), "Willpower": ("WIL", "意"), "Ego": ("EGO", "我"), "CustomStat": ("CUS", "CUS")}
        cases = {(name,) for name in labels}
        for (name,), en, zh in paired_display_receipts(local, stamp, "archived-chargen-short-attribute", ("id",), cases):
            if (en["shown"], zh["shown"]) != labels[name]:
                raise ValueError(f"The actual character creation label differs from its archived text: {name}.")
        evidence[token] = ARCHIVE_CHARGEN_ATTRIBUTES_DETAIL
    if log.count(ARCHIVE_TURRET_TINKER_PROBE) == 2:
        token = "060099EC"
        loc, _, _, tests, detail = ARCHIVE_TURRET_TINKER_SITE[token]
        archived = {row["second"]: row["archive_count"] for row in changes if row["stock_token"] == token
                    and row["kind"] == "adjacent-literals" and row["first"] == f"QudL10n.{loc}" and row["stock_count"] == "0"}
        if archived != {"Tinker Turret  [=remainingText= remaining]": "2", "Tinker Turret": "1", "You are out of turrets to place.": "1"}:
            raise ValueError("The archived turret placement text no longer matches the four original sites.")
        displays = {"registered": ("Tinker Turret  [12 remaining]", "工匠炮塔 [剩余 12 座]"), "picker": ("Tinker Turret", "工匠炮塔"),
                    "updated": ("Tinker Turret  [0 remaining]", "工匠炮塔 [剩余 0 座]"),
                    "empty": ("You are out of turrets to place.", "你没有可放置的炮塔了。")}
        for (case,), en, zh in paired_display_receipts(local, stamp, "archived-turret-tinker", ("test",), {(test,) for test in tests}):
            if (en["shown"], zh["shown"]) != displays[case]:
                raise ValueError(f"The original turret output differs from its archived text: {case}.")
        evidence[token] = detail
    if log.count(ARCHIVE_JUMP_ABILITY_PROBE) == 2:
        inventory_path = inventory / "DLL代码变更清单.csv"
        if digest(inventory_path) != signed.get("inventory_sha256"):
            raise ValueError("The archive jump identity replay needs the verified DLL method inventory.")
        jump_methods = {row["stock_token"]: (row["change"], row["stock_il_count"], row["patched_il_count"])
                        for row in csv_rows(inventory_path) if row["stock_token"] in ARCHIVE_JUMP_ABILITY_METHODS}
        if jump_methods != {"06005258": ("body", "30", "36"), "06005259": ("body", "91", "11"),
                            "0600AC92": ("body", "109", "116"), "0600CF30": ("body", "47", "47"),
                            "0600C30F": ("body", "82", "129")}:
            raise ValueError("The archived jump identity methods changed from the audited binary.")
        jump_calls = {(row["stock_token"], row["first"]) for row in changes if row["kind"] == "call"
                      and row["stock_count"] == "0" and row["stock_token"] in ARCHIVE_JUMP_ABILITY_METHODS}
        if not {("0600CF30", "System.String XRL.World.GetJumpingBehaviorEvent::QudL10nGetAbilityIdentity()"),
                ("0600C30F", "System.Boolean XRL.World.IComponent`1<XRL.World.GameObject>::SetMyActivatedAbilityDisplayName(System.Guid,System.String,XRL.World.GameObject)")} <= jump_calls:
            raise ValueError("The archived wings gate or jump name refresh no longer matches the verified method.")
        expected = dict.fromkeys(("wings", "grounded", "basic", "removed-skates"), (("Jump", "Jump"), ("跳跃", "Jump")))
        expected.update({
            "rocket": (("Rocket Jump", "Rocket Jump"), ("火箭跳", "Rocket Jump")),
            "updated-display": (("Leap display", "Jump"), ("腾跃", "Jump")),
            "authored": (("{{C|private hop}}", "{{C|private hop}}"), ("{{C|private hop}}", "{{C|private hop}}")),
            "pooled-reset": (("Rocket Jump fixture", "Rocket Jump fixture"), ("火箭跳 fixture", "火箭跳 fixture")),
        })
        cases = {(test,) for test in expected}
        for (case,), en, zh in paired_display_receipts(local, stamp, "archived-jump-ability", ("test",), cases):
            if tuple((row["shown"], row["identity"]) for row in (en, zh)) != expected[case]:
                raise ValueError(f"The jump replay lost its display or stable identity: {case}.")
        evidence.update(ARCHIVE_JUMP_ABILITY_METHODS)
    if log.count(REWARD_MENU_PROBE) == 2:
        token = "06002726"
        keys = {(row["first"], row["second"]) for row in changes if row["stock_token"] == token
                and row["kind"] == "adjacent-literals" and row["stock_count"] == "0"}
        if keys != {("QudL10n.LOC-013656", "QudL10n.DialogueFaction.Actions"),
                    ("QudL10n.DialogueFaction.Actions", "Choose a reward")}:
            raise ValueError("The archived shared reward picker no longer matches its audited title.")
        titles = preview / "Strings.Quests.zh.xml"
        fresh(local / "workshop-stage/verify-regression-both.log", titles.stat().st_mtime_ns)
        title = ET.parse(titles).find("string[@Context='QudL10n.LOC-013656'][@ID='Choose a reward']")
        if title is None or value(title) != "选择一项奖励" + MARK:
            raise ValueError("The reward replay no longer matches its bundled Chinese title.")
        evidence[token] = REWARD_MENU_DETAIL
    token = "060065C2"
    archived = {row["second"] for row in changes if row["stock_token"] == token and row["kind"] == "adjacent-literals"
                and row["first"] == "QudL10n.LOC-000963" and row["stock_count"] == "0"}
    if archived != {"You have finished the step, {{G|=stepName=}}, of the quest =questName=!", "\nYou gain {{C|=xp=}} XP!"}:
        raise ValueError("The archive quest step completion no longer matches its two verified outputs.")
    quest_catalog = preview / "Strings.Quests.zh.xml"
    fresh(local / "workshop-stage/verify-regression-both.log", quest_catalog.stat().st_mtime_ns)
    scope = "HallelujahJeff.QudZh.Quests"
    current = {node.get("ID").removeprefix(scope + ":notice:"): value(node) for node in ET.parse(quest_catalog).iter("string")
               if node.get("Context") == scope and node.get("ID").startswith(scope + ":notice:")}
    if (current.get("FinishStep"), current.get("StepXp")) != ("你完成了任务「=quest=」的步骤「{{G|=step=}}」。", "\n你获得了 {{C|=xp=}} 点经验！"):
        raise ValueError("The current quest step replay no longer matches its notice and experience suffix.")
    evidence[token] = QUEST_STEP_FINISH_DETAIL
    if log.count(ARCHIVE_SIDE_CATEGORY_PROBE) == 2:
        token = "06002891"
        calls = {(row["first"], row["stock_count"], row["archive_count"]) for row in changes
                 if row["stock_token"] == token and row["kind"] == "call"}
        if calls != {("System.String Qud.UI.LeftSideCategory::QudL10nKeybindCategory(Qud.UI.KeybindCategoryRow)", "0", "1"),
                     ("System.String Qud.UI.LeftSideCategory::QudL10nCategoryLabel(System.String,System.String)", "0", "2")}:
            raise ValueError("The archived side category changes differ from the three original field reads.")
        keys = {node.get("ID"): value(node) for node in ET.parse(catalog).iter("string")
                if node.get("Context") == "QudL10n Keybind Category Display"}
        if len(keys) != 14 or any(not text for text in keys.values()):
            raise ValueError("The fourteen archived keybinding descriptions are missing from standalone Chinese.")
        expected = {name: (name, zh) for name, zh in keys.items()}
        expected.update({"Custom category": ("Custom category", "Custom category"),
                         "authored": ("{{Y|My hand-written label}}", "{{Y|My hand-written label}}"),
                         "help": ("Mechanics", "游戏机制"), "options": ("Accessibility", "无障碍")})
        for (case,), en, zh in paired_display_receipts(local, stamp, "archived-side-category", ("test",), {(name,) for name in expected}):
            if (en["shown"], zh["shown"]) != tuple("{{C|" + text + "}}" for text in expected[case]):
                raise ValueError(f"The original side category display differs from the audited label: {case}.")
        evidence[token] = ARCHIVE_SIDE_CATEGORY_DETAIL
    if log.count(EFFECT_BOOK_TITLE_PROBE) == log.count(COMPOSITE_STATUS_PROBE) == 2:
        token = "0600609A"
        archive_titles = {row["second"]: row["archive_count"] for row in changes if row["stock_token"] == token
                          and row["kind"] == "adjacent-literals" and row["first"] == "QudL10n.LOC-011481"}
        if archive_titles != {"No active effects.": "2", "&WActive Effects&Y - =objectName=": "3"}:
            raise ValueError("The archived status book differs from its verified captions and three title sites.")
        outlets = {row["first"] for row in changes if row["stock_token"] == token and row["kind"] == "call" and row["stock_count"] == "0"}
        if not {"System.String XRL.World.Effect::QudL10nLocalizeDisplayText(System.String)",
                "System.String XRL.World.Parts.Campfire::ProcessEffectDescription(System.String,XRL.World.GameObject,System.Boolean)"} <= outlets:
            raise ValueError("The archived effect book details no longer match the verified name and detail paths.")
        evidence[token] = EFFECT_BOOK_TITLE_DETAIL
    if log.count(NATIVE_SCORE_GLYPH_PROBE) == log.count(ENDING_SCORE_PROBE) == 2 and log.count(
        "Slam damage: original capture binding, 0/1/2/5 walls, optional weapon, stock death popup, journal and score."
    ) == 2:
        token = "0600458E"
        outlets = {row["first"] for row in changes if row["stock_token"] == token and row["kind"] == "call" and row["stock_count"] == "0"}
        if outlets != {"System.String XRL.Language.Strings::RightPanelLiteral(System.String,System.String)",
                       "System.String XRL.World.GameObject::NativeReviewDeathMessage(System.String,XRL.World.GameObject/QudL10nDeathJournalContext)"}:
            raise ValueError("The archived score has unknown localized text producers.")
        for (ending,), en, zh in paired_display_receipts(local, stamp, "native-score-glyph", ("ending",), {(False,), (True,)}):
            glyph = "φ" if ending else "Ω"
            if en["shown"] != "{{C|{{c|" + glyph + "}}}}" or zh["shown"] != en["shown"]:
                raise ValueError("The original score glyph became language dependent.")
        evidence[token] = ENDING_SCORE_DETAIL
    if log.count(ARCHIVE_LOVED_PROBE) == 2 and log.count(
        "Reputation notices: promotion, five water ritual causes, five standings, and 19 shrine branches passed."
    ) == 2:
        token = "06005997"
        keys = {row["second"] for row in changes if row["stock_token"] == token and row["kind"] == "adjacent-literals"
                and row["first"] == "QudL10n.LOC-000825" and row["stock_count"] == "0"}
        bound = {node.get("ID") for node in ET.parse(catalog).iter("string") if node.get("Context") == "QudL10n.LOC-000825"}
        if len(keys) != 3 or keys != bound:
            raise ValueError("The archive's loved reputation notice, mural and gospel must match the bundled templates.")
        for (case,), en, zh in paired_display_receipts(local, stamp, "archived-loved-reputation", ("test",), {("beloved",), ("event-popup",)}):
            if case == "event-popup":
                if en["shown"] != "{{Y|Authored reputation event text.}}" or zh["shown"] != en["shown"]:
                    raise ValueError("The original reputation event lost its authored body.")
                continue
            if "你在 {{Y|谷地行会}}" not in zh["Text"] or any(not row["quality"] or row["quality"] not in row["Mural"] for row in (en, zh)):
                raise ValueError("The reputation chronicle lost its faction or expanded quality.")
            if ("<spice.elements.might.quality.!random>" not in en["Gospel"]
                    or "<spice.nativeTemplateReview.elements.might.quality.!random>" not in zh["Gospel"]
                    or any("=name=" not in row["Mural"] for row in (en, zh))):
                raise ValueError("The reputation chronicle hid its original narrative name or deferred spice query.")
        evidence[token] = ARCHIVE_LOVED_DETAIL
    if log.count(ARCHIVE_JOURNAL_GROUP_PROBE) == 2:
        token = "06002BE8"
        added = {row["first"] for row in changes if row["stock_token"] == token and row["kind"] == "call" and row["stock_count"] == "0"}
        if added != {"System.String Qud.UI.JournalStatusScreen::QudL10nMissingCategory(System.String,System.String,System.String,System.Collections.Generic.List`1<Qud.UI.JournalLineData>)",
                     "System.String Qud.API.JournalMapNote/Categories::QudL10nPresentedName(System.String,System.String)"}:
            raise ValueError("The original journal grouping differs beyond its archived heading routes.")
        expected = {"sultan": ("{{W|HISTORY OF UNKNOWN}}", "{{W|未知苏丹的历史}}"), "village": ("Unknown", "未知"),
                    "location": ("Unknown", "未知"), "observation": ("Unknown", "未知"),
                    "explicit-unknown": ("Unknown", "未知"), "authored": ("Custom heading", "Custom heading"), "dimensions": ("Dimensions", "维度")}
        for (case,), en, zh in paired_display_receipts(local, stamp, "archived-journal-groups", ("test",), {(name,) for name in expected}):
            if en["key"] != zh["key"] or (en["shown"], CLEAN.sub("", zh["shown"])) != expected[case]:
                raise ValueError(f"The original journal grouping changed its key or visible heading: {case}.")
        evidence[token] = ARCHIVE_JOURNAL_GROUP_DETAIL
    if log.count(ARCHIVE_CHAVVAH_PROBE) == 2:
        token = "060037D6"
        delta = {(row["kind"], row["first"], row["stock_count"], row["archive_count"]) for row in changes if row["stock_token"] == token}
        if delta != {("literal", "note", "0", "1"),
                     ("call", "XRL.World.Text.ReplaceBuilder XRL.World.Text.ReplaceBuilder::SetArgument(System.String,System.Object,System.Boolean)", "0", "1")}:
            raise ValueError("The archive's Chavvah notice differs beyond its already verified note argument.")
        evidence[token] = ARCHIVE_CHAVVAH_DETAIL
    for token, (_, _, marker, detail, anchors) in ARCHIVE_COMBAT_OUTPUTS.items():
        if log.count(marker) != 2:
            continue
        added = [row for row in changes if row["stock_token"] == token and row["stock_count"] == "0"]
        calls = {row["first"] for row in added if row["kind"] == "call"}
        if any(not any(anchor in call for call in calls) for anchor in anchors):
            raise ValueError(f"The verified combat output is no longer bound to the audited archive method: {token}.")
        if token == "0600CB4C":
            keys = {(row["first"], row["second"]) for row in added if row["kind"] == "adjacent-literals"}
            expected = {(f"IDelayedLineMutation {verb} message", f"{subject} =projectileName= !.")
                        for verb in ("reflect", "refract") for subject in (f"You {verb}", "=actorName==actionVerb=")}
            if not expected <= keys:
                raise ValueError("The archive's player and observer beam templates differ from the reflected/refracted probe.")
        evidence[token] = detail
    if log.count(ARCHIVE_RECORD_PROBE) == 2:
        for token, context in (("06009676", "QudL10n.LOC-002784"), ("0600A1CB", "QudL10n.LOC-003388")):
            frames = {row["second"] for row in changes if row["stock_token"] == token and row["kind"] == "adjacent-literals"
                      and row["first"] == context and row["stock_count"] == "0"}
            if len(frames) != 3 or not any("=historyName=" in frame and "=landmark=" in frame for frame in frames):
                raise ValueError(f"The archived reading or eating record lost its three verified templates: {token}.")
            evidence[token] = ARCHIVE_RECORD_OUTPUTS[token][1]
    if log.count(ARCHIVE_MARKOV_RECORD_PROBE) == 2:
        token = "06009689"
        calls = {row["first"].split("::", 1)[-1].split("(", 1)[0]: row["archive_count"] for row in changes
                 if row["stock_token"] == token and row["kind"] == "call" and row["stock_count"] == "0"}
        if calls != {"CreateView": "1", "DisplayTitle": "4", "DisplayExcerpt": "1"}:
            raise ValueError("The archived Markov reading sites no longer match the excerpt, citation and full-page probe.")
        evidence[token] = ARCHIVE_RECORD_OUTPUTS[token][1]
    if log.count(CAMPFIRE_COOKING_PROBE) == 2 and log.count(CAMPFIRE_POPUP_PAIRS) == 2:
        for token, (count, detail, _) in CAMPFIRE_NATIVE_GUARDS.items():
            delta = {(row["first"], row["stock_count"], row["archive_count"]) for row in changes
                     if row["stock_token"] == token and row["kind"] in {"call", "literal"}}
            expected = {("System.Void XRL.World.Parts.Campfire::ShowMealEaten()", "0", str(count)),
                        ("System.String HistoryKit.HistoricStringExpander::Expand(System.String[])", str(count), "0"),
                        ("spice.cooking.ate.!random", str(count), "0")}
            if not expected <= delta:
                raise ValueError(f"The archived campfire completion does not match the stock popup sites: {token}.")
            evidence[token] = detail
    if log.count(ARC_AVOIDANCE_PROBE) == 2 and all(log.count(f"Electrical arcs: {lang} 12 stock visibility, direction and damage request scenarios.") == 1
                                                   for lang in ("zh", "en")):
        token = "06009261"
        if not any(row["stock_token"] == token and row["kind"] == "call" and "Physics::ApplyDischargeCore(" in row["first"]
                   and row["first"].endswith("System.Boolean,System.String,System.String)")
                   and (row["stock_count"], row["archive_count"]) == ("0", "1") for row in changes):
            raise ValueError("The archived arc wrapper no longer delegates to the path preserving name and direction snapshots.")
        evidence[token] = ARC_AVOIDANCE_DETAIL + (ARC_CHAIN_DETAIL if log.count(ARC_CHAIN_PROBE) == 2 else "")
    if log.count(SEVERED_ITEM_PROBE) == 2:
        token = "06009606"
        literals = {row["first"] for row in changes if row["stock_token"] == token and row["kind"] == "literal" and row["stock_count"] == "0"}
        if not {"QudL10nSeveredRaw", "QudL10nSeveredOwnerName", "QudL10nSeveredPartName", "QudL10nSeveredColorOpen",
                "QudL10nSeveredColorClose"} <= literals:
            raise ValueError("The archived severed limb display no longer records the audited identity and palette.")
        evidence[token] = SEVERED_ITEM_DETAIL + (DISMEMBER_NOTICE_DETAIL if log.count(DISMEMBER_NOTICE_PROBE) == 2 else "")
    if log.count(RECIPE_INGREDIENT_PROBE) == 2 and log.count(
        "Recipes verified: 16 patterns, original names, tiles and colors, three random streams, and manual names."
    ) == 2:
        token = "06007A58"
        changes_to_name = {(row["kind"], row["first"], row["second"], row["stock_count"], row["archive_count"])
                           for row in changes if row["stock_token"] == token}
        if ("adjacent-literals", "CookingRecipe Naming Ingredient", "=item.short|strip=", "1", "0") not in changes_to_name or not any(
            kind == "call" and "CookingRecipe::GenerateRecipeName(" in name and "System.String&" in name
            and (stock, archive) == ("0", "1") for kind, name, _, stock, archive in changes_to_name
        ):
            raise ValueError("The archived recipe name no longer delegates to the audited naming overload.")
        evidence[token] = RECIPE_INGREDIENT_DETAIL
    if log.count(MOVEMENT_PARITY_PROBE) == 2:
        descent = {row["second"] for row in changes if row["stock_token"] == "06006025"
                   and row["kind"] == "adjacent-literals" and row["first"] == "QudL10n.LOC-013704"}
        if descent != {"Current location", "Arrival location", "Center", "Select a destination", "=location=, =noteText="} | {
            f"=location= ({direction})" for direction in ("NW", "N", "NE", "W", "E", "SW", "S", "SE", "C")
        }:
            raise ValueError("The verified descent menu no longer matches its fourteen archived keys.")
        for token in ("06005ED0", "06006025", "0600939F", "060093A2"):
            evidence[token] = MOVEMENT_PARITY_PROBE
    if log.count(SEEKER_PROBE) == 2:
        rank_calls = {(row["first"], row["stock_count"], row["archive_count"]) for row in changes
                      if row["stock_token"] == "06003827" and row["kind"] in ("call", "literal")}
        if rank_calls != {("QudL10n.CombatDamage.SeekerRank", "0", "1"),
                          ("System.String XRL.Language.Strings::RightPanelLiteralUnmarked(System.String,System.String)", "0", "1")}:
            raise ValueError("The signed psychic hunter method no longer matches the audited rank-only change.")
        evidence["06003827"] = SEEKER_PROBE
    replacement_title_probe = "Replacement and titles archive: original source, raw sort keys, grouped title order and builder lifecycle."
    description_clause_probe = "Archived description clauses: single and ordered multiple gearboxes, source preservation, and original cybernetics interest."
    movement_producer_probe = "Movement producer archive: original eight producers, native order, flags, custom collisions and pooled reset."
    identification_probe = "Identification: live and destroyed items, both names and colors, visibility, and original knowledge flags."
    reviewed_effect_probe = "Reviewed effect panels: dice, optional bleeding clauses, victim and equipment rust, status headings and untouched custom data passed."
    armor_effect_probe = "Armor status panels: three stock effects, zero and stacked values, modern row and detail, and legacy book passed."
    composite_effect_probe = "Composite status panels: containment branches, sprint skills, both tonic genotypes, shame, vehicle, mutation grants and cooking fallbacks passed."
    effect_dice_probe = "Archived effect dice formulas: native life drain range and nested poison dice in modern and classic panels."
    part_archive_probe = "Archived part labels: native mine details, Rermadon resistance line, Run Over picker and independent sludge copies."
    cooldown_urn_probe = "Archived short descriptions: urn matching and fallback, cooldown names and penalty range, and reclamation status."
    active_part_archive_probe = "Active-part status names: original constructors, generated labels, scoped property and three native styles."
    device_inspection_archive_probe = "Device inspection: regeneration status and mixture, banner effect, and stock generated equipment and creature names."
    equipment_command_archive_probe = "Archived equipment commands: teleprojector failure object, both power switch actions, and the gated hologram hint."
    equipment_details_archive_probe = ("Equipment displays: training descriptions and read guard, transmutation thresholds, "
                                       "mutation snapshots, graft descriptions and injector loadout passed.")
    epitaph_archive_probe = "Epitaphs: original inspection paths, death mark, crypt castes and seeded dedication passed."
    mutation_archive_probe = "Archived mutation displays: original Domination veto and fallback, Slog rules and detail rendering."
    calendar_archive_probe = "Archived calendar date: native DisplayDate and Day parameters, numeric ordinals, Ides and original fallback."
    native_address_archive_probe = "Archived native displays: achievement timestamp, formal addresses, typed damage source and temporal copy."
    description_pronoun_archive_probe = "Reviewed descriptions: 322 original craft previews and inspections, five pronoun sets and ownership forms."
    native_description_direction_probe = "Archived native names: spotting directions, raw figurine descriptions and reviewed disguise articles."
    native_markov_parameters_probe = "Archived Markov parameters: native dream voice, seeded token cap and original random draws."
    relative_direction_archive_probe = "Relative directions: tagged object pair and incoming source, cardinal direction, same cell and optional suppression."
    cure_liquids_archive_probe = "Cure liquids archive: native book bindings, color removal, unknown liquid and saved IDs."
    key_number_archive_probe = "Archived native formatting: long key bindings, stock quill amount, and both additional cure liquids."
    graffiti_archive_probe = "Archived graffiti: native short sentence, readable and erased draws, and unchanged random state."
    markov_archive_probe = "Markov books: stock item name, excerpt popup and full pages; cache, special clues, RNG and fallback."
    cherub_archive_probe = "Cherub and mechanical displays: eleven castes, sixfold generation, two description generators, robotics, and ordered adjectives."
    field_only = {token: (marker, type_name, fields, sizes) for token, marker, type_name, fields, sizes in (
        ("06002BD4", "Archived journal groups: original section assembly, missing Sultan and village, locations and observations, and authored headings.",
         "Qud.UI.JournalLineData", {"System.String Qud.UI.JournalLineData::categoryDisplayName"}, (509, 519)),
        ("0600519A", replacement_title_probe, "XRL.World.DescriptionBuilder",
         {"XRL.World.GameObject XRL.World.DescriptionBuilder::NativeReviewReplacementNameSource"}, (10, 14)),
        ("0600550C", identification_probe, "XRL.World.IExamineEvent",
         {"System.String XRL.World.IExamineEvent::RightPanelKnownName",
          "System.String XRL.World.IExamineEvent::RightPanelPriorName"}, (30, 36)),
        ("06007FC2", "Coda mayor archive: native profane greeting and raw fallback, signature dish and unchanged selections.",
         "XRL.World.Conversations.Parts.WaterRitualCookingRecipe",
         {"XRL.World.GameObject XRL.World.Conversations.Parts.WaterRitualCookingRecipe::QudCodaDishSpeaker",
          "XRL.World.Parts.TeachesDish XRL.World.Conversations.Parts.WaterRitualCookingRecipe::QudCodaDishPart"}, (66, 82)),
        ("06007FC4", "Coda recipe awake: original discovery, known recipe visibility, reputation price and prepared dish.",
         "XRL.World.Conversations.Parts.WaterRitualCookingRecipe",
         {"XRL.World.GameObject XRL.World.Conversations.Parts.WaterRitualCookingRecipe::QudCodaDishSpeaker",
          "XRL.World.Parts.TeachesDish XRL.World.Conversations.Parts.WaterRitualCookingRecipe::QudCodaDishPart"}, (36, 40)),
        ("06007FC3", "Chef recipe awake: original seeded choice, reputation price and unchanged offer text.",
         "XRL.World.Conversations.Parts.WaterRitualCookingRecipe",
         {"XRL.World.GameObject XRL.World.Conversations.Parts.WaterRitualCookingRecipe::QudCodaDishSpeaker",
          "XRL.World.Parts.TeachesDish XRL.World.Conversations.Parts.WaterRitualCookingRecipe::QudCodaDishPart"}, (17, 22)),
        ("06009216", "Damage cause read: original physical serialization, expired display cause and unrelated object retained.",
         "XRL.World.Parts.Physics",
         {"XRL.World.GameObject/QudL10nDeathJournalContext XRL.World.Parts.Physics::QudL10nLastDeathJournal",
          "XRL.World.Parts.Physics/QudL10nBuiltInDeath XRL.World.Parts.Physics::QudL10nLastBuiltInDeath"}, (95, 101)),
        ("06009214", "Physics reset death projection: both original display outlets clear on reuse and keep the raw cause.",
         "XRL.World.Parts.Physics",
         {"XRL.World.GameObject/QudL10nDeathJournalContext XRL.World.Parts.Physics::QudL10nLastDeathJournal",
          "XRL.World.Parts.Physics/QudL10nBuiltInDeath XRL.World.Parts.Physics::QudL10nLastBuiltInDeath"}, (81, 87)),
    ) if log.count(marker) == 2}
    if field_only:
        definitions = inventory / "DLL代码变更清单.csv"
        if signed.get("inventory_sha256") != digest(definitions):
            raise ValueError("The archived display field checks need the verified method definitions.")
        entries = csv_rows(definitions)
        for token, (marker, type_name, fields, sizes) in field_only.items():
            actual = {row["signature"] for row in entries if row["kind"] == "field" and row["change"] == "added"
                      and row["declaring_type"] == type_name}
            if not fields <= actual or not any(
                row["stock_token"] == token and row["change"] == "body"
                and (int(row["stock_il_count"]), int(row["patched_il_count"])) == sizes for row in entries
            ) or any(row["stock_token"] == token for row in changes):
                raise ValueError(f"The archived method is no longer the expected field-only change: {token}.")
            evidence[token] = marker
    for token, stock_closure, archive_closure in (
        ("06006058", "GameObject/<>c__DisplayClass541_0", "GameObject/<>c__DisplayClass712_0__QudL10n"),
        ("06006060", "GameObject/<>c__DisplayClass549_0", "GameObject/<>c__DisplayClass720_0__QudL10n"),
        ("0600619A", "GameObject/<>c__DisplayClass916_0", "GameObject/<>c__DisplayClass980_0__QudL10n"),
        ("060063C2", "GameObject/<>c__DisplayClass1494_0", "GameObject/<>c__DisplayClass1531_0__QudL10n"),
        ("06006B29", "Zone/<>c__DisplayClass394_0", "Zone/<>c__DisplayClass433_0__QudL10n"),
        ("06006B11", "Zone/<>c__DisplayClass368_0", "Zone/<>c__DisplayClass409_0__QudL10n"),
        ("06006EDB", "Capabilities.AutoAct/<>c__DisplayClass77_0", "Capabilities.AutoAct/<>c__DisplayClass88_0__QudL10n"),
        ("06006EDA", "Capabilities.AutoAct/<>c__DisplayClass76_0", "Capabilities.AutoAct/<>c__DisplayClass87_0__QudL10n"),
        ("06006A34", "Zone/<>c__DisplayClass49_0", "Zone/<>c__DisplayClass237_0__QudL10n"),
        ("060076FC", "Tinkering.TinkerData/<>c__DisplayClass33_0", "Tinkering.TinkerData/<>c__DisplayClass43_0__QudL10n"),
        ("060076F9", "Tinkering.TinkerData/<>c__DisplayClass30_0", "Tinkering.TinkerData/<>c__DisplayClass40_0__QudL10n"),
        ("060076FE", "Tinkering.TinkerData/<>c__DisplayClass42_0", "Tinkering.TinkerData/<>c__DisplayClass44_0__QudL10n"),
        ("060076FF", "Tinkering.TinkerData/<>c__DisplayClass43_0", "Tinkering.TinkerData/<>c__DisplayClass45_0__QudL10n"),
        ("06007A45", "Skills.Cooking.CookingRecipe/<>c__DisplayClass18_0", "Skills.Cooking.CookingRecipe/<>c__DisplayClass25_0__QudL10n"),
        ("06009B91", "Parts.InventoryAbilitySystem/<>c__DisplayClass13_0", "Parts.InventoryAbilitySystem/<>c__DisplayClass16_0__QudL10n"),
        ("0600D26C", "Text.Delegates.PostProcessors/<>c__DisplayClass59_0", "Text.Delegates.PostProcessors/<>c__DisplayClass126_0__QudL10n"),
        ("0600D269", "Text.Delegates.PostProcessors/<>c__DisplayClass56_0", "Text.Delegates.PostProcessors/<>c__DisplayClass123_0__QudL10n"),
        ("0600D26A", "Text.Delegates.PostProcessors/<>c__DisplayClass57_0", "Text.Delegates.PostProcessors/<>c__DisplayClass124_0__QudL10n"),
        ("06007C22", "Anatomy.BodyPart/<>c__DisplayClass407_0", "Anatomy.BodyPart/<>c__DisplayClass409_0__QudL10n"),
        ("06009301", "Parts.ActivatedAbilityEntry/<>c__DisplayClass102_0", "Parts.ActivatedAbilityEntry/<>c__DisplayClass108_0__QudL10n"),
        ("0600909D", "Parts.Brain/<>c__DisplayClass315_0", "Parts.Brain/<>c__DisplayClass316_0__QudL10n"),
        ("0600A2DA", "Parts.Enclosing/<>c__DisplayClass91_0", "Parts.Enclosing/<>c__DisplayClass92_0__QudL10n"),
        ("0600BC8E", "Parts.PreparedCookingIngredient/<>c__DisplayClass21_0", "Parts.PreparedCookingIngredient/<>c__DisplayClass24_0__QudL10n"),
        ("0600C2F5", "Parts.Skill.Acrobatics_Jump/<>c__DisplayClass11_0", "Parts.Skill.Acrobatics_Jump/<>c__DisplayClass13_0__QudL10n"),
        ("0600C2F6", "Parts.Skill.Acrobatics_Jump/<>c__DisplayClass12_0", "Parts.Skill.Acrobatics_Jump/<>c__DisplayClass14_0__QudL10n"),
        ("0600BDB3", "Parts.StairsDown/<>c__DisplayClass25_0", "Parts.StairsDown/<>c__DisplayClass26_0__QudL10n"),
    ):
        delta = {(row["kind"], row["first"], row["stock_count"], row["archive_count"])
                 for row in changes if row["stock_token"] == token}
        if delta != {("call", f"System.Void XRL.World.{stock_closure}::.ctor()", "1", "0"),
                     ("call", f"System.Void XRL.World.{archive_closure}::.ctor()", "0", "1")}:
            raise ValueError(f"The archived filter is no longer a closure-only change: {token}.")
        evidence[token] = "已对比原版与归档的方法主体和闭包，生成代码差异与显示无关。"
    journal_raw = "0600D4E6"
    journal_closures = {(row["kind"], row["first"], row["stock_count"], row["archive_count"])
                        for row in changes if row["stock_token"] == journal_raw}
    if journal_closures != {
        ("call", "System.Void XRL.UI.JournalScreen/<>c__DisplayClass25_0::.ctor()", "1", "0"),
        ("call", "System.Void XRL.UI.JournalScreen/<>c__DisplayClass28_0__QudL10n::.ctor()", "0", "1"),
    }:
        raise ValueError("The archived journal raw entries no longer match the inspected closures.")
    evidence[journal_raw] = "原纪事读项 197 条及关联筛选和排序闭包规范化等价，无显示改动。"
    bindings = "0600D53C"
    binding_helpers = {(row["first"].split("g__", 1)[1].split("(", 1)[0], row["stock_count"], row["archive_count"])
                       for row in changes if row["stock_token"] == bindings and row["kind"] == "call"
                       and "<UpdateBindings>g__" in row["first"]}
    if binding_helpers != {("EvaluateMember|234_0", "2", "0"), ("Update|234_1", "2", "0"),
                           ("EvaluateMember|239_0__QudL10n", "0", "2"), ("Update|239_1__QudL10n", "0", "2")}:
        raise ValueError("The archived option bindings no longer match the inspected equivalent helper calls.")
    evidence[bindings] = "选项重新绑定主体和两个本地辅助等价，仅生成名和两处等价返回位置有差异。"
    option_loader = "0600D545"
    option_loader_operands = {(row["kind"], row["first"], row["stock_count"], row["archive_count"])
                              for row in changes if row["stock_token"] == option_loader}
    if option_loader_operands != {
        ("call", "System.Void XRL.UI.Options/<>c__DisplayClass244_0::.ctor()", "1", "0"),
        ("call", "System.Void XRL.UI.Options/<>c__DisplayClass248_0__QudL10n::.ctor()", "0", "1"),
    }:
        raise ValueError("The archived option loader no longer matches the inspected normalized closure.")
    evidence[option_loader] = "选项 XML 加载主体、构造器与帮助字段回调归一后相等。"
    token = "060076FB"
    data_disk_closures = {(row["first"], row["stock_count"], row["archive_count"]) for row in changes if row["stock_token"] == token}
    if data_disk_closures != {
        (f"System.Void XRL.World.Tinkering.TinkerData/<>c__DisplayClass{suffix}_{index}{marker}::.ctor()", stock, archive)
        for index in (0, 1) for suffix, marker, stock, archive in ((32, "", "1", "0"), (42, "__QudL10n", "0", "1"))
    }:
        raise ValueError("The archived disk selector no longer matches the two inspected closures.")
    evidence[token] = "原方法 34 条和两组谓词、构造器指令逐条等价。"
    shrine_probe = "Shrine liquids: missing-liquid popup with one to three colored names, order, cancel, choice and one-dram consumption."
    if log.count(shrine_probe) == 2:
        definitions = inventory / "DLL代码变更清单.csv"
        if signed.get("inventory_sha256") != digest(definitions):
            raise ValueError("The shrine comparison needs the signed archive definitions.")
        shrine = [row for row in csv_rows(definitions) if row["declaring_type"].startswith("XRL.World.Parts.Shrine")]
        if not any(row["stock_token"] == "0600A39E" and row["change"] == "body"
                   and row["stock_il_count"] == row["patched_il_count"] == "166" for row in shrine) or not any(
            row["change"] == "added" and row["signature"] ==
            "XRL.Liquids.BaseLiquid XRL.World.Parts.Shrine/<>c__QudL10n::<DesecrateShrine>b__11_0(System.String)!0"
            and row["patched_il_count"] == "4" for row in shrine
        ):
            raise ValueError("The signed shrine method no longer matches the inspected menu and selector.")
        evidence["0600A39E"] = shrine_probe
    campfire = "0600BC6F"
    campfire_overload = "System.String XRL.World.Parts.Campfire::ProcessEffectDescription(System.String,XRL.World.GameObject,System.Boolean)"
    if not any(row["stock_token"] == campfire and row["kind"] == "call" and row["first"] == campfire_overload
               and row["stock_count"] == "0" and row["archive_count"] == "1" and row["archive_offsets"] == "0003"
               for row in changes):
        raise ValueError("The archived campfire entry no longer forwards to the inspected overload.")
    evidence[campfire] = "原两参数入口在归档中向新增重载传入 false，正常格式与旧占位符处理路径一致。"
    for token, marker, kind, anchor, size in (
        ("06005CB9", replacement_title_probe, "call", "QudL10nTitleGroup>::Remove(", 1),
        ("06005CBA", replacement_title_probe, "call", "QudL10nTitleGroup>::Clear(", 1),
        ("06005CCF", replacement_title_probe, "call", "::QudL10nCaptureTitles(", 1),
        ("06005CD2", description_clause_probe, "adjacent-literals", "QudL10n With Clause Gearbox", 1),
        ("0600596A", description_clause_probe, "call", "::RightPanelLiteralUnmarked(", 1),
        ("060052CE", movement_producer_probe, "call", "Dictionary`2<System.ValueTuple`2<System.String,System.String>,System.String>::.ctor(", 1),
        ("060052D5", movement_producer_probe, "call", "Dictionary`2<System.ValueTuple`2<System.String,System.String>,System.String>::Clear(", 1),
        ("060052D6", movement_producer_probe, "call", "::QudL10nAddCore(", 1),
        ("060062EC", movement_producer_probe, "call", "::QudL10nAddStock(", 6),
        ("06009EB4", movement_producer_probe, "call", "::QudL10nAddStock(", 1),
        ("0600C632", movement_producer_probe, "call", "::QudL10nAddStock(", 1),
        ("0600590E", "Shared faction ranks: direct lookup, native rank-term replacer and authored fallbacks.",
         "literal", "QudL10n.DialogueFaction.Rank.Barathrumites", 1),
        ("06005C49", "Dynamic quest completion: stock reward and village graphs, opening, speaker address, handoff and quest gates passed.",
         "call", "::RightPanelLiteral(", 6),
        ("060066F1", "Bey Lah clues: 72 original XML keys, 64 seeded investigations, physical inspection and hidden journal identities.",
         "call", "KithAndKinGameState/<>c__DisplayClass22_0__QudL10n::.ctor(", 1),
        ("06006ADE", "Pocket dimension archive: original climb lookup, unchanged zone property and authored fallback.",
         "literal", "Tzimtzlum WorldZoneFactory SpecialUpMessage", 1),
        ("0600668D", "Relic bestowal archive: original producer, reviewed plural noun draw and missing pool fallback.",
         "literal", "spice.nativeTemplateReview.elements", 1),
        ("06006C76", MUTABLE_SETTLEMENT_ARCHIVE_PROBE, "call",
         "::GetZoneBaseDisplayName(System.String,XRL.World.ZoneBlueprint,System.Boolean,System.Boolean)", 1),
        ("06006DC2", "Archived random golem effects: zero, singular, plural, authored text and inscription parity.",
         "adjacent-literals", "GameObjectGolemQuestRandomUnit Description", 2),
        ("06006DDF", "Archived relic unit: original dice maximum, three tier names and inscription parity.",
         "adjacent-literals", "GameObjectRelicUnit Description", 3),
        ("06006DF4", "Archived skill units: group, skill, power, unknown and empty names through the original descriptions.",
         "adjacent-literals", "GameObjectSkillUnit Description", 4),
        ("06006DA4", "Archived attribute units: all six size and stat combinations, inverse sign and raw fields.",
         "adjacent-literals", "GameObjectAttributeUnit Description", 6),
        ("06006DD2", "Archived mutation units: stock translated names, custom color, optional level and original unit identity.",
         "adjacent-literals", "GameObjectMutationUnit Description", 1),
        ("06006DE6", "Archived reputation units: signed amounts, original faction formatting and inscription parity.",
         "adjacent-literals", "GameObjectReputationUnit Description", 1),
        ("06006DF8", "Archived armor units: native tier ranges, ordinary and gigantic armor, count, inscription and RNG.",
         "adjacent-literals", "GameObjectTieredArmorUnit Description", 18),
        ("06006DA9", "Archived baetyl and secret units: native descriptions, singular amount, dice ranges and inscription.",
         "adjacent-literals", "GameObjectBaetylUnit Description", 2),
        ("06006DEF", "Archived baetyl and secret units: native descriptions, singular amount, dice ranges and inscription.",
         "adjacent-literals", "GameObjectSecretUnit Description", 1),
        ("06006DD8", "Archived part units: eight native effect descriptions, exact part configuration and authored fallbacks.",
         "call", "::_S(", 8),
        ("06006EDD", "Autowalk named obstacle: both original producer bindings, replacement direction, and stock interruption.",
         "call", "ConditionalWeakTable`2<System.String,System.Object>::.ctor(", 1),
        ("0600744D", "Coda mechanical golem archive: original producer, selected blueprint, raw name, tile and authored fallback.",
         "call", "::SetStringProperty(System.String,System.String,System.Boolean)", 3),
        ("06006FB4", "Saving throw description archive: exact native override, reviewed fallback, original key and cached value.",
         "call", "::StartReplace(System.String)", 1),
        ("06007A1F", "Archived skill requirements: original multi-attribute list, thresholds, colors and English separators.",
         "call", "LanguageLoader::get_ActiveLanguage(", 1),
        ("060076B1", "Archived golem material rules: all three stock generic forms, alternatives, indentation, nested markup and English parity.",
         "adjacent-literals", "QudL10n.TMP-G300-026-GOLEM-OR", 2),
        ("0600742F", "Archived Coda shrine name: original statue generation, saved display provenance, visuals and renamed fallback.",
         "literal", "QudL10nCodaShrineRaw", 1),
        ("06007A4F", "Recipes verified: 16 patterns, original names, tiles and colors, three random streams, and manual names.",
         "call", "::GetPresentedRecipeName(", 3),
        ("06007A4B", "Campfire recipe archive: native details consume the original effect description and keep the stored source.",
         "call", "::GetPresentedRecipeDescription(", 1),
        ("06007BF4", "Motorized tread cardinal description: original slot, matching manager, prefix, color and ordinal.",
         "call", "::QudGetDisplayDescription(", 1),
        ("06007BF5", "Motorized tread ordinal description: exact manager, original position, prefix and color.",
         "call", "::QudGetDisplayDescription(", 1),
        ("06007EA3", "Coda player archive: original non-ruined description, native translation and English fallback.",
         "adjacent-literals", "Chargen GameBoot Player Short Description", 1),
        ("06007E9B", "Ending displays: 21 stock credits, 20 summary fallbacks, score details, entombment, both confirmations, Brightsheol, exit and Coda faction verified.",
         "call", "EndGame/<RunCreditsAsync>d__48__QudL10n", 1),
        ("06007F06", "Bey Lah circumstances: 19 stock choices, saved and authored text, visibility, order and original journal selection.",
         "call", "::GetShortText(", 1),
        ("06007F23", "Bey Lah rumor archive: original three speaker routes, raw rumor identity, saved and authored display.",
         "call", "::PresentRightPanelClue(", 1),
        ("06007F14", "Bey Lah finale archive: native paired, equal and authored influences with original evidence.",
         "call", "::QudL10nInfluencePair(", 1),
        ("06007F03", "Archived accusation influences: original PrepareText slots, matching and mixed pairs, and custom/English fallback.",
         "call", "::QudL10nInfluencePair(", 1),
        ("06007F1D", "Archived motive choices: actual Awake, native observations, short display, hidden entries and preserved journal identity.",
         "call", "::GetShortText(", 1),
        ("06007FD8", "Archived hermit oath: original PrepareText default, explicit address and English fallback.",
         "adjacent-literals", "QudL10n Hermit Oath Default Address", 1),
        ("06008670", "Cooking fear initialization: native skill cache, both original tiers, tracking property and displayed skill.",
         "call", "IPartEntry::GetDisplayName(", 1),
        ("06008B6B", reviewed_effect_probe, "adjacent-literals", "Paralyzed Details", 2),
        ("06008894", composite_effect_probe, "adjacent-literals", "Enclosed Effect Details", 13),
        ("06008A7A", effect_dice_probe, "adjacent-literals", "LifeDrain Details", 1),
        ("06008B10", reviewed_effect_probe, "adjacent-literals", "Meditating Details", 1),
        ("06008BC4", effect_dice_probe, "adjacent-literals", "Poisoned Details", 1),
        ("06008BD4", "Named effect panels: prone support, visible and anonymous marks, restraint clauses and signed water movement passed.",
         "adjacent-literals", "Prone Details", 2),
        ("06007F20", "Bey Lah motive influence: four original words, native default, authored fallback and unchanged journal state.",
         "call", "::QudL10nInfluenceDisplay(", 1),
        ("06008320", "Bleeding effect details: both stock panels, four clause combinations and compound dice.",
         "adjacent-literals", "QudL10n.LOC-006830", 4),
        ("0600866E", "Cooking fear skill: both original descriptions, preview branches, custom names and stable cached identity.",
         "call", "IPartEntry::GetDisplayName(", 1),
        ("060088AC", composite_effect_probe, "adjacent-literals", "Engulfed Effect Details", 13),
        ("06008A8C", "Liquid covering details: unknown, single and three-liquid displays preserve the original volume and name order.",
         "adjacent-literals", "LiquidCovered Effect Details", 2),
        ("06008AA7", "Liquid stain details: unknown, single and three-liquid forms, native color, source and covering visibility.",
         "adjacent-literals", "LiquidStained Effect Details", 2),
        ("06008BB6", reviewed_effect_probe, "adjacent-literals", "PoisonGasPoison Details", 1),
        ("06008BD2", "Prone tags: two native forms, reference exclusion, constructor/status projection, and stale support cleanup.",
         "adjacent-literals", "Prone Effect Description", 2),
        ("06008C45", "Named effect panels: prone support, visible and anonymous marks, restraint clauses and signed water movement passed.",
         "adjacent-literals", "RifleMark Effect Details", 2),
        ("06008D05", armor_effect_probe, "adjacent-literals", "ShatterArmor Description", 1),
        ("06008D20", armor_effect_probe, "adjacent-literals", "ShatterMentalArmor Details", 1),
        ("06008D65", "Chair: twelve native failures, original sit and stand state, energy, named and unnamed tags and English fallback passed.",
         "adjacent-literals", "QudL10n.LOC-007682", 1),
        ("06008CE9", reviewed_effect_probe, "adjacent-literals", "Shaken Details", 1),
        ("06008D08", armor_effect_probe, "adjacent-literals", "ShatterArmor Details", 1),
        ("06008D38", armor_effect_probe, "adjacent-literals", "ShatteredArmor Details", 1),
        ("06008DAA", reviewed_effect_probe, "adjacent-literals", "SporeCloudPoison Details", 1),
        ("06008E07", reviewed_effect_probe, "adjacent-literals", "Stun Details", 2),
        ("06008E8A", reviewed_effect_probe, "adjacent-literals", "ITimeDilated Details", 1),
        ("06008B1D", reviewed_effect_probe, "adjacent-literals", "MobilityImpaired Details", 2),
        ("06008B7E", effect_dice_probe, "adjacent-literals", "PhasePoisoned Details", 1),
        ("06008C44", "Named effect panels: prone support, visible and anonymous marks, restraint clauses and signed water movement passed.",
         "adjacent-literals", "RifleMark Effect Description", 1),
        ("06008CF5", composite_effect_probe, "adjacent-literals", "Shamed Details", 3),
        ("06008D1E", armor_effect_probe, "adjacent-literals", "ShatterMentalArmor Description", 1),
        ("06008E89", reviewed_effect_probe, "adjacent-literals", "ITimeDilated Description", 1),
        ("06008EB5", reviewed_effect_probe, "adjacent-literals", "ToughnessDrained Details", 1),
        ("06008F00", "Named effect panels: prone support, visible and anonymous marks, restraint clauses and signed water movement passed.",
         "adjacent-literals", "Wading Details", 2),
        ("06008F88", reviewed_effect_probe, "adjacent-literals", "QudL10n.LOC-007149", 1),
        ("060090CB", "Coda wall inspection: six stored native patterns, captured words, English and authored fallbacks.",
         "call", "ValueTuple`3<System.String,System.String,System.Int32>::.ctor(", 6),
        ("06008ED8", "Regeneration and fear: original cure branches, effect removal order, visible names, and state details.",
         "literal", "QudL10n.UbernostrumSource", 1),
        ("06008F48", composite_effect_probe, "literal", "QudL10n.Character.GrantedMutation", 1),
        ("06008D5B", "Dynamic effect titles: original furniture, auras, power guards, nasal states and statistic labels reached the status panel, book, HUD and variables.",
         "adjacent-literals", "QudL10n.LOC-007682", 1),
        ("06008E44", "Named effect panels: prone support, visible and anonymous marks, restraint clauses and signed water movement passed.",
         "adjacent-literals", "Swimming Details", 2),
        ("06008EA9", reviewed_effect_probe, "adjacent-literals", "ToughnessBoosted Details", 1),
        ("06008EDF", composite_effect_probe, "adjacent-literals", "Unpiloted Details", 3),
        ("06008F65", "Psychic battle details: native symptom condition, canonical stats, Chinese template and both status panels.",
         "literal", "BloodyNose", 1),
        ("06009456", "Box landmark archive: original display method, stock blueprint binding, saved and authored names.",
         "call", "::QudL10nLandmarkName(", 1),
        ("06009451", "Joppa landmarks: five configured widgets, shrine, owner ID/blueprint, both wishes and original signpost dialogue.",
         "call", "::QudL10nLandmarkName(", 1),
        ("0600968D", markov_archive_probe, "call", "::QudL10nLoadFromFile(", 1),
        ("06009692", markov_archive_probe, "call", "::SealExcerpt(", 1),
        ("0600982A", cherub_archive_probe, "literal", "QudL10nCherubRaw", 2),
        ("0600982C", cherub_archive_probe, "literal", "QudL10nCherubRaw", 11),
        ("0600980D", "Configured combat notices: stock gas deduplication, cocoon threshold, trauma plate branches and equipment popups.",
         "call", "BlowAwayGas/QudL10nGasEntry>::.ctor(", 1),
        ("060099B1", part_archive_probe, "call", "SoupSludge/QudL10nSludgeRecipe>::.ctor(", 1),
        ("06009C06", part_archive_probe, "call", "::QudL10nMinerLabel(", 1),
        ("06009C4A", part_archive_probe, "adjacent-literals", "QudL10n.LOC-008522", 1),
        ("06009CE6", part_archive_probe, "adjacent-literals", "QudL10n.Character.AbilityName.CommandRunOver", 1),
        ("06009690", "Markov manual pages: original paragraph acceptance, page margins, title and English fallback.",
         "call", "::AddManual(", 1),
        ("06009825", "Influence refusal archive: original type and default branches, subject expansion and missing fallback.",
         "call", "::NativeReviewDisplay(", 2),
        ("06009912", "Galvanized archive: all original rust rules, visible descriptions and unowned cache.",
         "adjacent-literals", "QudL10n.LOC-008160", 3),
        ("06009C1A", "Nephal chord archive: original source color, authored name, rule continuation and English header.",
         "adjacent-literals", "QudL10n.LOC-007762", 1),
        ("060099BD", "Sludge display-name event: canonical species matching on explicit bases, authored names, no color and sort guards.",
         "call", "::QudL10nSetSludgeBase(", 2),
        ("06009C0E", "Agolgot chord rules: native arm counts, localized behavior name, existing builder and raw fallback.",
         "adjacent-literals", "QudL10n.LOC-008513", 1),
        ("06009CC3", movement_producer_probe, "call", "::QudL10nAddStock(", 1),
        ("06009EE4", movement_producer_probe, "call", "::QudL10nAddStock(", 1),
        ("06009DE1", active_part_archive_probe, "adjacent-literals", "Active Part Status Name BiodynamicPowerPlant", 1),
        ("06009F3E", active_part_archive_probe, "adjacent-literals", "Active Part Status Name TeleportationSystem", 1),
        ("0600A2B6", cooldown_urn_probe, "call", "QudMarkovUrnRecipe::Display(", 1),
        ("0600A2B8", "Eater urn variables: displayed memorial name, unchanged stored name, faction binding and English fallback.",
         "call", "NameStyle::PresentPlaceName(", 1),
        ("0600A2B9", "Eater urn generation: original short sentence, memorial name, formatted display and unchanged random draws.",
         "call", "::QudMarkovWithVariables(", 2),
        ("0600A369", cooldown_urn_probe, "adjacent-literals", "Active Part Status Name ReclamationSystems", 1),
        ("0600AC5A", cooldown_urn_probe, "call", "LanguageLoader::get_ActiveLanguage(", 3),
        ("06009CDF", "Run Over stats: original ability creation and refresh, both translated saves and native damage range.",
         "call", "::QudL10nSetAttributeSave(", 2),
        ("06009F80", active_part_archive_probe, "adjacent-literals", "Active Part Status Name PrecisionForceLathe", 1),
        ("0600A367", "Generated objects: six stock miner variants, four statue forms, one terrain reveal and eleven native figurines.",
         "adjacent-literals", "QudL10n.LOC-011581", 2),
        ("0600A388", device_inspection_archive_probe, "literal", "QudL10n.LOC-007837", 6),
        ("0600A6F1", device_inspection_archive_probe, "literal", "QudL10n.ItemEquipment.Banner", 2),
        ("0600AD65", "Summoning curio: original preview cache, inspection rule, target caption and completion template verified.",
         "call", "::QudL10nCurioText(", 2),
        ("0600ADB6", equipment_command_archive_probe, "call", "LanguageLoader::get_ActiveLanguage(", 1),
        ("0600B57D", equipment_details_archive_probe, "adjacent-literals", "ModTransmute", 1),
        ("0600B9E6", equipment_command_archive_probe, "adjacent-literals", "QudL10n.LOC-008940", 2),
        ("0600C1C5", equipment_command_archive_probe, "adjacent-literals", "QudL10n.LOC-008140", 1),
        ("0600A35E", epitaph_archive_probe, "call", "::QudL10nSavedRebekahTombstone(", 1),
        ("0600A372", epitaph_archive_probe, "call", "::QudL10nPresentRecomingPlaque(", 1),
        ("0600A3CD", epitaph_archive_probe, "call", "::QudL10nSavedTombstone(", 1),
        ("0600AC62", "Energy cost rules: native powered lists, explicit injector scope, raw codes, ranges and authored fallback.",
         "call", "::NativeReviewDisplay(", 1),
        ("0600AEC3", "Tonic description: the exact stock warning, custom and empty rules, original data and English fallback.",
         "adjacent-literals", "QudL10n.LOC-007948", 1),
        ("0600B5D6", equipment_details_archive_probe, "call", "::RightPanelLiteralUnmarked(", 1),
        ("0600B916", "Power readout archive: original five rows, four transmission families, quantities, units and visibility.",
         "adjacent-literals", "QudL10n.LOC-008082", 5),
        ("0600B43A", "Painted archive: generated sultan name, original color, authored picture and English fallback.",
         "call", "NameStyle::PresentPlaceName(", 1),
        ("0600C022", epitaph_archive_probe, "call", "::QudL10nHistoricTempleInscription(", 1),
        ("0600C369", "Skill name setter archive: three original diagnostic reads keep the canonical skill identity.",
         "call", "::get_QudRawSkillDisplayName(", 3),
        ("0600C3D0", "Conk: original direction, two failures, headless target, single and multiple heads, confirmation, visibility and combat order.",
         "call", "::QudL10nConkLocation(", 1),
        ("0600C643", movement_producer_probe, "call", "::QudL10nAddStock(", 1),
        ("0600C869", mutation_archive_probe, "call", "::QudL10nInfluenceFailure(", 1),
        ("0600CC0B", mutation_archive_probe, "adjacent-literals", "QudL10n.LOC-007380", 1),
        ("0600D08E", "Naming and loadouts: rename menus, refusal, journal, title grants, missing equipment and management passed.",
         "call", "::NativeZhCardinalDescription(", 1),
        ("0600D0A8", calendar_archive_probe, "call", "::DisplayDate(", 1),
        ("0600D0A9", calendar_archive_probe, "literal", "afterMonth", 1),
        ("0600BBA9", "Light refraction rules: native guaranteed and percentage cases, each stock verb, default and authored fallback.",
         "adjacent-literals", "QudL10n.LOC-007258", 4),
        ("0600C2D0", "Golem construction: original chassis display, gel rule and inscription, armament ID, completion and mound intro verified.",
         "call", "::QudL10nGolemCompletion(", 1),
        ("0600C368", "Skill instance display name: standalone original entries, typed replacements, canonical name and underscore fallback.",
         "call", "IPartEntry::GetDisplayName(", 1),
        ("0600C622", movement_producer_probe, "call", "::QudL10nAddStock(", 1),
        ("0600C6E4", "Mutation rank archive: native external source identity, live chord name, unchanged tracker and English fallback.",
         "call", "GetPart<XRL.World.Parts.AgolgotChord>", 1),
        ("06009661", "Coda village tattoos: raw saved story and village identity, native localized display, markup and English fallback.",
         "call", "::QudL10nCodaDescriptions(", 1),
        ("0600D0AD", native_address_archive_probe, "literal", "zh-CN", 1),
        ("0600D0CA", description_pronoun_archive_probe, "call", "::NativeZhDescriptionPronoun(", 1),
        ("0600D0D0", native_address_archive_probe, "call", "::op_Equality(", 5),
        ("0600D0D4", description_pronoun_archive_probe, "call", "::get_Plural(", 1),
        ("0600D105", native_address_archive_probe, "call", "::TargetName(", 1),
        ("0600C773", "Gigantism inspection archive: original suppression, localized size and English pronoun.",
         "adjacent-literals", "QudL10n.LOC-008142", 1),
        ("0600CBEC", "Multihorns equipment archive: original naming slot, four forms, raw sort key and authored names.",
         "literal", "QudL10nMultiHornsRaw", 1),
        ("0600D08D", "Body-part noun archive: native named slot, capitalization, authored and untagged fallback.",
         "call", "::NativeZhPartName(", 1),
        ("0600D0AB", "End time archive: original score template uses the active language's long-time format.",
         "literal", "zh-CN", 1),
        ("0600D0C9", description_pronoun_archive_probe, "call", "::NativeZhDescriptionPronoun(", 1),
        ("0600D0CE", description_pronoun_archive_probe, "literal", "reviewZhDescription", 1),
        ("0600C8CE", movement_producer_probe, "call", "::QudL10nAddStock(", 1),
        ("0600D08C", "Ordinal body part variable: duplicated limb position, color, and reviewed, untagged and authored rendering.",
         "call", "::NativeZhOrdinalName(", 1),
        ("0600D097", "Combat display: missing limbs, severed inspection and eight picker labels.",
         "call", "::NativeZhCountableName(", 1),
        ("0600D0AA", "End date archive: original score template uses the active language's long-date format.",
         "literal", "zh-CN", 1),
        ("0600D0C4", "Faction addresses: native rank title, Mopango default, formal and authored fallback, stored identity and English plurality.",
         "call", "::GetDisplayRank(", 1),
        ("0600D0CB", description_pronoun_archive_probe, "call", "::NativeZhDescriptionPronoun(", 1),
        ("0600D0D2", "Sibling address archive: native terms, plurality, capitalization and authored address.",
         "literal", "同胞", 4),
        ("0600D0F6", "Apparent species archive: real species variable, reviewed species and authored fallback.",
         "call", "::NativeReviewDisplay(", 1),
        ("0600D11E", "Possessive item archive: regular, self and proper objects, original colors and English fallback.",
         "call", "::TargetName(", 1),
        ("0600D12C", "String direction archive: relative fragment, ifAny suppression and English fallback.",
         "call", "::NativeReviewLocation(", 1),
        ("0600D13D", "Simple greeting archive: original random choice from the fresh stock dialogue pool.",
         "call", "::QudL10nSavedGreeting(", 1),
        ("0600D160", "Blueprint name archive: original name variable, reviewed blueprint identity, color and fallback.",
         "call", "::NativeReviewItemName(", 2),
        ("0600D129", "Follower damage interrupt: actual seen and heard injury routes, direction, threat indicator, silence and HP.",
         "call", "::NativeReviewLocation(", 2),
        ("0600D12F", native_description_direction_probe, "call", "::NativeReviewLocation(", 1),
        ("0600D13F", native_description_direction_probe, "call", "::NativeReviewDescription(", 1),
        ("0600D161", native_description_direction_probe, "literal", "reviewZh", 1),
        ("0600D16E", native_markov_parameters_probe, "call", "NativeReviewMarkovLine::Speech(", 1),
        ("0600D175", native_markov_parameters_probe, "call", "NativeReviewMarkovLine::Short(", 1),
        ("0600D0D1", "Offspring address archive: six stock terms and plurals, both capitalizations, unchanged provider and authored fallback.",
         "call", "::op_Equality(", 6),
        ("0600D0F4", "Species archive: native village merchant greeting, tagged species projection, untagged and authored fallback.",
         "call", "::NativeReviewDisplay(", 1),
        ("0600D110", "Target name variable: active generic name path keeps the native player-reference gate.",
         "call", "::get_Plural(", 1),
        ("0600D12A", relative_direction_archive_probe, "call", "::NativeReviewLocation(", 1),
        ("0600D132", relative_direction_archive_probe, "literal", "reviewZhSource", 1),
        ("0600D154", "Descriptive categories: original creature and shield lookups consume the indexed category nouns and classifiers.",
         "call", "::op_Equality(", 11),
        ("0600D16D", "Markov dream paragraph archive: original generation and draws, complete reviewed paragraph and color.",
         "call", "NativeReviewMarkovLine::Speech(", 1),
        ("0600D174", "Markov tattoo archive: original fragment selection, reviewed titles and English fallback.",
         "call", "NativeReviewMarkovLine::Tattoo(", 1),
        ("0600D179", "Short command keys archive: exact native binding boundary, unbound and unavailable sentinels, and stock fallback.",
         "call", "::FormatCommandKey(", 1),
        ("0600D1A5", cure_liquids_archive_probe, "call", "::RenderCureLiquid(", 1),
        ("0600D1A8", cure_liquids_archive_probe, "call", "::RenderCureLiquid(", 1),
        ("0600D1AE", "Village-zero name archive: native dialogue state, color wrapper, unchanged raw name and English.",
         "call", "::QudL10nPresentZoneText(", 1),
        ("0600D208", "Ascending range archive: native reviewed interval, negative and identical bounds, original separators and English.",
         "literal", "ascending", 1),
        ("0600D259", "Mural person archive: native last-ditch wording, proper name, possessive and original English.",
         "call", "TextBuilder::Rebase(", 1),
        ("0600D25F", "Angry text archive: reviewed spice pool, original sentence draws and English fallback.",
         "literal", "spice.nativeTemplateReview.textFilters.angry.!random", 1),
        ("0600D262", "Aquatic voice archive: reviewed sound pool, original insertion draws and English fallback.",
         "call", "PostProcessors/<>c__DisplayClass116_0__QudL10n::.ctor(", 1),
        ("0600D268", "Markov dream paragraph archive: original generation and draws, complete reviewed paragraph and color.",
         "call", "::ReviewZhMarkov(", 1),
        ("0600D2A7", "Village adjective archive: native tagged root, suffix draw and untouched English.",
         "literal", "reviewZh", 1),
        ("0600D347", "Help and controls: 12 stock topics, custom title, keyboard/gamepad index, original keymap cancellation, and conversation bindings.",
         "call", "<RestoreDefaults>d__72__QudL10n", 1),
        ("0600D558", "Modern skill requirements archive: native prerequisite ID, both availability colors, reviewed name and English.",
         "call", "LanguageLoader::get_ActiveLanguage(", 1),
        ("0600D741", "Starting location tile archive: original title sink reads the names validated by the native embark loader.",
         "call", "::get_QudL10nDisplayName(", 1),
        ("060004C4", "Leaderboards: classic sites, dynamic titles, original modern menus and detail popup, records and English fallback verified.",
         "call", "::QudL10nSavedDetails(", 1),
        ("06000D3E", "Symbols keyboard archive: original letters control, scoped accessibility label and stock fallback.",
         "adjacent-literals", "QudL10n.SystemUI.Accessibility", 1),
        ("06002581", MAP_EDITOR_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.DebugTools.MapEditor", 2),
        ("060025AB", "Map editor archived dialogs: five original confirmation, notification and input captions.",
         "adjacent-literals", "QudL10n.DebugTools.MapEditor", 1),
        ("060025B2", "Map editor archived dialogs: five original confirmation, notification and input captions.",
         "adjacent-literals", "QudL10n.DebugTools.MapEditor", 1),
        ("060025B9", "Map editor archived dialogs: five original confirmation, notification and input captions.",
         "adjacent-literals", "QudL10n.DebugTools.MapEditor", 1),
        ("060025BC", "Map editor archived dialogs: five original confirmation, notification and input captions.",
         "adjacent-literals", "QudL10n.DebugTools.MapEditor", 2),
        ("060026DC", "Village speech: all apothecary draws, warden and tinker greetings, crier and robot colors, six fixed journal stories and raw identity passed.",
         "call", "::QudL10nVillageBody(", 1),
        ("060028F7", "Ability lifecycle: gained and silent registration, cooldown and disabled branches, modern display, 21 warnings and two self-target prompts passed.",
         "call", "ActivatedAbilityEntry::QudL10nAbility", 2),
        ("0600299E", "Help and controls: 12 stock topics, custom title, keyboard/gamepad index, original keymap cancellation, and conversation bindings.",
         "call", "::QudL10nUnboundShortcut(", 2),
        ("06002B10", "Modern attributes: sixteen stock row labels, special values, two pane sizes, base help and psychic glimmer.",
         "literal", "QudL10n.Character.Attribute.Help.", 1),
        ("06002C2D", "Quest and journal display: pin and row locations, player names, category keys and missing journal sources.",
         "call", "Quest::RightPanelQuestGiver", 2),
        ("06002CAB", "Modern tinkering categories archive: two original schematic sites, count, expansion and native fallback.",
         "call", "::get_QudL10nSchematicName(", 3),
        ("06003A80", "Population and blueprint tools: original reports, errors, progress, two clipboard copies, and loading callbacks.",
         "call", "::QudL10nBlueprintTableStatus(", 1),
        ("06003C61", "Drink messages: 24 original XML outputs, Workshop aliases, mixed order and deduplication, cloning and amphibious drinking.",
         "literal", "QudL10n.RightPanelLog.DrinkMessage", 2),
        ("06003C8B", "Ranged ability stat archive: increase, decrease, equal and custom named stat using original values.",
         "call", "::QudL10nStatChange(", 2),
        ("06003EA1", "Character creation: original embark loader, 17 changed options, five inherited types, four selector paths, saved identities and summary displays passed.",
         "literal", "QudL10n.Character.ChargenDisplay", 1),
        ("06003F2A", "Mutation summary archive: native fallback label, stable selection, variant and count.",
         "call", "MutationEntry::GetDisplayName(", 1),
        ("0600464D", "Inventory blueprint action archive: three original cooking and three deactivation rows, commands, color and authored fallback.",
         "call", "::QudL10nActionDisplay(", 1),
        ("060058FA", "Shared faction ranks: direct lookup, native rank-term replacer and authored fallbacks.",
         "call", "Faction::GetDisplayRank(", 1),
        ("06005C4C", "Dynamic quest items: named delivery and reward name routes, one or multiple entries, counts and markup.",
         "literal", "QudL10n.ItemEquipment.GeneratedName.Blueprint.", 1),
        ("06006298", "Interaction guards: original flight, phase, holder and four influence templates with custom and NPC fallback.",
         "call", "::QudL10nInfluenceFailure(", 1),
        ("06006362", "Item pickers: both location exits, original category and weight layout, and modern sort choices verified.",
         "literal", "QudL10n.ItemEquipment.PickerLocation", 5),
        ("060065C9", "Quest XML labels: 28 titles and 84 steps rendered through the original quest log.",
         "call", "::RightPanelQuestTitle(", 1),
        ("060069B2", "Navigation and lost: original point labels and failure gates, recovery popups, NPC adjective, and directions XP.",
         "adjacent-literals", "QudL10n.LOC-006733", 3),
        ("0600D5AC", "Archived Markov page renderer: resolved text, edited and native lines, original margins and English fallback.",
         "call", "QudMarkovBookBody::IsView(", 1),
        ("060012D4", MAP_EDITOR_ARCHIVE_PROBE, "call", "::QudL10nStockButton(", 7),
        ("0600259A", MAP_EDITOR_ARCHIVE_PROBE, "call", "::QudL10nMapEditorCaption(", 24),
        ("0600D28B", "Historical entity pronouns: native raw and reviewed variables, four grammatical roles, empty entity and unchanged snapshot and RNG.",
         "literal", "reflexivePronoun", 2),
        ("0600D4E3", "Standalone journal tabs: stock filter keys, seven translated captions, dynamic history terms, and observation reveal.",
         "call", "::Slice(System.Int32,System.Int32)", 1),
        ("0600D5BA", "Loading: cache-independent labels, original progress buffer, nested save status, missing save and original language option.",
         "call", "::LoadTask(System.String,System.String,System.Action,System.Boolean)", 1),
        ("060004AA", "Tutorial, look and mod notices: original shortcut fallbacks, ten look cues, four dependency states and update gates.",
         "call", "::QudL10nModHeading(", 1),
        ("06006E08", "Golem cloning aggregate archive: original effect choices and inscriptions, exact HP reduction, duplicate and authored fallback.",
         "adjacent-literals", "QudL10n.TMP-G300-007-CLONING-AGGREGATE", 1),
        ("06007028", "Regional creatures: native seed draws, names, colors and assembled descriptions in all region pools.",
         "call", "::PickRegionText(", 4),
        ("06007417", "Village books and inscriptions: stock volumes and collections, read order, both tattoo closures and all look styles passed.",
         "call", "::QudL10nVillageStory(", 1),
        ("0600749E", "Village books and inscriptions: stock volumes and collections, read order, both tattoo closures and all look styles passed.",
         "call", "::QudL10nVillageStory(", 1),
        ("06007A54", "Recipes verified: 16 patterns, original names, tiles and colors, three random streams, and manual names.",
         "call", "CookingRecipe::GenerateRecipeName(System.Collections.Generic.List`1<System.String>,System.Collections.Generic.List`1<System.String>,System.String,System.String&)", 1),
        ("06007F78", "Pilgrim dialogue: three stock pools, 12 lines, original random draws, and both insertion paths.",
         "literal", "QudL10n.DialogueFaction.Pilgrim", 1),
        ("06008010", "Ritual build schematic archive: native sample, reviewed blueprint name, authored plural and cleanup.",
         "literal", "QudL10n.ItemEquipment.GeneratedName.Blueprint.", 1),
        ("060090BF", "Short description archive: direct, full, and crafting displays use the same exact resource without rewriting source.",
         "call", "::NativeReviewDescription(", 3),
        ("0600931A", "Equipment inspection: seven armor rules, fourteen signed bonus lines, shield rule, five sentient attitudes, optional preferences and sort names.",
         "adjacent-literals", "QudL10n.LOC-008168", 2),
        ("060025AC", "Map editor archived captions: exit confirmation, load notice, property pair and region owner.",
         "adjacent-literals", "QudL10n.DebugTools.MapEditor", 1),
        ("060025B4", "Map editor archived captions: exit confirmation, load notice, property pair and region owner.",
         "adjacent-literals", "QudL10n.DebugTools.MapEditor", 1),
        ("060025BA", "Map editor archived captions: exit confirmation, load notice, property pair and region owner.",
         "adjacent-literals", "QudL10n.DebugTools.MapEditor", 1),
        ("060025BF", "Map editor archived captions: exit confirmation, load notice, property pair and region owner.",
         "adjacent-literals", "QudL10n.DebugTools.MapEditor", 1),
        ("060027A8", "Archived journal finishing: original mural and gospel writes, colored authorship, primary mark and English fallback.",
         "call", "::FinishRightPanelHistory(", 2),
        ("06002916", "Retirement, achievements, and Workshop labels: original token and retry, menu ID, preserved mod ID, and nine stock toolkit labels.",
         "call", "::QudL10nNavigationLabel(", 1),
        ("060029C2", "Leaderboards: classic sites, dynamic titles, original modern menus and detail popup, records and English fallback verified.",
         "call", "::QudL10nLeaderboardTitle(", 1),
        ("06002AE6", "Modern attributes: sixteen stock row labels, special values, two pane sizes, base help and psychic glimmer.",
         "call", "::QudL10nAttributeLabel(", 1),
        ("06002C3D", "Quest and journal display: pin and row locations, player names, category keys and missing journal sources.",
         "call", "::RightPanelQuestGiverLocation(", 1),
        ("06003BB7", "Drink messages: 24 original XML outputs, Workshop aliases, mixed order and deduplication, cloning and amphibious drinking.",
         "literal", "QudL10n.RightPanelLog.Narrative.AltAdjectiveWhenPurityBelow.Alt", 1),
        ("06000D3D", "Number keyboard archive: original letters switch, scoped translation and unchanged stock caption.",
         "adjacent-literals", "QudL10n.SystemUI.Accessibility", 1),
        ("06002141", "Reviewed spice fallback: six original scopes, retained terrain translation and unchanged selection draws.",
         "literal", "nativeTemplateReview", 3),
        ("0600259E", MAP_EDITOR_ARCHIVE_PROBE, "call", "::QudL10nMapEditorCaption(", 2),
        ("060025B1", "Map editor inputs: original save mask, map ID and integer property prompts with unchanged dialog arguments.",
         "adjacent-literals", "QudL10n.DebugTools.MapEditor", 1),
        ("060025B8", "Map editor inputs: original save mask, map ID and integer property prompts with unchanged dialog arguments.",
         "adjacent-literals", "QudL10n.DebugTools.MapEditor", 1),
        ("060025BB", "Map editor inputs: original save mask, map ID and integer property prompts with unchanged dialog arguments.",
         "adjacent-literals", "QudL10n.DebugTools.MapEditor", 1),
        ("060096BA", "Equipment displays: training descriptions and read guard, transmutation thresholds, mutation snapshots, graft descriptions and injector loadout passed.",
         "adjacent-literals", "QudL10n.ItemEquipment.TrainingBook", 2),
        ("060097CC", "Psyche rewards: 36 stock events with repeat dispatch, three history outlets, original random choices, and unmodified reward order.",
         "call", "::RememberCombatPsycheDeath(", 2),
        ("06009B77", "Faction roles and reputation: native membership, leader color, companion and pariah titles, adjectives and four relations.",
         "call", "::PresentDialogueRole(", 2),
        ("06009DD4", "Inspect additions: 77 implant behavior descriptions, seven body slots, effect ordering, gender and eight historic decorations.",
         "call", "::QudL10nSlotKeyForDisplay(", 1),
        ("06009EF2", "Equipment displays: training descriptions and read guard, transmutation thresholds, mutation snapshots, graft descriptions and injector loadout passed.",
         "adjacent-literals", "QudL10n.LOC-008475", 2),
        ("0600A027", "Power: five attached device sites, seven status variants, eight default and twenty configured switch cases, observer visibility, four access checks and powered-off display/sort.",
         "call", "::QudL10nFailureMessage(", 1),
        ("06003C89", "Archived single stat change: positive and negative values, original color and English, and cleaned bindings.",
         "call", "::QudL10nStatChange(", 2),
        ("06003C8E", "Archived fixed cooldown reason: original calculation and color, embedded mark removed only in Chinese.",
         "adjacent-literals", "QudL10n.Character.AbilityCooldown", 3),
        ("06003EDB", "Legacy pronoun and gender displays: both original selectors, 43 strings, stock and custom choices, optional grammar flags and summary builder behavior.",
         "literal", "QudL10n.Character.GenderName", 1),
        ("0600510A", "Archived companion list: original authored labels, priority and Chinese separator without an added mark.",
         "call", "::QudL10nBuildStatus(", 1),
        ("0600590B", "Factions: native classic keyboard/controller, modern row and sort labels, dream warning, history-backed names and language cache.",
         "call", "::GetPresentedDisplayName(", 1),
        ("0600A0BC", "Cherub and mechanical displays: eleven castes, sixfold generation, two description generators, robotics, and ordered adjectives.",
         "literal", "QudL10n.ItemEquipment.SizeAdjective", 1),
        ("0600A303", "Travel and implants: stock gates, projector and socket ownership, transit refusals, flight cancellation and both Prowl reasons.",
         "adjacent-literals", "QudL10n.ItemEquipment.DeviceFeedback", 1),
        ("0600A56A", "Active-part status archive: inherited blueprint scope, authored fallback and original solar failure without source changes.",
         "call", "::QudL10nConfiguredStatusName(", 1),
        ("0600A8B3", "Receiver and charge sap: stock satellite causes, device rules, drained charge, grouped names, and log gates.",
         "literal", "QudL10n.ItemEquipment.Device.SavedRules.FollowersGetTeleport", 1),
        ("0600ABEE", "Portable recoilers: fresh cache, stock place, player naming, suffix, sort key and held name passed.",
         "call", "::QudL10nPresentItemRecoilerLocation(", 1),
        ("060028DD", "Ability category rows: twelve stock categories, custom fallback, original collapse state and stable IDs.",
         "call", "::QudCategoryDisplay(", 1),
        ("0600291E", "Achievements: all 150 rows, both notifications, original IDs and unknown-ID fallback.",
         "call", "AchievementInfo::QudL10nDisplay", 2),
        ("06002A01", "Menu labels: classic mouse targets, native hold buttons, both mod-menu bindings, side categories, and modern keybinding rows.",
         "literal", "QudL10n.SystemUI.CommandCategory", 2),
        ("06002B0D", "Composite status panels: containment branches, sprint skills, both tonic genotypes, shame, vehicle, mutation grants and cooking fallbacks passed.",
         "call", "::QudL10nUsesEngulfedDetails(", 1),
        ("06002BE7", "Historic journal: original Roman identity, three ordinals, three fixed villages, missing names and original reveals.",
         "call", "::PresentHistoricName(", 1),
        ("0600AE2B", "Receiver and charge sap: stock satellite causes, device rules, drained charge, grouped names, and log gates.",
         "literal", "QudL10n.ItemEquipment.Device.SavedRules.Toolbox", 1),
        ("0600B118", "Missile picker: every bound fragment, both UI modes, five stock menu selections, cancellation, round counts, and ten invalid targeting paths.",
         "adjacent-literals", "QudL10n.CombatDamage.Targeting", 1),
        ("0600B363", "Equipment names: original default and cached cybernetics and jewel text, colors, order, and description reset.",
         "literal", " sequence|jewel-encrusted}}", 1),
        ("0600B827", "Charge and transmission: 42 cached status labels, six stock tag events and sort keys, and sixteen behavior descriptions.",
         "call", "::QudL10nChargeNameTag(", 1),
        ("0600B8BE", "Charge and transmission: 42 cached status labels, six stock tag events and sort keys, and sixteen behavior descriptions.",
         "call", "::QudL10nChargeNameTag(", 1),
        ("0600B9D5", "Power: five attached device sites, seven status variants, eight default and twenty configured switch cases, observer visibility, four access checks and powered-off display/sort.",
         "literal", "QudL10n.ItemEquipment.Device.PowerSwitch", 1),
        ("0600BD64", "Equipment inspection: seven armor rules, fourteen signed bonus lines, shield rule, five sentient attitudes, optional preferences and sort names.",
         "adjacent-literals", "QudL10n.LOC-008130", 6),
        ("0600BEA2", "Epitaphs: original inspection paths, death mark, crypt castes and seeded dedication passed.",
         "call", "::PresentPlaceName(", 1),
        ("0600D088", "Ability and status: original name replacer, all exact ability resources, field guards, dynamic bindings, modern panels and legacy effects book passed.",
         "call", "::QudL10nAbilityName(", 1),
        ("0600D0B9", "Factions: native classic keyboard/controller, modern row and sort labels, dream warning, history-backed names and language cache.",
         "call", "::GetPresentedDisplayName(", 1),
        ("0600D0C0", "Factions: native classic keyboard/controller, modern row and sort labels, dream warning, history-backed names and language cache.",
         "call", "::GetPresentedDisplayName(", 1),
        ("0600D1E3", "Shrine liquids: missing-liquid popup with one to three colored names, order, cancel, choice and one-dram consumption.",
         "call", "LanguageLoader::get_ActiveLanguage(", 1),
        ("0600D290", "Statistic name archive: exact blueprint name variable, original display field and authored fallback.",
         "literal", "QudL10n.Character.StatisticTemplate.", 1),
        ("0600D465", "Cybernetics terminals: both interfaces, service and learning pages, three install rejections, stock slot and upgrade state, status reports, footer and paging.",
         "adjacent-literals", "QudL10n.Character.Cybernetics", 2),
        ("0600D4E2", "Standalone journal tabs: stock filter keys, seven translated captions, dynamic history terms, and observation reveal.",
         "adjacent-literals", "QudL10n Journal Dynamic Ruler Tab", 1),
        ("0600D569", "Factions: native classic keyboard/controller, modern row and sort labels, dream warning, history-backed names and language cache.",
         "call", "::GetPresentedDisplayName(", 1),
        ("0600FD12", "Debug tools: touch bindings and parameters, geometry labels, stock wish rows, wish failures, and ending states.",
         "literal", "QudL10n.DebugTools.DeferredDisplay.WishOptions", 1),
        ("06002C9E", "Modern tinkering categories archive: two original schematic sites, count, expansion and native fallback.",
         "call", "::get_QudL10nSchematicName(", 1),
        ("06002E4D", "Locations verified: original name and RNG, ",
         "call", "::QudL10nHudZoneName(", 1),
        ("06003C00", "Drink messages: 24 original XML outputs, Workshop aliases, mixed order and deduplication, cloning and amphibious drinking.",
         "literal", "QudL10n.RightPanelLog.DrinkMessage", 1),
        ("06003C8A", "Ability percent changes: native modifier order and value, both signs, optional reason and zero.",
         "call", "::QudL10nStatChange(", 2),
        ("06003C8F", "Ability cooldown: fixed and ranged values, percentage and linear reasons, minimum and native willpower branches passed.",
         "adjacent-literals", "QudL10n.Character.AbilityCooldown", 5),
        ("06003EDC", "Character creation: original embark loader, 17 changed options, five inherited types, four selector paths, saved identities and summary displays passed.",
         "literal", "QudL10n.Character.PronounChoice", 1),
        ("06002A06", "Loading: cache-independent labels, original progress buffer, nested save status, missing save and original language option.",
         "adjacent-literals", "QudL10n.SystemUI.MainMenu", 1),
        ("060037A5", "Ongoing action archive: native base action label and English fallback.",
         "call", "::RightPanelOngoingActionLabel(", 1),
        ("06003C51", "Sun slag chronicle archive: actual drink argument builder retains deferred terrain, player and landmark.",
         "call", "::RightPanelSunslagGospel(", 1),
        ("06004498", "Annal chariot and guild: 2,624 original events with fate, profession and location receipts.",
         "adjacent-literals", "QudL10n.RightPanelLog.ChronicleDisplay", 3),
        ("060044EC", "Annal ritual: 792 original events and native fixed spice field reads.",
         "adjacent-literals", "QudL10n.RightPanelLog.ChronicleDisplay", 2),
        ("0600621E", "Hostile spots: four stock sensors, both visibility and notification modes, threat colors, and inactive silence.",
         "literal", "QudL10n.CombatDamage.HostileSpot", 1),
        ("06006F08", "Autoexplore dispatch: original blocked, cyclic and stalled FindAutoexploreStep exits.",
         "call", "AutoexploreGuard::DoSanityCheck(XRL.World.Cell,XRL.World.Zone,", 1),
        ("06007D84", "Journey interactions: stock literals and template bindings, original choice tags, inactive terminal and display-only names.",
         "adjacent-literals", "QudL10n.DialogueFaction.Actions", 1),
        ("060089CD", "Status notices: 3 stock autoexplore exits, 17 effect states and original visibility rules verified.",
         "literal", "QudL10n.RightPanelLog.HookedMovement", 1),
        ("06008CDC", "Shade oil stat archive: original effect collection, unchanged duration, and native rendered value.",
         "call", "::QudL10nSetDisplay(", 1),
        ("06008E17", "Fixed effect panels: ",
         "adjacent-literals", "QudL10n.Character.CustomEffectDetails", 3),
        ("06005CD7", "Archived single-fragment names: exact published blueprint labels, original colors, sort and custom fallback.",
         "call", "::QudL10nDisplayNameKey(", 2),
        ("0600630B", "Item interactions: cell menu, equip failure and unequip, both ammunition branches, four recoiler failures and five rules passed.",
         "call", "::QudL10nAutoEquipFailure(", 1),
        ("060064B1", "Wish reports: original numerical and pool reports, anatomy, worship, grammar fields, and follower frames.",
         "adjacent-literals", "QudL10n.RightPanelLog.Wish.Report", 22),
        ("0600660A", "Naming and loadouts: rename menus, refusal, journal, title grants, missing equipment and management passed.",
         "call", "::get_QudL10nEquipmentName(", 3),
        ("06006ADA", "Zone names and terrain notes: original articles, stratum, custom names, ordered notes and language changes.",
         "call", "::QudL10nNamedZoneDisplay(", 1),
        ("06006EFE", "Charge and transmission: 42 cached status labels, six stock tag events and sort keys, and sixteen behavior descriptions.",
         "call", "::QudL10nChargeLabel(", 7),
        ("060051AD", "Archived world generation: five stock producers, seven adjective variants, raw identity, RNG, and final display order.",
         "call", "::QudL10nCodaDisplayOutput(", 1),
        ("06005968", "Factions: native classic keyboard/controller, modern row and sort labels, dream warning, history-backed names and language cache.",
         "call", "LanguageLoader::get_ActiveLanguage(", 1),
        ("06005CD9", "Multiple item name fragments: standalone scoped base, original adjective and outer tag, colors, sort and no-return paths.",
         "call", "::QudL10nDisplayNameKey(", 1),
        ("0600630F", "Item interactions: cell menu, equip failure and unequip, both ammunition branches, four recoiler failures and five rules passed.",
         "adjacent-literals", "QudL10n.ItemEquipment.Ammunition", 2),
        ("06006532", "Wish reports: original numerical and pool reports, anatomy, worship, grammar fields, and follower frames.",
         "adjacent-literals", "QudL10n.RightPanelLog.Wish.Report", 22),
        ("06009165", "Water and cleaning: ten original routes with registered liquids, stains, empty-type fallback, hydration, vomit and channel receipts.",
         "adjacent-literals", "QudL10n.RightPanelLog.Cleaning", 3),
        ("0600925F", "Explosion deaths: 11 stock player paths, two companion channels and unchanged stored causes.",
         "call", "::QudL10nExplosionJournal(", 13),
        ("060097AB", "Conversation failures: stock physical, mental and no-conversation routes, custom reasons, and single/dual pronoun exchange passed.",
         "adjacent-literals", "QudL10n.DialogueFaction.ConversationFailure", 2),
        ("06009B2E", "Faction gossip: 27 stories and 26 anonymous actors rendered through the original generators and matched RNG draws.",
         "call", "GameObject::get_DisplayNameOnlyStripped(", 2),
        ("06009F23", "Ability collector archive: raw value, boolean and numeric overwrites, and clear keep the current display.",
         "call", "::QudL10nSetDisplay(", 1),
        ("0600A3FA", "Gas dissipation archive: original player producer, stored cause, popup and dated death record.",
         "literal", "5bfc643462272be2", 1),
        ("0600A7D3", "Stock equipment menus: actual action XML, original wire and vehicle dispatch, two authored labels and custom fallback.",
         "adjacent-literals", "QudL10n.ItemEquipment.StockDeviceAction", 1),
        ("0600AD64", "Summoning curio: original preview cache, inspection rule, target caption and completion template verified.",
         "call", "::QudL10nCurioText(", 1),
        ("0600AF25", "Reviewed damage causes: nine legacy producers, three message shapes, source names, and native swallowing damage passed.",
         "literal", "right-panel-elemental", 1),
        ("0600B7FF", "Device failures: stock capacitor, clockwork, flywheel and both reactor descriptions reach the existing death display.",
         "literal", "device-failure", 1),
        ("0600B8D2", "Device failures: stock capacitor, clockwork, flywheel and both reactor descriptions reach the existing death display.",
         "literal", "device-failure", 1),
        ("0600BE21", "Creature notices: consume, both step results, nest spawn and collapse, explores and fetch, pet, chat, pickup and four temperatures verified.",
         "literal", "QudL10n.RightPanelLog.ZoneTemperature", 1),
        ("0600BF3A", "Creature notices: consume, both step results, nest spawn and collapse, explores and fetch, pet, chat, pickup and four temperatures verified.",
         "literal", "QudL10n.RightPanelLog.ZoneTemperature", 1),
        ("0600C4A8", "Berate cooldown archive: original modifier, authored trait binding and English fallback.",
         "adjacent-literals", "QudL10n.Character.AbilityStatChange", 1),
        ("0600C596", "Ability collector archive: raw value, boolean and numeric overwrites, and clear keep the current display.",
         "call", "::QudL10nSetDisplay(", 2),
        ("0600CC05", "Ability collector archive: raw value, boolean and numeric overwrites, and clear keep the current display.",
         "call", "::QudL10nSetDisplay(", 1),
        ("060070AD", "Archived site introduction paths: original road and river IDs, reviewed labels and native quest gates.",
         "call", "::QudL10nPathKindDisplay(", 1),
        ("06007418", "Village books and inscriptions: stock volumes and collections, read order, both tattoo closures and all look styles passed.",
         "call", "IBaseJournalEntry::GetShortText(", 1),
        ("0600749F", "Village books and inscriptions: stock volumes and collections, read order, both tattoo closures and all look styles passed.",
         "literal", "QudL10nCodaBookRaw", 1),
        ("06007E36", "Archived prepared greetings: full native pool identity, four selected robot emotes and unchanged draw order.",
         "call", "::QudL10nSavedGreeting(", 1),
        ("06007F9B", "Water ritual: native opening, journal, both faction summaries, four price tags, refusal routes, recipe text, and reward bindings passed.",
         "adjacent-literals", "QudL10n.DialogueFaction.WaterRitual", 1),
        ("0600CEFC", "Two-Headed reasons: original singular, plural and companion logs, named effect colors, and both unspecified-state fallbacks.",
         "adjacent-literals", "QudL10n.RightPanelLog.TwoHeaded", 1),
        ("0600D440", "Cybernetics terminals: both interfaces, service and learning pages, three install rejections, stock slot and upgrade state, status reports, footer and paging.",
         "literal", "QudL10n.Character.Cybernetics", 5),
        ("0600D44D", "Cybernetics terminals: both interfaces, service and learning pages, three install rejections, stock slot and upgrade state, status reports, footer and paging.",
         "literal", "QudL10n.Character.Cybernetics", 6),
        ("0600D457", "Cybernetics terminals: both interfaces, service and learning pages, three install rejections, stock slot and upgrade state, status reports, footer and paging.",
         "adjacent-literals", "QudL10n.Character.Cybernetics", 6),
        ("0600D484", "Grit Gate terminals: modern and classic pages, stock option IDs, scan, alarm, three power modes, colored levels and both remote failures.",
         "adjacent-literals", "QudL10n.DialogueFaction.Terminal", 6),
        ("06006C71", "Zone names and terrain notes: original articles, stratum, custom names, ordered notes and language changes.",
         "call", "::FormatZoneDisplayName(", 1),
        ("06006FA2", "Adjusted display: original property order, default, copied overclock, touchkept, and golem motivation.",
         "literal", "QudL10n.Character.PropertyAdjustment.", 1),
        ("06007416", "Village speech: all apothecary draws, warden and tinker greetings, crier and robot colors, six fixed journal stories and raw identity passed.",
         "call", "::QudL10nVillageStory(", 2),
        ("0600749D", "Coda village tattoos: raw saved story and village identity, native localized display, markup and English fallback.",
         "adjacent-literals", "QudL10n.LOC-011023", 2),
        ("0600758B", "Reclamation retreat archive: native indented text, author fallback, cancellation and forced bypass.",
         "call", "::QudL10nLeavingText(", 1),
        ("0600D1E7", "Inspect additions: 77 implant behavior descriptions, seven body slots, effect ordering, gender and eight historic decorations.",
         "literal", "reviewZhSlots", 1),
        ("0600D257", "Annal births: 1,584 original birth and foundling events, with paired draw and display receipts.",
         "literal", "^一位著名的[^，。]+(?=完成了)", 1),
        ("0600D25E", "Lallated voice archive: native configured filter and inline noise, same spice and noise draws, source text and English fallback.",
         "literal", "=spice:nativeTemplateReview.textFilters.lallated.!random=", 1),
        ("0600D26E", "Eater urn generation: original short sentence, memorial name, formatted display and unchanged random draws.",
         "call", "QudMarkovUrnTrace::Record(", 1),
        ("0600D2B0", "Saving throw description archive: exact native override, reviewed fallback, original key and cached value.",
         "literal", "reviewZh", 1),
        ("0600D490", "Grit Gate terminals: modern and classic pages, stock option IDs, scan, alarm, three power modes, colored levels and both remote failures.",
         "adjacent-literals", "QudL10n.DialogueFaction.Terminal", 1),
        ("0600D17B", key_number_archive_probe, "call", "::FormatCommandKey(", 1),
        ("0600D1A6", key_number_archive_probe, "call", "::RenderCureLiquid(", 1),
        ("0600D1A9", key_number_archive_probe, "call", "::RenderCureLiquid(", 1),
        ("0600D1E2", "Water and cleaning: ten original routes with registered liquids, stains, empty-type fallback, hydration, vomit and channel receipts.",
         "call", "::TargetName(", 1),
        ("0600D20B", key_number_archive_probe, "literal", "reviewZhQuills", 1),
        ("0600D25D", graffiti_archive_probe, "call", "::ApplyDamage(", 1),
        ("0600D162", "Possessive blueprint name archive: both native capitalizations, reviewed identity, preserved color and original authored grammar.",
         "call", "::NativeReviewItemName(", 2),
        ("0600D173", "Cookbook titles: 192 original Markov titles, 144 focal books, all decorations and random streams.",
         "call", "::DisplayTitle(", 1),
        ("0600D176", graffiti_archive_probe, "call", "NativeReviewMarkovLine::Short(", 1),
        ("0600D18E", "Glotrot dialogue voice: both original first sounds, identical cosmetic draws, native text replacement and English fallback.",
         "call", "LanguageLoader::get_ActiveLanguage(", 1),
        ("0600D1A7", "Glotrot third cure ingredient: native GR3 book variable, uncolored liquid, saved ID, absent and authored fallback.",
         "call", "::RenderCureLiquid(", 1),
        ("0600D1AC", "Eskhind road direction: native Neelahind dialogue, four displayed compass points, unchanged saved value and fallback.",
         "call", "::GetExpandedDirection(", 4),
        ("06007445", "Coda mayor archive: native profane greeting and raw fallback, signature dish and unchanged selections.",
         "call", "::QudL10nProfaneDisplay(", 1),
        ("06004471", HISTORIC_NAME_ARCHIVE_PROBE, "call", "::RememberRightPanelRegionName(", 19),
        ("060044BD", HISTORIC_NAME_ARCHIVE_PROBE, "call", "::RememberComposedPlaceName(", 1),
        ("06006D14", MUTABLE_SETTLEMENT_ARCHIVE_PROBE, "call", "::RememberComposedPlaceName(", 2),
        ("06006D24", REPLICA_ARCHIVE_PROBE, "literal", "QudL10n.RightPanel.MissingHistoricName.", 1),
        ("06006D25", REPLICA_ARCHIVE_PROBE, "literal", "QudL10n.RightPanel.MissingHistoricName.", 1),
        ("06006F1E", MOVEMENT_ROUTE_ARCHIVE_PROBE, "call", "::QudL10nFireTarget(", 2),
        ("0600CC82", MOVEMENT_ROUTE_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.LOC-006024", 4),
        ("06004547", RUN_SEGMENT_ARCHIVE_PROBE, "call", "::RightPanelAutowalkCause(", 1),
        ("06008C32", REBUKE_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.LOC-002282", 3),
        ("06007571", SETTLEMENT_SHRINE_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.LOC-001546", 3),
        ("0600A3A9", SETTLEMENT_SHRINE_ARCHIVE_PROBE, "literal", "QudL10nSultanShrineHistoryID", 1),
        ("0600BFE6", PLAYER_MURAL_ARCHIVE_PROBE, "call", "::QudL10nPresentedVisitMural(", 1),
        ("06008BEF", PROSELYTIZED_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.LOC-002257", 3),
        ("06009276", FORCED_COLLISION_ARCHIVE_PROBE, "literal", "QudL10n.RightPanelLog.OverlandBlockMessage", 1),
        ("060099A0", REWARD_MENU_PROBE, "adjacent-literals", "SixDayZealot Declamation", 5),
        ("0600A5DB", INVENTORY_DROP_ERROR_PROBE, "adjacent-literals", "Inventory CommandEquipObject Error", 1),
        ("0600A392", CRYPT_CONFIRMATION_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.LOC-003478", 1),
        ("0600BD30", INTERACTION_GUARDS_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.LOC-014739", 1),
        ("0600C4AC", BERATE_RANGE_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.LOC-014746", 1),
        ("0600D4ED", NAMED_LOCATION_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.QuestJournal.Journal", 10),
        ("06000531", HISTORY_TEST_ARCHIVE_PROBE, "call", "HistoryTestView/<OnCommand>d__2__QudL10n", 1),
        ("060005B0", WORKSHOP_SUBMISSION_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.DebugTools.WorkshopUploader", 2),
        ("06000E59", AUDIO_DIAGNOSTICS_ARCHIVE_PROBE, "call", "SoundManager/<_PlaySound>d__44__QudL10n", 1),
        ("060012D7", MAP_EDITOR_ARCHIVE_PROBE, "call", "MessageDialog/<>c__DisplayClass20_0__QudL10n", 1),
        ("060005AE", WORKSHOP_CREATION_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.DebugTools.WorkshopUploader", 9),
        ("06000E58", AUDIO_DIAGNOSTICS_ARCHIVE_PROBE, "call", "SoundManager/<SetChannelTrack>d__43__QudL10n", 1),
        ("06000E63", AUDIO_DIAGNOSTICS_ARCHIVE_PROBE, "call", "SoundManager/<>c__DisplayClass54_0__QudL10n", 1),
        ("060003A1", LEADERBOARD_ARCHIVE_PROBE, "call", "LanguageLoader::get_ActiveLanguage(", 3),
        ("06000CE4", SPEECH_ACCESSIBILITY_ARCHIVE_PROBE, "call", "::TryRightPanel(", 1),
        ("0600B1FD", DISGUISE_ARCHIVE_PROBE, "call", "::QudL10nDisguiseTargetName(", 1),
        ("0600D563", DISGUISE_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.Character.Skills", 1),
        ("060099B5", SLUDGE_NAME_ARCHIVE_PROBE, "call", "::QudL10nCaptureRole(", 1),
        ("060005AD", WORKSHOP_CREATION_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.DebugTools.WorkshopUploader", 3),
        ("06002110", HISTORY_VOCABULARY_ARCHIVE_PROBE, "call", "::FinishRightPanelHistory(", 1),
        ("0600270B", HISTORY_VOCABULARY_ARCHIVE_PROBE, "call", "::FinishRightPanelHistory(", 1),
        ("06002133", HISTORY_VOCABULARY_ARCHIVE_PROBE, "call", "System.IO.File::Exists(", 1),
        ("0600276C", HISTORY_VOCABULARY_ARCHIVE_PROBE, "call", "HistoryAPI/<>c__DisplayClass9_0__QudL10n", 1),
        ("060028EB", ABILITY_LIFECYCLE_ARCHIVE_PROBE, "call", "<BeforeShow>g__getHotkeyChar|1", 1),
        ("060029C7", LEADERBOARD_ARCHIVE_PROBE, "call", "HighScoresScreen/<SelectedInfo>d__61__QudL10n", 1),
        ("060029FA", MODERN_REBIND_ARCHIVE_PROBE, "call", "KeybindsScreen/<HandleRebindAsync>d__61__QudL10n", 1),
        ("0600298F", ENDING_SUMMARY_ARCHIVE_PROBE, "call", "GameSummaryScreen/<_ShowGameSummary>d__20__QudL10n", 1),
        ("060029EB", MODERN_KEYBIND_ARCHIVE_PROBE, "call", "KeybindsScreen/<HandleMenuOption>d__46__QudL10n", 1),
        ("060029FE", MODERN_KEYBIND_ARCHIVE_PROBE, "call", "KeybindsScreen/<ConfirmDynamicConflictBind>d__65__QudL10n", 1),
        ("06000E5B", AUDIO_DIAGNOSTICS_ARCHIVE_PROBE, "call", "SoundManager/<_PlayWorldSound>d__46__QudL10n", 1),
        ("060027A1", VILLAGE_GOSPEL_ARCHIVE_PROBE, "call", "System.String::LastIndexOf(", 1),
        ("0600210E", HISTORIC_EVENT_SETTER_PROBE, "call", "::FinishRightPanelHistory(", 1),
        ("06002144", HISTORY_VOCABULARY_ARCHIVE_PROBE, "call", "HistoricStringExpander/<>c__DisplayClass21_0__QudL10n", 1),
        ("060028FC", ABILITY_KEY_CONFLICT_PROBE, "call", "AbilityManagerScreen/<HandleRebindAsync>d__58__QudL10n", 1),
        ("060029CB", LEADERBOARD_ARCHIVE_PROBE, "call", "HighScoresScreen/<HandleDelete>d__65__QudL10n", 1),
        ("06002B81", INVENTORY_OPTIONS_ARCHIVE_PROBE, "call", "InventoryAndEquipmentStatusScreen/<HandleShowOptions>d__84__QudL10n", 1),
        ("06002A8C", INVENTORY_LABEL_ARCHIVE_PROBE, "call", "::QudL10nInventoryCategory(", 1),
        ("06002B92", INVENTORY_LABEL_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.SystemUI.FrameworkMenuSort", 1),
        ("06002BF5", ARCHIVE_CHAVVAH_PROBE, "call", "JournalStatusScreen/<HandleRename>d__69__QudL10n", 1),
        ("06002BF6", ARCHIVE_CHAVVAH_PROBE, "call", "JournalStatusScreen/<HandleDelete>d__70__QudL10n", 1),
        ("06002BF8", ARCHIVE_CHAVVAH_PROBE, "call", "JournalStatusScreen/<HandleAccept>d__72__QudL10n", 1),
        ("06002BF9", ARCHIVE_CHAVVAH_PROBE, "call", "JournalStatusScreen/<HandleContext>d__73__QudL10n", 1),
        ("06002CC5", INVENTORY_LABEL_ARCHIVE_PROBE, "call", "TinkeringStatusScreen/<HandleSelectItem>d__44__QudL10n", 1),
        ("060029FD", MODERN_STATIC_CONFLICT_PROBE, "call", "KeybindsScreen/<ConfirmConflictBind>d__64__QudL10n", 1),
        ("06002BF7", JOURNAL_SORT_ARCHIVE_PROBE, "call", "JournalStatusScreen/<HandleSort>d__71__QudL10n", 1),
        ("06002A4C", OPTION_ROW_ARCHIVE_PROBE, "call", "LanguageLoader::get_ActiveLanguage(", 2),
        ("06002A9B", ITEM_PICKER_ARCHIVE_PROBE, "call", "PickGameObjectScreen/<showScreen>d__48__QudL10n", 1),
        ("06002BDB", ARCHIVE_CHAVVAH_PROBE, "call", "JournalLineData/<>c__DisplayClass14_0__QudL10n", 1),
        ("06002BF0", ARCHIVE_CHAVVAH_PROBE, "call", "JournalStatusScreen/<>c__DisplayClass64_0__QudL10n", 1),
        ("06002DD9", LOADING_ARCHIVE_PROBE, "call", "LoadingStatusWindow/<SetLoadingTextAsync>d__6__QudL10n", 1),
        ("06003675", HISTORY_VOCABULARY_ARCHIVE_PROBE, "call", "DataManager::NativeReviewXmlPath(", 1),
        ("06003739", LOADING_ARCHIVE_PROBE, "call", "XRLGame/<RestoreBackup>d__186__QudL10n", 1),
        ("06003740", LOADING_ARCHIVE_PROBE, "call", "XRLGame/<SaveCopy>d__193__QudL10n", 1),
        ("060035DB", LANDMARK_DIRECTIONS_ARCHIVE_PROBE, "literal", "QudL10n Markov Isner landmark", 1),
        ("06003C7A", ABILITY_COLLECTOR_ARCHIVE_PROBE, "call", "Dictionary`2<System.String,System.ValueTuple`3<System.String,System.String,System.Boolean>>::Clear(", 1),
        ("06003C7D", ABILITY_COLLECTOR_ARCHIVE_PROBE, "call", "StatCollector::Set(System.String,System.String,System.Boolean,System.Int32)", 1),
        ("06003C7E", ABILITY_COLLECTOR_ARCHIVE_PROBE, "call", "StatCollector::Set(System.String,System.String,System.Boolean,System.Int32)", 1),
        ("0600368A", HISTORY_VOCABULARY_ARCHIVE_PROBE, "literal", "sebastianwei_qudcn", 1),
        ("0600373F", LOADING_ARCHIVE_PROBE, "call", "XRLGame/<CacheCopy>d__192__QudL10n", 1),
        ("06002C5A", MODERN_SKILL_STAT_ARCHIVE_PROBE, "call", "<ShowScreen>g__ShowStat", 6),
        ("06002DE9", MOD_MENU_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.SystemUI.ModMenu", 1),
        ("06003684", HISTORY_VOCABULARY_ARCHIVE_PROBE, "call", "DataManager/<>c__DisplayClass40_0__QudL10n", 1),
        ("0600373A", LOADING_ARCHIVE_PROBE, "call", "XRLGame/<LoadGame>d__187__QudL10n", 1),
        ("06003743", LOADING_ARCHIVE_PROBE, "call", "::RightPanelLiteral(", 1),
        ("06003FA6", CHARGEN_ARCHIVE_PROBE, "call", "::get_QudL10nDisplayName(", 1),
        ("06003FE5", MUTATION_MENU_ARCHIVE_PROBE, "call", "QudMutationsModuleWindow/<SelectVariant>d__30__QudL10n", 1),
        ("06004421", ALTERNATIVE_LIST_ARCHIVE_PROBE, "call", "LanguageLoader::get_ActiveLanguage(", 1),
        ("060044F9", CODA_WORSHIP_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.LOC-010914", 1),
        ("0600742B", CODA_WORSHIP_ARCHIVE_PROBE, "call", "CodaWorships::QudL10nProfaneDisplay(", 1),
        ("0600431B", PROSAIC_ZONE_ARCHIVE_PROBE, "literal", "一处无名之地", 1),
        ("0600443B", ARTICLE_ARCHIVE_PROBE, "call", "::NativeReviewArticlePrefix(", 1),
        ("060044F5", VILLAGE_FOUNDER_ARCHIVE_PROBE, "call", "NameStyle::PresentPlaceName(", 1),
        ("06005CB0", VILLAGE_SACRED_NAME_ARCHIVE_PROBE, "literal", "spice.nativeTemplateReview.commonPhrases.sacred.!random", 1),
        ("06003C7C", SUNDER_ABILITY_RANGE_ARCHIVE_PROBE, "call", "Dictionary`2<System.String,System.ValueTuple`3<System.String,System.String,System.Boolean>>::Remove(", 1),
        ("06003FB0", CHARGEN_ARCHIVE_PROBE, "call", "QudCustomizeCharacterModuleWindow/<OnChooseGenderAsync>d__9__QudL10n", 1),
        ("06003FB1", CHARGEN_ARCHIVE_PROBE, "call", "QudCustomizeCharacterModuleWindow/<OnChoosePronounSetAsync>d__10__QudL10n", 1),
        ("0600458F", LEADERBOARD_ARCHIVE_PROBE, "call", "XRLCore/<>c__DisplayClass143_0__QudL10n", 1),
        ("060062FB", INITIAL_DEATH_JOURNAL_PROBE, "call", "::QudL10nDie(", 1),
        ("0600C339", DECAPITATION_ARCHIVE_PROBE, "call", "::QudL10nDieTargeted(", 1),
        ("06007FA0", WATER_RITUAL_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.LOC-001691", 3),
        ("060005B5", WORKSHOP_CREATION_ARCHIVE_PROBE,
         "adjacent-literals", "QudL10n.DebugTools.WorkshopUploader", 2),
        ("06000CB6", "Debug tools: touch bindings and parameters, geometry labels, stock wish rows, wish failures, and ending states.",
         "adjacent-literals", "QudL10n.DebugTools.Touch", 3),
        ("06000E1D", "Diagnostics: performance counters, stock reports, reachable map labels, error captions, and native wish prompts.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000083", 1),
        ("06000E49", AUDIO_DIAGNOSTICS_ARCHIVE_PROBE,
         "adjacent-literals", "QudL10n.RightPanelLog.AudioDiagnostics", 2),
        ("06002588", MAP_EDITOR_ARCHIVE_PROBE,
         "adjacent-literals", "QudL10n.DebugTools.MapEditor", 1),
        ("060026B9", "Standalone journal tabs: stock filter keys, seven translated captions, dynamic history terms, and observation reveal.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-011414", 1),
        ("060026DB", "Historic journal: original Roman identity, three ordinals, three fixed villages, missing names and original reveals.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-011418", 1),
        ("06002A09", "Food and setup: 89 blueprint flavors, three stock meals, two food failures, five category cases, menu language/build labels, and both quest route terms.",
         "literal", "QudL10n.SystemUI.MainMenu", 2),
        ("06002B0A", "Modern attributes: sixteen stock row labels, special values, two pane sizes, base help and psychic glimmer.",
         "adjacent-literals", "QudL10n.Character.Status", 1),
        ("060076D3", "Finished golem and disguise: stock material names, mark and colors; picker ordering, stored IDs, clauses and English fallback verified.",
         "call", "::QudL10nComponentName(", 2),
        ("06007F68", "Conversation handoffs: both directions, stock and authored failure, transfer rollback, remove refusal, stacked names and original quest flags verified.",
         "call", "::TryRightPanel(", 1),
        ("06007FC5", WATER_RITUAL_ARCHIVE_PROBE,
         "literal", "QudL10n.LOC-010932", 1),
        ("06008A69", "Combat notices: stock damage amounts and visibility, trap cause/collision text, latch ownership and illness routes.",
         "literal", "LatchedOnto Effect Details", 3),
        ("06008E27", "Drain and submersion: stock link captions, audible ally interruption, two resistance perspectives, and submerged denial gates.",
         "call", "::RightPanelSubmergedDenial(", 1),
        ("0600910D", "Liquid surfaces: native zero through three components, mixed-language terms, colors, reference and sort gates.",
         "call", "::QudL10nStoredStainName(", 1),
        ("06008827", "Classic ability controls and status badges, 65 native effect templates, branch values and formatting passed.",
         "call", "::QudL10nDisguiseAppearance(", 1),
        ("06009109", "Liquid surfaces: native zero through three components, mixed-language terms, colors, reference and sort gates.",
         "call", "::QudL10nStoredSmearName(", 1),
        ("06009394", "Zone names and terrain notes: original articles, stratum, custom names, ordered notes and language changes.",
         "call", "::GetPresentedLocationName(", 1),
        ("0600968F", "Cookbook titles: 192 original Markov titles, 144 focal books, all decorations and random streams.",
         "call", "::NativeReviewGenerateTitle(", 1),
        ("06009449", "Landmark owners: original observer, player second person, NPC reflexive and third-party possessive.",
         "call", "::RenderRightPanelLandmark(", 1),
        ("06009691", "Markov books: stock item name, excerpt popup and full pages; cache, special clues, RNG and fallback.",
         "call", "QudMarkovBookBody::Paragraph(", 2),
        ("060097A4", "Tomb pilgrims: native name and conversation insertion, chosen cognomen, color, sort and RNG.",
         "call", "::QudL10nTombGreeting(", 1),
        ("06009B21", "Faction roles and reputation: native membership, leader color, companion and pariah titles, adjectives and four relations.",
         "call", "::AppendRelatedFactionLine(", 1),
        ("06009EC5", "Holographic visage: original option order, none, cancel RNG, visible and hidden NPCs, colored names and inspection reputation.",
         "adjacent-literals", "QudL10n.LOC-007786", 1),
        ("0600982B", "Cherub and mechanical displays: eleven castes, sixfold generation, two description generators, robotics, and ordered adjectives.",
         "call", "LanguageLoader::get_ActiveLanguage(", 1),
        ("06009B8A", "Archived item ability name editor: current item, stored fallback, original ability and English.",
         "call", "::QudL10nDisplayedAbilityName(", 1),
        ("06009EAD", "Equipment names: original default and cached cybernetics and jewel text, colors, order, and description reset.",
         "call", "::NativeReviewDisplay(", 1),
        ("06009F38", "Portable recoilers: fresh cache, stock place, player naming, suffix, sort key and held name passed.",
         "adjacent-literals", "QudL10n.LOC-011391", 2),
        ("0600A05F", "Archived cryptic adjectives: cultist scope, ordinary scope and original sort key.",
         "literal", "QudL10n.WorldExploration.Feedback", 1),
        ("060096C9", "Archived village book bodies: linked notes, native preface, authored text, read order and stored English.",
         "call", "::QudL10nVillageBookBody(", 1),
        ("0600A08D", "Archived honorifics: unordered and ordered display, original visibility and sorting, authored fallback.",
         "call", "::PresentDialogueRole(", 2),
        ("06009FF8", "Dynamic implants: 54 schematic cases, skill software, 13 native attributes in two modes, social power, four stasis branches and original event order.",
         "literal", "QudL10n.ItemEquipment.CyberneticRules", 1),
        ("0600A068", "Faction roles and reputation: native membership, leader color, companion and pariah titles, adjectives and four relations.",
         "literal", "QudL10n.DialogueFaction.Titles.FactionAdjective", 2),
        ("0600A0B9", "Golem rule inspection: eleven archived lines, original rule wrapper, authored line, and English parity.",
         "call", "::QudL10nPresentGolemRules(", 1),
        ("0600A0D0", "Village commentary: native candidate loop, bindings, repeat gate, and ordered and unordered title rendering.",
         "call", "::QudL10nSetTitleDisplay(", 2),
        ("0600A253", "Chat inspection directions: original sequence and single line, full-width brackets, color and English parity.",
         "call", "::AppendRightPanelChatDescription(", 1),
        ("0600A304", "Travel and implants: stock gates, projector and socket ownership, transit refusals, flight cancellation and both Prowl reasons.",
         "adjacent-literals", "QudL10n.ItemEquipment.DeviceFeedback", 1),
        ("0600A3BA", "Ring gates: four order words, generated roots, imported Chinese forms, sorting and authored fallback.",
         "call", "::QudL10nNamedRingGate(", 1),
        ("0600AA2D", "Receiver and charge sap: stock satellite causes, device rules, drained charge, grouped names, and log gates.",
         "literal", "QudL10n.ItemEquipment.Device.SavedRules.IntPropertyChanger", 1),
        ("0600ADC3", "Receiver and charge sap: stock satellite causes, device rules, drained charge, grouped names, and log gates.",
         "literal", "QudL10n.ItemEquipment.Device.SavedRules.TemperatureAdjuster", 1),
        ("0600AF95", "Receiver and charge sap: stock satellite causes, device rules, drained charge, grouped names, and log gates.",
         "literal", "QudL10n.ItemEquipment.Device.SavedRules.SapChargeOnHit", 1),
        ("0600B20F", "Finished golem and disguise: stock material names, mark and colors; picker ordering, stored IDs, clauses and English fallback verified.",
         "call", "::QudL10nDisguiseDisplayAppearance(", 1),
        ("0600A992", "Receiver and charge sap: stock satellite causes, device rules, drained charge, grouped names, and log gates.",
         "literal", "QudL10n.ItemEquipment.Device.SavedRules.GreaseBoots", 1),
        ("0600AC2F", "Portable recoilers: fresh cache, stock place, player naming, suffix, sort key and held name passed.",
         "call", "::QudL10nPresentItemRecoilerLocation(", 1),
        ("0600AF50", "Receiver and charge sap: stock satellite causes, device rules, drained charge, grouped names, and log gates.",
         "literal", "QudL10n.ItemEquipment.Device.SavedRules.LatchesOn", 1),
        ("0600B1FB", "Finished golem and disguise: stock material names, mark and colors; picker ordering, stored IDs, clauses and English fallback verified.",
         "call", "::QudL10nDisguiseDisplayAppearance(", 1),
        ("0600B7CE", "Robot inspection: stock unpowered, switched-off, non-functional and hidden deactivation rules.",
         "adjacent-literals", "QudL10n.LOC-008074", 3),
        ("0600B867", "Charge and transmission: 42 cached status labels, six stock tag events and sort keys, and sixteen behavior descriptions.",
         "call", "::QudL10nChargeNameTag(", 1),
        ("0600BC80", "Prepared ingredients: 65 stock effects, duplicate suppression, localized tags, servings and stack counts.",
         "call", "::QudL10nDescriptionForDisplay(", 1),
        ("0600BDAE", "Shaft: original voluntary prompt and forced bypass, direct short fall binding and three configured output samples.",
         "call", "::QudL10nJumpPrompt(", 1),
        ("0600C6D9", "MultiHorns titles: all four stored names, base-name requests, custom and other mutation names.",
         "call", "::QudL10nMutationTitle(", 1),
        ("0600D0C2", "Second hostile faction: original reputation ranking, visibility, both title tokens and stored name.",
         "call", "::GetPresentedDisplayName(", 1),
        ("0600B800", "Charge and transmission: 42 cached status labels, six stock tag events and sort keys, and sixteen behavior descriptions.",
         "call", "::QudL10nChargeNameTag(", 1),
        ("0600B94E", "Charge and transmission: 42 cached status labels, six stock tag events and sort keys, and sixteen behavior descriptions.",
         "call", "::QudL10nReadoutAssembly(", 1),
        ("0600C2B9", "Debug tools: touch bindings and parameters, geometry labels, stock wish rows, wish failures, and ending states.",
         "call", "::get_modInfo(", 1),
        ("0600C6DA", "Mutation variant menus: nine translated and ten inherited variant displays, acceptance, rejection, cancel, chargen summary and custom labels passed.",
         "call", "::QudL10nVariantMenuName(", 2),
        ("0600D0BC", "Colored faction names: native variable, article, color and stored identity.",
         "call", "::GetPresentedDisplayName(", 1),
        ("0600D190", "Confusion names: native object and text paths, reviewed coral fallback, both intensities, cached identity, color and RNG verified.",
         "literal", "reviewZh", 1),
        ("0600D291", "Statistic title archive: native blueprint title variable and authored fallback.",
         "literal", "QudL10n.Character.StatisticTemplate.", 1),
        ("0600D4DE", "Item pickers: both location exits, original category and weight layout, and modern sort choices verified.",
         "adjacent-literals", "QudL10n.ItemEquipment.Weight", 1),
        ("0600D575", "Classic character sheet: 33 display families, exact header and gender binds, resistance colors and four original attribute purchase branches.",
         "adjacent-literals", "QudL10n.Character.Sheet", 1),
        ("0600279D", "Quest narrative: 114 stock and language-pack fields, three journal outputs, original random draws and rumor finalization.",
         "call", "::TryRightPanel(", 1),
        ("06003802", "Ending displays: 21 stock credits, 20 summary fallbacks, score details, entombment, both confirmations, Brightsheol, exit and Coda faction verified.",
         "call", "::RememberRightPanelFinalDeath(", 1),
        ("0600B83D", "Charge and transmission: 42 cached status labels, six stock tag events and sort keys, and sixteen behavior descriptions.",
         "call", "::QudL10nChargeNameTag(", 1),
        ("0600B97E", "Charge and transmission: 42 cached status labels, six stock tag events and sort keys, and sixteen behavior descriptions.",
         "call", "::QudL10nChargeNameTag(", 1),
        ("0600BD69", "Equipment inspection: seven armor rules, fourteen signed bonus lines, shield rule, five sentient attitudes, optional preferences and sort names.",
         "literal", "QudL10n.ItemEquipment.Sentient", 1),
        ("0600C2CE", "Golem construction: original chassis display, gel rule and inscription, armament ID, completion and mound intro verified.",
         "literal", "QudL10n.QuestJournal.GolemMound", 1),
        ("0600D0BE", "Factions: native classic keyboard/controller, modern row and sort labels, dream warning, history-backed names and language cache.",
         "call", "::GetPresentedDisplayName(", 1),
        ("0600D27B", "Quest XML labels: 28 titles and 84 steps rendered through the original quest log.",
         "call", "::RightPanelQuestStepName(", 1),
        ("0600D54C", "Quest XML labels: 28 titles and 84 steps rendered through the original quest log.",
         "call", "::RightPanelQuestStepText(", 1),
        ("0600D471", "Grit Gate terminals: modern and classic pages, stock option IDs, scan, alarm, three power modes, colored levels and both remote failures.",
         "call", "::QudL10nPowerAvailable(", 2),
        ("06002132", LOADING_ARCHIVE_PROBE,
         "adjacent-literals", "QudL10n.WorldExploration.Loading", 1),
        ("060042CB", "Inspection wounds: seven stock creature and mechanical readouts, health thresholds, colors and silent fallback.",
         "adjacent-literals", "QudL10n.SystemUI.InspectionWounds", 7),
        ("0600D1F3", "Joppa landmarks: five configured widgets, shrine, owner ID/blueprint, both wishes and original signpost dialogue.",
         "call", "::TryAppendRightPanelLandmark(", 1),
        ("0600D2C0", "Archived stinger venom values: original three case keys, separate Chinese presentation and native effect text.",
         "literal", "VenomType", 1),
        ("0600D4E8", "Archived classic journal locations: displayed category, original key order, toggle and authored fallback.",
         "call", "::QudL10nPresentedName(", 1),
        ("0600D6C4", "Achievements: all 150 rows, both notifications, original IDs and unknown-ID fallback.",
         "call", "::QudL10nDisplayName(", 1),
        ("06002B5E", "Archived modern equipment slots: shared body description, source limb, authored fallback and English.",
         "call", "::QudL10nEquipmentDescription(", 1),
        ("06003AD8", LOADING_ARCHIVE_PROBE,
         "adjacent-literals", "QudL10n.WorldExploration.Loading", 1),
        ("06004486", BIRTH_PROBE, "literal", "spice.nativeTemplateReview.elements.entity@elements[random].nouns.!random", 1),
        ("0600550D", "Identification snapshot: original setup, destroyed item names, pooled reset and English fallback.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000820", 1),
        ("06006306", "Autowalk named obstacle: both original producer bindings, replacement direction, and stock interruption.",
         "call", "::RightPanelAutowalkCause(", 1),
        ("06006F38", "Flight notices: underground refusal, Swoop, four flight source labels, visible and hidden takeoff, both landing paths and flight failure.",
         "literal", "QudL10n.LOC-008571", 3),
        ("060083BD", "Defibrillators: original use and dodge, armor, cardiac recurrence, visible recovery and death reason.",
         "call", "::QudL10nDieDescribed(", 1),
        ("06008D9A", "Fixed effect panels: 61 stock return variants from 45 effects.",
         "adjacent-literals", "QudL10n.Character.CustomEffectDetails", 2),
        ("060044C7", "Annal battle and rampage: 1,760 original events with item, faction, location and title receipts.",
         "literal", "spice.nativeTemplateReview.commonPhrases.remember.!random", 1),
        ("060062FE", "Explosion deaths: 11 stock player paths, two companion channels and unchanged stored causes.",
         "call", "::QudL10nDieKnown(", 2),
        ("06006EF5", "Part interactions: nine stock bindings, both supply, step and descent notices, disarm transfer, and visible or hidden implosion.",
         "call", "::BuildRightPanelDisarm(", 1),
        ("06008C15", "Reality stabilization: stock interdict popups, failure, witness, short circuit and actual discharge.",
         "literal", "QudL10n.LOC-013201", 2),
        ("0600D0AF", "Archived liquid recipe names: native recolor, duplicated label, raw ID boundaries, missing liquid and authored fallback.",
         "call", "::GetPresentedRecipeName(", 1),
        ("0600D0B0", "Archived liquid recipe names: native recolor, duplicated label, raw ID boundaries, missing liquid and authored fallback.",
         "call", "::GetPresentedRecipeName(", 1),
        ("060082B9", "Robot sleep mode: both stock sleep durations, exact status, original English and duplicate suppression.",
         "call", "::RenderRightPanelSleepStatus(", 2),
        ("06009B2D", "Faction gossip: 27 stories and 26 anonymous actors rendered through the original generators and matched RNG draws.",
         "adjacent-literals", "QudL10n.RightPanelLog.GossipActor", 1),
        ("06009164", "Cleaning oneself: original object list, reflexive subject and English fallback.",
         "adjacent-literals", "QudL10n.RightPanelLog.Cleaning", 1),
        ("060099E5", "Turret stats: original collection, three generic names and raw English keys.",
         "call", "::QudL10nSetDisplay(", 1),
        ("06009F32", "Onboard recoiler imprinting: original stat collector, configured and empty destinations, and English fallback.",
         "call", "::QudL10nPresentedRecoilerDestination(", 1),
        ("0600A374", "Epitaphs: original inspection paths, death mark, crypt castes and seeded dedication passed.",
         "call", "::QudL10nFrameRecomingPlaque(", 1),
        ("0600A569", "Active part EMP status: original getter, Chinese status and adjacent fallback.",
         "adjacent-literals", "QudL10n.ItemEquipment.Device.StatusState", 1),
        ("0600A84E", "Inscription slots: both original picker routes, compact limb names and authored and English fallback.",
         "call", "::QudL10nCardinalName(", 1),
        ("0600ADE7", "Stock wrist temperature controller: Chinese and English default template, equipment, cooldown and duplicate guard.",
         "literal", "QudL10n.RightPanelLog.TemperatureController", 1),
        ("0600B225", "Crafting: original maker's mark title, choices, colors, loading callback and displacer range verified.",
         "adjacent-literals", "QudL10n.ItemEquipment.InspectionRules", 1),
        ("0600B8BD", "Device failures: stock capacitor, clockwork, flywheel and both reactor descriptions reach the existing death display.",
         "call", "::QudL10nDieDescribed(", 1),
        ("0600BE92", "Paired containers: all three stock reason arguments use the shared cause, with Die and Destroy displays verified.",
         "call", "::QudL10nDieKnown(", 1),
        ("0600C2B3", "Impact damage: original knockback, both collision victims, explosion ownership, neutron and falling rocks.",
         "call", "::QudL10nAdditionalDamageJournal(", 1),
        ("0600C9C2", "Combat display: missing limbs, severed inspection and eight picker labels.",
         "adjacent-literals", "QudL10n.CombatDamage.Targeting.PickerLabel", 1),
        ("0600CE99", "Thorn sources: stock cactus, four impalers, powered reflection, and both quill routes.",
         "call", "::CaptureRightPanelText(", 1),
        ("0600D442", "Cybernetics terminals: both interfaces, service and learning pages, three install rejections, stock slot and upgrade state, status reports, footer and paging.",
         "adjacent-literals", "QudL10n.Character.Cybernetics", 3),
        ("060044A1", "Annal chariot and guild: 2,624 original events with fate, profession and location receipts.",
         "adjacent-literals", "QudL10n.RightPanelLog.ChronicleDisplay", 1),
        ("06006EC4", "Autoexplore dispatch: original blocked, cyclic and stalled FindAutoexploreStep exits.",
         "call", "::RightPanelOngoingActionLabel(", 2),
        ("06009257", "Impact damage: original knockback, both collision victims, explosion ownership, neutron and falling rocks.",
         "call", "::CaptureRightPanelText(", 2),
        ("06009BDF", "Stepped-on death: executed the original cause for player and companion, journal, popup and log verified.",
         "call", "::QudL10nDieKnown(", 1),
        ("0600A434", "Gas damage: five stock blueprints, detailed and terse branches, zero, source and legacy configured gas.",
         "call", "::CaptureRightPanelText(", 1),
        ("06005CAD", "Village quest sources: 26 furniture slots and 9 shrine action sources rendered with their stock events.",
         "literal", "QudL10nQuestActionKey", 9),
        ("06007A17", "Skill prerequisite popup: native display name, original skill binding, quiet denial and English fallback.",
         "literal", "skillname", 1),
        ("06008DDD", "Ability and status: original name replacer, all exact ability resources, field guards, dynamic bindings, modern panels and legacy effects book passed.",
         "adjacent-literals", "QudL10n.Character.CustomEffectDetails", 1),
        ("0600916F", "Liquid freeze: seven original products and thresholds, original Die display, colors, visibility and death metadata.",
         "call", "::QudL10nDieKnown(", 1),
        ("060094EA", "Legacy subject routes: original Baetyl reward grant and Menacing Stare with zero, one, and two targets.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001125", 1),
        ("06009C05", "Generated objects: six stock miner variants, four statue forms, one terrain reveal and eleven native figurines.",
         "adjacent-literals", "QudL10n.LOC-008697", 1),
        ("0600A799", "Reviewed damage causes: nine legacy producers, three message shapes, source names, and native swallowing damage passed.",
         "call", "::Capture(", 1),
        ("0600AD89", "Inscription slots: both original picker routes, compact limb names and authored and English fallback.",
         "call", "::QudL10nCardinalName(", 1),
        ("0600B837", "Device failures: stock capacitor, clockwork, flywheel and both reactor descriptions reach the existing death display.",
         "call", "::QudL10nDieDescribed(", 1),
        ("0600BE20", "Creature notices: consume, both step results, nest spawn and collapse, explores and fetch, pet, chat, pickup and four temperatures verified.",
         "literal", "QudL10n.RightPanelLog.ZoneTemperature", 1),
        ("0600BF3B", "Creature notices: consume, both step results, nest spawn and collapse, explores and fetch, pet, chat, pickup and four temperatures verified.",
         "literal", "QudL10n.RightPanelLog.ZoneTemperature", 1),
        ("0600C4C7", "Berate cooldown archive: original modifier, authored trait binding and English fallback.",
         "adjacent-literals", "QudL10n.Character.AbilityStatChange", 1),
        ("0600D431", "Cybernetics terminals: both interfaces, service and learning pages, three install rejections, stock slot and upgrade state, status reports, footer and paging.",
         "literal", "Welcome", 1),
        ("0600D453", "Cybernetics terminals: both interfaces, service and learning pages, three install rejections, stock slot and upgrade state, status reports, footer and paging.",
         "literal", "BaseTier", 1),
        ("06008F5B", "Archived projectile reflection details: native variable and status panel, live chance, stored English and authored fallback.",
         "adjacent-literals", "QudL10n.Character.SavedShieldDetails", 1),
        ("0600AF53", "Archived latch releases: four native delivery sites, exact scoped frames, colored roles and English.",
         "literal", "QudL10n.RightPanelLog.LatchesOn", 4),
        ("0600B608", "Defibrillators: original use and dodge, armor, cardiac recurrence, visible recovery and death reason.",
         "call", "::CaptureRightPanelText(", 1),
        ("0600BE93", "Paired containers: all three stock reason arguments use the shared cause, with Die and Destroy displays verified.",
         "call", "::RightPanelDestroyPart(", 1),
        ("0600C4BA", "Berate cooldown archive: original modifier, authored trait binding and English fallback.",
         "adjacent-literals", "QudL10n.Character.AbilityStatChange", 1),
        ("0600C9CA", "Combat display: missing limbs, severed inspection and eight picker labels.",
         "adjacent-literals", "QudL10n.CombatDamage.Targeting.PickerLabel", 1),
        ("0600D0B8", "Two-Headed reasons: original singular, plural and companion logs, named effect colors, and both unspecified-state fallbacks.",
         "literal", "reviewZh", 1),
        ("0600D446", "Cybernetics terminals: both interfaces, service and learning pages, three install rejections, stock slot and upgrade state, status reports, footer and paging.",
         "literal", "QudL10n.Character.Cybernetics", 5),
        ("0600AF5C", "Initial weapon latch: native contact event, resisted silence, named weapon and target, and original log flags.",
         "adjacent-literals", "QudL10n.RightPanelLog.LatchesOn", 1),
        ("0600D455", "Cybernetics terminals: both interfaces, service and learning pages, three install rejections, stock slot and upgrade state, status reports, footer and paging.",
         "literal", "QudL10n.Character.Cybernetics", 2),
        ("0600D489", "Grit Gate terminals: modern and classic pages, stock option IDs, scan, alarm, three power modes, colored levels and both remote failures.",
         "literal", "QudL10n.DialogueFaction.Terminal", 2),
        ("0600F2C3", "Saving throw lists: native generator, reviewed enumerator, original raw terms and English fallback.",
         "adjacent-literals", "Saving Throw Vs (List)", 1),
        ("06000480", "Tutorial, look and mod notices: original shortcut fallbacks, ten look cues, four dependency states and update gates.",
         "adjacent-literals", "QudL10n.SystemUI.Tutorial", 1),
        ("06000C98", "Debug tools: touch bindings and parameters, geometry labels, stock wish rows, wish failures, and ending states.",
         "literal", "QudL10n.DebugTools.Touch", 3),
        ("06000E20", "Diagnostics: performance counters, stock reports, reachable map labels, error captions, and native wish prompts.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000085", 1),
        ("06002584", "Map editor: original brushes, coordinate and selection cases, title, reload statuses, 25 menu labels and seven default dialog buttons.",
         "adjacent-literals", "QudL10n.DebugTools.MapEditor", 1),
        ("060026C8", "Learned liquid recipes: original journal output, repaired ingredient names, colors and English fallback.",
         "call", "::RenderRightPanelRecipeLearned(", 1),
        ("060027DB", "Historic relic quest: five display fields, original identity and gates, three recovery records and two journal reports verified.",
         "literal", "QudL10n.DebugTools.Reports", 3),
        ("06002D71", "Effect titles HUD: actual stage output, description variables, visibility, order and stable cache passed.",
         "call", "::QudL10nLocalizeDisplayText(", 1),
        ("06003A5C", "Population and blueprint tools: original reports, errors, progress, two clipboard copies, and loading callbacks.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000471", 1),
        ("06003AE4", "Help and controls: 12 stock topics, custom title, keyboard/gamepad index, original keymap cancellation, and conversation bindings.",
         "literal", "QudL10n.SystemUI.Manual.Topic", 1),
        ("06003BC2", "Warm static skill and mutation text: five stock anchors and bilingual builder, markup, and journal replays verified.",
         "adjacent-literals", "QudL10n.LOC-014402", 2),
        ("06003C09", "Liquid notices: pure and mixed drinking, stock contact and soup events, pellet volume and conversion, and shared glitch names.",
         "literal", "QudL10n.RightPanelLog.DiseaseOnGoingProne.Message", 1),
        ("06003C45", "Liquid notices: pure and mixed drinking, stock contact and soup events, pellet volume and conversion, and shared glitch names.",
         "literal", "QudL10n.RightPanelLog.RustOnGoingProne.Message", 1),
        ("0600D458", "Cybernetics terminals: both interfaces, service and learning pages, three install rejections, stock slot and upgrade state, status reports, footer and paging.",
         "adjacent-literals", "QudL10n.Character.Cybernetics", 1),
        ("0600D48A", "Grit Gate terminals: modern and classic pages, stock option IDs, scan, alarm, three power modes, colored levels and both remote failures.",
         "literal", "QudL10n.DialogueFaction.Terminal", 9),
        ("0600022F", "Achievements: all 150 rows, both notifications, original IDs and unknown-ID fallback.",
         "adjacent-literals", "QudL10n.Results.Achievement.Notification", 1),
        ("060005AA", "Retirement, achievements, and Workshop labels: original token and retry, menu ID, preserved mod ID, and nine stock toolkit labels.",
         "adjacent-literals", "QudL10n.DebugTools.WorkshopUploader", 1),
        ("06000E18", "Diagnostics: performance counters, stock reports, reachable map labels, error captions, and native wish prompts.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000078", 1),
        ("06000E2A", "Diagnostics: performance counters, stock reports, reachable map labels, error captions, and native wish prompts.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000087", 1),
        ("06002589", "Map editor: original brushes, coordinate and selection cases, title, reload statuses, 25 menu labels and seven default dialog buttons.",
         "literal", "QudL10n.DebugTools.MapEditor", 3),
        ("060026D0", "Historic journal: original Roman identity, three ordinals, three fixed villages, missing names and original reveals.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-011417", 1),
        ("06002E6C", "Menu labels: classic mouse targets, native hold buttons, both mod-menu bindings, side categories, and modern keybinding rows.",
         "adjacent-literals", "QudL10n.SystemUI.PopupControls", 2),
        ("060037BF", "Legacy pronoun and gender displays: both original selectors, 43 strings, stock and custom choices, optional grammar flags and summary builder behavior.",
         "literal", "QudL10n.Character.LegacyPronouns", 11),
        ("06003A7C", "Population and blueprint tools: original reports, errors, progress, two clipboard copies, and loading callbacks.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000472", 1),
        ("06003AE5", "Help and controls: 12 stock topics, custom title, keyboard/gamepad index, original keymap cancellation, and conversation bindings.",
         "literal", "QudL10n.SystemUI.Manual", 7),
        ("06003BC3", "Warm static skill and mutation text: five stock anchors and bilingual builder, markup, and journal replays verified.",
         "adjacent-literals", "QudL10n.LOC-014404", 3),
        ("06003BCE", "Warm wishes: random success and failure, named retries and original shared player transmutation.",
         "call", "::RenderRightPanelWarmWish(", 1),
        ("06003C15", "Liquid notices: pure and mixed drinking, stock contact and soup events, pellet volume and conversion, and shared glitch names.",
         "call", "::RenderZoneMessage(", 1),
        ("06003C4B", "Liquid notices: pure and mixed drinking, stock contact and soup events, pellet volume and conversion, and shared glitch names.",
         "literal", "QudL10n.RightPanelLog.SoupSludgeSpawner.", 3),
        ("0600D45B", "Cybernetics terminals: both interfaces, service and learning pages, three install rejections, stock slot and upgrade state, status reports, footer and paging.",
         "literal", "QudL10n.Character.Cybernetics", 6),
        ("0600D4EF", "Standalone journal tabs: stock filter keys, seven translated captions, dynamic history terms, and observation reveal.",
         "literal", "Sultan", 1),
        ("06000230", "Achievements: all 150 rows, both notifications, original IDs and unknown-ID fallback.",
         "adjacent-literals", "QudL10n.Results.Achievement.Notification", 1),
        ("06000C90", "Debug tools: touch bindings and parameters, geometry labels, stock wish rows, wish failures, and ending states.",
         "literal", "QudL10n.DebugTools.Touch", 2),
        ("06000E1C", "Diagnostics: performance counters, stock reports, reachable map labels, error captions, and native wish prompts.",
         "adjacent-literals", "QudL10n.DebugTools.WishAndVariables", 1),
        ("06002127", "Historic region discovery: original popup, reveal, quest, identity, XP, mural, gospel and one-time gate verified.",
         "call", "::PresentPlaceName(", 1),
        ("06002725", "Village information choice: original question and reply graph, Start return target, and bilingual choice label.",
         "adjacent-literals", "QudL10n.DialogueFaction.Actions", 1),
        ("06002AF4", "Ability and status: original name replacer, all exact ability resources, field guards, dynamic bindings, modern panels and legacy effects book passed.",
         "call", "::QudL10nLocalizeDisplayText(", 1),
        ("060036F2", "Quest narrative: 114 stock and language-pack fields, three journal outputs, original random draws and rumor finalization.",
         "call", "::NativeReviewNarrative(", 6),
        ("060037C0", "Legacy pronoun and gender displays: both original selectors, 43 strings, stock and custom choices, optional grammar flags and summary builder behavior.",
         "literal", "QudL10n.Character.LegacyPronouns", 19),
        ("0600393C", "Tutorial, look and mod notices: original shortcut fallbacks, ten look cues, four dependency states and update gates.",
         "adjacent-literals", "QudL10n.SystemUI.ModDependencies", 2),
        ("06003A7D", "Population and blueprint tools: original reports, errors, progress, two clipboard copies, and loading callbacks.",
         "call", "::QudL10nBlueprintFinderReport(", 1),
        ("06003B72", "Liquid movement: five stock slip surfaces and four sticky liquids, original event, saves, visibility and force requests.",
         "literal", "QudL10n.RightPanelLog.Narrative.slipperyMessage", 2),
        ("06003BC5", "Liquid notices: pure and mixed drinking, stock contact and soup events, pellet volume and conversion, and shared glitch names.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-00050", 2),
        ("06003BCF", "Warm wishes: random success and failure, named retries and original shared player transmutation.",
         "call", "::RenderRightPanelWarmWish(", 1),
        ("06003C3A", "Liquid notices: pure and mixed drinking, stock contact and soup events, pellet volume and conversion, and shared glitch names.",
         "literal", "QudL10n.RightPanelLog.PoisonOnGoingProne.Message", 1),
        ("06003C6E", "Diagnostics: performance counters, stock reports, reachable map labels, error captions, and native wish prompts.",
         "adjacent-literals", "QudL10n.DebugTools.WishAndVariables", 1),
        ("06003DD6", "Confusion names: native object and text paths, reviewed coral fallback, both intensities, cached identity, color and RNG verified.",
         "adjacent-literals", "QudL10n.CombatDamage.Confusion", 1),
        ("06004484", "Annal battle and rampage: 1,760 original events with item, faction, location and title receipts.",
         "adjacent-literals", "QudL10n.RightPanelLog.ChronicleDisplay", 2),
        ("060044AC", "Tavern relics: 704 original events covering purchased and already owned items.",
         "adjacent-literals", "QudL10n.RightPanelLog.ChronicleDisplay", 2),
        ("0600550E", "Identification: live and destroyed items, both names and colors, visibility, and original knowledge flags.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-00082", 1),
        ("060059BA", "Reputation notices: promotion, five water ritual causes, five standings, and 19 shrine branches passed.",
         "call", "::AppendRightPanelBlasphemySummary(", 1),
        ("06005CA3", "Village quest sources: 26 furniture slots and 9 shrine action sources rendered with their stock events.",
         "call", "::PresentPlaceName(", 1),
        ("06005DAC", "Wish reports: original numerical and pool reports, anatomy, worship, grammar fields, and follower frames.",
         "adjacent-literals", "QudL10n.RightPanelLog.Wish.Report", 1),
        ("0600612E", "Regeneration and fear: original cure branches, effect removal order, visible names, and state details.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000870", 1),
        ("060062F6", "Naming and loadouts: rename menus, refusal, journal, title grants, missing equipment and management passed.",
         "literal", "QudL10n.ItemEquipment.Rename", 6),
        ("06006304", "Throw: original empty-equipment refusal, impact visibility, and canceled self-target passed; three hit bindings and four fragment samples.",
         "adjacent-literals", "QudL10n.LOC-000942", 3),
        ("06006459", "Factory and statistics: original XML view, sorted part and event reports, and native stat displays with state changes.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000958", 1),
        ("060066D6", "Factory and statistics: original XML view, sorted part and event reports, and native stat displays with state changes.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-014442", 1),
        ("06006CC1", "Diagnostics: performance counters, stock reports, reachable map labels, error captions, and native wish prompts.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001123", 1),
        ("06006E17", "Pax limb infection: original infection, failed equip, cure and repeated cure with eight bilingual outputs and stock journal ordering.",
         "literal", "QudL10n.LOC-001129", 4),
        ("06006F41", "Flight notices: underground refusal, Swoop, four flight source labels, visible and hidden takeoff, both landing paths and flight failure.",
         "adjacent-literals", "QudL10n.RightPanelLog.FlightFailure", 1),
        ("06004493", "Annal bandits: 792 original capture events with the native result and entropy-state receipts.",
         "adjacent-literals", "QudL10n.RightPanelLog.ChronicleDisplay", 1),
        ("060044B1", "Historical vocabulary: forge and tavern terms, 21 professions, 14 item types and 34 colors.",
         "adjacent-literals", "QudL10n.RightPanelLog.AnnalPhrase", 1),
        ("06005989", "Reputation notices: promotion, five water ritual causes, five standings, and 19 shrine branches passed.",
         "call", "::RenderRightPanelRank(", 1),
        ("06005C72", "Dynamic quest items: named delivery and reward name routes, one or multiple entries, counts and markup.",
         "adjacent-literals", "QudL10n.QuestJournal.RewardChoice", 1),
        ("06005CAA", "Village quest sacred name archive: original fallback draw, reviewed adjective and item color.",
         "adjacent-literals", "QudL10n.RightPanelLog.VillageSacredThing", 2),
        ("06005E9B", "Classic ability controls and status badges, 65 native effect templates, branch values and formatting passed.",
         "adjacent-literals", "QudL10n.Character.EffectDetails", 1),
        ("06004482", "Annal abdication: 880 original events covering accession and a reigning sultan's refusal.",
         "call", "::RightPanelGospel_", 2),
        ("0600449F", "Forge item naming: 1,536 stock forge events with both profession paths and paired color inputs.",
         "adjacent-literals", "QudL10n.RightPanelLog.ChronicleDisplay", 1),
        ("06004583", "Diagnostics: performance counters, stock reports, reachable map labels, error captions, and native wish prompts.",
         "adjacent-literals", "QudL10n.DebugTools.Performance", 4),
        ("06004E6C", "Deployment notices: stock placement, timer and cancellation, named/empty breath, and overload ownership and visibility passed.",
         "literal", "QudL10n.RightPanelLog.LOC-000814", 2),
        ("060059B2", "Reputation notices: promotion, five water ritual causes, five standings, and 19 shrine branches passed.",
         "call", "::AppendRightPanelWorshipSummary(", 1),
        ("06005CF1", "Factory and statistics: original XML view, sorted part and event reports, and native stat displays with state changes.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000835", 2),
        ("06005FB1", "Recovery: six legacy subject forms, two native firefighting templates, four stock healing cases, signed loss, and six bleeding cases.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000856", 1),
        ("0600600D", "Debug death confirmation: original normal destruction, domination and regular death responses.",
         "call", "::QudL10nDestroy(", 1),
        ("060045CE", "Leaderboards: classic sites, dynamic titles, original modern menus and detail popup, records and English fallback verified.",
         "literal", "QudL10n.Results.LegacyScoreboard", 21),
        ("060062B9", "Ability lifecycle: gained and silent registration, cooldown and disabled branches, modern display, 21 warnings and two self-target prompts passed.",
         "literal", "QudL10n.RightPanelLog.LOC-000880", 1),
        ("060062F7", "Companion abilities: ordered status rows, hearing, telepathy, energy, cancel, command branches and follow distance passed.",
         "adjacent-literals", "QudL10n.Character.CompanionAbility", 5),
        ("0600630D", "Item interactions: cell menu, equip failure and unequip, both ammunition branches, four recoiler failures and five rules passed.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000949", 1),
        ("060066D7", "Factory and statistics: original XML view, sorted part and event reports, and native stat displays with state changes.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-014443", 1),
        ("060069B9", "Navigation and lost: original point labels and failure gates, recovery popups, NPC adjective, and directions XP.",
         "literal", "QudL10n.WorldExploration.Navigation", 2),
        ("06006DA7", "Legacy subject routes: original Baetyl reward grant and Menacing Stare with zero, one, and two targets.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001125", 1),
        ("06006E6B", "Battle report: original conversation insertion, zero, one and multiple casualties, native counts and colors.",
         "adjacent-literals", "QudL10n.DialogueFaction.CallToArms", 2),
        ("06006F43", "Flight notices: underground refusal, Swoop, four flight source labels, visible and hidden takeoff, both landing paths and flight failure.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001204", 1),
        ("060062F5", "Companion abilities: ordered status rows, hearing, telepathy, energy, cancel, command branches and follow distance passed.",
         "adjacent-literals", "QudL10n.CombatDamage.Targeting.PickerLabel", 2),
        ("060062F8", "Companion abilities: ordered status rows, hearing, telepathy, energy, cancel, command branches and follow distance passed.",
         "adjacent-literals", "QudL10n.Character.CompanionAndImplants", 1),
        ("06006458", "Factory and statistics: original XML view, sorted part and event reports, and native stat displays with state changes.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-00095", 2),
        ("0600669F", "Factory and statistics: original XML view, sorted part and event reports, and native stat displays with state changes.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000993", 2),
        ("060066D8", "Factory and statistics: original XML view, sorted part and event reports, and native stat displays with state changes.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-014444", 1),
        ("06006C5E", "Zone visits: 15 original location gates, 45 generated records, repeated visits, dates, and translated history draws.",
         "adjacent-literals", "QudL10n.LOC-001031", 3),
        ("06006DCB", "Golem armament equipped: original blueprint, native display name and colors, authored item, and English plural.",
         "adjacent-literals", "QudL10n.LOC-006749", 1),
        ("06006EC7", "Autowalk named obstacle: both original producer bindings, replacement direction, and stock interruption.",
         "call", "::QudL10nInterrupt(", 1),
        ("06006F45", "Flight notices: underground refusal, Swoop, four flight source labels, visible and hidden takeoff, both landing paths and flight failure.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001204", 1),
        ("06006F46", "Flight notices: underground refusal, Swoop, four flight source labels, visible and hidden takeoff, both landing paths and flight failure.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001209", 1),
        ("0600706D", "World reports: psychic depth, biome clicks and totals, ordered quest locations, faction failure, timer and Hamsa clipboard.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001525", 1),
        ("0600755E", "Stock ascent: wait timing, exit and pilot guards, companion handoff, cable prerequisites, typed confirmation and transitions passed.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001543", 1),
        ("060075A1", "World reports: psychic depth, biome clicks and totals, ordered quest locations, faction failure, timer and Hamsa clipboard.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001554", 1),
        ("06007720", "Crafting: original maker's mark title, choices, colors, loading callback and displacer range verified.",
         "adjacent-literals", "QudL10n.ItemEquipment.Crafting.Loading", 1),
        ("06007947", "Flee: the original goal emitted the localized danger log once, preserving color, duration and silent branches.",
         "adjacent-literals", "QudL10n.LOC-014496", 1),
        ("060079F6", "Stolen goods: the native drop-off goal preserved visibility, inventory transfer, color and the bilingual message.",
         "adjacent-literals", "QudL10n.LOC-014498", 1),
        ("06007F2A", "Library donation: original filters, tags, menu, cancel, stacks, transfer, experience and journal inputs passed.",
         "literal", "QudL10n.LOC-001665", 3),
        ("06007F6A", "Conversation handoffs: both directions, stock and authored failure, transfer rollback, remove refusal, stacked names and original quest flags verified.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001687", 1),
        ("06007FB2", "Water ritual: native opening, journal, both faction summaries, four price tags, refusal routes, recipe text, and reward bindings passed.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001697", 1),
        ("06007FC6", "Fixed recipes: ten stock names, eight descriptions, menu order, colored and silent lessons, and unmodified identities.",
         "call", "::RenderRightPanelSharedRecipe(", 1),
        ("06007FF0", "Water ritual: native opening, journal, both faction summaries, four price tags, refusal routes, recipe text, and reward bindings passed.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001707", 1),
        ("0600800B", "Water ritual: native opening, journal, both faction summaries, four price tags, refusal routes, recipe text, and reward bindings passed.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001712", 1),
        ("06008334", "Recovery: six legacy subject forms, two native firefighting templates, four stock healing cases, signed loss, and six bleeding cases.",
         "adjacent-literals", "QudL10n.LOC-001784", 1),
        ("060084A1", "Experience meal: stock player popup, companion silence, preface and XP bonus.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001847", 1),
        ("06006F51", "Debug tools: touch bindings and parameters, geometry labels, stock wish rows, wish failures, and ending states.",
         "adjacent-literals", "QudL10n.DebugTools.DeferredDisplay", 1),
        ("06006FD2", "Liquid deaths: transmutation and freezing preserve the stock popup, dated cause, summary, recovery and English fallback.",
         "call", "::QudL10nDieWithDisplay(", 1),
        ("060070A7", "World reports: psychic depth, biome clicks and totals, ordered quest locations, faction failure, timer and Hamsa clipboard.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001529", 1),
        ("0600742A", "Village Coda: 5 stock endings, 3 covenant regions, gender and year, journal linkage, discovery and repeat suppression verified.",
         "literal", "QudL10n.LOC-007969", 5),
        ("0600759D", "Reclamation arrival: four authored forms, unknown-template fallback, three directions and original spawn wiring verified.",
         "literal", "QudL10n.RightPanelLog.ReclamationArrival", 1),
        ("06007657", "World reports: psychic depth, biome clicks and totals, ordered quest locations, faction failure, timer and Hamsa clipboard.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001556", 1),
        ("06007753", "Crafting: original maker's mark title, choices, colors, loading callback and displacer range verified.",
         "literal", "QudL10n.ItemEquipment.Crafting.MakerMark", 3),
        ("060079E2", "Equipment displays: training descriptions and read guard, transmutation thresholds, mutation snapshots, graft descriptions and injector loadout passed.",
         "literal", "QudL10n.ItemEquipment.GraftekGraft", 3),
        ("06007EA6", "Debug tools: touch bindings and parameters, geometry labels, stock wish rows, wish failures, and ending states.",
         "literal", "QudL10n.DebugTools.DeferredDisplay", 11),
        ("06007F43", "Conversation receipts: stock select or take all, skipped rewards, stack count, colors, order and English fallback verified.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001683", 1),
        ("06007FA9", "Water ritual: original distant and insufficient-liquid refusals with colored variable liquids passed.",
         "literal", "QudL10n.DialogueFaction.WaterRitual", 2),
        ("06007FBD", "Water ritual: native opening, journal, both faction summaries, four price tags, refusal routes, recipe text, and reward bindings passed.",
         "adjacent-literals", "QudL10n.DialogueFaction.WaterRitual", 1),
        ("06007FDD", "Water ritual: native opening, journal, both faction summaries, four price tags, refusal routes, recipe text, and reward bindings passed.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001705", 1),
        ("06008006", "Water ritual: native opening, journal, both faction summaries, four price tags, refusal routes, recipe text, and reward bindings passed.",
         "adjacent-literals", "QudL10n.DialogueFaction.WaterRitual", 1),
        ("06008333", "Recovery: six legacy subject forms, two native firefighting templates, four stock healing cases, signed loss, and six bleeding cases.",
         "call", "::QudL10nBleedingMessage(", 2),
        ("060083B5", "Defibrillators: original use and dodge, armor, cardiac recurrence, visible recovery and death reason.",
         "adjacent-literals", "QudL10n.RightPanelLog.CardiacArrest.Status", 1),
        ("06006F5D", "Last wishes: 12 corpus progress outputs, named objects and rewards, Sultan sample, mutation failures, dance, achievements and autoexplore reset.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001243", 2),
        ("06007075", "World reports: psychic depth, biome clicks and totals, ordered quest locations, faction failure, timer and Hamsa clipboard.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001527", 1),
        ("060071AD", "World reports: psychic depth, biome clicks and totals, ordered quest locations, faction failure, timer and Hamsa clipboard.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001530", 1),
        ("06007613", "Debug tools: touch bindings and parameters, geometry labels, stock wish rows, wish failures, and ending states.",
         "adjacent-literals", "QudL10n.DebugTools.DeferredDisplay", 1),
        ("06007967", "Turret warmup: stock hidden actor direction and audibility, effect and energy.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-014497", 1),
        ("06007E90", "Ending displays: 21 stock credits, 20 summary fallbacks, score details, entombment, both confirmations, Brightsheol, exit and Coda faction verified.",
         "adjacent-literals", "EndGame Confirmation Prompt", 2),
        ("06007F34", "Pax limb infection: original infection, failed equip, cure and repeated cure with eight bilingual outputs and stock journal ordering.",
         "literal", "QudL10n.LOC-001676", 4),
        ("06007F9E", "Water ritual: native opening, journal, both faction summaries, four price tags, refusal routes, recipe text, and reward bindings passed.",
         "call", "::RenderRightPanelWaterRitual(", 1),
        ("06007FBB", "Remaining notices: stock water ritual popups, five gossip lead-ins, reveal flags, and original RNG verified.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001699", 2),
        ("06007FD1", "Water ritual: native opening, journal, both faction summaries, four price tags, refusal routes, recipe text, and reward bindings passed.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001704", 1),
        ("06007FF7", "Archived water ritual mutation narration: reviewed template, unmarked display name, and authored original key.",
         "literal", "QudL10n.RightPanelLog.WaterRitual.MentalMutationMessage", 1),
        ("06008011", "Ritual crafting lesson archive: original sample, two plurality paths, item markup, reputation cost and cleanup.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001715", 1),
        ("060083B4", "Defibrillators: original use and dodge, armor, cardiac recurrence, visible recovery and death reason.",
         "adjacent-literals", "QudL10n.RightPanelLog.CardiacArrest.Status", 2),
        ("060088A3", "Archived enclosed tag: exact short single name, color, nested marker, reference gate and English name.",
         "adjacent-literals", "QudL10n.Character.StatusFeedback", 1),
        ("060088BF", "Composite status panels: containment branches, sprint skills, both tonic genotypes, shame, vehicle, mutation grants and cooking fallbacks passed.",
         "call", "::RenderRightPanelEngulfment(", 1),
        ("06008A23", "Combat notices: stock damage amounts and visibility, trap cause/collision text, latch ownership and illness routes.",
         "literal", "Ill Effect Apply Default Player Message", 1),
        ("06008A72", "Archived latch releases: four native delivery sites, exact scoped frames, colored roles and English.",
         "call", "::RenderRightPanelLatch(", 2),
        ("06008A7F", "Drain and submersion: stock link captions, audible ally interruption, two resistance perspectives, and submerged denial gates.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-00212", 2),
        ("06008B09", "Effect expiry: visible and hidden glow, original sphynx decline and original non-player silence.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002157", 1),
        ("06008B29", "Genome outcomes: mutation, defect, mutation points and NPC branches verified with original timing, application and colored popups.",
         "adjacent-literals", "QudL10n.LOC-002171", 2),
        ("06008B41", "Nasal feedback: all eight stock callbacks, player and witness, visibility and original log-only behavior.",
         "adjacent-literals", "QudL10n.LOC-002177", 4),
        ("06008C82", "Equipment states: rust/speed, color and visibility, singular/plural equip refusal, repair, death projection and stock breakage checked.",
         "call", "::RenderRustParticle(", 2),
        ("06008DC7", "Stasis deflection: original player and observer branches, hidden and environmental attacks, colors and damage cancellation passed.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002369", 1),
        ("0600904A", "Brain diagnostics: conditional thoughts, native attitude chronology and both feeling sample exports.",
         "literal", "QudL10n.RightPanelLog.LOC-002499", 1),
        ("060088B8", "Composite status panels: containment branches, sprint skills, both tonic genotypes, shame, vehicle, mutation grants and cooking fallbacks passed.",
         "adjacent-literals", "QudL10n.LOC-014637", 1),
        ("06008A6D", "Latch actions: blocked movement, release and disappearing-weapon fallback verified for player and visible NPC.",
         "call", "::RenderRightPanelLatch(", 1),
        ("06008A7B", "Drain and submersion: stock link captions, audible ally interruption, two resistance perspectives, and submerged denial gates.",
         "adjacent-literals", "QudL10n.RightPanelLog.LifeDrainActions", 3),
        ("06008ADC", "Navigation and lost: original point labels and failure gates, recovery popups, NPC adjective, and directions XP.",
         "adjacent-literals", "QudL10n.Character.StatusFeedback", 1),
        ("06008B31", "Travel and implants: stock gates, projector and socket ownership, transit refusals, flight cancellation and both Prowl reasons.",
         "adjacent-literals", "QudL10n.XRL.World.Effects.NocturnalApexed.Apply.Message.LOC-002172", 1),
        ("06008BDD", "Prone tags: two native forms, reference exclusion, constructor/status projection, and stale support cleanup.",
         "adjacent-literals", "QudL10n.Character.StatusFeedback", 2),
        ("06008C8A", "Equipment states: rust/speed, color and visibility, singular/plural equip refusal, repair, death projection and stock breakage checked.",
         "adjacent-literals", "QudL10n.LOC-002310", 1),
        ("06008CE1", "Remaining notices: stock missing location labels, 2 replica popups, baetyl reward types and compound promises verified.",
         "adjacent-literals", "QudL10n.RightPanelLog.EvilTwin.Shadow", 1),
        ("06008D3B", "Archived cracked equipment: full visible item and original short particle, player gate and replay order.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002337", 1),
        ("06008DFC", "Archived restraint application: original named source, generic position, custom particle and English fallback.",
         "call", "::QudLocalizeStuckState(", 1),
        ("06008E25", "Archived submersion emergence: original narration outlet, colored possessive actor, named water and English fallback.",
         "call", "::QudL10nEmerge(", 1),
        ("06008F98", "Cudgel follow-up: Demolish warnings and effect, both Backswing logs, chance, color and segment limit verified.",
         "adjacent-literals", "QudL10n.LOC-002487", 2),
        ("0600904B", "Brain diagnostics: conditional thoughts, native attitude chronology and both feeling sample exports.",
         "call", "::QudL10nAttitudeDate(", 1),
        ("060088BB", "Archived engulfed tag: exact short base name, color, nested marker, reference gate and English name.",
         "adjacent-literals", "QudL10n.Character.StatusFeedback", 1),
        ("06008A70", "Latch actions: blocked movement, release and disappearing-weapon fallback verified for player and visible NPC.",
         "call", "::RenderRightPanelLatch(", 1),
        ("06008B40", "Nasal feedback: all eight stock callbacks, player and witness, visibility and original log-only behavior.",
         "call", "::RenderRightPanelBleeding(", 4),
        ("06008C1B", "Reality stabilization: stock interdict popups, failure, witness, short circuit and actual discharge.",
         "literal", "QudL10n.RightPanelLog.RealityInterdict", 1),
        ("06008D6B", "Archived sitting tag: exact short stripped support name, nested marker and English name.",
         "adjacent-literals", "QudL10n.Character.StatusFeedback", 2),
        ("06008E2C", "Drain and submersion: stock link captions, audible ally interruption, two resistance perspectives, and submerged denial gates.",
         "call", "::RenderRightPanelSubmersion(", 1),
        ("06008F43", "Part notices: 17 stock bindings, bilingual dance, hologram, tonic, cannon and drop cooldown; original state and visibility.",
         "adjacent-literals", "QudL10n.QuestJournal.MutationInfection", 1),
        ("06009027", "Brain diagnostics: conditional thoughts, native attitude chronology and both feeling sample exports.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002495", 1),
        ("06009059", "Companion displays: demeanor, target, Gloaming effects, two secret types, materialization and AskName title passed.",
         "adjacent-literals", "QudL10n.LOC-007742", 1),
        ("060090A6", "Brain diagnostics: conditional thoughts, native attitude chronology and both feeling sample exports.",
         "adjacent-literals", "QudL10n.DebugTools.Performance", 1),
        ("06009217", "Generic damage archive: original player and observer sinks, zero, custom detail, markers and HP.",
         "call", "::RenderRightPanelGenericDamage(", 2),
        ("06009300", "Travel and implants: stock gates, projector and socket ownership, transit refusals, flight cancellation and both Prowl reasons.",
         "literal", "QudL10n.RightPanelLog.Ability.NocturnalApex", 1),
        ("06009326", "Cookbook titles: 192 original Markov titles, 144 focal books, all decorations and random streams.",
         "literal", "spice.nativeTemplateReview.cooking.cookbooks.genericName.!random", 1),
        ("060093F9", "Nectar: stock AP, stat, MP, experience-only popup and original silent conditions.",
         "call", "::RightPanelNectarGain(", 3),
        ("06009493", "Desalination: authored and constructor templates, actual identification and application, and original liquid quantities passed.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002728", 1),
        ("060094A4", "Applicators: animator targeting, repair phases, magnetic modification, duplication, spray coating and dry pellet passed.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002739", 1),
        ("0600960A", "Combat display: missing limbs, severed inspection and eight picker labels.",
         "adjacent-literals", "QudL10n.CombatDamage.MissingLimbs", 4),
        ("0600980C", "Configured combat notices: stock gas deduplication, cocoon threshold, trauma plate branches and equipment popups.",
         "literal", "QudL10n.RightPanelLog.BlowAwayGas", 1),
        ("06009841", "Archived item and combat displays: quantum adjective, energy rack counts, both missile failures and the engulfed flight gate.",
         "adjacent-literals", "QudL10n.LOC-014658", 2),
        ("0600984F", "Swoop notices: player, visible opponent, hidden opponent and cancel paths verified through the original method.",
         "adjacent-literals", "QudL10n.LOC-002868", 2),
        ("0600989A", "Tomb pilgrims: native name and conversation insertion, chosen cognomen, color, sort and RNG.",
         "literal", "QudL10nTombPilgrimRaw", 1),
        ("060098CE", "Cloneling: original failures, picker, copied identity and colored success, three displayed names, ability counter and both resupply outcomes.",
         "adjacent-literals", "QudL10n.ItemEquipment.Interaction.Clone", 7),
        ("0600995B", "Reward and zealot: stock reward menu, item and scrap grants, 4 declamations, dialogue, log and particle channels, audibility, frozen branch and RNG verified.",
         "call", "::RenderRightPanelDeclaim(", 1),
        ("060099CD", "Creature notices: consume, both step results, nest spawn and collapse, explores and fetch, pet, chat, pickup and four temperatures verified.",
         "adjacent-literals", "Spawn Vessel Configured Message", 1),
        ("060099DA", "Equipment reactions: original mental protection and troll state branches; theft and medassist call sites and bilingual templates verified.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-003006", 1),
        ("06009A5D", "Archived item and combat displays: quantum adjective, energy rack counts, both missile failures and the engulfed flight gate.",
         "adjacent-literals", "QudL10n.LOC-014667", 1),
        ("06009A80", "Part interactions: nine stock bindings, both supply, step and descent notices, disarm transfer, and visible or hidden implosion.",
         "call", "::RenderRightPanelDescent(", 2),
        ("06009AB7", "Fabrication: stock transfer order, one and multiple items, both material routes, HP damage and English fallback.",
         "call", "::RenderRightPanelFabrication(", 1),
        ("06009ACB", "Equipment notices: stock display sites, original projector access and interaction channels, suppression amounts and visibility.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-00309", 2),
        ("06009B24", "Reputation reasons: stock creature generation and description, native deed and council frames, and paired spice draws.",
         "adjacent-literals", "QudL10n.RightPanelLog.ReputationReason", 1),
        ("06009B84", "Combat notices: stock damage amounts and visibility, trap cause/collision text, latch ownership and illness routes.",
         "call", "::RenderRightPanelImpalement(", 1),
        ("060091FA", "Equipment reactions: original mental protection and troll state branches; theft and medassist call sites and bilingual templates verified.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002574", 1),
        ("06009324", "Fixed recipes: ten stock names, eight descriptions, menu order, colored and silent lessons, and unmodified identities.",
         "call", "::GetPresentedRecipeName(", 1),
        ("060093F3", "Part interactions: nine stock bindings, both supply, step and descent notices, disarm transfer, and visible or hidden implosion.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002685", 1),
        ("0600944B", "Joppa landmarks: five configured widgets, shrine, owner ID/blueprint, both wishes and original signpost dialogue.",
         "call", "::RenderRightPanelLandmark(", 1),
        ("0600949B", "Applicators: animator targeting, repair phases, magnetic modification, duplication, spray coating and dry pellet passed.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002734", 1),
        ("060094F6", "Last wishes: 12 corpus progress outputs, named objects and rewards, Sultan sample, mutation failures, dance, achievements and autoexplore reset.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002767", 1),
        ("060096BC", "Equipment displays: training descriptions and read guard, transmutation thresholds, mutation snapshots, graft descriptions and injector loadout passed.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002802", 1),
        ("06009840", "Throw: original empty-equipment refusal, impact visibility, and canceled self-target passed; three hit bindings and four fragment samples.",
         "adjacent-literals", "QudL10n.CombatDamage.Feedback", 1),
        ("060098CD", "Cloneling: original failures, picker, copied identity and colored success, three displayed names, ability counter and both resupply outcomes.",
         "call", "::RenderRightPanelClone(", 1),
        ("0600994C", "Thorn sources: stock cactus, four impalers, powered reflection, and both quill routes.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002935", 1),
        ("06009963", "Lava sludge: original turn and BeforeDie paths, visible log and raw death reason.",
         "call", "::QudL10nDieKnown(", 1),
        ("060099D4", "Part notices: 17 stock bindings, bilingual dance, hologram, tonic, cannon and drop cooldown; original state and visibility.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-003004", 2),
        ("060099DF", "Equipment reactions: original mental protection and troll state branches; theft and medassist call sites and bilingual templates verified.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-003011", 1),
        ("06009A78", "Refraction: original single and multiple clone outcomes and both sides of the transit veto verified.",
         "call", "::RenderRightPanelRefraction(", 2),
        ("06009AC3", "Fall-apart deaths: original player and companion expiry, including the optional log-only notification.",
         "call", "::QudL10nDieKnown(", 1),
        ("06009B82", "Combat notices: stock damage amounts and visibility, trap cause/collision text, latch ownership and illness routes.",
         "adjacent-literals", "QudL10n.LOC-014394", 1),
        ("06009BC9", "Rapid advancement empty archive: mutation and module aliases, authored term color and English.",
         "literal", "QudL10n.RightPanelLog.LOC-003147", 1),
        ("060091F5", "Equipment reactions: original mental protection and troll state branches; theft and medassist call sites and bilingual templates verified.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002574", 1),
        ("0600928A", "Native teleport notices: cell departure and arrival, cross-zone popup, actual movement, rejection and visibility.",
         "literal", "QudL10n.LOC-002625.", 6),
        ("06009317", "Equipment inspection: seven armor rules, fourteen signed bonus lines, shield rule, five sentient attitudes, optional preferences and sort names.",
         "literal", "QudL10n.ItemEquipment.Armor", 7),
        ("060093B7", "Journey interactions: stock literals and template bindings, original choice tags, inactive terminal and display-only names.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002684", 1),
        ("06009415", "Equipment notices: stock display sites, original projector access and interaction channels, suppression amounts and visibility.",
         "adjacent-literals", "QudL10n.LOC-002687", 1),
        ("06009496", "Desalination: authored and constructor templates, actual identification and application, and original liquid quantities passed.",
         "call", "::QudL10nCaptureLiquidName(", 1),
        ("060094A7", "Applicators: animator targeting, repair phases, magnetic modification, duplication, spray coating and dry pellet passed.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002741", 1),
        ("06009693", "Last wishes: 12 corpus progress outputs, named objects and rewards, Sultan sample, mutation failures, dance, achievements and autoexplore reset.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002800", 1),
        ("0600985E", "Consumed deaths: player normal/stacked routes, checkpoint recovery, canonical cause, journal, score and companion channels.",
         "literal", "QudL10n.LOC-013260", 4),
        ("060098C3", "Archived cloneling resupply: original narration outlet, colored holder and liquid, trimmed review marks and English.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002884", 1),
        ("06009916", "Archived item interactions: disarmed full item name and both colored fugue plate roles, original visibility and transfer.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002909", 1),
        ("06009961", "Lava sludge: original turn and BeforeDie paths, visible log and raw death reason.",
         "call", "::QudL10nDieKnown(", 1),
        ("060099B6", "Sludge chronicle: original trigger at five components, journal before log, named landmark, deferred player and spice, and English fallback.",
         "literal", "QudL10n.LOC-002985", 5),
        ("060099D3", "Archived Tabula Rasae immunity: full visible defender, original damage cancellation and player-only notice.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-003003", 1),
        ("060099DE", "Equipment reactions: original mental protection and troll state branches; theft and medassist call sites and bilingual templates verified.",
         "literal", "QudL10n.RightPanelLog.LOC-00301", 2),
        ("06009A69", "Archived engulfment success: native two-object narration, colored owned engulfer and English fallback.",
         "adjacent-literals", "QudL10n.LOC-003050", 2),
        ("06009ABC", "Archived faction promotion: original narration outlet, colored holder and faction, rank, and English fallback.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-003093", 1),
        ("06009ADE", "Archived item interactions: disarmed full item name and both colored fugue plate roles, original visibility and transfer.",
         "literal", "QudL10n.RightPanelLog.LOC-00310", 2),
        ("06009B68", "Part notices: 17 stock bindings, bilingual dance, hologram, tonic, cannon and drop cooldown; original state and visibility.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-003126", 1),
        ("06009B93", "Archived item ability name editor: current item, stored fallback, original ability and English.",
         "call", "::QudL10nDisplayedAbilityName(", 1),
        ("0600BBF6", "Part notices: 17 stock bindings, bilingual dance, hologram, tonic, cannon and drop cooldown; original state and visibility.",
         "call", "::RenderRightPanelDanceResult(", 1),
        ("0600BBFF", "Archived busy dancer: real visible speaker, silent refusal and English fallback.",
         "call", "::RightPanelActor(", 1),
        ("0600BC6E", "Cooking meal fallback: three stock popup routes, invalid ingredient, invalid meal, and English fallback verified.",
         "call", "::RenderRightPanelMeal(", 1),
        ("0600BD24", "Deployment notices: stock placement, timer and cancellation, named/empty breath, and overload ownership and visibility passed.",
         "call", "::QudL10nDisarmPrompt(", 1),
        ("0600BD27", "Mine disarming results: native success, partial progress, automatic and manual channels, quiet NPC success and colored exceptional rewards.",
         "call", "::RightPanelTinkerItem(", 1),
        ("0600BDB8", "Shaft: original voluntary prompt and forced bypass, direct short fall binding and three configured output samples.",
         "literal", "QudL10n.RightPanelLog.ShaftFall", 1),
        ("0600C074", "Thin World: three native journal writes, five original console rows, garden name and rebirth lookup.",
         "literal", "QudL10n.Results.ThinWorldConsole", 5),
        ("0600C078", "Thin World: three native journal writes, five original console rows, garden name and rebirth lookup.",
         "literal", "QudL10n.QuestJournal.ThinWorld", 1),
        ("0600C3BF", "Cudgel follow-up: Demolish warnings and effect, both Backswing logs, chance, color and segment limit verified.",
         "call", "::RightPanelName(", 2),
        ("0600C66D", "Deployment notices: stock placement, timer and cancellation, named/empty breath, and overload ownership and visibility passed.",
         "literal", "QudL10n.LOC-005583", 6),
        ("0600C71A", "Mutation variant menus: nine translated and ten inherited variant displays, acceptance, rejection, cancel, chargen summary and custom labels passed.",
         "call", "::QudL10nVariantMenuName(", 1),
        ("0600CAF4", "Archived cannon shutdown: visible owner, hidden case, reset aiming and English fallback.",
         "call", "::RightPanelActor(", 1),
        ("0600C3F2", "Archived cudgel slam: exact failure bindings, visible target, color and English fallback.",
         "call", "::RenderRightPanelSlam(", 5),
        ("0600C5A0", "Archived shield slam: real original hits and saves, colored visible shield and actors, both perspectives and English fallback.",
         "call", "::RenderRightPanelChargeAction(", 2),
        ("0600C62C", "Spitting and charge: original missing liquid, canceled selection, range, drain, popup and right-panel log.",
         "call", "::TryRightPanelChargeAction(", 5),
        ("0600CBCD", "Magnetic pulse: six original display sites, item/companion and visible/hidden formatting, and native interruption passed.",
         "call", "::RenderRightPanelPull(", 4),
        ("0600BD21", "Archived detonated mine: both native name sites, visible snapshot before detachment and unchanged raw transfer.",
         "call", "::RightPanelName(", 1),
        ("0600D577", "Archived glimmer debug popup: exact character-sheet binding, numeric value and English fallback.",
         "literal", "QudL10n.RightPanelLog.LOC-006342", 1),
        ("0600D5FD", "Archived classic ability reason: the stock full-reason site keeps color and strips the nested review mark.",
         "literal", "QudL10n.RightPanelLog.LOC-006383", 1),
        ("0600C8D1", "Archived ability warnings: seven exact stock display bindings and both language outputs.",
         "literal", "QudL10n.LOC-005713", 2),
        ("0600CA3A", "Archived ability warnings: seven exact stock display bindings and both language outputs.",
         "literal", "QudL10n.LOC-005854", 2),
        ("0600CC3A", "Web and tongue: stock activation refusal, pull outcomes, hidden source, colored web placement and trap feedback.",
         "literal", "QudL10n.Character.AbilityWarning", 1),
        ("0600CE0E", "Spitting and charge: original missing liquid, canceled selection, range, drain, popup and right-panel log.",
         "literal", "QudL10n.RightPanelLog.LiquidSpitter", 2),
        ("0600D413", "Help and controls: 12 stock topics, custom title, keyboard/gamepad index, original keymap cancellation, and conversation bindings.",
         "literal", "QudL10n.DialogueFaction.Actions", 1),
        ("0600D565", "Native classic skill menu: original skill and power detail popups, accepted purchases and exact point deductions, and both refusals.",
         "literal", "QudL10n.Character.Skills", 4),
        ("0600D5B7", "Ending displays: 21 stock credits, 20 summary fallbacks, score details, entombment, both confirmations, Brightsheol, exit and Coda faction verified.",
         "literal", "QudL10n.Results.LegacySummary", 5),
        ("0600D19D", "Diagnostics: performance counters, stock reports, reachable map labels, error captions, and native wish prompts.",
         "literal", "QudL10n.DebugTools.WishAndVariables", 1),
        ("0600BBF8", "Archived dance turn: original end-turn event, pre-increment counter, approval, tone and English fallback.",
         "literal", "QudL10n.RightPanelLog.LOC-004641", 1),
        ("0600BC10", "Spindle Council: original menus and four outcomes, reputation, gift, quest step and both chaos statement renderers passed.",
         "call", "::RightPanelLiteral(", 18),
        ("0600BCC1", "Long blades: original stance, lunge, three swipes and en garde outputs with equipment, visibility, phase, duration, movement, energy and English fallback.",
         "call", "::RenderRightPanelStance(", 1),
        ("0600BD22", "Deployment notices: stock placement, timer and cancellation, named/empty breath, and overload ownership and visibility passed.",
         "literal", "QudL10n.LOC-004921", 2),
        ("0600BD25", "Mine disarming results: native success, partial progress, automatic and manual channels, quiet NPC success and colored exceptional rewards.",
         "call", "::RightPanelTinkerItem(", 1),
        ("0600BD4B", "Archived disassembly names: original reach, stasis, and owned container captions use visible names.",
         "call", "::RightPanelName(", 4),
        ("0600C033", "Village Coda: 5 stock endings, 3 covenant regions, gender and year, journal linkage, discovery and repeat suppression verified.",
         "call", "::RightPanelVillageReveal(", 1),
        ("0600C075", "Thin World: three native journal writes, five original console rows, garden name and rebirth lookup.",
         "call", "::RightPanelLiteral(", 3),
        ("0600C2BA", "Debug tools: touch bindings and parameters, geometry labels, stock wish rows, wish failures, and ending states.",
         "literal", "QudL10n.DebugTools.DeferredDisplay", 1),
        ("0600C3C2", "Archived bludgeoning: actual colored attacker and target, reflexive name, and original fallback.",
         "call", "::RenderRightPanelBludgeon(", 1),
        ("0600C5A1", "Melee abilities: original stance, berserk, bludgeon, shield resistance and phase-miss routes verified.",
         "literal", "QudL10n.RightPanelLog.ChargeActions", 2),
        ("0600C8F3", "Light manipulation: original cooldown channels, singular and plural rounds, red and green misses, and no non-player miss log.",
         "call", "::RenderRightPanelLightFailure(", 2),
        ("0600C692", "Deployment notices: stock placement, timer and cancellation, named/empty breath, and overload ownership and visibility passed.",
         "literal", "QudL10n.ItemEquipment.Crafting.Deployment", 5),
        ("0600CA58", "Archived belch targeting: original picker caption and range failure with English fallback.",
         "call", "::QudL10nAbilityNameFor(", 1),
        ("0600CAF5", "Archived beam path: original cell threat outlet, displayed cause and unchanged AutoAct reason.",
         "literal", "QudL10n.XRL.World.Parts.Mutation.Decarbonizer.AlertBeamCells.Because.LOC-014354", 1),
        ("0600CC5D", "Targeted movement: default, configured and hidden teleport, waveform heading, cancellation and original movement.",
         "literal", "QudL10n.LOC-006017", 2),
        ("0600CD37", "Cold damage: seven stock producers, item identity, original order, amount, visibility channel and power guard.",
         "literal", "QudL10n.LOC-006114", 2),
        ("0600D0B5", "Ability and status: original name replacer, all exact ability resources, field guards, dynamic bindings, modern panels and legacy effects book passed.",
         "call", "::QudL10nLocalizeDisplayText(", 1),
        ("0600D56D", "Factions: native classic keyboard/controller, modern row and sort labels, dream warning, history-backed names and language cache.",
         "literal", "QudL10n.DialogueFaction.LegacyReputation", 6),
        ("0600D5C8", "Object finder: original two-stage filter menu, action indices, color, rule state and third-party fallback verified.",
         "call", "::QudL10nFilterActions(", 1),
        ("0600D633", "Menu labels: classic mouse targets, native hold buttons, both mod-menu bindings, side categories, and modern keybinding rows.",
         "literal", "QudL10n.SystemUI.PopupControls", 2),
        ("0600DAE6", "Last wishes: 12 corpus progress outputs, named objects and rewards, Sultan sample, mutation failures, dance, achievements and autoexplore reset.",
         "literal", "QudL10n.RightPanelLog.LOC-006497", 1),
        ("0600C63A", "Archived jump action: both rocket jump inputs and unmarked visible target.",
         "call", "::TryRightPanelTargetAction(", 1),
        ("0600CBE2", "Archived blocked charge: four original routes, actual holder and blocker names, and English fallback.",
         "call", "::TryRightPanelChargeAction(", 5),
        ("0600D41B", "Navigation and lost: original point labels and failure gates, recovery popups, NPC adjective, and directions XP.",
         "call", "::RightPanelActor(", 1),
        ("0600BBF5", "Part notices: 17 stock bindings, bilingual dance, hologram, tonic, cannon and drop cooldown; original state and visibility.",
         "call", "::RenderRightPanelDanceResult(", 1),
        ("0600BBFD", "Archived dance opponent: turn, three selected moves, phase counters, and English fallback.",
         "call", "::TryRightPanel(", 2),
        ("0600BC6D", "Campfire ingredients: 192 seeds, five names, original draw order, cleanup, and three random streams.",
         "call", "::RenderRightPanelCookingNoun(", 3),
        ("0600BCC2", "Long blades: original stance, lunge, three swipes and en garde outputs with equipment, visibility, phase, duration, movement, energy and English fallback.",
         "call", "::RenderRightPanelBlade(", 8),
        ("0600BD23", "Deployment notices: stock placement, timer and cancellation, named/empty breath, and overload ownership and visibility passed.",
         "literal", "QudL10n.ItemEquipment.Crafting.Deployment", 1),
        ("0600BD26", "Mine disarming results: native success, partial progress, automatic and manual channels, quiet NPC success and colored exceptional rewards.",
         "call", "::RightPanelBitReward(", 1),
        ("0600BD63", "Equipment inspection: seven armor rules, fourteen signed bonus lines, shield rule, five sentient attitudes, optional preferences and sort names.",
         "literal", "QudL10n.ItemEquipment.Sentient", 1),
        ("0600C073", "Ending displays: 21 stock credits, 20 summary fallbacks, score details, entombment, both confirmations, Brightsheol, exit and Coda faction verified.",
         "literal", "QudL10n.QuestJournal.ThinWorld", 1),
        ("0600C076", "Thin World: three native journal writes, five original console rows, garden name and rebirth lookup.",
         "literal", "QudL10n.Popup.XRL.World.Parts.ThinWorld.SomethingGoesWrong", 1),
        ("0600C328", "Melee abilities: original stance, berserk, bludgeon, shield resistance and phase-miss routes verified.",
         "call", "::RightPanelActor(", 1),
        ("0600C3D1", "Conk: original direction, two failures, headless target, single and multiple heads, confirmation, visibility and combat order.",
         "call", "::QudL10nConfirmConk(", 1),
        ("0600C401", "Cudgel follow-up: Demolish warnings and effect, both Backswing logs, chance, color and segment limit verified.",
         "literal", "QudL10n.RightPanelLog.LOC-005370", 1),
        ("0600C4CF", "Legacy subject routes: original Baetyl reward grant and Menacing Stare with zero, one, and two targets.",
         "call", "::RightPanelActionSubject(", 1),
        ("0600C5E9", "Ability lifecycle: gained and silent registration, cooldown and disabled branches, modern display, 21 warnings and two self-target prompts passed.",
         "literal", "QudL10n.Character.OpportuneAttacks", 1),
        ("0600C7A8", "Part notices: 17 stock bindings, bilingual dance, hologram, tonic, cannon and drop cooldown; original state and visibility.",
         "literal", "QudL10n.RightPanelLog.LOC-005641", 1),
        ("0600C8FD", "Light manipulation: original cooldown channels, singular and plural rounds, red and green misses, and no non-player miss log.",
         "call", "::RenderRightPanelLightFailure(", 2),
        ("0600CA70", "Deployment notices: stock placement, timer and cancellation, named/empty breath, and overload ownership and visibility passed.",
         "call", "::QudL10nBreathMessage(", 2),
        ("0600CB4E", "Equipment notices: stock display sites, original projector access and interaction channels, suppression amounts and visibility.",
         "call", "::QudL10nRememberLocalizedCause(", 1),
        ("0600CBB4", "Equipment notices: stock display sites, original projector access and interaction channels, suppression amounts and visibility.",
         "call", "::QudL10nRememberLocalizedCause(", 1),
        ("0600CC19", "Web and tongue: stock activation refusal, pull outcomes, hidden source, colored web placement and trap feedback.",
         "literal", "QudL10n.LOC-005997", 2),
        ("0600D0B6", "Classic ability controls and status badges, 65 native effect templates, branch values and formatting passed.",
         "call", "::QudL10nLocalizeDisplayText(", 1),
        ("0600D42F", "Cybernetics terminals: both interfaces, service and learning pages, three install rejections, stock slot and upgrade state, status reports, footer and paging.",
         "literal", "QudL10n.Character.Cybernetics", 4),
        ("0600D576", "Classic character sheet: 33 display families, exact header and gender binds, resistance colors and four original attribute purchase branches.",
         "literal", "QudL10n.LOC-006339", 7),
        ("0600D637", "Menu labels: classic mouse targets, native hold buttons, both mod-menu bindings, side categories, and modern keybinding rows.",
         "literal", "QudL10n.SystemUI.PopupControls", 2),
        ("0600FB8A", "Historic relic quest: five display fields, original identity and gates, three recovery records and two journal reports verified.",
         "literal", "QudL10n.QuestJournal.HistoricRelic", 1),
        ("0600A87C", "Equipment examination: both malfunction producers, original damage and popup order passed.",
         "call", "::RightPanelName(", 1),
        ("0600AB67", "Neutron flux: stock pour refusals, power labels, unsuitable containers, walk interrupter and world travel confirmation passed.",
         "call", "::RightPanelName(", 3),
        ("0600AB76", "Night devices: two original equipment interruptions, raw cause, charge gate and colored names.",
         "call", "::QudL10nRememberLocalizedCause(", 1),
        ("0600ABD9", "Configured combat notices: stock gas deduplication, cocoon threshold, trauma plate branches and equipment popups.",
         "literal", "QudL10n.RightPanelLog.LOC-003937", 1),
        ("0600AEB4", "Medication fields: three original inventory uses, stock Chinese defaults and English fallback.",
         "literal", "RegenMedication Default Message", 1),
        ("0600AF9B", "Receiver and charge sap: stock satellite causes, device rules, drained charge, grouped names, and log gates.",
         "literal", "QudL10n.RightPanelLog.SapCharge", 1),
        ("0600B119", "Missile picker: every bound fragment, both UI modes, five stock menu selections, cancellation, round counts, and ten invalid targeting paths.",
         "literal", "QudL10n.CombatDamage.Targeting", 66),
        ("0600B2CE", "Cold damage: seven stock producers, item identity, original order, amount, visibility channel and power guard.",
         "call", "::QudL10nTakeDamage(", 1),
        ("0600B70A", "Debug tools: touch bindings and parameters, geometry labels, stock wish rows, wish failures, and ending states.",
         "adjacent-literals", "QudL10n.DebugTools.DeferredDisplay", 1),
        ("0600B75F", "Archived taunt and reveal: sampled topic, authored topic, colored holders, stationary direction, and English fallback.",
         "call", "::RightPanelActionSubject(", 2),
        ("0600B7A9", "Creature notices: consume, both step results, nest spawn and collapse, explores and fetch, pet, chat, pickup and four temperatures verified.",
         "literal", "QudL10n.RightPanelLog.LOC-004493", 1),
        ("0600B7DD", "Receiver and charge sap: stock satellite causes, device rules, drained charge, grouped names, and log gates.",
         "literal", "QudL10n.ItemEquipment.Device.Satellite", 2),
        ("0600B845", "Equipment power: stock equip rejection/unequip, cell lock and depletion, broadcast decline, supply menu and fuel consumption.",
         "call", "::RightPanelName(", 1),
        ("0600B8C3", "Clockwork and flywheel breakage: stock visibility, charge threshold, original explosion owner and force.",
         "literal", "QudL10n.LOC-004548", 2),
        ("0600B9D6", "Power: five attached device sites, seven status variants, eight default and twenty configured switch cases, observer visibility, four access checks and powered-off display/sort.",
         "literal", "QudL10n.ItemEquipment.Device.PowerSwitch", 1),
        ("0600B9EC", "Archived power switch slots: native on/off, local and remote result order, visible device and key, and English fallback.",
         "call", "::RenderRightPanelSwitchText(", 2),
        ("0600B9FE", "Equipment power: stock equip rejection/unequip, cell lock and depletion, broadcast decline, supply menu and fuel consumption.",
         "call", "::RenderRightPanelPowerEquipment(", 1),
        ("0600BA31", "Windup: stock default and configured success/failure, popup and witness log, hidden actor, charge, energy, and unknown verb fallback.",
         "adjacent-literals", "Windup Configured action", 4),
        ("0600BAAC", "Archived taunt and reveal: sampled topic, authored topic, colored holders, stationary direction, and English fallback.",
         "call", "::RightPanelActionSubject(", 1),
        ("0600BBF0", "Part notices: 17 stock bindings, bilingual dance, hologram, tonic, cannon and drop cooldown; original state and visibility.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-004636", 1),
        ("0600AA44", "Equipment notices: stock display sites, original projector access and interaction channels, suppression amounts and visibility.",
         "literal", "QudL10n.RightPanelLog.Scene.Interactable", 1),
        ("0600AB68", "Neutron flux: stock pour refusals, power labels, unsuitable containers, walk interrupter and world travel confirmation passed.",
         "call", "::RightPanelName(", 1),
        ("0600AB7C", "Night devices: two original equipment interruptions, raw cause, charge gate and colored names.",
         "call", "::QudL10nRememberLocalizedCause(", 1),
        ("0600AEB8", "Medication fields: three original inventory uses, stock Chinese defaults and English fallback.",
         "literal", "StatBoostMedication Default Message", 1),
        ("0600B027", "Equipment power: stock equip rejection/unequip, cell lock and depletion, broadcast decline, supply menu and fuel consumption.",
         "call", "::QudL10nSkipCellSupply(", 1),
        ("0600B12B", "Archived beam rebound: actual reflection and default refraction, both actors, original path, RNG and visibility.",
         "call", "::SendRightPanelProjectileRebound(", 1),
        ("0600B310", "Armor reflection: two constructors, glass, quartz and toothed templates, two amounts and both stock origin routes.",
         "literal", "QudL10n.RightPanelLog.GlassArmorDamage", 2),
        ("0600B752", "Creature notices: consume, both step results, nest spawn and collapse, explores and fetch, pet, chat, pickup and four temperatures verified.",
         "literal", "QudL10n.RightPanelLog.Explores", 1),
        ("0600A925", "Scavenging: six native display sites and found, empty, visible, hidden, directional and journal note rendering passed.",
         "call", "::RenderRightPanelRifle(", 6),
        ("0600AEC9", "Archived tonic impact: original player and NPC target, visible item, hidden cases and damage-result order.",
         "call", "::RightPanelName(", 1),
        ("0600B203", "Archived disguise clause: native reviewed blueprint fallback, unmarked color, raw sort and English.",
         "call", "::QudL10nDisguiseTargetName(", 1),
        ("0600B76B", "Companion displays: demeanor, target, Gloaming effects, two secret types, materialization and AskName title passed.",
         "call", "::RightPanelName(", 1),
        ("0600B7AC", "Either/Or pet: thirteen original log sites, all templates, original trigger log and explode cleanup passed.",
         "call", "::TryRightPanel(", 12),
        ("0600B80B", "Device failures: stock capacitor, clockwork, flywheel and both reactor descriptions reach the existing death display.",
         "literal", "QudL10n.LOC-004518", 2),
        ("0600B846", "Archived slag notice: actual depleted cell, original destruction path, colored name and English fallback.",
         "call", "::RightPanelName(", 1),
        ("0600B8D8", "Device failures: stock capacitor, clockwork, flywheel and both reactor descriptions reach the existing death display.",
         "literal", "QudL10n.LOC-004549", 2),
        ("0600B9E2", "Archived power switch slots: native on/off, local and remote result order, visible device and key, and English fallback.",
         "call", "::RenderRightPanelSwitchText(", 3),
        ("0600B9F1", "Archived power switch slots: native on/off, local and remote result order, visible device and key, and English fallback.",
         "call", "::RenderRightPanelSwitchText(", 4),
        ("0600BA1D", "Archived vehicle socket: exact short visible vehicle, original owner and NPC gates, and English fallback.",
         "call", "::RightPanelName(", 1),
        ("0600BA75", "Ground notices: first-sight popup and log, configured text, dimensional drop probability, visibility, loot and English fallback verified.",
         "call", "::RightPanelName(", 1),
        ("0600BAAD", "Archived hiding narration: actual holder, same cell and east location, color and English fallback.",
         "call", "::RightPanelActionSubject(", 1),
        ("0600BBF3", "Archived dance step: native success counter, colored reason, nested mark and English fallback.",
         "call", "::RenderRightPanelDanceResult(", 1),
        ("0600A7E1", "Configured combat notices: stock gas deduplication, cocoon threshold, trauma plate branches and equipment popups.",
         "call", "::NativeReviewDisplay(", 1),
        ("0600A9CC", "Equipment examination: both malfunction producers, original damage and popup order passed.",
         "call", "::RightPanelName(", 1),
        ("0600AA4B", "Archived inventory conversion: actual holder, both item names, their identity and English fallback.",
         "call", "::TryRightPanelConversion(", 1),
        ("0600ABD6", "Configured combat notices: stock gas deduplication, cocoon threshold, trauma plate branches and equipment popups.",
         "call", "::NativeReviewDisplay(", 1),
        ("0600AEAB", "Medication fields: three original inventory uses, stock Chinese defaults and English fallback.",
         "literal", "HealMedication Default Message", 1),
        ("0600AEC5", "Tonic: seven original apply/eat, single stack name, player/observer, hidden, rejected, external use and native identification cases.",
         "literal", "QudL10n.ItemEquipment.Interaction.Tonic", 13),
        ("0600B046", "Equipment power: stock equip rejection/unequip, cell lock and depletion, broadcast decline, supply menu and fuel consumption.",
         "call", "::QudL10nSkipCellSupply(", 1),
        ("0600B2AA", "Heat sources: stock flame weapon and examination, ray, breath, cross flame, steam and acid spray.",
         "call", "::QudL10nTakeDamage(", 1),
        ("0600B4C6", "Cold damage: seven stock producers, item identity, original order, amount, visibility channel and power guard.",
         "call", "::QudL10nTakeDamage(", 1),
        ("0600B743", "Archived device statements: actual holder, unmarked colored names and five original outlets.",
         "call", "::TryRightPanelSimpleAction(", 1),
        ("0600B75A", "Creature notices: consume, both step results, nest spawn and collapse, explores and fetch, pet, chat, pickup and four temperatures verified.",
         "literal", "QudL10n.RightPanelLog.Fetches", 2),
        ("0600B77E", "Archived device statements: actual holder, unmarked colored names and five original outlets.",
         "call", "::TryRightPanelSimpleAction(", 2),
        ("0600B7C2", "Archived device statements: actual holder, unmarked colored names and five original outlets.",
         "call", "::TryRightPanelSimpleAction(", 2),
        ("0600B840", "Clockwork and flywheel breakage: stock visibility, charge threshold, original explosion owner and force.",
         "literal", "QudL10n.RightPanelLog.ClockworkBreakage", 1),
        ("0600B879", "Archived item and combat displays: quantum adjective, energy rack counts, both missile failures and the engulfed flight gate.",
         "literal", "QudL10n.LOC-012273", 3),
        ("0600B9B0", "Equipment power: stock equip rejection/unequip, cell lock and depletion, broadcast decline, supply menu and fuel consumption.",
         "call", "::RenderDepletedFuel(", 1),
        ("0600B9EB", "Archived power switch slots: native on/off, local and remote result order, visible device and key, and English fallback.",
         "call", "::RenderRightPanelSwitchText(", 2),
        ("0600B9FD", "Equipment power: stock equip rejection/unequip, cell lock and depletion, broadcast decline, supply menu and fuel consumption.",
         "call", "::RenderRightPanelPowerEquipment(", 1),
        ("0600BB19", "Tonic targeting: fifteen original picker/failure cases and four robot immunity cases, preserving phase, flight, inventory and popup behavior.",
         "literal", "QudL10n.LOC-004620", 2),
        ("0600BBF4", "Part notices: 17 stock bindings, bilingual dance, hologram, tonic, cannon and drop cooldown; original state and visibility.",
         "call", "::RenderRightPanelDanceResult(", 1),
        ("06009BD4", "Liquid notices: pure and mixed drinking, stock contact and soup events, pellet volume and conversion, and shared glitch names.",
         "literal", "QudL10n.RightPanelLog.LiquidProximityFrenzy", 1),
        ("06009C2D", "Part notices: 17 stock bindings, bilingual dance, hologram, tonic, cannon and drop cooldown; original state and visibility.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-003151", 1),
        ("06009CC4", "Ability lifecycle: gained and silent registration, cooldown and disabled branches, modern display, 21 warnings and two self-target prompts passed.",
         "adjacent-literals", "QudL10n.ItemEquipment.Interaction.Recoiler", 1),
        ("06009D52", "Part interactions: nine stock bindings, both supply, step and descent notices, disarm transfer, and visible or hidden implosion.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-00325", 2),
        ("06009D6D", "Configured combat notices: stock gas deduplication, cocoon threshold, trauma plate branches and equipment popups.",
         "literal", "QudL10n.RightPanelLog.TimeCubeProtection", 1),
        ("06009E20", "Travel and implants: stock gates, projector and socket ownership, transit refusals, flight cancellation and both Prowl reasons.",
         "adjacent-literals", "QudL10n.Character.CompanionAndImplants", 1),
        ("06009E53", "Item interactions: cell menu, equip failure and unequip, both ammunition branches, four recoiler failures and five rules passed.",
         "adjacent-literals", "QudL10n.ItemEquipment.Interaction.CyberneticRules", 1),
        ("06009EBC", "Archived precise teleport: original narration, actual holder and direction, separate player receipt and English fallback.",
         "call", "::RightPanelActionSubject(", 1),
        ("06009F01", "Equipment reactions: original mental protection and troll state branches; theft and medassist call sites and bilingual templates verified.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-003293", 1),
        ("06009FED", "Stasis: stock projection and cancellation, witness visibility, target refusal, and one/nearby/all-around field counts verified.",
         "adjacent-literals", "QudL10n.LOC-003310", 5),
        ("0600A04E", "Item interactions: cell menu, equip failure and unequip, both ammunition branches, four recoiler failures and five rules passed.",
         "adjacent-literals", "QudL10n.ItemEquipment.DeviceFeedback", 2),
        ("0600A0E7", "Ground notices: first-sight popup and log, configured text, dimensional drop probability, visibility, loot and English fallback verified.",
         "literal", "QudL10n.RightPanelLog.Scene.FirstSeen", 1),
        ("0600A257", "Creature notices: consume, both step results, nest spawn and collapse, explores and fetch, pet, chat, pickup and four temperatures verified.",
         "call", "::RenderRightPanelChatLine(", 5),
        ("0600A2D4", "Containment actions: stock entry, exit, and engulfment exercised player and observer output, saves, energy, visibility and tags.",
         "call", "::RenderRightPanelEnclosure(", 5),
        ("0600A2DF", "Processing: food processor, both mill paths and reclamation; quantities, visibility, colors and original RNG passed.",
         "call", "::QudPerformPreserve(", 1),
        ("0600A310", "Travel and implants: stock gates, projector and socket ownership, transit refusals, flight cancellation and both Prowl reasons.",
         "adjacent-literals", "QudL10n.WorldExploration.Obstructions", 2),
        ("0600A36B", "Processing: food processor, both mill paths and reclamation; quantities, visibility, colors and original RNG passed.",
         "adjacent-literals", "QudL10n.LOC-003466", 1),
        ("0600A3E3", "Debug tools: touch bindings and parameters, geometry labels, stock wish rows, wish failures, and ending states.",
         "adjacent-literals", "QudL10n.DebugTools.DeferredDisplay", 1),
        ("06009BDE", "Creature notices: consume, both step results, nest spawn and collapse, explores and fetch, pet, chat, pickup and four temperatures verified.",
         "literal", "QudL10n.RightPanelLog.LootOnStep", 2),
        ("06009C2F", "Archived pet and Nephal chord actions: original narration outlets, colored holders and English fallback.",
         "call", "::TryRightPanelTargetAction(", 1),
        ("06009C80", "Archived pet and Nephal chord actions: original narration outlets, colored holders and English fallback.",
         "call", "::RenderRightPanelPetAction(", 1),
        ("06009D0D", "Prepared movement: two original flee warnings preserved native trigger, threat indicator and raw reason.",
         "literal", "QudNativeReview SlowDangerousMovement PrepMessage", 2),
        ("06009D98", "Archived hermit reminder: full visible speaker, original reputation penalty, and one-off notification.",
         "call", "::RightPanelName(", 1),
        ("06009ECA", "Holographic visage: original option order, none, cancel RNG, visible and hidden NPCs, colored names and inspection reputation.",
         "literal", "QudL10n.RightPanelLog.LOC-003284", 1),
        ("06009F3C", "Item interactions: cell menu, equip failure and unequip, both ammunition branches, four recoiler failures and five rules passed.",
         "literal", "QudL10n.ItemEquipment.DeviceFeedback", 1),
        ("06009F8A", "Archived force lathe product: original failure site, visible short product, missing product and English fallback.",
         "call", "::RightPanelName(", 1),
        ("0600A003", "Archived stasis projection narration: both stock sites, colored holder, unmarked names and English.",
         "literal", "QudL10n.RightPanelLog.StasisProjection", 4),
        ("0600A245", "Archived chair failures: visible seat names, original unseating reference and English fallback.",
         "call", "::RightPanelName(", 7),
        ("0600A2D5", "Archived enclosure exits: original wrong enclosure, visible names, observer and player outcomes, and English.",
         "call", "::RenderRightPanelEnclosure(", 4),
        ("0600A04F", "Onboard recoiler imprinting: original stat collector, configured and empty destinations, and English fallback.",
         "literal", "QudL10n.LOC-008818", 2),
        ("0600A0ED", "Quest narrative: 114 stock and language-pack fields, three journal outputs, original random draws and rumor finalization.",
         "call", "::QudL10nRenderOpeningGospel(", 1),
        ("0600A1B2", "Mutation-point food: the original OnEat handler granted points before the popup, with singular, plural and silent NPC cases.",
         "literal", "QudL10n.LOC-003384", 2),
        ("0600A20A", "Archived cable failures: four stock checks, visible unmarked cable and English fallback.",
         "call", "::TryRightPanel(", 3),
        ("0600A269", "Travel and implants: stock gates, projector and socket ownership, transit refusals, flight cancellation and both Prowl reasons.",
         "literal", "QudL10n.WorldExploration.Obstructions", 1),
        ("0600A301", "Equipment notices: stock display sites, original projector access and interaction channels, suppression amounts and visibility.",
         "literal", "QudL10n.RightPanelLog.LOC-00345", 2),
        ("0600A33E", "Processing: food processor, both mill paths and reclamation; quantities, visibility, colors and original RNG passed.",
         "literal", "QudL10n.LOC-003463", 2),
        ("0600A381", "Device inspection: regeneration status and mixture, banner effect, and stock generated equipment and creature names.",
         "literal", "QudL10n.ItemEquipment.RegenTank", 3),
        ("0600A4A7", "Grenade activation: installed Chinese blueprint values for six variants, native defaults and configured fallback.",
         "call", "::TryRightPanelDeploymentMessage(", 1),
        ("06009C28", "Part notices: 17 stock bindings, bilingual dance, hologram, tonic, cannon and drop cooldown; original state and visibility.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-003150", 1),
        ("06009C57", "Creature notices: consume, both step results, nest spawn and collapse, explores and fetch, pet, chat, pickup and four temperatures verified.",
         "literal", "QudL10n.RightPanelLog.Nest.", 2),
        ("06009CAF", "Preacher: 102 native book pages and six frozen branches through original dialogue, log and particle routes.",
         "call", "::RenderRightPanel", 3),
        ("06009CE0", "Travel and implants: stock gates, projector and socket ownership, transit refusals, flight cancellation and both Prowl reasons.",
         "adjacent-literals", "QudL10n.LOC-003182", 2),
        ("06009D0F", "Prepared movement: two original flee warnings preserved native trigger, threat indicator and raw reason.",
         "adjacent-literals", "QudL10n.LOC-014340", 2),
        ("06009D6B", "Creature notices: consume, both step results, nest spawn and collapse, explores and fetch, pet, chat, pickup and four temperatures verified.",
         "adjacent-literals", "QudL10n.LOC-003256", 4),
        ("06009E09", "Implant extraction: twelve original outcome, actor, direction and visibility cases with correct loot and energy.",
         "adjacent-literals", "QudL10n.LOC-003262", 8),
        ("06009E7F", "Equipment notices: stock display sites, original projector access and interaction channels, suppression amounts and visibility.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-00327", 2),
        ("06009EEC", "Travel and implants: stock gates, projector and socket ownership, transit refusals, flight cancellation and both Prowl reasons.",
         "adjacent-literals", "QudL10n.ItemEquipment.Interaction.Teleport", 1),
        ("06009F41", "Onboard recoiler imprinting: original stat collector, configured and empty destinations, and English fallback.",
         "call", "::QudL10nPresentedRecoilerDestination(", 1),
        ("06009FEC", "Stasis: stock projection and cancellation, witness visibility, target refusal, and one/nearby/all-around field counts verified.",
         "adjacent-literals", "QudL10n.RightPanelLog.StasisEntangler", 1),
        ("0600A04C", "Onboard recoiler imprinting: original stat collector, configured and empty destinations, and English fallback.",
         "call", "::QudL10nPresentedRecoilerDestination(", 1),
        ("0600A0C7", "Archived social roles: raw title identities, duplicate translations, name builder, and English fallback.",
         "call", "::QudL10nSetTitleDisplay(", 2),
        ("0600A196", "Food and setup: 89 blueprint flavors, three stock meals, two food failures, five category cases, menu language/build labels, and both quest route terms.",
         "call", "::RenderRightPanelFoodResult(", 1),
        ("0600A1BF", "Ability cooldown: fixed and ranged values, percentage and linear reasons, minimum and native willpower branches passed.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-003385", 1),
        ("0600A20B", "Archived cable failures: four stock checks, visible unmarked cable and English fallback.",
         "call", "::TryRightPanel(", 3),
        ("0600A246", "Chair: twelve native failures, original sit and stand state, energy, named and unnamed tags and English fallback passed.",
         "adjacent-literals", "QudL10n.LOC-003417", 2),
        ("0600A2D6", "Containment actions: stock entry, exit, and engulfment exercised player and observer output, saves, energy, visibility and tags.",
         "adjacent-literals", "QudL10n.WorldExploration.Obstructions", 1),
        ("0600A30C", "Item converters: original single, stacked, split, invisible and custom-preposition outputs for all three stock machines.",
         "call", "::TryRightPanelConversion(", 2),
        ("0600A357", "Part interactions: nine stock bindings, both supply, step and descent notices, disarm transfer, and visible or hidden implosion.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-003465", 1),
        ("0600A38D", "Archived repair bay: original repair events, holder, reflexive target, visibility and English fallback.",
         "call", "::TryRightPanelTargetAction(", 1),
        ("0600A6DF", "Defibrillators: original use and dodge, armor, cardiac recurrence, visible recovery and death reason.",
         "call", "::TryRightPanelDefibrillatorNotice(", 2),
    ):
        if log.count(marker) != 2:
            continue
        total = sum(int(row["archive_count"]) for row in changes if row["stock_token"] == token
                    and row["kind"] == kind and anchor in row["first"] and row["stock_count"] == "0")
        if total != size:
            raise ValueError(f"The archived display does not match its verified method changes: {token}.")
        evidence[token] = marker
    special_deaths_marker = (r"Special deaths: \d+ fixed inputs, three typed sources, destruction, fading, reality, "
                             r"falling rocks, thirst, achievements and psyche branches with original RNG\.")
    if len(re.findall(special_deaths_marker, log)) == 2:
        for token, helper in (
            ("0600928D", "::QudL10nDieKnown("),
            ("06008B96", "::QudL10nDieKnown("),
            ("0600A951", "::QudL10nDieKnown("),
            ("0600CC44", "::QudL10nDieTargeted("),
            ("0600BB3E", "::RightPanelObliterateTemporary("),
        ):
            total = sum(int(row["archive_count"]) for row in changes if row["stock_token"] == token
                        and row["kind"] == "call" and helper in row["first"] and row["stock_count"] == "0")
            if total != 1:
                raise ValueError(f"The archived fixed death no longer matches its inspected entry: {token}.")
            evidence[token] = helper
    else:
        for token in ("060083BD", "060062FE", "06008C15"):
            evidence.pop(token, None)
    stasis_marker = "Stasis appearance: original frame, absent and supplied optional arguments, color and English fallback."
    if log.count(stasis_marker) == 2:
        total = sum(int(row["archive_count"]) for row in changes if row["stock_token"] == "0600A7CF"
                    and row["kind"] == "literal" and row["first"] == "" and row["stock_count"] == "0")
        if total != 2:
            raise ValueError("The archived stasis appearance no longer matches its two optional argument defaults.")
        evidence["0600A7CF"] = stasis_marker
    for token, pattern, kind, anchor, expected in (
        ("060036F5", r"Final diagnostics: (?:en|zh) quest exception, save error, repeated zone error and missing mod titles\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000416", 1),
        ("0600380F", r"Numeric notices verified: 30 sites, \d+ variants in \d+ methods and 1 specialized terminal site\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000455", 1),
        ("06003BC6", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-000507", 2),
        ("06002A44", r"Settings: (?:en|zh) 37 option values, native IDs, restart and save paths, modern categories and help passed\.",
         "adjacent-literals", "QudL10n.SystemUI.ControlLabels", 1),
        ("06003811", r"Fixed notices verified: \d+ sites in \d+ methods; specialized threat sites: \d+; deferred \d+\.",
         "adjacent-literals", "QudL10n.XRL.ITombAnchorSystem.AnchorCall.Message.LOC-000457", 1),
        ("0600269B", r"Map reveal fallback verified in (?:zh|en)\.",
         "call", "::RenderRightPanelReveal(", 1),
        ("060045A8", r"Classic startup menu and native save-reader checks passed in (?:en|zh)",
         "literal", "QudL10n.SystemUI.LegacyMainMenu", 31),
        ("06005FF7", r"Numeric notices verified: 30 sites, \d+ variants in \d+ methods and 1 specialized terminal site\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000859", 1),
        ("06005FFA", r"Numeric notices verified: 30 sites, \d+ variants in \d+ methods and 1 specialized terminal site\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000862", 1),
        ("060065C0", r"Stock DLL with applied Harmony patches: (?:en|zh) .+",
         "call", "::RenderRightPanelQuestNotice(", 1),
        ("06006961", r"Numeric notices verified: 30 sites, \d+ variants in \d+ methods and 1 specialized terminal site\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001012", 1),
        ("06003EA6", r"Numeric notices verified: 30 sites, \d+ variants in \d+ methods and 1 specialized terminal site\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000547", 1),
        ("06005FF8", r"Numeric notices verified: 30 sites, \d+ variants in \d+ methods and 1 specialized terminal site\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000860", 1),
        ("06005FFB", r"Numeric notices verified: 30 sites, \d+ variants in \d+ methods and 1 specialized terminal site\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000863", 1),
        ("06005C90", r"Fixed notices verified: \d+ sites in \d+ methods; specialized threat sites: \d+; deferred \d+\.",
         "adjacent-literals", "QudL10n.Popup.XRL.World.DynamicQuestsGameState.FindQuestTarget", 1),
        ("06005FF9", r"Numeric notices verified: 30 sites, \d+ variants in \d+ methods and 1 specialized terminal site\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-000861", 1),
        ("060065BE", r"Stock DLL with applied Harmony patches: (?:en|zh) .+",
         "call", "::RenderRightPanelQuestNotice(", 1),
        ("060065BF", r"Stock DLL with applied Harmony patches: (?:en|zh) .+",
         "call", "::RenderRightPanelQuestNotice(", 1),
        ("060065C1", r"Stock DLL with applied Harmony patches: (?:en|zh) .+",
         "call", "::RenderRightPanelQuestNotice(", 1),
        ("06006F55", r"Item naming: 17 menu, color, bestowal and journal templates, \d+ location and \d+ history names with original RNG, and three stock menu cases\.",
         "literal", "QudL10n.ItemEquipment.Naming", 4),
        ("06006F5B", r"Item naming: 17 menu, color, bestowal and journal templates, \d+ location and \d+ history names with original RNG, and three stock menu cases\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001242", 1),
        ("060070C8", r"Village quest: (?:zh|en) 15 verb forms, 7 plan labels, and all original quest and title branches\.",
         "call", "::RightPanelVillageQuestTemplate(", 3),
        ("06007430", r"Coda shrine: (?:zh|en) 3 original description and reveal paths\.",
         "literal", "QudL10nCodaDescriptionRaw", 2),
        ("06007A13", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001607", 1),
        ("06006F5A", r"Item naming: 17 menu, color, bestowal and journal templates, \d+ location and \d+ history names with original RNG, and three stock menu cases\.",
         "literal", "QudL10n.LOC-001237", 3),
        ("060074AA", r"Coda walls and canvas: (?:zh|en) 152 generated structures across eight original branches, optional style, copied fields and RNG\.",
         "call", "::QudL10nCaptureVillageWall(", 6),
        ("06007A02", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001595", 1),
        ("06008785", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001885", 1),
        ("06006F4A", r"Deployment names: \d+ scoped source names, \d+ mine and bomb variants, 9 configured turrets, ammo warning, and five native adjunct cases\.",
         "call", "::QudL10nTurretNameFromWeapon(", 1),
        ("06006F59", r"Item naming: 17 menu, color, bestowal and journal templates, \d+ location and \d+ history names with original RNG, and three stock menu cases\.",
         "literal", "QudL10n.ItemEquipment.Naming", 8),
        ("060074A9", r"Coda walls and canvas: (?:zh|en) 152 generated structures across eight original branches, optional style, copied fields and RNG\.",
         "literal", "QudL10nCodaCanvasRaw", 1),
        ("0600757B", r"Fixed notices verified: \d+ sites in \d+ methods; specialized threat sites: \d+; deferred \d+\.",
         "adjacent-literals", "QudL10n.XRL.World.Quests.LandingPadsSystem.SlynthQuestWish.Message.LOC-001550", 1),
        ("06007737", r"Tinkering displays: (?:zh|en) \d+ native scenarios and menu XML\.",
         "call", "::get_QudL10nSchematicName(", 1),
        ("060079FD", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001590", 1),
        ("0600877F", r"Status feedback: \d+ stock scenarios, 14 particle bindings, saves, immunity, durations and reversal passed\.",
         "adjacent-literals", "QudL10n.Character.StatusFeedback", 2),
        ("06008B86", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-002195", 2),
        ("06008BCD", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.RightPanelLog.PoisonStatus", 1),
        ("06008BEE", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "adjacent-literals", "QudL10n.LOC-002249", 2),
        ("06008CA5", r"Status feedback: \d+ stock scenarios, 14 particle bindings, saves, immunity, durations and reversal passed\.",
         "adjacent-literals", "QudL10n.Character.StatusFeedback", 1),
        ("06008CD7", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-002326", 2),
        ("06008D25", r"Status feedback: \d+ stock scenarios, 14 particle bindings, saves, immunity, durations and reversal passed\.",
         "adjacent-literals", "QudL10n.Character.StatusFeedback", 2),
        ("06008D6D", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-002348", 2),
        ("06008DEE", r"Stuck displays: (?:zh|en) native detail, name tags, invalidation, movement, posture, particles and escape log\.",
         "adjacent-literals", "QudL10n.LOC-014641", 1),
        ("06008E08", r"Status feedback: \d+ stock scenarios, 14 particle bindings, saves, immunity, durations and reversal passed\.",
         "adjacent-literals", "QudL10n.Character.StatusFeedback", 1),
        ("06008E24", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-002412", 3),
        ("06008E3B", r"Status feedback: \d+ stock scenarios, 14 particle bindings, saves, immunity, durations and reversal passed\.",
         "adjacent-literals", "QudL10n.Character.StatusFeedback", 1),
        ("06008EC3", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002450", 1),
        ("06008F86", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-002486", 2),
        ("0600893F", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-001991", 1),
        ("06008B11", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-002158", 2),
        ("06008B6C", r"Status feedback: \d+ stock scenarios, 14 particle bindings, saves, immunity, durations and reversal passed\.",
         "adjacent-literals", "QudL10n.Character.StatusFeedback", 1),
        ("06008BBD", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.RightPanelLog.PoisonStatus", 1),
        ("06008C19", r"Reality contest: (?:zh|en) 26 stock cases and three archived lower-bound frames\.",
         "adjacent-literals", "QudL10n.LOC-002262", 6),
        ("06008CA6", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002319", 1),
        ("06008DA2", r"Fixed notices verified: \d+ sites in \d+ methods; specialized threat sites: \d+; deferred \d+\.",
         "adjacent-literals", "QudL10n.Popup.XRL.World.Effects.SphynxSalt_Tonic.ApplyOverdose", 2),
        ("06008DD8", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.RightPanelLog.PoisonStatus", 1),
        ("06008E0D", r"Status feedback: \d+ stock scenarios, 14 particle bindings, saves, immunity, durations and reversal passed\.",
         "adjacent-literals", "QudL10n.Character.StatusFeedback", 2),
        ("06008E6D", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-002439", 2),
        ("06008ED6", r"Fixed notices verified: \d+ sites in \d+ methods; specialized threat sites: \d+; deferred \d+\.",
         "adjacent-literals", "QudL10n.Popup.XRL.World.Effects.Ubernostrum_Tonic.FireEvent", 2),
        ("06008952", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-001996", 2),
        ("06008A7E", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LifeDrainActions", 1),
        ("06008B08", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-002152", 2),
        ("06008B12", r"Fixed notices verified: \d+ sites in \d+ methods; specialized threat sites: \d+; deferred \d+\.",
         "adjacent-literals", "QudL10n.XRL.World.Effects.Meditating.Remove.Message", 2),
        ("06008B7F", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-002190", 2),
        ("06008BC5", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.RightPanelLog.PoisonStatus", 1),
        ("06008BE1", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "call", "::QudL10nProneTargetMessage(", 2),
        ("06008C9B", r"Fixed notices verified: \d+ sites in \d+ methods; specialized threat sites: \d+; deferred \d+\.",
         "adjacent-literals", "QudL10n.Popup.XRL.World.Effects.Salve_Tonic.FireEvent", 2),
        ("06008CD6", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-002321", 2),
        ("06008D10", r"Status feedback: \d+ stock scenarios, 14 particle bindings, saves, immunity, durations and reversal passed\.",
         "adjacent-literals", "QudL10n.Character.StatusFeedback", 2),
        ("06008DB1", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-002364", 2),
        ("06008DDF", r"Fixed notices verified: \d+ sites in \d+ methods; specialized threat sites: \d+; deferred \d+\.",
         "adjacent-literals", "QudL10n.XRL.World.Effects.Stressed.Remove.Message.LOC-002379", 1),
        ("06008DFF", r"Stuck displays: (?:zh|en) native detail, name tags, invalidation, movement, posture, particles and escape log\.",
         "call", "::RenderRightPanelStuck(", 2),
        ("06008E1E", r"Status feedback: \d+ stock scenarios, 14 particle bindings, saves, immunity, durations and reversal passed\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002406", 1),
        ("06008E77", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-002444", 2),
        ("060098F1", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-002904", 2),
        ("06009935", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "adjacent-literals", "QudL10n.LOC-002925", 2),
        ("06009982", r"DidX: \d+ stock sites and rendered outputs\.",
         "call", "::QudL10nExplosionMessage(", 2),
        ("060099E0", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "adjacent-literals", "QudL10n.LOC-003014", 2),
        ("0600928E", r"Damage deaths: \d+ stock built-in inputs, \d+ blueprint branches, 2 health fallbacks, copy source, recovery, journal, score and companion channels\.",
         "call", "::QudL10nFallbackJournal(", 2),
        ("0600984D", r"Melee notices: \d+ stock attacks with unchanged damage events, original visibility, rolls, colors and interruptions\.",
         "literal", "QudL10n.RightPanelLog.MeleeHit", 1),
        ("06009873", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "adjacent-literals", "QudL10n.LOC-002875", 2),
        ("060098F0", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-002899", 2),
        ("06009927", r"Fixed notices verified: \d+ sites in \d+ methods; specialized threat sites: \d+; deferred \d+\.",
         "adjacent-literals", "QudL10n.XRL.World.Parts.GiantClamProperties.Teleport", 2),
        ("060099C1", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002993", 2),
        ("06009A52", r"DidX: \d+ stock sites and rendered outputs\.",
         "call", "::QudL10nExplosionMessage(", 2),
        ("06009A9C", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-003080", 1),
        ("06009AF7", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-003102", 2),
        ("0600983B", r"Melee guards: \d+ stock shield and reach scenarios with original chance, signed AV, stun duration and display order\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-002852", 1),
        ("06009848", r"Melee guards: \d+ stock shield and reach scenarios with original chance, signed AV, stun duration and display order\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-00285", 2),
        ("060098D6", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "adjacent-literals", "QudL10n.LOC-002894", 2),
        ("06009949", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-002930", 2),
        ("06009A34", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "adjacent-literals", "QudL10n.LOC-003020", 2),
        ("06009A87", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "adjacent-literals", "QudL10n.LOC-003074", 2),
        ("0600BCE5", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.RightPanelLog.LOC-004911", 1),
        ("0600C4C1", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.LOC-005411", 2),
        ("0600C6A3", r"Repair displays: (?:zh|en) \d+ native branches, original choices, qualifying conditions, effects and color\.",
         "call", "::RightPanelTinkerItem(", 1),
        ("0600C6A6", r"Repair displays: (?:zh|en) \d+ native branches, original choices, qualifying conditions, effects and color\.",
         "call", "::RightPanelTinkerItem(", 1),
        ("0600D4AB", r"Vendor trade: (?:zh|en) \d+ original service and menu scenarios\.",
         "literal", "QudL10n Vendor Action", 6),
        ("0600CCE8", r"Archived unretained charge: self, player and actual item slots, color and English fallback\.",
         "literal", "QudL10n.LOC-006075", 2),
        ("0600CB09", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.LOC-005887", 2),
        ("0600CB57", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "call", "::QudL10nEmitUnconditionally(", 1),
        ("0600CBAA", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "literal", "IrisdualBeam refract message", 2),
        ("0600CC01", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.LOC-005984", 3),
        ("0600D4D6", r"Inventory and equipment: (?:zh|en) native labels, tabs, numeric rows, filter, categories and body slots passed\.",
         "literal", "QudL10n.ItemEquipment.Inventory", 13),
        ("0600D638", r"Final diagnostics: (?:zh|en) quest exception, save error, repeated zone error and missing mod titles\.",
         "literal", "QudL10n.RightPanelLog.LoadError", 1),
        ("0600D66F", r"Crafting actions: (?:zh|en) \d+ stock requirement and output scenarios\.",
         "call", "System.Collections.Generic.List`1<System.String>::Add(", 1),
        ("0600BCE6", r"DidX: \d+ stock sites and rendered outputs\.",
         "call", "::RightPanelWithoutMark(", 1),
        ("0600C4C2", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.LOC-005413", 2),
        ("0600C6A4", r"Repair displays: (?:zh|en) \d+ native branches, original choices, qualifying conditions, effects and color\.",
         "call", "::RightPanelBitReward(", 1),
        ("0600C772", r"Body displays: (?:zh|en) five equipment and body slot scenarios\.",
         "literal", "QudL10n.Character.Gigantism", 1),
        ("0600C3F4", r"DidX: \d+ stock sites and rendered outputs\.",
         "call", "::QudL10nSlamDestroyed(", 2),
        ("0600C6A7", r"Repair displays: (?:zh|en) \d+ native branches, original choices, qualifying conditions, effects and color\.",
         "call", "::TryRightPanelTargetAction(", 1),
        ("0600CB31", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.LOC-005894", 2),
        ("0600CB79", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "literal", "QudL10n.LOC-005916", 2),
        ("0600CC0F", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.LOC-005992", 2),
        ("0600D3E1", r"Classic interface: (?:zh|en) native sidebar columns, dates, 14 command categories, 201 command labels, and five dynamic key prompts passed\.",
         "literal", "QudL10n.SystemUI.Sidebar", 20),
        ("0600D4C4", r"Fixed notices verified: \d+ sites in \d+ methods; specialized threat sites: \d+; deferred \d+\.",
         "literal", "QudL10n.Equipment.EmptySlot", 1),
        ("0600D4EA", r"Classic journal controls, naming and editing verified in (?:zh|en)\.",
         "literal", "QudL10n.QuestJournal.Journal", 4),
        ("0600D57A", r"Mutation workflow: (?:zh|en) stock popup branches and point consumption, picker and record bindings, rank sources and history substitutions passed\.",
         "literal", "QudL10n.Character.Mutations", 6),
        ("0600D66D", r"Schematic rows: (?:zh|en) 5 output samples and 4 original UI sites\.",
         "call", "::get_QudL10nSchematicName(", 3),
        ("0600CBAD", r"DidX: \d+ stock sites and rendered outputs\.",
         "call", "::QudL10nEmitUnconditionally(", 1),
        ("0600BD11", r"Deployment names: \d+ scoped source names, \d+ mine and bomb variants, 9 configured turrets, ammo warning, and five native adjunct cases\.",
         "call", "::QudL10nMarkMineState(", 2),
        ("0600C64F", r"Kickback: \d+ stock phase, resistance, movement, visibility and perspective scenarios passed\.",
         "call", "::RenderRightPanelKickback(", 9),
        ("0600C69B", r"Repair displays: (?:zh|en) \d+ native branches, original choices, qualifying conditions, effects and color\.",
         "call", "::RightPanelTinkerItem(", 6),
        ("0600C6A5", r"Repair displays: (?:zh|en) \d+ native branches, original choices, qualifying conditions, effects and color\.",
         "call", "::RightPanelTinkerItem(", 1),
        ("0600C707", r"Mutation workflow: (?:zh|en) stock popup branches and point consumption, picker and record bindings, rank sources and history substitutions passed\.",
         "literal", "QudL10n.Character.MutationRank", 1),
        ("0600CAFA", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.LOC-005882", 2),
        ("0600CBA5", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "call", "::QudL10nEmitUnconditionally(", 1),
        ("0600CBE7", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.LOC-005979", 2),
        ("0600CCB4", r"Numeric notices verified: 30 sites, \d+ variants in \d+ methods and 1 specialized terminal site\.",
         "literal", "QudL10n.RightPanelLog.LOC-006046", 1),
        ("0600CD66", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.LOC-006128", 2),
        ("0600D3E4", r"Classic interface: (?:zh|en) native sidebar columns, dates, 14 command categories, 201 command labels, and five dynamic key prompts passed\.",
         "literal", "QudL10n.SystemUI.Sidebar", 1),
        ("0600D4C5", r"Inventory and equipment: (?:zh|en) native labels, tabs, numeric rows, filter, categories and body slots passed\.",
         "literal", "QudL10n.ItemEquipment.Equipment", 11),
        ("0600D4F2", r"Classic interface: (?:zh|en) native sidebar columns, dates, 14 command categories, 201 command labels, and five dynamic key prompts passed\.",
         "literal", "QudL10n.SystemUI.KeyMapping", 14),
        ("0600D57C", r"Mutation workflow: (?:zh|en) stock popup branches and point consumption, picker and record bindings, rank sources and history substitutions passed\.",
         "call", "::RightPanelMutationGospel(", 1),
        ("0600D5D7", r"Settings: (?:zh|en) 37 option values, native IDs, restart and save paths, modern categories and help passed\.",
         "literal", "QudL10n.SystemUI.Options", 9),
        ("0600D66E", r"Crafting actions: (?:zh|en) \d+ stock requirement and output scenarios\.",
         "call", "::get_QudL10nSchematicName(", 1),
        ("0600A7A0", r"Data disk: (?:zh|en) 16 stock display, skill and learning scenarios\.",
         "adjacent-literals", "QudL10n.LOC-007862", 1),
        ("0600AA42", r"Repair displays: (?:zh|en) \d+ native branches, original choices, qualifying conditions, effects and color\.",
         "literal", "QudL10n.ItemEquipment.StockDeviceAction", 2),
        ("0600ACFA", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.LOC-003994", 2),
        ("0600AEC6", r"DidX: \d+ stock sites and rendered outputs\.",
         "call", "::TryRightPanelTargetAction(", 1),
        ("0600B133", r"Missile notices verified: \d+ message spans, consumer arguments, two outcome producers, targeting, directions and fallback\.",
         "call", "::TryRightPanelEmission(", 3),
        ("0600B74E", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "call", "::EmitRightPanelSimpleTargetAction(", 1),
        ("0600A7A2", r"Data disk: (?:zh|en) 16 stock display, skill and learning scenarios\.",
         "call", "::get_QudL10nSchematicName(", 1),
        ("0600AC6E", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.LOC-003963", 2),
        ("0600AD80", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "literal", "QudL10n.LOC-004014", 2),
        ("0600B70B", r"DidX: \d+ stock sites and rendered outputs\.",
         "call", "::RightPanelWithoutMark(", 1),
        ("0600AB72", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.LOC-003889", 2),
        ("0600ACA0", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.LOC-003982", 2),
        ("0600AEF3", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.LOC-004137", 2),
        ("0600B131", r"Missile notices verified: \d+ message spans, consumer arguments, two outcome producers, targeting, directions and fallback\.",
         "call", "::RightPanelMissileSource(", 21),
        ("0600BA30", r"Tinkering displays: (?:zh|en) \d+ native scenarios and menu XML\.",
         "literal", "QudL10n.ItemEquipment.StockDeviceAction", 1),
        ("0600BA7F", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.LOC-004605", 2),
        ("06009C63", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "adjacent-literals", "QudL10n.LOC-003160", 4),
        ("06009CE9", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "adjacent-literals", "QudL10n.RightPanelLog.RunOver", 3),
        ("06009F88", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "adjacent-literals", "QudL10n.LOC-003299", 2),
        ("0600A1AB", r"Numeric notices verified: 30 sites, \d+ variants in \d+ methods and 1 specialized terminal site\.",
         "adjacent-literals", "QudL10n.RightPanelLog.LOC-003383", 1),
        ("0600A1D1", r"Fixed notices verified: \d+ sites in \d+ methods; specialized threat sites: \d+; deferred \d+\.",
         "adjacent-literals", "QudL10n.Popup.XRL.World.Parts.TeleportOnEat.FireEvent", 1),
        ("0600A21C", r"Sleep interaction and firefighting warnings: stock branches, menu options, names, and durations passed in (?:zh|en)\b",
         "literal", "QudL10n.ItemEquipment.Sleep", 11),
        ("06009CDB", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "literal", "QudL10n.LOC-003180", 2),
        ("06009D65", r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.",
         "literal", "QudL10n.LOC-003255", 2),
        ("06009E31", r"DidX: \d+ stock sites and rendered outputs\.",
         "literal", "QudL10n.LOC-003266", 2),
        ("06009E5F", r"Custom visage: \d+ native faction selector paths preserved option order and cancel RNG\.",
         "literal", "QudL10n.LOC-013748", 1),
        ("06009E4C", r"DidX: \d+ stock sites and rendered outputs\.",
         "adjacent-literals", "QudL10n.LOC-003269", 2),
        ("0600A2C6", r"Enclosure inspection: (?:zh|en) 23 rules, ordered branches, original signed values, liquid and custom fallback passed\.",
         "literal", "QudL10n.ItemEquipment.Enclosure", 21),
    ):
        if len(re.findall(pattern, log)) == 2:
            actual = sum(int(row["archive_count"]) for row in changes if row["stock_token"] == token
                         and row["kind"] == kind and anchor in row["first"] and row["stock_count"] == "0")
            if actual != expected:
                raise ValueError(f"The archived display no longer matches its bilingual receipts: {token}.")
            evidence[token] = anchor
    if log.count("Hero titles: ") != 2:
        evidence.pop("06003DD6", None)
    selected_ability_markers = (
        "Ability lifecycle: gained and silent registration, cooldown and disabled branches, modern display, 21 warnings and two self-target prompts passed.",
        "Ability and status: original name replacer, all exact ability resources, field guards, dynamic bindings, modern panels and legacy effects book passed.",
    )
    if all(log.count(marker) == 2 for marker in selected_ability_markers):
        hud_anchors = (("adjacent-literals", "QudL10n.SystemUI.ControlLabels"), ("call", "::QudL10nAbilityName("))
        for kind, anchor in hud_anchors:
            actual = sum(int(row["archive_count"]) for row in changes if row["stock_token"] == "0600035F"
                         and row["kind"] == kind and anchor in row["first"] and row["stock_count"] == "0")
            if actual != 1:
                raise ValueError("The archived HUD no longer matches its inspected empty and selected ability labels.")
        evidence["0600035F"] = selected_ability_markers[0]
    prepared_movement_marker = r"Status feedback: \d+ stock scenarios, 14 particle bindings, saves, immunity, durations and reversal passed\."
    if len(re.findall(prepared_movement_marker, log)) == 2:
        total = sum(int(row["archive_count"]) for row in changes if row["stock_token"] == "06009D0A"
                    and row["kind"] == "adjacent-literals" and row["first"] == "QudL10n.LOC-007767" and row["stock_count"] == "0")
        if total != 3:
            raise ValueError("The archived prepared movement messages no longer match the three inspected branches.")
        evidence["06009D0A"] = "蓄势移动的普通、吞食和可能吞食分支，原方向和联结门控。"
    data_disk_marker = "16 stock display, skill and learning scenarios."
    if all(log.count(f"Data disk: {lang} {data_disk_marker}") == 1 for lang in ("en", "zh")):
        for token, kind, anchor, expected in (
            ("0600A7A6", "adjacent-literals", "QudL10n DataDisk Skill Fallback", 3),
            ("0600A79F", "call", "::get_QudL10nSchematicName(", 2),
        ):
            actual = sum(int(row["archive_count"]) for row in changes if row["stock_token"] == token
                         and row["kind"] == kind and anchor in row["first"] and row["stock_count"] == "0")
            if actual != expected:
                raise ValueError(f"The archived data disk no longer matches its inspected outputs: {token}.")
            evidence[token] = data_disk_marker
    if log.count(INITIAL_DEATH_JOURNAL_PROBE) == 2:
        definitions = inventory / "DLL代码变更清单.csv"
        if signed.get("inventory_sha256") != digest(definitions) or not any(
            row["stock_token"] == "06003730" and row["signature"] == "System.Void XRL.XRLGame::CreateNewGame()!0"
            and (row["stock_il_count"], row["patched_il_count"]) == ("75", "80") for row in csv_rows(definitions)
        ):
            raise ValueError("The archive no longer matches the inspected new-game death reason snapshot.")
        evidence["06003730"] = INITIAL_DEATH_JOURNAL_PROBE
    settings_values_probe = "37 option values, native IDs, restart and save paths, modern categories and help passed."
    if all(log.count(f"Settings: {lang} {settings_values_probe}") == 1 for lang in ("en", "zh")):
        if not any(row["stock_token"] == "06002A55" and row["kind"] == "call"
                   and row["first"].startswith("System.Collections.Generic.IEnumerable`1<!!1> System.Linq.Enumerable::Select<")
                   and row["stock_count"] == "0" and row["archive_count"] == "1" for row in changes):
            raise ValueError("The archived option value projection no longer uses the inspected original option indices.")
        evidence["06002A55"] = settings_values_probe
    markov_voice_probe = "four stock dialogue renderers and 64 seeded dialogue samples."
    if all(log.count(f"Markov dialogue: {lang} {markov_voice_probe}") == 1 for lang in ("en", "zh")):
        for token, callee in (
            ("0600D260", "NativeReviewMarkovLine::AddNoise("),
            ("0600D261", "PostProcessors/<>c__DisplayClass115_0__QudL10n::.ctor("),
            ("0600D264", "PostProcessors/<>c__DisplayClass118_0__QudL10n::.ctor("),
        ):
            if not any(row["stock_token"] == token and row["kind"] == "call" and callee in row["first"]
                       and row["stock_count"] == "0" and row["archive_count"] == "1" for row in changes):
                raise ValueError(f"The archived Markov voice no longer matches its inspected output: {token}.")
            evidence[token] = markov_voice_probe
    frog_voice_probe = "Archived frog voice: reviewed pool, original nine-percent draws, protected spans and fallback."
    if log.count(frog_voice_probe) == 2:
        definitions = inventory / "DLL代码变更清单.csv"
        if signed.get("inventory_sha256") != digest(definitions) or not any(
            row["kind"] == "method" and row["change"] == "added" and row["patched_il_count"] == "14"
            and "PostProcessors/<>c__QudL10n::<Frog>b__117_0(" in row["signature"] for row in csv_rows(definitions)
        ):
            raise ValueError("The archived frog filter no longer delegates to the audited reviewed pool.")
        evidence["0600D263"] = frog_voice_probe
    spice_rng_probes = (
        "Recipes verified: 16 patterns, original names, tiles and colors, three random streams, and manual names.",
        "Annal and meal spice: 16 original call sites, 336 annal samples, 48 meals and both abdication branches.",
    )
    if all(log.count(marker) == 2 for marker in spice_rng_probes) and log.count("Hero titles: ") == 2:
        definitions = inventory / "DLL代码变更清单.csv"
        if signed.get("inventory_sha256") != digest(definitions):
            raise ValueError("The scoped spice random source needs the verified method and field inventory.")
        entries = csv_rows(definitions)
        spice_context = "XRL.World.Text.Delegates.SpiceContext"
        random_fields = {row["signature"] for row in entries if row["kind"] == "field" and row["change"] == "added"
                         and row["declaring_type"] == spice_context and "Random" in row["signature"]}
        if random_fields != {f"System.Random {spice_context}::{field}" for field in ("RecipeNameRandom", "ReviewedNameRandom")} or not any(
            row["stock_token"] == "0600D2C9" and (row["stock_il_count"], row["patched_il_count"]) == ("23", "34")
            for row in entries
        ):
            raise ValueError("The scoped spice random source no longer has its two inspected overrides.")
        evidence["0600D2C9"] = "食谱、英雄称号和历史纪事的独立随机源在真实扩展调用处覆盖，并保留常规随机流。"
    for token, marker, callee in (
        ("0600EA79", "Body displays: {lang} five equipment and body slot scenarios.", "::QudL10nSlotKeyForDisplay("),
        ("060004F0", "Classic startup menu and native save-reader checks passed in {lang}", "::SystemSaveTime("),
        ("0600967E", "Eskhind sonnet [{lang}]:", "::PresentCachedSonnet("),
        ("060066B0", "Equipment stats [{lang}/standalone]:", "LanguageLoader::get_ActiveLanguage("),
    ):
        if all(log.count(marker.format(lang=lang)) == 1 for lang in ("en", "zh")):
            if not any(row["stock_token"] == token and row["kind"] == "call" and callee in row["first"]
                       and row["stock_count"] == "0" and row["archive_count"] == "1" for row in changes):
                raise ValueError(f"The archived body or save display no longer calls the inspected projection: {token}.")
            evidence[token] = marker.format(lang="en/zh")
    if "06004547" in evidence and log.count("Autowalk named obstacle: both original producer bindings") != 2:
        evidence.pop("06004547")
    if log.count(" fixed inputs, three typed sources, destruction, fading, reality, falling rocks, thirst, achievements and psyche branches with original RNG.") == 2:
        for token, death in (("0600A78C", "6d79cf7db482d90f"), ("0600B0F9", "144cca4f0de83d21")):
            if not any(row["kind"] == "literal" and row["first"] == death and row["stock_count"] == "0"
                       and row["archive_count"] == "1" for row in changes if row["stock_token"] == token):
                raise ValueError(f"The archived death producer no longer matches the inspected source: {token}.")
            evidence[token] = "原死亡原因由现通用死亡呈现查原精确模板。"
    spread_pax_start = "Spread Klanq generation: 128 stock seeds, both starts, every depth and place title in the log and completion."
    if log.count(spread_pax_start) == 2:
        operands = [(row["kind"], row["first"], row["stock_count"], row["archive_count"]) for row in changes
                    if row["stock_token"] == "06006E16"]
        if len(operands) != 1 or operands[0][0] != "call" or operands[0][2:] != ("3", "1") or "PaxQuestStep>::get_Item(" not in operands[0][1]:
            raise ValueError("Spread Klanq no longer uses the same inspected original step reference.")
        evidence["06006E16"] = "复用同一任务步骤引用，标题、正文和存档任务身份沿原版调用。"
    if "06002141" in evidence and not all(log.count(marker) == 2 for marker in (
        HISTORY_VOCABULARY_ARCHIVE_PROBE,
        "Annal and meal spice: 16 original call sites, 336 annal samples, 48 meals and both abdication branches.",
        "Faction gossip: 27 stories and 26 anonymous actors rendered through the original generators and matched RNG draws.",
    )):
        evidence.pop("06002141")
    for token, pattern, callee, expected in (
        ("0600A071", r"Hero titles: \d+ original combinations, six stock pools, 96 Godhed draws, \d+ projected\.", "::PresentDialogueRole(", 2),
        ("0600436B", r"Native parameters: \d+ scoped resources, conversion and language filtering\.", "::QudL10nStoreScopedString(", 1),
        ("0600436D", r"Native parameters: \d+ scoped resources, conversion and language filtering\.", "::QudL10nStoreScopedString(", 1),
    ):
        if len(re.findall(pattern, log)) == 2:
            actual = sum(int(row["archive_count"]) for row in changes if row["stock_token"] == token
                         and row["kind"] == "call" and callee in row["first"] and row["stock_count"] == "0")
            if actual != expected:
                raise ValueError(f"The archived resource reader no longer matches the inspected output: {token}.")
            evidence[token] = callee
    trade_category_marker = "both filtering modes, original filter keys, rows, colors and sort labels."
    if all(log.count(f"Trade categories: {lang} {trade_category_marker}") == 1 for lang in ("en", "zh")):
        if not any(row["stock_token"] == "06002D16" and row["kind"] == "call"
                   and "System.Func`2<System.String,System.String>::.ctor(" in row["first"]
                   and row["stock_count"] == "0" and row["archive_count"] == "1" for row in changes):
            raise ValueError("The archived trade screen no longer uses the inspected display formatter.")
        evidence["06002D16"] = trade_category_marker
        if sum(int(row["archive_count"]) for row in changes if row["stock_token"] == "0600D4A9"
               and row["kind"] == "call" and "Physics/Categories::GetDisplayName(" in row["first"] and row["stock_count"] == "0") != 2:
            raise ValueError("The archived classic trade screen no longer matches its two inspected category lookups.")
        evidence["0600D4A9"] = trade_category_marker
        filter_anchors = (("literal", "QudL10n.SystemUI.Filters", 2), ("literal", "QudL10n.ItemEquipment.ModFilter", 1))
        for kind, anchor, expected in filter_anchors:
            actual = sum(int(row["archive_count"]) for row in changes if row["stock_token"] == "06002E9E"
                         and row["kind"] == kind and row["first"] == anchor and row["stock_count"] == "0")
            if actual != expected:
                raise ValueError("The archived trade filter button no longer matches its inspected caption and tooltip.")
        evidence["06002E9E"] = trade_category_marker
    village_finish_marker = "15 verb forms, 7 plan labels, and all original quest and title branches."
    if all(log.count(f"Village quest: {lang} {village_finish_marker}") == 1 for lang in ("en", "zh")):
        finish_anchors = (("literal", "QudL10nQuestActionKey", 1), ("literal", "QudL10nQuestActionText", 1),
                          ("call", "::QudL10nQuestNarrative(", 2))
        for kind, anchor, expected in finish_anchors:
            actual = sum(int(row["archive_count"]) for row in changes if row["stock_token"] == "0600F344"
                         and row["kind"] == kind and anchor in row["first"] and row["stock_count"] == "0")
            if actual != expected:
                raise ValueError("The archived village quest completion no longer matches its inspected journal outputs.")
        evidence["0600F344"] = village_finish_marker
    for token, prefix, tail, callee in (
        ("0600768A", "Golem incantations: ", r" \d+ stock entries across four conditions\.", "::QudL10nIncantationText("),
        ("0600768E", "Golem incantations: ", r" \d+ stock entries across four conditions\.", "::QudL10nCreateIncantation("),
        ("06008DF0", "Stuck displays: ", r" native detail, name tags, invalidation, movement, posture, particles and escape log\.", "::QudLocalizeStuckState("),
        ("06008DFB", "Stuck displays: ", r" native detail, name tags, invalidation, movement, posture, particles and escape log\.", "::NativeReviewGrabbedDisplay("),
        ("06002644", "Player turn: ", r" 45 stock labels, seed popup arguments, movement order and status, tutorial control ID and pocket dimension lookup passed\.", "::get_QudL10nMehmetOptionId("),
    ):
        if all(len(re.findall(re.escape(prefix + lang) + tail, log)) == 1 for lang in ("en", "zh")):
            if not any(row["stock_token"] == token and row["kind"] == "call" and callee in row["first"]
                       and row["stock_count"] == "0" and row["archive_count"] == "1" for row in changes):
                raise ValueError(f"The archived display no longer calls the inspected native adapter: {token}.")
            evidence[token] = prefix.rstrip()
    deployment_marker = r"Deployment names: \d+ scoped source names, \d+ mine and bomb variants, 9 configured turrets, ammo warning, and five native adjunct cases\."
    if len(re.findall(deployment_marker, log)) == 2:
        if sum(int(row["archive_count"]) for row in changes if row["stock_token"] == "0600BD12"
               and row["kind"] == "adjacent-literals" and row["first"] == "QudL10n.LOC-008124" and row["stock_count"] == "0") != 1:
            raise ValueError("The archived disarmed mine description no longer matches its inspected frame.")
        evidence["0600BD12"] = "原已解除引信地雷检视，沿用触发条件、正文和原顺序。"
        if sum(int(row["archive_count"]) for row in changes if row["stock_token"] == "06006F4D" and row["kind"] == "call"
               and "::QudL10nTurretNameFromWeapon(" in row["first"] and row["stock_count"] == "0") != 1:
            raise ValueError("The archived turret naming wrapper no longer matches its verified display path.")
        evidence["06006F4D"] = "炮塔沿原名和物件来源选择九种配置标签。"
        if sum(int(row["archive_count"]) for row in changes if row["stock_token"] == "0600C68E"
               and row["kind"] == "call" and "::SetStringProperty(" in row["first"] and row["stock_count"] == "0") != 4:
            raise ValueError("The archived bomb producer no longer matches its verified display bindings.")
        evidence["0600C68E"] = "原造炸弹名称出口保留源蓝图、原名及颜色，使用同一带计时/拆除状态的展示查表。"
    loading_probe = "Loading: cache-independent labels, original progress buffer, nested save status, missing save and original language option."
    if log.count(loading_probe) == 2:
        for token in ("06006429", "0600642B", "0600642D", "060064BE", "0600653A", "060090ED"):
            if sum(int(row["archive_count"]) for row in changes if row["stock_token"] == token
                   and row["kind"] == "call" and "::QudL10nLoadTask(" in row["first"] and row["stock_count"] == "0") != 1:
                raise ValueError(f"The archived loading label does not match the verified native caller: {token}.")
            evidence[token] = loading_probe
    if sum(int(row["archive_count"]) for row in changes if row["stock_token"] == "06006A5D"
           and row["kind"] == "call" and "<SetMouseMoveAutoexploreSeeds>g__Check|267_0__QudL10n" in row["first"]
           and row["stock_count"] == "0") != 4:
        raise ValueError("The archived autoexplore helper no longer matches the four inspected calls.")
    evidence["06006A5D"] = "原自动探索方法等价，编译器仅合并等价的提前返回。"
    token = "06006A5E"
    helpers = {(row["first"].split("g__", 1)[1].split("|", 1)[0], int(row["archive_count"]))
               for row in changes if row["stock_token"] == token and row["kind"] == "call"
               and "<SetInfluenceAutoexploreSeeds>g__" in row["first"] and row["stock_count"] == "0"}
    if helpers != {("ValidCell", 2), ("ValidObject", 2)}:
        raise ValueError("The archived influence autoexplore validators no longer match their inspected calls.")
    evidence[token] = "原影响图自动探索方法和两个判定辅助归一化等价。"
    token = "06006CC6"
    if sum(int(row["archive_count"]) for row in changes if row["stock_token"] == token and row["kind"] == "call"
           and "<PaintCrystalWall>g__check|272_0__QudL10n" in row["first"] and row["stock_count"] == "0") != 21:
        raise ValueError("The archived crystal wall no longer matches the twenty-one inspected calls.")
    evidence[token] = "原晶体墙逻辑和检查辅助等价，归档只生成了不同的辅助成员标识。"
    reset_probe = "Last wishes: 12 corpus progress outputs, named objects and rewards, Sultan sample, mutation failures, dance, achievements and autoexplore reset."
    if log.count(reset_probe) == 2:
        definitions = inventory / "DLL代码变更清单.csv"
        if signed.get("inventory_sha256") != digest(definitions) or not any(
            row["kind"] == "method" and row["change"] == "added"
            and "AutoAct/<>c__QudL10n::<ResetAutoexploreProperties>b__89_0(" in row["signature"]
            and row["patched_il_count"] == "78" for row in csv_rows(definitions)
        ):
            raise ValueError("The archived autoexplore reset no longer delegates to the audited message producer.")
        evidence["06006EDC"] = reset_probe
    investigation_suffix_probe = "Bey Lah inspection suffixes: native known description, both suspects, alternate clues and unchanged stored text."
    if log.count(investigation_suffix_probe) == 2:
        suffixes = {row["first"] for row in changes if row["stock_token"] == "060066F3" and row["kind"] == "literal"
                    and row["stock_count"] == "0" and row["archive_count"] == "1"}
        if suffixes != {" Eskhind is favoring a leg.", " 埃斯欣德在护着一条腿。",
                        " Kesehind's armor has bloodstains that he failed to remove. ",
                        " Kesehind's armor has bloodstains that he failed to remove.",
                        " 凯塞金德的盔甲上有他没擦掉的血迹。"}:
            raise ValueError("The archived investigation cases no longer match all five inspection suffixes.")
        evidence["060066F3"] = investigation_suffix_probe
    if len(re.findall(r"Hero titles: 200 original combinations, six stock pools, 96 Godhed draws, \d+ projected\.", log)) == 2:
        pools = {row["first"] for row in changes if row["stock_token"] == "06003DBE"
                 and row["kind"] == "literal" and row["stock_count"] == "0" and "Hero " in row["first"]}
        if pools != {"Baboon Hero Title", "Crab Hero Title", "Goatfolk Hero Epithet", "Snapjaw Hero Title", "Troll Hero Title"}:
            raise ValueError("The archive no longer bypasses the five stock hero pools.")
        evidence["06003DBE"] = "原生中文标题池保留归档五个词池及原抽样。"
    if log.count(ABILITY_COLLECTOR_ARCHIVE_PROBE) == 2 and any(
        row["stock_token"] == "06003AAF" and row["kind"] == "call"
        and "TryGetColorStart" in row["first"] and row["archive_count"] == "2"
        for row in changes
    ):
        evidence["06003AAF"] = "原版与归档裁剪共用等价颜色标记检测指令。"
    if any(row["stock_token"] == "06003D9A" and row["kind"] == "adjacent-literals"
           and (row["first"], row["second"], row["archive_count"]) == ("QudL10n.RightPanelLog.ThawZone", "ThawZone exception", "1")
           for row in changes):
        sites = {"PANEL-06006C09-033D", "PANEL-06006C09-03D4"}
        for language in ("en", "zh"):
            receipt = fresh(local / f"harmony-fixed-literals-{language}.tsv", stamp)
            with receipt.open(encoding="utf-8-sig", newline="") as stream:
                outputs = {row["site"]: b64decode(row["output_base64"], validate=True).decode("utf-8")
                           for row in csv.DictReader(stream, delimiter="\t") if row["site"] in sites}
            if outputs.keys() != sites or any(
                not complete_chinese(text) if language == "zh" else text != "ThawZone exception" for text in outputs.values()
            ):
                raise ValueError("The original thaw messages lost one of their two verified producer bindings.")
        evidence["06003D9A"] = "区域解冻异常的两个原位置已分别对照双语，沿用现行发送点翻译。"
    for marker, methods in (
        ("Classic startup menu and native save-reader checks passed in ", {
            "060027F4": "SavesAPI/<ReadSaveJson>d__5__QudL10n", "06002A0E": "MainMenu/<SelectedInfo>d__30__QudL10n",
            "0600459A": "XRLCore/<RestoreModsLoadedAsync>d__154__QudL10n", "060045A9": "XRLCore/<SaveManagement>d__163__QudL10n"}),
        ("Settings: ", {"06002A5B": "OptionsScreen/<OptionsMenu>d__38__QudL10n"}),
        ("Companion statuses: ", {"06005108": "Dictionary`2<System.String,System.String>::Clear(",
                                  "06005109": "Dictionary`2<System.String,System.String>::Remove(",
                                  "06008324": "GetCompanionStatusEvent::QudL10nAddStatus(",
                                  "060083B8": "GetCompanionStatusEvent::QudL10nAddStatus(",
                                  "060088BA": "GetCompanionStatusEvent::QudL10nAddStatus(",
                                  "06008B72": "GetCompanionStatusEvent::QudL10nAddStatus(",
                                  "06008BC8": "GetCompanionStatusEvent::QudL10nAddStatus(",
                                  "06008DEF": "GetCompanionStatusEvent::QudL10nAddStatus(",
                                  "0600904E": "GetCompanionStatusEvent::QudL10nAddDistance(",
                                  "06008DC3": "GetCompanionStatusEvent::QudL10nAddStatus("}),
        ("Item rules: ", {"06006170": "GameObject/<ConfirmUseImportantAsync>d__938__QudL10n"}),
        ("Pronoun prompts: ", {"060064A2": "BasePronounProvider/<CustomizeProcess>d__121__QudL10n",
                               "060064B0": "Gender/<CustomizeProcess>d__59__QudL10n"}),
        ("Trade categories: ", {"06002CEA": "Physics/Categories::GetDisplayName(",
                                "06002CC2": "TinkeringStatusScreen/<>c__DisplayClass41_4__QudL10n",
                                "06002D11": "TradeScreen/<showScreen>d__78__QudL10n"}),
    ):
        if not all(log.count(marker + lang) == 1 for lang in ("en", "zh")):
            continue
        for token, operand in methods.items():
            if sum(int(row["archive_count"]) for row in changes if row["stock_token"] == token and row["kind"] == "call"
                   and operand in row["first"] and row["stock_count"] == "0") != 1:
                raise ValueError(f"The archived async UI does not match its verified entry: {token}.")
            evidence[token] = marker.strip()
    if all(log.count(f"Body displays: {lang} five equipment and body slot scenarios.") == 1 for lang in ("en", "zh")):
        expected = {row["first"].casefold(): row["second"] for row in changes if row["stock_token"] == "0600436A"
                    and row["kind"] == "adjacent-literals" and row["stock_count"] == "0"}
        scope = "HallelujahJeff.QudZh.BodySlots"
        actual = {node.attrib["ID"].removeprefix(scope + ":"): node.attrib["Value"]
                  for node in ET.parse(preview / "Strings.Quests.zh.xml").iter("string") if node.get("Context") == scope}
        if len(expected) != 175 or actual != expected:
            raise ValueError("The standalone body-slot resources no longer match the 175 archived lookups.")
        evidence["0600436A"] = "归档 175 个身体部位资源与独立中文逐条一致，原装备和部位场景双语验证。"
    faction_probe = "Factions: native classic keyboard/controller, modern row and sort labels, dream warning, history-backed names and language cache."
    if log.count(faction_probe) == 2:
        expected = {row["first"] for row in changes if row["stock_token"] == "0600595E"
                    and row["kind"] == "literal" and row["stock_count"] == "0"}
        actual = {node.attrib["ID"] for node in ET.parse(catalog).iter("string")
                  if node.get("Context") == "QudL10n.DialogueFaction.SavedSultanCult.Term"}
        if len(expected) != 15 or actual != expected:
            raise ValueError("The standalone cult labels no longer match the 15 archived terms.")
        evidence["0600595E"] = faction_probe
    pool_checks = {token: marker for token, marker in JOURNAL_ROW_ARCHIVE_PROBES.items() if log.count(marker) == 2}
    if pool_checks:
        definitions = inventory / "DLL代码变更清单.csv"
        if signed.get("inventory_sha256") != digest(definitions):
            raise ValueError("The archived journal rows need the verified method definitions.")
        entries = csv_rows(definitions)
        if not any(row["kind"] == "field" and row["change"] == "added"
                   and row["signature"] == "System.String Qud.UI.JournalLineData::categoryDisplayName" for row in entries):
            raise ValueError("The archive no longer contains the translated journal row field.")
        resets = {row["stock_token"] for row in entries if row["stock_token"] in pool_checks and row["change"] == "body"
                  and int(row["patched_il_count"]) - int(row["stock_il_count"]) == 3}
        if resets != pool_checks.keys():
            raise ValueError("The archived journal row reset sites changed.")
        evidence.update(pool_checks)
    if "0600C339" in evidence and log.count("fixed inputs, three typed sources, destruction, fading, reality") != 2:
        evidence.pop("0600C339")
    if "060062FB" in evidence and log.count("Consumed deaths: player normal/stacked routes, checkpoint recovery, canonical cause, journal, score and companion channels.") != 2:
        evidence.pop("060062FB")
    if "0600D4ED" in evidence and not all(log.count(marker + lang + ".") == 1 for lang in ("zh", "en")
            for marker in ("Map reveal fallback verified in ", "Classic journal controls, naming and editing verified in ")):
        evidence.pop("0600D4ED")
    if len(re.findall(r"DidXToY: \d+ original call sites and rendered outputs; visibility, color and fallback passed\.", log)) == 2:
        frames = {row["second"] for row in changes if row["stock_token"] == "0600C646"
                  and row["kind"] == "adjacent-literals" and row["first"] == "QudL10n.LOC-005563"}
        if frames != {"=actorName==verb= =direction=, moving =targetName= out of =possessive= way.",
                      "You juke =direction=, moving =targetName= out of =possessive= way."}:
            raise ValueError("The archive no longer matches the same translated juke output.")
        evidence["0600C646"] = "原变向步共用日志及归档两个回退句式均沿用既有中文。"
        if log.count(BERATE_FAILURE_ARCHIVE_PROBE) == 2:
            total = sum(int(row["archive_count"]) for row in changes if row["stock_token"] == "0600C4AE"
                        and row["kind"] == "adjacent-literals" and row["first"] == "QudL10n.LOC-005396")
            if total != 6:
                raise ValueError("The archive no longer matches the six compared berate templates.")
            evidence["0600C4AE"] = BERATE_FAILURE_ARCHIVE_PROBE
    if all(log.count(marker) == 2 for marker in (
        WISH_DIAGNOSTIC_PROBE,
        "Wish reports: original numerical and pool reports, anatomy, worship, grammar fields, and follower frames.",
        "Structured wish reports: gates, zone parse, recipes, duplicates, weather, names, mods, snapshot, and coordinates.",
    )):
        evidence["06006FE2"] = WISH_DIAGNOSTIC_PROBE
    if log.count(RESHEPH_ARCHIVE_PROBE) == 2 and log.count("Resheph secret choices: 16 stock-generated gospels") == 2:
        definitions = inventory / "DLL代码变更清单.csv"
        if signed.get("inventory_sha256") != digest(definitions) or not any(
            row["kind"] == "method" and row["change"] == "added" and "GiveReshephSecret/<>c__QudL10n::<HandleEvent>b__3_1(" in row["signature"]
            for row in csv_rows(definitions)
        ):
            raise ValueError("The original Resheph menu no longer matches the archived display delegate.")
        evidence["06007EB8"] = RESHEPH_ARCHIVE_PROBE
    if log.count(MOVEMENT_ROUTE_ARCHIVE_PROBE) == 2:
        token = "060099C5"
        verbs = {row["first"] for row in changes if row["stock_token"] == token and row["kind"] == "adjacent-literals"
                 and row["stock_count"] == "0"}
        if verbs != {"Spawner Action lay", "Spawner Action slough"}:
            raise ValueError("The archived spawn action changed its recognized display paths.")
        evidence[token] = MOVEMENT_ROUTE_ARCHIVE_PROBE
        for language in ("en", "zh"):
            receipt = fresh(local / f"harmony-fixed-literals-{language}.tsv", stamp)
            with receipt.open(encoding="utf-8-sig", newline="") as stream:
                player_turn = [row for row in csv.DictReader(stream, delimiter="\t") if row["stock_token"] == "0600457B"]
            if len(player_turn) < 4:
                raise ValueError("The player turn display is missing its fixed checkpoint or UI receipts.")
        evidence["0600457B"] = MOVEMENT_ROUTE_ARCHIVE_PROBE
    if log.count(GLIMMER_FULL_PROBE) == 2:
        scope = "QudL10n.LOC-001255"
        archived = {row["second"] for row in changes if row["stock_token"] == "06006FA7"
                    and row["kind"] == "adjacent-literals" and row["first"] == scope}
        bundled = {node.get("ID"): value(node) for node in ET.parse(catalog).iter("string") if node.get("Context") == scope}
        if len(archived) != 10 or archived != bundled.keys() or sum(text.endswith(MARK) for text in bundled.values()) != 9:
            raise ValueError("The verified glimmer outputs no longer match the archived popup and record templates.")
        evidence["06006FA7"] = GLIMMER_FULL_PROBE
    if log.count(ARCHIVE_JOURNAL_PROBE) == log.count(ANIMATOR_HISTORY_PROBE) == log.count(ANIMATOR_SPICE_PROBE) == 2:
        for token, scope, count in (("060087BF", "QudL10n.LOC-001903", 3), ("0600948A", "QudL10n.LOC-002723", 3),
                                    ("06009925", "QudL10n.LOC-002917", 3)):
            keys = {row["second"] for row in changes if row["stock_token"] == token and row["kind"] == "adjacent-literals"
                    and row["first"] == scope and row["stock_count"] == "0"}
            bundled = {node.get("ID") for node in ET.parse(catalog).iter("string") if node.get("Context") == scope}
            if len(keys) != count or keys != bundled:
                raise ValueError(f"The verified archive journal changed its original translation keys: {token}.")
            evidence[token] = ANIMATOR_HISTORY_PROBE if token == "0600948A" else ARCHIVE_JOURNAL_PROBE
    if log.count(WAKING_DREAM_PROBE) == 2:
        fitful = {(row["first"], row["second"]) for row in changes if row["stock_token"] == "06008F28"
                  and row["kind"] == "adjacent-literals" and row["stock_count"] == "0"}
        award = {row["first"] for row in changes if row["stock_token"] == "06008F29" and row["stock_count"] == "0"}
        if fitful != {("QudL10n.Popup.XRL.World.Effects.WakingDream.Remove.5c57eadc94.02", "{{r|You wake in a fitful start.}}")} or (
            "89bf6e45d3f0dd68" not in award or not any("GameObject::QudL10nDieKnown(" in item for item in award)
        ):
            raise ValueError("The archive waking-dream differences no longer match their verified display paths.")
        evidence.update((token, WAKING_DREAM_PROBE) for token in ("06008F28", "06008F29"))
    for token, marker, scope, size in (
        ("0600949F", APPLICATOR_ARCHIVE_PROBE, "QudL10n.LOC-014649", 1),
        ("060097CD", PSYCHE_ARCHIVE_PROBE, "QudL10n.LOC-002821", 6),
    ):
        if log.count(marker) != 2:
            continue
        keys = {row["second"] for row in changes if row["stock_token"] == token and row["kind"] == "adjacent-literals"
                and row["first"] == scope and row["stock_count"] == "0"}
        if len(keys) != size:
            raise ValueError(f"The signed existing applicator or psyche path changed its archive keys: {token}.")
        evidence[token] = marker
    if log.count(WORLDGEN_DISPLAY_PROBE) == 2:
        scopes = {scope for _, scope, _ in WORLDGEN_ARCHIVE_SOURCES.values()}
        active_keys = {(node.get("Context"), node.get("ID")) for node in ET.parse(catalog).iter("string")
                       if node.get("Context") in scopes and value(node)}
        for token, (owner, scope, adjectives) in WORLDGEN_ARCHIVE_SOURCES.items():
            expected_pairs = {("QudL10nLairAdjective:" + adjective, owner) for adjective in adjectives}
            observed_pairs = {(row["first"], row["second"]) for row in changes if row["stock_token"] == token
                              and row["kind"] == "adjacent-literals" and row["first"].startswith("QudL10nLairAdjective:")
                              and row["stock_count"] == "0"}
            required = {(scope, key) for adjective in adjectives for key in (adjective, f"=before={adjective}=after=")}
            if expected_pairs != observed_pairs or not required <= active_keys:
                raise ValueError(f"The archived world generation source or display frames changed: {token}.")
            evidence[token] = WORLDGEN_DISPLAY_PROBE
    for token, marker, kind, source, size in (
        ("06009EFB", MEDASSIST_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.LOC-014676", 8),
        ("060087D4", FUNGAL_LIMB_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.Character.FungalInfection", 1),
        ("0600AC09", QUICKEN_ARCHIVE_PROBE, "adjacent-literals", "QudL10n.WorldExploration.Feedback", 2),
        ("0600C767", REPLICA_ARCHIVE_PROBE, "literal", "QudL10n.RightPanelLog.EvilTwin.Miniature", 1),
    ):
        if log.count(marker) != 2:
            continue
        total = sum(int(row["archive_count"]) for row in changes if row["stock_token"] == token
                    and row["kind"] == kind and row["first"] == source and row["stock_count"] == "0")
        if total != size:
            raise ValueError(f"The signed display change no longer matches its verified archive route: {token}.")
        evidence[token] = marker
    if log.count(SUNDER_DEATH_PROBE) == 2:
        frames = {node.get("Context"): value(node) for node in ET.parse(catalog).iter("string")
                  if (node.get("Context") or "").startswith("QudL10n T300-058 DeathJournal sunder:")}
        if set(frames) != {"QudL10n T300-058 DeathJournal sunder:" + kind
                           for kind in ("head-explosion", "nosebleed", "processor-leak", "hemorrhage")} or any(
            not frame.startswith("=month=月=reviewZhMonthDay=") or not frame.endswith("〔第2轮〕") for frame in frames.values()
        ):
            raise ValueError("The fatal Sunder Mind replay does not use the four audited dated frames.")
        for token, kind, detail in (("0600C9A9", "head-explosion", SUNDER_TICK_DETAIL),
                                    ("0600C9AA", "processor-leak", SUNDER_BLEED_DEATH_DETAIL)):
            added = {row["first"] for row in changes if row["stock_token"] == token and row["stock_count"] == "0"}
            if kind not in added or not all(any(anchor in item for item in added) for anchor in (
                "SunderMind::QudL10nSunderJournal(", "GameObject::QudL10nTakeDamageWithJournal("
            )):
                raise ValueError(f"The native Sunder Mind route no longer matches the archived journal source: {token}.")
            if token == "0600C9A9" or log.count(SUNDER_PROBE) == 2:
                evidence[token] = detail
    return evidence


def composite_effect_receipts(local, stamp):
    expected = {("running", 1), ("running", 3), ("running", 9999), ("rubbergum", False), ("rubbergum", True)}
    samples = {}
    for language in ("en", "zh"):
        path = fresh(local / f"harmony-composite-fixed-details-{language}.jsonl", stamp)
        rows = [json.loads(line) for line in path.read_text(encoding="utf-8-sig").splitlines()]
        indexed = {(row["route"], row.get("duration", row.get("trueKin"))): row for row in rows}
        if len(rows) != len(indexed) or indexed.keys() != expected:
            raise ValueError(f"The original composite status replay changed its cases: {path}")
        if any(not row["detail"] or row["detail"] not in row["book"] for row in rows):
            raise ValueError(f"A composite status was missing from the original effect screen or book: {path}")
        samples[language] = indexed
    return samples


def effect_title_dispatch_evidence(inventory, release, local, stamp):
    log = fresh(local / "workshop-stage/verify-regression-both.log", stamp).read_text(encoding="utf-8", errors="replace")
    observed = json_read(inventory / "inventory.json").get("effect_display_literals_sha256")
    if (observed is None or log.count(EFFECT_TITLE_HUD_PROBE) != 2
            or any(log.count(f"Stock DLL with applied Harmony patches: {lang} ") != 1 for lang in ("en", "zh"))):
        return {}, {}
    table = inventory / "归档效果标题固定分支.csv"
    if observed != digest(table):
        raise ValueError("The fixed effect dispatcher evidence does not match the binary inventory.")
    rows = csv_rows(table)
    [helper] = [row for row in csv_rows(inventory / "DLL代码变更清单.csv") if row["change"] == "added"
                and row["signature"] == "System.String XRL.World.Effect::QudL10nLocalizeDisplayText(System.String)!0"]
    if any(row["archive_body_sha256"] != helper["patched_body_sha256"] or row["archive_method"] + "!0" != helper["signature"] for row in rows):
        raise ValueError("The fixed effect title evidence changed its binary binding.")
    by_offset = {row["offset"]: row for row in rows}
    if not rows or len(by_offset) != len(rows):
        raise ValueError("The archived dispatcher contains missing or duplicated fixed title offsets.")
    archive = {(node.get("Context"), node.get("ID")): value(node) for catalog in ("Strings.RightPanelLog.zh.xml", "Strings.QudL10n.zh.xml")
               for node in ET.parse(release / catalog).iter("string")}
    samples = paired_display_receipts(local, stamp, "archived-effect-titles", ("offset",), {(offset,) for offset in by_offset})
    names = {}
    proven_sources = {}
    gaps = set(ARCHIVED_EFFECT_TITLE_GAPS)
    for (offset,), en, zh in samples:
        row = by_offset[offset]
        effect, scope, raw = (row[field] for field in ("effect_type", "scope", "key"))
        if any((item["effectType"], item["scope"], item["key"]) != (effect, scope, raw) for item in (en, zh)):
            raise ValueError(f"The current effect replay does not identify the archived display site: {offset}")
        kind = effect.removeprefix("XRL.World.Effects.")
        restored = (kind, scope, raw) in gaps
        existing = archive[scope, raw]
        expected = (ARCHIVED_EFFECT_TITLE_TERMS[kind] if restored and kind in ARCHIVED_EFFECT_TITLE_TERMS
                    else REVIEWED_EFFECT_TITLES.get((kind, raw), CLEAN.sub("", existing)))
        rendered = zh["statusLine"]
        if (any(en[k] != raw for k in ("statusLine", "projection", "argument")) or zh["projection"] != rendered
                or zh["argument"] != expected or CLEAN.sub("", rendered) != expected
                or not complete_chinese(expected) or restored and not rendered.endswith(MARK)):
            raise ValueError(f"Fixed effect title differs from the verified archive or reviewed terminology: {offset}/{rendered}")
        if en["runtimeType"] != zh["runtimeType"]:
            raise ValueError(f"The active culture changed the concrete effect used in the replay: {offset}")
        names[offset] = rendered
        if not restored or not re.fullmatch(r"QudL10n\.LOC-\d{6}", scope):
            continue
        for source, member in (("nativeName", ".ctor"), ("nativeDescription", "GetDescription")):
            if en["runtimeType"] == effect and en[source] == en[source + "Output"] == raw and (
                zh[source] == raw and zh[source + "Output"] == expected or zh[source] in {rendered, expected}
            ):
                loc = scope.removeprefix("QudL10n.")
                proven_sources.setdefault(loc, {})[effect + "::" + member] = rendered
    for lang in ("en", "zh"):
        hud = json_read(fresh(local / f"harmony-effect-title-hud-{lang}.json", stamp))
        if [CLEAN.sub("", label) for label in hud["shown"]] != hud["variables"] or len(hud["shown"]) != 3 or any(label not in hud["line"] for label in hud["shown"]):
            raise ValueError(f"The archived effect title HUD did not preserve the rendered labels: {lang}")
    return names, proven_sources


def farm_native_evidence(local, preview, stamp):
    stamp = max(stamp, *(file.stat().st_mtime_ns for file in (
        preview / "QudZhBase.Strings.zh.xml", preview / "Strings.Quests.zh.xml")))
    places = {node.get("ID").removeprefix(PLACE_SCOPE + ":"): node.get("Value")
              for node in ET.parse(preview / "Strings.Quests.zh.xml").iter("string") if node.get("Context") == PLACE_SCOPE}
    diagnostics = {
        "mutant-null": "got null name from MakeMutantName()",
        "mutant-empty": "got empty name from MakeMutantName()",
        "sultan-empty": "got empty name root from sultan",
        "article": None,
    }
    for (route,), en, zh in paired_display_receipts(local, stamp, "farm-fallbacks", ("route",), {(route,) for route in diagnostics}):
        tail = places["Farm:Suffix:" + zh["suffix"].lower()]
        if (any(en[field] != zh[field] for field in ("seed", "suffix", "diagnostic", "picks", "next"))
                or zh["diagnostic"] != diagnostics[route] or en["display"] != en["raw"]
                or not complete_chinese(zh["display"]) or not zh["display"].endswith(tail)):
            raise ValueError(f"The farm fallback changed its native selection or map display: {route}")
        if route == "article":
            if ((en["article"], zh["article"]) != ("the ", "该") or not en["raw"].lower().startswith("the ")
                    or en["prefix"] != zh["prefix"] or zh["raw"].startswith("该") or zh["display"].startswith("该")):
                raise ValueError("The original farm article did not render in English and drop in Chinese.")
        elif ((en["prefix"], zh["prefix"]) != ("Urist", "乌里斯特") or zh["display"] != "乌里斯特" + tail
                or en["article"] is not None or zh["article"] is not None):
            raise ValueError(f"The original farm name fallback did not use its native localized root: {route}")
    return {loc: proof + FARM_NATIVE_PROOF for loc, (_, _, proof) in FARM_NATIVE_SITES.items()}


def spread_pax_generation_evidence(selected, entries, local, preview, stamp):
    catalog = preview / "Strings.Quests.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns, (preview / "QudZhBase.Strings.zh.xml").stat().st_mtime_ns)
    labels = {node.get("ID"): node.get("Value") for node in ET.parse(catalog).iter("string")
              if node.get("Context") == "QudL10n.LOC-012325"}
    starts = ("Joppa", "Nomad")
    variants = {embark: {} for embark in starts}
    for (embark, seed), en, zh in paired_display_receipts(
            local, stamp, "spread-pax-generated", ("embark", "seed"), {(embark, seed) for embark in starts for seed in range(64)}):
        if en["targets"] != zh["targets"] or en["next"] != zh["next"] or len(set(zh["targets"])) != 6:
            raise ValueError(f"SpreadPax changed its original draw, order, deduplication or RNG: {embark}/{seed}")
        if embark != "Joppa" and "Place:Joppa" in zh["targets"]:
            raise ValueError("SpreadPax generated Joppa from the alternate start.")
        expected = [target for target in en["targets"] if target.startswith(("Place:", "Underground:"))]
        if any([row["target"] for row in result["displayed"]] != expected for result in (en, zh)):
            raise ValueError(f"The SpreadPax log and completion missed a generated objective: {embark}/{seed}")
        for raw, localized in zip(en["displayed"], zh["displayed"]):
            target, title, body = (raw[field] for field in ("target", "name", "text"))
            depth = target == "Underground:20"
            body_key = body.replace("20", "=depth=") if depth else body
            if ((localized["name"], localized["text"], raw["title"], raw["body"]) != (title, body, title, body)
                    or localized["title"] != labels.get(title) or localized["body"] != labels[body_key].replace("=depth=", "20")
                    or not all(complete_chinese(localized[field]) for field in ("title", "body", "completion"))
                    or f"{{{{G|{localized['title']}}}}}" not in localized["completion"]
                    or f"{{{{G|{title}}}}}" not in raw["completion"]):
                raise ValueError(f"SpreadPax did not render the original generated objective in both display paths: {target}")
            previous = variants[embark].setdefault(target, title)
            if previous != title:
                raise ValueError(f"The same target generated conflicting SpreadPax titles: {target}")
    design = {row["id"]: row["design"] for row in json_read(AUDIT.parent / "loc-design-marks.json")
              if row["id"] in {site for site, _ in SPREAD_PAX_GENERATION_SITES.values()}}
    expected_titles = {row["id"] for result in design.values() for row in result["variants"]}
    if (len(expected_titles) != 12 or set(variants["Joppa"].values()) != expected_titles
            or set(variants["Nomad"]) != set(variants["Joppa"]) - {"Place:Joppa"}):
        raise ValueError(f"SpreadPax did not reach the complete archived set: {variants}")
    return {loc: (VERIFIED, proof + "128 组双语原版种子保持起点排除、抽取顺序、步骤 GUID 及完成显示顺序。")
            for loc, (site, proof) in SPREAD_PAX_GENERATION_SITES.items()
            if loc in selected and entries[loc]["site"] == site and entries[loc]["method_unchanged"] is True
            and entries[loc]["strategy"] == "generated_quest_display_label"}


def door_evidence(selected, entries, local, preview, stamp):
    stamp = max(stamp, (preview / "QudZhBase.Strings.zh.xml").stat().st_mtime_ns)
    keys = {(route, popup, silent) for route in DOOR_SITES for popup in (False, True) for silent in (False, True)}
    seen = {}
    for (route, popup, silent), en, zh in paired_display_receipts(local, stamp, "door-notices", ("route", "popup", "silent"), keys):
        if any(en[f] != zh[f] for f in ("state", "locked", "success")) or zh["success"]:
            raise ValueError(f"A localized failure changed the door's open or lock state: {route}")
        if silent:
            if en["message"] is not None or zh["message"] is not None:
                raise ValueError(f"The silent door path emitted a notice: {route}")
            continue
        text = zh["message"]
        if not complete_chinese(text) or "{{C|舱门}}" not in text or not en["message"]:
            raise ValueError(f"The original door emitter did not use its localized template: {route} / {text}")
        seen[route] = text
    return {loc: (VERIFIED, f"原开关门方法实际发送「{text}」。双语回放核对弹窗、右侧日志、静默及原门锁状态。")
            for route, text in seen.items() for loc, site in (DOOR_SITES[route],)
            if loc in selected and entries[loc]["site"] == site
            and entries[loc]["strategy"] == "existing_templates_with_verified_value_flow"}


def door_unlock_evidence(selected, entries, local, preview, stamp):
    catalog = preview / "Strings.Quests.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns, (preview / "QudZhBase.Strings.zh.xml").stat().st_mtime_ns)
    frames = {node.get("ID"): value(node) for node in ET.parse(catalog).iter("string")
              if node.get("Context") == "" and node.get("QudNativeContextless") == "true"}
    cases = {
        "key": ("LOC-006666", "0600FB6B", "You unlock =object.t=.", "You unlock the hatch."),
        "interface": ("LOC-006667", "0600FB6D", "You interface with =object.t= and unlock =object.them=.",
                      "You interface with the hatch and unlock it."),
        "psychometry": ("LOC-006668", "0600FB6F",
                        "You lay your hand upon =object.t= and draw forth =object.its= passcode. You enter the code and =object.does:unlock=.",
                        "You lay your hand upon the hatch and draw forth its passcode. You enter the code and the {{C|hatch}} unlocks."),
    }
    routes = {(route, popup, silent) for route in cases for popup in (False, True) for silent in (False, True)}
    results = {}
    for (route, _, silent), en, zh in paired_display_receipts(local, stamp, "door-unlock-callbacks", ("route", "popup", "silent"), routes):
        loc, token, key, source = cases[route]
        displayed = frames[key].replace("=object.name=", "{{C|舱门}}")
        if (not complete_chinese(displayed) or any(row["token"] != token or not row["success"] or not row["Open"]
                                                  or row["Locked"] or not row["WasLocked"] for row in (en, zh))
                or (en["message"], zh["message"]) != ((None, None) if silent else (source, displayed))):
            raise ValueError(f"The stock unlock callback did not preserve its state and localized message: {route}")
        if loc in selected and entries[loc]["site"] == f"PANEL-{token}-0023":
            detail = f"原开门回调实际输出「{displayed}」。双语核对舱门名称、弹窗、日志、静默和开锁状态。"
            if route == "psychometry":
                detail += "测试提供灵视鉴定成功输入，原回调和原开门流程实际执行。"
            results[loc] = (VERIFIED, detail)
    return results


def find_site_evidence(selected, entries, local, preview, stamp):
    base = preview / "QudZhBase.Strings.zh.xml"
    quests = preview / "Strings.Quests.zh.xml"
    stamp = max(stamp, base.stat().st_mtime_ns, quests.stat().st_mtime_ns)
    frames = {(node.get("Context"), node.get("ID")): value(node) for xml in (base, quests)
              for node in ET.parse(xml).iter("string") if node.get("QudL10nScoped") == "true"}
    required = {
        "FindASiteDynamicQuestTemplate quest name": {"=targetLocation.text|strip|title=",
                                                     "Find =targetLocation.text|strip|titleCaseWithArticle="},
        "FindASiteDynamicQuestTemplate return step name": {"Return to =quest.originZone|titleCaseWithArticle="},
    }
    if any((context, key) not in frames for context, keys in required.items() for key in keys):
        raise ValueError("The standalone quest name or step key no longer matches the stock generator.")
    routes = {(story, path) for story in ("Travelers", "Records") for path in ("road", "river")}
    outcomes = {"start", "finish", "fail", "a_locate-finish", "a_locate-fail", "b_return-finish", "b_return-fail"}
    for (story, path), en, zh in paired_display_receipts(local, stamp, "find-site", ("story", "path"), routes):
        state = ("target", "landmark", "world", "choice", "spice")
        if (any(en[k] != zh[k] for k in state)
                or (en["title"], en["locate"], en["back"]) != ("Mist Bay", "Find Mist Bay", "Return to Reedmere")
                or (zh["title"], zh["locate"], zh["back"]) != ("雾湾", "寻找雾湾", "返回青苇村")
                or ("道路" if path == "road" else "河流") not in zh["instructions"] or path not in en["instructions"]
                or not all(complete_chinese(zh[k]) for k in ("instructions", "returnText"))):
            raise ValueError(f"The original quest labels, path or random state changed: {story} / {path}")
        for row in (en, zh):
            if set(row["notices"]) != outcomes:
                raise ValueError("The complete quest notification set was not replayed.")
            for event, text in row["notices"].items():
                label = row["locate"] if event.startswith("a_locate") else row["back"] if event.startswith("b_return") else row["title"]
                if row["title"] not in text or label not in text or (row is zh and not complete_chinese(text)):
                    raise ValueError(f"The original notice lost its quest title or step: {story} / {path} / {event}")
    return {loc: (VERIFIED, proof) for loc, (site, proof) in FIND_SITE_SITES.items()
            if loc in selected and entries[loc]["site"] == site}


def furniture_source_evidence(selected, entries, local, preview, stamp):
    bundle = preview / "QudZhBase.Objects.xml"
    stamp = max(stamp, bundle.stat().st_mtime_ns)
    stock = ROOT.parent / "CoQ_Data/StreamingAssets/Base/ObjectBlueprints/Furniture.xml"
    def verbs(path):
        objects = {node.get("Name"): node for node in ET.parse(path).getroot().findall("object")}
        def tag(name, key):
            node = objects.get(name)
            while node is not None:
                field = node.find(f"tag[@Name='{key}']")
                if field is not None:
                    return field.get("Value", "").split(",")
                node = objects.get(node.get("Inherits"))
            return []
        return {name: (tag(name, "QuestableVerb"), tag(name, "QuestableEvent")) for name, node in objects.items()
                if node.find("tag[@Name='QuestableVerb']") is not None}
    original, translated = verbs(stock), verbs(bundle)
    slots = {(name, i) for name, (actions, _) in original.items() for i in range(len(actions))}
    if len(slots) != 26:
        raise ValueError("The source inventory no longer contains the 26 stock furniture action slots.")
    routes = {(generic, name, i) for name, i in slots for generic in (False, True)}
    for (generic, name, i), en, zh in paired_display_receipts(local, stamp, "village-verb-sources",
                                                             ("generic", "blueprint", "index"), routes):
        raw = original[name][0][i]
        event = original[name][1][i]
        if ((en["verb"], zh["verb"]) != (raw, translated[name][0][i])
                or any(row["raw"] != raw or row["eventID"] != event or row["neverStack"] == generic
                       or row["questItem"] != generic or row["label"].casefold() not in row["step"].casefold()
                       or row["label"].casefold() not in row["completed"].casefold()
                       for row in (en, zh))
                or any(en[k] != zh[k] for k in ("seed", "rng", "choice"))
                or not all(complete_chinese(zh[k]) for k in ("step", "completed", "verb"))):
            raise ValueError(f"The original furniture selector, event or localized quest action changed: {generic} / {name} / {i}")
    detail = ("内置物件 XML 经原版蓝图加载后，26 个动词槽都通过具体及通用远程物件选择，随后进入实际任务步骤和报告对话。"
              "双语核对每个事件配对、原物件标志与随机状态。")
    sites = {"LOC-016680": "PANEL-06005CAD-063E", "LOC-016681": "PANEL-06005CAE-00B4"}
    return {loc: (VERIFIED, detail) for loc, site in sites.items() if loc in selected and entries[loc]["site"] == site}


def native_effect_notices_evidence(selected, entries, local, stamp, strings):
    glotrot = "It tastes even worse than you had imagined -- like a dead turtle boiled in phlegm."
    start = "Your adrenaline starts to flow."
    end = "Your adrenaline subsides."
    glotrot_cases = {
        "onset-player": (glotrot, 0, 0, 0), "onset-npc": (None, 0, 0, 0),
        "ill-player": (glotrot, 50, 0, 100), "ill-npc": (None, 50, 0, 100),
        "onset-cold": (None, 50, 3, 0), "onset-open": (None, 50, 3, 0),
    }
    adrenal_cases = {
        "start-player": (start, 20, 12, 2), "start-npc": (None, 20, 12, 2),
        "end-player": (end, 0, 0, 0), "end-npc": (None, 0, 0, 0),
    }
    routes = {("glotrot", route) for route in glotrot_cases} | {("adrenal", route) for route in adrenal_cases}
    for (family, route), en, zh in paired_display_receipts(local, stamp, "native-effect-notices", ("family", "route"), routes):
        if family == "glotrot":
            source, *expected = glotrot_cases[route]
            context = "Glotrot Effect Flaming Ick Drink Message"
            fields = ("duration", "bonus", "drank", "volume")
            expected.append(10)
        else:
            source, *expected = adrenal_cases[route]
            context = None
            fields = ("duration", "speed", "ranks", "cooldown")
            if en["cooldown"] <= 0:
                raise ValueError("The stock adrenaline cooldown was missing.")
            expected.append(en["cooldown"])
        translated = strings[context, source] if source is not None else None
        if ((en["text"], zh["text"]) != (source, translated)
                or (source is not None and not complete_chinese(translated))
                or any([row[field] for field in fields] != expected for row in (en, zh))):
            raise ValueError(f"The native effect did not preserve the notification or effect state: {family} / {route}")
    cure_detail = "原发作期和确诊期的饮用事件共用内置中文模板。双语核对冷热、开封、玩家与 NPC，保持疗效、剂量和弹窗条件。"
    boost_detail = "原肾上腺素指令与每回合事件实测输出内置中文模板，NPC 静默，持续时间、速度修正、变异等级和冷却一致。"
    sites = {
        "LOC-015547": ("PANEL-060087E0-01F1", cure_detail),
        "LOC-015548": ("PANEL-060087EF-015A", cure_detail),
        "LOC-015549": ("PANEL-060087F6-000A", cure_detail),
        "LOC-015492": ("PANEL-0600CC72-0062", boost_detail),
        "LOC-015493": ("PANEL-0600CC72-00BE", boost_detail),
    }
    return {loc: (VERIFIED, detail) for loc, (site, detail) in sites.items()
            if loc in selected and entries[loc]["site"] == site}


def self_warming_evidence(selected, entries, local, preview, stamp):
    catalog = preview / "Strings.Quests.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns)
    scope = "HallelujahJeff.QudZh.Narrative"
    [frame] = [value(node) for node in ET.parse(catalog).iter("string")
               if node.get("Context") == scope and node.get("ID") == scope + ":LOC-003120"]
    cases = {
        "player": (-150, 0, True, -120, 1, "vibrate", "You vibrate to warm yourself!", frame.replace("=actor=", "你")),
        "witness": (-150, 0, False, -90, 1, "vibrate", "The {{G|traveler}} vibrates to warm itself!", frame.replace("=actor=", "{{G|旅人}}")),
        "hidden": (-150, 1, True, -120, 1, "vibrate", None, None),
        "cooldown": (-150, 2, True, -150, 1, "vibrate", None, None),
        "already-warm": (-70, 0, True, -70, 0, "vibrate", None, None),
        "configured": (-150, 0, True, -120, 1, "hum", "You hum to warm yourself!", "You hum to warm yourself!"),
    }
    fields = ("initial", "cooldown", "percent", "heat", "next", "verb")
    for (route,), en, zh in paired_display_receipts(local, stamp, "self-warming", ("route",), {(route,) for route in cases}):
        *expected, source, localized = cases[route]
        if ((en["message"], zh["message"]) != (source, localized)
                or any(not row["continued"] or [row[field] for field in fields] != expected for row in (en, zh))
                or (route in {"player", "witness"} and not complete_chinese(localized))):
            raise ValueError(f"The original frozen actor's warming event changed its state or display: {route}")
    loc = "LOC-015498"
    return {loc: (VERIFIED, SELF_WARMING_DETAIL)} if loc in selected and entries[loc]["site"] == "PANEL-06009B60-0023" else {}


def budded_clone_evidence(selected, entries, local, preview, stamp):
    catalog = preview / "Strings.Quests.zh.xml"
    base = preview / "QudZhBase.Strings.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns, base.stat().st_mtime_ns)
    keys = {(node.get("Context"), node.get("ID")): value(node) for node in ET.parse(catalog).iter("string")
            if node.get("QudL10nScoped") == "true"}
    [frame] = [value(node) for node in ET.parse(catalog).iter("string")
               if node.get("Context") == "Cloning detach message log"
               and node.get("ID") == "=subject.A.name= =subject.verb:detach= from =object.the.name=!"
               and node.get("QudL10nScoped") == "true"]
    if ("=reviewZhMonthDay=" not in keys[BUDDED_CLONE_ENTRY] or not keys[BUDDED_CLONE_ENTRY].endswith(MARK)
            or "=landmark.nearest|reviewZhWithoutMark=" not in keys[BUDDED_CLONE_GOSPEL] or not keys[BUDDED_CLONE_GOSPEL].endswith(MARK)):
        raise ValueError("The clone journal lost its Chinese date or landmark binding.")
    [ides] = [value(node) for node in ET.parse(base).iter("string") if node.get("Context") == "Calendar Day 15" and node.get("ID") == "Ides"]
    days = {"player-first": (1, "1st", "1日"), "player-ides": (15, "Ides", "的" + ides), "player-ordinal": (16, "16th", "16日")}
    routes = {(route,) for route in (*days, "parent", "clone", "hidden", "invalid")}
    for (route,), en, zh in paired_display_receipts(local, stamp, "budded-clone", ("route",), routes):
        active = route != "invalid"
        player = route in days
        silent = route in {"hidden", "invalid"}
        owner = "你" if player else "{{G|母体}}"
        output = None if silent else frame.replace("=subject.name=", "{{C|复制体}}").replace("=object.name=", owner)
        expected_en = None if silent else "A {{C|clone}} detaches from " + ("you" if player else "the {{G|parent}}") + "!"
        outlet = "popup" if player else "log"
        if ((en[outlet], zh[outlet]) != (expected_en, output)
                or any(row["returned"] != active or row["splatter"] != int(active)
                       or row["log" if player else "popup"] is not None for row in (en, zh))):
            raise ValueError(f"The original clone did not preserve its return, visibility or shared display: {route}")
        for prop in ("text", "mural", "gospel"):
            if (player and (not en[prop] or not zh[prop] or not complete_chinese(zh[prop]) or "=" in zh[prop])
                    or not player and (en[prop] is not None or zh[prop] is not None)):
                raise ValueError(f"The original player-only clone journal did not consume its native template: {route}/{prop}")
        if player:
            day, ordinal, chinese_day = days[route]
            if (en["day"] != day or zh["day"] != day or not en["text"].startswith(f"On the {ordinal} of ")
                    or not zh["text"].endswith(f"月{chinese_day}，你分出了一个复制体。{MARK}")
                    or "{{C|故地}}附近" not in zh["gospel"] or not zh["gospel"].endswith(MARK) or "〔本轮〕" in zh["gospel"]):
                raise ValueError(f"The original clone journal changed its calendar day or landmark display: {route}")
    sites = {
        "LOC-001140": ("PANEL-06006EE5-00D1", "玩家分裂经原版弹窗显示完整中文，原纪事、壁画、圣传参数和弹窗先于纪事的顺序保留。"),
        "LOC-001147": ("PANEL-06006EE5-0148", "原非玩家分裂两种可见情况均输出同一中文日志，完全隐藏和无效复制体静默，双语回放通过。"),
    }
    return {loc: (VERIFIED, detail) for loc, (site, detail) in sites.items()
            if loc in selected and entries[loc]["site"] == site}


def precognition_revert_evidence(selected, entries, local, stamp, strings):
    source = "Your focus returns to the present."
    source_prompt = "You sense your imminent demise. Would you like to return to the start of your vision?"
    texts = {"log": (source, strings["Precognition Revert Player", source]),
             "prompt": (source_prompt, strings["Precognition Near Death Confirm Revert", source_prompt])}
    cases = {"command": (True, False, 0, 4), "command-idle": (True, True, 0, 0),
             "death-yes": (False, True, 142, 4), "death-no": (True, True, 0, 4), "death-idle": (True, True, 0, 0)}
    for (route,), en, zh in paired_display_receipts(local, stamp, "precognition-revert", ("route",), {(key,) for key in cases}):
        glimpse = "961eb285-bb83-48bc-9538-b6d80ac7ea60" if route in {"command", "death-yes"} else None
        if any(tuple(row[key] for key in ("continued", "enabled", "segment", "turns")) != cases[route]
               or row["glimpse"] != glimpse for row in (en, zh)):
            raise ValueError(f"The original vision action changed its return, timing or exact load request: {route}")
        for key, emitted in (("log", glimpse is not None), ("prompt", route in {"death-yes", "death-no"})):
            if (en[key], zh[key]) != (texts[key] if emitted else (None, None)) or (emitted and not complete_chinese(zh[key])):
                raise ValueError(f"The original vision action did not use its complete language text: {route}/{key}")
    sites = {"LOC-015843": "PANEL-0600C93E-000A", "LOC-005740": "PANEL-0600C93F-035A", "LOC-005743": "PANEL-0600C940-00B1"}
    detail = "原预知主动结束和临死确认共用原查表键，双语核对日志早于加载请求、取消静默、行动状态与目标幻象标识。"
    return {loc: (VERIFIED, detail) for loc, site in sites.items() if loc in selected and entries[loc]["site"] == site}


def ambient_stabilization_evidence(selected, entries, local, stamp, strings):
    source = "You feel some ambient astral friction here."
    translated = strings["AmbientStabilization ZonePart - Popup message", source]
    cases = {"outside": (0, None), "activation": (1, 57), "already-active": (0, 57), "turn-fresh": (1, 57)}
    for (route,), en, zh in paired_display_receipts(local, stamp, "ambient-stabilization", ("route",), {(key,) for key in cases}):
        applications, strength = cases[route]
        if (any(not row["continued"] or (row["applications"], row["strength"]) != (applications, strength) for row in (en, zh))
                or (en["popup"], zh["popup"]) != ((source, translated) if applications else (None, None))
                or (applications and not complete_chinese(translated))):
            raise ValueError(f"The original ambient zone effect changed its notification or request: {route}")
    loc = "LOC-001134"
    detail = "原区域激活和回合结束均调用内置星界摩擦弹窗，再请求原强度效果。区域外和效果已存在时维持静默。"
    return {loc: (VERIFIED, detail)} if loc in selected and entries[loc]["site"] == "PANEL-06006E39-0038" else {}


def spontaneous_combustion_evidence(selected, entries, local, stamp, strings):
    source_key = "=subject.Does:erupt= into flames!"
    frame = strings["SpontaneousCombustion triggered message log", source_key]
    player = "{{R|" + frame.replace("=subject.name=", "你") + "}}"
    visible = frame.replace("=subject.name=", "{{R|流浪者}}")
    cases = {
        "player": (True, True, 1, "{{R|You erupt into flames!}}", player),
        "visible": (True, True, 1, "The {{R|wanderer}} erupts into flames!", visible),
        "hidden": (True, True, 1, None, None), "no-ignition": (True, False, 1, None, None),
        "safe": (False, False, 1, None, None), "missed": (False, False, 0, None, None), "world": (False, False, 0, None, None),
    }
    for (route,), en, zh in paired_display_receipts(local, stamp, "spontaneous-combustion", ("route",), {(route,) for route in cases}):
        heated, burn, checks, english, chinese = cases[route]
        if ((en["text"], zh["text"]) != (english, chinese)
                or any(en[key] != zh[key] for key in ("seed", "heat", "burn", "next", "checks", "stops"))
                or en["burn"] != burn or en["stops"] != int(burn) or en["checks"] != checks
                or (not 401 <= en["heat"] <= 700 if heated else en["heat"] != 0)
                or (chinese is not None and not complete_chinese(chinese))):
            raise ValueError(f"The original self-combustion event changed its random draw, state or visible log: {route}")
    loc = "LOC-015564"
    detail = "原自燃回合双语实跑，复现玩家红色和可见角色带色日志。隐藏、未点燃、无人敌对、未抽中和世界地图均维持原静默及随机流。"
    return {loc: (VERIFIED, detail)} if loc in selected and entries[loc]["site"] == "PANEL-0600C7CA-00C1" else {}


def hit_vomit_volume_evidence(local, stamp, preview, inventory):
    stamp = max(stamp, (preview / "QudZhBase.Liquids.xml").stat().st_mtime_ns)
    rows = csv_rows(inventory / "DLL代码变更清单.csv")
    [builder] = [row for row in rows if row["stock_token"] == "06003C24"]
    unchanged = ("XRL.World.Parts.VomitOnHit::FireEvent(", "XRL.Liquids.BaseLiquid::Drank(",
                 "XRL.Liquids.Parts.VomitOnDrink::Drank(", "XRL.Liquids.Parts.MessageOnDrink::Drank(")
    if (builder.get("drink_lookup_only") != "right-panel-then-native-review"
            or any(row["kind"] == "method" and any(call in row["signature"] for call in unchanged) for row in rows)):
        raise ValueError("The archived drink builder or downstream hit calls changed beside the two lookups.")
    routes = {(hit, chance) for hit in ("WeaponHit", "AttackerAfterDamage", "DealingMissileDamage", "WeaponMissileWeaponHit")
              for chance in (0, 100)}
    for (hit, chance), en, zh in paired_display_receipts(local, stamp, "hit-vomit-volume", ("route", "chance"), routes):
        expected = "NullReferenceException" if chance else None
        if (any(row["logs"] != 0 or row["error"] != expected or
                (row["blueprint"], row["slug"], row["component"]) != ("Putrescence", "putrid", "XRL.Liquids.Parts.VomitOnDrink")
                for row in (en, zh)) or (en["message"], zh["message"]) != ("It's disgusting!", "太难吃了！")):
            raise ValueError(f"The no-volume hit event has a different native outcome: {hit}/{chance}")
    return ("原版液体 XML 和中文合并 XML 均经原生加载器配置 VomitOnDrink。双语实跑四个受击事件和零概率分支，均无日志。"
            "触发时原方法传入空容器，组句在记录前抛出空引用。归档字节码保留同一链路，仅新增两次文字查表。")


def departed_starship_evidence(selected, entries, local, stamp, strings):
    source = "There is no starship to enter. The docking bay is empty."
    translated = strings["ShevaStarshipControl No Ship Message", source]
    routes = {(route,) for route in ("player", "npc", "elsewhere", "silent")}
    for (route,), en, zh in paired_display_receipts(local, stamp, "departed-starship", ("route",), routes):
        allowed = route == "elsewhere"
        if (any((row["allowed"], row["status"], row["action"], row["show"]) != (allowed, 0 if allowed else 30, True, allowed) for row in (en, zh))
                or en["turn"] != zh["turn"] or (en["popup"], zh["popup"]) != ((source, translated) if route == "player" else (None, None))
                or not complete_chinese(translated)):
            raise ValueError(f"The original starship blocker changed its departure, entry decision or display: {route}")
    loc = "LOC-003379"
    detail = "原星舰计时结束配置中文拒绝提示，实跑玩家、NPC、其他入口和无文本分支。保留原发射回合、拒绝状态和静默条件。"
    return {loc: (VERIFIED, detail)} if loc in selected and entries[loc]["site"] == "PANEL-0600A12E-005B" else {}


def rifle_reload_evidence(selected, entries, local, stamp, strings):
    source = "You need to reload! (=commandKey:CmdReload=)"
    methods = {
        "CommandSuppressiveFire": ("SuppressingFire", "SuppressiveFire Need Reload", "LOC-005469", "PANEL-0600C55B-01A6"),
        "CommandWoundingFire": ("WoundingFire", "WoundingFire Need Reload", "LOC-005470", "PANEL-0600C562-0193"),
    }
    variants = ("fallback-classic", "fallback-modern", "explicit", "wrong-type", "ready", "npc")
    cases = {(command, route) for command in methods for route in variants}
    for (command, route), en, zh in paired_display_receipts(local, stamp, "rifle-reload", ("command", "route"), cases):
        mode, context, _, _ = methods[command]
        fallback = route.startswith("fallback")
        expected_sounds = ["empty-rifle"] if fallback else ["bio-bow"] if route == "explicit" else []
        modern = route == "fallback-modern"
        if any((row["mode"], row["continued"], row["fired"], row["sounds"], row["keyReads"])
               != (mode, True, route == "ready", expected_sounds, [modern, modern] if fallback else []) for row in (en, zh)):
            raise ValueError(f"The original alternate fire changed selection, sound or binding requests: {command}/{route}")
        if fallback:
            key = "Shift-R" if modern else "R"
            expected = (source.replace("=commandKey:CmdReload=", key), strings[context, source].replace("=commandKey:CmdReload=", key))
            if (en["text"], zh["text"]) != expected or not complete_chinese(zh["text"].replace(key, "")):
                raise ValueError(f"The original alternate fire did not render its scoped reload binding: {command}/{route}")
        elif route == "explicit":
            if ("{{C|生体弓}}" not in zh["popup"] or zh["text"] != "生体弓的弹药已耗尽！"
                    or "organic bow" not in en["text"] or not en["text"].endswith(" exhausted!")):
                raise ValueError(f"The original weapon-specific refusal lost its priority or colored name: {command}")
        elif route == "wrong-type":
            if en["text"] != "You do not have a bow or rifle equipped!" or not complete_chinese(zh["text"]):
                raise ValueError(f"The original wrong-weapon refusal did not use its native scope: {command}")
        elif en["popup"] is not None or zh["popup"] is not None:
            raise ValueError(f"The native firing or NPC no-ammo branch emitted a popup: {command}/{route}")
    detail = "原替代射击实跑空枪的键位提示、命名武器原因优先、错误武器与 NPC 静默，双语保留缺弹声及可开火分支。"
    return {loc: (VERIFIED, detail) for _, _, loc, site in methods.values() if loc in selected and entries[loc]["site"] == site}


def cooking_trigger_evidence(selected, entries, local, stamp, strings):
    scope = "CookingDomainArmor_LargeAVBuff_ProceduralCookingTriggeredAction Notification"
    frame = strings[scope, "=subject.does:stiffen=."]
    cases = {("player-null",), ("player-empty",), ("npc-null",)}
    for (route,), en, zh in paired_display_receipts(local, stamp, "cooking-trigger-outlet", ("route",), cases):
        npc = route == "npc-null"
        trailing = [""] if route == "player-empty" else []
        expected = frame.replace("=subject.name=", "{{G|旅伴}}" if npc else "你")
        actions = ["apply", "notification"]
        if (any((row["av"], row["duration"], row["first"], row["last"])
                != (9, 50, actions, actions if trailing else []) for row in (en, zh))
                or zh["messages"] != [expected] + trailing or not complete_chinese(expected)
                or en["messages"] != ["The {{G|companion}} stiffens." if npc else "You stiffen."] + trailing):
            raise ValueError(f"The original cooking trigger changed effect, notification, or null/empty iteration: {route}")
    loc = "LOC-001855"
    detail = "原烹饪触发器先施加 50 回合护甲效果，再输出玩家及 NPC 中文通知。空和 null 分支双语实跑，原停止条件保持。"
    return {loc: (VERIFIED, detail)} if loc in selected and entries[loc]["site"] == "PANEL-0600867E-003A" else {}


def cooking_fixed_evidence(selected, entries, local, stamp, strings):
    transformations = {
        "crystal": ("CookingDomainSpecial_UnitCrystalTransform", "LOC-001870", "PANEL-0600872E-0054"),
        "slog": ("CookingDomainSpecial_UnitSlogTransform", "LOC-001858", "PANEL-06008727-0054"),
    }
    verified = {}
    cases = {(route,) for route in (*transformations, "base")}
    for (route,), en, zh in paired_display_receipts(local, stamp, "cooking-fixed", ("route",), cases):
        if route == "base":
            source = "You eat the meal. It's tastier than usual."
            expected = strings["BasicCookingEffect WellFedMessage", source]
            families = ["Hitpoints", "MA", "MS", "Quickness", "RandomStat", "Regeneration", "ToHit"]
            if (en["wellFedMessage"], zh["wellFedMessage"]) != (source, expected) or any(row["families"] != families for row in (en, zh)):
                raise ValueError("The original cooking initializer or normal campfire message path changed.")
            verified["LOC-015828"] = ("PANEL-0600845C-000B", "原烹饪效果构造器实际加载中文默认句。新烹饪的七种效果均按原流程传入当餐提示，覆盖默认字段。")
            continue
        prefix, loc, site = transformations[route]
        source = en["first"]
        expected = [strings[prefix + " Popups", line] for line in source]
        refusal = "Your genome has already undergone this transformation."
        refusal_scope = prefix + (" Failure" if route == "crystal" else " - Failure")
        if (len(source) != 6 or len(set(source)) != 6 or source[0] != "..." or expected[0] != "……"
                or zh["first"] != expected or not all(complete_chinese(line) for line in expected[1:])
                or en["repeated"] != [refusal] or zh["repeated"] != [strings[refusal_scope, refusal]]):
            raise ValueError(f"The original meal transformation or repeat popup changed: {route}")
        verified[loc] = (site, "原永久变形首次连续六条弹窗双语回放，确认首条省略号实际取中文 XML，重复食用拒绝及 NPC 静默保持。")
    return {loc: (VERIFIED, detail) for loc, (site, detail) in verified.items()
            if loc in selected and entries[loc]["site"] == site}


def invalid_redemption_evidence(selected, entries, local, stamp, strings):
    key = "That code is invalid."
    translated = strings["Redeem Code - Invalid code", key]
    cases = {(progress, route) for progress in (True, False) for route in ("empty", "escaped", "prefix")}
    for (progress, route), en, zh in paired_display_receipts(local, stamp, "invalid-redemption", ("withProgress", "route"), cases):
        if ((en["message"], zh["message"]) != (key, translated) or not complete_chinese(translated)
                or any((row["log"], row["push"], row["result"]) != (True, progress, False if progress else None) for row in (en, zh))):
            raise ValueError(f"The native invalid-code paths changed language, notification flags or termination: {progress}/{route}")
    sites = {
        "LOC-015801": "PANEL-06000256-000A", "LOC-006704": "PANEL-0601010A-0053", "LOC-006705": "PANEL-0601010A-00DF",
        "LOC-006499": "PANEL-0600DAEF-00CD", "LOC-006500": "PANEL-0600DAEF-0157",
    }
    detail = "原兑换入口实跑空值、须转义及错误前缀，两条异步流程调用同一中文无效码提示，保留日志、界面入栈与提前结束。"
    return {loc: (VERIFIED, detail) for loc, site in sites.items() if loc in selected and entries[loc]["site"] == site}


def save_failure_evidence(selected, entries, local, stamp, strings):
    key = ("There was a fatal exception attempting to save your game. Caves of Qud attempted to recover your prior save. "
           "You probably want to close the game and reload your most recent save. It'd be helpful to send the save and logs to support@freeholdgames.com")
    translated = strings["GameMain fatal exception while saving", key]
    expected = {"none": ["diagnostic", "popup"], "missing": ["diagnostic", "exists", "popup"],
                "restored": ["diagnostic", "exists", "restore", "popup"]}
    for (route,), en, zh in paired_display_receipts(local, stamp, "save-failure-notice", ("route",), {(route,) for route in expected}):
        if ((en["message"], zh["message"]) != (key, translated) or not complete_chinese(translated.replace("support@freeholdgames.com", ""))
                or "support@freeholdgames.com" not in translated
                or any((row["calls"], row["log"], row["push"]) != (expected[route], False, False) for row in (en, zh))):
            raise ValueError(f"The native save error changed its diagnostic order, popup or support address: {route}")
    loc = "LOC-000417"
    detail = "原保存失败方法实跑跳过备份、未找到备份和恢复备份三路，再进入原异步提示。中文正文、支持地址、诊断顺序及无日志标志通过。"
    return {loc: (VERIFIED, detail)} if loc in selected and entries[loc]["site"] == "PANEL-06003747-005E" else {}


def old_save_warning_evidence(selected, entries, local, stamp, strings):
    key = ("That save file looks like it's from an older save format revision (=gameVersion=). Sorry!\n\n"
           "You can probably change to a previous branch in your game client and get it to load if you want to finish it off.")
    localized = strings["MainMenu Continue Menu Popup older save", key]
    outlets = {"0600ED3C": "Show", "0600E612": "ShowAsync"}
    cases = {(token, version) for token in outlets for version in ("2.0.167.0", "{{Y|2.0.180.0}}")}
    for (token, version), en, zh in paired_display_receipts(local, stamp, "older-save-popup", ("token", "version"), cases):
        expected = tuple(frame.replace("=gameVersion=", version) for frame in (key, localized))
        if ((en["text"], zh["text"]) != expected or not complete_chinese(zh["text"].replace(version, ""))
                or any(row["popup"] != outlets[token] for row in (en, zh))):
            raise ValueError(f"The stock save format warning lost its version, translation form or outlet: {token}/{version}.")
    sites = {"LOC-006596": "PANEL-0600ED3C-0570", "LOC-006550": "PANEL-0600E612-01DA"}
    detail = "原版字节码确认存档格式低于 395 时调用同一个提示模板并直接传入弹窗。原模板函数实跑双语和带颜色版本号。"
    return {loc: (VERIFIED, detail) for loc, site in sites.items() if loc in selected and entries[loc]["site"] == site}


def load_error_popup_evidence(selected, entries, local, stamp, strings):
    loc = "LOC-006576"
    if loc not in selected or entries[loc]["site"] != "PANEL-0600E89A-0E97":
        return {}
    sources = {
        "corrupt": "That save file appears to be corrupt, you can try to restore the backup in your save directory (=path=.sav.gz.bak) by removing the 'bak' file extension.",
        "mod error": "That save file is likely not loading because of a mod error from =mod= (=name=), make sure the correct mods are enabled or contact the mod author.",
        "older format": "That save file looks like it's from an older save format revision (=version=). Sorry!\n\n"
                        "You can probably change to a previous branch in your game client and get it to load if you want to finish it off.",
        "newer format": "That save file looks like it's from a newer save format revision (=version=).\n\n"
                        "You can probably change to a newer branch in your game client and get it to load if you want to finish it off.",
    }
    cases = {(route, show) for route in sources for show in (True, False)}
    for (route, show), en, zh in paired_display_receipts(local, stamp, "load-error-popup", ("route", "show"), cases):
        source = sources[route]
        translated = strings["GameMain save file " + route, source]
        native_calls = ["exists", "open", "decompress", "header", "version", "release", "classify",
                        "mod diagnostic" if route == "mod error" else "diagnostic"]
        if (any(en[key] != zh[key] for key in en.keys() - {"text"}) or en["calls"] != native_calls
                or en["path"] != "<...>/CavesOfQud/测试 读取" or en["mod"] != "Fixture Addon"
                or (route == "mod error") != bool(en["method"])):
            raise ValueError(f"The stock load error changed its diagnostic, file path or mod classification: {route}/{show}.")
        args = {"path": en["path"], "version": en["version"], "name": en["method"] or "", "mod": en["mod"]}
        expected = tuple(re.sub(r"=([\w]+)=", lambda match: args[match[1]], text) for text in (source, translated))
        if ((en["text"], zh["text"]) != (expected if show else (None, None))
                or not complete_chinese(re.sub(r"=\w+=|\.sav\.gz\.bak|\.bak", "", translated))):
            raise ValueError(f"The native load exception lost its translation, arguments or silent route: {route}/{show}.")
    return {loc: (VERIFIED, "原 LoadGame 异常路径实跑损坏、模组错误、新旧格式四种分类及各自静默分支。既有 XML 保留路径、版本号、模组名、诊断和弹窗顺序。")}


def level_up_evidence(selected, entries, local, stamp):
    for (level,), en, zh in paired_display_receipts(local, stamp, "native-level-up", ("level",), {(3,), (6,)}):
        initial = level == 3
        hp = en["hp"]
        native_counts = (hp, 2, 1, int(initial), 10 if initial else 11)
        if any(tuple(row[key] for key in ("hp", "sp", "mp", "ap", "strength")) != native_counts for row in (en, zh)):
            raise ValueError(f"The original level-up stat changes differ between languages: {level}")
        expected_zh = [f"你升到了 {{{{C|{level}}}}} 级！", f"你的生命值上限增加 {{{{rules|{hp}}}}} 点。",
                       "你获得了 {{rules|2}} 点技能点。", "你获得了 {{rules|1}} 点变异点。",
                       "你获得了 {{rules|1}} 点属性点。" if initial else "你的每项属性都增加了 {{rules|1}} 点。"]
        expected_en = [f"You have gained a level! You are now level {{{{C|{level}}}}}!",
                       f"You gain {{{{rules|{hp}}}}} " + ("hitpoint" if hp == 1 else "hitpoints"),
                       "You gain {{rules|2}} Skill Points", "You gain {{rules|1}} Mutation Point",
                       "You gain {{rules|1}} Attribute Point" if initial else "You gain {{rules|1}} to each attribute"]
        if (en["popup"], zh["popup"]) != ("\n".join(expected_en), "\n".join(expected_zh)):
            raise ValueError(f"The original detailed level-up popup changed its order, values or language: {level}")
    loc = "LOC-003135"
    detail = "原升级方法实跑 3 级单属性点和 6 级全属性提升，弹窗按原顺序显示生命值、技能点、变异点与属性收益，双语数值和颜色通过。"
    return {loc: (VERIFIED, detail)} if loc in selected and entries[loc]["site"] == "PANEL-06009BC7-0208" else {}


def blink_escape_log_evidence(selected, entries, local, stamp, strings):
    source_key = "Fate intervenes and you deal no damage to =object.the.name=."
    displayed = strings["", source_key].replace("=object.name=", "{{C|守卫}}")
    cases = {
        "player": (True, ["reality", "ready", "teleport"]), "npc": (True, ["reality", "ready", "teleport"]),
        "no-source": (True, ["reality", "ready", "teleport"]), "reality": (False, ["reality"]),
        "discharged": (False, ["reality", "ready"]), "missed": (False, ["reality"]),
        "unavoidable": (False, []), "world": (False, []), "no-target": (False, []),
    }
    for (route,), en, zh in paired_display_receipts(local, stamp, "blink-escape-log", ("route",), {(route,) for route in cases}):
        success, calls = cases[route]
        if (any((row["success"], row["amount"], row["calls"]) != (success, 0 if success else 23, calls) for row in (en, zh))
                or (en["seed"], en["next"]) != (zh["seed"], zh["next"])
                or (en["text"], zh["text"]) != (("Fate intervenes and you deal no damage to the {{C|guard}}.", displayed)
                                                  if route == "player" else (None, None))):
            raise ValueError(f"The native blink escape did not preserve its notification, damage or teleport decision: {route}")
    loc = "LOC-004410"
    detail = "原紧急传送器在玩家攻击时实跑共用中文伤害落空日志，核对角色名、伤害清零、闪现请求和原判定顺序。"
    return {loc: (VERIFIED, detail)} if loc in selected and entries[loc]["site"] == "PANEL-0600B1AE-00DB" else {}


def abandon_hope_evidence(selected, entries, local, preview, stamp, strings):
    source = "You abandoned all hope."
    translated = strings["Core AbandonHope DeathReason", source]
    ides = strings["Calendar Day 15", "Ides"]
    catalog = preview / "Strings.Quests.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns)
    [frame] = [value(node) for node in ET.parse(catalog).iter("string")
               if (node.get("Context"), node.get("ID")) == ABANDON_HOPE_ENTRY and node.get("QudL10nScoped") == "true"]
    dates = {1: ("1st", "1日"), 15: ("Ides", "的" + ides), 16: ("16th", "16日")}
    for (day,), en, zh in paired_display_receipts(local, stamp, "abandon-hope", ("day",), {(day,) for day in dates}):
        ordinal, chinese_day = dates[day]
        if (any((row["reason"], row["score"], row["category"], row["running"]) != (reason, reason + "\n", "exit", True)
                for row, reason in ((en, source), (zh, translated)))
                or not en["journal"].startswith(f"On the {ordinal} of ") or not en["journal"].endswith(", you abandoned all hope.")
                or not zh["journal"].endswith("月" + chinese_day + "，" + translated + MARK)
                or "=reviewZhMonthDay=" not in frame or not frame.endswith(MARK) or not complete_chinese(zh["journal"])):
            raise ValueError(f"The native abandonment did not preserve its calendar date or score: {day}")
    loc = "LOC-016406"
    detail = "原放弃希望的原因由内置查表取得，在结束成绩中实跑同一文本，原退出分类和运行控制保持。"
    return {loc: (VERIFIED, detail)} if loc in selected and entries[loc]["site"] == "PANEL-0600457C-0010" else {}


def native_harvest_evidence(local, preview, stamp):
    base, overlay = (preview / name for name in ("QudZhBase.Strings.zh.xml", "Strings.Quests.zh.xml"))
    active = {}
    for catalog in (base, overlay):
        for node in ET.parse(catalog).iter("string"):
            context = node.get("Context", "")
            if context.startswith("Harvestable "):
                active[context] = value(node)
    stamp = max(stamp, base.stat().st_mtime_ns, overlay.stat().st_mtime_ns)
    for context in ("FromRandomTable", "FromRandomTable ShowSource", "ShowSource", "Harvest"):
        frame = active["Harvestable " + context]
        if "=verb|reviewZhAction:harvest=" not in frame or any(alias in frame for alias in NATIVE_HARVEST_ARGS):
            raise ValueError(f"The current harvest frame changed its action source: {context}")
    cases = {
        "table": (1, False, "你采到了{{Y|果实}}。", "You harvest a {{Y|fruit}}."),
        "table-source": (1, True, "你从东边的{{G|枝条}}上采到了{{Y|果实}}。", "You harvest a {{G|branch}} to the east into a {{Y|fruit}}."),
        "direct": (2, True, "你从东边采到了 2 份{{Y|果实}}。", "You harvest two {{Y|fruit}} from the east."),
        "direct-source": (1, True, "你从{{G|枝条}}上拆取了 1 份{{Y|果实}}。", "You break down a {{G|branch}} into a {{Y|fruit}}."),
        "direct-source-many": (2, False, "你从东边的{{G|枝条}}上拆取了 2 份{{Y|果实}}。", "You break down a {{G|branch}} to the east into two {{Y|fruit}}."),
        "caller-override": (1, True, "你从{{G|枝条}}上采到了 1 份{{Y|果实}}。", "You harvest a {{G|branch}} into a {{Y|fruit}}."),
        "empty": (0, True, active["Harvestable Player NothingLeft"], "There is nothing left to harvest."),
    }
    for (route,), en, zh in paired_display_receipts(local, stamp, "native-harvest", ("route",), {(route,) for route in cases}):
        count, dialog, localized, source = cases[route]
        comparison = {"direct": "Harvestable Harvest", "direct-source-many": "Harvestable WithVerb v2"}.get(route)
        if (any((row["count"], row["success"], row["Ripe"], row["energy"], row["Dialog"], row["Popup"])
                != (count, count > 0, count == 0, 1000 if count else 0, dialog, False) for row in (en, zh))
                or any(row["comparison"] != comparison for row in (en, zh))
                or not complete_chinese(zh["text"]) or (zh["text"], en["text"]) != (localized, source)):
            raise ValueError(f"The original harvest action changed its result, action, direction or message: {route} / {zh['text']}")
    return NATIVE_HARVEST_DETAIL


def salum_observation_evidence(selected, entries, local, stamp, strings):
    source = "Qud was once called Salum."
    translated = strings["Journal - Observations", source]
    stock = ROOT.parent / "CoQ_Data/StreamingAssets/Base/Conversations.xml"
    if not any(node.get("RevealObservation") == "QudSalum" for node in ET.parse(stock).iter()):
        raise ValueError("No stock conversation reveals the original Salum observation.")
    for _, en, zh in paired_display_receipts(local, stamp, "salum-observation", ("route",), {("conversation",)}):
        for row, shown in ((en, source), (zh, translated)):
            if (row["ID"] != "QudSalum" or not row["Rumor"] or not row["Revealed"] or row["count"] != 3
                    or row["text"] != shown or not row["shown"].startswith("{{W|" + shown + "}}\n\n")):
                raise ValueError("The native Salum observation lost its popup, rumor state or identity.")
        if not complete_chinese(zh["shown"]):
            raise ValueError("The native Salum observation popup contains untranslated prose.")
    loc = "LOC-000173"
    detail = "原版对话 XML 揭示 QudSalum，双语回放 InitializeObservations 和 RevealObservation，核对短文、弹窗与重复揭示不再输出。"
    return {loc: (VERIFIED, detail)} if loc in selected and entries[loc]["site"] == "PANEL-0600279F-002E" else {}


def paired_container_cause_evidence(selected, entries, local, preview, stamp, strings):
    source = "You broke apart."
    translated = strings["DoubleContainer BeforeDeath", source]
    catalog = preview / "Strings.Quests.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns)
    [frame] = [value(node) for node in ET.parse(catalog).iter("string")
               if node.get("Context") == "QudL10n.RightPanelLog.DeathReason.Special" and node.get("ID") == source]
    displayed = frame.replace("=victim=", "你")
    for (route,), en, zh in paired_display_receipts(local, stamp, "paired-container-cause", ("route",), {("die",), ("destroy",)}):
        if (en["raw"] != source or zh["raw"] != translated or en["running"] or zh["running"]
                or en["popup"] != (source if route == "die" else "You die! (good job)") or zh["popup"] != displayed
                or (route == "destroy" and any(row["journal"] is not None for row in (en, zh)))
                or (route == "die" and (not en["journal"].endswith(", you broke apart.")
                                        or not zh["journal"].endswith("月16日，" + displayed)))):
            raise ValueError(f"The stock paired-container cause did not reach its correct display: {route}")
    loc = "LOC-016414"
    detail = "三个原调用共用 BrokeApartMessage，双语回放 Die 和 Destroy 的原死亡流程，核对原因、弹窗、日志和分数界面。"
    return {loc: (VERIFIED, detail)} if loc in selected and entries[loc]["site"] == "PANEL-0600BE91-000A" else {}


def fabrication_default_evidence(selected, entries, local, preview, stamp, strings):
    catalog = preview / "Strings.Quests.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns)
    scope = "QudL10n.RightPanelLog.FabricationAction"
    frames = {node.get("ID"): value(node) for node in ET.parse(catalog).iter("string") if node.get("Context") == scope}
    default_verb = strings["FabricateFromSelf Default FabricateVerb", "fabricate"]
    for (route,), en, zh in paired_display_receipts(local, stamp, "fabrication-default", ("route",), {("unset",), ("empty",)}):
        count, material = (1, None) if route == "unset" else (2, "debris and scraps")
        frame = frames["Fabricated" if material is None else "Fabricated.Material"]
        display = (frame.replace("=actor=", "你").replace("=item=", "石块").replace("=amount=", str(count))
                   .replace("=source=", frames[material].removesuffix(MARK) if material else ""))
        if ((en["stockVerb"], zh["stockVerb"]) != ("fabricate", default_verb)
                or any((row["count"], row["material"], row["cost"], row["transfers"], row["logs"]) != (count, material, 0, count, 1)
                       or row["before"] != row["after"] for row in (en, zh))
                or not en["text"].startswith("You fabricate ") or zh["text"] != display or not display.endswith(MARK)
                or not complete_chinese(display)):
            raise ValueError(f"The original fabrication action lost the default verb, material, quantity or resulting log: {route}")
    loc = "LOC-015887"
    detail = "未配置动词和空动词实跑原制造动作，原 getter 在进入现有日志出口前缓存译词。双语核对自身材料、残骸原料、成品数量和生命值。"
    return {loc: (VERIFIED, detail)} if loc in selected and entries[loc]["site"] == "PANEL-06009AA3-0018" else {}


def caravan_note_evidence(selected, entries, local, preview, stamp):
    catalog = preview / "Strings.Quests.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns)
    source = "A {{w|dromad}} caravan"
    [note] = [node for node in ET.parse(catalog).iter("string")
              if node.get("Context") == "QudL10n.TMP-G300-030-DROMAD-NOTE" and node.get("ID") == source]
    translated = value(note)
    routes = {(name,) for name in ("create", "reveal", "already")}
    for (route,), en, zh in paired_display_receipts(local, stamp, "caravan-note", ("route",), routes):
        for row, shown in ((en, source), (zh, translated)):
            if (row["raw"] != source or row["display"] != shown or row["ID"] != "DromadMerchant_" + row["ZoneID"]
                    or row["Category"] != "Merchants" or row["Attributes"] != ["dromad", "merchant"]
                    or not row["Revealed"] or not row["Tradable"]
                    or len(row["messages"]) != (0 if route == "already" else 2)
                    or (route != "already" and shown.casefold() not in row["messages"][1].casefold())):
                raise ValueError(f"The original caravan note changed its identity, display or reveal: {route}")
        if (en["share"] != "The location of a {{w|dromad}} caravan" or zh["share"] != translated + "的位置" + MARK
                or not all(complete_chinese(text) for text in (zh["display"], zh["share"], *zh["messages"]))):
            raise ValueError(f"The caravan map or journal display is incomplete: {route}")
    loc = "LOC-011468"
    return {loc: (VERIFIED, CARAVAN_NOTE_DETAIL)} if loc in selected and entries[loc]["site"] == "PANEL-06009A2F-00A0" else {}


def opening_popup_evidence(selected, entries, local, preview, stamp):
    catalog = preview / "Strings.Quests.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns)
    contexts = {node.get("Context"): value(node) for node in ET.parse(catalog).iter("string")
                if (node.get("Context") or "").startswith("Opening Story Dialog - ")}
    alternate = contexts["Opening Story Dialog - Alternate"]
    if "=villageZeroName|reviewZhOpeningZone=" not in alternate or not alternate.endswith(MARK):
        raise ValueError("The opening narrative lost its display-only zone caption or review mark.")
    routes = {(name,) for name in ("joppa", "alternate", "tutorial", "legacy", "explicit", "custom-name")}
    for (route,), en, zh in paired_display_receipts(local, stamp, "opening-popup", ("route",), routes):
        for row in (en, zh):
            if (row["actions"] != ["hide", "popup", "tutorial", "journal"] or not row["removed"] or row["repeated"] is not None
                    or row["state"] != (None if route == "joppa" else row["raw"]) or "=" in row["text"] or "$" in row["text"]):
                raise ValueError(f"The original opening used the wrong stored name or execution sequence: {route}")
        expected = ("乔帕" if route == "joppa" else zh["raw"] if route == "custom-name" else "青苇村")
        if en["raw"] != zh["raw"] or en["place"] != en["raw"] or zh["place"] != expected:
            raise ValueError(f"The opening changed its raw name or journal caption: {route}")
        if route in {"alternate", "joppa", "tutorial"} and not complete_chinese(zh["text"]):
            raise ValueError(f"The original opening used incomplete Chinese prose: {route}")
        if route in {"alternate", "custom-name"} and ("{{g|" + expected + "}}" not in zh["text"] or not zh["text"].endswith(MARK)):
            raise ValueError(f"The opening popup lost its rendered village or review mark: {route}")
    loc = "LOC-003329"
    return {loc: (NEW, OPENING_POPUP_DETAIL)} if loc in selected and entries[loc]["site"] == "PANEL-0600A0EC-014E" else {}


def sultan_surface_evidence(selected, entries, local, preview, stamp):
    inputs = (preview / "QudZhBase.Strings.zh.xml", preview / "Strings.Quests.zh.xml")
    stamp = max(stamp, *(file.stat().st_mtime_ns for file in inputs))
    frames = {node.get("Context"): value(node) for file in inputs for node in ET.parse(file).iter("string")
              if (node.get("Context") or "").startswith("SultanRegionSurface ") and node.get("QudL10nScoped") == "true"}
    if len(frames) != 3 or any("=regionName|reviewZhGeneratedName|reviewZhWithoutMark=" not in text
                               or not text.endswith(MARK) for text in frames.values()):
        raise ValueError("The native Sultan visit templates lost their shared place rendering.")
    routes = {(name,) for name in ("quest", "xp", "veto", "no-text")}
    for (route,), en, zh in paired_display_receipts(local, stamp, "sultan-surface", ("route",), routes):
        popup = route in {"quest", "xp"}
        label = "{{Y|盐丘}}"
        if any(en[k] != zh[k] for k in ("raw", "actions", "xp", "quest", "reveal", "color", "world", "choice")):
            raise ValueError(f"The Sultan surface changed its original visit state: {route}")
        for row in (en, zh):
            shown = label if row is zh else row["raw"]
            if (row["actions"] != ["quest" if route == "quest" else "xp", "cell", "secret-after-popup" if popup else "secret"]
                    or bool(row["shown"]) != popup or (popup and shown not in row["shown"])
                    or not row["reveal"] or row["color"] != "g" or any(shown not in row[k] for k in ("Text", "Gospel"))
                    or (row is zh or route == "quest") and shown not in row["Mural"]
                    or row["warnings"] != (1 if row is en and route != "quest" else 0)):
                raise ValueError(f"The Sultan surface lost its popup, title, map mark or original order: {route}")
        if (not all(complete_chinese(zh[k]) and zh[k].endswith(MARK) for k in ("Text", "Mural", "Gospel"))
                or (popup and not complete_chinese(zh["shown"]))):
            raise ValueError(f"The rendered Sultan visit contains untranslated fragments: {route}")
    loc = "LOC-005114"
    return {loc: (NEW, SULTAN_SURFACE_DETAIL)} if loc in selected and entries[loc]["site"] == "PANEL-0600C000-0304" else {}


def item_quest_evidence(selected, entries, local, preview, stamp):
    payload = preview / "historyspice.qudzh.json"
    stamp = max(stamp, payload.stat().st_mtime_ns, (preview / "QudZhBase.Strings.zh.xml").stat().st_mtime_ns)
    spice = json_read(payload)["spice"]["nativeTemplateReview"]["commonPhrases"]
    design = {row["id"]: row for row in json_read(AUDIT.parent / "loc-design-marks.json")
              if row["id"].startswith("PANEL-VILLAGE-SPICE-")}
    keys = {(mode, seed) for mode in ("SacredItem", "PersonalFavor") for seed in range(64)} | {("default-fallback", 0)}
    prefix = "spice.nativeTemplateReview.commonPhrases."
    seen = {}
    forms = set()
    for (story, seed), en, zh in paired_display_receipts(local, stamp, "specific-item-quests", ("story", "seed"), keys):
        text = ("title", "sanctity", "locateName", "locateText", "returnName", "returnText")
        if (not all(complete_chinese(zh[field]) for field in text)
                or any(en[field] != zh[field] for field in ("world", "choice", "domain", "history"))):
            raise ValueError(f"The localized specific-item quest changed its sequence or missed text: {story}/{seed}")
        if (zh["locateName"] != "寻找石筹" or zh["locateText"] != "前往岚湾，寻找石筹。"
                or zh["returnName"] != "把石筹带回青苇村" or zh["returnText"] != "把石筹带回青苇村，然后去找守村人交谈。"):
            raise ValueError(f"The original quest steps changed their binding or order: {story}/{seed}")
        title = zh["title"]
        if story == "default-fallback":
            if (title != "石筹" or en["title"].lower() != "the stone token"
                    or en["intro"] != zh["intro"] or en["intro"] != "ERROR: Unknown quest story type"):
                raise ValueError("The original defensive quest title did not use the expected item name.")
            form = "item"
        elif story == "SacredItem":
            form = "item" if en["title"].lower() == "the stone token" else "sanctity"
            expected = "石筹" if form == "item" else zh["sanctity"]
            if title != expected or zh["sanctity"] not in zh["intro"]:
                raise ValueError(f"The sacred quest did not use its expected name or sanctity: {seed}/{title}")
        else:
            raw = en["title"].lower()
            form = "item" if "keeper" not in raw else "giver and item" if "stone token" in raw else "giver"
            if (form == "item" and title != "石筹" or form != "item" and "守村人" not in title
                    or form == "giver and item" and "寻找石筹" not in title):
                raise ValueError(f"The personal favor title did not match its original branch: {seed}/{title}")
        forms.add((story, form))
        if en["sanctity"].endswith("the Morning Star") != zh["sanctity"].startswith("晨星"):
            raise ValueError(f"The original quest sacred object was changed by translation: {story}/{seed}")
        en_paths = [pick["path"] for pick in en["picks"]]
        zh_paths = [pick["path"].replace("spice.nativeTemplateReview.", "spice.", 1) for pick in zh["picks"]]
        if en_paths != zh_paths:
            raise ValueError(f"The quest words used a different pool or chosen index: {story}/{seed}")
        for stock, pick in zip(en["picks"], zh["picks"]):
            if not pick["path"].startswith(prefix):
                continue
            field, index = pick["path"].removeprefix(prefix).removesuffix("]").rsplit("[", 1)
            if field not in {"sanctity", "helping"}:
                continue
            value = spice[field][int(index)]
            display = title if field == "helping" else zh["sanctity"]
            token = value
            if field == "sanctity" and value.startswith("=spice:"):
                token = next(candidate["raw"] for candidate in zh["picks"] if candidate["path"].startswith(prefix + "wisdom["))
            if value != pick["raw"] or token not in display:
                raise ValueError(f"Selected quest vocabulary did not appear in the correct output: {story}/{seed}/{field}")
            seen.setdefault((field, int(index)), (stock["raw"], value, display, story, seed))
    if forms != {("SacredItem", "item"), ("SacredItem", "sanctity"), ("PersonalFavor", "item"),
                 ("PersonalFavor", "giver"), ("PersonalFavor", "giver and item"), ("default-fallback", "item")} or len(seen) != 9:
        raise ValueError(f"The original quest did not reach all title frames or vocabulary: {forms} / {seen.keys()}")
    verified = {loc: (VERIFIED, evidence + "。实际构建 128 个双语任务，任务步骤、经验、对话门控及随机序列均通过。")
                for loc, (site, evidence) in ITEM_QUEST_SITES.items()
                if loc in selected and entries[loc]["site"] == site
                and entries[loc]["strategy"] == "generated_quest_display_label"}
    fallback_loc = "LOC-012346"
    if fallback_loc in selected and entries[fallback_loc]["site"] == "PANEL-060070BB-019F":
        verified[fallback_loc] = (VERIFIED, "新世界的原任务生成器只抽取圣物和私事。另用非法故事值离线强制进入防御分支，实际标题调用原中文物品名模板，英文、任务注册及步骤保持。")
    for loc in selected:
        entry = entries[loc]
        if entry["strategy"] != "localized_quest_name_spice" or entry["site"] not in design:
            continue
        site = entry["site"]
        field, index = site.removeprefix("PANEL-VILLAGE-SPICE-").split(":")
        original, value, display, story, seed = seen[field, int(index)]
        variant = design[site]["design"]["variants"][0]
        if (variant["id"].replace("=^:", "=spice:commonPhrases.") != original or variant["zh"] != value):
            raise ValueError(f"Selected quest vocabulary does not match the audited row: {site}")
        verified[loc] = (VERIFIED, f"原寻物任务 {story} 种子 {seed} 命中 {field}[{index}]。"
                                   f"同一中文词库位置进入实际任务输出「{display}」，保留抽取次序。")
    return verified


def thirst_evidence(selected, entries, local, preview, stamp):
    stamp = max(stamp, (preview / "QudZhBase.Strings.zh.xml").stat().st_mtime_ns)
    expected = {(route, amphibious) for route in ("local", "travel", "suppressed", "hydrated", "companion-popup", "companion-log")
                for amphibious in (False, True)}
    for (route, amphibious), en, zh in paired_display_receipts(local, stamp, "thirst-notices", ("route", "amphibious"), expected):
        if any(en[key] != zh[key] for key in ("result", "penalty", "category", "water", "suppressed", "notified")):
            raise ValueError(f"The original thirst route changed health, timing or behavior: {route}/{amphibious}")
        if route in {"hydrated", "suppressed"}:
            if en["message"] is not None or zh["message"] is not None:
                raise ValueError(f"The original thirst route emitted an unexpected warning: {route}/{amphibious}")
        elif not complete_chinese(zh["message"]) or not en["message"]:
            raise ValueError(f"The original thirst route did not emit both language variants: {route}/{amphibious}")
        if route in {"local", "suppressed"} and (en["reason"], zh["reason"]) != ("You died of thirst.", "你渴死了。"):
            raise ValueError(f"The original thirst death reason was not recorded: {route}/{amphibious}")
        if route.startswith("companion") and (
                not zh["message"].startswith("{{R|") or "{{Y|绒尾}}" not in zh["message"]):
            raise ValueError(f"The companion thirst notice lost its color or target: {route}/{amphibious}")
    return {loc: (VERIFIED, evidence) for loc, (site, evidence) in THIRST_SITES.items()
            if loc in selected and entries[loc]["site"] == site}


def sunder_evidence(selected, entries, local, preview, stamp):
    stamp = max(stamp, (preview / "QudZhBase.Strings.zh.xml").stat().st_mtime_ns)
    expected = {(route,) for route in ("nosebleed", "processor leak", "hemorrhage", "blast")}
    seen = set()
    for (route,), en, zh in paired_display_receipts(local, stamp, "sunder-source", ("route",), expected):
        if any(en[key] != zh[key] for key in ("damage", "next")):
            raise ValueError(f"The original mental ability changed its damage or draw state: {route}")
        if route == "blast":
            if not complete_chinese(zh["text"]) or "%d" in zh["text"] or "%d" not in zh["reason"]:
                raise ValueError("The original mental blast did not bind its hit count and amount.")
            seen.add(route)
            continue
        if [pick["key"] for pick in en["source"]] != ["psychic attack", route] or (
                [pick["key"] for pick in zh["source"]] != ["psychic attack", route]
                or not all(complete_chinese(pick["text"]) for pick in zh["source"])
                or not zh["reason"].startswith("你死于") or not complete_chinese(zh["text"])):
            raise ValueError(f"The original circulatory move lost its cause or visible output: {route}")
        seen.update({"psychic attack", route})
    return {loc: (VERIFIED, evidence) for loc, (site, route, evidence) in SUNDER_SITES.items()
            if route in seen and loc in selected and entries[loc]["site"] == site}


def stock_liquid_action_evidence(selected, entries, local, preview, stamp):
    stamp = max(stamp, (preview / "QudZhBase.Strings.zh.xml").stat().st_mtime_ns)
    silent = {"early-empty", "npc", "pour-hidden-1", "pour-hidden-3"}
    visible = {"early-text", "water", "hunger", "both", "unchanged", "fizz", "amphibious"}
    visible.update(f"pour-{route}-{amount}" for route in ("self", "seen") for amount in (1, 3))
    for (route,), en, zh in paired_display_receipts(local, stamp, "stock-liquid-actions", ("route",), {(route,) for route in silent | visible}):
        if any(en[key] != zh[key] for key in ("channel", "result", "amount", "exit", "water", "hunger", "calls")):
            raise ValueError(f"The original liquid action changed its state or display channel: {route}")
        if route in silent:
            if en["text"] is not None or zh["text"] is not None:
                raise ValueError(f"The original liquid action changed a silent gate: {route}")
        elif not complete_chinese(zh["text"]) or not en["text"]:
            raise ValueError(f"The original liquid action did not produce complete bilingual text: {route}")
    return {loc: (VERIFIED, evidence) for loc, (site, evidence) in STOCK_LIQUID_ACTION_SITES.items()
            if loc in selected and entries[loc]["site"] == site}


def take_liquid_evidence(selected, entries, local, preview, stamp):
    base = preview / "QudZhBase.Strings.zh.xml"
    stamp = max(stamp, base.stat().st_mtime_ns)
    source = "You don't have enough primordial soup."
    [translation] = [node for node in ET.parse(base).iter("string") if node.get("ID") == source
                     and node.get("Context") == "Conversation PaxKlanq2.BuildGolem.GolemThreeDaysChoice.TakeLiquid"]
    for (route,), en, zh in paired_display_receipts(local, stamp, "take-liquid", ("route",), {("short",), ("enough",)}):
        expected = (False, 19, 19) if route == "short" else (True, 21, 1)
        if any(tuple(row[key] for key in ("enter", "before", "after")) != expected for row in (en, zh)):
            raise ValueError(f"The original take-liquid gate or consumption changed: {route}")
        texts = (source, value(translation).strip()) if route == "short" else (None, None)
        if (en["text"], zh["text"]) != texts or (route == "short" and not complete_chinese(zh["text"])):
            raise ValueError(f"The original take-liquid popup used the wrong bilingual string: {route}")
    sites = {
        "LOC-001688": "PANEL-06007F6F-0027",
        "LOC-015845": "PANEL-CONVERSATION-XML-Conversation PaxKlanq2.BuildGolem.GolemThreeDaysChoice.TakeLiquid",
    }
    detail = ("原 Klanq 对话蓝图的 TakeLiquid 使用内置中文。19 特拉姆触发原缺量弹窗且不消耗，"
              "21 特拉姆通过原确认入口后才消耗 20 特拉姆；英文仍显示原句。")
    return {loc: (VERIFIED, detail) for loc, site in sites.items() if loc in selected and entries[loc]["site"] == site}


def golem_materials_evidence(selected, entries, local, preview, stamp):
    base = preview / "QudZhBase.Strings.zh.xml"
    stamp = max(stamp, base.stat().st_mtime_ns)
    source = "You haven't provided the mound with all the necessary materials."
    context = "Conversation PaxKlanq2.BuildGolem.GolemThreeDaysChoice.BuildGolem"
    [translation] = [node for node in ET.parse(base).iter("string") if node.get("ID") == source
                     and node.get("Context") == context]
    localized = value(translation).strip()
    routes = {("no-system",), ("materials-missing",), ("ready",)}
    for (route,), en, zh in paired_display_receipts(local, stamp, "golem-materials", ("route",), routes):
        ready = route == "ready"
        if (any((row["enter"], row["requestedTicks"], row["clock"]) != (ready, 3600 if ready else 0, 12000)
                for row in (en, zh)) or (en["text"], zh["text"]) != ((None, None) if ready else (source, localized))
                or not complete_chinese(localized)):
            raise ValueError(f"The original golem material prompt or build request changed: {route}")
    sites = {"LOC-001632": "PANEL-06007E6D-0033", "LOC-015844": "PANEL-CONVERSATION-XML-" + context}
    proof = ("原版对话树把内置译文交给 BuildGolem。缺系统或缺材料时拒绝并弹窗，材料检查通过后静默，"
             "确认时发出原三天建造请求。英文回放仍显示原句。")
    return {loc: (VERIFIED, proof) for loc, site in sites.items() if loc in selected and entries[loc]["site"] == site}


def configured_death_evidence(selected, entries, local, preview, stamp):
    base = preview / "QudZhBase.Strings.zh.xml"
    overlay = preview / "QudZhBase.Objects.xml"
    stamp = max(stamp, base.stat().st_mtime_ns, overlay.stat().st_mtime_ns)
    source = "{{W|=subject.T= =verb:dissipate= into a cloud of reproductive spores.}}"
    [translation] = [node for node in ET.parse(base).iter("string") if node.get("ID") == source
                     and node.get("Context") == "QudNativeReview CustomDeathMessage Value"]
    localized = value(translation)
    names = ("Pax Klanq", "帕克斯·克兰克")
    templates = {
        "visible": ("{{W|Pax Klanq dissipates into a cloud of reproductive spores.}}",
                    localized.replace("=subject.name:withTitles=", names[1])),
        "explicit": ("An explicit death notice.",) * 2,
        "unregistered": tuple("{{W|" + name + " left an unregistered notice.}}" for name in names),
        **dict.fromkeys(("hidden", "empty", "suppressed"), (None, None)),
    }
    if not localized.endswith(MARK) or not complete_chinese(templates["visible"][1]):
        raise ValueError("The configured death template lost its Chinese text, replacement or review mark.")
    routes = {(id, route) for id in ("BasePaxKlanq", "PaxKlanq", "PaxKlanq2") for route in templates}
    for (id, route), en, zh in paired_display_receipts(local, stamp, "configured-death", ("id", "route"), routes):
        expected = templates[route]
        if ((en["name"], zh["name"]) != names or (en["text"], zh["text"]) != expected
                or any(row["source"] != source or row["outlet"] != ("log" if text is not None else None)
                       or not row["destroyed"] for row, text in zip((en, zh), expected))):
            raise ValueError(f"The original NPC death tag, message or visibility changed: {id} / {route}")
    sites = {"LOC-014436": "PANEL-060062FB-050F", "LOC-015402": "PANEL-BLUEPRINT-BasePaxKlanq.CustomDeathMessage"}
    proof = ("帕克斯·克兰克三份原版蓝图遍历到同一自定义死亡模板，在原占位符渲染前按上下文查表，再经原可见性分支写入日志。"
             "明确传入的消息、未登记模板、空模板与禁用死亡消息的行为均通过双语回放。")
    return {loc: (NEW, proof) for loc, site in sites.items() if loc in selected and entries[loc]["site"] == site}


def autoexplore_dispatch_evidence(selected, entries, local, stamp):
    reasons = {
        "blocked": ("you can't move", "你动不了"),
        "cycle": ("you are going in circles", "你在原地绕圈"),
        "stalled": ("you aren't making progress exploring the area", "探索这片区域一直没有进展"),
    }
    routes = {(reason,) for reason in reasons}
    flags = ("raw", "turn", "step", "blackout", "active", "color", "FromDialog", "UsePopup", "AlwaysVisible")
    for (route,), en, zh in paired_display_receipts(local, stamp, "autoexplore-dispatch", ("route",), routes):
        raw, reason = reasons[route]
        if (any(tuple(row[k] for k in flags) != (raw, 42, ".", False, False, "y", False, False, True)
                for row in (en, zh)) or en["text"] != f"You stop exploring because {raw}."
                or zh["text"] != f"因为{reason}，你停止了探索。{MARK}"):
            raise ValueError(f"Original autoexplore reason or interrupt changed: {route}")
    loc = "LOC-014327"
    return ({loc: (VERIFIED, AUTOEXPLORE_DISPATCH_DETAIL)} if loc in selected
            and entries[loc]["site"] == "PANEL-06006F17-00CF" else {})


def chimeric_growth_evidence(selected, entries, local, preview, stamp):
    base = preview / "QudZhBase.Strings.zh.xml"
    stamp = max(stamp, base.stat().st_mtime_ns)
    frames = {node.get("ID"): value(node) for node in ET.parse(base).iter("string")
              if node.get("Context") == CHIMERIC_GROWTH_SCOPE}
    keys = {prefix + CHIMERIC_GROWTH_KEY for prefix in ("", "A set of ", "Some ")}
    if (set(frames) != keys or any(not text.endswith(MARK) or "=newPart.name|reviewZhSlot" not in text
                                  for text in frames.values())
            or "|reviewZhChimericGroup=" not in frames["A set of " + CHIMERIC_GROWTH_KEY]):
        raise ValueError("The chimeric sentence variants lost their body parts or review mark.")
    with fresh(local / "harmony-chimeric-growth-en.jsonl", stamp).open(encoding="utf-8-sig") as source:
        samples = list(map(json.loads, source))
    types = {sample["type"] for sample in samples}
    if len(types) <= 20 or {sample["form"] for sample in samples} != {"single", "mass", "plural"}:
        raise ValueError("The stock anatomy census does not contain all chimeric sentence forms.")
    routes = {(part, route) for part in types for route in ("player", "npc", "silent")}
    state = ("actualType", "attachment", "form", "children", "Manager", "random", "option")
    for (part, route), en, zh in paired_display_receipts(local, stamp, "chimeric-growth", ("type", "route"), routes):
        if (any(en[k] != zh[k] for k in state) or en["Manager"] != "Chimera"
                or (route == "silent" and (en["text"] is not None or zh["text"] is not None))
                or (route != "silent" and (" grows out of " not in en["text"] or not en["text"].endswith("!")
                    or not complete_chinese(zh["text"]) or not zh["text"].endswith(MARK)))):
            raise ValueError(f"Original chimeric part, attachment or displayed text changed: {part} / {route}")
    loc = "LOC-004454"
    return ({loc: (NEW, CHIMERIC_GROWTH_DETAIL)} if loc in selected
            and entries[loc]["site"] == "PANEL-0600B6FB-02D8" else {})


def death_heading_evidence(selected, entries, local, preview, stamp):
    base = preview / "QudZhBase.Strings.zh.xml"
    stamp = max(stamp, base.stat().st_mtime_ns)
    strings = list(ET.parse(base).iter("string"))
    title_en = "You died."
    [translation] = [node for node in strings if node.get("Context") == "CheckpointingSystem YouDied" and node.get("ID") == title_en]
    heading_zh = value(translation)
    choices = {
        "ReloadFromCheckpoint": "Reload from checkpoint", "ViewFinalMessages": "View final messages",
        "RetireCharacter": "Retire character", "QuitToMainMenu": "Quit to main menu",
    }
    english = list(choices.values())
    chinese = [value(next(node for node in strings if node.get("Context") == "CheckpointSystem " + suffix
                          and node.get("ID") == name and node.get("QudL10nScoped") == "true"))
               for suffix, name in choices.items()]
    if not all(complete_chinese(text) for text in (heading_zh, *chinese)):
        raise ValueError("The standalone death heading or checkpoint choices contain English residue.")
    routes = {(route, show) for route in ("classic", "classic-illustrated", "checkpoint", "checkpoint-messages-first")
              for show in (True, False)}
    for (route, show), en, zh in paired_display_receipts(local, stamp, "checkpoint-heading", ("route", "showHeading"), routes):
        for row, heading, choices in ((en, title_en, english), (zh, heading_zh, chinese)):
            illustrated = route == "classic-illustrated"
            checkpoint = route.startswith("checkpoint")
            body = (heading + "\n\n" if show and not illustrated else "") + "Controlled death body."
            menu = [choices[1], choices[0], *choices[2:]] if route == "checkpoint-messages-first" else choices
            title = (heading if show else "") if illustrated else None
            if (row["restores"] != checkpoint or row["Message"] != (None if checkpoint else body)
                    or row["log"] != (None if checkpoint else body) or row["Title"] != title
                    or row["Sound"] != (None if checkpoint else "Sounds/UI/ui_notification_death")
                    or row["Icon"] != illustrated or row["frame"] != (not illustrated and not checkpoint)
                    or row["intro"] != (body + "\n" if checkpoint else None) or row["menu"] != (menu if checkpoint else None)):
                raise ValueError(f"The original death heading, log or checkpoint route changed: {route} / {show}")
    loc = "LOC-015739"
    return ({loc: (VERIFIED, DEATH_HEADING_DETAIL)} if loc in selected
            and entries[loc]["site"] == "PANEL-060037E6-001C" else {})


def water_curse_log_evidence(selected, entries, local, preview, stamp):
    bundle = preview / "Strings.Quests.zh.xml"
    base = preview / "QudZhBase.Strings.zh.xml"
    stamp = max(stamp, bundle.stat().st_mtime_ns, base.stat().st_mtime_ns)
    scope = "QudL10n.RightPanelLog.LOC-003107"
    frames = {node.get("ID"): value(node) for node in ET.parse(bundle).iter("string") if node.get("Context") == scope}
    source = "You violated the covenant of the water ritual and killed your bonded kith. You are cursed."
    if frames.get("Body") != "=body=" + MARK or not frames["Header"].endswith(MARK):
        raise ValueError("The water curse no longer uses the reviewed header and whole-popup marker.")
    for _, en, zh in paired_display_receipts(local, stamp, "water-curse", ("route",), {("bonded-kill",)}):
        header = source, frames["Header"].removesuffix(MARK)
        if (en["reputation"] != zh["reputation"] or (en["header"], zh["header"]) != header
                or zh["text"].count(MARK) != 1 or not zh["text"].endswith(MARK) or not complete_chinese(zh["text"])):
            raise ValueError("The original curse changed its caption, faction penalties or translation.")
        for row in (en, zh):
            text = row["text"]
            names = row["factions"]
            rep = row["reputation"]
            if (not text.startswith(row["header"] + "\n\n") or row["log"] != text
                    or not (text.index("{{C|" + names[0] + "}}") < text.index("{{C|" + names[1] + "}}"))
                    or any(name in text for name in names[2:]) or rep[2:] != [0, 0]
                    or any(loss >= 0 or "{{R|" + str(-loss) + "}}" not in text for loss in rep[:2])
                    or (row["achievement"], row["journal"], row["duplicate"]) != (1, 1, None)):
                raise ValueError("The original popup, faction list, log, standing or repeat gate changed.")
    loc = "LOC-015829"
    return ({loc: (VERIFIED, WATER_CURSE_LOG_DETAIL)} if loc in selected
            and entries[loc]["site"] == "PANEL-06009B13-0084" else {})


def finale_reward_evidence(selected, entries, local, preview, stamp):
    bundle = preview / "Strings.Quests.zh.xml"
    stamp = max(stamp, bundle.stat().st_mtime_ns)
    frames = {node.get("ID"): value(node) for node in ET.parse(bundle).iter("string")
              if node.get("Context") == FINALE_REWARD_SCOPE}
    routes = {(route,) for route in ("neutral", "craft-scrap", "craft-disk")}
    zh_rows = [frames[name + " x=count="].replace("=count=", str(count)) for name, count in zip(FINALE_SCRAP, (1, 1, 2))]
    en_rows = [name + " x" + str(count) for name, count in zip(FINALE_SCRAP, (1, 1, 2))]
    for (route,), en, zh in paired_display_receipts(local, stamp, "finale-reward", ("route",), routes):
        for row, heading, rows, mark in ((en, FINALE_REWARD_HEADING, en_rows, ""),
                                         (zh, frames[FINALE_REWARD_HEADING], zh_rows, MARK)):
            suffix = rows if route == "craft-scrap" else [row["disk"]] if route == "craft-disk" else []
            grants = ["Scrap 1", "Scrap 2", "Scrap 2", "Scrap 2"] if route == "craft-scrap" else suffix
            expected = heading + "\n" + "\n".join([row["item"], *suffix]) + mark + "\n"
            if (row["heading"] != heading.rstrip() or row["text"] != expected or row["grants"] != [row["item"], *grants]
                    or (route == "craft-disk") != bool(row["disk"])):
                raise ValueError(f"The original reward text, quantity or grant sequence changed: {route}")
        if not complete_chinese(zh["text"]):
            raise ValueError(f"The finale reward has incomplete Chinese: {route}")
    loc = "LOC-001658"
    return ({loc: (VERIFIED, FINALE_REWARD_DETAIL)} if loc in selected
            and entries[loc]["site"] == "PANEL-06007F15-0A70" else {})


def tongue_on_eat_evidence(selected, entries, local, preview, stamp):
    catalog = preview / "Strings.Quests.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns, (preview / "QudZhBase.Strings.zh.xml").stat().st_mtime_ns)
    frame = TONGUE_MESSAGE
    [translation] = [node for node in ET.parse(catalog).iter("string")
                     if node.get("Context") == TONGUE and node.get("ID") == frame]
    if "=bodypart:Face|reviewZhSlot=" not in value(translation) or not value(translation).endswith(MARK):
        raise ValueError("The tongue translation lost the native body slot or round mark.")
    shown = {"player", "witness-no-face", "witness-two-faces"}
    samples = {(route, 0) for route in shown | {"witness-hidden", "unrelated"}}
    samples.update(("witness-two-faces", seed) for seed in range(1, 16))
    for (route, seed), en, zh in paired_display_receipts(local, stamp, "tongue-on-eat", ("route", "seed"), samples):
        if any(en[field] != zh[field] for field in ("part", "visible", "eat", "exit", "stored", "next", "partNext")):
            raise ValueError(f"The original tongue action changed state or body selection: {route}, {seed}")
        if route in shown:
            if (not en["text"] or not complete_chinese(zh["text"]) or not zh["text"].endswith(MARK)):
                raise ValueError(f"The original tongue action did not emit its bilingual output: {route}, {seed}")
        elif en["text"] is not None or zh["text"] is not None:
            raise ValueError(f"The original tongue action lost a silent gate: {route}, {seed}")
    return {loc: (NEW, detail) for loc, (site, detail) in TONGUE_ON_EAT_SITES.items()
            if loc in selected and entries[loc]["site"] == site}


def merchant_lair_evidence(selected, entries, local, preview, stamp):
    bundle = preview / "QudZhBase.Objects.xml"
    stamp = max(stamp, bundle.stat().st_mtime_ns, (preview / "QudZhBase.Strings.zh.xml").stat().st_mtime_ns)
    nouns = {obj.get("Name"): tag.get("Value") for obj in ET.parse(bundle).iter("object")
             if obj.get("Name") in MERCHANT_LAIR_SITES.values() for tag in obj.findall("tag") if tag.get("Name") == "LairName"}
    if set(nouns) != set(MERCHANT_LAIR_SITES.values()):
        raise ValueError("The standalone XML does not have all five native lair names.")
    consumed = {}
    keys = {(source,) for source in set(nouns) | {"ordinary-fallback"}}
    for (source,), en, zh in paired_display_receipts(local, stamp, "merchant-lairs", ("source",), keys):
        noun = nouns.get(source, "巢穴")
        if (any(en[key] != zh[key] for key in ("id", "zone", "deepest", "category", "attributes", "next", "nextDice"))
                or zh["noun"] != noun or zh["title"] != f"{zh['name']}的{noun}"
                or not all(complete_chinese(zh[key]) for key in ("title", "log", "prompt"))
                or zh["title"] not in zh["log"] or not en["title"].startswith(f"the {en['noun']} of ")
                or en["title"] not in en["log"]):
            raise ValueError(f"Native lair title changed its identity, entry, placement or translation: {source}")
        consumed[source] = zh["title"]
    verified = {}
    for loc, source in MERCHANT_LAIR_SITES.items():
        if loc in selected and entries[loc]["site"] == f"PANEL-MAP-XML-Creatures.xml:{source}:LairName":
            inheritance = "原加载器将该字段继承给星果农。" if source == "BaseMerchant" else ""
            verified[loc] = (VERIFIED, f"原版对象蓝图合并得到「{nouns[source]}」。{inheritance}原 AddLairAt 将「{consumed[source]}」写入地点标题和实际揭晓日志，双语坐标和巢穴配置一致。")
    loc = "LOC-020607"
    if loc in selected and entries[loc]["site"] == "PANEL-06006D46-06F0":
        verified[loc] = (VERIFIED, "原 AddLairAt 共用模板绑定带色的巢主名与五种原蓝图地点名，缺少 LairName 时退回巢穴。双语核对实际 AddSecret 登记、揭晓日志、地点、楼层及原建造器。")
    return verified


def world_secret_evidence(selected, entries, local, preview, stamp):
    objects = preview / "QudZhBase.Objects.xml"
    biomes = preview / "QudZhBase.Biomes.xml"
    stamp = max(stamp, *(file.stat().st_mtime_ns for file in (objects, biomes, preview / "QudZhBase.Strings.zh.xml")))
    artifact_titles = {obj.get("Name"): part.get("DisplayName") for obj in ET.parse(objects).iter("object")
                       if obj.get("Name") in GREAT_MACHINE_SITES.values() for part in obj.findall("part")
                       if part.get("Name") == "Render" and part.get("DisplayName")}
    if set(artifact_titles) != set(GREAT_MACHINE_SITES.values()):
        raise ValueError("The standalone objects are missing a Great Machine artifact name.")
    biome_titles = {biome.get("Name"): biome.findtext("variant[@Name='Strong']/journalSecret")
                    for biome in ET.parse(biomes).getroot().findall("biome")}
    if set(biome_titles) != set(WORLD_BIOME_SITES.values()):
        raise ValueError("The standalone biome data differs from the original secret-bearing variants.")
    keys = ({(route, 0) for _, route in WORLD_SECRET_SITES.values()} | {(f"biome-{biome}", 0) for biome in biome_titles}
            | {(route, seed) for route in ("great-machine", "caravan") for seed in range(32)})
    secrets = {}
    artifacts = {}
    for (route, seed), en, zh in paired_display_receipts(local, stamp, "world-builder-secrets", ("route", "seed"), keys):
        if ((route != "snapjaw-fort" and en["id"] != zh["id"])
                or any(en[key] != zh[key] for key in ("zone", "category", "attributes", "blueprint", "next", "nextDice", "nextShuffle"))
                or zh["title"] not in zh["log"] or en["title"] not in en["log"]
                or not complete_chinese(zh["title"]) or not complete_chinese(zh["log"])):
            raise ValueError(f"The stock world secret changed its identity, entropy or Chinese notice: {route}/{seed}")
        if route in {"qasqon", "rermadon", "gyl", "oboroqoru", "shug-mouth"} and not complete_chinese(zh["prompt"]):
            raise ValueError(f"The native overland encounter needs a complete Chinese prompt: {route}")
        if route == "great-machine":
            title = MARKUP.sub("", artifact_titles[zh["blueprint"]]).replace("}}", "")
            if zh["title"] != title:
                raise ValueError(f"The stock artifact name is not the standalone blueprint name: {zh['blueprint']}")
            artifacts.setdefault(zh["blueprint"], (seed, title))
        else:
            if route in secrets and secrets[route] != zh["title"]:
                raise ValueError(f"The same world secret type used a different translation: {route}/{seed}")
            secrets[route] = zh["title"]
    if set(artifacts) != set(artifact_titles):
        raise ValueError("The original artifact table did not sample the four standalone blueprints.")
    verified = {}
    for loc, (site, route) in WORLD_SECRET_SITES.items():
        label = secrets[route]
        revised = MAP_SECRET_REVISIONS.get(loc)
        if revised and label != revised + "〔第2轮〕":
            raise ValueError(f"The revised location title did not match the intended reused name: {loc}")
        if loc in selected and entries[loc]["site"] == site:
            evidence = f"原世界生成方法把「{label}」登记到地点纪事。同一标题进入实际揭晓日志，双语核对坐标、类别和静默登记。"
            if route == "hydropon":
                evidence += "原 HydroponReveal 的地图名和说明、区域名称和地图纪事统一使用水培园。"
            elif route == "bey-lah":
                evidence += "实际 BeyLahReveal 只显示一次，验证原村庄地图、道路及空心树配置。"
            elif revised:
                evidence += "地点名称与角色或装备显示的术语统一，原调用沿用本地化查表。"
            verified[loc] = (NEW if revised else VERIFIED, evidence)
    if "LOC-020566" in verified:
        verified["LOC-020566"] = (VERIFIED, verified["LOC-020566"][1] + "该回放使用地表淡水泣蓝图。")
    for loc, blueprint in GREAT_MACHINE_SITES.items():
        if loc in selected and entries[loc]["site"] == f"PANEL-MAP-XML-Items.xml:{blueprint}:Render.DisplayName":
            seed, title = artifacts[blueprint]
            verified[loc] = (VERIFIED, f"原静态物件表在种子 {seed} 选中同一蓝图，独立包 Render.DisplayName「{title}」进入实际地点标题及揭晓提示。双语落点、配置和随机序列一致。")
    for loc, biome in WORLD_BIOME_SITES.items():
        title = secrets[f"biome-{biome}"]
        if title != biome_titles[biome]:
            raise ValueError(f"The original world generator did not use the indexed biome title: {biome}")
        if loc in selected and entries[loc]["site"] == f"PANEL-MAP-XML-Biomes.xml:{biome}:Strong:journalSecret":
            verified[loc] = (VERIFIED, f"原生加载器读取强度 Strong 的 journalSecret「{title}」，原 BuildSecrets 登记同一地点并写入揭晓日志。双语核对强度选择、区位及地标探测配置。")
    return verified


def device_status_evidence(selected, entries, local, preview, stamp):
    stamp = max(stamp, (preview / "QudZhBase.Strings.zh.xml").stat().st_mtime_ns)
    routes = {"emp", "unpowered", "unfueled", "contaminated", "switched-off", "nonfunctional",
              "no-boot-part", "hidden-boot", "visible-boot"}
    seen = {}
    for (route,), en, zh in paired_display_receipts(local, stamp, "standalone-status", ("route",), {(route,) for route in routes}):
        colors = (en["phrase"].split("|", 1)[0], zh["phrase"].split("|", 1)[0])
        if (colors[0] != colors[1] or not all(complete_chinese(zh[key]) for key in ("phrase", "energy", "electrical"))
                or any((row["phrase"] in row[key]) != (route != "unpowered")
                       for row in (en, zh) for key in ("energy", "electrical"))):
            raise ValueError(f"The native status did not enter both standalone notices in the original colored branch: {route}")
        seen[route] = zh["phrase"]
    if (seen["hidden-boot"] != seen["nonfunctional"] or seen["no-boot-part"] != seen["visible-boot"]
            or seen["visible-boot"] == seen["hidden-boot"]):
        raise ValueError("The standalone status exposed a hidden boot sequence.")
    return {loc: (VERIFIED, evidence) for loc, (site, evidence) in DEVICE_STATUS_SITES.items()
            if loc in selected and entries[loc]["site"] == site}


def fixit_evidence(selected, entries, local, preview, stamp):
    loc = "LOC-002735"
    if loc not in selected or entries[loc]["site"] != FIXIT_SITE:
        return {}
    stamp = max(stamp, (preview / "QudZhBase.Strings.zh.xml").stat().st_mtime_ns)
    en, zh = (json_read(fresh(local / f"harmony-fixit-identification-{language}.json", stamp)) for language in ("en", "zh"))
    if ((en["understood"], en["repairs"], en["consumed"], en["repeated"]) != (4, 3, 8, 1)
            or any(en[key] != zh[key] for key in ("understood", "repairs", "consumed", "repeated"))
            or not en["notice"].startswith("You commit") or not complete_chinese(zh["notice"])):
        raise ValueError("The original repair spray did not match the bilingual identification and popup sequence.")
    return {loc: (VERIFIED, "原修理喷雾调用 Examiner 生成中文鉴定正文，修理和消耗喷剂后才显示，已鉴定时不重复。双语离线回放原事件结算通过。")}


def black_mote_evidence(selected, entries, local, preview, stamp):
    bundle_files = (preview / "QudZhBase.Objects.xml", preview / "QudZhBase.Strings.zh.xml", preview / "Strings.Quests.zh.xml")
    stamp = max(stamp, *(file.stat().st_mtime_ns for file in bundle_files))
    emitted = {f"{route}-{source}" for route in ("deflect", "popup", "log") for source in ("stock", "xml")}
    silent = {"deflect-hidden", "teleport-hidden", "no-destination", "no-deflection", "empty-deflect", "empty-teleport"}
    fallback = {"custom-deflect", "custom-teleport"}
    expected = {(route,) for route in emitted | silent | fallback}
    seen = {}
    for (route,), en, zh in paired_display_receipts(local, stamp, "black-mote", ("route",), expected):
        if any(en[key] != zh[key] for key in ("actions", "popup")):
            raise ValueError(f"The Black Mote notice changed an original action or display channel: {route}")
        if route in emitted and (not complete_chinese(zh["text"]) or zh["text"].count("〔第2轮〕") != 1
                                 or not en["text"] or "〔" in en["text"]):
            raise ValueError(f"The Black Mote notice did not render its complete bilingual variants: {route}")
        if route in silent and (en["text"] is not None or zh["text"] is not None):
            raise ValueError(f"The Black Mote notice lost an original silent gate: {route}")
        if route in fallback and (en["text"], zh["text"]) != ("Unknown source.", "Unknown source."):
            raise ValueError(f"The Black Mote notice changed the unrecognized template fallback: {route}")
        seen[route] = zh["text"]
    if any(seen[f"{route}-stock"] != seen[f"{route}-xml"] for route in ("deflect", "popup", "log")):
        raise ValueError("The Black Mote notices differ between the XML and stock sources.")
    return {loc: (NEW, evidence) for loc, (site, evidence) in BLACK_MOTE_SITES.items()
            if loc in selected and entries[loc]["site"] == site}


def classic_skill_menu_evidence(selected, entries, local, preview, stamp):
    stat_overlay = preview / "QudZhBase.Statistics.xml"
    stock_stats = ROOT.parent / "CoQ_Data/StreamingAssets/Base/Statistics.xml"
    stamp = max(stamp, stat_overlay.stat().st_mtime_ns)
    ids = {"Strength", "Agility", "Toughness", "Intelligence", "Willpower", "Ego"}
    original = {row.get("Name"): row for row in ET.parse(stock_stats).iter("statistic") if row.get("Name") in ids}
    translations = {row.get("Name"): row.findtext("displayTitle") for row in ET.parse(stat_overlay).iter("statistic")
                    if row.get("Name") in ids}
    for (id_,), en, zh in paired_display_receipts(local, stamp, "skill-attribute-title", ("id",), {(id_,) for id_ in ids}):
        title, key = original[id_].findtext("shortTitle"), original[id_].findtext("shortName")
        label = translations[id_]
        if (zh["reviewed"] != label or zh["normal"] != label or not complete_chinese(label)
                or en["reviewed"] is not None or en["normal"] != original[id_].findtext("displayTitle")
                or any((row["title"], row["shortName"]) != (title, key) for row in (en, zh))):
            raise ValueError(f"The compact skill title changed its stock stat ID, title, abbreviation or locale: {id_}")
        en_requirements = ["{{C|20}} {{" + color + "|" + title + "}}" for color in ("G", "R")]
        zh_requirements = ["{{" + color + "|" + label + "}}至少 {{C|20}}" for color in ("G", "R")]
        if (en["requirementText"], zh["requirementText"]) != (en_requirements, zh_requirements):
            raise ValueError(f"The original compact requirement changed its value, color or localization: {id_}")
        if id_ == "Strength" and ("{{G|Str}}" not in en["requirement"] or "{{G|力量}}至少" not in zh["requirement"]):
            raise ValueError("The classic skill screen did not reach the verified compact title replacer.")
    base = preview / "QudZhBase.Skills.xml"
    overlay = preview / "Skills.QudZh.zh.xml"
    stamp = max(stamp, *(file.stat().st_mtime_ns for file in (
        base, overlay, preview / "QudZhBase.Strings.zh.xml", preview / "Strings.Quests.zh.xml")))
    stock_file = ROOT.parent / "CoQ_Data/StreamingAssets/Base/Skills.xml"
    stock_axe = ET.parse(stock_file).find("skill[@Name='Axe']")
    base_axe = ET.parse(base).find("skill[@Name='Axe']")
    stock_power = stock_axe.find("power[@Name='Cleave']")
    power_overlay = ET.parse(overlay).find("skill[@Name='Axe']/power[@Name='Cleave']")
    identifiers = (stock_axe.get("Class"), stock_power.get("Class"))
    skill_cost, power_cost = int(stock_axe.get("Cost")), int(stock_power.get("Cost"))
    prior = 300
    remaining = prior - skill_cost - power_cost
    details = {
        "purchase-Axe": (prior, prior - skill_cost, False, False,
                         f"Are you sure you want to buy Axe for {{{{C|{skill_cost}}}}} sp?",
                         f"要花费 {{{{C|{skill_cost}}}}} 点技能点学习「斧」吗？" + MARK),
        "purchase-Axe_Cleave": (prior - skill_cost, remaining, False, True,
                                f"Are you sure you want to buy Cleave for {{{{C|{power_cost}}}}} sp?",
                                f"要花费 {{{{C|{power_cost}}}}} 点技能点学习「劈裂」吗？" + MARK),
        "skill-description": (remaining, remaining, True, True, stock_axe.get("Description"), base_axe.get("Description")),
        "power-description": (remaining, remaining, True, True, stock_power.get("Description"), power_overlay.get("Description")),
        "already-owned": (remaining, remaining, True, True, "You already have that skill.", "你已经习得这项技能了。"),
        "insufficient": (remaining, remaining, True, True, "You don't have enough skill points to buy that power!", "你的技能点不够，无法学习这项能力。"),
    }
    for (route,), en, zh in paired_display_receipts(local, stamp, "classic-skill-menu", ("route",), {(route,) for route in details}):
        before, after, logged, power, english, chinese = details[route]
        state = (before, after, logged, True, True, power, *identifiers)
        if any(tuple(row[key] for key in ("prior", "remaining", "logged", "expanded", "axe", "power", "skillClass", "powerClass")) != state
               for row in (en, zh)):
            raise ValueError(f"The original skill choice changed its identity, expansion, point deduction or log reception: {route}")
        if (en["text"], zh["text"]) != (english, chinese) or not complete_chinese(chinese.replace("(AV)", "")):
            raise ValueError(f"The original skill popup did not use its localized description or purchase answer: {route}")
    return {loc: (NEW, detail) for loc, (site, detail) in CLASSIC_SKILL_MENU_SITES.items()
            if loc in selected and entries[loc]["site"] == site}


def native_teleport_evidence(selected, entries, local, preview, stamp):
    base = preview / "QudZhBase.Strings.zh.xml"
    stamp = max(stamp, base.stat().st_mtime_ns, (preview / "Strings.Quests.zh.xml").stat().st_mtime_ns)
    original_keys = {"CellTeleport default arriveVerb": "appear", "CellTeleport default LeaveVerb": "disappear",
                     "ZoneTeleport default success message": "You are transported!", "TeleportTo default arriveVerb": "appear"}
    native_zh = {}
    for node in ET.parse(base).iter("string"):
        scope = node.get("Context")
        if scope in original_keys and node.get("ID") == original_keys[scope]:
            native_zh[scope] = value(node).strip()
    if native_zh.keys() != original_keys.keys() or not all(map(complete_chinese, native_zh.values())):
        raise ValueError("The standalone locale omitted a stock teleport lookup.")
    routes = {"cell-visible", "cell-hidden", "cell-player", "cell-blocked", "zone-player", "zone-authored", "zone-blocked", "zone-npc"}
    for (route,), en, zh in paired_display_receipts(local, stamp, "native-teleport", ("route",), {(route,) for route in routes}):
        for key in ("result", "calls", "logged", "moved"):
            if en[key] != zh[key]:
                raise ValueError(f"The original teleport changed its branching or movement: {route} / {key}")
        move = not route.endswith("-blocked")
        popup = route in {"zone-player", "zone-authored"}
        if (zh["result"], zh["moved"], zh["logged"]) != (move, move, popup):
            raise ValueError(f"The native teleport lost its success or silence conditions: {route}")
        if route == "zone-player":
            expected_popup = ("You are transported!", native_zh["ZoneTeleport default success message"])
        elif route == "zone-authored":
            expected_popup = ("Custom transport!", "Custom transport!")
        else:
            expected_popup = (None, None)
        if (en["popup"], zh["popup"]) != expected_popup:
            raise ValueError(f"The native teleport popup displayed the wrong message: {route}")
        en_verbs = ("appear", "appear") if move else (None, None)
        if not move:
            zh_verbs = (None, None)
        elif route.startswith("cell-"):
            zh_verbs = (native_zh["CellTeleport default LeaveVerb"], native_zh["CellTeleport default arriveVerb"])
        else:
            zh_verbs = (native_zh["TeleportTo default arriveVerb"], "appear")
        if (en["leave"], en["arrive"]) != en_verbs or (zh["leave"], zh["arrive"]) != zh_verbs:
            raise ValueError(f"The actual movement received different native verb arguments: {route}")
        if route == "cell-visible":
            if (len(en["log"]) != 2 or len(zh["log"]) != 2 or not all(map(complete_chinese, zh["log"]))
                    or any("{{Y|旅者}}" not in line or token not in line for line, token in zip(zh["log"], zh_verbs))):
                raise ValueError("The native targeted movement logs lost their actor or the original verb order.")
        elif en["log"] or zh["log"]:
            raise ValueError(f"The native teleport emitted a notice on a silent log path: {route}")
    sites = {
        "LOC-015568": ("PANEL-06005F5C-000E", "原同区传送的到达动词经实际移格进入原到达日志，内置 XML 的‘出现’保留东向和带色姓名。"),
        "LOC-015569": ("PANEL-06005F5C-0023", "原同区传送的离场动词经实际移格进入原离场日志，内置 XML 的‘消失’保留北向和带色姓名。"),
        "LOC-015674": ("PANEL-06005F5D-002E", "目标区从原缓存解析，默认成功文案从内置 XML 读取‘你被传送了！’后进入原玩家弹窗。"),
        "LOC-000853": ("PANEL-06005F5D-0184", "原跨区传送实际弹出默认译文，保留英文回退、调用者自定义正文、NPC 和拒绝分支静默及移格顺序。"),
    }
    return {loc: (VERIFIED, evidence) for loc, (site, evidence) in sites.items() if loc in selected and entries[loc]["site"] == site}


def native_ability_acquisition_evidence(selected, entries, local, preview, stamp):
    catalog = preview / "Strings.Quests.zh.xml"
    base = preview / "QudZhBase.Strings.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns, base.stat().st_mtime_ns)
    [tutorial] = [value(node).strip() for node in ET.parse(base).iter("string")
                  if (node.get("Context"), node.get("ID")) == TUTORIAL_APPENDIX]
    [unbound] = [value(node).strip() for node in ET.parse(catalog).iter("string")
                 if node.get("Context") == ABILITY_SCOPE and node.get("ID") == ABILITY_SCOPE + ":AbilityMenuUnbound"]
    visible = {"rookie-single-key", "rookie-modifier-key", "rookie-unbound", "experienced"}
    silent = {"silent-call", "silent-part", "npc"}
    for (route,), en, zh in paired_display_receipts(local, stamp, "ability-acquisition", ("route",),
                                                    {(route,) for route in visible | silent}):
        if any(en[field] != zh[field] for field in ("logged", "keyLookups", "binding", "command", "name", "access")):
            raise ValueError(f"The original acquisition changed its identity, log or command lookup: {route}")
        if zh["name"] != "Conk" or zh["command"] != "FixtureAbilityAcquisition-" + route or zh["logged"] != (route in visible):
            raise ValueError(f"The original ability acquisition changed its stored identity or silence: {route}")
        expected = (None, None)
        with_hint = route.startswith("rookie-")
        if route in visible:
            expected = ("You have gained the activated ability {{Y|Conk}}.", "你获得了主动能力{{Y|敲头}}。")
            if with_hint:
                key = zh["binding"]
                expected = (expected[0] + "\n" + TUTORIAL_APPENDIX[1].replace("=commandKey:CmdAbilities=", key),
                            expected[1] + "\n" + (unbound if route == "rookie-unbound" else tutorial.replace("=commandKey:CmdAbilities=", key)))
        if (en["text"], zh["text"]) != expected or zh["keyLookups"] != int(with_hint):
            raise ValueError(f"The original ability notification lost its tutorial, binding or fallback text: {route}")
    return {loc: (VERIFIED, evidence) for loc, (site, evidence) in NATIVE_ABILITY_ACQUISITION_SITES.items()
            if loc in selected and entries[loc]["site"] == site}


def call_to_arms_warning_evidence(selected, entries, local, preview, stamp):
    base = preview / "QudZhBase.Strings.zh.xml"
    stamp = max(stamp, base.stat().st_mtime_ns, (preview / "Strings.Quests.zh.xml").stat().st_mtime_ns)
    lines = {}
    for node in ET.parse(base).iter("string"):
        context = node.get("Context")
        if context in {"ScriptCallToArms Warnings1", "ScriptCallToArms Warnings2"}:
            number = int(context[-1])
            lines[number] = (node.get("ID"), value(node).strip())
    names = {"Yana", "{{C|Fixture}}"}
    expected_state = (".", 14, 1000, 0, 1, 1, 0)
    for (name, number), en, zh in paired_display_receipts(local, stamp, "call-to-arms-warnings", ("name", "number"),
                                                          {(name, number) for name in names for number in (1, 2, 3)}):
        if any(tuple(row[k] for k in ("Walking", "priorPower", "power", "alliedGoals", "visitorGoals", "allyIdle", "visitorIdle"))
               != expected_state for row in (en, zh)):
            raise ValueError(f"The original attack warning changed popup order or the subsequent zone state: {name}, {number}")
        if number == 3:
            expected = (CALL_TO_ARMS_WARNING_FRAME.replace("=name=", name),
                        "奥索喊道：「{{W|" + name + "！快回来！}}」" + MARK)
        else:
            expected = lines[number]
        if (en["text"], zh["text"]) != expected or (number != 3 and not complete_chinese(zh["text"])):
            raise ValueError(f"The original warning popup lost the native translation or player name: {name}, {number}")
    return {loc: (VERIFIED, detail) for loc, (site, detail) in CALL_TO_ARMS_WARNING_SITES.items()
            if loc in selected and entries[loc]["site"] == site}


def call_to_arms_breach_evidence(selected, entries, local, preview, stamp):
    loc = "LOC-001135"
    if loc not in selected or entries[loc]["site"] != "PANEL-06006E67-0294":
        return {}
    base = preview / "QudZhBase.Strings.zh.xml"
    source = "The ceiling collapses and rocks come pouring in!"
    [node] = [node for node in ET.parse(base).iter("string")
              if node.get("Context") == "ScriptCallToArms Spawn Parties PopUp" and node.get("ID") == source]
    translated = value(node)
    for (breach,), en, zh in paired_display_receipts(local, max(stamp, base.stat().st_mtime_ns), "call-to-arms-breach",
                                                     ("breach",), {(True,), (False,)}):
        order = ["popup", "shaft", "connections", "shake"] if breach else ["shake"]
        expected = (f"{{{{r|{source}}}}}", f"{{{{r|{translated}}}}}") if breach else (None, None)
        if ((en["text"], zh["text"]) != expected or not complete_chinese(translated)
                or any(row["order"] != order for row in (en, zh))):
            raise ValueError(f"The stock Call to Arms arrival changed its collapse popup or sequence: {breach}.")
    return {loc: (VERIFIED, "原 spawnParties 的天花板坍塌分支使用现有中文 XML，双语实跑红色弹窗、普通来袭静默和弹窗先于开井与震屏。")}


def hostile_spots_evidence(selected, entries, local, preview, stamp):
    stamp = max(stamp, *(path.stat().st_mtime_ns for path in (
        preview / "QudZhBase.Strings.zh.xml", preview / "Strings.Quests.zh.xml")))
    sensors = {"detect": "探测到", "sense": "感知到", "hear": "听到", "smell": "闻到"}
    english = sensors.keys() | {"sight"}
    active = {"interrupt-threat", "interrupt-normal"}
    quiet = {"no-detection", "interrupt-inactive"}
    expected = {(verb + "-" + phase,) for verb in english for phase in ("prior", "active")}
    expected.update((route,) for route in active | quiet)
    for (route,), en, zh in paired_display_receipts(local, stamp, "hostile-spots", ("route",), expected):
        prior = route.endswith("-prior")
        visible = route.startswith("sight-") or route in active
        walking = "?" if prior or route in {"no-detection", "sight-active"} else ""
        channel = None if route in quiet else "popup" if prior else "log"
        if any((row["channel"], row["visible"], row["walking"], row["popupLogged"]) != (channel, visible, walking, False)
               for row in (en, zh)) or en["color"] != zh["color"]:
            raise ValueError(f"The hostile notification changed its original channel, state or visibility: {route}")
        if route in quiet:
            if en["message"] is not None or zh["message"] is not None:
                raise ValueError(f"The original hostile route emitted an unexpected notification: {route}")
            continue
        expected_color = {"interrupt-threat": "r", "interrupt-normal": "y"}.get(route)
        if expected_color is not None and zh["color"] != expected_color:
            raise ValueError(f"The original interruption did not use its threat color: {route}")
        en_verb = "see" if visible else route.split("-", 1)[0]
        zh_verb = "看见" if visible else sensors[en_verb]
        local_name = "岩卫兵" if visible else "{{Y|一阵响动}}"
        local_action = "行动" if route in active else "探索"
        local_suffix = ("，于是没有开始" if prior else "，于是中止了") + local_action + "。"
        english_suffix = (", so you refrain from " if prior else " and stop ") + ("acting." if route in active else "exploring.")
        if ((en["verb"], zh["verb"]) != (en_verb, zh_verb)
                or zh["message"] != "你" + zh_verb + "北边的" + local_name + local_suffix + MARK
                or not en["message"].startswith("You " + en_verb + " ")
                or not en["message"].endswith(english_suffix)
                or ("岩卫兵" in en["message"]) != visible):
            raise ValueError(f"The original hostile notification lost its name, localized verb or template: {route}")
    sites = {
        "LOC-000872": ("PANEL-0600621F-011F", "原发现敌人弹窗的可见和不可见分支分别显示名称和隐名，保留提前探测、原弹窗通道及自动行动状态。"),
        "LOC-000875": ("PANEL-0600621F-012D", "原发现敌人的纯日志出口双语实跑，保留可见性、北向、自动探索提示及原执行顺序。"),
        "LOC-001139": ("PANEL-06006EC8-0034", "原强制中断实跑带敌人名的红色和黄色日志，自动行动原样停止，未开始行动时保持静默。"),
        "LOC-014527": ("PANEL-06009E6D-00CB", "原电磁感测器将探测动词送入感知事件，双语验证自动探索的提前弹窗和中断日志。"),
        "LOC-014530": ("PANEL-0600CDBC-010C", "原敏锐听觉将听觉动词送入感知事件，双语验证自动探索的提前弹窗和中断日志。"),
        "LOC-014531": ("PANEL-0600CDC7-00D1", "原敏锐嗅觉将嗅觉动词送入感知事件，双语验证自动探索的提前弹窗和中断日志。"),
    }
    return {loc: (VERIFIED, detail) for loc, (site, detail) in sites.items()
            if loc in selected and entries[loc]["site"] == site}


def burning_illness_evidence(selected, entries, local, preview, stamp):
    stamp = max(stamp, *(file.stat().st_mtime_ns for file in (
        preview / "QudZhBase.Strings.zh.xml", preview / "Strings.Quests.zh.xml")))
    burning = {
        "burn-player": ("y", "you caught fire", "你着火了"),
        "burn-visible": ("r", "you see the {{G|companion}} catch fire", "你看见{{G|旅伴}}着火了"),
        "burn-audible": ("r", "you hear the {{G|companion}} catch fire to the north", "你听见北边的{{G|旅伴}}着火的动静"),
    }
    illness = {
        "ill-apply": ("{{R|The poison begins to abate, but you still feel nauseous.}}", "{{R|毒性开始消退，但你仍然恶心。}}", 3),
        "ill-extend": (None, None, 8),
        "ill-remove-log": ("{{G|You no longer feel ill.}}", "{{G|你不再感到不适了。}}", None),
        "ill-remove-popup": ("{{G|You no longer feel ill.}}", "{{G|你不再感到不适了。}}", None),
        "ill-remove-npc": (None, None, None),
        "ill-recuperate": ("{{G|You are no longer ill.}}", "{{G|你病好了。}}", 0),
    }
    silent = {"burn-unperceived", "burn-trifling", "burn-inactive"}
    expected = {(route,) for route in set(burning) | set(illness) | silent}
    for (route,), en, zh in paired_display_receipts(local, stamp, "burning-illness", ("route",), expected):
        if any(en[field] != zh[field] for field in ("duration", "popup", "color", "walking", "indicators")):
            raise ValueError(f"The original status branch changed its duration, channel, color or movement: {route}")
        if route in burning:
            color, source, display = burning[route]
            if ((en["because"], zh["because"], en["emitted"], zh["emitted"]) !=
                    (source, display, f"You stop exploring because {source}.", f"因为{display}，你停止了探索。")
                    or zh["color"] != color or zh["indicators"] != int(color == "r") or zh["walking"] != ""
                    or zh["popup"] or zh["duration"] != 3):
                raise ValueError(f"The burning effect did not render its original interruption: {route}")
        elif route in silent:
            if (any(row["emitted"] is not None or row["because"] != "fixture reason" for row in (en, zh))
                    or zh["walking"] != ("" if route == "burn-inactive" else "?") or zh["indicators"] or zh["duration"] != 3):
                raise ValueError(f"The burning effect bypassed an original silent gate: {route}")
        else:
            source, display, duration = illness[route]
            if ((en["emitted"], zh["emitted"], zh["duration"], zh["popup"]) !=
                    (source, display, duration, route == "ill-remove-popup")):
                raise ValueError(f"The illness did not use the original notice or effect duration: {route}")
    return {loc: (VERIFIED, proof + "原版 DLL 双语回放通过。") for loc, (site, proof) in BURNING_ILLNESS_SITES.items()
            if loc in selected and entries[loc]["site"] == site and entries[loc]["method_unchanged"] is True}


def sleep_lifecycle_evidence(selected, entries, local, preview, stamp):
    stamp = max(stamp, *(file.stat().st_mtime_ns for file in (
        preview / "QudZhBase.Strings.zh.xml", preview / "Strings.Quests.zh.xml")))
    routes = {"player-enter", "player-wake", "hidden-enter", "hidden-wake", "visible-enter", "visible-wake",
              "interaction-enter", "interaction-wake"}
    routes.update(f"{cause}-{phase}" for cause in ("TakeDamage", "WakeUp") for phase in ("enter", "same-turn", "wake"))
    expected = {(kind, route) for kind in ("organic", "robot") for route in routes} | {("robot", "interaction-no-skill")}
    for (kind, route), en, zh in paired_display_receipts(local, stamp, "sleep-lifecycle", ("kind", "route"), expected):
        robot = kind == "robot"
        if any(en[field] != zh[field] for field in ("spent", "exit", "dv", "sleeping", "dazed")):
            raise ValueError(f"The original sleep state or energy diverged: {kind}/{route}")
        silent = route.startswith("hidden-") or route.endswith("-same-turn")
        interactive = route in {"interaction-wake", "interaction-no-skill"}
        emergency = route in {"TakeDamage-wake", "WakeUp-wake"}
        sleeping = route.endswith(("-enter", "-same-turn")) or route == "interaction-no-skill"
        expected_logs = 0 if silent else 2 if emergency else int(not interactive or (not robot and route == "interaction-wake"))
        if (zh["sleeping"] != sleeping or zh["dv"] != (2 if sleeping else 14)
                or len(en["logs"]) != expected_logs or len(zh["logs"]) != expected_logs
                or bool(en["popup"]) != interactive or bool(zh["popup"]) != interactive
                or (emergency and zh["dazed"] not in (3, 4)) or (not emergency and zh["dazed"] is not None)
                or (route != "interaction-wake" and (zh["exit"] or zh["spent"]))
                or (route == "interaction-wake" and (not zh["exit"] or not 900 <= zh["spent"] <= 1100))):
            raise ValueError(f"The original sleep route emitted in the wrong order or changed an effect: {kind}/{route}")
        if any(not complete_chinese(msg) for msg in zh["logs"] + ([zh["popup"]] if interactive else [])):
            raise ValueError(f"A visible sleep message contains an untranslated fragment: {kind}/{route}")
        stock_robot_error = robot and route == "interaction-wake"
        if ((en["stockDiagnostics"], zh["stockDiagnostics"]) != (2 if stock_robot_error else 0, 0)
                or (stock_robot_error and en["popup"] != "You press =object.poss:activation panel=.")):
            raise ValueError(f"The stock English robot wake fallback changed: {kind}/{route}")
        if route.endswith("-enter") and not silent:
            color = "{{C|睡眠模式}}" if robot else "{{C|睡着了}}"
            english = "{{C|sleep mode}}" if robot else "{{C|asleep}}"
            if color not in zh["logs"][0] or english not in en["logs"][0]:
                raise ValueError(f"The original sleep state marker lost its color: {kind}/{route}")
    return {loc: (VERIFIED, proof + "原版 DLL 双语回放通过。") for loc, (site, proof) in SLEEP_LIFECYCLE_SITES.items()
            if loc in selected and entries[loc]["site"] == site and entries[loc]["method_unchanged"] is True
            and entries[loc]["strategy"] == "existing_templates_with_verified_value_flow"}


def configured_creature_phase_evidence(selected, entries, local, preview, stamp):
    stamp = max(stamp, (preview / "Strings.Quests.zh.xml").stat().st_mtime_ns)
    phase = {
        "phase-beam": ("Beam", "{{M|晶壳巨兽}}的晶壳裂成分形纹样！" + MARK),
        "phase-split": ("Split", "{{M|晶壳巨兽}}从自己的镜面晶壳中挤了出来！" + MARK),
        "phase-hidden": ("Beam", None),
        "phase-above": (None, None),
        "phase-empty": ("Split", None),
        "phase-custom": ("Beam", "{{M|晶壳巨兽}}〔本轮〕 calls to 你."),
    }
    split = {
        "split-configured": (2, "{{C|连体吉尔什幼体}}裂成了两半！" + MARK),
        "split-native": (2, None),
        "split-hidden": (2, None),
        "split-zero": (0, None),
        "split-custom": (2, "{{C|连体吉尔什幼体}}〔本轮〕 duplicates."),
    }
    routes = set(phase) | {f"{route}-repeat" for route in phase} | set(split)
    for (route,), en, zh in paired_display_receipts(local, stamp, "configured-creature-phases", ("route",), {(route,) for route in routes}):
        if any(en[field] != zh[field] for field in ("phase", "action", "colored", "spawns", "ordered")) or not zh["ordered"]:
            raise ValueError(f"The original configured creature action, logging color or spawn order diverged: {route}")
        if route == "split-native":
            if not complete_chinese(zh["message"]) or not zh["message"].endswith("分裂成了两个！") or zh["spawns"] != 2:
                raise ValueError("The original Bethsaida split lookup did not keep its already localized frame.")
        else:
            if en["raw"] != zh["raw"]:
                raise ValueError(f"A configured creature's original message field changed: {route}")
            if route.startswith("phase-"):
                base = route.removesuffix("-repeat")
                action, message = phase[base]
                expected_phase = 1 if base == "phase-above" else 2
                expected_action = None if route.endswith("-repeat") else action
                expected_message = None if route.endswith("-repeat") else message
                if (zh["phase"], zh["action"], zh["message"], zh["spawns"]) != (expected_phase, expected_action, expected_message, 0):
                    raise ValueError(f"The configured phase failed its original action or message gate: {route}")
            elif (zh["spawns"], zh["message"]) != split[route]:
                raise ValueError(f"The configured split failed its original output or spawn count: {route}")
        if (zh["message"] is None) != (en["message"] is None) or (en["message"] and "〔" in en["message"]):
            raise ValueError(f"A configured creature changed its original English or silent path: {route}")
    return {loc: (NEW, proof + CONFIGURED_COMBAT_PROOF) for loc, (site, proof) in CONFIGURED_PHASE_SITES.items()
            if loc in selected and entries[loc]["site"] == site}


def trauma_plate_evidence(selected, entries, local, preview, stamp):
    stamp = max(stamp, *(file.stat().st_mtime_ns for file in (
        preview / "QudZhBase.Objects.xml", preview / "Strings.Quests.zh.xml", preview / "QudZhBase.Strings.zh.xml")))
    expected = {(f"{source}-{kind}",) for source in ("stock", "bundle") for kind in ("lethal", "severe")}
    source_by_kind = {}
    for (route,), en, zh in paired_display_receipts(local, stamp, "trauma-plate", ("route",), expected):
        source, kind = route.split("-")
        lethal = kind == "lethal"
        message = "你的创伤护板向外炸开，牺牲自身，替你挡下了" + ("可能致命的伤害" if lethal else "重创") + "。" + MARK
        if (any(row["damage"] != (100 if lethal else 70) or row["used"] != 1 or not row["destroyed"] for row in (en, zh))
                or zh["flow"] != [message, "The charge is spent.", "destroy"] or en["flow"][1:] != zh["flow"][1:]
                or ("potentially lethal damage" if lethal else "catastrophic damage") not in en["flow"][0]
                or (en["raw"] != zh["raw"]) != (source == "bundle")):
            raise ValueError(f"The trauma plate did not use its original configured protection or cleanup: {route}")
        previous = source_by_kind.setdefault(kind, en["raw"])
        if previous != en["raw"]:
            raise ValueError("The Chinese blueprint altered the stock English text.")
    return {loc: (VERIFIED, proof + CONFIGURED_COMBAT_PROOF) for loc, (site, proof) in TRAUMA_PLATE_SITES.items()
            if loc in selected and entries[loc]["site"] == site}


def examiner_progress_evidence(local, preview, stamp):
    stamp = max(stamp, *(file.stat().st_mtime_ns for file in (
        preview / "QudZhBase.Strings.zh.xml", preview / "Strings.Quests.zh.xml")))
    routes = {"result-complete", "make-silent", "result-npc", "result-failure", "result-confusion", "result-partial-plural"}
    routes.update(f"{action}-{state}" for action in ("make-partial", "make-full", "result-partial", "result-variant")
                  for state in ("match", "change"))
    for (route,), en, zh in paired_display_receipts(local, stamp, "examiner-progress", ("route",), {(route,) for route in routes}):
        if any(en[field] != zh[field] for field in ("understanding", "status", "seen", "sound", "samples")):
            raise ValueError(f"Examination changed knowledge, sound, or sample cleanup: {route}")
        if route in {"make-silent", "result-npc"}:
            if en["popup"] is not None or zh["popup"] is not None or zh["sound"] is not None:
                raise ValueError(f"The original examination was not silent: {route}")
            continue
        if not en["popup"] or not complete_chinese(zh["popup"]) or "〔" in en["popup"]:
            raise ValueError(f"An examiner popup was missing or contained English residue: {route}")
        if route.startswith("result-variant"):
            if zh["popup"].count("{{B|光束步枪}}") != 2 or en["popup"].count("{{B|ray rifle}}") != 1:
                raise ValueError(f"The partial examination variant lost the temporary sample's name: {route}")
        elif route != "result-confusion" and MARKUP.findall(en["popup"]) != MARKUP.findall(zh["popup"]):
            raise ValueError(f"Examination changed the original visible item colors: {route}")
        if route == "result-confusion" and "{{Y|奇异器物}}" not in zh["popup"]:
            raise ValueError("The confusion misjudgment lost its translated item name.")
    return {loc: proof + "原版 DLL 双语回放通过。" for loc, (_, proof) in EXAMINER_PROGRESS_SITES.items()}


def two_headed_reasons_evidence(selected, entries, local, preview, stamp):
    catalog = preview / "Strings.Quests.zh.xml"
    stamp = max(stamp, catalog.stat().st_mtime_ns, (preview / "QudZhBase.Strings.zh.xml").stat().st_mtime_ns)
    tree = ET.parse(catalog)
    [frame] = [value(row) for row in tree.iter("string") if row.get("Context") == TWO_HEADED and row.get("ID") == TWO_HEADED_FORM]
    if "=effect.reviewZhEffectCause#definite=" not in frame:
        raise ValueError("The active Two-Headed frame lost the localized effect argument.")
    translations = {}
    for term in ("the effect", "a mental state"):
        [text] = [value(row) for row in tree.iter("string") if row.get("Context") == STATUS_SCOPE
                  and row.get("ID") == STATUS_SCOPE + ":Effect:" + term]
        translations[term] = text
    states = {None, "", "a community state", "{{c|asleep}}", "{{c|sleep mode}}", "{{R|confused}}", "{{C|dazed}}",
              "{{r|disoriented}}", "distracted by a decoy", "{{R|FURIOUS}}", "{{lovesickness|lovesick}}", "shaken", "{{r|shamed}}",
              "{{C|warming up}}", "{{K|exhausted}}", "{{W|terrified}}", "{{C|stunned}}", "{{psionic|psionically cleaved}}",
              "synaptically snappy", "stuck"}
    named_sites = {
        "{{c|asleep}}": ("LOC-007546", "PANEL-060082A6-001D", "{{c|昏睡}}"),
        "{{R|confused}}": ("LOC-007565", "PANEL-060083CE-0017", "{{R|困惑}}"),
        "{{R|FURIOUS}}": ("LOC-007615", "PANEL-0600893A-000C", "{{R|狂怒}}"),
        "shaken": ("LOC-007674", "PANEL-06008CE3-000C", "惊惶"),
        "{{r|shamed}}": ("LOC-007675", "PANEL-06008CF0-001B", "{{r|羞愧}}"),
        "{{C|warming up}}": ("LOC-007710", "PANEL-06008F37-0013", "{{C|蓄势状态}}"),
        "{{C|stunned}}": ("LOC-007107", "PANEL-06008E06-0000", "{{C|震慑}}"),
    }
    expected = {(state, definite) for state in states for definite in (False, True)}
    for (raw, definite), en, zh in paired_display_receipts(local, stamp, "two-headed-causes", ("raw", "definite"), expected):
        if en["kind"] != zh["kind"] or en["state"] != raw or en["color"] != "g" or zh["color"] != "g":
            raise ValueError(f"The original Two-Headed action changed the state or log color: {raw}, {definite}")
        if not raw:
            term = "the effect" if definite else "a mental state"
            if (zh["state"] != raw or zh["text"] != "多亏了头部，你摆脱了" + translations[term] + "！" + MARK
                    or en["text"] != "Your head helps you shake off " + term + "!"):
                raise ValueError(f"The original Two-Headed action lost a localized unspecified state: {raw}, {definite}")
        elif raw != "a community state" and not complete_chinese(zh["text"]):
            raise ValueError(f"The Two-Headed log contains untranslated stock text: {raw}")
        if raw in named_sites:
            _, _, cause = named_sites[raw]
            if (zh["text"], en["text"]) != ("多亏了头部，你摆脱了" + cause + "！" + MARK,
                                            "Your head helps you shake off being " + raw + "!"):
                raise ValueError(f"The constructed Two-Headed effect did not reach its complete original log: {raw}, {definite}")
    sites = {
        "LOC-016793": ("PANEL-0600D0B8-001A", "某种心智状态"),
        "LOC-016794": ("PANEL-0600D0B8-0021", "该效果"),
    }
    evidence = {loc: (VERIFIED, f"双头原日志在状态描述为 null 或空字符串时按原 Definite 取‘{term}’，实跑双语、绿色日志与名称未改写。")
                for loc, (site, term) in sites.items() if loc in selected and entries[loc]["site"] == site}
    evidence.update({loc: (VERIFIED, f"原效果构造后的状态经双头 PrintMessage 实际输出‘{cause}’，验证两种语法参数、英文及原绿色日志。")
                     for loc, site, cause in named_sites.values() if loc in selected and entries[loc]["site"] == site})
    return evidence


def native_baetyl_reward_evidence(selected, entries, local, preview, stamp):
    overlay = preview / "QudZhBase.SparkingBaetyls.xml"
    stamp = max(stamp, *(path.stat().st_mtime_ns for path in (
        overlay, preview / "Strings.Quests.zh.xml", preview / "QudZhBase.Strings.zh.xml")))
    original = {row.get("Name"): row.get("Description")
                for row in ET.parse(ROOT.parent / "CoQ_Data/StreamingAssets/Base/SparkingBaetyls.xml").iter("reward")}
    configured = {row.get("Name"): row for row in ET.parse(overlay).iter("reward")}
    if original.keys() != configured.keys() or len(configured) != 8 or any(row.get("Load") != "Merge" for row in configured.values()):
        raise ValueError("The Baetyl overlay must merge each of the eight stock reward descriptions.")
    sites = {loc: name for loc, name in NATIVE_BAETYL_REWARD_SITES.items() if name not in {"AttributePoints", "MutationPoints"}}
    for (id_,), en, zh in paired_display_receipts(local, stamp, "baetyl-rewards", ("id",), {(key,) for key in configured}):
        if en["gameplay"] != zh["gameplay"] or en["description"] != original[id_] or zh["description"] != configured[id_].get("Description"):
            raise ValueError(f"The Baetyl overlay changed the original reward fields or matched a different description: {id_}")
        if id_ not in sites.values():
            continue
        if not complete_chinese(zh["popup"]) or not zh["popup"].endswith(MARK) or any(
            row["description"] not in row["popup"] for row in (en, zh)
        ):
            raise ValueError(f"The original Baetyl demand popup did not display its configured reward: {id_}")
    return {loc: (NEW, NATIVE_BAETYL_REWARD_DETAIL)
            for loc, id_ in sites.items() if loc in selected and entries[loc]["site"] == f"PANEL-ASSET-XML-SparkingBaetyls.xml:{id_}:Description:1"}


def warm_static_points_evidence(selected, entries, local, preview, stamp):
    overlay = preview / "QudZhBase.Statistics.xml"
    stamp = max(stamp, overlay.stat().st_mtime_ns, (preview / "QudZhBase.Strings.zh.xml").stat().st_mtime_ns)
    expected_labels = {row.get("Name"): row.findtext("displayName") for row in ET.parse(overlay).iter("statistic")
                       if row.get("Name") in {"MP", "SP"}}
    routes = {"mutation-points", "mutant-skill-points", "skill-points", "npc-silent"}
    for (route,), en, zh in paired_display_receipts(local, stamp, "warm-static-points", ("route",), {(route,) for route in routes}):
        if any(en[key] != zh[key] for key in ("stat", "amount", "next", "mutationPoints", "skillPoints", "visual", "logged")):
            raise ValueError(f"The warm-static statistics popup changed the stock point reward: {route}")
        mp = route == "mutation-points"
        stat, english = ("MP", "mutation points") if mp else ("SP", "skill points")
        amount = zh["amount"]
        visible = route != "npc-silent"
        if (zh["stat"] != stat or zh["label"] != expected_labels[stat] or en["label"] != english
                or zh["visual"] != (2 if visible else 0) or zh["logged"] != visible
                or not ((4 <= amount <= 12) if mp else (400 <= amount <= 1200))
                or (zh["mutationPoints"], zh["skillPoints"]) != (2 + amount * mp, 7 + amount * (not mp))):
            raise ValueError(f"The warm-static statistics popup disagrees with the stock statistic or quantity: {route}")
        if visible:
            number = "{{rules|" + str(amount) + "}}"
            if en["text"] != f"You gain {number} {english}!" or zh["text"] != f"你的{expected_labels[stat]}增加了 {number} 点！":
                raise ValueError(f"The warm-static popup did not use the original statistic caption and color: {route}")
        elif en["text"] is not None or zh["text"] is not None:
            raise ValueError("NPC warm static consumption incorrectly raised a popup.")
    loc = "LOC-011056"
    if loc not in selected or entries[loc]["site"] != "PANEL-06003C11-0100":
        return {}
    return {loc: (VERIFIED, "原版纯暖态静电饮用实际读取独立模组 Statistics.xml 中的变异点和技能点。"
                           "双语核对原奖励、随机序列、弹窗和日志标志，NPC 获点时保持静默。")}


def pure_water_evidence(selected, entries, local, preview, stamp):
    overlay = preview / "QudZhBase.Liquids.xml"
    stamp = max(stamp, overlay.stat().st_mtime_ns)
    water = ET.parse(overlay).find("liquid[@Name='Water']")
    alt = water.find("part[@Name='AltNameWhenPure']").get("Alt")
    regular = water.findtext("displayName")
    for (route,), en, zh in paired_display_receipts(local, stamp, "liquid-water-names", ("route",),
                                                    {("pure",), ("mixed",), ("defensive",)}):
        mixed = route == "mixed"
        primary = None if route == "defensive" else "water"
        count = 2 if mixed else 1
        if any((row["primary"], row["components"]) != (primary, count) for row in (en, zh)):
            raise ValueError(f"The original liquid name did not keep the primary and components: {route}")
        if mixed:
            if (en["direct"], zh["direct"]) != ("{{B|water}}", regular) or any(
                row["direct"] not in row["rendered"] or pure in row["rendered"]
                for row, pure in ((en, "{{B|fresh water}}"), (zh, alt))
            ):
                raise ValueError("The original mixed water used the pure-water noun or lost its color.")
        elif en["direct"] != "{{B|fresh water}}" or zh["direct"] != alt or any(row["rendered"] != row["direct"] for row in (en, zh)):
            raise ValueError(f"The original liquid replacer did not emit the native pure-water noun: {route}")
        if not complete_chinese(zh["rendered"]):
            raise ValueError(f"The original liquid replacer did not emit complete Chinese: {route}")
    sites = {
        "LOC-016733": ("PANEL-0600D1DC-008A", "原版单组分平时先填主液体缓存。受控保留空缓存后走原防御遍历，"
                       "仍调用同一个 GetName 资源，双语实际渲染确认色标和纯水词。"),
        "LOC-016783": ("PANEL-NARRATIVE-XML-Liquids.xml:Water:AltNameWhenPure.Alt", "独立模组 Water 的原生蓝图组件实跑命名。"
                       "纯水使用蓝色‘淡水’，混合液使用普通‘水’并带原混合液修饰语，英语正确回退。"),
    }
    return {loc: (VERIFIED, detail) for loc, (site, detail) in sites.items() if loc in selected and entries[loc]["site"] == site}


def water_cleaning_evidence(selected, entries, local, preview, stamp):
    stamp = max(stamp, (preview / "QudZhBase.Strings.zh.xml").stat().st_mtime_ns)
    mess_routes = {"mess-volume", "mess-object", "mess-no-source"}
    expected = {(route,) for _, route, _ in WATER_CLEANING_SITES.values()} | {(route,) for route in mess_routes}
    samples = {}
    for (route,), en, zh in paired_display_receipts(local, stamp, "water-cleaning", ("route",), expected):
        if (en["water"] != zh["water"] or en["gate"] != zh["gate"] or zh["gate"]
                or not complete_chinese(zh["text"]) or not en["text"]):
            raise ValueError(f"The original liquid or stomach route changed its state or text: {route}")
        if route == "clean-stain":
            if (en["types"], zh["types"], zh["water"]) != (["stains"], ["污渍"], 0) or "污渍" not in zh["text"] or "stains" not in en["text"]:
                raise ValueError("The original staining event did not register and display its native localized label.")
        elif route.startswith("clean-"):
            labels = [MARKUP.sub("", value).replace("}}", "") for value in zh["types"]]
            if (len(en["types"]) != len(labels) or len(labels) != (1 if route == "clean-unknown" else 3)
                    or zh["water"] != 1 or any(label not in zh["text"] for label in labels)):
                raise ValueError(f"The original cleaning route did not display the registered liquids: {route}")
        if route in mess_routes and (en["types"] != ["mess"] or zh["types"] != ["污物"] or "污物" not in zh["text"]
                                     or zh["water"] != (1 if route == "mess-volume" else 0)):
            raise ValueError(f"The original cleaning route did not use the empty-list fallback: {route}")
        samples[route] = zh["text"]
    if samples["vomit-holder"] != samples["vomit-notice"]:
        raise ValueError("The original caller-provided holder and emitted vomit outputs differ.")
    verified = {loc: (VERIFIED, f"{evidence}「{samples[route]}」。双语实跑原事件，核对耗水、状态和输出路径。")
                for loc, (site, route, evidence) in WATER_CLEANING_SITES.items()
                if loc in selected and entries[loc]["site"] == site}
    loc = "LOC-016731"
    if loc in selected and entries[loc]["site"] == "PANEL-06009165-029C":
        verified[loc] = (VERIFIED, "原 CleaningMessage 只在空列表填入‘污物’。双语回放确认液体容器、擦拭工具和无来源三条原日志完整显示。")
    loc = "LOC-016732"
    if loc in selected and entries[loc]["site"] == "PANEL-0600D1DC-004D" and "{{B|淡水}}" in samples["clean-mixture"]:
        verified[loc] = (VERIFIED, "已登记的纯水有主液体键，清洗容器原正文经 volume.liquid.name 读取淡水名称及蓝色色标，双语回放通过。")
    return verified


def pellet_evidence(selected, entries, local, preview, stamp):
    objects = preview / "QudZhBase.Objects.xml"
    stamp = max(stamp, objects.stat().st_mtime_ns)
    en, zh = (json_read(fresh(local / f"harmony-pellet-templates-{language}.json", stamp))
              for language in ("en", "zh"))
    configured = next(part for obj in ET.parse(objects).iter("object") if obj.get("Name") == "Desalination Pellet"
                      for part in obj.findall("part") if part.get("Name") == "DesalinationPellet")
    if (zh["fizzleFrame"] != configured.get("Message") or zh["destroyFrame"] != configured.get("DestroyMessage")
            or any(en[key] != zh[key] for key in ("understanding", "volume", "consumed"))
            or zh["volume"] != 8 or zh["understanding"] != 2 or zh["consumed"] != 7):
        raise ValueError("The original pellet preserved a different quantity, knowledge state or XML configuration.")
    for record in (en, zh):
        if (record["hiss"] != record["defaultFizzle"] or record["evaporated"] != record["defaultDestroy"]
                or len(record["output"]) != 2 or record["output"][0] != record["hiss"]):
            raise ValueError("The original pellet changed its message source or identification order.")
    if not all(complete_chinese(value) for value in (zh["reaction"], zh["hiss"], zh["evaporated"], zh["output"][1])):
        raise ValueError("The original pellet outputs did not render complete Chinese.")
    return {loc: (VERIFIED, evidence + "。原构造器与独立包 XML 的双语回放核对耗量、反应、鉴定和输出顺序。")
            for loc, (site, evidence) in PELLET_SITES.items() if loc in selected and entries[loc]["site"] == site}


def runtime_evidence(selected, entries, local, preview, stamp):
    directory = local / "workshop-stage"
    log = fresh(directory / "verify-regression-both.log", stamp).read_text(encoding="utf-8", errors="replace")
    results = {}
    if log.count(DOOR_PROBE) == 2:
        results.update(door_evidence(selected, entries, local, preview, stamp))
    if log.count(DOOR_UNLOCK_PROBE) == 2:
        results.update(door_unlock_evidence(selected, entries, local, preview, stamp))
    if log.count(SELF_WARMING_PROBE) == 2:
        results.update(self_warming_evidence(selected, entries, local, preview, stamp))
    if log.count(BUDDED_CLONE_PROBE) == 2:
        results.update(budded_clone_evidence(selected, entries, local, preview, stamp))
    death_mark = "LOC-018098"
    if (log.count(MARK_OF_DEATH_PROBE) == 2 and death_mark in selected and entries[death_mark]["site"] == "PANEL-06004588-00B9"):
        results[death_mark] = (VERIFIED, "原 CreateMarkOfDeath 生成六位回文标记与原纪事 ID。首次揭示实际调用内置中文提示，重复揭示静默且来源保留。")
    flywheel = "LOC-015854"
    if (all(log.count(marker) == 2 for marker in FLYWHEEL_DISPLAY_PROBES)
            and flywheel in selected and entries[flywheel]["site"] == "PANEL-0600B8AD-0023"):
        results[flywheel] = (VERIFIED, "原 Flywheel 构造默认描述经设备电量标签与爆裂日志显示为‘飞轮’。双语回放核对颜色、排序与可见性。")
    if log.count(ITEM_QUEST_PROBE) == 2:
        results.update(item_quest_evidence(selected, entries, local, preview, stamp))
    if log.count(FIND_SITE_PROBE) == 2:
        results.update(find_site_evidence(selected, entries, local, preview, stamp))
    if log.count(FURNITURE_SOURCE_PROBE) == 2:
        results.update(furniture_source_evidence(selected, entries, local, preview, stamp))
    if log.count(LEVEL_UP_PROBE) == 2:
        results.update(level_up_evidence(selected, entries, local, stamp))
    native_checks = (NATIVE_EFFECT_NOTICES_PROBE, SALUM_OBSERVATION_PROBE, PAIRED_CONTAINER_CAUSE_PROBE,
                     FABRICATION_DEFAULT_PROBE, PRECOG_REVERT_PROBE, AMBIENT_STABILIZATION_PROBE, SPONTANEOUS_COMBUSTION_PROBE,
                     DEPARTED_STARSHIP_PROBE, ABANDON_HOPE_PROBE, RIFLE_RELOAD_PROBE, COOKING_TRIGGER_PROBE, COOKING_FIXED_PROBE,
                     INVALID_REDEMPTION_PROBE, SAVE_FAILURE_PROBE, OLD_SAVE_WARNING_PROBE, LOAD_ERROR_POPUP_PROBE, BLINK_ESCAPE_LOG_PROBE)
    if any(log.count(marker) == 2 for marker in native_checks):
        catalog = preview / "QudZhBase.Strings.zh.xml"
        native_stamp = max(stamp, catalog.stat().st_mtime_ns)
        strings = {(node.get("Context"), node.get("ID")): value(node) for node in ET.parse(catalog).iter("string")}
        if log.count(NATIVE_EFFECT_NOTICES_PROBE) == 2:
            results.update(native_effect_notices_evidence(selected, entries, local, native_stamp, strings))
        if log.count(SALUM_OBSERVATION_PROBE) == 2:
            results.update(salum_observation_evidence(selected, entries, local, native_stamp, strings))
        if log.count(PAIRED_CONTAINER_CAUSE_PROBE) == 2:
            results.update(paired_container_cause_evidence(selected, entries, local, preview, native_stamp, strings))
        if log.count(FABRICATION_DEFAULT_PROBE) == 2:
            results.update(fabrication_default_evidence(selected, entries, local, preview, native_stamp, strings))
        if log.count(PRECOG_REVERT_PROBE) == 2:
            results.update(precognition_revert_evidence(selected, entries, local, native_stamp, strings))
        if log.count(AMBIENT_STABILIZATION_PROBE) == 2:
            results.update(ambient_stabilization_evidence(selected, entries, local, native_stamp, strings))
        if log.count(SPONTANEOUS_COMBUSTION_PROBE) == 2:
            results.update(spontaneous_combustion_evidence(selected, entries, local, native_stamp, strings))
        if log.count(DEPARTED_STARSHIP_PROBE) == 2:
            results.update(departed_starship_evidence(selected, entries, local, native_stamp, strings))
        if log.count(ABANDON_HOPE_PROBE) == 2:
            results.update(abandon_hope_evidence(selected, entries, local, preview, native_stamp, strings))
        if log.count(RIFLE_RELOAD_PROBE) == 2:
            results.update(rifle_reload_evidence(selected, entries, local, native_stamp, strings))
        if log.count(COOKING_TRIGGER_PROBE) == 2:
            results.update(cooking_trigger_evidence(selected, entries, local, native_stamp, strings))
        if log.count(COOKING_FIXED_PROBE) == 2:
            results.update(cooking_fixed_evidence(selected, entries, local, native_stamp, strings))
        if log.count(INVALID_REDEMPTION_PROBE) == 2:
            results.update(invalid_redemption_evidence(selected, entries, local, native_stamp, strings))
        if log.count(SAVE_FAILURE_PROBE) == 2:
            results.update(save_failure_evidence(selected, entries, local, native_stamp, strings))
        if log.count(OLD_SAVE_WARNING_PROBE) == 2:
            results.update(old_save_warning_evidence(selected, entries, local, native_stamp, strings))
        if log.count(LOAD_ERROR_POPUP_PROBE) == 2:
            results.update(load_error_popup_evidence(selected, entries, local, native_stamp, strings))
        if log.count(BLINK_ESCAPE_LOG_PROBE) == 2:
            results.update(blink_escape_log_evidence(selected, entries, local, native_stamp, strings))
    if log.count(CARAVAN_NOTE_PROBE) == 2:
        results.update(caravan_note_evidence(selected, entries, local, preview, stamp))
    if log.count(OPENING_POPUP_PROBE) == 2:
        results.update(opening_popup_evidence(selected, entries, local, preview, stamp))
    if log.count(SULTAN_SURFACE_PROBE) == 2:
        results.update(sultan_surface_evidence(selected, entries, local, preview, stamp))
    if log.count(THIRST_PROBE) == 2:
        results.update(thirst_evidence(selected, entries, local, preview, stamp))
    if log.count(SUNDER_PROBE) == 2:
        results.update(sunder_evidence(selected, entries, local, preview, stamp))
    if log.count(BLACK_MOTE_PROBE) == 2:
        results.update(black_mote_evidence(selected, entries, local, preview, stamp))
    if log.count(AND_LIST_PROBE) == 2:
        results.update({loc: (VERIFIED, evidence) for loc, (site, evidence) in AND_LIST_SITES.items()
                        if loc in selected and entries[loc]["site"] == site})
    if log.count(DEVICE_STATUS_PROBE) == 2:
        results.update(device_status_evidence(selected, entries, local, preview, stamp))
    if log.count(FIXIT_PROBE) == 2:
        results.update(fixit_evidence(selected, entries, local, preview, stamp))
    if log.count(WORLD_SECRET_PROBE) == 2:
        results.update(world_secret_evidence(selected, entries, local, preview, stamp))
    if log.count(MERCHANT_LAIR_PROBE) == 2:
        results.update(merchant_lair_evidence(selected, entries, local, preview, stamp))
    if log.count(CONVERSATION_TAKE_LIQUID_PROBE) == 2:
        results.update(take_liquid_evidence(selected, entries, local, preview, stamp))
    if log.count(GOLEM_MATERIALS_PROBE) == 2:
        results.update(golem_materials_evidence(selected, entries, local, preview, stamp))
    if log.count(CONFIGURED_DEATH_PROBE) == 2:
        results.update(configured_death_evidence(selected, entries, local, preview, stamp))
    if log.count(AUTOEXPLORE_DISPATCH_PROBE) == 2:
        results.update(autoexplore_dispatch_evidence(selected, entries, local, stamp))
    if log.count(CHIMERIC_GROWTH_PROBE) == 2:
        results.update(chimeric_growth_evidence(selected, entries, local, preview, stamp))
    if log.count(DEATH_HEADING_PROBE) == 2:
        results.update(death_heading_evidence(selected, entries, local, preview, stamp))
    if log.count(WATER_CURSE_LOG_PROBE) == 2:
        results.update(water_curse_log_evidence(selected, entries, local, preview, stamp))
    if log.count(FINALE_REWARD_PROBE) == 2:
        results.update(finale_reward_evidence(selected, entries, local, preview, stamp))
    if log.count(TONGUE_ON_EAT_PROBE) == 2:
        results.update(tongue_on_eat_evidence(selected, entries, local, preview, stamp))
    if log.count(STOCK_LIQUID_ACTION_PROBE) == 2:
        results.update(stock_liquid_action_evidence(selected, entries, local, preview, stamp))
    if all(log.count(probe) == 2 for probe in (JOURNAL_TAB_PROBE, HISTORIC_JOURNAL_PROBE, WORLD_SECRET_PROBE)):
        results.update({loc: (VERIFIED, evidence) for loc, (site, evidence) in JOURNAL_TAB_SITES.items()
                        if loc in selected and entries[loc]["site"] == site})
    if log.count(PURE_WATER_PROBE) == 2:
        results.update(pure_water_evidence(selected, entries, local, preview, stamp))
    if log.count(CLASSIC_SKILL_MENU_PROBE) == 2:
        results.update(classic_skill_menu_evidence(selected, entries, local, preview, stamp))
    if log.count(NATIVE_TELEPORT_PROBE) == 2:
        results.update(native_teleport_evidence(selected, entries, local, preview, stamp))
    if log.count(NATIVE_ABILITY_ACQUISITION_PROBE) == 2:
        results.update(native_ability_acquisition_evidence(selected, entries, local, preview, stamp))
    if log.count(CALL_TO_ARMS_WARNING_PROBE) == 2:
        results.update(call_to_arms_warning_evidence(selected, entries, local, preview, stamp))
    if log.count(CALL_TO_ARMS_BREACH_PROBE) == 2:
        results.update(call_to_arms_breach_evidence(selected, entries, local, preview, stamp))
    if log.count(HOSTILE_SPOTS_PROBE) == 2:
        results.update(hostile_spots_evidence(selected, entries, local, preview, stamp))
    if log.count(BURNING_ILLNESS_PROBE) == 2:
        results.update(burning_illness_evidence(selected, entries, local, preview, stamp))
    if log.count(SLEEP_LIFECYCLE_PROBE) == 2:
        results.update(sleep_lifecycle_evidence(selected, entries, local, preview, stamp))
    if log.count(CONFIGURED_PHASE_PROBE) == 2:
        results.update(configured_creature_phase_evidence(selected, entries, local, preview, stamp))
    if log.count(TRAUMA_PLATE_PROBE) == 2:
        results.update(trauma_plate_evidence(selected, entries, local, preview, stamp))
    if log.count(TWO_HEADED_REASONS_PROBE) == 2:
        results.update(two_headed_reasons_evidence(selected, entries, local, preview, stamp))
    if log.count(NATIVE_BAETYL_REWARD_PROBE) == 2:
        results.update(native_baetyl_reward_evidence(selected, entries, local, preview, stamp))
    if log.count(WARM_STATIC_POINTS_PROBE) == 2:
        results.update(warm_static_points_evidence(selected, entries, local, preview, stamp))
    if log.count(WATER_CLEANING_PROBE) == 2:
        results.update(water_cleaning_evidence(selected, entries, local, preview, stamp))
    if log.count(PELLET_PROBE) == 2:
        results.update(pellet_evidence(selected, entries, local, preview, stamp))
    if log.count(FLEE_PROBE) == 2 and FLEE in selected and entries[FLEE]["site"] == FLEE_SITE:
        results[FLEE] = (NEW, "Flee.TakeAction → GoalHandler.AddPlayerMessage。同一目标名只求值一次，"
                             "中英文实际输出、红色、首字母参数和静默分支已通过。")
    if log.count(MUTATION_FOOD_PROBE) == 2 and "LOC-003384" in selected:
        results["LOC-003384"] = (NEW, "MutationPointsOnEat.FireEvent → Popup.Show。复用基因组失稳的变异点模板，"
                                      "原 OnEat 回放验证单复数、先给点后出提示和 NPC 静默。")
    if log.count(GLIMMER_PROBE) == 2 and "LOC-001261" in selected:
        site = "PANEL-06006FA7-01D7"
        if entries["LOC-001261"]["site"] == site and all(
            any(row["site"] == site and row["status"] == "verified" for row in csv_rows(
                fresh(local / f"harmony-fixed-{lang}.csv", stamp))) for lang in ("zh", "en")
        ):
            results["LOC-001261"] = (NEW, "PsychicGlimmer.Update → Popup.Show。按原阈值进入弹窗，"
                                          "归档译文、中英颜色、记录计数及重复抑制已确认。")
    for loc, (site, marker, evidence) in NEW_LOG_RECEIPTS.items():
        if loc in selected and entries[loc]["site"] == site and log.count(marker) == 2:
            results[loc] = (NEW, evidence)
    for source, (marker, statuses) in OLD_ROUTE_RECEIPTS.items():
        if log.count(marker) != 2:
            continue
        for row in csv_rows(local / f"harmony-{source}-coverage.csv"):
            loc = row["LOC"]
            original = selected.get(loc)
            if original is None or row["Site"] != entries[loc]["site"] or row["Harmony status"] not in statuses:
                continue
            if caller_name(row.get("Display", row.get("Caller", ""))) != caller_name(original["调用或输出"]):
                continue
            results[loc] = (VERIFIED, f"{source} 的逐调用点回执与当前双语回归通过。{row['Verification']}")
    checked_chats = chat_evidence(local, preview, stamp)
    for loc, row in selected.items():
        site = entries[loc]["site"]
        if row["调用或输出"] != "XRL.World.Parts.Chat::PerformChat" or not site.endswith(":Chat.Says"):
            continue
        if site.split(":", 1)[1].removesuffix(":Chat.Says") in checked_chats:
            results[loc] = (VERIFIED, "发布包同名对象 Chat.Says 匹配原版对象。中英文均调用原版 PerformChat，"
                                      "适用条目同时验证查看描述，中文输出经过英文残留检查。")
    if log.count(DAMAGE_PROBE) == 2:
        scope = "QudNativeReview Death Message"
        frames = {node.get("ID") for node in ET.parse(preview / "Strings.Quests.zh.xml").iter("string")
                  if node.get("Context") == scope and node.get("QudL10nScoped") == "true"}
        death_sites = {entry["site"]: loc for loc, entry in entries.items()
                       if loc in selected and entry["strategy"] == "existing_parameterized_death_definition"}
        definitions = ROOT.parent / "CoQ_Data/StreamingAssets/Base/DamageTypes.xml"
        for blueprint in ET.parse(definitions).getroot():
            for field in ("deathMessage", "deathMessageWithOrigin"):
                template = blueprint.findtext(field)
                site = f"PANEL-DAMAGE-{blueprint.get('Name')}.{field}"
                if template in frames and site in death_sites:
                    results[death_sites[site]] = (
                        VERIFIED, f"{scope} 精确匹配原版 {site} 字段。原版 ProcessTakeDamage 双语回归"
                                  "覆盖有无来源的 22 个类别分支，核对死亡弹窗、日志及原死因保留。")
    if log.count(DAMAGE_MESSAGE_PROBE) == 2:
        fresh(directory / "verify-regression-both.log", (preview / DAMAGE_TYPES_XML).stat().st_mtime_ns)
        results.update(blueprint_damage_evidence(selected, entries, preview))
    if log.count(BLUEPRINT_DAMAGE_SINK_PROBE) == 2:
        results.update(damage_sink_evidence(selected, entries, local, preview, stamp))
    if log.count(COMPLETED_DAMAGE_SINK_PROBE) == 2:
        results.update(completed_damage_sink_evidence(selected, entries, local, preview, stamp))
    if log.count(ARCHIVED_DAMAGE_PROBE) == 2:
        staged = preview / "Strings.Quests.zh.xml"
        fresh(directory / "verify-regression-both.log", staged.stat().st_mtime_ns)
        frames = {node.get("ID") for node in ET.parse(staged).iter("string")
                  if node.get("Context") == DAMAGE and node.get("QudL10nScoped") == "true"
                  and (node.get("Value") or node.text or "").endswith("〔第2轮〕")}
        for loc, (site, cause, native) in ARCHIVED_DAMAGE_SITES.items():
            if loc not in selected or entries[loc]["site"] != site or entries[loc]["strategy"] != "damage_source_arguments":
                continue
            if not {f"{cause}.{shape}" for shape in ARCHIVED_DAMAGE_VARIANTS} <= frames:
                raise ValueError(f"Missing verified damage frames for {site}")
            start = "原生成方法与伤害出口均双语实跑。" if native else "确认原生成方法的实参，双语实跑其伤害出口。"
            results[loc] = (VERIFIED if cause == "Explosion" else NEW, start
                            + "原 Physics.ProcessTakeDamage 核对来源、颜色、独立原因、正值、零值和静默。")
    results.update(chronicle_evidence(selected, entries, local, log, stamp))
    if log.count(CAMPFIRE_PROBE) == 2:
        results.update(campfire_evidence(selected, entries, local, preview, stamp))
    if log.count(REPUTATION_REASON_PROBE) == 2:
        results.update(reputation_reason_evidence(selected, entries, local, preview, stamp))
    if log.count(MUTATION_BEARER_PROBE) == 2:
        results.update(mutation_bearer_evidence(selected, entries, local, preview, stamp))
    if log.count(CODA_ITEMS_PROBE) == 2:
        results.update(coda_item_evidence(selected, entries, local, preview, stamp))
    if log.count(CODA_DRINK_STILT_PROBE) == 2:
        results.update(coda_drink_stilt_evidence(selected, entries, local, preview, stamp))
    if log.count(CAMPFIRE_INGREDIENT_PROBE) == 2:
        for loc, (site, variable) in INGREDIENT_SITES.items():
            if loc in selected and entries[loc]["site"] == site:
                results[loc] = (VERIFIED, f"原 RollIngredients 的 {variable} 实际进入随机食材。"
                                          "192 个双语种子核对实体名称、标色、抽取次序、清理和随机序列。")
    if (log.count(CAMPFIRE_SALT_PROBE) == 2 and "LOC-015838" in selected
            and entries["LOC-015838"]["site"] == "PANEL-0600BC6D-0227"):
        results["LOC-015838"] = (VERIFIED, "原 RollIngredients 抽取气体失败后走原查表分支。"
                                           "确认中英文返回一份盐，保持原食材抽取和对象清理。")
    if log.count(ANNAL_PROBE) == 2:
        results.update(annal_evidence(selected, entries, local, preview, stamp, verify_births=log.count(BIRTH_PROBE) == 2,
                       verify_ritual=log.count(RITUAL_PROBE) == 2, verify_bandits=log.count(BANDIT_PROBE) == 2,
                       verify_forge_items=log.count(FORGE_ITEM_PROBE) == 2, verify_forge_names=log.count(FORGE_NAME_PROBE) == 2,
                       verify_roads=log.count(ROAD_PROBE) == 2,
                       verify_rampage=log.count(RAMPAGE_PROBE) == 2,
                       verify_battle=log.count(BATTLE_ITEM_PROBE) == 2, verify_tavern=log.count(TAVERN_PROBE) == 2,
                       verify_abdication=log.count(ABDICATION_PROBE) == 2,
                       verify_bloody=log.count(BLOODY_BATTLE_PROBE) == 2,
                       verify_challenge_liberation=log.count(CHALLENGE_LIBERATION_PROBE) == 2,
                       verify_marriage=log.count(MARRIAGE_GENERATOR_PROBE) == 2,
                       verify_discovery=log.count(DISCOVERY_PROBE) == 2))
    if log.count(DIMENSION_PROBE) == 2:
        results.update(dimension_evidence(selected, entries, local, preview, stamp, log.count(PSYCHIC_FACTION_DIMENSION_PROBE) == 2))
    if any(log.count(probe) == 2 for probe in (RUINS_NAME_PROBE, FARM_NAME_PROBE, REGION_NAME_PROBE, MARRIAGE_NAME_PROBE)):
        results.update(world_name_evidence(selected, entries, local, preview, stamp, log))
    if log.count(SPREAD_PAX_GENERATION_PROBE) == 2:
        results.update(spread_pax_generation_evidence(selected, entries, local, preview, stamp))
    if log.count(FOOD_FLAVOR_PROBE) == 2:
        results.update(food_flavor_evidence(selected, entries, local, preview, stamp))
    if log.count(LIQUID_VOCABULARY_PROBE) == 2:
        results.update(liquid_vocabulary_evidence(selected, entries, local, preview, stamp))
    results.update(configured_blueprint_evidence(selected, entries, local, preview, stamp,
                   log.count(CONFIGURED_NOTICE_PROBE) == 2, log.count(CONFIGURED_PET_PROBE) == 2))
    if log.count(CONFIGURED_NARRATION_PROBE) == 2:
        results.update(configured_narration_evidence(selected, entries, local, preview, stamp))
    if log.count(PREACHER_PROBE) == 2 and log.count(PREACHER_WRAPPERS) == 2:
        results.update(preacher_evidence(selected, entries, local, preview, stamp))
    return results


def replace(path, data, *, expected=None):
    with NamedTemporaryFile(dir=path.parent, delete=False) as stream:
        stream.write(data)
        temporary = Path(stream.name)
    try:
        if expected is not None and path.read_bytes() != expected:
            raise ValueError(f"File changed during reconciliation: {path}")
        temporary.replace(path)
    finally:
        temporary.unlink(missing_ok=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("master", type=Path)
    parser.add_argument("queue", type=Path)
    parser.add_argument("--local", type=Path, default=ROOT / "local")
    parser.add_argument("--release", type=Path, default=DEFAULT_RELEASE)
    parser.add_argument("--inventory", type=Path, default=ROOT / "local/dll-inventory-0.260")
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    local = args.local
    preview = local / "workshop-stage/QudZhHarmonyPreview"
    version = json_read(preview / "manifest.json")["Version"]
    stamp = (preview / "QuestDisplayPatch.cs").stat().st_mtime_ns
    before = args.master.read_bytes()
    master = csv_rows(args.master)
    entries = archive_entries(args.release)
    methods = changed_methods(args.inventory, args.release)
    cohort = ({row["LOC 编号"] for row in csv_rows(args.queue)} if args.queue.exists()
              else {row["LOC 编号"] for row in master if row["当前状态"] == COHORT and not row["Harmony 状态"]})
    selected = {row["LOC 编号"]: row for row in master if row["LOC 编号"] in cohort and row["当前状态"] == COHORT}
    if len(cohort) != 3089 or selected.keys() != cohort or any(
        loc not in entries or entries[loc]["site"] != row["专项调用点"] for loc, row in selected.items()
    ):
        raise ValueError("The reconciliation queue does not match the 3,089 archived call or resource identities.")
    with AUDIT.open(encoding="utf-8-sig") as stream:
        calls = {row["id"]: row for row in map(json.loads, stream)}
    design = {row["id"]: row for row in json_read(AUDIT.parent / "loc-design-marks.json")}
    producers = gospel_producers()
    targets = {lang: hooks(fresh(local / f"harmony-targets-{lang}.tsv", stamp)) for lang in ("zh", "en")}
    results = {loc: (VERIFIED, row["验证"]) for loc, row in reconcile(master, local, preview, args.release).items()
               if loc in selected}
    results.update(runtime_evidence(selected, entries, local, preview, stamp))
    log = fresh(local / "workshop-stage/verify-regression-both.log", stamp).read_text(encoding="utf-8", errors="replace")
    if log.count(HIT_VOMIT_VOLUME_PROBE) == 2 and entries["LOC-004158"]["site"] == "PANEL-0600AFD6-0108":
        results["LOC-004158"] = (NO_DISPLAY, hit_vomit_volume_evidence(local, stamp, preview, args.inventory))
    revised_templates = {}
    if "LOC-017939" in results and log.count(BIRTH_PROBE) == 2:
        revised_templates.update(BIRTH_TEMPLATE_REVISIONS)
    if log.count(ANNAL_PROBE) == 2 and log.count(BANDIT_PROBE) == 2:
        revised_templates.update(BANDIT_TEMPLATE_REVISIONS)
    if "LOC-017941" in results and log.count(ROAD_PROBE) == 2:
        revised_templates.update(CHARIOT_TEMPLATE_REVISIONS)
    if log.count(ANNAL_PROBE) == 2 and log.count(BATTLE_ITEM_PROBE) == 2:
        revised_templates.update(BATTLE_ITEM_REVISIONS)
    if log.count(ANNAL_PROBE) == 2 and log.count(TAVERN_PROBE) == 2:
        revised_templates.update(TAVERN_NAME_REVISIONS)
    if "LOC-017944" in results and log.count(FORGE_NAME_PROBE) == 2:
        revised_templates.update(FORGE_NAME_REVISIONS)
    verify_challenge_liberation = log.count(ANNAL_PROBE) == 2 and log.count(CHALLENGE_LIBERATION_PROBE) == 2
    if verify_challenge_liberation:
        revised_templates.update(CHALLENGE_REVISIONS)
    if log.count(ANNAL_PROBE) == 2 and log.count(MARRIAGE_GENERATOR_PROBE) == 2:
        revised_templates.update(MARRIAGE_GIFT_REVISION)
    verify_discovery = log.count(ANNAL_PROBE) == 2 and log.count(DISCOVERY_PROBE) == 2
    if verify_discovery:
        revised_templates["LOC-016881"] = DISCOVERY_METHOD_OUTPUTS["LOC-016881"]
    outside = {}
    _, fixed_effect_titles = effect_title_dispatch_evidence(args.inventory, args.release, local, stamp)
    fixed_mutations = fixed_mutation_evidence(args.inventory, local, preview, stamp)
    mutation_texts = mutation_text_evidence(args.inventory, local, preview, stamp)
    native_mutation_arguments = native_mutation_argument_evidence(args.inventory, local, preview, stamp)
    fixed_outlets = archive_fixed_outlet_evidence(args.inventory, local, preview, stamp)
    player_display = archive_player_display_evidence(args.inventory, local, preview, stamp)
    combat_display_rows = {loc: (source, detail) for token, (loc, source, _, detail, _) in ARCHIVE_COMBAT_OUTPUTS.items() if token in player_display}
    chronicle_record_rows = {loc: (source, site, state, detail) for token, (state, detail, locations) in ARCHIVE_RECORD_OUTPUTS.items()
                             if token in player_display for loc, (source, site) in locations.items()}
    campfire_guard_rows = {loc: (f"PANEL-{token}-{offset}", context, detail)
                           for token, (_, detail, locations) in CAMPFIRE_NATIVE_GUARDS.items() if token in player_display
                           for loc, (offset, context) in locations.items()}
    native_vehicle_locs = {loc: (part, source, detail)
                           for token, (part, _, locs) in NATIVE_VEHICLE_DEVICE_METHODS.items() if token in player_display
                           for loc, (source, detail) in locs.items()}
    player_display_rows = {info[0]: (info[1], info[2], player_display[token]) for token, info in ARCHIVE_PLAYER_DISPLAY_SITES.items()
                           if token in player_display}
    dynamic_effect_titles = dynamic_effect_title_evidence(local, max(stamp, (preview / "QudZhBase.Strings.zh.xml").stat().st_mtime_ns))
    composite_status = composite_effect_receipts(local, stamp) if log.count(COMPOSITE_STATUS_PROBE) == 2 else {}
    harvest = native_harvest_evidence(local, preview, stamp) if log.count(NATIVE_HARVEST_PROBE) == 2 else None
    farm_native = (farm_native_evidence(local, preview, stamp)
                   if log.count(FARM_FALLBACK_PROBE) == 2 and set(FARM_SOURCE_SITES) <= results.keys() else {})
    examiner_progress = (examiner_progress_evidence(local, preview, stamp)
                         if log.count(EXAMINER_PROGRESS_PROBE) == 2 else {})
    follower_damage = (follower_damage_interrupt_evidence(local, preview, stamp)
                       if log.count(FOLLOWER_DAMAGE_INTERRUPT_PROBE) == 2 else None)
    for row in master:
        loc = row["LOC 编号"]
        if loc in VERIFIED_ARCHIVE_OUTPUTS:
            token, offset, state, detail = VERIFIED_ARCHIVE_OUTPUTS[loc]
            if token in player_display:
                expected = f"PANEL-{token}-{offset}" if offset else ""
                if row["专项调用点"] != expected or token not in methods:
                    raise ValueError(f"The verified output no longer matches its original method: {loc}.")
                if state == PRESERVED and row["原状态或暂缓原因"] != "unchanged_by_design":
                    raise ValueError(f"The stock diagnostic is no longer marked unchanged by design: {loc}.")
                if loc in selected:
                    results[loc] = (state, detail)
                elif (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (state, version, detail):
                    outside[loc] = (state, detail)
            continue
        if loc in SUNDER_TICK_OUTLETS and "0600C9A9" in player_display:
            site, destination, context = SUNDER_TICK_OUTLETS[loc]
            call = calls[site]
            design = call["design"]
            contexts = {design.get("context")} | {path["context"] for path in design.get("template_paths", ())}
            if row["专项调用点"] != site or call["destination"] != destination or context not in contexts:
                raise ValueError(f"The tested Sunder Mind output no longer matches the original lookup: {loc}.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, SUNDER_TICK_DETAIL):
                outside[loc] = (VERIFIED, SUNDER_TICK_DETAIL)
            continue
        if loc == "LOC-015573" and player_display.get("06009261") == ARC_AVOIDANCE_DETAIL + ARC_CHAIN_DETAIL:
            site = "PANEL-06009261-0906"
            call = calls[site]
            if row["专项调用点"] != site or call["destination"] != "XRL.World.Text.ReplaceBuilder::EmitMessage" or (
                call["design"]["strategy"], len(call["design"]["variants"])
            ) != ("existing_discharge_templates_with_bound_visibility", 5):
                raise ValueError("The recursive arc no longer matches its audited pre-hit snapshot lookup.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, ARC_CHAIN_DETAIL):
                outside[loc] = (NEW, ARC_CHAIN_DETAIL)
            continue
        if loc in {"LOC-015575", "LOC-015576"} and "06009261" in player_display:
            site = "PANEL-06009261-" + ("0ACE" if loc == "LOC-015575" else "0B7D")
            call = calls[site]
            if row["专项调用点"] != site or call["destination"] != "XRL.World.Text.ReplaceBuilder::EmitMessage" or (
                call["design"]["strategy"], len(call["design"]["variants"])
            ) != ("existing_discharge_templates_with_bound_visibility", 4):
                raise ValueError(f"The avoided arc no longer uses its audited four-way native lookup: {loc}.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, ARC_AVOIDANCE_DETAIL):
                outside[loc] = (VERIFIED, ARC_AVOIDANCE_DETAIL)
            continue
        if loc == "LOC-011545" and "06009606" in player_display:
            if row["来源文件与行号"] != "RenderNameSources/06009606.cs:43" or row["旧补丁关联单元数"] != "1":
                raise ValueError("The severed limb naming probe no longer matches its archive source.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, SEVERED_ITEM_DETAIL):
                outside[loc] = (NEW, SEVERED_ITEM_DETAIL)
            continue
        if loc == "LOC-002770" and player_display.get("06009606") == SEVERED_ITEM_DETAIL + DISMEMBER_NOTICE_DETAIL:
            site = "PANEL-06009606-0570"
            call = calls[site]
            paths = call["design"]["template_paths"]
            if row["专项调用点"] != site or call["destination"] != "XRL.UI.Popup::Show" or len(paths) != 1 or (
                paths[0]["context"], paths[0]["id"]
            ) != ("Body Limb Dismember Message", "Your =limb.ordinalName= =limb.ifPlural:are:is= dismembered!"):
                raise ValueError("The native dismemberment popup no longer matches the audited lookup.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, DISMEMBER_NOTICE_DETAIL):
                outside[loc] = (VERIFIED, DISMEMBER_NOTICE_DETAIL)
            continue
        if loc in campfire_guard_rows:
            site, context, detail = campfire_guard_rows[loc]
            guard = calls[site]
            if row["专项调用点"] != site or guard["primary_loc"] != loc or guard["destination"] != "XRL.UI.Popup::Show" or (
                guard["design"]["strategy"], guard["design"]["context"]) != ("existing_lookup", context):
                raise ValueError(f"The tested campfire guard no longer matches its native popup: {loc}.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, detail):
                outside[loc] = (VERIFIED, detail)
            continue
        if loc == "LOC-018415" and "06007A58" in player_display:
            site = "PANEL-06007A58-004F"
            call = calls[site]
            if row["专项调用点"] != site or call["destination"] != "XRL.Language.Strings::_T" or (
                call["design"]["context"], call["design"]["variants"]
            ) != ("CookingRecipe Naming Ingredient", [{"id": "=item.short|strip=", "zh": "=item.short|strip="}]):
                raise ValueError("The solid food naming probe no longer matches the native short-name lookup.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, RECIPE_INGREDIENT_DETAIL):
                outside[loc] = (VERIFIED, RECIPE_INGREDIENT_DETAIL)
            continue
        if loc in chronicle_record_rows:
            source, site, state, detail = chronicle_record_rows[loc]
            if (row["来源文件与行号"], row["专项调用点"]) != (source, site) or (site and
                (calls[site]["destination"], calls[site]["design"]["strategy"]) !=
                    ("Qud.API.JournalAPI::AddAccomplishment", "existing_scoped_coda_gospel")):
                raise ValueError(f"The reading or eating record no longer matches its audited source: {loc}.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (state, version, detail):
                outside[loc] = (state, detail)
            continue
        if loc in combat_display_rows:
            source, detail = combat_display_rows[loc]
            if row["来源文件与行号"] != source or row["旧补丁关联单元数"] != "1":
                raise ValueError(f"The tested combat output no longer matches its audited source: {loc}.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, detail):
                outside[loc] = (VERIFIED, detail)
            continue
        if loc in {"LOC-000825", "LOC-000826", "LOC-000830"} and "06005997" in player_display:
            line, site, kind, state, detail = {
                "LOC-000825": (119, "", "", NEW, ARCHIVE_LOVED_DETAIL),
                "LOC-000826": (119, "PANEL-06005997-05D8", "Qud.API.JournalAPI::AddAccomplishment", NEW, ARCHIVE_LOVED_DETAIL),
                "LOC-000830": (150, "PANEL-06005997-0741", "XRL.UI.Popup::Show", VERIFIED, ARCHIVE_REPUTATION_EVENT_DETAIL),
            }[loc]
            if (row["来源文件与行号"], row["专项调用点"]) != (f"SemanticSources/06005997.cs:{line}", site) or site and calls[site]["destination"] != kind:
                raise ValueError(f"The original reputation output no longer matches the audit: {loc}.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (state, version, detail):
                outside[loc] = (state, detail)
            continue
        if loc == "LOC-000302" and "06002BE8" in player_display:
            if row["来源文件与行号"] != "SemanticSources/06002BE8.cs:15" or row["旧补丁关联单元数"] != "1":
                raise ValueError("The original journal grouping no longer matches its audited source.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, ARCHIVE_JOURNAL_GROUP_DETAIL):
                outside[loc] = (VERIFIED, ARCHIVE_JOURNAL_GROUP_DETAIL)
            continue
        if loc in {"LOC-000422", "LOC-000426"} and "060037D6" in player_display:
            offset, kind = ("0048", "Qud.API.JournalAPI::AddMapNote") if loc == "LOC-000422" else ("009A", "XRL.UI.Popup::Show")
            site = f"PANEL-060037D6-{offset}"
            if row["专项调用点"] != site or calls[site]["destination"] != kind:
                raise ValueError(f"The original Chavvah discovery no longer matches its audited call: {loc}.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, ARCHIVE_CHAVVAH_DETAIL):
                outside[loc] = (VERIFIED, ARCHIVE_CHAVVAH_DETAIL)
            continue
        if loc == "LOC-000196" and "06002891" in player_display:
            if row["来源文件与行号"] != "SemanticSources/06002891.cs:6" or row["旧补丁关联单元数"] != "1":
                raise ValueError("The side category no longer matches its audited source.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, ARCHIVE_SIDE_CATEGORY_DETAIL):
                outside[loc] = (NEW, ARCHIVE_SIDE_CATEGORY_DETAIL)
            continue
        if loc == "LOC-011481" and "0600609A" in player_display:
            if row["来源文件与行号"] != "SemanticSources/0600609A.cs" or row["旧补丁关联单元数"] != "1":
                raise ValueError("The legacy effect book no longer matches its audited source.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, EFFECT_BOOK_TITLE_DETAIL):
                outside[loc] = (VERIFIED, EFFECT_BOOK_TITLE_DETAIL)
            continue
        if loc == "LOC-016391" and "0600458E" in player_display:
            site = "PANEL-0600458E-022B"
            call = calls[site]
            if row["专项调用点"] != site or call["destination"] != "XRL.Language.Strings::_T" \
                    or call["design"].get("context") != "Core Game EndType =decor=" or call["design"].get("zh_status") != "language_neutral":
                raise ValueError("The score assembly no longer matches its language-neutral glyph lookup.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, ENDING_SCORE_DETAIL):
                outside[loc] = (VERIFIED, ENDING_SCORE_DETAIL)
            continue
        if loc == "LOC-009028" and "0600C30F" in player_display:
            if row["来源文件与行号"] != "SemanticSources/0600C30F.cs" or row["旧补丁关联单元数"] != "1":
                raise ValueError("The original jump ability no longer matches its audited LOC.")
            evidence = player_display["0600C30F"]
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, evidence):
                outside[loc] = (NEW, evidence)
            continue
        if loc == "LOC-013656" and "06002726" in player_display:
            if row["来源文件与行号"] != "SemanticSources/06002726.cs:17" or row["旧补丁关联单元数"] != "1":
                raise ValueError("The original reward menu no longer matches its audited source.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, REWARD_MENU_DETAIL):
                outside[loc] = (VERIFIED, REWARD_MENU_DETAIL)
            continue
        if loc == "LOC-000963" and "060065C2" in player_display:
            if row["来源文件与行号"] != "SemanticSources/060065C2.cs:8" or row["旧补丁关联单元数"] != "1":
                raise ValueError("The original quest step completion no longer matches its audited source.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, QUEST_STEP_FINISH_DETAIL):
                outside[loc] = (VERIFIED, QUEST_STEP_FINISH_DETAIL)
            continue
        if loc == "LOC-000568" and "0600400B" in player_display:
            if row["来源文件与行号"] != "SemanticSources/0600400B.cs:9" or row["旧补丁关联单元数"] != "1":
                raise ValueError("The original short attribute no longer matches its audited source.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, ARCHIVE_CHARGEN_ATTRIBUTES_DETAIL):
                outside[loc] = (NEW, ARCHIVE_CHARGEN_ATTRIBUTES_DETAIL)
            continue
        if loc in native_vehicle_locs:
            part, source, evidence = native_vehicle_locs[loc]
            if (row["来源文件与行号"], caller_name(row["调用或输出"])) != (source, f"XRL.World.Parts.{part}::HandleEvent"):
                raise ValueError(f"The original vehicle output does not match its audited source: {loc}.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, evidence):
                outside[loc] = (VERIFIED, evidence)
            continue
        if loc == "LOC-015342" and "0600AA1B" in player_display:
            site = "PANEL-0600AA1B-04C8"
            call = calls[site]
            if (row["专项调用点"] != site or call["destination"] != "XRL.World.Text.ReplaceBuilder::EmitMessage"
                    or call["design"].get("context") != "ITeleporter Player Success"
                    or call["design"].get("id") != "You activate the recoiler."):
                raise ValueError("The native recoiler activation no longer matches the audited log call.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, RECOILER_ACTIVATION_DETAIL):
                outside[loc] = (VERIFIED, RECOILER_ACTIVATION_DETAIL)
            continue
        if loc in MUTATION_HIGHLIGHT_LOCS and "06002B0C" in player_display:
            line, state, evidence = MUTATION_HIGHLIGHT_LOCS[loc]
            if row["来源文件与行号"] != f"SemanticSources/06002B0C.cs:{line}" or row["旧补丁关联单元数"] != "1":
                raise ValueError(f"The original mutation highlight no longer matches the audited LOC: {loc}.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (state, version, evidence):
                outside[loc] = (state, evidence)
            continue
        if loc == "LOC-014502" and "06009B9A" in player_display:
            site = "PANEL-06009B9A-005B"
            call = calls[site]
            if (row["专项调用点"] != site or call["destination"] != "XRL.IGameSystem::AddPlayerMessage"
                    or call["design"].get("context") != "InventoryAbilitySystem can't find ability for item"
                    or call["design"].get("id") != "{{R|[Inventory Abilities] - Can't find ability for item!}}"):
                raise ValueError("The original missing item ability no longer matches the audited native lookup.")
            evidence = player_display["06009B9A"]
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, evidence):
                outside[loc] = (VERIFIED, evidence)
            continue
        if loc in player_display_rows and loc not in selected:
            source, caller, evidence = player_display_rows[loc]
            if (row["来源文件与行号"], caller_name(row["调用或输出"]), row["旧补丁关联单元数"]) != (source, caller, "1"):
                raise ValueError(f"The archive player display evidence no longer matches its native LOC: {loc}.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, evidence):
                outside[loc] = (NEW, evidence)
            continue
        if loc == "LOC-013726" and "06008001" in fixed_outlets and loc not in selected:
            if (row["来源文件与行号"] != "SemanticSources/06008001.cs:9" or row["旧补丁关联单元数"] != "1"
                    or caller_name(row["调用或输出"]) != "XRL.World.Conversations.Parts.WaterRitualSellSecret::Share"):
                raise ValueError("The water ritual picker no longer matches the original LOC.")
            evidence = fixed_outlets["06008001"]
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, evidence):
                outside[loc] = (NEW, evidence)
            continue
        horns_source = {"LOC-007426": ("ReturnSources/0600CDF7.cs:14", "GetDescription"),
                        "LOC-007427": ("ReturnSources/0600CDFB.cs:24", "GetLevelText")}.get(loc)
        if horns_source and "0600CDF5" in native_mutation_arguments and loc not in selected:
            path, method = horns_source
            if row["来源文件与行号"] != path or caller_name(row["调用或输出"]) != "XRL.World.Parts.Mutation.Horns::" + method:
                raise ValueError(f"The native horn consumer no longer matches its original return site: {loc}.")
            evidence = native_mutation_arguments["0600CDF5"]
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, evidence):
                outside[loc] = (NEW, evidence)
            continue
        mutation = re.fullmatch(r"ReturnSources/([0-9A-F]{8})\.cs:3", row["来源文件与行号"])
        if mutation and mutation[1] in fixed_mutations and loc not in selected:
            if caller_name(row["调用或输出"]) != fixed_mutations[mutation[1]]:
                raise ValueError(f"The fixed mutation route has an unexpected original return site: {loc}.")
            evidence = "原版变异方法的固定英文返回已接到归档中文查表。原方法双语回放通过，含等级文本的 1 级和 9 级。"
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, evidence):
                outside[loc] = (NEW, evidence)
            continue
        mutation_text = re.fullmatch(r"ReturnSources/([0-9A-F]{8})\.cs(?::\d+)?", row["来源文件与行号"])
        if mutation_text and mutation_text[1] in mutation_texts and loc not in selected:
            caller = mutation_texts[mutation_text[1]]
            if caller_name(row["调用或输出"]) != caller:
                raise ValueError(f"The mutation text has an unexpected original return site: {loc}.")
            evidence = ("原版等级说明入口接入归档中文模板。当前及预览等级、可选文案、配置数值和颜色与归档 DLL 双语实际输出逐项一致。"
                        if caller.endswith("::GetLevelText") else
                        "原版变异描述接入归档中文。实际双语输出与归档 DLL 逐项一致，核对原字段、液体颜色及自定义文字回退。")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, evidence):
                outside[loc] = (NEW, evidence)
            continue
        if dynamic_effect_titles and loc == "LOC-007646" and loc not in selected:
            if (row["来源文件与行号"] != "FieldSources/06008B3E.cs:10"
                    or caller_name(row["调用或输出"]) != "XRL.World.Effects.Nosebleed::SyncVersion"):
                raise ValueError("The custom nose-state result no longer points to the original liquid synchronization.")
            evidence = "原版液体同步生成鼻部状态，补齐归档自定义液体名称。状态界面、生效效果书、HUD 和原文本变量双语回放，核对颜色、批次标记及原字段。"
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, evidence):
                outside[loc] = (NEW, evidence)
            continue
        effect_name = fixed_effect_titles.get(loc, {}).get(caller_name(row["调用或输出"]))
        if effect_name and loc not in selected and not row["Harmony 状态"]:
            if not row["旧补丁关联单元数"].isdecimal() or not int(row["旧补丁关联单元数"]):
                raise ValueError(f"The fixed effect output has no verified original archive association: {loc}")
            outside[loc] = (NEW, f"原版效果实跑生成对应名称，共用显示及原模板变量渲染为「{CLEAN.sub('', effect_name)}」。验证颜色、英文与原字段。")
            continue
        if composite_status and loc in {"LOC-007063", "LOC-007066"}:
            if loc == "LOC-007063":
                original, localized = "{{rubbergum|rubbergum}} tonic", "{{rubbergum|胶齿}}药剂" + MARK
                if (row["来源文件与行号"] != "ReturnSources/06008C58.cs:3" or "0600609A" not in methods
                        or any("{{Y|\n" + text + "\n}}" not in composite_status[language]["rubbergum", kin]["book"]
                               for language, text in (("en", original), ("zh", localized)) for kin in (True, False))):
                    raise ValueError("The restored tonic headline did not reach the archived effect-book route.")
                evidence = "恢复归档胶齿药剂标题。两种血统的原生效果书均保留名称颜色、血统数值及英文回退。中文名称与注射器一致。"
            else:
                if (row["来源文件与行号"] != "ReturnSources/06008C6E.cs:24" or "06008C6E" not in methods
                        or any(not composite_status["zh"]["running", n]["detail"].endswith(f"还剩 {n} 回合。" + MARK) for n in (1, 3))
                        or any(not composite_status["en"]["running", n]["detail"].endswith(f"{n} {units} left.")
                               for n, units in ((1, "round"), (3, "rounds")))):
                    raise ValueError("The sprint duration did not preserve the original two-language variants.")
                evidence = "疾跑详情补齐原版基础闪避行，修正单复数回合模板的英文尾缀。实跑 1 回合、3 回合、无限持续和手枪例外。"
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, evidence):
                outside[loc] = (NEW, evidence)
            continue
        if loc == "LOC-000669" and "LOC-016406" in results and log.count(ABANDON_HOPE_PROBE) == 2:
            if row["来源文件与行号"] != "SemanticSources/0600457C.cs:9" or row["专项调用点"]:
                raise ValueError("The dated abandonment replay does not match the original journal caller.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, ABANDON_HOPE_DATE_DETAIL):
                outside[loc] = (NEW, ABANDON_HOPE_DATE_DETAIL)
            continue
        if loc in BUDDED_CLONE_JOURNAL_FIXES and {"LOC-001140", "LOC-001147"} <= results.keys():
            site, evidence = BUDDED_CLONE_JOURNAL_FIXES[loc]
            if (row["专项调用点"] != site
                    or (site and calls[site]["token"] != 0x06006EE5)
                    or (not site and row["来源文件与行号"] != "SemanticSources/06006EE5.cs:17")):
                raise ValueError(f"The original budding journal route does not match the reviewed LOC: {loc}")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, evidence):
                outside[loc] = (NEW, evidence)
            continue
        if loc in {"LOC-003120", "LOC-003121"} and "LOC-015498" in results:
            if ("06009B5F" not in methods or not row["来源文件与行号"].startswith("SemanticSources/06009B5F.cs:")
                    or (loc == "LOC-003120" and row["专项调用点"] != "PANEL-06009B5F-0096")
                    or (loc == "LOC-003121" and row["旧补丁关联单元数"] != "1")):
                raise ValueError("The self-warming replay does not match the archive's native narrative route.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, SELF_WARMING_DETAIL):
                outside[loc] = (VERIFIED, SELF_WARMING_DETAIL)
            continue
        if harvest and loc in NATIVE_HARVEST_SITES:
            site = NATIVE_HARVEST_SITES[loc]
            if ("0600A9BD" not in methods or row["专项调用点"] != site
                    or (site and calls[site]["token"] != 0x0600A9BD)
                    or (not site and not row["来源文件与行号"].startswith("SemanticSources/0600A9BD.cs:"))):
                raise ValueError(f"The harvest replay does not match the archive's native producer: {loc}")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, harvest):
                outside[loc] = (VERIFIED, harvest)
            continue
        if loc == "LOC-014334" and follower_damage:
            site = "PANEL-06009217-135E"
            if (row["专项调用点"] != site or "06009217" not in methods
                    or calls[site]["destination"] != "XRL.World.Capabilities.AutoAct::Interrupt"):
                raise ValueError("The follower damage replay does not match the audited native interruption.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, follower_damage):
                outside[loc] = (NEW, follower_damage)
            continue
        if loc in examiner_progress:
            site, _ = EXAMINER_PROGRESS_SITES[loc]
            if row["专项调用点"] != site or calls[site]["destination"] != "XRL.UI.Popup::Show":
                raise ValueError(f"The original examination site differs from the audited popup: {loc}")
            evidence = examiner_progress[loc]
            if loc in selected:
                if (entries[loc]["method_unchanged"] is not True
                        or entries[loc]["strategy"] != "existing_examiner_templates_with_bound_snapshot"):
                    raise ValueError(f"The examiner site no longer matches its archived native route: {loc}")
                results[loc] = (VERIFIED, evidence)
            elif (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, evidence):
                outside[loc] = (VERIFIED, evidence)
            continue
        if loc in farm_native:
            site, destination, _ = FARM_NATIVE_SITES[loc]
            if row["专项调用点"] != site or calls[site]["destination"] != destination:
                raise ValueError(f"The native farm source differs from its audited stock lookup: {loc}")
            evidence = farm_native[loc]
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, evidence):
                outside[loc] = (VERIFIED, evidence)
            continue
        if loc == "LOC-015885" and log.count(NATIVE_ABILITY_ACQUISITION_PROBE) == 2 and "LOC-002839" in results and "LOC-015886" in results:
            site, evidence = NATIVE_ABILITY_ACQUISITION_SITES[loc]
            if row["专项调用点"] != site or calls[site]["destination"] != "XRL.World.IComponent`1<XRL.World.GameObject>::_T":
                raise ValueError("The native ability title differs from its audited stock lookup.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, evidence):
                outside[loc] = (VERIFIED, evidence)
            continue
        if loc == DISCOVERY_PREFIX_LOC and verify_discovery:
            if row["专项调用点"] != DISCOVERY_PREFIX_SITE or calls[DISCOVERY_PREFIX_SITE]["destination"] != "XRL.Language.Strings::_S":
                raise ValueError("The original inspiration opening differs from the audited lookup.")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, DISCOVERY_PREFIX_EVIDENCE):
                outside[loc] = (VERIFIED, DISCOVERY_PREFIX_EVIDENCE)
            continue
        if loc in CHALLENGE_DUEL_TYPES and verify_challenge_liberation:
            site, _, _ = CHALLENGE_DUEL_TYPES[loc]
            if row["专项调用点"] != site or calls[site]["destination"] != "XRL.Language.Strings::_S":
                raise ValueError(f"The original challenge action differs from the audited lookup: {loc}")
            evidence = "挑战苏丹的原生中文词条已在实际纪事中验证。双语命中同一个行动分支。"
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, evidence):
                outside[loc] = (VERIFIED, evidence)
            continue
        if ((loc in CHALLENGE_LIBERATION_OUTPUTS and verify_challenge_liberation)
                or (loc in DISCOVERY_METHOD_OUTPUTS and loc != "LOC-016881" and verify_discovery)):
            site, evidence = (CHALLENGE_LIBERATION_OUTPUTS | DISCOVERY_METHOD_OUTPUTS)[loc]
            if row["专项调用点"] != site or calls[site]["destination"] != "XRL.Language.Strings::_T":
                raise ValueError(f"The original challenge or liberation gospel differs from the audited lookup: {loc}")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (VERIFIED, version, evidence):
                outside[loc] = (VERIFIED, evidence)
            continue
        if loc == "LOC-006360" and log.count(MUTATION_BEARER_PROBE) == 2 and any(
            entries[verified]["site"].startswith("PANEL-CODA-mutation-") for verified in results
        ):
            site = "PANEL-0600D57C-04D8"
            call = calls[site]
            if (row["专项调用点"] != site or f"{call['token']:08X}" not in methods
                    or call["destination"] != "Qud.API.JournalAPI::AddAccomplishment"):
                raise ValueError("The mutation gospel replay differs from the archived accomplishment route.")
            evidence = ("基因组失稳功绩改用中文神话特质词库，并沿用原人名。"
                        "原功绩写入、尾声生成和日志显示共用同一已展开正文，双语随机序列一致。")
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, evidence):
                outside[loc] = (NEW, evidence)
            continue
        if loc in revised_templates:
            site, evidence = revised_templates[loc]
            if row["专项调用点"] != site or calls[site]["destination"] != "XRL.Language.Strings::_T":
                raise ValueError(f"Annal template replay differs from its audited stock call: {loc}")
            evidence += "原版事件已完成中英文离线回放。"
            if (row["Harmony 状态"], row["Harmony 版本"], row["Harmony 验证"]) != (NEW, version, evidence):
                outside[loc] = (NEW, evidence)
            continue
        if loc not in OUTSIDE_RECEIPTS or row["Harmony 状态"]:
            continue
        token, marker, evidence = OUTSIDE_RECEIPTS[loc]
        if (token not in methods or not row["来源文件与行号"].startswith(f"SemanticSources/{token}.cs")
                or not row["旧补丁关联单元数"].isdecimal() or not int(row["旧补丁关联单元数"])):
            raise ValueError(f"Outside replay does not match a changed stock method and archived LOC: {loc}")
        if log.count(marker) == 2:
            outside[loc] = (NEW, evidence)
    queue = []
    for loc, row in selected.items():
        entry = entries[loc]
        call = calls.get(entry["site"])
        if call and caller_name(call["caller"]) != caller_name(row["调用或输出"]):
            raise ValueError(f"Stock caller mismatch for {loc}")
        token = f"{call['token']:08X}" if call else ""
        if call and (token in methods) != (entry["method_unchanged"] is False):
            raise ValueError(f"The actual binary difference disagrees with archived coverage for {loc}")
        route = design.get(entry["site"], {})
        state, evidence = results.get(loc, (row["Harmony 状态"], row["Harmony 验证"]))
        queue.append({
            "LOC 编号": loc,
            "核对状态": state or PENDING,
            "批次": ("1 原方法已改" if token in methods else "2 原调用或上游查表") if call else "3 共用资源消费",
            "专项调用点": entry["site"],
            "原版方法令牌": token,
            "调用或输出": row["调用或输出"],
            "原版调用出口": call["destination"] if call else route.get("destination", ""),
            "共用路径": route.get("route_evidence", ""),
            "关联原版消费点": " | ".join(sorted(producers.get(entry["site"], ()))),
            "来源": row["来源文件与行号"],
            "归档策略": entry["strategy"],
            "归档候选键": json.dumps(entry["installed_keys_in_method"], ensure_ascii=False),
            "归档证据": entry.get("verified_existing_route", ""),
            "Harmony 挂钩线索": targets["zh"].get(token, ""),
            "英语挂钩线索": targets["en"].get(token, ""),
            "Harmony 版本": version if loc in results else row["Harmony 版本"],
            "Harmony 验证": evidence,
        })
    queue.sort(key=lambda row: (row["批次"], row["原版调用出口"], row["归档策略"], row["调用或输出"], row["LOC 编号"]))
    for group in sorted({row["批次"] for row in queue}):
        print(group, dict(Counter(row["核对状态"] for row in queue if row["批次"] == group)))
    print("Total", dict(Counter(row["核对状态"] for row in queue)))
    print(f"New outside-cohort results: {len(outside)}")
    if args.apply:
        for loc, (state, evidence) in results.items():
            selected[loc].update({"Harmony 状态": state, "Harmony 版本": version, "Harmony 验证": evidence})
        for row in master:
            if row["LOC 编号"] in outside:
                state, evidence = outside[row["LOC 编号"]]
                row.update({"Harmony 状态": state, "Harmony 版本": version, "Harmony 验证": evidence})
        replace(args.queue, csv_bytes(queue, list(queue[0])))
        encoding = "utf-8-sig" if before.startswith(b"\xef\xbb\xbf") else "utf-8"
        line_end = "\r\n" if b"\r\n" in before else "\n"
        replace(args.master, csv_bytes(master, list(master[0]), encoding, line_end), expected=before)
        print(args.queue)


if __name__ == "__main__":
    main()
