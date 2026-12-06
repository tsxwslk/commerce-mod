-- Aseprite: -b -script-param output=PATH -script scripts/build_quail_sprites.lua
-- Each pose is drawn on a 16 x 16 tile. Feet share the same baseline.
local output = assert(app.params.output, "Supply the output directory")
local rgba = app.pixelColor.rgba
local palette = {
  k = {56, 39, 38}, d = {85, 55, 47}, b = {117, 74, 53},
  r = {153, 99, 63}, t = {188, 133, 82}, g = {221, 171, 106},
  f = {237, 195, 127}, c = {246, 219, 166}, h = {255, 237, 191},
  l = {155, 87, 58}, p = {204, 129, 80}, e = {35, 26, 30}
}
local colors = {}
for key, color in pairs(palette) do
  colors[key] = rgba(color[1], color[2], color[3], 255)
end

-- Front, right and back views, followed by sleeping and feeding poses.
local adult = {
  front = {4, 4, {
    "..kddk..", ".krttrk.", ".dceecd.", ".dghhgd.", "kdhpphdk",
    "kbhcchbk", "krcddcrk", ".kbccbk.", "..kddk.."
  }},
  side = {2, 4, {
    "......kdk...", ".....krrtk..", ".....dcchrk.", "....dbcecdlp",
    ".kdbrrghhdk.", "kdbrdthhcd..", ".kbrgddcbd..", "..kdrccbd...",
    "...kkddk...."
  }},
  back = {4, 4, {
    "..kddk..", ".krttrk.", ".dtdrtd.", ".drrrbd.", "kdrtdbdk",
    "kbrdbtbk", "kbtdrdbk", ".kdbbdk.", "..kddk.."
  }},
  sleep = {2, 7, {
    "....kdddk...", "..kdrtrrbd..", ".kbrbdcrbdk.", "kdbtrchdkdk.",
    ".kbrdchcbd..", "..kdrrrrdk..", "...kkkkkk..."
  }},
  peck = {2, 6, {
    "...kdddk....", "..kbrtrbd...", ".kbrbdbtbd..", "kdbrtbrrrdk.",
    ".kbrgdchcrdk", "..kdbcchcecp", "...kkdddkdp.", ".....p.l...."
  }}
}

local baby = {
  front = {5, 7, {
    ".kddk.", "kgtfgk", "kceeck", "kchphk", "dghhgd", ".kddk."
  }},
  side = {4, 7, {
    "....kdk..", "...dgtgd.", "...dgedkp", ".kdbfcfd.", "kdgtfccd.",
    ".kdbddk.."
  }},
  back = {5, 7, {
    ".kddk.", "kgtfgk", "dgdbgd", "dgtrgd", "dgdbgd", ".kddk."
  }},
  sleep = {4, 9, {
    "...kddk..", ".kdbgtgd.", "kdgtcdhdk", ".kdbfccdk", "..kkddkk."
  }},
  peck = {4, 8, {
    "..kddk...", ".kgtfgd..", "kdbrgcgd.", ".kdfccecp", "..kkddkk.", "....p.l.."
  }}
}

local egg = {5, 5, {
  "..kk..", ".khck.", ".khdk.", "kchcck",
  "kdccdk", "kcgbtk", ".kkkk."
}}

local function draw(image, pose, x, y)
  for row, line in ipairs(pose[3]) do
    for column = 1, #line do
      local color = colors[line:sub(column, column)]
      if color then
        local dx, dy = pose[1] + column - 1, pose[2] + row - 1
        assert(dx >= 0 and dx < 16 and dy >= 0 and dy < 16)
        image:putPixel(x + dx, y + dy, color)
      end
    end
  end
end

local function feet(image, x, y, facing, step)
  local left, right = 6, 9
  if facing == "side" then left, right = 7, 10 end
  for i, foot in ipairs({left, right}) do
    local raised = step == i
    local color = i == 1 and colors.l or colors.p
    image:putPixel(x + foot, y + 13, colors.l)
    image:putPixel(x + foot + (raised and 1 or 0), y + (raised and 13 or 14), color)
  end
end

local function drawWalk(image, poses, facing, frame, x, y)
  local bob = (frame == 1 or frame == 3) and 1 or 0
  draw(image, poses[facing], x, y - bob)
  if bob == 1 then
    local left, right = 6, 9
    if facing == "side" then left, right = 7, 10 end
    image:putPixel(x + left, y + 12, colors.l)
    image:putPixel(x + right, y + 12, colors.l)
  end
  local step = ({0, 1, 0, 2})[frame + 1]
  feet(image, x, y, facing, step)
end

local function save(image, filename)
  local sprite = Sprite(image.width, image.height, ColorMode.RGB)
  sprite:newCel(sprite.layers[1], 1, image)
  sprite:saveCopyAs(app.fs.joinPath(output, filename))
  sprite:close()
end

if app.params.preview then
  local preview = Image(48, 32, ColorMode.RGB)
  for y = 0, 31 do
    for x = 0, 47 do
      preview:putPixel(x, y, y < 16 and rgba(196, 149, 103, 255) or rgba(135, 163, 97, 255))
    end
  end
  for _, y in ipairs({0, 16}) do
    drawWalk(preview, adult, "side", 0, 0, y)
    drawWalk(preview, baby, "side", 0, 16, y)
    draw(preview, egg, 32, y)
  end
  local scaled = Image(192, 128, ColorMode.RGB)
  for y = 0, 127 do
    for x = 0, 191 do
      scaled:putPixel(x, y, preview:getPixel(x // 4, y // 4))
    end
  end
  save(scaled, "QuailPreview.png")
  return
end

local function makeSheet(poses, filename)
  local sheet = Image(64, 80, ColorMode.RGB)
  for row, facing in ipairs({"front", "side", "back"}) do
    for frame = 0, 3 do
      drawWalk(sheet, poses, facing, frame, frame * 16, (row - 1) * 16)
    end
  end

  draw(sheet, poses.sleep, 0, 48)
  for index, facing in ipairs({"front", "side", "back"}) do
    drawWalk(sheet, poses, facing, 0, index * 16, 48)
    local eyeX, eyeY = 0, 0
    if facing == "front" then eyeX, eyeY = 6, poses == baby and 9 or 6 end
    if facing == "side" then eyeX, eyeY = poses == baby and 9 or 9, poses == baby and 9 or 7 end
    if facing == "back" then eyeX, eyeY = 7, 8 end
    sheet:putPixel(index * 16 + eyeX, 48 + eyeY, colors.d)
    if facing == "front" then
      sheet:putPixel(index * 16 + 9, 48 + eyeY, colors.d)
    end
  end
  drawWalk(sheet, poses, "side", 0, 0, 64)
  draw(sheet, poses.peck, 16, 64)
  draw(sheet, poses.peck, 32, 65)
  drawWalk(sheet, poses, "side", 0, 48, 64)
  save(sheet, filename)
end

makeSheet(adult, "Quail.png")
makeSheet(baby, "BabyQuail.png")
local shop = Image(32, 16, ColorMode.RGB)
drawWalk(shop, adult, "side", 0, 8, 0)
save(shop, "QuailShop.png")
local icon = Image(16, 16, ColorMode.RGB)
draw(icon, egg, 0, 0)
save(icon, "QuailEgg.png")
