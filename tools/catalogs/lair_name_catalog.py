"""Build aligned English and simplified Chinese pools for world-generated lair owners."""

import json
from xml.etree import ElementTree as ET


POOLS = ("prefixes", "infixes", "postfixes")

# These styles have distinctive source words, sounds, or grammar. Entries are in stock order.
REVIEWED = {
    "Plant": (
        "晨 碧 苔 初 汀 芽 霜 轻 疏 禾 谷 皓 斑 蒿 嘉 乔 潞 麻 宁 沃 菲 黎 如 苇 葳",
        "青 露 寒 暖 赤 素 凝胶 琥 绒 岚 离 细 蜜 隐 柔 岩 绮 卷 白 垂 阔 长 疏 浅 微 斑 缕 星 硬 圆 刺 曦",
        "山毛榉 芽 梢 鳞茎 灌木 蕨 蕨叶 林 坞 叶 锁 茎 苔藓 栎 松 李 根 辙 矮灌 嫩枝 云杉 椿 棠 藤蔓 柳 木 草",
    ),
    "Baboon": (
        "呜 呜呜 哦 噢 喔呜 呼 呼呜",
        "喔 喔喔 喔喔喔 呼喔 呼喔喔 啊 咿 咿咿 咿咿咿",
        "哈 哈啊 噢 呜 呜呜 呼 呼呜 咿 咿咿 咿咿咿",
    ),
    "Snapjaw": (
        "巴 嚎 博 钵 布 沃 达 多 杜 格拉 格罗 格鲁 玛 莫 穆 拉 罗 鲁 疤 斯科 斯库",
        "阿弗 阿戈 阿赫 奥博 奥弗 奥戈 奥赫 苏 乌布 乌弗 乌戈 乌赫 乌鲁 汪",
        "阿卜 阿弗 阿戈 奥 阿兹 巴 博 布 玛 莫 穆 奥卜 奥弗 欧 奥兹 乌卜 乌弗 乌欧 乌兹",
    ),
    "Fungus": (
        "阿玛 安曼 比 波尔 珊 枝 枯 虫草 克雷 恩托 吉罗 伊诺 莱普 姆 米恩 脐 法尔 普勒 斯库 特里 翁 维尔",
        "阿克 头 西尼 科特 齿 埃洛 埃米尼 恩托 埃拉 埃雷尔 伞 伊库斯 伊纳 尼 伊塔 洛玛 奥奇 奥玛 奥普西斯 奥雷尔 奥萨 芝",
        "锈孢子器 伞菌 牛肝菌 菌盖 子实体 菌落 卷钩 菌褶 菌丝 地衣 霉 羊肚菌 菌皮 菌托 菌孔 原生生物 蘑菇 菌种 孢子 菌凳 菌体 菌簇 菌脐",
    ),
    "Bird": ("咔 嘎 嘎啊啊啊 呱啊啊啊 呱啊啊 嘎啊啊 呱啊 嘎啊 呱呱 嘎嘎 呱 嘎呱", "", ""),
    "Issachari": (
        "沐浴 咀嚼 呛咳 痛饮 哭号 饮水 剥皮",
        "在{}旁 在{}中 在{}附近 在{}上 于{}之上",
        "沥青 火 油 流盐 盐 群蛇 羽蛇 太阳",
    ),
    "Goatfolk": ("叭 咩 纳 呐 拉 啦", "巴 咩 呐 拉 啦", "啊 啊啊 啊啊啊啊 啊啊啊 嗳 呵"),
    "Robot": (
        "缺失十六进制值 零 一 二 三 四 五 六 七 八 九 甲 乙 丙 丁 戊 己",
    ) * 3,
}

