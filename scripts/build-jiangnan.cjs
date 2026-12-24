// Original pixel sprites for the Jiangnan pack. Run with node scripts/build-jiangnan.cjs.
const fs = require('node:fs'),
  path = require('node:path'),
  zlib = require('node:zlib');
const out = path.join(__dirname, '../src/CommerceMod.ContentPack/assets');
let seed = 1436;
function rand(n) {
  seed = (Math.imul(1664525, seed) + 1013904223) >>> 0;
  return Math.floor((seed / 4294967296) * n);
}
function uint(n) {
  let b = Buffer.alloc(4);
  b.writeUInt32BE(n >>> 0);
  return b;
}
function chunk(type, buf) {
  let d = Buffer.concat([Buffer.from(type), buf]),
    crc = -1;
  for (let a of d) {
    crc ^= a;
    for (let i = 0; i < 8; i++) crc = crc & 1 ? 0xedb88320 ^ (crc >>> 1) : crc >>> 1;
  }
  return Buffer.concat([uint(buf.length), d, uint(~crc)]);
}
function canvas(w, h) {
  return { w, h, p: Array(w * h).fill(null) };
}
function save(name, c) {
  let raw = Buffer.alloc((4 * c.w + 1) * c.h);
  c.p.forEach((v, i) => {
    if (v) raw.writeUInt32BE(parseInt(v + 'ff', 16), 4 * i + 1 + Math.floor(i / c.w));
  });
  fs.writeFileSync(
    path.join(out, `Jiangnan${name}.png`),
    Buffer.concat([
      Buffer.from('89504e470d0a1a0a', 'hex'),
      chunk('IHDR', Buffer.concat([uint(c.w), uint(c.h), Buffer.from([8, 6, 0, 0, 0])])),
      chunk('IDAT', zlib.deflateSync(raw, { level: 9 })),
      chunk('IEND', Buffer.alloc(0)),
    ]),
  );
}
let c;
function start(w = 16, h = 16) {
  c = canvas(w, h);
}
function put(x, y, col) {
  x = Math.round(x);
  y = Math.round(y);
  if (x >= 0 && x < c.w && y >= 0 && y < c.h) c.p[y * c.w + x] = col;
}
function blit(dst, x, y) {
  c.p.forEach((v, i) => {
    if (v) dst.p[(y + Math.floor(i / c.w)) * dst.w + x + (i % c.w)] = v;
  });
}
function rect(x, y, w, h, v) {
  for (let i = 0; i < w; i++) for (let j = 0; j < h; j++) put(x + i, y + j, v);
}
function line(x, y, u, v, k) {
  let n = Math.max(1, Math.abs(x - u), Math.abs(y - v));
  for (let i = 0; i <= n; i++) put(x + ((u - x) * i) / n, y + ((v - y) * i) / n, k);
}
function oval(x, y, a, b, v) {
  for (let i = -a; i <= a; i++)
    for (let j = -b; j <= b; j++)
      if ((i * i) / (a + 0.28) ** 2 + (j * j) / (b + 0.28) ** 2 <= 1) put(x + i, y + j, v);
}
function edge(color) {
  let p = c.p.slice();
  for (let y = 0; y < c.h; y++)
    for (let x = 0; x < c.w; x++) {
      let i = y * c.w + x;
      if (!p[i] && ((x && p[i - 1]) || (x + 1 < c.w && p[i + 1]) || p[i + c.w] || p[i - c.w]))
        put(x, y, color);
    }
}
const ink = '482735',
  wood = '804133',
  ivory = 'fff1bf',
  snow = 'fff9dd',
  leaf = '407238',
  mint = '94ce57',
  lime = 'd3eb70',
  gold = 'ffb939';
const pal = (s) => s.split(' '),
  green = pal('1d4b3a 377343 66a745 a4d851 e0f481'),
  blue = pal('1c4250 236966 4b9c82 88c7a0 d0edb6'),
  red = pal('60223a 9d2540 d64444 fa6961 ffb091'),
  amber = pal('843a29 c45b20 ef8b21 ffc44a fff595'),
  brown = pal('4c2930 804132 a45b38 da9554 f7c778'),
  cream = pal('89533c b97b4a e6b875 ffe2a2 fff8d1'),
  violet = pal('3c2442 663150 97456a cd7591 f7abc2'),
  rice = pal('766060 ab8580 deb79a ffebcc fffef2');
