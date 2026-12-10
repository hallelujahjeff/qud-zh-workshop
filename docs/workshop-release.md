# 《卡德洞窟》简体中文汉化工坊发布

发布顺序见 [AGENTS.md](../AGENTS.md)。仓库中的 [`Mods/Coq_zh_Ehekatl/`](../Mods/Coq_zh_Ehekatl/) 是完整的待发布模组，包含 `manifest.json`、补丁、中文资源、预览图和指向现有工坊条目的 `workshop.json`。旧版发布包可在 Git 历史中查看。

## 在 GitHub Actions 打包

推送到 `main` 或 `Diaspora` 后，Actions 会为本次推送的最新提交打包。`main` 的运行在 [Package Qud mod](https://github.com/hallelujahjeff/qud-zh-workshop/actions/workflows/package-mod.yml)，`Diaspora` 的运行在 [Package Qud mod (Diaspora)](https://github.com/hallelujahjeff/qud-zh-workshop/actions/workflows/package-diaspora.yml)。ZIP 在各次运行的 **Artifacts** 下下载。

打开 [Package Qud mod](https://github.com/hallelujahjeff/qud-zh-workshop/actions/workflows/package-mod.yml)，点击 **Run workflow**。在 **Use workflow from** 保持 `main`，在 **Mod source branch** 选择 `main` 或 `Diaspora`。运行成功后，在该次运行的 **Artifacts** 下载 `Coq_zh_Ehekatl-分支名-v版本号-提交号.zip`。解压后可将 `Coq_zh_Ehekatl` 文件夹放进游戏的用户 `Mods` 目录进行本地测试。

## 记录已发布版本

打包脚本按分支读取已有发布 Tag。它在最高版本的最后一段加 1，并把版本写进 ZIP 内的 `manifest.json`。首次没有该分支的发布 Tag 时，直接使用仓库模板的版本。多次打包可以生成同一个候选版本，ZIP 文件名里的提交号用于区分内容。

确认发布并核验下载后，从该包对应的 Actions 运行摘要复制 **Source commit** 和 **Tag after release**，在仓库执行 `git tag -a <Tag> <源提交> -m "Release <版本>"`，再用 `git push origin refs/tags/<Tag>` 推送。两个分支的 Tag 格式见 [AGENTS.md](../AGENTS.md)。

## 本地测试

先备份用户目录中的同名模组，再将候选 ZIP 解压，把整个 `Coq_zh_Ehekatl/` 复制到用户目录的 `Mods` 文件夹。核对 `manifest.json` 的模组 ID 和版本，以及 `workshop.json` 中的工坊 ID。关闭游戏后替换文件，启动目标游戏版本并启用本模组，在游戏内验证改动。

## 上传现有工坊条目

从已登录的 Steam 客户端启动游戏，在标题主菜单按 `M`，或打开「模组工具包／Modding Toolkit」，选择「创意工坊上传器／Workshop Uploader」。选中本地汉化模组，确认它指向现有条目，再填写更新说明并上传。更新现有条目时不要创建新的工坊 ID。上传后在 Steam 页面核对版本、预览图和可见性。[Freehold Games 上传指南](https://freehold.atlassian.net/wiki/spaces/CQP/pages/25362434/) · [Steamworks 内容目录说明](https://partner.steamgames.com/doc/api/ISteamUGC#SetItemContent)

订阅并下载刚上传的版本，比较下发文件与仓库中的待发布模组。游戏内验收完成后，再按需要调整工坊可见性。GitHub 提交和工坊上传是两个独立动作。

## 译文授权

模组中的中文数据沿用了 Sebastian Wei 与大肥鱼的工坊译文和审校结果。发布时应遵守原作者的许可要求；原条目列有作者信息，但未注明允许独立转载的许可。[原译文条目](https://steamcommunity.com/sharedfiles/filedetails/?id=3826962344) · [Steam 用户协议第 6 节](https://store.steampowered.com/subscriber_agreement/#6)