# Semantically identifiable roots in the remaining styles. Other positions use name syllables.
MEANINGS = {
    "Eater": {"dates": "椰枣"},
    "Clam": {"clam": "蛤"},
    "Crab": {"crab": "蟹"},
    "Hindren": {" hart": "雄鹿", " hind": "雌鹿"},
    "Worm": {"worm": "蠕虫"},
    "Urchin": {"urch": "海胆"},
    "Ooze": {
        "annu": "环", "astroi": "星", "cubi": "立方", "cubo": "方体", "cycli": "圆",
        "cycloi": "轮", "deca": "十", "di": "双", "discoi": "盘", "dode": "十二",
        "elli": "椭", "fusi": "梭", "hepta": "七", "hexa": "六", "iso": "等",
        "k-goni": "甲角", "m-goni": "乙角", "n-goni": "多角", "octa": "八",
        "okta": "八棱", "ova": "卵", "ovoi": "卵形", "paralle": "平行", "poly": "多",
        "quadri": "四", "recta": "矩", "rhomu": "菱", "spheri": "球", "squi": "方",
        "trape": "梯", "tri": "三",
    },
}

SYLLABLES = {
    "Ape": "咔 喀 嗑 吭 哐 咯 呜 喔 哦 嗷 嗬 咕 嗡 吼 唔 呼 啪 呃 呵 噢 嘎 啊 喝 唷 咿 咚",
    "Bear": "巴 拜 班 波 博 伯 巴卡 巴玛 巴雅 贝 比 布 布库 布穆 布尤 奔",
    "Antelope": "嘎 嘎卡 嘎玛 嘎雅 格 吉 古 格纳 嘎纳卡 嘎纳玛 格涅 格宁 吉纳 咯 格诺莫 格努 格优 顾 顾库 顾穆 顾尤 哥 哥科 哥莫 哥乌 哥优 古库 古穆 古优 宫",
    "Troll": "鲁 穆 莫 普 洛 乌 乌卜 蒙 诺 农 沃 兹 佐 卓 姆 穆姆 努 努姆 乌兹 泽 祖",
    "Ooze": "克里 托 洛斯 拉 托斯 西 俄 里 索 赫 提 塔 波 尼 斐 利 斯 欧 宙 德 阿 米 迪 卡 伊",
    "Reptile": "阿 奇 夸 奎 西 科 乌 赫 维 伊 库 玛 奥 帕 皮 克 特 拉 塔 佐 索 亚 扎",
    "Tortoise": "玛 米 莫 穆 默 纳 尼 诺 努 奈 拉 莱 洛 卢 兰 雷 鲁 勒",
    "Fish": "阿 贝 波 布里 西 科 迪 埃 法 格 拉 伊 约 莱 雷 利 留 卢 莫 穆 沃 塞 希 塞梅 特里",
    "Arachnid": "菲斯 舍伯 肖布 舍布 西丝 西斯 提斯 伊斯 伊 迦 奥 乌 欧 尤 亚",
    "Dromad": "阿 达 迪 杜 伊 曼 明 穆 卡 奇 喀 柯 库 古 塔 提 图 乌",
}
DEFAULT = tuple(
    "阿 巴 贝 比 博 岑 达 丹 德 迪 杜 恩 法 凡 芬 弗 福 高 戈 格 古 哈 海 赫 胡 霍 基 吉 加 杰 金 卡 凯 科 克 昆 拉 朗 劳 雷 勒 黎 里 利 连 林 罗 洛 玛 迈 曼 梅 米 密 莫 默 穆 纳 奈 尼 宁 诺 欧 帕 裴 佩 普 琪 齐 契 恰 强 乔 琼 邱 萨 赛 桑 瑟 索 塔 泰 谭 特 提 蒂 婷 托 瓦 维 温 沃 伍 西 希 夏 先 肖 歇 辛 休 修 雅 亚 岩 焰 耶 伊 茵 英 尤 约 赞 泽 兹 左".split()
)
# Outlying cultures have long pools. Use short disyllables after each single-character bank.
TAILS = ("拉", "恩", "尔", "安", "亚", "诺")


