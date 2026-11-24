# 卡德洞窟简体中文 DLL 替换测试版

Windows 版 Caves of Qud 2.0.212.32。请使用与现有验收环境分开的原版游戏目录测试，并先订阅和启用 [简体中文语言包 3826962344](https://steamcommunity.com/sharedfiles/filedetails/?id=3826962344)。安装器会按发行回执校验原版 DLL、基础资源和工坊输入文件。不同版本的 DLL 和语言包需要对应的发行包。

解压 ZIP，关闭游戏。在解压目录里用 Python 3.9 或更新版本执行：

```powershell
python install_dll.py status "E:\SteamLibrary\steamapps\common\Caves of Qud"
python install_dll.py install "E:\SteamLibrary\steamapps\common\Caves of Qud"
```

工坊文件不在同一 Steam 库时，给 `install` 加 `--workshop "<Steam 工坊条目 3826962344 的文件夹>"`。安装后在游戏中选择简体中文，重启，再用新档核对任务、日志和地名。Steam 分支更新后需重新匹配游戏版本。测试这个 DLL 版时请在模组管理器关闭本项目的 Harmony 预览。

回滚也在游戏关闭后进行：

```powershell
python install_dll.py rollback "E:\SteamLibrary\steamapps\common\Caves of Qud"
```

安装器备份本次覆盖前的文件，回滚时按哈希恢复。安装中断时可用同一 ZIP 的回滚命令恢复，再重新安装。若主会话先前已安装了这个版本，请沿用当时的回滚包。本 ZIP 采用现有项目的已核验 DLL 与运行数据，工坊语言包由 Steam 单独下发。
