# 遗迹 2 存档助手 · 简体中文寻路版

[下载 Windows x64 中文版](https://github.com/Johnnylov/RemnantSaveGuardian/releases/latest) · [查看上游项目](https://github.com/Razzmatazzz/RemnantSaveGuardian)

打开游戏存档，搜一件想要的装备，查看本局能走哪条路、到达后要做什么。工具保留存档备份和恢复功能。寻路页只读取存档，不会移动角色或重置世界。

## 2.0.4-preview.3.1 · 联机队员

加入别人的世界后，打开 **世界分析与寻路 → 找装备 · 看路线 → 联机队员**。搜最终奖励可先导航前置，或直接搜索某个任务道具。房主不用安装插件。右上角任务栏沿用 preview.3 的 F7 折叠和 F8 步骤提示。

物品金标、出口和路线取决于你客户端实际加载的数据。背包未同步时可手动选步骤。已完成离线模拟，真实双机联机仍需验证。升级时请复制全部五个脚本，见[安装和联机使用说明](MapLink/README.md)。下方历史发布包不包含队员模式。

## 2.0.4-preview.2.2 · 先找前置

点“找装备 · 看路线”，搜索最终奖励，选择“先导航到…”即可先找缺少的前置道具。管理器分开读取战役与冒险任务背包，收到拾取回报或存档确认后切换下一步。也可以在“前置道具”中单独搜索锁箱、钥匙、纹饰和部件。

这版整理了 69 个任务道具条目，给 117 个装备和奖励目标、10 个中间目标加上前置清单。游戏中只标记已加载的地面物品或下一扇门。已上交、需要对话或检查背包才能取得的物品，按界面说明操作。详见[安装与前置导航](MapLink/README.md)。

## 2.0.4-preview.2.1 热补丁

收到拾取回报后，物品立即移出“本局未收集”，等自动存档后再核对背包。新增“将熄余烬”的四步提示，共 32 组攻略。

地图会检查路线两端的高度。遇到可用的梯子，蓝标指示下一步，金标保留最终目标。路线中断或错层时显示“仅定位”。更新游戏插件后需要重启游戏，详见[热补丁安装说明](MapLink/README.md)。下面的预览版 2 下载链接为基础包。

## 2.0.4 预览版 2 · 小地图导航与解谜

[完整包（含管理器和 Mod）](https://github.com/Johnnylov/RemnantSaveGuardian/releases/download/2.0.4-preview.2/RemnantSaveGuardian-CN-2.0.4-preview.2-win-x64.zip) · [独立 Mod](https://github.com/Johnnylov/RemnantSaveGuardian/releases/download/2.0.4-preview.2/RSGMapLink-2.0.4-preview.2-win-x64.zip) · [安装、升级和卸载说明](https://github.com/Johnnylov/RemnantSaveGuardian/blob/2.0.4-preview.2/MapLink/README.md)

1. 完整解压后双击 `RemnantSaveGuardian.exe`。只想查攻略或管理存档时无需安装插件。
2. 首次安装游戏 Mod 前退出游戏。若没有其他加载器，将“游戏地图插件 → Win64”内的两个项目复制到游戏的 `Remnant2/Binaries/Win64`。已有其他 Mod 或从预览版 1 升级请先看安装说明。
3. 在“找装备 · 看路线”点“在游戏地图追踪”。右上角小地图和大地图同时支持追踪。金标指向下一扇门或地面物品，蓝线是已算出的路段。遇到跳跃、暗门和楼层，路线可能提前结束。拾取后会自动清除对应的物品追踪。
4. “解谜”收录 31 组攻略，带下水道保险箱记录器和蓝白火炬计算器。同步提示后，在游戏里按 F8 逐步查看。找不到本局位置时可以只同步步骤。

此版作为[独立预览版](https://github.com/Johnnylov/RemnantSaveGuardian/releases/tag/2.0.4-preview.2)发布。稳定版 2.0.3 不包含游戏联动。

## 第一次用

1. 在发布页下载 `RemnantSaveGuardian-CN-2.0.3-win-x64.zip`，把整个文件夹解压到可写目录。请保留同级的 `wwwroot` 和 `zh-Hans` 文件夹。
2. 运行 `RemnantSaveGuardian.exe`。发布包自带 .NET 10 桌面运行时。系统需安装 [Microsoft Edge WebView2 运行时](https://developer.microsoft.com/zh-cn/microsoft-edge/webview2/)，支持 Windows 10 1809 及更新的 64 位 Windows。
3. 在“世界分析与寻路”里选角色，然后在“找装备 · 看路线”里选战役或冒险。没有冒险存档时，冒险按钮会变灰。
4. 搜中文装备名、英文名或区域名。试试搜“星火霰弹枪”。若本局有秘密灯塔，先看入口和经过的区域，再看钥匙怎么用。若只显示图鉴，说明当前没有检测到对应事件。
5. 点路线下的图片放大。滚轮缩放，按住拖动，双击切换，按 Esc 关闭。“攻略图册”可直接翻阅 21 张本地图片，断网也能看。

找不到角色时，点“设置”选择包含 `profile.sav` 和 `save_0.sav` 等文件的文件夹。Steam 版通常在 `%USERPROFILE%\Saved Games\Remnant2\Steam\` 下的数字目录。已有旧版设置时，可切换到“中文（简体）”再打开世界分析页。

## 怎样判断这局能不能拿

| 界面提示 | 代表什么 |
| --- | --- |
| 本局地图 | 角色存档中识别出的区域。选择区域可查看相邻入口和顺路收集的装备。 |
| 本局未收集 | 该事件可能给出的物品在角色背包中没有检出。互斥结局、联机奖励和商人库存仍要在游戏里确认。 |
| 图鉴资料 | 可查获取条件，当前模式没有对应的事件记录。不要据此直接重置战役。 |
| 上次存档点 | 最近一次写入存档的位置。移动后需等待游戏保存才能更新。 |
| 主线、支线、过图 | 分别是主线入口、可识别的支线地宫入口和普通区域连接。图中示例副本会随重置变化。 |

路线按存档中的单向连接和到访过的传送点计算，优先减少换图次数。没有足够数据时只给出地点或攻略提示。区域里的岔路、钥匙、门锁和实际拾取状态仍以游戏为准。部分隐藏区域会预先写入存档。

**准备重置世界或还原存档前，请先做一份备份。** “存档备份”页的恢复操作会覆盖所选范围内的游戏进度。

## 覆盖范围

- 基于上游 2.0.2，保留游戏简体中文名称，补充界面、区域、地标和 706 条简中获取提示。少数社区事件与传送点使用说明性译名。
- 获取条件参照 [Remnant 2 Wiki](https://remnant2.wiki.gg/)，在本地即可阅读中文摘要。“查看百科”会在浏览器中打开英文详情。
- 图册含 HCR 制作的 13 张主线与收集图，以及 8 张《黑暗视界》分层图。请参阅[图片与资料说明](ASSETS.md)。
- 初次启动按屏幕可用空间设定窗口大小。窗口变窄时，结果列表改为下拉选择。程序和物品数据的更新检查指向本仓库。

## 开发与检查

使用 Windows x64 和 .NET 10 SDK，在仓库根目录运行以下命令。

```powershell
dotnet run -c Release --project tools/GuideChecks
lua tools/MapLinkChecks.lua
lua tools/MapLinkSessionChecks.lua
dotnet publish RemnantSaveGuardian/RemnantSaveGuardian.csproj -c Release -r win-x64 --self-contained true -p:DebugType=None -o publish
```

如需用本机数据检查，可在第一条命令末尾加 `-- "存档副本文件夹"`。无需上传存档。Lua 5.4 测试检查联动协议、世界匹配、标记投影和图层边界，并模拟拾取、切图、路线错层、单向梯子、出口堵塞与解谜切换。游戏端脚本在 `MapLink/RSGMapLink/Scripts`。

代码沿用 [GPL-3.0](LICENSE)。感谢 Razzmatazzz、crackedmind、AuriCrystal、原项目译者及所有贡献者。