function ball(x, y, a, b, p) {
  oval(x, y, a, b, p[0]);
  oval(x, y - 1, a - 1, b - 1, p[2]);
  oval(x - 1, y - 1, Math.max(0, a - 2), Math.max(0, b - 2), p[3]);
  put(x - 1, y - b + 1, p[4]);
  if (a > 3) put(x - 2, y - b + 2, p[4]);
}
function sprig(x, y, u, v, p) {
  line(x, y, u, v, p[0]);
  let n = Math.max(Math.abs(u - x), Math.abs(v - y));
  for (let i = 2; i < n; i += 2) {
    let a = x + ((u - x) * i) / n,
      b = y + ((v - y) * i) / n,
      s = i % 4 ? 1 : -1;
    line(a, b, a + s * 2, b - 2, p[2]);
    put(a + s, b - 2, p[3]);
    put(a + s, b, p[1]);
  }
  put(u, v, p[4]);
}
function greens(p, type) {
  for (let [x, y] of [
    [3, 6],
    [5, 3],
    [8, 2],
    [11, 4],
    [13, 7],
  ]) {
    line(7, 13, x, y, p[1]);
    if (type === 1) {
      ball(x, y + 1, 2, 2, p);
      put(x + 1, y, p[1]);
    } else if (type === 2) {
      sprig(8, 13, x, y, p);
      line(8, 12, x, y + 1, green[3]);
    } else {
      line(7, 12, x, y, p[2]);
      line(8, 12, x, y + 1, p[3]);
      put(x, y, p[4]);
      put(x + 1, y + 1, p[1]);
    }
  }
  line(5, 10, 10, 11, wood);
  line(5, 9, 10, 10, gold);
  rect(7, 12, 2, 2, cream[3]);
}
function bud(x, y, p) {
  line(x - 3, y - 2, x + 2, y + 1, p[1]);
  line(x - 3, y - 3, x, y, p[3]);
  line(x, y, x + 3, y - 3, p[1]);
  put(x + 2, y - 3, p[3]);
  put(x + 1, y - 1, p[2]);
}
function jar(p) {
  rect(5, 2, 6, 3, brown[1]);
  rect(6, 3, 3, 2, brown[4]);
  rect(4, 5, 8, 8, p[0]);
  rect(3, 7, 10, 5, p[1]);
  rect(4, 6, 7, 6, p[2]);
  rect(5, 6, 2, 5, p[3]);
  rect(5, 13, 6, 1, p[0]);
  rect(4, 5, 8, 1, ivory);
  rect(5, 7, 6, 4, cream[3]);
  rect(6, 8, 4, 2, p[1]);
  put(4, 7, snow);
  put(4, 8, ivory);
  put(6, 2, snow);
}
function sack(p) {
  oval(8, 10, 5, 4, brown[1]);
  oval(7, 9, 4, 4, brown[3]);
  rect(5, 7, 2, 5, brown[4]);
  rect(4, 4, 8, 2, brown[2]);
  rect(5, 3, 6, 2, cream[3]);
  oval(8, 4, 3, 1, p[3]);
  put(7, 3, p[4]);
  rect(4, 6, 8, 1, wood);
  rect(6, 8, 5, 4, cream[4]);
  rect(7, 9, 3, 2, p[1]);
  put(8, 9, p[3]);
}
const items = canvas(128, 96);
function icon(id, fn, outline = true) {
  start();
  fn();
  if (outline) edge(ink);
  blit(items, (id % 8) * 16, Math.floor(id / 8) * 16);
}
icon(0, () => {
  ball(10, 7, 4, 3, brown);
  bud(10, 4, green);
  ball(6, 10, 5, 3, brown);
  line(2, 10, 9, 11, brown[1]);
  oval(6, 8, 3, 1, ivory);
  put(5, 7, snow);
});
icon(1, () => {
  for (let [x, y] of [
    [5, 5],
    [10, 8],
    [6, 11],
  ]) {
    ball(x, y, 4, 2, blue);
    line(x - 2, y + 1, x + 2, y - 1, green[3]);
  }
  sprig(5, 13, 10, 3, violet);
});
icon(2, () => {
  for (let x of [3, 7, 11]) {
    line(7, 13, x + 1, 2, brown[3]);
    for (let i = 0; i < 6; i++) {
      let u = x + (i % 2 ? 1 : -1),
        v = i + 3;
      line(x + 1, v + 1, u, v - 1, brown[1]);
      put(u, v - 1, cream[3]);
    }
  }
  rect(5, 10, 5, 1, red[2]);
  rect(7, 11, 2, 3, cream[2]);
});
icon(3, () => {
  ball(7, 7, 5, 5, violet);
  for (let i = 0; i < 20; i++) put(4 + rand(7), 4 + rand(6), violet[rand(4)]);
  for (let [x, y] of [
    [10, 10],
    [5, 12],
    [12, 7],
  ])
    ball(x, y, 2, 2, rice);
});
icon(4, () => {
  ball(6, 10, 4, 4, cream);
  ball(11, 8, 3, 3, rice);
  line(7, 7, 5, 3, cream[2]);
  line(5, 3, 7, 1, leaf);
  line(11, 6, 12, 3, mint);
  line(4, 10, 6, 11, cream[2]);
});
icon(5, () => greens(green, 2));
icon(6, () => {
  for (let x of [4, 9]) {
    line(x, 12, x + 3, 2, leaf);
    line(x, 11, x + 4, 3, mint);
    line(x, 10, x, 3, green[2]);
    oval(x, 10, 2, 3, cream[2]);
    oval(x, 9, 1, 3, snow);
    line(x + 1, 11, x + 3, 6, green[3]);
  }
});
icon(7, () => greens(green, 1));
icon(8, () => greens(blue, 2));
icon(9, () => {
  for (let x = 1; x < 15; x++) {
    let y = 7 + Math.round(Math.abs(x - 7) * 0.6);
    line(x, y, x, Math.min(13, y + Math.min(x - 1, 14 - x, 3)), violet[0]);
    put(x, y, violet[2]);
  }
  ball(8, 8, 4, 3, violet);
  line(6, 6, 3, 2, violet[1]);
  line(10, 6, 13, 2, violet[1]);
  put(5, 4, violet[3]);
  put(11, 4, violet[3]);
});
// FruitTree.draw also uses these 16px inventory sprites on the canopy.
// Keep the highlights and the outline legible against leaves as well as paper.
function treeProduce(id, colors, rows) {
  if (rows.length !== 14 || rows.some((row) => row.length !== 14))
    throw Error(`Invalid produce sprite ${id}`);
  icon(id, () => stamp(1, 1, rows.join('/'), colors));
}
// Copper leaves and folded burgundy tips on stems that share one fresh cut.
treeProduce(
  10,
  {
    ...pal('5c2032 98283c c03c41 e56342 ff9f67'),
    p: 'ad385e',
    v: 'ec8190',
    h: 'ffc38a',
    s: 'eb9361',
    b: 'a65639',
    w: 'ffedba',
  },
  [
    '.....v.p......',
    '.....p32.v....',
    '..43.4212.....',
    '...32s032.....',
    '....sh.2......',
    '.432sb........',
    '...hs......v..',
    '...sb...v1p.v.',
    '..hs...432.3p.',
    '..sb..s1bs4vpv',
    '.hs.bshs.31.21',
    '.sbbsb..2.1..p',
    'hwsb....1.....',
    'wb............',
  ],
);
// Loquats have a dimpled orange peel and a dark calyx at the blossom end.
treeProduce(
  11,
  {
    ...pal('8b3822 c65417 ef8314 ffb329 ffda57'),
    w: 'fff9b3',
    d: '1c4834',
    g: '438535',
    l: '9bcf41',
    b: '884529',
    k: ink,
  },
  [
    '...llg...b....',
    '.glgglg.bgllg.',
    'gldddggbglgggd',
    'd..334bdbddggd',
    '..34432033..dd',
    '.34w433k3432..',
    '.44332k4ww322.',
    '343232k4w43321',
    '332320k4433321',
    '232210k3432321',
    '.1k0k0k3323221',
    '..0k0..23b201.',
    '.......1bkk01.',
    '........0b01..',
  ],
);
// A single bayberry. Staggered drupelets shift from rose to wine in shadow.
treeProduce(
  12,
  {
    ...pal('470f2c 751135 9f123c cb2045 ef4152 ff8272 ffbaa0'),
    d: '19483d',
    g: '347e55',
    l: '8fc753',
    b: '7d4031',
  },
  [
    '...glg...b....',
    '..glglg.b.....',
    '.gdgdggbgd....',
    '...d.323.32...',
    '...435465323..',
    '..3642342451..',
    '..42535323232.',
    '.353432435121.',
    '..32451322312.',
    '.232342431210.',
    '..3412312231..',
    '..213123102...',
    '....2011210...',
    '.....0100.....',
  ],
);
// Four-petalled golden florets, with only a few leaves peeking out at the base.
treeProduce(
  13,
  {
    ...pal('b7540c e77c08 fda207 ffbe10 ffdf37 fff397'),
    d: '426429',
    g: '8dac2b',
    l: 'c4d94c',
    b: '9c5d27',
  },
  [
    '.........5....',
    '....5...504...',
    '...504.214..4.',
    '.3..4315.21503',
    '403..2504.314.',
    '.314..1415....',
    '..504312504.3.',
    'l..415..241403',
    'glg.504.3..31.',
    '.gd214.403.d..',
    '..gbd.213dg...',
    '..gb.403.g....',
    '...bg.3...g...',
    '..b...........',
  ],
);

