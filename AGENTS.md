# 工坊模组发布流程

本仓库的发布对象是 [`Mods/Coq_zh_Ehekatl/`](Mods/Coq_zh_Ehekatl/)：完整、可直接安装的待发布模组。将此文件夹复制到用户目录的 `Mods` 文件夹即可测试。目录中的 `workshop.json` 记录现有 Steam 工坊条目 ID；上传仍需使用有权限的 Steam 账号。`archive/` 保留历史研究资料；旧版 `mod/` 源码、`release/` 快照和 `tests/` 离线测试可从 Git 历史查看。

## 翻译术语

翻译时以 [术语表](archive/术语表.csv)的定译为准。新增或修订术语时同步更新 `main` 与 `Diaspora` 的术语表，并核对各自的游戏内显示文案。保留旧存档仍需使用的查表键。

## 打包与版本

- 日常开发、PR 和出包无需手动维护 `manifest.json`、`workshop.json` 等打包所需的元数据。打包脚本从目标提交取这些文件，在 ZIP 中写入 `manifest.json` 的版本，并随包携带 `workshop.json`。仓库中的文件作为模板保留。
- 跟版时在对应分支更新 [Steam 构建记录](.github/steam-build.json)，填写已验证的游戏版本和 Steam App 333640 的 Build ID。打包、发布均使用候选包源提交的记录。不要用工坊 ID、depot manifest ID 或发布当天的最新构建代替。
- 发布工作流确认 Steam 上传成功后，自动在候选包的源提交创建 `<分支>-v<补丁版本>-build<Steam Build ID>`，分支名区分大小写。打包时按分支比较新旧 Tag 中的补丁版本，兼容 `main` 的 `v<版本>` 和 `Diaspora` 的 `diaspora-v<版本>`。取最高版本的末段加 1，没有发布记录时使用模板版本。

以后处理 PR 和发布时，按以下顺序进行：

