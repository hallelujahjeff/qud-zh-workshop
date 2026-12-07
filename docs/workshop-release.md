# 《卡德洞窟》简体中文汉化工坊发布

## 当前待发布目录

仓库中的 [`Mods/Coq_zh_Ehekatl/`](../Mods/Coq_zh_Ehekatl/) 是完整的待发布模组。将它复制到用户目录的 `Mods` 文件夹，保留该用户目录原有的 `workshop.json`，即可在游戏中测试并通过上传器更新现有工坊条目。PR 审查、测试、合并和发布顺序以 [AGENTS.md](../AGENTS.md) 为准。

以下记录保留 0.262.9 的历史发布情况和游戏内上传器操作说明。

## 0.262.9 历史候选目录

[`Coq_zh_Ehekatl`](../release/0.262.9/Coq_zh_Ehekatl/) 是 0.262.9 的工坊上传目录，目标为 Steam 的 `lang-experimental` 分支中已核验的游戏版本 2.0.212.32。目录使用现有 Harmony 模组 ID `hallelujahjeff_qud_zh_harmony_preview`，包含已验证的任务配置和旧档恢复脚本，以及中文资源、发布清单、预览图及署名。游戏使用原版程序集，运行时无需订阅另一项工坊内容。

工坊上传器提交选中的本地模组文件夹。0.262.9 的更新说明放在该文件夹的上一级，工坊页面沿用现有条目文案。工作区保留原预览 ZIP 及原安装备份。[Freehold Games 上传指南](https://freehold.atlassian.net/wiki/spaces/CQP/pages/25362434/) · [Steamworks 内容目录说明](https://partner.steamgames.com/doc/api/ISteamUGC#SetItemContent)

| 上传器字段 | 填写内容 |
| --- | --- |
| 标题 | 沿用当前工坊条目标题 |
| 描述 | 沿用当前工坊条目描述 |
| 标签 | `Translation,Localization,Script` |
| 更新说明 | 粘贴 `steam-change-note.txt` |
| 预览图 | 选择工作区候选目录里的 `preview.png` |
| 可见性 | 第一次内容验收使用「私有」 |
| 必要物品 | 留空 |

## 0.262.9 历史发布准备流程

1. 明确本批验证通过的改动和发布基线，将 `manifest.json` 中的补丁版本加一。
2. 关闭游戏，把已验证的候选装入约定的待发布目录，保留上次的 `workshop.json`，核对实际安装的版本和文件。
3. 将同一版本的模组本体、源代码和更新说明推送到 GitHub。Steam 绑定文件留在本地。
4. 由发布者在游戏内上传器提交到现有工坊条目。

## 上传和验收

1. 确认合并译文的分发许可。随包的中文数据沿用了 Sebastian Wei 与大肥鱼的工坊译文和审校结果。原条目列出作者，但未注明允许独立转载的许可。可用 `permission-request.txt` 联系译者，编辑发布页和包内署名以反映其许可要求。私有内容上传同样适用 Steam 的权利要求。[原译文条目](https://steamcommunity.com/sharedfiles/filedetails/?id=3826962344) · [Steam 用户协议第 6 节](https://store.steampowered.com/subscriber_agreement/#6)
2. 在游戏关闭时，让本地 Mods 目录使用 `Coq_zh_Ehekatl` 候选文件夹。移动原有同 ID 副本到 Mods 目录之外，留存回滚。在 Steam 启动 2.0.212.32，启用脚本模组和本模组，选择简体中文并重启。先新建角色过完整世界生成，再核对主菜单、任务、逃跑日志、缺液体亵渎神龛以及英文回退。
3. 从已登录的 Steam 客户端启动 Windows 版游戏。在标题主菜单按 `M`，或点击右侧「模组工具包／Modding Toolkit」，再选择「创意工坊上传器／Workshop Uploader」。按上方模组 ID 选中本地副本。首次点 `Create Workshop Id for Mod...`，游戏会写入带真实 `WorkshopId` 的 `workshop.json`。按 Steam 提示，由账号持有人确认工坊协议。[Freehold Games 上传指南](https://freehold.atlassian.net/wiki/spaces/CQP/pages/25362434/) · [Steamworks 创意工坊指南](https://partner.steamgames.com/doc/features/workshop/implementation)
4. 粘贴标题、描述、标签和更新说明，选择「私有」。把工作区的预览图选作图片来源。2.0.212.32 上传器会复制它到已安装模组的 `preview.png`，因此文件选择器应选工作区的源图。保持隐藏文件上传关闭，点击 `Upload Content...`，在 Steam 页面核对预览、版本与可见性。
5. 用账号订阅刚上传的条目。Steam 下载完成后，将本地同 ID 副本移出 Mods，再启动游戏从下发版走一遍新档检查。确认后改为「公开」。后续更新使用原条目的 `workshop.json` 和 ID，递增模组版本并填写更新说明。
