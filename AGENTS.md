# 工坊模组发布流程

本仓库的发布对象是 [`Mods/Coq_zh_Ehekatl/`](Mods/Coq_zh_Ehekatl/)：完整、可直接安装的待发布模组。将此文件夹复制到用户目录的 `Mods` 文件夹即可测试。目录中的 `workshop.json` 记录现有 Steam 工坊条目 ID；上传仍需使用有权限的 Steam 账号。`archive/` 保留历史研究资料；旧版 `mod/` 源码、`release/` 快照和 `tests/` 离线测试可从 Git 历史查看。

## 翻译术语

翻译时以 [术语表](archive/术语表.csv) 和[专有名词表](archive/专有名词表.xml)的定译为准。新增或修订术语时同步更新 `main` 与 `Diaspora` 的术语表和专有名词表，并核对各自的游戏内显示文案。保留旧存档仍需使用的查表键。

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
