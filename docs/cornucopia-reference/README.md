# Cornucopia 内容参考

从以下四个 Content Patcher 模组中提取的作物、花卉、加工品与食谱清单，用于规划自研模组需要新增或兼容的内容。

对照游戏本体的作物、机器和加工规则，见 [星露谷物语原版生产参考](../vanilla-reference/README.md)。

| 模组 | 版本 | 提取内容 |
| --- | --- | --- |
| Cornucopia More Crops | 1.6.3 | 77 种作物、28 种果树、5 种巨型作物 |
| Cornucopia More Flowers | 1.5.7 | 40 种花卉、5 种果树、3 种茶丛 |
| Cornucopia Artisan Machines | 1.0.16 | 81 种加工品、19 台机器、79 条加工规则 |
| Cornucopia Cooking Recipes | 1.0.8 | 525 道菜 |

## 文件

| 文件 | 内容 |
| --- | --- |
| [01-crops.md](01-crops.md) | 作物表，按季节分组，含生长天数、再生、价格 |
| [02-flowers.md](02-flowers.md) | 花卉表，含花色变体数量 |
| [03-trees.md](03-trees.md) | 果树、巨型作物、茶丛 |
| [04-artisan-goods.md](04-artisan-goods.md) | 加工品清单、机器制作配方、机器加工规则 |
| [05-cooking-recipes.md](05-cooking-recipes.md) | 食谱表，按售价降序 |
| `data/*.csv` | 上述各表的 CSV，便于排序筛选 |
| `data/cornucopia.json` | 完整结构化数据，供脚本或后续代码引用 |
| `data/vanilla-names.json` | 原版物品与机器的中英文名缓存，取自游戏 `Content/Data/Objects.xnb` 与 `Strings/*.zh-CN.xnb` |

## 口径

- 价格为物品基础售价（普通品质）。银星 ×1.25、金星 ×1.5、铱星 ×2，向下取整。
- 作物「成熟」为 `DaysInPhase` 之和；「再生」为 `RegrowDays`。
- 机器耗时以游戏分钟记录，1 小时 = 60 分，1 天 = 1440 分。
- 品质代号沿用游戏：0 普通、1 银、2 金、4 铱。
- 物品 ID 与模组内 `Data/Objects`、`Data/Crops`、`Data/Machines` 的键一致，可直接用于 Content Patcher 的 `EditData`。

## 用于自研模组的注意点

- 这四个模组的内容受 `config.json` 开关控制（如 `Enable Extended Crops Pack`、`Enable Herbs Pack`）。关闭开关后对应条目不会加载，引用前先确认玩家配置。作物按内容包分布：基础包 15 种、扩展作物包 40 种、香草包 22 种；花卉基础包 10 种、扩展花卉包 30 种。
- 加工品与菜品的 ID 均以 `Cornucopia_` 前缀开头，与自研模组的 ID 不冲突，可以直接在任务、商店、菜单里引用。新增物品建议统一用 `Commerce_` 前缀，避免与这些模组或后续更新撞名。
- 餐厅与摊位按「能摆上桌且有售价的物品」判断可售性，加工品与菜品都符合条件；`data/artisan-goods.csv`、`data/cooking-recipes.csv` 的 `price` 列可直接用于定价参考。
- 官方中文把 `Wheat Flour` 译作「大麦粉」、`Rice` 译作「大米」，引用原版食材时以 `data/vanilla-names.json` 的 `zh` 字段为准。

## 可以怎么用

| 目标 | 用哪份数据 | 具体做法 |
| --- | --- | --- |
| 摊位/店铺选品 | `artisan-goods.csv`、`cooking-recipes.csv` | 加工品中位价 200，75/81 种在 400 以内；菜品 40–3000，按 `price` 排序即可排出早中后期货架梯度 |
| 餐厅菜单 | `cooking-recipes.csv` | 525 道菜可直接上菜单，`ingredients` 列可用于设计备餐成本；带增益的 224 道适合做高价菜 |
| 当季采购订单 | `crops.csv`、`flowers.csv` | 按 `seasons` + `days` 挑 4–6 天成熟的作物做短周期订单，避免选 12 天以上的长周期作物 |
| 加工链任务 | `machine-rules.csv` | 用「原料 → 加工品」链路设计交付任务，例如牛奶 → 黄油、玉米 → 玉米粉 |
| 兼容性判断 | `cornucopia.json` 的 `pack` 字段 | 引用前检查玩家是否开启对应内容包，未开启时改用基础包物品 |

## 重新生成

```bash
python scripts/extract_cornucopia_reference.py
```

脚本读取 `MODS_DIR` 指向的四个模组目录，并复用 `data/vanilla-names.json` 解析原版物品名。模组更新后重跑即可刷新。
