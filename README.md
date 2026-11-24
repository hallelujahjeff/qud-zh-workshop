# 卡德洞窟简体中文工坊发布准备

适用验收版本为 Caves of Qud 2.0.212.32，Steam App ID 为 333640。本仓库提供装备栏技术样本、Harmony 本地预览和 DLL 替换版的分发说明。

## 本地打包

使用 Python 3.9 或更新版本，在仓库根目录运行：

```powershell
python package_workshop.py
```

输出目录为 `dist/QudZhWorkshopProbe`，同时生成 `dist/QudZhWorkshopProbe.zip`。用输出目录在隔离的游戏环境验收。ZIP 便于传递同一批文件。发布工具读取模组目录。

1. 使用原版 DLL 的 2.0.212.32 测试安装。将输出目录放到 `%USERPROFILE%\AppData\LocalLow\Freehold Games\CavesOfQud\Mods`。如设置过独立用户数据目录，使用该目录下的 `Mods`。
2. 启用已有的简体中文语言包，使 `zh` 可选。启用脚本模组和本样本，选择简体中文，退出游戏后重启。
3. 打开装备界面，选择没有可用物品的装备槽，预期弹出「没有可用于这个栏位的物品。」。切换英语并重启，重复同一操作，应显示原版英文。关闭样本后重启，可恢复原该路径的显示逻辑。
4. 在模组详情和 `build_log.txt` 核对编译和 Harmony 应用结果。样本只有这条提示，其他场景由正式工坊版验收。

已用原版 DLL 与本地 Unity Mono 验证了目标指令匹配、中文 XML 加载、英文原句和缺键回退。此样本仍待在游戏中启用并触发弹窗。

## Harmony 本地预览

将已经通过中文自动核验的 DLL 归档目录传给打包工具。中文 XML 和 ZIP 位于本地 `dist`，任务及对话译文来自所选归档。

```powershell
python package_workshop.py --quest-release "<已验证的 DLL 发布归档目录>"
python tests/verify_quest_preview.py --game "<游戏工作区>"
```

把 `dist/QudZhHarmonyPreview` 放入使用原版 DLL 的隔离环境并启用。用乔帕的新档接下水藤任务，检查标题、步骤名和说明。该预览还覆盖任务接取、失败、完成、步骤完成和 XP 提示。

完成红岩调查后找梅赫梅特，核对交谈正文和动作提示。贝拉与族群迁移相关的对话可用来确认姓名、称呼和单复数。自动探针用原版对话加载器核对了归档中的 121 个字段，完整新档仍需实测。

在上述打包命令加 `--fixed-audit "<右侧日志审计目录>/typed-calls.jsonl"` 可同时加入固定提示、射击中断和数值提示。游戏内使用同一个 C# 文件和同一份中文 XML。验证脚本会在 `local` 输出中英文调用点核验 CSV。

同一批次也包含区域标题、地图发现提示和砂砾门终端。再加 `--native-review "<NativeTemplateReview/2.0.212.32 目录>"` 可加入经过审计的地形组合名、山羊人聚落名、复合遗迹名和变异说明。目录需保留 `reviewed-data`、`installed-data.json`、`inventory-summary.json` 和 `render-audit/last-installed-audit.json`。构建器按审计指纹校验原语言包，提取变异差异，输出独立的 `Mutations.QudZh.zh.xml`。新档可在角色创建界面查看不稳定基因组的两段说明、预览不同等级的迅捷强化，并查看冰霜射线的部位描述。

弹道命中批次还覆盖穿透失败、暴击、未知来源和特殊射击提示。离线探针输出 `local/harmony-missile-zh.csv` 和 `local/harmony-missile-en.csv`。

变异选择批次复用同一组中文名称。最终联测时，在新档选择烈焰射线或冰霜射线，比较部位菜单、变异列表和角色摘要。游戏内触发变异选择时检查取消和部位不可用的提示。离线名称核验见 `local/harmony-variants-zh.csv` 和 `local/harmony-variants-en.csv`。

角色创建批次另生成 `EmbarkModules.QudZh.zh.xml`。最终联测时可查看每日挑战的日期、两个血统的预设构筑、乔帕及随机村庄的标题，以及自定义界面的性别和代词。离线记录见 `local/harmony-chargen-zh.csv` 和 `local/harmony-chargen-en.csv`。

能力和状态批次继续使用原有运行文件。联测时，可用拥有飞羽弹射或烈焰射线的新档对照能力栏、能力详情和冷却显示，并在有受创或应激效果时比较角色状态列表、详情及经典状态册。

经典能力管理器与原生状态模板批次增加 `EffectsDetails.QudZh.zh.xml`。最终联测时，可切换经典界面，检查能力管理器的快捷键、排序、冷却与禁用提示，再对照睡眠、魅惑和护盾状态详情。

