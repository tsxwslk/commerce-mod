#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""从 Cornucopia 系列四个 Content Patcher 模组提取作物、花卉、加工品与食谱，
输出到 docs/cornucopia-reference/ 下的 Markdown 与 CSV。

用法：
    python scripts/extract_cornucopia_reference.py

依赖：
    - 四个模组已安装在 MODS_DIR 指定的目录
    - docs/cornucopia-reference/data/vanilla-names.json（原版物品/机器的中英文名缓存）
      缺失时原版条目会退化为只显示数字 ID。
"""
from __future__ import annotations

import csv
import json
import os
import re
from collections import Counter, OrderedDict, defaultdict

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT_DIR = os.path.join(ROOT, "docs", "cornucopia-reference")
DATA_DIR = os.path.join(OUT_DIR, "data")

MODS_DIR = r"D:\Program Files (x86)\Steam\steamapps\common\Stardew Valley\Mods"

MOD_PATHS = {
    "artisan": os.path.join(MODS_DIR, "Cornucopia_-_Artisan_Machines-24842-1-0-16-1774780095", "[CP] Cornucopia Artisan Machines"),
    "cooking": os.path.join(MODS_DIR, "Cornucopia_-_Cooking_Recipes-39057-1-0-8-1774779613", "[CP] Cornucopia Cooking Recipes"),
    "crops": os.path.join(MODS_DIR, "Cornucopia_-_More_Crops-19508-1-6-3-1774779904", "[CP] Cornucopia More Crops"),
    "flowers": os.path.join(MODS_DIR, "Cornucopia_-_More_Flowers-20290-1-5-7-1767351479", "[CP] Cornucopia More Flowers"),
}

MOD_LABEL = {
    "artisan": "Artisan Machines",
    "cooking": "Cooking Recipes",
    "crops": "More Crops",
    "flowers": "More Flowers",
}

SEASON_ZH = {"spring": "春", "summer": "夏", "fall": "秋", "winter": "冬"}
SEASON_ORDER = ["spring", "summer", "fall", "winter"]

CATEGORY_ZH = {
    -2: "矿物", -4: "鱼", -5: "蛋", -6: "奶", -7: "料理", -8: "可制作物",
    -12: "矿物", -14: "肉", -15: "金属", -16: "建材", -17: "基础", -18: "垃圾",
    -19: "肥料", -20: "其他", -21: "其他", -22: "其他", -23: "其他", -24: "其他",
    -25: "其他", -26: "工匠物品", -27: "其他", -28: "其他",
    -74: "种子", -75: "蔬菜", -79: "水果", -80: "花卉", -81: "采集品",
    -95: "其他", -96: "其他", -98: "其他", -99: "其他", -100: "其他",
    -101: "其他", -102: "其他", -103: "其他",
}

QUALITY_ZH = {0: "普通", 1: "银", 2: "金", 4: "铱"}

BUFF_ATTR_ZH = {
    "Farming": "耕种", "FarmingLevel": "耕种", "Fishing": "钓鱼", "FishingLevel": "钓鱼",
    "Mining": "采矿", "MiningLevel": "采矿", "Luck": "运气", "LuckLevel": "运气",
    "Foraging": "采集", "ForagingLevel": "采集", "MaxStamina": "体力上限",
    "MagneticRadius": "磁力", "Speed": "速度", "Defense": "防御",
    "Attack": "攻击", "Immunity": "免疫",
    "CriticalChanceMultiplier": "暴击率", "CriticalPowerMultiplier": "暴击伤害",
    "WeaponSpeedMultiplier": "武器速度", "KnockbackMultiplier": "击退",
    "AttackMultiplier": "攻击倍率", "DefenseMultiplier": "防御倍率",
}

BUFF_ID_ZH = {"Food": "食物", "Drink": "饮品"}

UNLOCK_ZH = {
    "Farming": "耕种", "Fishing": "钓鱼", "Foraging": "采集", "Mining": "采矿",
    "Combat": "战斗", "Luck": "运气",
}

NPC_ZH = {
    "Abigail": "阿比盖尔", "Alex": "亚历克斯", "Caroline": "卡洛琳", "Clint": "克林特",
    "Demetrius": "德米特里厄斯", "Elliott": "艾利欧特", "Emily": "艾米丽", "Evelyn": "艾芙琳",
    "George": "乔治", "Gus": "格斯", "Haley": "海莉", "Harvey": "哈维", "Jas": "贾斯",
    "Jodi": "乔迪", "Kent": "肯特", "Leah": "莉亚", "Lewis": "刘易斯", "Linus": "莱纳斯",
    "Marnie": "玛妮", "Pam": "潘姆", "Penny": "潘妮", "Pierre": "皮埃尔", "Robin": "罗宾",
    "Sam": "山姆", "Sebastian": "塞巴斯蒂安", "Shane": "谢恩", "Sandy": "桑迪",
    "Vincent": "文森特", "Willy": "威利", "Wizard": "法师",
}

PACK_ZH = {
    "essential": "基础包", "essentialflowers": "基础包",
    "Enable Extended Crops Pack": "扩展作物包",
    "Enable Extended Flowers Pack": "扩展花卉包",
    "Enable Extended Trees Pack": "扩展果树包",
    "Enable Herbs Pack": "香草包",
}

TAG_ZH = {
    "category_flowers": "任意花卉", "flower_item": "花卉",
    "category_fruits": "任意水果", "category_vegetable": "任意蔬菜",
    "category_greens": "任意绿叶菜", "category_milk": "任意奶",
    "category_egg": "任意蛋", "category_fish": "任意鱼", "category_meat": "任意肉",
    "herb_item": "香草", "nut_item": "坚果", "spice_item": "香料",
    "milk_item": "奶", "egg_item": "蛋", "cheese_item": "奶酪",
    "apple_item": "苹果", "chili_item": "辣椒", "shrimp_item": "虾",
    "squid_item": "鱿鱼", "meat_item": "肉", "cabbage_item": "卷心菜",
    "grape_item": "葡萄", "grain_item": "谷物", "berry_item": "浆果",
    "plant_milk_item": "植物奶", "keg_juice": "小桶果汁",
    "fish_crab_pot": "蟹笼鱼", "cornucopia_yogurtjar_flavoredyogurt": "风味酸奶",
    "preserve_sheet_index_-1": "未腌制",
}

NEG_TAG_ZH = {"preserve_sheet_index_-1": "已腌制", "plant_milk_item": "动物奶"}


# --------------------------------------------------------------------------- #
# JSON with comments
# --------------------------------------------------------------------------- #
def load_jsonc(path: str):
    s = open(path, encoding="utf-8-sig").read()
    out = []
    i, n = 0, len(s)
    instr = esc = False
    while i < n:
        c = s[i]
        if instr:
            out.append(c)
            if esc:
                esc = False
            elif c == "\\":
                esc = True
            elif c == '"':
                instr = False
            i += 1
            continue
        if c == '"':
            instr = True
            out.append(c)
            i += 1
            continue
        if c == "/" and i + 1 < n and s[i + 1] == "/":
            while i < n and s[i] not in "\r\n":
                i += 1
            continue
        if c == "/" and i + 1 < n and s[i + 1] == "*":
            i += 2
            while i + 1 < n and not (s[i] == "*" and s[i + 1] == "/"):
                i += 1
            i += 2
            continue
        out.append(c)
        i += 1
    return json.loads(re.sub(r",(\s*[}\]])", r"\1", "".join(out)))


def data_files(mod: str, name: str) -> str:
    return os.path.join(MOD_PATHS[mod], "data", name)


def load_i18n(mod: str) -> tuple[dict, dict]:
    zh, en = {}, {}
    for lang, bucket in (("zh", zh), ("default", en)):
        p = os.path.join(MOD_PATHS[mod], "i18n", f"{lang}.json")
        if os.path.exists(p):
            bucket.update(load_jsonc(p))
    return zh, en


I18N_ZH, I18N_EN = {}, {}
for _mod in MOD_PATHS:
    z, e = load_i18n(_mod)
    I18N_ZH[_mod], I18N_EN[_mod] = z, e


def resolve_text(text, mod: str) -> str:
    if not isinstance(text, str):
        return ""
    m = re.fullmatch(r"\{\{i18n:([^}]+)\}\}", text.strip())
    if m:
        key = m.group(1)
        return I18N_ZH.get(mod, {}).get(key) or I18N_EN.get(mod, {}).get(key) or key
    return text


# --------------------------------------------------------------------------- #
# 原版名称（缓存）
# --------------------------------------------------------------------------- #
VANILLA_PATH = os.path.join(DATA_DIR, "vanilla-names.json")
VANILLA = {"objects": {}, "bigcraftables": {}}
if os.path.exists(VANILLA_PATH):
    VANILLA = json.load(open(VANILLA_PATH, encoding="utf-8"))


def vanilla_name(raw: str) -> str:
    """(O)245 / 245 / (BC)12 → 中文名（找不到时返回原 ID）。"""
    if not isinstance(raw, str):
        return str(raw)
    m = re.fullmatch(r"\((?:O|BC)\)(.+)", raw)
    key = m.group(1) if m else raw
    table = VANILLA["bigcraftables"] if raw.startswith("(BC)") else VANILLA["objects"]
    rec = table.get(key)
    if rec:
        return rec.get("zh") or rec.get("en") or key
    return key


def item_label(raw: str, registry: dict) -> str:
    """优先查本模组注册表，其次查原版缓存。"""
    if not isinstance(raw, str):
        return str(raw)
    m = re.fullmatch(r"\((?:O|BC)\)(.+)", raw)
    key = m.group(1) if m else raw
    rec = registry.get(key)
    if rec:
        return rec["zh"]
    return vanilla_name(raw)


# --------------------------------------------------------------------------- #
# 物品注册表
# --------------------------------------------------------------------------- #
def build_registry(mod: str) -> dict:
    reg = {}
    p = data_files(mod, "objects.json")
    if not os.path.exists(p):
        return reg
    doc = load_jsonc(p)
    for change in doc.get("Changes", []):
        when = change.get("When")
        pack = ""
        if isinstance(when, dict):
            flags = [k for k, v in when.items() if v is True and k.startswith("Enable")]
            pack = "、".join(flags)
        for oid, v in (change.get("Entries") or {}).items():
            if not isinstance(v, dict) or "Name" not in v:
                continue
            tags = v.get("ContextTags") or []
            if not pack:
                for t in tags:
                    if t.startswith("cornucopia_pack_"):
                        pack = t.replace("cornucopia_pack_", "")
            buffs = []
            for b in v.get("Buffs") or []:
                attrs = b.get("CustomAttributes") or {}
                buffs.append({
                    "id": b.get("Id"),
                    "duration": b.get("Duration"),
                    "attrs": {k: val for k, val in attrs.items()},
                })
            display = v.get("DisplayName", "")
            en_name = ""
            token = re.fullmatch(r"\{\{i18n:([^}]+)\}\}", str(display))
            if token:
                en_name = I18N_EN.get(mod, {}).get(token.group(1), "")
            else:
                en_name = display if isinstance(display, str) else ""
            reg[oid] = {
                "id": oid,
                "mod": mod,
                "zh": resolve_text(display, mod),
                "en": en_name,
                "desc": resolve_text(v.get("Description", ""), mod),
                "category": v.get("Category"),
                "price": v.get("Price"),
                "edibility": v.get("Edibility"),
                "is_drink": bool(v.get("IsDrink")),
                "buffs": buffs,
                "tags": tags,
                "pack": pack,
            }
    return reg


REGISTRY = {}
for _mod in ("crops", "flowers", "artisan", "cooking"):
    for k, v in build_registry(_mod).items():
        REGISTRY.setdefault(k, v)


def build_bigcraftables() -> dict:
    reg = {}
    p = data_files("artisan", "bigcraftables.json")
    if not os.path.exists(p):
        return reg
    for change in load_jsonc(p).get("Changes", []):
        for bid, v in (change.get("Entries") or {}).items():
            if not isinstance(v, dict):
                continue
            reg[bid] = {"zh": resolve_text(v.get("DisplayName", ""), "artisan"), "id": bid}
    return reg


BIGCRAFTABLES = build_bigcraftables()


# --------------------------------------------------------------------------- #
# 作物 / 花卉
# --------------------------------------------------------------------------- #
def harvest_desc(crop: dict) -> str:
    bits = []
    if crop.get("IsRaised"):
        bits.append("棚架")
    if crop.get("IsPaddyCrop"):
        bits.append("水田")
    if crop.get("HarvestMethod") == "Scythe":
        bits.append("镰刀收割")
    lo, hi = crop.get("HarvestMinStack"), crop.get("HarvestMaxStack")
    if isinstance(lo, int) and isinstance(hi, int) and (lo > 1 or hi > 1):
        bits.append(f"每次 {lo}–{hi} 个" if lo != hi else f"每次 {lo} 个")
    extra = crop.get("ExtraHarvestChance")
    if extra:
        pct = re.search(r"(\d+)Percent", str(extra))
        bits.append(f"{pct.group(1)}% 额外产出" if pct else f"额外产出 {extra}")
    return "、".join(bits)


def collect_crops(mod: str) -> list[dict]:
    p = data_files(mod, "crops.json")
    if not os.path.exists(p):
        return []
    rows = []
    for change in load_jsonc(p).get("Changes", []):
        for cid, crop in (change.get("Entries") or {}).items():
            if not isinstance(crop, dict) or "DaysInPhase" not in crop:
                continue
            seed = REGISTRY.get(cid, {})
            harvest_id = crop.get("HarvestItemId", "")
            harvest = REGISTRY.get(harvest_id, {})
            seasons = crop.get("Seasons") or []
            rows.append({
                "mod": mod,
                "crop_id": cid,
                "seed_id": cid,
                "seed_zh": seed.get("zh") or cid,
                "seed_price": seed.get("price"),
                "harvest_id": harvest_id,
                "harvest_zh": harvest.get("zh") or harvest_id,
                "harvest_en": harvest.get("en") or "",
                "price": harvest.get("price"),
                "seasons": seasons,
                "days": sum(crop.get("DaysInPhase") or []),
                "phases": crop.get("DaysInPhase") or [],
                "regrow": crop.get("RegrowDays"),
                "tints": len(crop.get("TintColors") or []),
                "note": harvest_desc(crop),
                "pack": seed.get("pack") or harvest.get("pack") or "",
                "edibility": harvest.get("edibility"),
            })
    return rows


# --------------------------------------------------------------------------- #
# 果树 / 巨型作物 / 茶丛
# --------------------------------------------------------------------------- #
def collect_fruit_trees(mod: str) -> list[dict]:
    p = data_files(mod, "fruittrees.json")
    if not os.path.exists(p):
        return []
    rows = []
    for change in load_jsonc(p).get("Changes", []):
        for sid, tree in (change.get("Entries") or {}).items():
            if not isinstance(tree, dict):
                continue
            fruits = []
            fruit_ids = []
            for f in tree.get("Fruit") or []:
                fid = f.get("ItemId") if isinstance(f, dict) else f
                if fid:
                    fruit_ids.append(fid)
                    fruits.append(item_label(fid, REGISTRY))
            sapling = REGISTRY.get(sid, {})
            first_fruit = fruit_ids[0] if fruit_ids else ""
            rows.append({
                "mod": mod,
                "sapling_id": sid,
                "sapling_zh": sapling.get("zh") or resolve_text(tree.get("DisplayName", ""), mod) or sid,
                "fruit_id": first_fruit,
                "fruit_zh": "、".join(fruits),
                "seasons": tree.get("Seasons") or [],
                "mature": tree.get("DaysUntilMature") or 28,
                "price": REGISTRY.get(first_fruit, {}).get("price"),
            })
    return rows


def collect_giant_crops(mod: str) -> list[dict]:
    p = data_files(mod, "giantcrops.json")
    if not os.path.exists(p):
        return []
    rows = []
    for change in load_jsonc(p).get("Changes", []):
        for gid, g in (change.get("Entries") or {}).items():
            if not isinstance(g, dict) or "FromItemId" not in g:
                continue
            outs = Counter()
            detail = []
            by_quality = defaultdict(lambda: [0, 0, []])
            for h in g.get("HarvestItems") or []:
                if not isinstance(h, dict):
                    continue
                outs[item_label(h.get("ItemId", ""), REGISTRY)] += 1
                lo = h.get("MinStack") or 1
                hi = h.get("MaxStack") or lo
                q = QUALITY_ZH.get(h.get("Quality"), "")
                chance = h.get("Chance", 1)
                slot = by_quality[q]
                slot[0] += lo
                slot[1] += hi
                slot[2].append(chance)
            for q, (lo, hi, chances) in by_quality.items():
                bit = f"{q} {lo}" if lo == hi else f"{q} {lo}–{hi}"
                if any(isinstance(c, (int, float)) and c < 1 for c in chances):
                    pct = max([c for c in chances if isinstance(c, (int, float))] or [1])
                    bit += f"（{pct*100:.0f}%）"
                detail.append(bit.strip())
            size = g.get("TileSize") or {}
            rows.append({
                "mod": mod,
                "id": gid,
                "from_zh": item_label(g.get("FromItemId", ""), REGISTRY),
                "size": f'{size.get("X", 3)}×{size.get("Y", 3)}',
                "chance": g.get("Chance"),
                "outputs": "、".join(detail) or item_label(g.get("FromItemId", ""), REGISTRY),
            })
    return rows


def collect_tea_bushes(mod: str) -> list[dict]:
    p = data_files(mod, "teabushes.json")
    if not os.path.exists(p):
        return []
    rows = []
    for change in load_jsonc(p).get("Changes", []):
        for bid, b in (change.get("Entries") or {}).items():
            if not isinstance(b, dict) or "ItemsProduced" not in b:
                continue
            outs = []
            for it in b.get("ItemsProduced") or []:
                if isinstance(it, dict):
                    lo, hi = it.get("MinStack"), it.get("MaxStack")
                    name = item_label(it.get("ItemId", ""), REGISTRY)
                    outs.append(f"{name} ×{lo}–{hi}" if lo and hi and lo != hi else f"{name} ×{lo or 1}")
            display = resolve_text(b.get("DisplayName", ""), mod)
            if not display or display.startswith("[LocalizedText"):
                display = item_label(bid, REGISTRY)
            rows.append({
                "mod": mod,
                "id": bid,
                "zh": display,
                "seasons": b.get("Seasons") or [],
                "age": b.get("AgeToProduce"),
                "outputs": "、".join(outs),
            })
    return rows


# --------------------------------------------------------------------------- #
# 机器
# --------------------------------------------------------------------------- #
def machine_display(mid: str) -> str:
    key = re.sub(r"^\((?:BC|O)\)", "", mid)
    if key in BIGCRAFTABLES:
        return BIGCRAFTABLES[key]["zh"] or key
    rec = REGISTRY.get(key)
    if rec:
        return rec["zh"]
    if mid.startswith("(BC)") or key in VANILLA["bigcraftables"]:
        return vanilla_name(mid if mid.startswith("(BC)") else "(BC)" + key)
    return key


def collect_machines() -> tuple[list[dict], list[dict]]:
    machines = OrderedDict()
    rules = []
    folder = os.path.join(MOD_PATHS["artisan"], "machines")
    for fname in sorted(os.listdir(folder)):
        if not fname.endswith(".json"):
            continue
        doc = load_jsonc(os.path.join(folder, fname))
        for change in doc.get("Changes", []):
            target_field = change.get("TargetField")
            target_mid = None
            if isinstance(target_field, list) and target_field:
                target_mid = target_field[0]
            for key, entry in (change.get("Entries") or {}).items():
                if not isinstance(entry, dict):
                    continue
                mid = key if key.startswith("(BC)") else target_mid
                if mid and mid not in machines:
                    machines[mid] = {
                        "id": mid,
                        "zh": machine_display(mid),
                        "source": fname,
                        "custom": mid.startswith("(BC)Cornucopia"),
                    }
                if mid is None:
                    continue
                rule_list = entry.get("OutputRules")
                if rule_list is None and "Triggers" in entry:
                    rule_list = [entry]
                for r in rule_list or []:
                    inputs = []
                    for t in r.get("Triggers") or []:
                        if not isinstance(t, dict):
                            continue
                        cnt = t.get("RequiredCount", 1)
                        if t.get("RequiredItemId"):
                            inputs.append(f"{item_label(t['RequiredItemId'], REGISTRY)} ×{cnt}")
                        elif t.get("RequiredTags"):
                            names = []
                            for x in (t.get("RequiredTags") or []):
                                neg = x.startswith("!")
                                raw = x[1:] if neg else x
                                m_id = re.fullmatch(r"id_o_(\d+)", raw)
                                if m_id:
                                    label = item_label(m_id.group(1), REGISTRY)
                                elif neg and raw in NEG_TAG_ZH:
                                    label = NEG_TAG_ZH[raw]
                                else:
                                    label = TAG_ZH.get(raw, raw)
                                names.append(("非" if neg and raw not in NEG_TAG_ZH else "") + label)
                            inputs.append(f"[{' + '.join(names)}] ×{cnt}")
                        elif t.get("Condition"):
                            inputs.append(f"条件：{t['Condition']}")
                    outs = []
                    output_ids = []
                    for o in r.get("OutputItem") or []:
                        if not isinstance(o, dict):
                            continue
                        oid = o.get("ItemId")
                        if oid == "DROP_IN":
                            name = "原物（复制/返还）"
                        elif isinstance(oid, str) and oid.startswith("FLAVORED_ITEM"):
                            flavor = oid.split()[1] if len(oid.split()) > 1 else "风味"
                            name = f"{flavor}（沿用原料名与品质）"
                        elif oid:
                            name = item_label(oid, REGISTRY)
                            output_ids.append(re.sub(r"^\((?:O|BC)\)", "", oid))
                            if o.get("ObjectInternalName"):
                                name += "（沿用原料名）"
                        elif o.get("OutputMethod"):
                            name = "（沿用放入物）"
                        else:
                            name = "（随机/条件产出）"
                        lo = o.get("MinStack") or 1
                        hi = o.get("MaxStack") or lo
                        if lo <= 0:
                            lo = 1
                        if hi <= 0:
                            hi = lo
                        if hi < lo:
                            hi = lo
                        if lo != 1 or hi != 1:
                            name += f" ×{lo}" if lo == hi else f" ×{lo}–{hi}"
                        q = o.get("Quality")
                        if isinstance(q, int) and q > 0 and q in QUALITY_ZH:
                            name += f"（{QUALITY_ZH[q]}）"
                        name = name.strip()
                        if name not in outs:
                            outs.append(name)
                    minutes = r.get("MinutesUntilReady") or 0
                    days = r.get("DaysUntilReady") or 0
                    if days and days > 0:
                        minutes = days * 1440
                    rules.append({
                        "machine_id": mid,
                        "machine": machines[mid]["zh"],
                        "rule": r.get("Id", ""),
                        "inputs": " + ".join(inputs),
                        "outputs": "、".join(outs),
                        "output_ids": output_ids,
                        "minutes": minutes,
                        "hours": round(minutes / 60, 1) if minutes else None,
                    })
    return list(machines.values()), rules


def collect_building_conversions() -> list[dict]:
    """磨坊属于建筑，规则写在 Data/Buildings 的 ItemConversions 里。"""
    rows = []
    p = os.path.join(MOD_PATHS["artisan"], "machines", "mill.json")
    if not os.path.exists(p):
        return rows
    for change in load_jsonc(p).get("Changes", []):
        if not str(change.get("Target", "")).startswith("Data/Buildings"):
            continue
        tf = change.get("TargetField") or []
        building = tf[0] if tf else "Mill"
        for rid, rule in (change.get("Entries") or {}).items():
            if not isinstance(rule, dict):
                continue
            inputs = []
            for tag in rule.get("RequiredTags") or []:
                m = re.fullmatch(r"id_o_(\d+)", tag)
                inputs.append(item_label(m.group(1), REGISTRY) if m else TAG_ZH.get(tag, tag))
            outs = []
            for item in rule.get("ProducedItems") or []:
                if not isinstance(item, dict):
                    continue
                lo = item.get("MinStack") or 1
                hi = item.get("MaxStack") or lo
                name = item_label(item.get("ItemId", ""), REGISTRY)
                outs.append(f"{name} ×{lo}" if lo == hi else f"{name} ×{lo}–{hi}")
            rows.append({
                "building": building,
                "building_zh": machine_display("(BC)" + building),
                "rule": rid,
                "inputs": " + ".join(inputs) or "—",
                "outputs": "、".join(outs) or "—",
            })
    return rows


def collect_machine_recipes() -> dict:
    """机器本体的制作配方：ID → {ingredients, unlock}"""
    out = {}
    p = data_files("artisan", "craftingrecipes.json")
    if not os.path.exists(p):
        return out
    for change in load_jsonc(p).get("Changes", []):
        for rid, val in (change.get("Entries") or {}).items():
            if not isinstance(val, str):
                continue
            parts = val.split("/")
            ing = []
            toks = parts[0].split()
            for a, b in zip(toks[0::2], toks[1::2]):
                ing.append(f"{item_label(a, REGISTRY)} ×{b}")
            out[rid] = {
                "ingredients": "、".join(ing),
                "unlock": translate_unlock(parts[-1]) if parts[-1] else "默认",
            }
    return out


def translate_unlock(text: str) -> str:
    if not text:
        return "默认"
    t = text.strip()
    if t == "none":
        return "默认"
    m = re.fullmatch(r"(\w+)\s+(\d+)", t)
    if m and m.group(1) in UNLOCK_ZH:
        return f"{UNLOCK_ZH[m.group(1)]} {m.group(2)} 级"
    m = re.fullmatch(r"f\s+(\w+)\s+(\d+)", t)
    if m:
        return f"{NPC_ZH.get(m.group(1), m.group(1))} 好感 {m.group(2)} 级"
    m = re.fullmatch(r"s\s+(\w+)\s+(\d+)", t)
    if m:
        return f"{UNLOCK_ZH.get(m.group(1), m.group(1))} {m.group(2)} 级"
    m = re.fullmatch(r"l\s+(\d+)", t)
    if m:
        return f"幸运 {m.group(1)}"
    return t


def pack_label(pack: str) -> str:
    return PACK_ZH.get(pack, pack or "—")


# --------------------------------------------------------------------------- #
# 食谱
# --------------------------------------------------------------------------- #
def collect_recipes() -> list[dict]:
    p = data_files("cooking", "cookingrecipes.json")
    rows = []
    for change in load_jsonc(p).get("Changes", []):
        for rid, val in (change.get("Entries") or {}).items():
            if not isinstance(val, str):
                continue
            parts = val.split("/")
            toks = parts[0].split()
            ings = []
            for a, b in zip(toks[0::2], toks[1::2]):
                if re.fullmatch(r"-\d+", a):
                    name = CATEGORY_ZH.get(int(a), f"类别{a}")
                else:
                    name = item_label(a, REGISTRY)
                ings.append(f"{name} ×{b}")
            dish = REGISTRY.get(rid, {})
            buffs = []
            for b in dish.get("buffs") or []:
                attrs = b.get("attrs") or {}
                bits = [f"{BUFF_ATTR_ZH.get(k, k)}+{v:g}" for k, v in attrs.items()]
                if bits:
                    dur = round((b.get("duration") or 0) / 60, 1)
                    buffs.append(f"{BUFF_ID_ZH.get(b.get('id'), b.get('id') or '增益')}：{'、'.join(bits)}（{dur} 小时）")
            rows.append({
                "id": rid,
                "zh": (dish.get("zh") or rid).strip(),
                "en": (dish.get("en") or "").strip(),
                "price": dish.get("price"),
                "edibility": dish.get("edibility"),
                "is_drink": dish.get("is_drink"),
                "ingredients": "、".join(ings),
                "unlock": translate_unlock(parts[3] if len(parts) > 3 else ""),
                "buff": "；".join(buffs),
                "pack": dish.get("pack", ""),
            })
    return rows


# --------------------------------------------------------------------------- #
# 输出
# --------------------------------------------------------------------------- #
def fmt_price(v):
    return "" if v is None else str(v)


def write_csv(name: str, rows: list[dict], fields: list[str]):
    path = os.path.join(DATA_DIR, name)
    with open(path, "w", encoding="utf-8-sig", newline="") as f:
        w = csv.DictWriter(f, fieldnames=fields, extrasaction="ignore")
        w.writeheader()
        for r in rows:
            w.writerow({k: ("/".join(v) if isinstance(v, list) else v) for k, v in r.items() if k in fields})


def md_table(headers: list[str], rows: list[list[str]]) -> str:
    out = ["| " + " | ".join(headers) + " |",
           "| " + " | ".join("---" for _ in headers) + " |"]
    for r in rows:
        out.append("| " + " | ".join("" if c is None else str(c) for c in r) + " |")
    return "\n".join(out)


def season_label(seasons: list[str]) -> str:
    return "".join(SEASON_ZH.get(s, s) for s in SEASON_ORDER if s in seasons) or "—"


def main():
    os.makedirs(DATA_DIR, exist_ok=True)

    crops = collect_crops("crops")
    flowers = collect_crops("flowers")
    trees = collect_fruit_trees("crops") + collect_fruit_trees("flowers")
    giants = collect_giant_crops("crops") + collect_giant_crops("flowers")
    bushes = collect_tea_bushes("crops") + collect_tea_bushes("flowers")
    machines, rules = collect_machines()
    machine_recipes = collect_machine_recipes()
    conversions = collect_building_conversions()
    recipes = collect_recipes()
    artisan = [v for v in REGISTRY.values() if v["mod"] == "artisan"]

    # ---------------- CSV ----------------
    crops_csv = [dict(r, pack=pack_label(r["pack"])) for r in crops]
    flowers_csv = [dict(r, pack=pack_label(r["pack"])) for r in flowers]
    recipes_csv = [dict(r, is_drink="是" if r["is_drink"] else "") for r in recipes]
    write_csv("crops.csv", crops_csv, ["mod", "seed_zh", "harvest_zh", "harvest_en", "crop_id",
                                   "seasons", "days", "regrow", "seed_price", "price", "note", "pack"])
    write_csv("flowers.csv", flowers_csv, ["mod", "seed_zh", "harvest_zh", "harvest_en", "crop_id",
                                       "seasons", "days", "regrow", "seed_price", "price", "tints", "note", "pack"])
    write_csv("fruit-trees.csv", trees, ["mod", "sapling_zh", "sapling_id", "fruit_zh", "fruit_id",
                                         "seasons", "mature", "price"])
    write_csv("artisan-goods.csv", artisan, ["id", "zh", "en", "price", "category", "edibility",
                                             "is_drink", "pack", "desc"])
    write_csv("machine-rules.csv", rules, ["machine", "machine_id", "rule", "inputs", "outputs",
                                           "minutes", "hours"])
    write_csv("building-conversions.csv", conversions, ["building_zh", "building", "rule", "inputs", "outputs"])
    write_csv("cooking-recipes.csv", recipes_csv, ["zh", "en", "id", "price", "edibility", "is_drink",
                                               "ingredients", "unlock", "buff", "pack"])

    json.dump({
        "crops": crops, "flowers": flowers, "fruit_trees": trees,
        "giant_crops": giants, "tea_bushes": bushes,
        "machines": machines, "machine_rules": rules,
        "machine_recipes": machine_recipes,
        "artisan_goods": artisan, "cooking_recipes": recipes,
    }, open(os.path.join(DATA_DIR, "cornucopia.json"), "w", encoding="utf-8"),
        ensure_ascii=False, indent=1)

    # ---------------- 作物 ----------------
    def crop_section(rows: list[dict], title: str, extra_cols: bool, noun: str = "作物") -> str:
        out = []
        headers = ["名称", "英文名", "物品 ID", "种子 ID", "季节", "成熟", "再生", "种子价", "售价", "内容包"]
        if extra_cols:
            headers.append("花色")
        headers.append("特性")
        for season in SEASON_ORDER + ["multi"]:
            if season == "multi":
                group = [r for r in rows if len(r["seasons"]) > 1]
                name = f"多季{noun}"
            else:
                group = [r for r in rows if r["seasons"] == [season]]
                name = f"{SEASON_ZH[season]}季"
            if not group:
                continue
            group.sort(key=lambda r: (r["days"], r["harvest_zh"]))
            body = []
            for r in group:
                line = [r["harvest_zh"], r["harvest_en"], f'`{r["harvest_id"]}`',
                        f'`{r["seed_id"]}`',
                        season_label(r["seasons"]), f'{r["days"]} 天',
                        f'{r["regrow"]} 天' if r["regrow"] else "—",
                        fmt_price(r["seed_price"]), fmt_price(r["price"]),
                        pack_label(r["pack"])]
                if extra_cols:
                    line.append(f'{r["tints"]} 色' if r["tints"] else "—")
                line.append(r["note"] or "—")
                body.append(line)
            out.append(f"### {name}（{len(group)} 种）\n\n" + md_table(headers, body))
        return "\n\n".join(out)

    season_count = Counter()
    for r in crops:
        for s in r["seasons"]:
            season_count[s] += 1

    crops_md = f"""# 作物（More Crops）