def translated_pools(style):
    name = style.attrib["Name"]
    offset = sum(map(ord, name)) % len(DEFAULT)
    bank = tuple(SYLLABLES.get(name, "").split()) or DEFAULT[offset:] + DEFAULT[:offset]
    for index, pool in enumerate(POOLS):
        rows = [(node.attrib["Name"], int(node.get("Weight", "1"))) for node in style.findall(f"{pool}/*")]
        if name in REVIEWED:
            displays = REVIEWED[name][index].split()
        else:
            meanings = MEANINGS.get(name, {})
            reserved = {meanings[raw] for raw, _ in rows if raw in meanings}
            candidates = (word + tail for tail in ("", *TAILS) for word in bank if word + tail not in reserved)
            displays = [meanings[raw] if raw in meanings else next(candidates) for raw, _ in rows]
        if (len(displays) != len(rows) or len(set(displays)) != len(rows)
                or len({raw for raw, _ in rows}) != len(rows)):
            raise ValueError(f"Unaligned lair name pool: {name}/{pool}")
        yield [(raw, zh, weight) for (raw, weight), zh in zip(rows, displays)]


def terrain_names(stock_data, merged):
    stock = ET.parse(stock_data / "Worlds.xml").find("./world[@Name='JoppaWorld']")
    reviewed = ET.parse(merged / "mod-data/Worlds.xml").find("./world[@Name='JoppaWorld']")
    terrain = ET.parse(stock_data / "ObjectBlueprints/WorldTerrain.xml")
    lair_terrain = {row.attrib["Name"] for row in terrain.findall("object")
                    if row.find("tag[@Name='LairOwnerTable']") is not None}
    names = {"desert canyon": "沙漠峡谷", "sky above desert canyon": "沙漠峡谷上空",
             "salt river": "盐河", "sky above a salt river": "盐河上空"}
    for cell in stock.findall("cell"):
        if not lair_terrain.intersection(cell.get("ApplyTo", "").split(",")):
            continue
        localized = reviewed.find(f"./cell[@Name='{cell.attrib['Name']}']")
        if localized is None:
            continue
        zones = {(z.get("Level"), z.get("x"), z.get("y")): z.get("Name") for z in localized.findall("zone")}
        for zone in cell.findall("zone"):
            source = zone.get("Name")
            display = zones.get((zone.get("Level"), zone.get("x"), zone.get("y")))
            if source and display and any("\u3400" <= c <= "\u9fff" for c in display):
                names.setdefault(source.lower(), display)
    return names


def build_lair_name_pools(stock_data, merged):
    root = ET.parse(stock_data / "Naming.xml").getroot()
    styles = [
        style for style in root.iter("namestyle")
        if any(not (scope.get("Type") or scope.get("Special")) for scope in style.findall("scopes/scope"))
        and any(style.find(pool) is not None for pool in POOLS)
    ]
    names = {style.attrib["Name"] for style in styles}
    if not (REVIEWED.keys() | MEANINGS.keys() | SYLLABLES.keys()) <= names:
        raise ValueError("A reviewed lair name style is missing from the stock data.")
    lines = [
        "namespace HallelujahJeff.QudZhWorkshopProbe", "{",
        "    using System;", "    using System.Collections.Generic;", "",
        "    internal static class LairNamePools", "    {",
        "        internal static readonly Dictionary<string, LairNamePool> Styles = new()", "        {",
    ]

    def string(value):
        return json.dumps(value, ensure_ascii=False)

    for style in styles:
        lines.append(f"            [{string(style.attrib['Name'])}] = new(")
        pools = list(translated_pools(style))
        for index, pool in enumerate(pools):
            lines.append("                new (string, string, int)[]")
            lines.append("                {")
            lines.extend(f"                    ({string(raw)}, {string(zh)}, {weight})," for raw, zh, weight in pool)
            lines.append("                })," if index == len(pools) - 1 else "                },")
    lines.extend(("        };", "",
                  "        internal static readonly Dictionary<string, string> Terrain = new(StringComparer.OrdinalIgnoreCase)",
                  "        {"))
    lines.extend(f"            [{string(source)}] = {string(display)}," for source, display in sorted(terrain_names(stock_data, merged).items()))
    lines.extend(("        };", "    }", "}", ""))
    return "\n".join(lines).encode("utf-8")
