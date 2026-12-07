# 星露谷物语原版生产参考

与 [Cornucopia 内容参考](../cornucopia-reference/README.md) 并列。数据来自本机 Steam 版《星露谷物语》 **1.6.15（构建 24356）** 的 `Contents/Resources/Content`。主要配置表用游戏的 MonoGame 内容读取器直接读取原版 XNB，《酱料女皇》周次从原版节目 XNB 解出。中文名称解析自游戏随附的 `zh-CN` 字符串。

| 文件 | 内容 |
| --- | --- |
| [01-crops.md](01-crops.md) | 44 条作物记录，含 4 季野生种子、齐豆与纤维种子。 |
| [02-flowers.md](02-flowers.md) | 6 种花卉和色值数量。 |
| [03-trees.md](03-trees.md) | 8 种果树、5 种巨型作物、茶丛和 12 条树液规则。 |
| [04-artisan-goods.md](04-artisan-goods.md) | 39 个设备、85 条机器产出规则、3 条磨坊转换和工匠物品。 |
| [05-cooking-recipes.md](05-cooking-recipes.md) | 81 条原版烹饪食谱。 |
| [data/](data/) | 可筛选的 CSV，含直接列出的种子与树苗商店条目。 |
| [vanilla.json](data/vanilla.json) | 结构化索引，包含配置字段、规则顺序、原始条件及源文件 SHA-256。 |

## 数据来源

| 原版配置 | 提取内容 |
| --- | --- |
| `Data/Crops.xnb`、`Data/Objects.xnb` | 种植记录、季节、成熟阶段、收成、品质限制和物品基础价。 |
| `Data/FruitTrees.xnb`、`Data/GiantCrops.xnb`、`Data/WildTrees.xnb` | 结果季节、果实、巨型作物与树液。 |
| `Data/Machines.xnb`、`Data/BigCraftables.xnb`、`Data/Buildings.xnb` | 处理设备、规则、触发、耗材、产物和磨坊转换。 |
| `Data/CraftingRecipes.xnb`、`Data/CookingRecipes.xnb`、`Data/TV/CookingChannel.xnb` | 机器制作材料、菜谱原料、解锁字段和电视首播周次。 |
| `Data/Shops.xnb` | 直接引用种子、树苗和设备的商店条目。 |
| `Strings/*.xnb`、`Strings/*.zh-CN.xnb` | 物品、机器、建筑和角色名称。实际用到的文件列在 JSON 的来源摘要中。 |
| `Stardew Valley.dll` | 单独标注的原版代码行为，如茶丛、种子随机候选、果树成熟、避雷针和动态风味售价。 |

## 读表口径

- `(O)` 为普通物品类型，`(BC)` 为大型制作物类型。配置本身的键和原始查询也保留在 JSON 里，引用时可以对照。
- 售价取物品的 `Price` 字段。风味产物的最终价格会由原料、品质等计算。商店清单保留 `Price`、交换品、库存、条件和加价配置。基准购买价按 `ShopBuilder.GetBasePrice` 在普通品质、标准利润率下计算，商店加价和反季节加价在此基础上另计。动态商店库存、节庆或事件发放、地图采集等获取途径还需查对应机制。
- 机器名单覆盖 `Data/Machines` 全表，包含自动生产、孵化和回收。加工品索引汇总工匠品类以及能从配置或已标注方法直接定位的产物。复制机、种子生产器和晶球等动态候选按原始查询或方法保留，具体产物需按投入物与存档条件求值。
- 机器规则 CSV 每行对应一个触发项和一个候选产物。行数可比规则数多。品质 `-1` 和数量 `-1` 保留原版默认值标记。日与分钟为两种原生计时字段，天数按到期日计算。
