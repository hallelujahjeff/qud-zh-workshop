# 卡德洞窟简体中文化
<img width="2172" height="724" alt="image" src="https://github.com/user-attachments/assets/413edd6b-f878-4873-8592-5d4f35c5cb34" />
只适用于本地化实验分支lang-experimental，请将游戏版本切换到该分支。

## 安装方式
<img width="1044" height="662" alt="image" src="https://github.com/user-attachments/assets/68c69271-7a82-418c-a4ad-f26246fc16fd" />
创意工坊订阅：https://steamcommunity.com/sharedfiles/filedetails/?id=3846884052

仓库中的 [Mods/Coq_zh_Ehekatl](Mods/Coq_zh_Ehekatl/) 是可直接复制到用户 `Mods` 文件夹测试的完整模组。发布步骤见 [AGENTS.md](AGENTS.md)。

### 通过 GitHub Actions 打包并手动安装

每次推送到 `Diaspora` 都会为本次推送的最新提交生成 ZIP。在 [Package Qud mod (Diaspora)](https://github.com/hallelujahjeff/qud-zh-workshop/actions/workflows/package-diaspora.yml) 打开对应的运行，从 **Artifacts** 下载。也可以手动打包。

1. 有仓库写入权限的协作者打开 [Package Qud mod](https://github.com/hallelujahjeff/qud-zh-workshop/actions/workflows/package-mod.yml)，点击 **Run workflow**。
2. 在 **Use workflow from** 保持 `main`，在 **Mod source branch** 选择 `Diaspora`，再点击 **Run workflow** 开始打包。两个下拉框分别指定工作流所在分支和要打包的模组分支。
3. 等运行成功后，打开该次运行，在页面底部的 **Artifacts** 下载 `Coq_zh_Ehekatl-Diaspora-v版本号-提交号.zip`。运行摘要列有模组版本和完整源提交。
4. 关闭游戏，将解压得到的 `Coq_zh_Ehekatl` 文件夹放进游戏的用户 `Mods` 目录。Windows 上的目录是 `%USERPROFILE%\AppData\LocalLow\Freehold Games\CavesOfQud\Mods`。启动对应游戏版本，在主菜单的「模组」里启用汉化，将语言切换为简体中文，然后重启游戏。

## 覆盖范围
目标是覆盖掉所有游戏内除随机生成文本的书籍以外全部文案，目前在我可见范围内已经全部覆盖。但我本人实际上还没怎么玩这个游戏（因为没汉化），所以并没有很深入的测试。希望大家可以帮忙多测试多反馈，如有漏译错译，请提Issue，或者加qq群：806934700，我会在里面接收反馈。

## 技术细节

模组每次加载时会将当前 Steam BuildID 和游戏程序集标识（MVID）与基准构建比较。检测到变化时会在 `Player.log` 写入 `[QudZh Diaspora]` 警告，汉化仍按原有规则加载。无法读取 Steam BuildID 时仍会检查程序集标识。基准构建见 [DiasporaBuildCheck.cs](Mods/Coq_zh_Ehekatl/DiasporaBuildCheck.cs)。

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