1. **PR 审查。** 阅读改动、确认它针对当前工坊版本仍然适用，指出需要修复的缺陷。此时不要先在 GitHub 合并 PR。
2. **克隆或更新本地 Git 仓库，并在本地合入 PR。** 在本地测试分支上合入 PR，确认改动已进入 `Mods/Coq_zh_Ehekatl/`。如果 PR 只修改了历史源码路径，先把修复落实到这个完整模组目录，避免合并后发布包没有变化。
3. **将本地合入后的完整模组复制到用户 Mods 文件夹。** 先备份原有副本，再将仓库的 `Mods/Coq_zh_Ehekatl/` 连同 `workshop.json` 一起复制过去，核对模组 ID、工坊 ID 和文件清单。不要让同 ID 的多个本地副本同时加载。
4. **游戏内测试。** 在目标游戏分支启用该本地模组，复现原问题并验证修复，同时检查相关回归场景。测试未通过就继续修改并重测，不进入发布步骤。
5. **合并 PR、下载候选包。** 将经测试的改动合并到 GitHub，在 Actions 下载对应提交的 ZIP。版本由打包脚本计算。安装和核验该 ZIP 后再上传。
6. **上传 Steam、核对版本。** 在 `main` 手动运行 [Publish Qud mod to Steam Workshop](https://github.com/hallelujahjeff/qud-zh-workshop/actions/workflows/publish-workshop.yml)，选择模组分支，粘贴已验收的打包运行链接或数字 Run ID，或勾选使用该分支最近一次成功的打包。填写更新说明后手动发布。`main` 更新 `3846884052`，`Diaspora` 更新 `3853729580`。检查自动创建的 Tag 和 Steam 下发文件。若仅 `tag` 作业失败，修复原因后只重跑失败作业，避免重复上传。

不要把 GitHub PR 合并、Git 版本标记或源文件改动当作 Steam 已更新的证据。只有工坊上传完成并核对下发文件后，才视为该版本已发布。

## Diaspora 跟版流程

1. **记录新旧构建。** 从 Steam 的 `steamapps/appmanifest_333640.acf` 读取 `BetaKey` 和 `buildid`，从游戏日志核对游戏版本，计算两版 `CoQ_Data/Managed/Assembly-CSharp.dll` 的 SHA-1。后续同时记录测试的模组提交或发布 Tag 以及验收状态。
2. **先恢复 Harmony 挂钩。** 在仓库根目录运行 `dotnet run --project tools/GameMethodTable -- check Mods/Coq_zh_Ehekatl "<新版本 Assembly-CSharp.dll>"`，查找签名缺失或歧义。按方法签名对齐新旧 DLL，比较归一化 IL，再检查有变化的补丁目标，包括按名称直接挂钩的目标。方法 token 整体移动时，保留模组已有的方法代号。对脱钩处优先复用上游已提供的本地化入口，其余按签名和可唯一匹配的指令修复。编译通过后，在隔离存档中核对最终注入的指令、`PatchHealth.Rejected` 及关键场景的实际输出。
3. **复查新增文案。** 查看 IL Diff 中新增或改走其他路径的玩家可见字符串和模板参数。忽略 XML 的生成版本注释，按 `Context + ID` 比对新旧 `Base/ExampleLanguage/Strings.example.xml`，再检查 Diaspora DLC 的显示字段（如种族 `extrainfo`）。同步正文、改名的键和变化的占位符。继续支持上一构建时，保留它仍使用的键。
4. **验收后按现有流程出包。** 在目标构建启用候选模组，核对新版键的加载与渲染、相关战斗日志和选角界面。把游戏构建、模组提交或 Tag、验证结果记在下表，再按上面的工坊发布流程处理。

### 当前适配基线

Steam 游戏 App ID 为 `333640`。Diaspora 汉化的工坊条目 ID 为 `3853729580`，发布配置见 [workshop.json](Mods/Coq_zh_Ehekatl/workshop.json)。

| 用途 | Steam 分支 | 游戏版本 | Steam Build ID | Assembly-CSharp.dll SHA-1 | 模组与验收状态 |
| --- | --- | --- | --- | --- | --- |
| 当前本地候选 | `diaspora`（Windows） | `2.0.213.26` | `27485304` | `de363c9fed02a4c97f435793e5ebeffe09ca4493` | 基于 `1f9f883` 的 `0.263.9` 候选。游戏 Roslyn 编译通过，离线核对 1,417 个 Harmony 目标、168 条新译文和 130 条种系及类别说明。合入棱镜名称修复前已通过本地启动与日志检查，旧版 ChargenDescription 属性有 12 条警告。未验收交互场景，发布状态以工坊下发包和 Tag 为准。 |
| 工坊版及本轮 Diff 基线 | `diaspora`（Windows） | `2.0.213.23` | `27354372` | `f30570b56d83c57b810cc6dd7bb8de8bda2ac819` | 下发版 `0.263.8` 对应 [Diaspora-v0.263.8-build27354372](https://github.com/hallelujahjeff/qud-zh-workshop/tree/Diaspora-v0.263.8-build27354372)（`9c485a0`）。 |
| 历史基线 | `diaspora`（Windows） | `2.0.213.22` | `27337507` | `cd9b7e4a5a46c0226681920981199edb6918e6b5` | 工坊 `0.263.5`，对应 [Diaspora-v0.263.5-build27337507](https://github.com/hallelujahjeff/qud-zh-workshop/tree/Diaspora-v0.263.5-build27337507)（`2e5dcbf`）。含属性初始化与 [#14 扫描标签](https://github.com/hallelujahjeff/qud-zh-workshop/issues/14) 修复，不补偿旧存档的历史属性。 |
| 历史基线 | `diaspora`（Windows） | `2.0.213.20` | `27305482` | `e17dc3f744a1e334f611fdafb3250356a3212bfb` | 工坊 `0.263.4`，对应 [diaspora-v0.263.4](https://github.com/hallelujahjeff/qud-zh-workshop/tree/diaspora-v0.263.4)（`ef14b41`）。本轮候选在此构建离线核对了 1,462 个 Harmony 目标。 |
| 历史基线 | `diaspora`（Windows） | `2.0.213.19` | `27268110` | `721297cd8365cb6668cbf841c5684e26c837a6e7` | 升至 2.0.213.20 前的对照版本。 |

2.0.213.26 的 Windows 本体清单为 `5608597389538514751`，Diaspora DLC 清单为 `4622112698403274413`。新版声望、坐下和起身、捐书及多项变异消息改用原生模板。重定位自动探索闭包、愿望提示和遗物命名，按新版运行时指纹验证 `MissileHit` 的 62 处命中消息及暴击提示。离线探针无补丁类加载失败，`PatchHealth.Rejected` 为 0。固定与数字提示表保留旧版已有的两个威胁提示和一个日志条目的分流记录。实机重点检查六个新预设、变异蜘蛛的三种毒液和蛛网移速、装备方案、巴拉瑟姆交付凿子、派系晋升、远程命中与旧档加载。

2.0.213.23 的 `Hydration.Hydrate()` 改为返回布尔值。现有挂钩按方法名与文本定位，喝水、浇水及脱水提示的注入已离线核对。实机验收重点为变异熊选角说明、自动饮水、两栖角色浇水和脱水提示。

2.0.213.22 的移动方式和失窃案嫌疑人姓名已使用原生翻译，两个旧挂钩只在旧版启用。游戏内验收重点包括角色创建、交易修理与充能、失窃案指控与结案、制造日志与伤害来源、进食提示、跳井与坠落，以及元素伤害概率。2.0.213.19 至 2.0.213.20 的历史差异见 [Issue #15](https://github.com/hallelujahjeff/qud-zh-workshop/issues/15)。
