# 鹈鹕镇农场商会

[模组设计案](星露谷经营模组设计案.md)

项目由两部分组成。`src/CommerceMod` 是以 `net6.0` 为目标的 SMAPI C# 项目，`src/CommerceMod.ContentPack` 是 Content Patcher 内容包。新建存档时可以选择 224 × 144 格的「商会农场」。

## 第一次打开 Tiled

1. 在 Tiled 中打开 `src/CommerceMod.ContentPack/assets/CommerceFarm.tmx`。这张图的图块为 16 × 16 像素，右下角的图块集可用来选取草地、道路和装饰。`StallPrototype.tmx` 是早期用于验证摊位图层的独立小地图。
2. 在图层面板选择 `Back`，从图块集选一块地砖，用图章刷点几格。`Back` 放地面。`Buildings` 放挡路的物件。`Front` 放绘制在玩家前面的遮挡部分，例如树冠。
3. 用 `⌘S` 保存。保留现有图层名称，游戏按名称判断地面、碰撞和绘制顺序。

Tiled 使用地图旁的 `.paths.png`、`.spring_outdoorTileSheet_extra.png`、`.spring_outdoorsTileSheet.png`、`.spring_outdoorsTileSheet2.png` 和 `.spring_town.png` 预览图块。换电脑后，用 [StardewXnbHack](https://github.com/Pathoschild/StardewXnbHack) 解包本机游戏，把 `Maps` 里对应的 PNG 复制到 TMX 旁并在文件名前加一点。这些图由 Git 忽略，游戏运行时会读取自己的贴图。

## 编译和进游戏测试

在仓库根目录执行 `dotnet build` 就可以编译 C# 项目。Mac 上可用以下命令编译并启动独立测试环境。

```zsh
bash scripts/playtest-macos.sh
```

建档、传送命令、检查项和日志位置见 [Mac 测试流程](docs/playtest-macos.md)。

商会农场的主人会从刘易斯的信里收到一张农场摊位。用原版家具操作摆放、搬动摊位，或把一件物品放在台面上展示。镇民到访和交易功能仍待接入。
