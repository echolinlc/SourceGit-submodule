"""Compose a single overview contact sheet of every design page."""
import os
from PIL import Image, ImageDraw, ImageFont

OUT = os.path.dirname(os.path.abspath(__file__))
FONTS = r"C:\Windows\Fonts"
def f(n, s): return ImageFont.truetype(os.path.join(FONTS, n), s)

FH1 = f("msyhbd.ttc", 30)
FH2 = f("msyhbd.ttc", 17)
FLB = f("msyhbd.ttc", 14)
FC  = f("msyh.ttc", 12)

BG, CARD, BORDER = "#EDF0F5", "#FFFFFF", "#CFD6E0"
INK, INK2, INK3 = "#1B2230", "#5A6472", "#8B94A3"
ACCENT, ACCENT_L = "#2F6FEB", "#E7F0FE"
GREEN, GREEN_L = "#1A7F4B", "#E6F4EC"
AMBER, AMBER_L = "#9A6400", "#FFF4E0"

# (file, badge, title, caption, group)
PAGES = [
    ("01-entry.png",                 "入口", "仓库管理页 · 多选 + 右键",
     "Ctrl 多选仓库 →「批量操作…」；另有全部仓库 / 分组入口", "main"),
    ("02-step1-repos.png",           "1", "选择仓库",
     "确认作用集合，提前暴露哪些仓库没有子模块", "main"),
    ("03-step2-submodules.png",      "2", "选择子模块（按 name）",
     "跨仓库聚合；可同时多选 b、c", "main"),
    ("04-step3-operations.png",      "3", "选择操作 · 8 矩阵",
     "目标 × 及锁定 × 递归；检出/不检出", "main"),
    ("05-step4-preview.png",         "4", "分析预览 ★",
     "逐项预期 + tag 小/中/大三候选；未确认不执行", "main"),
    ("06-step5-progress.png",        "5", "执行进度",
     "准备→初始化→分析→执行→验证，单进度通知", "main"),
    ("07-step6-result.png",          "6", "结果汇总 + 人工 push",
     "成功/失败/跳过/验证；回滚结果；手动推送", "main"),
    ("08-step3-specified-version.png", "3a", "到指定版本 · 逐项指定",
     "每个 (仓库,子模块) 各填各的版本", "spec"),
    ("09-step4-preview-specified.png", "4a", "预览 · 逐项指定",
     "多出「指定版本」「解析」两列；失败即禁用执行", "spec"),
    ("10-step3-version-by-name.png", "3b", "到指定版本 · 按名称统一",
     "一个 name 填一次，自动套用到所有仓库；可逐仓库覆盖", "spec"),
    ("11-step4-preview-by-name.png", "4b", "预览 · 按名称统一",
     "填 2 个名称 + 1 个父版本 → 展开 5 行 / 2 仓库", "spec"),
]

COLS, PAD, GAP = 3, 44, 22
THUMB_W = 344
CELL_TITLE_H = 30
CELL_CAP_H = 34

# pre-scale
items = []
for fn, badge, title, cap, grp in PAGES:
    p = os.path.join(OUT, fn)
    im = Image.open(p).convert("RGB")
    r = THUMB_W / im.width
    th = im.resize((THUMB_W, int(im.height * r)), Image.LANCZOS)
    items.append((badge, title, cap, grp, th, im.width, im.height))

cell_w = THUMB_W + 20
cell_h = max(it[4].height for it in items) + CELL_TITLE_H + CELL_CAP_H + 16
rows = (len(items) + COLS - 1) // COLS

header_h = 116
legend_h = 74
W = PAD * 2 + COLS * cell_w + (COLS - 1) * GAP
H = header_h + rows * (cell_h + GAP) + legend_h + PAD

im = Image.new("RGB", (W, H), BG)
d = ImageDraw.Draw(im)

# header
d.rectangle((0, 0, W, header_h - 20), fill="#2B3038")
d.text((PAD, 26), "SourceGit 批量操作 —— 全流程界面总览", font=FH1, fill="#FFFFFF")
d.text((PAD, 68), "多仓库 × 多子模块（按 .gitmodules name 跨仓库匹配） · 先分析预览 → 执行 → 验证 → 人工 push",
       font=FC, fill="#A9B4C4")

def ctext(x, y, s, font, fill, anchor="la"):
    d.text((x, y), s, font=font, fill=fill, anchor=anchor)

# group band label
band_y = header_h
ctext(PAD, band_y - 4, "主线（更新到最新）", FH2, ACCENT)
ctext(PAD + 300, band_y + 4, "——  入口 → 六步向导  ", FC, INK3)
if H > 0:
    pass

y = header_h + 26
for i, (badge, title, cap, grp, th, ow, oh) in enumerate(items):
    c = i % COLS
    r = i // COLS
    x = PAD + c * (cell_w + GAP)
    cy = y + r * (cell_h + GAP)

    # group band separators
    if grp == "spec" and (i == 7):
        d.line((PAD, cy - 16, W - PAD, cy - 16), fill=BORDER, width=2)
        ctext(PAD, cy - 44, "到指定版本 —— 两种版本指定方式（默认按名称统一，也可逐项分开设置）",
              FH2, AMBER)

    # card
    d.rounded_rectangle((x, cy, x + cell_w, cy + cell_h), radius=10,
                        fill=CARD, outline=BORDER, width=1)
    # badge
    bw = 34 if len(badge) <= 2 else 52
    d.rounded_rectangle((x + 10, cy + 10, x + 10 + bw, cy + 32), radius=6,
                        fill=ACCENT if grp == "main" else AMBER)
    ctext(x + 10 + bw / 2, cy + 21, badge, FLB, "#FFFFFF", anchor="mm")
    ctext(x + 10 + bw + 10, cy + 21, title, FLB, INK, anchor="lm")
    # thumbnail
    im.paste(th, (x + 10, cy + CELL_TITLE_H))
    d.rectangle((x + 10, cy + CELL_TITLE_H, x + 10 + th.width, cy + CELL_TITLE_H + th.height),
                outline=BORDER, width=1)
    # caption
    ctext(x + 12, cy + CELL_TITLE_H + th.height + 8, cap, FC, INK2)

# legend
ly = y + rows * (cell_h + GAP) + 6
d.rounded_rectangle((PAD, ly, W - PAD, ly + 58), radius=10, fill=GREEN_L, outline=GREEN)
ctext(PAD + 18, ly + 12, "关键点", FLB, GREEN)
ctext(PAD + 18, ly + 32,
      "① 所有操作先出「分析预览」，未确认不执行   ② 同名子模块默认统一版本，并可逐仓库覆盖   "
      "③ 自动提交不 push，推送由你手动确认   ④ 失败隔离 + 汇总 + 失败仓库回滚",
      FC, GREEN)

out = os.path.join(OUT, "00-overview.png")
im.save(out)
print(f"00-overview.png  ({W}x{H})  {os.path.getsize(out)//1024} KB")