function bloom(x, y) {
  rect(x - 1, y, 3, 1, gold);
  rect(x, y - 1, 1, 3, amber[3]);
  put(x, y, amber[1]);
  put(x - 1, y - 1, ivory);
}
// Pixel motifs, positioned by their top left corner. A dot leaves the layer below intact.
function stamp(x, y, rows, colors, flip = false) {
  rows.split('/').forEach((row, dy) => {
    [...row].forEach((key, dx) => {
      if (key === '.') return;
      if (!colors[key]) throw Error(`Missing color ${key} in ${rows}`);
      put(x + (flip ? row.length - dx - 1 : dx), y + dy, colors[key]);
    });
  });
}
// The same gusset, zigzag seam and paper highlights as SpringProduce slots 0, 2 and 4.
const packet = [
  '...AAAAAAAAAA...',
  '..ABBBCCCCCCDA..',
  '..ABDEDEDEDEEA..',
  '...ABBBCCCCDA...',
  '...ABBBBCCCCDA..',
  '..ABBBBBBBCCDA..',
  '..ABBBBBBBCCDA..',
  '.ACBBBBBBBCCDA..',
  '.ACBBBBBBBCCDEA.',
  '.ADCBBBBBBCCDEA.',
  '.AEDCCCCCCDDEEA.',
  '.AAEDDDDDDDEEAA.',
  '..AAAAAAAAAAAA..',
].join('/');
const labels = [
  ['eb9660', 'ac4f37', '..g.l../..dgd../.bbbbb./btwwssb/bssrrrb/.bbbbb.'],
  ['73ccba', '338f87', '.dd..p./dlgd.pp/.dd.p../..ddddd/.dlgggd/..dddd.'],
  ['ffbd28', 'e77d29', '...s.s./.s.rstb/.rbtrb./.tbrb../..br.../.rb....'],
  ['d899c4', 'a25183', '..p.p../.pPnpp./pPnpppb/ppbppbw/.pbwwbs/..bbsb.'],
  ['f6ba77', 'c77b40', '...d.../..lg.../...r.b./.rrrbsb/rwwtsrb/.rssrb.'],
  ['aed65d', '57933c', '..lg..g/g.dg.lg/ld.gl.d/.glg.g./..dgl../...d...'],
];
labels.forEach(([D, E, motif], i) =>
  icon(
    14 + i,
    () => {
      stamp(0, 2, packet, { A: '402538', B: 'fff4bf', C: 'ffe39b', D, E });
      stamp(4, 6, motif, {
        d: i === 1 ? '236059' : '306245',
        g: i === 1 ? '429781' : '56933c',
        l: i === 1 ? '83d1a0' : 'a8cf40',
        b: '683036',
        r: 'ad5436',
        s: 'e38c3d',
        t: 'ffd56b',
        w: snow,
        p: '853860',
        P: 'c45087',
        n: 'ff98bb',
      });
    },
    false,
  ),
);
// The root wrap is shared. Each crown repeats the leaf shape of its field sapling.
const nursery = [
  '.......p...../....pp.Pn.p../.....pPPpp.../..lg..pr.p.../...dg..r..llg/.ll.gdr.ggd../..gg..rd..gg./.....dr.dd.../......r......',
  '......l....../..lll.lg..lg./...glggdggd../.llgddrddlgg./lgdg.rw.gdlg./gdgd.rw.gd.dg/d.gd.rw..g..d/..d..rw.....d/.....rw......',
  '...gh..hl..../.ghhg.gg.lhg./.dgdd.gdhggd./hggggdrddgd../.dgd..r.gghg./..dr..r.dgd../...dr.r.d..../....drrd...../.....rw......',
  '....ll...lg../....glg.lgg../.....dgrgd.../.llg..r...ll./.glld.r.llgd./...dgrrgdd.../..ll..r.llg../...gg.r.gg.../....drrd.....',
];
nursery.forEach((shape, i) =>
  icon(20 + i, () => {
    const p = [
      green,
      pal('193e36 255645 478a42 94c441 dbe965'),
      blue,
      pal('34492d 487322 83ad2a c7db44 fff087'),
    ][i];
    stamp(1, 1, shape, {
      d: p[0],
      g: p[2],
      l: p[3],
      h: p[4],
      p: red[1],
      P: red[2],
      n: red[4],
      r: wood,
      w: brown[3],
    });
    stamp(3, 10, '..wwwww../..ssrss../.sttrsss./rtsrrssrr/.rrrrrrr.', {
      w: ivory,
      s: brown[2],
      t: brown[3],
      r: brown[0],
    });
  }),
);
icon(24, () => {
  sack(blue);
  ball(9, 5, 3, 2, brown);
  rect(8, 6, 2, 3, ivory);
  put(8, 4, snow);
});
icon(25, () => {
  for (let [x, y] of [
    [6, 4],
    [3, 7],
    [7, 10],
  ]) {
    rect(x - 1, y, 8, 4, brown[1]);
    rect(x, y, 6, 3, cream[2]);
    rect(x - 1, y - 1, 7, 2, brown[3]);
    line(x, y - 1, x + 5, y - 1, cream[3]);
    put(x + 1, y + 1, ivory);
  }
});
icon(26, () => sack(rice));
icon(27, () => sack(brown));
icon(28, () => {
  sack(amber);
  bloom(7, 8);
  bloom(10, 10);
  bloom(5, 11);
});
function dish(n) {
  let p = [cream, blue, rice, amber, cream, amber, brown, green, rice, cream, green, green, amber][n];
  oval(8, 10, 6, 4, '304563');
  oval(8, 9, 7, 4, '81b5bc');
  oval(8, 8, 7, 4, snow);
  oval(8, 8, 6, 3, '6291a3');
  oval(8, 8, 5, 3, p[1]);
  if (n === 11) {
    for (let [x, y] of [
      [8, 5],
      [5, 9],
      [11, 9],
    ])
      ball(x, y, 3, 3, green);
    return;
  }
  if (n === 2) {
    oval(8, 7, 5, 4, ivory);
    for (let i = 0; i < 28; i++) put(5 + rand(7), 4 + rand(6), i % 2 ? snow : brown[1]);
    bud(7, 6, green);
    return;
  }
  if (n === 0) {
    for (let [x, y] of [
      [7, 4],
      [4, 7],
      [9, 8],
    ]) {
      rect(x - 1, y, 5, 3, cream[2]);
      rect(x - 1, y - 1, 5, 2, snow);
      put(x, y - 1, cream[2]);
      put(x + 2, y, cream[3]);
    }
    return;
  }
  for (let i = 0; i < 27; i++) {
    let x = 3 + rand(10),
      y = 4 + rand(7);
    if ((x - 8) ** 2 + (y - 7) ** 2 * 2 > 25) continue;
    let k =
      i % 3
        ? [cream, green, cream, amber, amber, amber, brown, green, cream, cream, green, green, amber][n]
        : [amber, cream, cream, cream, rice, cream, cream, amber, rice, rice, brown, green, red][n];
    rect(x, y, 2, 2, k[1]);
    rect(x, y - 1, 2, 2, k[2]);
    put(x, y - 1, k[4]);
  }
  if (n === 10) {
    for (let [x, y] of [
      [6, 5],
      [9, 7],
      [5, 9],
      [11, 5],
    ]) {
      rect(x, y, 2, 2, brown[2]);
      rect(x, y, 2, 1, cream[3]);
    }
  } else if (n === 9) {
    bloom(6, 5);
    bloom(10, 7);
  } else if (n === 6 || n === 3 || n === 5) bud(9, 6, green);
  else if (n === 12) sprig(6, 8, 10, 4, red);
}
// Give dishes their own stable seed, independent of the produce sprites.
seed = 1046202249;
for (let n = 0; n < 13; n++) icon(29 + n, () => dish(n));
icon(42, () => {
  jar(red);
  bud(9, 4, green);
  ball(11, 11, 3, 3, red);
});
icon(43, () => {
  jar(amber);
  ball(11, 11, 2, 3, amber);
  bud(10, 9, green);
});
// Yellow soybeans and a seed packet in the two unused slots after the drinks.
icon(44, () => {
  stamp(4, 1, '32.....32/132..3431/.1212211./..1121...', green);
  const bean = { b: brown[1], w: snow, t: 'ffdf76', s: 'e8a33e' };
  for (const [x, y] of [[3, 5], [8, 5], [1, 9], [10, 9], [5, 10]])
    stamp(x, y, '.ttt./twttt/ttbst/.sssb/.bbb.', bean, x > 6);
});
icon(45, () => {
  stamp(0, 2, packet, { A: '402538', B: 'fff4bf', C: 'ffe39b', D: 'e8af41', E: 'ae612f' });
  stamp(4, 6, '.lg..gl/..gggg./.bbb.b./bwtbbtb/btsbbtb/.bb..b.', {
    g: green[1], l: green[3], b: brown[0], w: snow, t: cream[3], s: amber[2],
  });
}, false);
save('Items', items);
const crops = canvas(256, 128);
const field = {
  ...green,
  b: '502739',
  r: '95402f',
  s: 'd87b41',
  t: 'ffd270',
  w: snow,
  p: '6c2d55',
  m: 'b5427b',
  n: 'f580af',
  h: 'ffdfb3',
  a: '235754',
  c: '368d73',
  d: '70c596',
  e: 'c2eb9a',
};
// Both placements are phase zero. Inoculated wild rice keeps its grain, with pale mycelium.
const sowing = [
  ['..s../.brb./btsrb/brrrb/.bbb.', 'brrb/btsb/.bb.'],
  ['..cd0/.ceca/0dac./.ap../.p...', '.ac0/0dca/.ap.'],
  ['..b./.rs./rtb./b...', 'b.../.sr./.btr/...b'],
  ['.pp./pnmp/pmmp/.pp.', '.mp/pnp/pp.'],
  ['...r/..s./.rtr/rwws/.rsr', '..r/.rt/rwh/.rr'],
  ['23..1/.1321/..10./..hr./..r..', '..21/321./.10./.hr.'],
  ['..b./.rs./rtbw/b.w.', 'b.../.sr./.btr/.w.b'],
  ['.bb./bwtb/btsb/.bb.', '.b./btb/.b.'],
];
function sow(i, alternate) {
  const [large, small] = sowing[i];
  stamp(alternate ? 9 : 2, 20, large, field, alternate);
  stamp(alternate ? 2 : 10, 24, small, field, alternate);
  if ([2, 3, 6].includes(i)) stamp(alternate ? 7 : 5, 26, small, field, !alternate);
}
// Stems use two tones so the highlights survive at game scale.
function stem(x, y, u, v, p = green) {
  line(x + 1, y, u + 1, v, p[0]);
  line(x, y, u, v, p[2]);
  line(u, v, u, v + 1, p[3]);
}
function chestnut(j) {
  const rush = pal('164037 28624a 409143 93cb42 d7ec68');
  const tips = [
    [
      [7, 21],
      [10, 24],
    ],
    [
      [4, 21],
      [7, 16],
      [10, 19],
      [12, 23],
    ],
    [
      [2, 18],
      [5, 12],
      [8, 17],
      [9, 10],
      [12, 15],
    ],
    [
      [1, 16],
      [4, 9],
      [6, 19],
      [8, 6],
      [11, 12],
      [13, 18],
    ],
  ][j - 2];
  for (const [x, y] of tips) {
    const base = Math.round(7 + (x - 7) * 0.64);
    line(base, 27, x, y, rush[1]);
    line(base, 26, x, y + 1, rush[2]);
    line(x, y, x, y + 3, rush[3]);
    if (x % 2 === 0) line(base + 1, 26, x + 1, y + 4, rush[1]);
    line(base, 27, base, 24, rush[1]);
    if (j === 5 && [4, 8, 11].includes(x)) stamp(x, y - 2, 's./rt/r.', field);
  }
  if (j === 2) stamp(5, 25, '.srr./rtsrb/.bbb.', field);
  if (j === 5) {
    stamp(8, 24, '.rrrb./rsttrb/brrrbb/.bbbb.', field);
    stamp(2, 25, '.rrrsb./rsttrrb/brrrbbb/.bbbbb.', field);
  }
}
function shield(j) {
  function pad(x, y, small = false, flip = false) {
    stamp(x, y, small ? '.ddc./decaa/.aaa.' : '.cdddc./dedc3ca/cc3ccaa/.aaaaa.', field, flip);
  }
  if (j === 2) {
    stamp(5, 23, '...n./..mp./.dp../ecp../.ap..', field);
    return;
  }
  if (j === 7) {
    // Picked back to two small pads; keep the new shoot low against the water.
    pad(2, 24);
    pad(9, 22, true, true);
    stamp(8, 24, 'p/mp/p', field);
    return;
  }
  if (j >= 4) {
    pad(2, 19, false, true);
    pad(9, 18, true);
  }
  pad(j === 3 ? 4 : 1, 24, j === 3);
  pad(8, 22, j === 3, true);
  if (j === 3) {
    stamp(7, 21, '.m/pn/p.', field);
    return;
  }
  stamp(7, 18, '.n/mn/pm/p./p.', field);
  if (j === 5) {
    // New curled leaves sit above the pads; the flowers have not opened yet.
    stamp(4, 14, '..m../.mpn./..p..', field);
    stamp(10, 15, '..m./.pn./.p..', field);
  }
  if (j === 6) {
    pad(0, 22, true);
    pad(12, 23, true, true);
    stamp(3, 14, '..n../n.m.n/mntnm/.pmp./..p..', field);
    stamp(10, 15, '.n./nmn/pmp/.p./.p.', field);
    pad(8, 25, true, true);
  }
}
function blade(x, y, u, v, p) {
  const dx = Math.sign(u - x),
    mid = Math.round((v + y) * 0.5);
  const bend = x + dx * Math.min(Math.abs(u - x), 1);
  line(x, y, bend, mid, p[0]);
  line(bend, mid, u, v, p[1]);
  line(x + dx, y - 1, bend + dx, mid, p[2]);
  line(bend + dx, mid, u, v, p[3]);
  if (Math.abs(u - x) > 2) line(bend, mid, bend, mid - 3, p[1]);
}
function ricePlant(j, white) {
  const p = white ? pal('275652 418868 86bd5d c6e978 fdf7b7') : pal('274930 4d782a 88ad34 c4d644 edec86');
  if (j === 2) {
    stamp(
      4,
      white ? 20 : 19,
      white
        ? '.......d/..e...dc/...3.dc./...3dc../...ed.../..ewc.../..hwc.../..rtb...'
        : '....3.../....2.../3...2.../.32.1..3/..321.2./...212../...11.../..rtb.../..b.....',
      field,
    );
    return;
  }
  for (const [x, y] of [
    [1, 18],
    [5, 14],
    [11, 16],
    [14, 20],
  ])
    blade(x < 7 ? 6 : 9, 27, x, y - (j - 3) * 3, p);
  if (j >= 4) {
    blade(7, 27, 8, white ? (j === 5 ? 5 : 10) : 7, p);
    blade(5, 27, 1, 19, p);
    blade(10, 27, 14, 17, p);
  }
  if (white) {
    for (const x of [4, 8, 11]) {
      const y = (j === 5 ? 17 : j === 4 ? 21 : 24) + (x === 8 ? 0 : 1);
      line(x, 27, x + 1, y, p[1]);
      line(x - 1, 27, x, y, j === 5 ? ivory : p[3]);
      if (j === 5) {
        stamp(x - 2, y, '...3/..e1/..w1/.ew1/.hw1/.hw2/ewh2/whh1/wh21/h21.', field);
      }
    }
  } else if (j === 5) {
    for (const [x, y] of [
      [3, 7],
      [7, 3],
      [12, 6],
    ]) {
      line(x, y + 3, 7 + Math.sign(x - 7) * 2, 27, brown[3]);
      stamp(x - 2, y, '..t../.st../.rt.r/..sts/strr./.rrt./..rs./..r..', field, x === 12);
    }
  }
  if (j !== 5 || !white) {
    blade(7, 27, 2, 22, p);
    blade(8, 27, 13, 19, p);
  }
}
function gorgon(j) {
  if (j === 2) {
    stamp(5, 22, '..m.../.nmc../.p.dc./.pcaa./pmp.../.pp...', field);
    return;
  }
  if (j === 3) {
    stamp(4, 21, '..cdc../.cecac./cdcdcda/accecaa/.acaap./..ppp..', field);
    return;
  }
  if (j === 5) {
    stamp(5, 10, '...n.../..nmn../n.nmn.n/mnhtnnm/.mttmm./..pmp../...p.../...p...', field);
    stamp(1, 18, '.pp../pnmm./pmpmp/.ppp.', field);
  }
  stamp(
    1,
    j === 4 ? 19 : 17,
    '....cdddc...../..cdaceccdc.../.dccecdcacdc../cdecceaccceca./cacdaedeedccaa/acccedccaceaaa/.cedcaaccccaap/..aacdaccaaap./...ppaaaapp...',
    field,
  );
  if (j === 5) stamp(6, 24, '..ppmpp./.pnnmmmp/pmpmpmpp/.pppppp.', field);
}
function arrowhead(j) {
  const arrow = (x, y, big) => {
    stem(7, 27, x, y + 3);
    stamp(
      x - (big ? 3 : 2),
      y,
      big
        ? '...3.../..231../..231../.32321./.21321./2113111/11.2.11/1.....1'
        : '..3../.231./.231./21311/1...1',
      field,
    );
  };
  if (j === 2) {
    stamp(5, 20, '...3../..231./.21111/.1.2.1/...2../..3.../.t3.../rwhs..', field);
    return;
  }
  arrow(7, j === 3 ? 15 : j === 4 ? 11 : 7, j > 3);
  arrow(3, j === 3 ? 21 : j === 4 ? 18 : 15, false);
  if (j >= 4) arrow(11, j === 4 ? 16 : 13, j === 5);
  if (j === 5) {
    stamp(2, 23, '...2...3.../...t..st.../.rttr.rwtr./rwwhsrhwwsr/rhhtsrhtsr./.rsr..rrr..', field);
    stamp(2, 10, 'w.w/wtw/.w./.2./.2.', field);
  }
}
function celery(j) {
  if (j === 2) {
    stamp(4, 22, '.....32./32..3431/431..21./.12.3.../...3..../...h....', field);
    return;
  }
  if (j === 7) {
    stamp(3, 21, '...h...../h..3..h.3/3..2..3.2/.3.2.2.2./.h.3232../..2h32.../..1311...', field);
    return;
  }
  const stages = [
    [
      [5, 22],
      [10, 19],
    ],
    [
      [3, 20],
      [7, 14],
      [11, 17],
      [10, 22],
    ],
    [
      [3, 18],
      [7, 12],
      [12, 16],
      [5, 21],
      [11, 22],
    ],
    [
      [2, 15],
      [5, 12],
      [9, 10],
      [13, 14],
      [4, 19],
      [11, 20],
    ],
  ];
  const tips = stages[j - 3];
  for (const [x, y] of tips) {
    const root = 7 + Math.round((x - 7) * 0.5);
    stem(root, 27, x, y + 2);
    line(root, 27, root, 25, green[4]);
    stamp(x - 2, y, '..3../.343./3.213/43132/.122./..1..', field, x > 7);
  }
}
function soybean(j) {
  const top = 34 - 5 * j;
  stem(7, 28, 7, top + 1);
  for (let y = top, k = 0; y < 26; y += 5, k++) {
    const x = k % 2 ? 11 : 4;
    stem(7, y + 4, x, y + 1);
    stamp(x - 2, y, '2332./34221/22111/.111.', field, x > 7);
    if (k === 0) stamp(7, y - 2, '...32/.2341/2321./11...', field);
    if (j === 4) stamp(14 - x, y + 3, 'nw/mn', field);
    if (j >= 4 && y < 24) stamp(x - 2, y + 4, '122./2342/1311/.11.', field, x > 7);
  }
  if (j === 5) {
    for (const [x, y] of [[8, 12], [3, 15], [10, 19], [5, 21]])
      stamp(x, y, '.1./sts/hts/str/hts/.sr/.r.', field, x < 7);
  }
}
const plants = [
  chestnut,
  shield,
  (j) => ricePlant(j, false),
  gorgon,
  arrowhead,
  celery,
  (j) => ricePlant(j, true),
  soybean,
];
// Catch duplicate silhouettes even if the palette changes. The two seed placements
// share one phase, so compare height only from first sprout through harvest.
function checkGrowth(first, last) {
  const previousTop = [];
  const silhouettes = new Set();
  return (species, frame) => {
    if (frame > last) return;
    const mask = c.p.map((pixel) => (pixel ? '#' : '.')).join('');
    const top = Math.floor(mask.indexOf('#') / c.w);
    if (top < 0 || silhouettes.has(mask)) throw Error('Empty or repeated frame: ' + species + '/' + frame);
    silhouettes.add(mask);
    if (frame > first && top >= previousTop[species])
      throw Error('Growth too short: ' + species + '/' + frame);
    previousTop[species] = top;
  };
}
const checkPlant = checkGrowth(2, 5);
const regrowthFrames = new Map();
function checkRegrowthSprite(species, frame) {
  if (![1, 5].includes(species) || frame < 3 || frame > 7) return;
  const sequence = regrowthFrames.get(species) || new Map();
  const pixels = c.p.map((pixel) => (pixel ? '#' : '.')).join('');
  if (sequence.has(frame) && sequence.get(frame) !== pixels)
    throw Error('Unstable regrowth frame: ' + species + '/' + frame);
  sequence.set(frame, pixels);
  regrowthFrames.set(species, sequence);
}

