"""Generate display-only translations for the stock color picker."""

import json
from xml.etree import ElementTree as ET


PICKER_NAMES = """
black|黑色
dark blue|深蓝色
blue|蓝色
cyan|青色
dark cyan|深青色
dark green|深绿色
green|绿色
dark red|深红色
red|红色
dark magenta|深品红色
magenta|品红色
gold|金色
brown|棕色
white|白色
gray|灰色
dark orange|深橙色
orange|橙色
yellow|黄色
azure|蔚蓝色
crimson|绯红色
scarlet|猩红色
purple|紫色
teal|蓝绿色
dark gray|深灰色
amorous|缱绻
arctic camouflage|极地迷彩
astral|星界
auroral|极光
bee|蜂纹
bio|生物
blaze|炽焰
brain brine|脑卤
camouflage|迷彩
cloning|克隆
cloudy|云朵
crochide|鳄皮
cryogenic|低温
crysteel|晶钢
crystalline|晶质
dark fiery|暗火
defoliant|落叶剂
desert camouflage|沙漠迷彩
displacer|位移
dreamsmoke|梦烟
engraved|镌刻
Eater|噬世者
electrical|电光
entropic|熵能
feathered|羽饰
fiery|烈焰
filthy|污秽
forest|森林
freezing|霜冻
fungicide|杀真菌剂
gaslight|煤气灯
ghostly|幽灵
glittering|闪耀
glotrot|腐舌症
graffitied|涂鸦
hologram|全息
horned|角饰
hypertractor|超牵引器
hypervelocity|超高速
icy|冰晶
illuminated|照明
implanted|植入
ironshank|铁胫症
Issachari|伊萨卡里
lacquered|漆饰
lah|拉赫
lanterned|提灯
leafy|叶纹
leopard|豹纹
love|爱意
kaleidoslug|万花蛞蝓
metamorphic|变质
mirrorshades|镜面墨镜
jungle|丛林
lovesickness|相思
mercurial|水银
moon|月色
Nano-Neuro|纳米神经
nanotech|纳米科技
nervous|神经
neutronic|中子
nectar|花蜜
ninefold|九重
normal|常态
normalish|近似常态
opalescent|欧泊光
overloaded|过载
painted|彩绘
paisley|佩斯利纹
palladium mesh|钯网
patchwork|拼布
pearly|珍珠
peridot|橄榄石
phase-harmonic|相位谐波
plaid|格纹
plasma|等离子
plastifer|塑铁
polarized|偏振
prismatic|棱镜
psionic|灵能
psychalflesh|灵质肉体
radiant|辉光
rainbow|彩虹
refractive|折射
resonance|共振
rocket|火箭
rubbergum|橡胶蜜
rusty|铁锈
scaled|鳞纹
snakeskin|蛇皮
shade|阴影
soul|灵魂
shimmering|微光
sickly|病态
silvery|银光
skulk|潜行
snail-encrusted|蜗牛覆层
sparkling|闪烁
spaser|表面等离激光
spiked|尖刺
spring-turret|弹簧炮塔
sphynx|斯芬克斯
starry|星光
structural|结构
sun|日光
sunslag|日渣
sunset|落日
syphon|虹吸
tarnished|暗蚀
tartan|苏格兰格纹
telemetric|遥测
thermo|热能
transkinetic|跨动能
turbow|涡轮弓
ubernostrum|超效药剂
urban camouflage|城市迷彩
VISAGE|视像仪
watery|水光
zetachrome|泽塔铬
agolgot|阿戈尔戈特
bethsaida|拜塞斯达
rermadon|雷尔玛顿
shugruith|舒格鲁伊斯
qas|卡斯
qon|孔
"""


def build_item_naming_colors(stock_data):
    rows = [tuple(line.split("|")) for line in PICKER_NAMES.strip().splitlines()]
    names = dict(rows)
    root = ET.parse(stock_data / "Colors.xml")
    expected = {row.get("DisplayName") or row.attrib["Name"]
                for row in root.iter() if row.tag in {"solidcolor", "shader"}
                and row.get("ShowInPicker") == "true"}
    if missing := expected - names.keys():
        raise ValueError(f"Untranslated stock color picker labels: {sorted(missing)}")
    if len(rows) != len(names):
        raise ValueError("Duplicate stock color translations.")

    def text(value):
        return json.dumps(value, ensure_ascii=False)

    return "\n".join((
        "namespace HallelujahJeff.QudZhWorkshopProbe",
        "{", "    using System.Collections.Generic;", "",
        "    internal static class ItemNamingColors", "    {",
        "        internal static readonly Dictionary<string, string> Labels = new()", "        {",
        *(f"            [{text(source)}] = {text(display)}," for source, display in rows),
        "        };", "    }", "}", "",
    )).encode("utf-8")