`Cornucopia More Crops 1.6.3` 共 **{len(crops)} 种作物**，其中多季作物 {sum(1 for r in crops if len(r['seasons']) > 1)} 种。
季节分布：春 {season_count['spring']}、夏 {season_count['summer']}、秋 {season_count['fall']}、冬 {season_count['winter']}（同一作物跨季重复计入）。

- 「成熟」为 `DaysInPhase` 之和，即种下到首次可收获的天数。
- 「再生」为首次收获后再次结果所需天数，空白表示一次性收获。
- 价格为物品基础售价（普通品质），不含银/金/铱加成。
- 特性列汇总棚架、水田、镰刀收割、多份产出与额外产出概率。

{crop_section(crops, "作物", False, "作物")}
"""
    open(os.path.join(OUT_DIR, "01-crops.md"), "w", encoding="utf-8").write(crops_md)

    # ---------------- 花卉 ----------------
    flower_season = Counter()
    for r in flowers:
        for s in r["seasons"]:
            flower_season[s] += 1
    flowers_md = f"""# 花卉（More Flowers）

`Cornucopia More Flowers 1.5.7` 共 **{len(flowers)} 种花卉**。季节分布：春 {flower_season['spring']}、夏 {flower_season['summer']}、秋 {flower_season['fall']}、冬 {flower_season['winter']}。