plants.forEach((draw, i) => {
  for (let j = 0; j < 8; j++) {
    start(16, 32);
    if (j < 2) sow(i, j === 1);
    else {
      // Frame 6 is ripe, frame 7 is freshly cut; frames 4–5 must differ across regrowth days.
      draw(j === 6 && i !== 1 && i !== 5 ? 5 : j === 7 && i !== 1 && i !== 5 ? 3 : j);
      edge('203e34');
      checkRegrowthSprite(i, j);
    }
    checkPlant(i, j);
    blit(crops, (i % 2) * 128 + j * 16, Math.floor(i / 2) * 32);
  }
});
for (const species of [1, 5]) {
  const sequence = regrowthFrames.get(species);
  if (![3, 4, 5, 6, 7].every((frame) => sequence?.has(frame)))
    throw Error('Missing regrowth artwork for species ' + species);
  if (new Set([...sequence.values()]).size !== 5) {
    throw Error('Regrowth frames must each have a distinct silhouette for species ' + species);
  }
}
save('Crops', crops);
const trees = canvas(432, 320),
  bark = pal('462633 703934 9d5a3c c38049 ffb960'),
  fall = pal('70312d 9c4730 c96c24 ec9a28 ffd552'),
  winter = pal('433241 715064 977c85 b5c5cd e3f5f3');
