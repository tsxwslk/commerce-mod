-- build_roasted_summer_vegetables.lua
-- 在 Aseprite 里逐像素绘制《星露谷物语》16x16 料理图标「烤夏蔬」并导出透明 PNG。
-- 运行：aseprite -b --script scripts/build_roasted_summer_vegetables.lua
-- 直接以 16x16 RGB 画布生成，不放大绘制、不缩放导出。

local OUT = "D:/commerce mod/src/CommerceMod.ContentPack/assets"
local NAME = "RoastedSummerVegetables"

-- 固定色板（字符 -> HEX）
local PALETTE = {
  K = 0x6B534A, -- 盘沿阴影（暖灰褐）
  B = 0xB8A58D, -- 盘面暗部
  W = 0xF0DFBE, -- 盘沿亮部
  t = 0x9E3E30, -- 番茄皮
  c = 0xDC633B, -- 番茄切面
  h = 0xF39353, -- 切面亮部（汁水）
  p = 0x71362F, -- 辣椒阴影
  q = 0xBA4938, -- 辣椒亮面
  b = 0x543A2F, -- 烤焦边
  o = 0xF8C36A, -- 油光
}

-- 轻俯视暖白椭圆浅盘，盘上两块橙红番茄、两条暗红辣椒、3 处焦边、2 点油光。
-- 盘宽 14（x=1..14）、高 10（y=5..14）；左右各 1 px 透明、底部 1 px 透明。
local ROWS = {
  "................", -- 0
  "................", -- 1
  "................", -- 2
  "................", -- 3
  "................", -- 4
  "....WWWWWWWW....", -- 5  上侧盘沿（最亮）
  "..WWtoctqBBBWW..", -- 6  A 番茄顶行 + 辣椒竖条
  ".WBBthctptccctW.", -- 7  A 汁水亮部 + B 番茄顶行
  ".WBBBtcbqtchotK.", -- 8  A 焦边收窄 + B 切面亮部与油光
  ".WBBBBBBqtbtBBK.", -- 9  B 楔形收窄
  ".WBpqtcctqpqBBK.", -- 10 压 A 下缘的辣椒条 + C 番茄顶行
  ".WBBqBtctBBBBBK.", -- 11 C 楔形收窄
  "..KWWWWWWWWWWK..", -- 12 前侧露出的浅色盘沿
  "...KKBBBBBBKK...", -- 13
  ".....KKKKKK.....", -- 14 盘底暗沿
  "................", -- 15
}

local function colorOf(ch)
  local hex = assert(PALETTE[ch], "未知色板字符: " .. ch)
  return Color { r = (hex >> 16) & 0xFF, g = (hex >> 8) & 0xFF, b = hex & 0xFF, a = 255 }
end

-- 网格自检
assert(#ROWS == 16, "行数不是 16")
for y = 1, 16 do
  assert(#ROWS[y] == 16, "第 " .. y .. " 行宽度不是 16")
  for x = 1, 16 do
    local ch = ROWS[y]:sub(x, x)
    if ch ~= "." then assert(PALETTE[ch], "未知字符 " .. ch) end
  end
end

local spr = Sprite(16, 16, ColorMode.RGB)
assert(spr.width == 16 and spr.height == 16 and spr.colorMode == ColorMode.RGB)
assert(#spr.frames == 1)
spr.layers[1].name = "烤夏蔬"

local img = Image(16, 16, ColorMode.RGB)
for y = 1, 16 do
  for x = 1, 16 do
    local ch = ROWS[y]:sub(x, x)
    if ch ~= "." then img:drawPixel(x - 1, y - 1, colorOf(ch)) end
  end
end
spr:newCel(spr.layers[1], 1, img, Point(0, 0))

-- 自检：alpha 二值、底行与左右列全透明、单帧
local cel = spr.cels[1].image
local visible = 0
for y = 0, 15 do
  for x = 0, 15 do
    local a = app.pixelColor.rgbaA(cel:getPixel(x, y))
    assert(a == 0 or a == 255, "半透明像素 @" .. x .. "," .. y)
    if a == 255 then visible = visible + 1 end
    if y == 15 then assert(a == 0, "底行不透明 @" .. x) end
    if x == 0 or x == 15 then assert(a == 0, "左右列不透明 @" .. x .. "," .. y) end
  end
end
assert(visible == 118, "可见像素数不是 118，而是 " .. visible)

local path = OUT .. "/" .. NAME .. ".png"
spr:saveCopyAs(path)
spr:close()
print("saved: " .. path .. " (" .. visible .. " px)")
