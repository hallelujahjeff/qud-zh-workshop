# 卡德洞窟简体中文 DLL 替换独立版

适用于 Windows 版 Caves of Qud 2.0.212.32。安装器校验游戏版本、基础资源和随包文件的指纹。可以在原版安装上使用，也可以给已安装相同归档 DLL 的环境补装独立资源。中文 XML 通过游戏原生的内置模组目录加载。

解压 ZIP，关闭游戏。在解压目录里用 Python 3.9 或更新版本执行：

```powershell
python install_dll.py status "E:\SteamLibrary\steamapps\common\Caves of Qud"
python install_dll.py install "E:\SteamLibrary\steamapps\common\Caves of Qud"
```

使用这一版时关闭外部简中语言包和本项目的 Harmony 预览，再在游戏内选择简体中文并重启。新档可核对任务、日志和地名。Steam 分支更新后需重新匹配游戏版本。

回滚也在游戏关闭后进行：

```powershell
python install_dll.py rollback "E:\SteamLibrary\steamapps\common\Caves of Qud"
```

独立版备份在游戏目录的 `.qud-zh-dll-standalone-backup`。回滚恢复安装独立版之前的环境，已有归档 DLL 的历史回滚路径可继续使用。随包数据源包含 Sebastian Wei 的简体中文语言资源及本项目的审校、模板和字符串。[原语言包来源](https://steamcommunity.com/sharedfiles/filedetails/?id=3826962344)