- 「花色」为 `TintColors` 定义的染色变体数量，同一株收获时随机取色，售价与名称相同。
- 花卉是蜂箱产蜜与花束类配方的常用原料，可对照 `More Crops` 的蜂箱产物规划。

{crop_section(flowers, "花卉", True, "花卉")}
"""
    open(os.path.join(OUT_DIR, "02-flowers.md"), "w", encoding="utf-8").write(flowers_md)

    # ---------------- 果树 / 巨型作物 / 茶丛 ----------------
    tree_rows = [[t["sapling_zh"], f'`{t["sapling_id"]}`', t["fruit_zh"], f'`{t["fruit_id"]}`',
                  season_label(t["seasons"]), f'{t["mature"]} 天', fmt_price(t["price"])]
                 for t in sorted(trees, key=lambda x: (
                     min([SEASON_ORDER.index(s) for s in x["seasons"] if s in SEASON_ORDER] or [9]),
                     x["sapling_zh"]))]
    giant_rows = [[g["from_zh"], g["size"], f'{g["chance"]*100:.0f}%' if isinstance(g["chance"], (int, float)) else "",
                   g["outputs"], f'`{g["id"]}`'] for g in giants]
    bush_rows = [[b["zh"], season_label(b["seasons"]), f'{b["age"]} 天' if b["age"] else "—",
                  b["outputs"], f'`{b["id"]}`'] for b in bushes]

    trees_md = f"""# 果树、巨型作物与茶丛