原版能力描述批次增加 `ActivatedAbilities.QudZh.zh.xml`。最终联测时可查看碾压、盾击、冲刺和组装炮塔详情，并对照装备、属性或算力变化后显示的数值。离线记录见 `local/harmony-ability-templates-zh.csv` 和 `local/harmony-ability-templates-en.csv`。

能力提示批次覆盖获得能力、冷却与禁用、现代能力分类、快捷键提示、21 条能力警告和两处自我瞄准确认。最终联测时，用新档取得主动技能，检查弹窗及首次出现的快捷键教学。再尝试在冷却中使用能力、绑定系统菜单键、未持斧发动狂暴，或将吐息目标选为自身。离线核验见 `local/harmony-ability-lifecycle-zh.csv` 和 `local/harmony-ability-lifecycle-en.csv`。

能力开关与冷却批次补齐了开关日志、进食后单项能力恢复提示，以及意志力和装备影响冷却的说明。最终联测时切换单武器战斗，观察右侧日志，再查看不同意志力角色的能力详情，或在主动能力冷却时食用能结束冷却的食物。

动作叙述批次迁移了 53 个 `DidXToY` 调用点。最终联测可以检查神经棘刺、长剑突刺、冲锋穿过或受阻、盾击穿过异相目标，以及机器产出多件物品。中英文核验在 `local/harmony-didxtoy-zh.csv` 和 `local/harmony-didxtoy-en.csv`。

角色与设备叙述批次迁移了 114 个 `DidX` 调用点。新档联测可检查中毒与解毒、架势切换、受困、传送、弹丸发射和派系晋升。中英文离线输出在 `local/harmony-didx-zh.csv` 和 `local/harmony-didx-en.csv`。

显式角色和目标叙述批次另迁移了 77 个 `XDidY` 和 `XDidYToZ` 调用点，也补了散架与传送受阻提示。最终联测可检查替同伴灭火、俯冲或火箭跃击、布设定时雷、喷吐或观察吐息，以及试图传送进入真空区域。

双宾语叙述与脱离钳制批次补齐了本组其余 10 个调用点。中英文离线核验已与本组全部 258 个审计 LOC 对账。最终联测可对自己和同伴施用药剂、查看物品加工与容器交互日志，并观察玩家或可见生物脱离钳制。

原生参数模板的 515 个审计调用点已完成离线核对。最终联测可用单产物和多产物加工、液体采集与清洗、区域备注、远程瞄准和身体部位弹窗检查模板。完整预览打包时传入 `--native-review`，合并资源默认从工作区的 `outputs/qud-zh-merged-2.0.212.32` 读取，也可使用 `--merged-resources` 指定。离线验证命令见[实施方案](docs/harmony-implementation.md#原生参数模板)。

上游字符串表批次补充了开场、营火、豁免和历史纪事等文案。预览包内的历史词库由游戏原生模组加载器按中文语言加载。最终新档联测可核对乔帕与其他开场的日期、营火配料和苏丹纪事中的人物称呼。

移动确认和地图秘密批次补齐危险液体、向下坠落和部分地图地点名称。最终联测可尝试踏入危险液体、从高处向下移动，检查红色日志的方向提示与再次确认行为。发现一处羊民村落或羊民出没地后，可对照发现提示、日志地点页和区域标题。

列表与维度批次补齐多项列表、玻璃甲反伤、维度纪事及熵变派系理由。最终联测可让穿着玻璃甲的角色遭受可反弹伤害，检查右侧日志。找到超维装备后，对照物品说明与日志中的维度名。新档首次获得主动能力时，可核对已绑定和未绑定快捷键两种教学提示。

随机菜谱与历史专名批次补齐了菜谱译名和苏丹世次。最终联测可保存含液体或固体食材的菜谱，在烹饪菜单查看名称和图标，再手动改名及恢复默认名。新档发现苏丹纪事或村史后，可对照右侧提示与现代、经典日志的标题。

历史词库批次补齐了进食弹窗以及加冕、退位、风俗和婚礼等纪事中的短句。最终联测可在营火分别吃预设餐、随手烹饪的餐和按菜谱制作的餐，并在雕刻与墓志中核对锻造、失物和奇异天象的称呼。

生成地名批次补齐了养猪场、星苹果园和复合地区名称中的专名。最终联测可发现一处农场，对照地图、地点日志与区域标题，再在纪事正文中核对苏丹名和婚礼中的配偶名。

## DLL 替换线

Windows 2.0.212.32 私有预发布包通过 GitHub Releases 分发。[安装、依赖和回滚](docs/dll-preview.md)

## 仓库内容

- [Harmony 与 DLL 双路线](docs/harmony-migration.md)
- [DLL 二进制变更与 Harmony 实施方案](docs/harmony-implementation.md)
- [发布流程与验收门槛](docs/workshop-release.md)
- [正式发布简介草稿](docs/steam-description.bbcode)
- [最小模组清单](mod/manifest.json)
- [打包工具](package_workshop.py)
