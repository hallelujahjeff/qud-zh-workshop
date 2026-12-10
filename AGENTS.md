# 工坊模组发布流程

本仓库的发布对象是 [`Mods/Coq_zh_Ehekatl/`](Mods/Coq_zh_Ehekatl/)：完整、可直接安装的待发布模组。将此文件夹复制到用户目录的 `Mods` 文件夹即可测试。目录中的 `workshop.json` 记录现有 Steam 工坊条目 ID；上传仍需使用有权限的 Steam 账号。`archive/` 保留历史研究资料；旧版 `mod/` 源码、`release/` 快照和 `tests/` 离线测试可从 Git 历史查看。

## 打包与版本

- 日常开发、PR 和出包无需手动维护 `manifest.json`、`workshop.json` 等打包所需的元数据。打包脚本从目标提交取这些文件，在 ZIP 中写入 `manifest.json` 的版本，并随包携带 `workshop.json`。仓库中的文件作为模板保留。
- 已发布的包用 Git Tags 追踪。每个 Tag 指向该包的源提交，`main` 使用 `v<版本>`，`Diaspora` 使用 `diaspora-v<版本>`。打包脚本从该分支命名空间中取版本号最高的发布 Tag，将最后一段加 1。首次没有对应 Tag 时，使用该分支模板里的初始版本。
- 自动或手动打包生成候选 ZIP。实际发布并核验后，用 Actions 运行摘要给出的 Tag 名和完整源提交打 Tag，随后推送该 Tag。发布下一个包时，以新 Tag 为基线重新打包。

以后处理 PR 和发布时，按以下顺序进行：

1. **PR 审查。** 阅读改动、确认它针对当前工坊版本仍然适用，指出需要修复的缺陷。此时不要先在 GitHub 合并 PR。
2. **克隆或更新本地 Git 仓库，并在本地合入 PR。** 在本地测试分支上合入 PR，确认改动已进入 `Mods/Coq_zh_Ehekatl/`。如果 PR 只修改了历史源码路径，先把修复落实到这个完整模组目录，避免合并后发布包没有变化。
3. **将本地合入后的完整模组复制到用户 Mods 文件夹。** 先备份原有副本，再将仓库的 `Mods/Coq_zh_Ehekatl/` 连同 `workshop.json` 一起复制过去，核对模组 ID、工坊 ID 和文件清单。不要让同 ID 的多个本地副本同时加载。
4. **游戏内测试。** 在目标游戏分支启用该本地模组，复现原问题并验证修复，同时检查相关回归场景。测试未通过就继续修改并重测，不进入发布步骤。
5. **合并 PR、下载候选包。** 将经测试的改动合并到 GitHub，在 Actions 下载对应提交的 ZIP。版本由打包脚本计算。安装和核验该 ZIP 后再上传。
6. **上传 Steam、记录版本。** 在 `main` 手动运行 [Publish Qud mod to Steam Workshop](.github/workflows/publish-workshop.yml)，选择模组分支，输入已验收的打包运行 ID 和更新说明。`main` 更新 `3846884052`，`Diaspora` 更新 `3853729580`。上传后核对 Steam 下发文件与实际上传的包。核验完成后，按 Actions 摘要所列的源提交和版本建立并推送 Git Tag。

不要把 GitHub PR 合并、Git 版本标记或源文件改动当作 Steam 已更新的证据。只有工坊上传完成并核对下发文件后，才视为该版本已发布。