## 果树（{len(trees)} 种）

果树苗种下后固定 28 天成熟（数据未覆盖时按原版默认值计），成熟后按季节结果。

{md_table(["树苗", "树苗 ID", "果实", "果实 ID", "结果季节", "成熟", "果实价"], tree_rows)}

## 巨型作物（{len(giants)} 种）

整块作物成型时按概率生成，收获产出多个同名作物，可能带银/金/铱星品质。

{md_table(["触发作物", "占地", "生成概率", "产出", "ID"], giant_rows)}

## 茶丛（{len(bushes)} 种）

{md_table(["名称", "产季", "成熟", "产出", "ID"], bush_rows) if bushes else "_无_"}
"""
    open(os.path.join(OUT_DIR, "03-trees.md"), "w", encoding="utf-8").write(trees_md)

    # ---------------- 加工品 ----------------
    machine_rows = []
    for m in machines:
        rec = machine_recipes.get(m["id"].replace("(BC)", ""), {})
        machine_rows.append([m["zh"], f'`{m["id"]}`',
                             rec.get("ingredients", "原版机器"),
                             rec.get("unlock", "") if rec else "",
                             "新增" if m["custom"] else "原版扩展"])

    goods_rows = []
    produced_by = defaultdict(set)
    for r in rules:
        for oid in r.get("output_ids") or []:
            produced_by[oid].add(r["machine"])
    for c in conversions:
        for name in c["outputs"].split("、"):
            gid = next((g["id"] for g in artisan if g["zh"] == name.split(" ×")[0]), None)
            if gid:
                produced_by[gid].add(c["building_zh"])
    for g in sorted(artisan, key=lambda x: -(x["price"] or 0)):
        buff_bits = []
        for b in g["buffs"]:
            attrs = "、".join(f"{BUFF_ATTR_ZH.get(k, k)}+{v:g}" for k, v in (b["attrs"] or {}).items())
            dur = f'（{round((b["duration"] or 0) / 60, 1)} 小时）' if b.get("duration") else ""
            buff_bits.append(f'{BUFF_ID_ZH.get(b.get("id"), b.get("id") or "增益")}：{attrs}{dur}' if attrs
                             else BUFF_ID_ZH.get(b.get("id"), b.get("id") or "增益"))
        goods_rows.append([g["zh"], g["en"], f'`{g["id"]}`', fmt_price(g["price"]),
                           "、".join(sorted(produced_by.get(g["id"], []))) or "—",
                           CATEGORY_ZH.get(g["category"], "—" if g["category"] == 0 else str(g["category"])),
                           "是" if g["is_drink"] else "",
                           fmt_price(g["edibility"]) if g["edibility"] not in (None, -300) else "不可食用",
                           "；".join(buff_bits) or g["desc"]])

    rule_by_machine = defaultdict(list)
    for r in rules:
        rule_by_machine[r["machine"]].append(r)

    rule_blocks = []
    for name in sorted(rule_by_machine):
        rs = rule_by_machine[name]
        body = [[r["inputs"] or "—", r["outputs"] or "—",
                 f'{r["minutes"]} 分（{r["hours"]} 小时）' if r["minutes"] else "—"]
                for r in rs]
        rule_blocks.append(f"### {name}\n\n" + md_table(["投入", "产出", "耗时"], body))

    custom_rows = [r for r in machine_rows if r[-1] == "新增"]
    vanilla_rows = [r for r in machine_rows if r[-1] != "新增"]
    conv_rows = [[c["building_zh"], c["inputs"], c["outputs"]] for c in conversions]

    artisan_md = f"""# 加工品与机器（Artisan Machines）