function branch(x, y, u, v, r) {
  for (let j = -r; j <= r; j++)
    line(
      x + j,
      y,
      u + Math.round(j * 0.5),
      v,
      bark[Math.min(4, j === r || j === -r ? 0 : j < 0 ? 3 : j === 0 ? 2 : 1)],
    );
}
function tuft(x, y, r, p) {
  oval(x, y, r, Math.ceil(r * 0.8), p[0]);
  oval(x, y - 1, r - 1, Math.ceil(r * 0.7), p[1]);
  for (let n = 0; n < r * 4; n++) {
    let dx = rand(2 * r) - r,
      dy = rand(r + 3) - Math.ceil((r + 3) / 2);
    if (dx * dx + dy * dy > r * r) continue;
    let tone = Math.max(1, Math.min(4, 2 + rand(2) - Math.round((dy + 0.3 * dx) / 4)));
    let a = x + dx,
      b = y + dy;
    rect(a, b, 2, 2, p[tone - 1]);
    line(a - 1, b, a + 1, b - 1, p[tone]);
    if (n % 2 === 0) put(a, b - 1, p[Math.min(4, tone + 1)]);
  }
}
// Branch tips in pixels from the root collar. Each age gets new forks and whorls.
const crowns = [
  [
    // Chinese toon: slender leader, widely spaced compound leaves.
    [
      [-3, 7],
      [4, 9],
      [0, 13],
    ],
    [
      [-5, 11],
      [5, 14],
      [-4, 19],
      [2, 23],
    ],
    [
      [-8, 16],
      [7, 19],
      [-3, 24],
      [8, 29],
      [-7, 32],
      [1, 37],
    ],
    [
      [-10, 22],
      [9, 25],
      [-2, 29],
      [-9, 35],
      [8, 39],
      [-3, 44],
      [2, 50],
    ],
    [
      [-11, 30],
      [11, 33],
      [-3, 36],
      [6, 40],
      [-12, 45],
      [0, 48],
      [10, 51],
      [-7, 56],
      [4, 59],
      [0, 64],
    ],
  ],
  [
    // Loquat: overlapping fans of long drooping leaves.
    [[0, 12]],
    [
      [-4, 14],
      [5, 17],
      [0, 22],
    ],
    [
      [-8, 20],
      [6, 19],
      [-2, 26],
      [7, 29],
      [-2, 34],
    ],
    [
      [-11, 25],
      [10, 26],
      [-1, 28],
      [-8, 36],
      [6, 39],
      [-1, 47],
    ],
    [
      [-13, 33],
      [12, 32],
      [-1, 35],
      [-8, 42],
      [10, 44],
      [-13, 50],
      [1, 51],
      [12, 54],
      [-5, 60],
      [4, 62],
    ],
  ],
  [
    // Bayberry: short trunk with low, spreading forks.
    [
      [-3, 7],
      [3, 9],
      [0, 11],
    ],
    [
      [-6, 11],
      [5, 12],
      [0, 14],
      [-3, 17],
      [4, 18],
    ],
    [
      [-9, 16],
      [-2, 17],
      [8, 18],
      [-7, 23],
      [5, 24],
      [0, 28],
    ],
    [
      [-12, 21],
      [0, 21],
      [11, 23],
      [-7, 27],
      [5, 30],
      [-11, 33],
      [10, 34],
      [-2, 38],
      [4, 40],
    ],
    [
      [-13, 28],
      [-5, 27],
      [5, 28],
      [13, 30],
      [-11, 36],
      [1, 36],
      [11, 38],
      [-14, 45],
      [-5, 44],
      [5, 47],
      [14, 46],
      [-13, 53],
      [-3, 53],
      [11, 55],
      [5, 56],
      // The upper fruit is centered at x=32, y=8–13 even when the tree is mirrored.
      [-7, 63],
      [8, 63],
      [0, 65],
    ],
  ],
  [
    // Osmanthus: small opposite leaves and a compact upright crown.
    [
      [0, 6],
      [0, 10],
      [0, 14],
    ],
    [
      [-5, 10],
      [5, 11],
      [0, 14],
      [-4, 18],
      [4, 18],
      [0, 22],
    ],
    [
      [-7, 14],
      [7, 15],
      [0, 18],
      [-6, 22],
      [5, 23],
      [-3, 28],
      [3, 29],
      [0, 33],
    ],
    [
      [-9, 20],
      [0, 20],
      [9, 22],
      [-6, 26],
      [6, 28],
      [-9, 33],
      [0, 33],
      [9, 34],
      [-4, 39],
      [5, 40],
      [0, 45],
    ],
    [
      [-10, 27],
      [0, 25],
      [10, 29],
      [-12, 36],
      [-3, 34],
      [8, 36],
      [13, 39],
      [-10, 45],
      [0, 44],
      [10, 47],
      [-5, 53],
      [5, 54],
      [0, 59],
    ],
  ],
];
const foliage = [
  green,
  pal('173d36 205742 44863e 8aba39 d0e568'),
  pal('143b42 1a5956 28836b 5bb789 a8e191'),
  pal('314622 486625 729822 a8c535 e0ea5a'),
];
const summer = [
  pal('173b32 22583b 3c8435 80b938 bbe963'),
  pal('143836 184f42 2a773f 73a936 b4db5f'),
  pal('153941 175158 25776b 46ac8b 94dfaf'),
  pal('253f2a 375c28 588831 88b334 c8e859'),
];
const autumn = [
  fall,
  pal('243b2a 3a5427 657f31 a6b041 e4dc69'),
  pal('173d36 1e5244 367258 67944c acbc60'),
  foliage[3],
];
function frond(x, y, dx, dy, p) {
  const sign = Math.sign(dx);
  for (let n = 0; n <= Math.abs(dx); n++) {
    const a = x + sign * n,
      b = y + Math.round((dy * n) / Math.abs(dx) - Math.sin((Math.PI * n) / Math.abs(dx)) * 2);
    put(a, b, p[1]);
    if (n % 2 === 1) {
      line(a, b - 1, a + sign, b - 2, p[3]);
      put(a + sign, b - 1, p[2]);
      line(a, b + 1, a - sign, b + 2, p[1]);
      put(a, b + 1, p[2]);
      if (n % 4 === 1) put(a + sign, b - 2, p[4]);
    }
  }
}
function canopy(i, j, x, y, top) {
  const stage = Math.min(4, j),
    bare = j === 7 && i === 0;
  const p = j === 7 ? winter : j === 6 ? autumn[i] : j === 5 ? summer[i] : foliage[i];
  if (bare) {
    line(x, y, x - 4, y - 5, bark[1]);
    line(x, y, x + 4, y - 6, bark[0]);
    line(x + 2, y - 3, x + 5, y - 3, bark[1]);
    line(x - 4, y - 6, x - 2, y - 4, winter[4]);
    return;
  }
  const r = [2, 3, 5, 6, 7][stage];
  if (i === 0) {
    if (stage >= 2) tuft(x, y, r - 1, p);
    const tip = j <= 4 && top ? red : p;
    frond(x, y, -r - 1, -1, tip);
    frond(x, y, r + 1, -2, tip);
    if (stage > 0) {
      frond(x, y, -r, 2, p);
      frond(x, y, r, 1, p);
    }
    if (top && j <= 4) stamp(x - 1, y - 5, '.3./232/12./.1./.0.', red);
  } else if (i === 1) {
    if (stage >= 2) tuft(x, y + 1, r - 1, p);
    for (const d of [-1, 1]) {
      const flip = d < 0;
      if (stage >= 2 && flip === ((x + y) % 3 !== 0))
        stamp(
          x + (flip ? -8 : 0),
          y - 5,
          '....3443./..3332221/.33211..1/.221...../210....../10.......',
          p,
          flip,
        );
      stamp(x + (flip ? -6 : 0), y - 2, '..333../.43222./3211122/10...12/......1', p, flip);
      stamp(x + (flip ? -4 : 0), y, '332../.232./.1232/..122/...12/...01', p, flip);
      if (stage >= 2 && flip === ((x + y) % 2 === 0))
        stamp(
          x + (flip ? -7 : 1),
          y + 1,
          '332..../.2322../.12322./..11222/...1122/.....12/......1',
          p,
          flip,
        );
    }
    stamp(x - 1, y - 4, '.3./.42/321/.21/.1.', p);
  } else if (i === 2) {
    tuft(x, y, r, p);
    for (const d of [-1, 1]) stamp(x + (d < 0 ? -r : 0), y - 2, '.34./3212/211.', p, d < 0);
    if (top && j < 4) stamp(x - 1, y - r - 1, '...3/2.32/.21.', p);
  } else {
    if (stage >= 2) tuft(x, y, r - 1, p);
    const pair = (u, v) => stamp(u - 3, v - 3, '43...34/332.332/.12121./...1...', p);
    pair(x, y);
    if (stage >= 1) pair(x, y + 3);
    if (stage >= 2) {
      pair(x - r + 3, y);
      pair(x + r - 3, y + 1);
      pair(x, y - r + 2);
    }
    if (j === 6) {
      bloom(x - 2, y);
      bloom(x + 2, y + 2);
      bloom(x + 3, y - 3);
    }
  }
  if (j === 7) {
    line(x - 3, y - r + 1, x + 3, y - r + 1, winter[3]);
    line(x - 2, y - r, x + 1, y - r, winter[4]);
  }
}
function drawTree(i, j) {
  const stage = Math.min(j, 4),
    tips = crowns[i][stage];
  // Seed per species and age so seasons share the same bark and branch positions.
  seed = 1436 + i * 512 + stage;
  const width = [1, 1, 2, 3, 4][stage],
    base = [1, 3, 5, 6, 8][stage];
  const fork = [4, 7, 11, 14, 19][stage] - (i === 2 ? stage : 0);
  const bend = [0, -2, 1, -1][i],
    middle = 24 + bend;
  if (stage === 0) {
    line(24, 74, middle, 74 - fork, bark[2]);
    put(23, 74, bark[3]);
    put(25, 74, bark[1]);
  } else {
    branch(24, 74, middle, 74 - fork, width);
    for (const dx of [-base, -2, 1, base]) {
      line(24, 73 - width, 24 + dx, 75, bark[1]);
      line(24, 72 - width, 24 + dx, 74, bark[2]);
    }
    for (let k = 0; k < width * 2; k++) {
      const y = 72 - rand(fork - 4);
      line(22 + rand(width), y, 23, y - 2, bark[1 + rand(3)]);
    }
  }
  if (j === 8) {
    for (let y = 0; y < 63; y++) rect(0, y, 48, 1, null);
    oval(23, 63, 4, 2, bark[1]);
    oval(23, 62, 3, 1, cream[2]);
    put(23, 62, bark[2]);
    return;
  }
  const [tx, ty] = tips.at(-1);
  if (stage === 0) line(middle, 74 - fork, 24 + tx, 74 - ty, bark[2]);
  else branch(middle, 74 - fork, 24 + tx, 74 - ty, Math.max(1, width - 1));
  for (const [x, h] of tips) {
    const y = Math.max(fork, h - 6 - stage * 2);
    const pivot = middle + Math.round(((24 + tx - middle) * (y - fork)) / (ty - fork));
    if (stage >= 2) branch(pivot, 74 - y, 24 + x, 74 - h, stage === 4 ? 2 : 1);
    else line(pivot, 74 - y, 24 + x, 74 - h, bark[2]);
  }
  tips.forEach(([x, h], n) => canopy(i, j, 24 + x, 74 - h, n >= tips.length - (stage + 1)));
}
const checkTree = checkGrowth(0, 4);
for (let i = 0; i < 4; i++)
  for (let j = 0; j < 9; j++) {
    start(48, 80);
    drawTree(i, j);
    if (i === 2 && j >= 4 && j <= 7) {
      // Both orientations need foliage behind the berry at its highest position.
      for (const x of [15, 32]) {
        for (let y = 5; y <= 13; y++) {
          if (!c.p[y * c.w + x]) throw Error(`Exposed bayberry in frame ${j} at ${x},${y}`);
        }
      }
    }
    edge('382835');
    checkTree(i, j);
    blit(trees, 48 * j, 80 * i);
  }
save('Trees', trees);
