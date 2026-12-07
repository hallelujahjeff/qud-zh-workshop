# 卡德洞窟简体中文化 0.262.18

这是从本机 Steam 订阅目录 `steamapps/workshop/content/333640/3846884052` 核对并复制的工坊下发包，模组 ID 为 `hallelujahjeff_qud_zh_harmony_preview`。适用游戏版本和安装方式见 [仓库首页](../../README.md)。

`Coq_zh_Ehekatl/` 保留工坊实际下发的文件。`workshop.json` 只含 Steam 条目绑定和页面信息，不属于模组本体，故未收入仓库。相较于仓库的 0.262.9 发布包，本版更新了任务、地点、界面和基础中文资源，增加全屏分辨率兼容补丁、北示巴存档物品显示补丁及对应字符串资源。可选任务旧档修复脚本的源文件也已同步到 `mod/`。

`QuestDisplayPatch.cs` 和部分 XML 是打包流程生成的聚合文件。本目录保存已发布结果；当前 `tools/package_workshop.py` 仍以旧版源数据构建测试预览，不能直接重现此目录中的全部 0.262.18 改动。后续发布前需将聚合文件中的改动继续回迁到源数据和生成流程。