`Cornucopia Artisan Machines 1.0.16` 共 **{len(artisan)} 种加工品**、**{len(machines)} 台机器**：{len(custom_rows)} 台为新增机器，{len(vanilla_rows)} 台是在原版机器上追加配方。

## 新增机器与制作配方

{md_table(["机器", "ID", "制作材料", "解锁条件"], [r[:4] for r in custom_rows])}

## 追加配方的原版机器

{md_table(["机器", "ID"], [[r[0], r[1]] for r in vanilla_rows])}

## 加工品清单（按售价降序）

「产出机器」来自机器规则表；标「—」的物品在本模组内没有直接产出机器，多为其他机器的复制对象、烹饪原料，或由联动模组与商店提供。

{md_table(["中文名", "英文名", "ID", "售价", "产出机器", "类别", "饮品", "食用", "说明"], goods_rows)}

## 机器加工配方

按机器分组。耗时单位为游戏分钟（1 小时 = 60 分，一天 = 1440 分）。同一条规则里多个投入用 ` + ` 连接，表示需同时放入。

{chr(10).join(rule_blocks)}

## 建筑加工（磨坊）

磨坊是建筑而非可放置机器，规则写在 `Data/Buildings` 的 `ItemConversions` 中。

{md_table(["建筑", "投入", "产出"], conv_rows) if conv_rows else "_无_"}
"""
    open(os.path.join(OUT_DIR, "04-artisan-goods.md"), "w", encoding="utf-8").write(artisan_md)

    # ---------------- 食谱 ----------------
    recipes_sorted = sorted(recipes, key=lambda r: (-(r["price"] or 0), r["zh"]))
    rec_rows = [[r["zh"], r["en"], f'`{r["id"]}`', fmt_price(r["price"]), r["ingredients"],
                 r["unlock"] if r["unlock"] != "none" else "默认", r["buff"] or "—"]
                for r in recipes_sorted]
    prices = [r["price"] for r in recipes if isinstance(r["price"], int)]
    drinks = sum(1 for r in recipes if r["is_drink"])
    buffed = sum(1 for r in recipes if r["buff"])

    recipes_md = f"""# 烹饪食谱（Cooking Recipes）

