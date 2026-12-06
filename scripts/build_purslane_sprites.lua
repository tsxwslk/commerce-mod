-- build_purslane_sprites.lua
-- 在 Aseprite 里逐像素绘制两张《星露谷物语》16x16 物件贴图并导出透明 PNG。
-- 运行：aseprite -b --script scripts/build_purslane_sprites.lua
-- 直接以 16x16 RGB 画布生成，不放大绘制、不缩放导出。

local OUT = "D:/commerce mod/src/CommerceMod.ContentPack/assets"

-- 固定色板（字符 -> HEX），两张图共用一张表但互不混用色组
local PALETTE = {
  -- 马齿苋
  k = 0x00271C, -- 深绿轮廓（近黑青绿）
  d = 0x004C42, -- 叶影（暗青绿）
  g = 0x007062, -- 叶面（中青绿）
  l = 0x00A878, -- 嫩叶高光（亮青绿）
  s = 0xB04132, -- 茎影（明亮砖红）
  r = 0xE86A4E, -- 茎亮部（珊瑚红高光）
  -- 马齿苋炒蛋
  K = 0x5B6470, -- 盘沿深色
  B = 0xAAB7BF, -- 盘面
  W = 0xE6E7DA, -- 盘沿亮部
  o = 0xBD7E32, -- 蛋影
  e = 0xE8AE46, -- 蛋主体
  h = 0xFFE497, -- 嫩蛋高光
  v = 0x465D38, -- 菜叶深色
  L = 0x77944A, -- 菜叶亮部
}

-- 夏季野菜·马齿苋：斜向匍匐的红褐茎 + 三簇匙形厚叶，中心偏下
local PURSLANE = {
  "................", -- 0
  "................", -- 1
  "................", -- 2
  "................", -- 3
  ".....llg........", -- 4
  ".....ggd..llg...", -- 5
  "....lg....kgd...", -- 6
  "..llgdll...lg...", -- 7
  "..gk.gkd...kd...", -- 8
  ".lg....s..s.d...", -- 9
  ".kds...sssrsss..", -- 10
  "...s.srsr.......", -- 11
  "..ssrs..........", -- 12
  "................", -- 13
  "................", -- 14
  "................", -- 15
}

-- 料理·马齿苋炒蛋：浅灰蓝椭圆小盘 + 三块炒蛋 + 四小簇菜叶
local EGGS = {
  "................", -- 0
  "................", -- 1
  "................", -- 2
  "................", -- 3
  "................", -- 4
  "....WWWWWWWW....", -- 5
  "..WWhhevLhheWW..", -- 6
  ".WBhhheevhheoBW.", -- 7
  ".WBeeeoBBeeeoBK.", -- 8
  ".WBoooBvLvooBBK.", -- 9
  ".WBvLhhhheBLvBK.", -- 10
  ".WBBeeoeeooBBBK.", -- 11
  "..KBBeheooBBBK..", -- 12
  "...KKBBBBBBKK...", -- 13
  ".....KKKKKK.....", -- 14
  "................", -- 15
}

local SPRITES = {
  { name = "Purslane",               rows = PURSLANE, layer = "马齿苋" },
  { name = "PurslaneScrambledEggs", rows = EGGS,     layer = "炒蛋与盘" },
}

local function colorOf(ch)
  local hex = assert(PALETTE[ch], "未知色板字符: " .. ch)
  return Color { r = (hex >> 16) & 0xFF, g = (hex >> 8) & 0xFF, b = hex & 0xFF, a = 255 }
end

for _, spec in ipairs(SPRITES) do
  assert(#spec.rows == 16, spec.name .. " 行数不是 16")
  for y = 1, 16 do
    assert(#spec.rows[y] == 16, spec.name .. " 第 " .. y .. " 行宽度不是 16")
    for x = 1, 16 do
      local ch = spec.rows[y]:sub(x, x)
      if ch ~= "." then assert(PALETTE[ch], spec.name .. " 未知字符 " .. ch) end
    end
  end

  local spr = Sprite(16, 16, ColorMode.RGB)
  assert(spr.width == 16 and spr.height == 16 and spr.colorMode == ColorMode.RGB)
  assert(#spr.frames == 1)
  spr.layers[1].name = spec.layer

  local img = Image(16, 16, ColorMode.RGB)
  for y = 1, 16 do
    for x = 1, 16 do
      local ch = spec.rows[y]:sub(x, x)
      if ch ~= "." then img:drawPixel(x - 1, y - 1, colorOf(ch)) end
    end
  end
  spr:newCel(spr.layers[1], 1, img, Point(0, 0))

  -- 自检：alpha 二值、底行全透明、单帧
  local cel = spr.cels[1].image
  for y = 0, 15 do
    for x = 0, 15 do
      local a = app.pixelColor.rgbaA(cel:getPixel(x, y))
      assert(a == 0 or a == 255, "半透明像素 @" .. x .. "," .. y)
      if y == 15 then assert(a == 0, "底行不透明 @" .. x) end
    end
  end

  local path = OUT .. "/" .. spec.name .. ".png"
  spr:saveCopyAs(path)
  spr:close()
  print("saved: " .. path)
end
