# 鹈鹕镇农场商会

[模组设计案](星露谷经营模组设计案.md)

项目由两部分组成。`src/CommerceMod` 是以 `net6.0` 为目标的 SMAPI C# 项目，`src/CommerceMod.ContentPack` 是 Content Patcher 内容包。新建存档时可以选择 240 × 144 格的「商会农场」。

## 第一次打开 Tiled

1. 在 Tiled 中打开 `src/CommerceMod.ContentPack/assets/CommerceFarm.tmx`。这张图的图块为 16 × 16 像素，右下角的图块集可用来选取草地、道路和装饰。`StallPrototype.tmx` 是早期用于验证摊位图层的独立小地图。
2. 在图层面板选择 `Back`，从图块集选一块地砖，用图章刷点几格。`Back` 放地面。`Buildings` 放挡路的物件。`Front` 放绘制在玩家前面的遮挡部分，例如树冠。
3. 用 `⌘S` 保存。保留现有图层名称，游戏按名称判断地面、碰撞和绘制顺序。

Tiled 使用地图旁的 `.paths.png`、`.spring_outdoorTileSheet_extra.png`、`.spring_outdoorsTileSheet.png`、`.spring_outdoorsTileSheet2.png` 和 `.spring_town.png` 预览图块。换电脑后，用 [StardewXnbHack](https://github.com/Pathoschild/StardewXnbHack) 解包本机游戏，把 `Maps` 里对应的 PNG 复制到 TMX 旁并在文件名前加一点。这些图由 Git 忽略，游戏运行时会读取自己的贴图。

## 编译和进游戏测试

在仓库根目录执行 `dotnet build` 可以编译 C# 项目。用下面的脚本启动游戏时，会先编译，再加载测试模组和独立存档。

### Windows

在 PowerShell 中进入仓库根目录并运行：

```powershell
.\scripts\playtest-windows.ps1
```

脚本从 Steam 库查找已安装 SMAPI 的《星露谷物语》。如果游戏装在其他位置，可以加 `-GamePath '游戏目录'`。脚本会把商会模组、地图内容包、Console Commands 和 Content Patcher 装到仓库的 `bin/playtest-windows/Mods`，并把测试存档和游戏设置写到 `bin/playtest-windows/config/StardewValley`。

首次进入时选择「创建」，新建「商会农场」测试档。以后从同一脚本启动，再点「加载」即可继续测试。PowerShell 窗口是 SMAPI 控制台，日志在 `bin/playtest-windows/config/StardewValley/ErrorLogs/SMAPI-latest.txt`。修改代码或地图后，退出测试游戏，再运行脚本。

### macOS

```zsh
bash scripts/playtest-macos.sh
```

[Mac 测试流程](docs/playtest-macos.md)中的建档、传送命令和游戏内检查项也适用于 Windows。

## 农场摆摊

商会农场的主人会从刘易斯的信里收到三张小茶几和一个木箱。把桌子摆在箱子周围的八格内，每桌先手动陈列一件商品，再把同类货品放进箱里。商品售出后，桌子会从相邻的普通箱子补一件同 ID 的货。手动从桌上拿走物品可以撤货或换品。

礼包茶几和旧版摊位摆下即可营业。普通桌子可由农场主人面向桌子，按 `Q` 进入「农场摆摊」开摊或收摊。非节庆日的 12:00–15:00，刘易斯或莱纳斯有日程空档时，每天最多来访一次。留出从公交站入口到桌边的通路，顾客到桌边会按商品品质对应的原版售价买走一件。玩家外出时也能收款，在「农场摆摊」里可以查看最近一笔成交。

## 视野缩放和农场全图

- 行走时按逗号键 `,` 拉远镜头，按句号键 `.` 拉近镜头。每次调整 5 个百分点，范围为 50%～125%。
- 在室外的商会农场按 `V` 打开全图。黄色标记表示你的当前位置。滚动鼠标滚轮缩放，放大后按住左键拖动。右键点击可通行的地块会关闭全图并传送到该格。再次按 `V`、按 `Esc` 或点击右上角也可关闭。
- 首次加载模组后，可以在模组文件夹的 `config.json` 中修改 `ZoomIn`、`ZoomOut` 和 `FarmOverview`。改键后重启游戏。

商会农场会为每位玩家开启一次原版工具目标格和手柄放置格提示，以后可在游戏设置里修改。原版树种在采集 1 级后可用斧头、镐或锄头从地上回收。成熟树仍会按原版概率在附近的空地撒种。

## 商会服务

在可以自由行动时按 `Q` 打开商会服务。菜单提供日历、每日求助、已解锁的特别订单和齐先生挑战，以及皮埃尔、罗宾、克林特、玛妮、威利和格斯的远程商店。远程商店使用游戏里的商品、价格和库存规则。

- 村民喜好与送礼提供最爱礼物列表和原版送礼记录。选中要送的礼物后打开菜单，可以给已认识的村民送出一份他们喜欢或最爱的礼物。送礼次数沿用原版规则。
- 金核桃提示显示收集进度和当天的原版鹦鹉提示。
- 工具附魔前先选中工具或武器，再从可用附魔中选一项。确认后花费 5,000 金币，遵循原版主附魔替换规则。

可在 `config.json` 修改 `CommerceServices` 快捷键。菜单由商会模组独立提供。