`Cornucopia Cooking Recipes 1.0.8` 共 **{len(recipes)} 道菜**，其中饮品 {drinks} 道、带增益 {buffed} 道。
售价区间 {min(prices)}–{max(prices)} 金币，中位数 {sorted(prices)[len(prices)//2]}。

- 「食材」中的「任意蛋 / 任意奶 / 任意鱼」为原版类别匹配，任意符合类别的物品都可放入。
- 「解锁」已转写为中文：`f 某人 N` → 某村民好感 N 级，`s 技能 N` → 技能 N 级，`l N` → 幸运 N；`默认` 表示无额外条件。
- 本模组的菜全部可上你的餐厅菜单，`data/cooking-recipes.csv` 可按售价排序筛选。

{md_table(["菜名", "英文名", "ID", "售价", "食材", "解锁", "增益"], rec_rows)}
"""
    open(os.path.join(OUT_DIR, "05-cooking-recipes.md"), "w", encoding="utf-8").write(recipes_md)

    # ---------------- README ----------------
    artisan_prices = [g["price"] for g in artisan if isinstance(g["price"], int)]
    art_median = sorted(artisan_prices)[len(artisan_prices) // 2]
    art_le400 = sum(1 for x in artisan_prices if x <= 400)

    readme = f"""# Cornucopia 内容参考

从以下四个 Content Patcher 模组中提取的作物、花卉、加工品与食谱清单，用于规划自研模组需要新增或兼容的内容。

| 模组 | 版本 | 提取内容 |
| --- | --- | --- |
| Cornucopia More Crops | 1.6.3 | {len(crops)} 种作物、{len([t for t in trees if t['mod']=='crops'])} 种果树、{len([g for g in giants if g['mod']=='crops'])} 种巨型作物 |
| Cornucopia More Flowers | 1.5.7 | {len(flowers)} 种花卉、{len([t for t in trees if t['mod']=='flowers'])} 种果树、{len([b for b in bushes if b['mod']=='flowers'])} 种茶丛 |
| Cornucopia Artisan Machines | 1.0.16 | {len(artisan)} 种加工品、{len(machines)} 台机器、{len(rules)} 条加工规则 |
| Cornucopia Cooking Recipes | 1.0.8 | {len(recipes)} 道菜 |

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

- 这四个模组的内容受 `config.json` 开关控制（如 `Enable Extended Crops Pack`、`Enable Herbs Pack`）。关闭开关后对应条目不会加载，引用前先确认玩家配置。作物按内容包分布：基础包 {sum(1 for c in crops if pack_label(c['pack']) == '基础包')} 种、扩展作物包 {sum(1 for c in crops if pack_label(c['pack']) == '扩展作物包')} 种、香草包 {sum(1 for c in crops if pack_label(c['pack']) == '香草包')} 种；花卉基础包 {sum(1 for f in flowers if pack_label(f['pack']) == '基础包')} 种、扩展花卉包 {sum(1 for f in flowers if pack_label(f['pack']) == '扩展花卉包')} 种。
- 加工品与菜品的 ID 均以 `Cornucopia_` 前缀开头，与自研模组的 ID 不冲突，可以直接在任务、商店、菜单里引用。新增物品建议统一用 `Commerce_` 前缀，避免与这些模组或后续更新撞名。
- 餐厅与摊位按「能摆上桌且有售价的物品」判断可售性，加工品与菜品都符合条件；`data/artisan-goods.csv`、`data/cooking-recipes.csv` 的 `price` 列可直接用于定价参考。
- 官方中文把 `Wheat Flour` 译作「大麦粉」、`Rice` 译作「大米」，引用原版食材时以 `data/vanilla-names.json` 的 `zh` 字段为准。

## 可以怎么用

| 目标 | 用哪份数据 | 具体做法 |
| --- | --- | --- |
| 摊位/店铺选品 | `artisan-goods.csv`、`cooking-recipes.csv` | 加工品中位价 {art_median}，{art_le400}/{len(artisan_prices)} 种在 400 以内；菜品 {min(prices)}–{max(prices)}，按 `price` 排序即可排出早中后期货架梯度 |
| 餐厅菜单 | `cooking-recipes.csv` | 525 道菜可直接上菜单，`ingredients` 列可用于设计备餐成本；带增益的 224 道适合做高价菜 |
| 当季采购订单 | `crops.csv`、`flowers.csv` | 按 `seasons` + `days` 挑 4–6 天成熟的作物做短周期订单，避免选 12 天以上的长周期作物 |
| 加工链任务 | `machine-rules.csv` | 用「原料 → 加工品」链路设计交付任务，例如牛奶 → 黄油、玉米 → 玉米粉 |
| 兼容性判断 | `cornucopia.json` 的 `pack` 字段 | 引用前检查玩家是否开启对应内容包，未开启时改用基础包物品 |

## 重新生成

```bash
python scripts/extract_cornucopia_reference.py
```

脚本读取 `MODS_DIR` 指向的四个模组目录，并复用 `data/vanilla-names.json` 解析原版物品名。模组更新后重跑即可刷新。
"""
    open(os.path.join(OUT_DIR, "README.md"), "w", encoding="utf-8").write(readme)

    print("crops", len(crops), "flowers", len(flowers), "trees", len(trees),
          "giants", len(giants), "bushes", len(bushes))
    print("machines", len(machines), "rules", len(rules), "artisan", len(artisan), "recipes", len(recipes))
    print("written to", OUT_DIR)


if __name__ == "__main__":
    main()
