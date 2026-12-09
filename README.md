# 卡德洞窟简体中文化
<img width="2172" height="724" alt="image" src="https://github.com/user-attachments/assets/413edd6b-f878-4873-8592-5d4f35c5cb34" />

> **这是 Diaspora DLC（游戏 2.0.213）适配版，测试中。**
> 原作者 Ehekatl 的汉化目前只适用于 `lang-experimental` 测试分支（2.0.212）。本分支 `diaspora-port` 把它移植到了 `diaspora` 测试分支（2.0.213），并补译了 213 新增的文本和 Diaspora DLC 的角色创建内容。适配进展和原作者的讨论见 [hallelujahjeff/qud-zh-workshop#11](https://github.com/hallelujahjeff/qud-zh-workshop/issues/11)。
> 这个版本没有上传创意工坊，需要手动安装，步骤见下文。还在 2.0.212 上玩的话，请直接订阅创意工坊版。

## 手动安装（Diaspora 适配版）

### 1. 把游戏切换到 diaspora 测试分支
Steam 库里右键《Caves of Qud》→「属性」→「测试版」，选择 `diaspora`，等游戏更新完成。

### 2. 下载汉化包
打开本仓库的 [Releases 页面](https://github.com/willxudallas/qud-zh-workshop/releases)，在最新版本下方的「Assets」里下载 `qud-zh-diaspora-版本号.zip`。

不要点绿色的「Code」→「Download ZIP」：那样下载的是整个仓库的源文件，而且默认是 2.0.212 版的 `main` 分支。

### 3. 复制到游戏的 Mods 文件夹
解压下载的 zip，里面只有一个 `Coq_zh_Ehekatl` 文件夹，把它整个复制到游戏的 Mods 文件夹。复制后，`Coq_zh_Ehekatl` 文件夹里应该能直接看到 `manifest.json`。

Mods 文件夹的位置（没有的话自己新建一个名叫 `Mods` 的文件夹）：

| 系统 | 位置 |
| --- | --- |
| Windows | `%USERPROFILE%\AppData\LocalLow\Freehold Games\CavesOfQud\Mods` |
| macOS | `~/Library/Application Support/Freehold Games/CavesOfQud/Mods` |
| Linux | `~/.config/unity3d/Freehold Games/CavesOfQud/Mods` |

Windows 上可以按 `Win + R`，粘贴上表里的路径后回车直接打开。`AppData` 是隐藏文件夹，在资源管理器里一层层点进去时看不到，这时可以直接把路径粘贴到地址栏。macOS 和 Linux 的路径是按 Unity 的默认存档位置推算的，作者没有实际验证过。

### 4. 关掉创意工坊版，启用本模组
- 如果订阅过创意工坊的「卡德洞窟简体中文化」，请先在 Steam 创意工坊**取消订阅**，或在游戏的模组列表里**停用**它。两者是同一个模组 ID，同时启用会互相冲突。
- 启动游戏，在主菜单进入「Mods」（模组），启用「卡德洞窟简体中文化（Diaspora 适配版）」。本模组包含脚本，如果游戏询问是否允许运行脚本，请选择允许。
- 在游戏设置里把语言改成中文，然后重启游戏。

### 更新
下载新版后，先删掉 Mods 文件夹里旧的 `Coq_zh_Ehekatl`，再复制新的进去。不要直接覆盖，否则旧版删掉的文件会残留下来。

### 已知情况
- 只在装了 Diaspora DLC 的情况下测试过。没有购买 DLC 时的表现还没测试。
- 测试分支更新很频繁。游戏更新后如果出现大量英文或报错，请到 Issues 反馈，附上游戏版本号。

---

以下是原项目的说明。

## 原项目说明：只适用于本地化实验分支 lang-experimental，请将游戏版本切换到该分支。

## 安装方式
<img width="1044" height="662" alt="image" src="https://github.com/user-attachments/assets/68c69271-7a82-418c-a4ad-f26246fc16fd" />
创意工坊订阅：https://steamcommunity.com/sharedfiles/filedetails/?id=3846884052

仓库中的 [Mods/Coq_zh_Ehekatl](Mods/Coq_zh_Ehekatl/) 是可直接复制到用户 `Mods` 文件夹测试的完整模组。发布步骤见 [AGENTS.md](AGENTS.md)。

## 覆盖范围
目标是覆盖掉所有游戏内除随机生成文本的书籍以外全部文案，目前在我可见范围内已经全部覆盖。但我本人实际上还没怎么玩这个游戏（因为没汉化），所以并没有很深入的测试。希望大家可以帮忙多测试多反馈，如有漏译错译，请提Issue，或者加qq群：806934700，我会在里面接收反馈。

## 技术细节
在本地化实验分支中，作者使用一种模板的方式去替换游戏中的硬编码文案。

以「获得变异」的提示为例。如果以硬编码形式输出，那么可能是这样：

`string message = "You gain " + mutationEntry.GetDisplayName() + "!";`

这种文本是很难直接汉化的，所以作者采用了一种模板字符串+参数的方式：
```C#
message = Strings._T("QudL10n.Example.MutationGain","You gain =mutation.name=!")
    .SetArgument("mutation", mutationEntry)
    .ToString();
```

其中 QudL10n.Example.MutationGain 是这条模板的ID，而"You gain =mutation.name=!"是这条模板的正文，=mutation.name=是这个模板对应的参数。这样就成功把原本的一条硬编码，转换成一条可以由ID去索引的文本数据，它也具备了可被本地化条件。


`"You gain =mutation.name=!"` 的翻译就可以写为 `"你获得了=mutation.name=！"`


借由这种方式，我们只需要按照中文的语法习惯去拼写中文版本的模板即可。
但是，作者并未将分支内全部硬编码都转换为模板形式，所以我们需要先收集所有未转换的硬编码，用Harmony补丁全部替换成模板形式，再进行汉化。本补丁干的也是这些事情，我使用6.2Sol狠狠肘击了游戏的dll。

作者的本地化经验分享（熟肉）：
https://www.bilibili.com/video/BV1PPJd62Exk

## 示例截图
<img width="2560" height="1369" alt="202611~1" src="https://github.com/user-attachments/assets/6ee2064e-5641-410d-8a0a-d889fdf7787e" />

<img width="2560" height="1369" alt="202611~2" src="https://github.com/user-attachments/assets/7e003a6f-c1d9-421d-94ec-ca1544c97761" />

<img width="2560" height="1369" alt="202611~3" src="https://github.com/user-attachments/assets/a39eb1e5-6d0e-4dad-862f-5ed9fea8c1f3" />

<img width="2560" height="1369" alt="202611~4" src="https://github.com/user-attachments/assets/a41fade9-694d-4eb2-bf7f-0a2b565fd4ec" />

<img width="2560" height="1369" alt="20EFDE~1" src="https://github.com/user-attachments/assets/04c8108f-e6b0-43ae-9007-6703768f0dea" />
