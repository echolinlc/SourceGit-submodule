"""Render SourceGit batch-operation UI mockups (design pages) to PNG.

Uses the real demo data from http://127.0.0.1:6610/submodule-demo-project:
  parent-a  -> submodule named "b"
  parent-b  -> submodules named "b" and "c"
Name "b" exists in BOTH repos => real cross-repo name matching demo.
"""
import os
from PIL import Image, ImageDraw, ImageFont

OUT = os.path.dirname(os.path.abspath(__file__))
FONTS = r"C:\Windows\Fonts"

def f(name, size):
    return ImageFont.truetype(os.path.join(FONTS, name), size)

F = {
    "h1":   f("msyhbd.ttc", 21),
    "h2":   f("msyhbd.ttc", 15),
    "ui":   f("msyh.ttc", 14),
    "uib":  f("msyhbd.ttc", 14),
    "sm":   f("msyh.ttc", 12),
    "smb":  f("msyhbd.ttc", 12),
    "xs":   f("msyh.ttc", 11),
    "mono": f("consola.ttf", 12),
    "monob": f("consola.ttf", 13),
    "big":  f("msyhbd.ttc", 17),
}

BG, CARD, PANEL = "#EEF1F5", "#FFFFFF", "#F7F8FA"
BORDER, BORDER2 = "#D6DAE2", "#E4E8EE"
INK, INK2, INK3 = "#1E2430", "#5B6472", "#8A93A2"
ACCENT, ACCENT_L = "#2F6FEB", "#E8F0FE"
GREEN, GREEN_L = "#1A7F4B", "#E6F4EC"
AMBER, AMBER_L = "#9A6400", "#FFF4E0"
RED, RED_L = "#C0392B", "#FDECEA"
TITLEBG = "#2B3038"


def new(w, h):
    im = Image.new("RGB", (w, h), BG)
    return im, ImageDraw.Draw(im)


def rrect(d, box, r=8, fill=None, outline=None, width=1):
    d.rounded_rectangle(box, radius=r, fill=fill, outline=outline, width=width)


def txt(d, xy, s, font, fill=INK, anchor="la"):
    d.text(xy, s, font=font, fill=fill, anchor=anchor)


def tw(d, s, font):
    return d.textlength(s, font=font)


def sha(d, xy, s, fill=INK2, anchor="la"):
    txt(d, xy, s, F["mono"], fill, anchor)


def chip(d, x, y, s, fg, bg, font=None):
    font = font or F["xs"]
    w = tw(d, s, font) + 14
    rrect(d, (x, y, x + w, y + 19), r=9, fill=bg)
    txt(d, (x + 7, y + 9), s, font, fg, anchor="lm")
    return x + w


def get(d, x, y, on, label, font=None, col=INK, dis=False):
    font = font or F["ui"]
    c = ACCENT if on else "#AEB6C2"
    d.rectangle((x, y + 3, x + 13, y + 16), outline=c, width=1,
                fill=ACCENT if on else "#FFFFFF")
    if on:
        d.line((x + 3, y + 10, x + 6, y + 13), fill="#FFFFFF", width=2)
        d.line((x + 6, y + 13, x + 11, y + 6), fill="#FFFFFF", width=2)
    txt(d, (x + 20, y + 9), label, font, INK3 if dis else col, anchor="lm")


def radio(d, x, y, on, label, col=INK, dis=False):
    c = ACCENT if on else "#AEB6C2"
    d.ellipse((x, y + 2, x + 14, y + 16), outline=c, width=1, fill="#FFFFFF")
    if on:
        d.ellipse((x + 4, y + 6, x + 10, y + 12), fill=ACCENT)
    txt(d, (x + 21, y + 9), label, F["ui"], INK3 if dis else col, anchor="lm")


def btn(d, x, y, label, w=None, primary=False, h=32):
    font = F["uib"] if primary else F["ui"]
    w = w or (tw(d, label, font) + 30)
    rrect(d, (x, y, x + w, y + h), r=6,
          fill=ACCENT if primary else "#FFFFFF",
          outline=ACCENT if primary else BORDER, width=1)
    txt(d, (x + w / 2, y + h / 2), label, font,
        "#FFFFFF" if primary else INK, anchor="mm")
    return x + w


def header_row(d, x, y, widths, heads, rh=30):
    rrect(d, (x, y, x + sum(widths), y + rh), r=4, fill="#EDF0F4")
    cx = x
    for wdt, hd in zip(widths, heads):
        txt(d, (cx + 10, y + rh / 2), hd, F["smb"], INK2, anchor="lm")
        cx += wdt


def tree_icon(d, x, y, kind="repo", col=None):
    col = col or INK2
    if kind == "folder":
        d.rectangle((x, y + 3, x + 6, y + 8), fill="#E8B84B")
        d.rectangle((x, y + 5, x + 14, y + 14), fill="#F0C75E")
    elif kind == "repo":
        d.rectangle((x, y + 2, x + 13, y + 15), outline=col, width=1)
        d.line((x + 3, y + 6, x + 10, y + 6), fill=col, width=1)
        d.line((x + 3, y + 9, x + 10, y + 9), fill=col, width=1)
        d.line((x + 3, y + 12, x + 7, y + 12), fill=col, width=1)
    else:
        d.rectangle((x, y + 3, x + 12, y + 14), outline=col, width=1)
        d.line((x + 6, y + 3, x + 6, y), fill=col, width=1)


STEP_NAMES = ["选择仓库", "选择子模块", "选择操作", "分析预览", "执行", "汇总"]


def draw_stepper(d, w, y, step, steps=STEP_NAMES):
    h = 46
    rrect(d, (10, y + 6, w - 11, y + h - 6), r=8, fill=PANEL, outline=BORDER2)
    n = len(steps)
    seg = (w - 40) / n
    cy = y + h // 2
    for i, name in enumerate(steps):
        cx = 24 + seg * i
        done = i + 1 < step
        active = i + 1 == step
        fillc = ACCENT if active else (GREEN if done else "#C9CFD8")
        d.ellipse((cx, cy - 10, cx + 20, cy + 10), fill=fillc)
        txt(d, (cx + 10, cy), "\u2713" if done else str(i + 1), F["smb"], "#FFFFFF", anchor="mm")
        txt(d, (cx + 28, cy), name, F["uib"] if active else F["ui"],
            ACCENT if active else (INK if done else INK3), anchor="lm")
    return y + h


def window(title, w, h, step=None):
    im, d = new(w, h)
    rrect(d, (0, 0, w - 1, h - 1), r=10, fill=BG, outline=BORDER)
    d.rounded_rectangle((0, 0, w - 1, 38), radius=10, fill=TITLEBG)
    d.rectangle((0, 26, w - 1, 38), fill=TITLEBG)
    txt(d, (16, 11), title, F["uib"], "#FFFFFF")
    for cx in (w - 58, w - 36):
        d.ellipse((cx, 14, cx + 10, 24), outline="#7C8593", width=1)
    y = 38
    if step:
        y = draw_stepper(d, w, 38, step)
    return im, d, y


# ---------------------------------------------------------------- page 1
def page_entry():
    w, h = 1180, 720
    im, d = new(w, h)
    rrect(d, (0, 0, w - 1, h - 1), r=10, fill=BG, outline=BORDER)
    d.rounded_rectangle((0, 0, w - 1, 38), radius=10, fill=TITLEBG)
    d.rectangle((0, 26, w - 1, 38), fill=TITLEBG)
    txt(d, (16, 11), "SourceGit  —  批量操作入口（仓库管理页 / Launcher）", F["uib"], "#FFFFFF")
    ty = 38
    rrect(d, (10, ty + 8, w - 11, ty + 44), r=8, fill="#E3E7EC")
    tabs = [("仓库管理", True), ("parent-a", False), ("parent-b", False), ("child-b", False)]
    tx = 20
    for name, active in tabs:
        wd = tw(d, name, F["ui"]) + 34
        rrect(d, (tx, ty + 12, tx + wd, ty + 40), r=6,
              fill="#FFFFFF" if active else "#DFE3E9",
              outline=BORDER if active else None)
        txt(d, (tx + wd / 2, ty + 26), name, F["uib"] if active else F["ui"],
            ACCENT if active else INK2, anchor="mm")
        tx += wd + 8
    by = ty + 56
    rrect(d, (10, by, w - 11, h - 12), r=8, fill=CARD, outline=BORDER)
    rrect(d, (400, by + 16, 780, by + 48), r=16, fill=PANEL, outline=BORDER)
    txt(d, (420, by + 32), "\U0001F50D  搜索仓库…", F["ui"], INK3, anchor="lm")
    txt(d, (596, by + 78), "受管仓库（Managed Repositories）", F["smb"], INK2, anchor="ma")
    tree_x, tree_y, row_h = 420, by + 98, 34
    rows = [
        ("group", "submodule-demo-project", 0, False),
        ("repo",  "parent-a", 1, True),
        ("repo",  "parent-b", 1, True),
        ("repo",  "child-b", 1, False),
        ("repo",  "child-c", 1, False),
        ("group", "ISA 平台组", 0, False),
        ("repo",  "ISA-367GAA", 1, False),
    ]
    for i, (kind, name, depth, sel) in enumerate(rows):
        y = tree_y + i * row_h
        if sel:
            rrect(d, (tree_x, y, tree_x + 340, y + row_h - 4), r=5,
                  fill=ACCENT_L, outline=ACCENT)
        ix = tree_x + 10 + depth * 22
        if kind == "group":
            d.polygon([(ix, y + 12), (ix + 8, y + 12), (ix + 4, y + 17)], fill=INK2)
            tree_icon(d, ix + 14, y + 7, "folder")
            txt(d, (ix + 34, y + 15), name, F["uib"], INK, anchor="lm")
        else:
            tree_icon(d, ix + 14, y + 7, "repo", ACCENT if sel else INK2)
            txt(d, (ix + 34, y + 15), name, F["ui"], ACCENT if sel else INK, anchor="lm")
            if sel:
                chip(d, tree_x + 268, y + 7, "已选", ACCENT, ACCENT_L, F["xs"])
    txt(d, (420, tree_y + len(rows) * row_h + 14),
        "Ctrl+点击 = 逐个加选 / 取消      Shift+点击 = 连选一段", F["sm"], INK2)
    mx, my, mw, mh = 762, tree_y + 34, 268, 250
    d.rectangle((mx + 3, my + 3, mx + mw + 3, my + mh + 3), fill="#C8CDD6")
    rrect(d, (mx, my, mx + mw, my + mh), r=8, fill="#FFFFFF", outline=BORDER)
    items = [("打开仓库", False), ("在新标签中打开", False), (None, None),
             ("批量操作…   (2 个仓库)", True),
             ("全部仓库批量操作…   (4 个仓库)", True),
             ("分组内批量操作…", True), (None, None),
             ("编辑 / 移动 / 删除", False)]
    iy = my + 8
    for label, hot in items:
        if label is None:
            d.line((mx + 8, iy + 3, mx + mw - 8, iy + 3), fill=BORDER2, width=1)
            iy += 9
            continue
        if hot:
            rrect(d, (mx + 4, iy, mx + mw - 4, iy + 28), r=5, fill=ACCENT_L)
        txt(d, (mx + 16, iy + 14), label, F["uib"] if hot else F["ui"],
            ACCENT if hot else INK, anchor="lm")
        iy += 30
    ax, ay = 60, by + 110
    rrect(d, (ax, ay, ax + 330, ay + 176), r=8, fill="#FFFFFF", outline=ACCENT)
    txt(d, (ax + 14, ay + 16), "入口说明", F["h2"], ACCENT)
    lines = ["仓库树在「仓库管理」标签页里", "（Welcome.axaml 的 Repository Tree）。", "",
             "E1  多选 + 右键 → 批量操作…", "E2  右键 → 全部仓库批量操作…",
             "E3  右键分组 → 组内批量操作…", "", "现为单选，需改成 SelectionMode",
             "= Multiple 并同步 axaml.cs 取值。"]
    for i, s in enumerate(lines):
        txt(d, (ax + 14, ay + 42 + i * 17), s, F["sm"], INK2)
    rrect(d, (ax, ay + 190, ax + 330, ay + 244), r=8, fill=GREEN_L, outline=GREEN)
    txt(d, (ax + 14, ay + 206), "当前选中 2 个仓库：", F["smb"], GREEN)
    txt(d, (ax + 14, ay + 226), "parent-a,  parent-b", F["mono"], GREEN)
    im.save(os.path.join(OUT, "01-entry.png"))
    return "01-entry.png"


# ---------------------------------------------------------------- page 2
def page_step1():
    w, h = 1180, 660
    im, d, y = window("批量操作 · 1/6 选择仓库", w, h, step=1)
    x0 = 34
    y += 14
    txt(d, (x0, y), "共 4 个仓库，其中 3 个含子模块", F["h2"], INK)
    bx = w - 34 - 300
    btn(d, bx, y - 6, "全选", 62)
    btn(d, bx + 70, y - 6, "全不选", 74)
    btn(d, bx + 152, y - 6, "反选", 62)
    y += 34
    cw = [46, 250, 150, 300]
    header_row(d, x0, y, cw, ["", "仓库", "当前分支", "子模块（.gitmodules name）"])
    y += 30
    rows = [(True, "parent-a", "main", "b", False),
            (True, "parent-b", "main", "b, c", False),
            (True, "child-b", "main", "—（无子模块）", False),
            (False, "child-c", "main", "—（无子模块）", False)]
    for i, (sel, name, br, subs, warn) in enumerate(rows):
        ry = y + i * 40
        if i % 2 == 0:
            rrect(d, (x0, ry, x0 + sum(cw), ry + 40), r=0, fill="#FAFBFC")
        get(d, x0 + 16, ry + 12, sel, "")
        tree_icon(d, x0 + 44, ry + 13, "repo", ACCENT if sel else INK2)
        txt(d, (x0 + 66, ry + 20), name, F["uib"] if sel else F["ui"],
            ACCENT if sel else INK, anchor="lm")
        txt(d, (x0 + cw[0] + 250, ry + 20), br, F["mono"], INK2, anchor="lm")
        txt(d, (x0 + cw[0] + cw[1] + 250, ry + 20), subs, F["ui"], INK2, anchor="lm")
    y += 4 * 40 + 18
    rrect(d, (x0, y, w - 34, y + 52), r=8, fill=ACCENT_L, outline=ACCENT)
    txt(d, (x0 + 14, y + 14), "提示：名称 “b” 同时存在于 parent-a 与 parent-b，", F["sm"], INK)
    txt(d, (x0 + 14, y + 32), "因此按 .gitmodules name 匹配会在两个仓库里同时命中 —— 这正是跨仓库匹配的场景。", F["sm"], INK)
    y += 70
    btn(d, w - 34 - 300, y, "取消", 90)
    btn(d, w - 34 - 200, y, "下一步 ▶", 118, primary=True)
    im.save(os.path.join(OUT, "02-step1-repos.png"))
    return "02-step1-repos.png"


# ---------------------------------------------------------------- page 3
def page_step2():
    w, h = 1180, 700
    im, d, y = window("批量操作 · 2/6 选择子模块（按 .gitmodules name 跨仓库匹配）", w, h, step=2)
    x0 = 34
    y += 14
    rrect(d, (x0, y, x0 + 300, y + 32), r=6, fill="#FFFFFF", outline=BORDER)
    txt(d, (x0 + 12, y + 16), "\U0001F50D 搜索名称…", F["ui"], INK3, anchor="lm")
    txt(d, (x0 + 320, y + 16), "匹配方式：", F["ui"], INK2, anchor="lm")
    rrect(d, (x0 + 400, y, x0 + 620, y + 32), r=6, fill="#FFFFFF", outline=BORDER)
    txt(d, (x0 + 412, y + 16), "忽略大小写  ▾", F["ui"], INK, anchor="lm")
    txt(d, (x0 + 640, y + 16), "（解决 softplan vs SoftPlat 这类差异）", F["sm"], INK3, anchor="lm")
    y += 46
    cw = [46, 220, 300, 160]
    header_row(d, x0, y, cw, ["", "子模块 name", "出现在哪些仓库 / 层级", "选中后影响"])
    y += 30
    data = [(True, "b", "parent-a(1层), parent-b(1层)", "2 个仓库 / 2 项"),
            (True, "c", "parent-b(1层)", "1 个仓库 / 1 项")]
    for i, (sel, name, where, effect) in enumerate(data):
        ry = y + i * 46
        if i % 2 == 0:
            rrect(d, (x0, ry, x0 + sum(cw), ry + 46), r=0, fill="#FAFBFC")
        get(d, x0 + 16, ry + 15, sel, "")
        tree_icon(d, x0 + 44, ry + 16, "sub", ACCENT if sel else INK2)
        txt(d, (x0 + 68, ry + 23), name, F["monob"], ACCENT if sel else INK, anchor="lm")
        txt(d, (x0 + cw[0] + 220, ry + 23), where, F["ui"], INK2, anchor="lm")
        txt(d, (x0 + cw[0] + cw[1] + 220, ry + 23), effect, F["ui"], INK2, anchor="lm")
    y += 2 * 46 + 14
    rrect(d, (x0, y, w - 34, y + 150), r=8, fill=PANEL, outline=BORDER2)
    txt(d, (x0 + 14, y + 14), "▾  b 的展开明细（身份键 = 仓库绝对路径 + 子模块相对路径）", F["smb"], INK2)
    d.line((x0 + 16, y + 40, w - 50, y + 40), fill=BORDER2)
    det = [("E:\\…\\submodule-demo-project\\parent-a", "b", "第 1 层", "ac2ac29"),
           ("E:\\…\\submodule-demo-project\\parent-b", "b", "第 1 层", "c2d9f50")]
    for i, (repo, nm, lvl, cur) in enumerate(det):
        dy = y + 54 + i * 26
        txt(d, (x0 + 20, dy + 9), repo, F["mono"], INK2, anchor="lm")
        txt(d, (x0 + 560, dy + 9), nm, F["monob"], INK, anchor="lm")
        txt(d, (x0 + 610, dy + 9), lvl, F["sm"], INK2, anchor="lm")
        txt(d, (x0 + 680, dy + 9), "当前 " + cur, F["mono"], INK2, anchor="lm")
    txt(d, (x0 + 20, y + 122),
        "同名可能出现在不同层，因此不能只按 name 定位，必须带上相对路径一起作为唯一键。",
        F["sm"], INK2)
    y += 166
    btn(d, w - 34 - 420, y, "◀ 上一步", 100)
    btn(d, w - 34 - 300, y, "全选 / 全不选", 120)
    btn(d, w - 34 - 160, y, "下一步 ▶", 126, primary=True)
    im.save(os.path.join(OUT, "03-step2-submodules.png"))
    return "03-step2-submodules.png"


# ---------------------------------------------------------------- page 4
def page_step3():
    w, h = 1180, 760
    im, d, y = window("批量操作 · 3/6 选择操作（8 操作矩阵）", w, h, step=3)
    x0 = 34
    y += 12
    txt(d, (x0, y), "操作矩阵：  目标 × 及锁定 × 递归  =  8 种", F["h2"], INK)
    y += 30
    mx, my = x0, y
    header_row(d, mx + 210, my, [220, 220], ["及锁定 = 否", "及锁定 = 是"], 30)
    rowsL = ["递归 = 否", "递归 = 是"]
    cells = [["① 到最新", "② 到最新 + 锁定"],
             ["③ 到最新（递归）", "④ 到最新 + 锁定（递归）"]]
    for r, lab in enumerate(rowsL):
        ry = my + 30 + r * 44
        txt(d, (mx + 8, ry + 22), lab, F["uib"], INK2, anchor="lm")
        for c in range(2):
            cx = mx + 210 + c * 220
            rrect(d, (cx, ry, cx + 216, ry + 40), r=6, fill="#FFFFFF", outline=BORDER)
            txt(d, (cx + 12, ry + 20), cells[r][c], F["ui"], INK, anchor="lm")
    y = my + 30 + 2 * 44 + 10
    rrect(d, (x0, y, w - 34, y + 74), r=8, fill=PANEL, outline=BORDER2)
    txt(d, (x0 + 14, y + 14), "目标 = 到指定版本 时，上面每一格换成 ⑤⑥⑦⑧（“到指定版本 / +锁定 / 各自递归”）",
        F["sm"], INK2)
    txt(d, (x0 + 14, y + 40), "指定 rev：", F["ui"], INK, anchor="lm")
    rrect(d, (x0 + 88, y + 28, x0 + 288, y + 58), r=6, fill="#FFFFFF", outline=BORDER)
    txt(d, (x0 + 100, y + 43), "v1.2.0", F["mono"], INK, anchor="lm")
    txt(d, (x0 + 300, y + 43), "支持 tag / branch / SHA（分析时用 ls-remote 解析）", F["sm"], INK3, anchor="lm")
    y += 90
    rrect(d, (x0, y, w - 34, y + 176), r=8, fill="#FFFFFF", outline=BORDER)
    txt(d, (x0 + 16, y + 14), "选项", F["h2"], INK)
    get(d, x0 + 16, y + 44, True, "及锁定 —— 把更新的 SHA 写回父仓库 gitlink，并自动提交（不 push）")
    get(d, x0 + 16, y + 74, True, "递归 —— 子模块及其所有下层（孙、曾孙…）")
    txt(d, (x0 + 16, y + 108), "检出模式：", F["ui"], INK, anchor="lm")
    radio(d, x0 + 100, y + 99, True, "检出（拉取子模块工作区）")
    radio(d, x0 + 340, y + 99, False, "不检出（只更新 gitlink，秒级、省盘）")
    get(d, x0 + 16, y + 136, False, "允许在脏仓库上继续（默认否；脏仓库将被标记为跳过）")
    y += 192
    rrect(d, (x0, y, w - 34, y + 96), r=8, fill="#FFFFFF", outline=BORDER)
    txt(d, (x0 + 16, y + 14), "打 tag", F["h2"], INK)
    get(d, x0 + 16, y + 44, False, "锁定后对最外层父仓库打 tag（默认关闭，不打 tag 也能完成更新 + 锁定）", dis=True)
    txt(d, (x0 + 16, y + 72),
        "开启后，下一步（分析预览）会列出「小+1 / 中+1 / 大+1」三种候选，必须由你选中一种才能执行。",
        F["sm"], INK3)
    y += 112
    btn(d, w - 34 - 320, y, "◀ 上一步", 100)
    btn(d, w - 34 - 200, y, "分析 ▶", 118, primary=True)
    txt(d, (w - 34 - 470, y + 16), "分析 = 零副作用计算，不碰任何仓库", F["sm"], INK3, anchor="rm")
    im.save(os.path.join(OUT, "04-step3-operations.png"))
    return "04-step3-operations.png"


# ---------------------------------------------------------------- page 5
def page_step4():
    w, h = 1180, 820
    im, d, y = window("批量操作 · 4/6 分析预览（零副作用，先看预期再执行）", w, h, step=4)
    x0 = 34
    y += 10
    rrect(d, (x0, y, w - 34, y + 42), r=8, fill=ACCENT_L, outline=ACCENT)
    txt(d, (x0 + 14, y + 21),
        "汇总： 2 个仓库  ·  3 个子模块项  ·  预计产生 4 个提交  ·  跳过 0 项",
        F["uib"], ACCENT, anchor="lm")
    y += 56
    cw = [128, 150, 62, 118, 118, 96, 78]
    header_row(d, x0, y, cw, ["仓库", "项目", "层级", "当前 SHA", "目标 SHA", "动作", "预检"])
    y += 30
    rows = [("parent-a", "(父自身)", "—", "618212e", "244c451", "快进", "ok"),
            ("parent-a", "b", "1", "ac2ac29", "c30bd83", "更新", "ok"),
            ("parent-b", "(父自身)", "—", "c2d9f50", "ad9fb15", "快进", "ok"),
            ("parent-b", "b", "1", "c2d9f50", "c30bd83", "更新", "ok"),
            ("parent-b", "c", "1", "d6f14e3", "4511cdf", "更新", "ok")]
    for i, (repo, item, lvl, cur, tgt, act, st) in enumerate(rows):
        ry = y + i * 36
        if i % 2 == 0:
            rrect(d, (x0, ry, x0 + sum(cw), ry + 36), r=0, fill="#FAFBFC")
        cxx = x0
        txt(d, (cxx + 10, ry + 18), repo, F["uib"], INK, anchor="lm"); cxx += cw[0]
        txt(d, (cxx + 10, ry + 18), item, F["ui"], INK2, anchor="lm"); cxx += cw[1]
        txt(d, (cxx + 10, ry + 18), lvl, F["sm"], INK2, anchor="lm"); cxx += cw[2]
        sha(d, (cxx + 10, ry + 18), cur, INK2, anchor="lm"); cxx += cw[3]
        sha(d, (cxx + 10, ry + 18), tgt, ACCENT, anchor="lm"); cxx += cw[4]
        txt(d, (cxx + 10, ry + 18), act, F["ui"], INK, anchor="lm"); cxx += cw[5]
        chip(d, cxx + 12, ry + 9, "可执行", GREEN, GREEN_L)
    y += len(rows) * 36 + 16
    rrect(d, (x0, y, w - 34, y + 208), r=8, fill="#FFFFFF", outline=AMBER)
    txt(d, (x0 + 16, y + 14), "打 tag —— 仅最外层父仓库（已开启）", F["h2"], AMBER)
    d.line((x0 + 16, y + 40, w - 50, y + 40), fill=BORDER2)
    blocks = [("parent-a", "v1.2.0", ["v1.2.1", "v1.3.0", "v2.0.0"], 1),
              ("parent-b", "v2.0.2", ["v2.0.3", "v2.1.0", "v3.0.0"], 1)]
    by = y + 52
    for repo, base, cands, chosen in blocks:
        txt(d, (x0 + 16, by + 14), repo, F["uib"], INK, anchor="lm")
        txt(d, (x0 + 130, by + 14), "当前最新 tag:", F["sm"], INK2, anchor="lm")
        chip(d, x0 + 226, by + 4, base, INK, "#EDF0F4", F["mono"])
        bx = x0 + 320
        for k, (lab, cand) in enumerate(zip(["小+1", "中+1", "大+1"], cands)):
            on = (k == chosen)
            rrect(d, (bx, by, bx + 190, by + 30), r=6,
                  fill=ACCENT_L if on else "#FFFFFF",
                  outline=ACCENT if on else BORDER)
            radio(d, bx + 10, by + 8, on, f"{lab} → {cand}")
            bx += 200
        by += 42
    txt(d, (x0 + 16, y + 186),
        "必须选中一种级别；若候选 tag 已存在会被标红并阻止执行。（此处为最外层父仓库，各自按自己的最新 tag 自增）",
        F["sm"], INK3)
    y += 224
    txt(d, (x0, y + 16), "✓ 以上均为预演结果，尚未对任何仓库做出修改", F["smb"], GREEN)
    btn(d, w - 34 - 330, y, "◀ 上一步", 96)
    btn(d, w - 34 - 224, y, "重新分析", 104)
    btn(d, w - 34 - 110, y, "执行 ▶", 110, primary=True)
    im.save(os.path.join(OUT, "05-step4-preview.png"))
    return "05-step4-preview.png"


# ---------------------------------------------------------------- page 6
def page_step5():
    w, h = 1180, 640
    im, d, y = window("批量操作 · 5/6 执行中（单进度通知）", w, h, step=5)
    x0 = 34
    y += 16
    txt(d, (x0, y), "阶段 5/5：执行中", F["h2"], INK)
    txt(d, (w - 34, y + 8), "62%", F["big"], ACCENT, anchor="ra")
    y += 30
    rrect(d, (x0, y, w - 34, y + 16), r=8, fill="#DFE3E9")
    rrect(d, (x0, y, x0 + int((w - 68) * 0.62), y + 16), r=8, fill=ACCENT)
    y += 34
    stages = [("准备计划", True), ("逐仓库初始化", True), ("分析", True), ("执行", False), ("验证", False)]
    sx = x0
    for name, done in stages:
        cur = name == "执行"
        col = GREEN if done else (ACCENT if cur else INK3)
        d.ellipse((sx, y + 4, sx + 18, y + 22), fill=col)
        txt(d, (sx + 9, y + 13), "✓" if done else ("●" if cur else ""), F["smb"], "#FFFFFF", anchor="mm")
        txt(d, (sx + 26, y + 13), name, F["uib"] if cur else F["ui"], col, anchor="lm")
        sx += 150
    y += 44
    rrect(d, (x0, y, w - 34, y + 44), r=8, fill=PANEL, outline=BORDER2)
    txt(d, (x0 + 14, y + 14), "当前：", F["sm"], INK2, anchor="lm")
    txt(d, (x0 + 60, y + 14), "parent-b / c", F["uib"], INK, anchor="lm")
    txt(d, (w - 34 - 330, y + 14), "已处理 3 / 5 项", F["sm"], INK2, anchor="lm")
    txt(d, (x0 + 14, y + 32), "子模块 c：fetch → checkout --detach 4511cdf → git add c → commit", F["sm"], INK2)
    y += 58
    rrect(d, (x0, y, w - 34, h - 76), r=8, fill="#1E2430")
    txt(d, (x0 + 14, y + 12), "▾ 详细日志（同步写入各仓库的 ViewLogs）", F["smb"], "#9FB0C8")
    logs = [
        ("$ git -C parent-a fetch --prune origin", "#8FA6C4"),
        ("$ git -C parent-a merge --ff-only origin/main", "#8FA6C4"),
        ("  Updating 618212e..244c451  Fast-forward", "#6FCF97"),
        ("$ git -C parent-a update-index --cacheinfo 160000,c30bd83…,b", "#8FA6C4"),
        ("$ git -C parent-a commit -m \"batch: lock b\"", "#8FA6C4"),
        ("  [main 7a1c9de] batch: lock b", "#6FCF97"),
        ("$ git -C parent-b fetch --prune origin", "#8FA6C4"),
        ("$ git -C parent-b submodule update --init -- c", "#8FA6C4"),
        ("  Submodule path 'c': checked out '4511cdf…'", "#6FCF97"),
        ("$ git -C parent-b add c && git commit -m \"batch: lock b,c\"", "#8FA6C4"),
    ]
    ly = y + 38
    for s, col in logs:
        txt(d, (x0 + 16, ly), s, F["mono"], col)
        ly += 19
    btn(d, w - 34 - 100, h - 58, "取消", 100)
    im.save(os.path.join(OUT, "06-step5-progress.png"))
    return "06-step5-progress.png"


# ---------------------------------------------------------------- page 7
def page_step6():
    w, h = 1180, 760
    im, d, y = window("批量操作 · 6/6 结果汇总（含人工 push）", w, h, step=6)
    x0 = 34
    y += 14
    cards = [("✅", "成功", "2 仓库", GREEN, GREEN_L),
             ("❌", "失败", "0 仓库", RED, RED_L),
             ("⏭", "跳过", "0 项", INK2, "#EDF0F4"),
             ("🔍", "验证", "5/5 一致", ACCENT, ACCENT_L)]
    cx = x0
    for icon, lab, val, col, bg in cards:
        rrect(d, (cx, y, cx + 258, y + 70), r=8, fill=bg, outline=col)
        txt(d, (cx + 16, y + 22), icon, F["h2"], col, anchor="lm")
        txt(d, (cx + 52, y + 20), lab, F["sm"], INK2, anchor="lm")
        txt(d, (cx + 52, y + 44), val, F["h2"], col, anchor="lm")
        cx += 272
    y += 88
    txt(d, (x0, y), "已产生的提交（待推送）—— 推送需你手动点击，逐仓库串行", F["h2"], INK)
    y += 26
    commits = [("parent-a", "main", "7a1c9de", "batch: update + lock b",
                ["b: ac2ac29 → c30bd83"], None),
               ("parent-b", "main", "b4e8f21", "batch: update + lock b, c",
                ["b: c2d9f50 → c30bd83", "c: d6f14e3 → 4511cdf"], "v2.1.0")]
    for repo, br, c, msg, changes, tag in commits:
        ch = 108 if len(changes) > 1 else 96
        rrect(d, (x0, y, w - 34, y + ch), r=8, fill="#FFFFFF", outline=BORDER)
        get(d, x0 + 14, y + 16, True, "")
        txt(d, (x0 + 44, y + 24), repo, F["uib"], INK, anchor="lm")
        chip(d, x0 + 44 + tw(d, repo, F["uib"]) + 12, y + 15, br, INK2, "#EDF0F4", F["xs"])
        sha(d, (x0 + 250, y + 24), c, ACCENT, anchor="lm")
        txt(d, (x0 + 350, y + 24), msg, F["ui"], INK, anchor="lm")
        if tag:
            chip(d, w - 34 - 120, y + 15, "➕ " + tag, GREEN, GREEN_L, F["xs"])
        cy = y + 46
        for s in changes:
            txt(d, (x0 + 60, cy), "•", F["ui"], INK3, anchor="lm")
            nm, rest = s.split(": ", 1)
            sha(d, (x0 + 78, cy + 8), nm + ":", INK2, anchor="lm")
            txt(d, (x0 + 130, cy + 8), rest, F["mono"], INK2, anchor="lm")
            cy += 20
        y += ch + 10
    rrect(d, (x0, y, w - 34, y + 86), r=8, fill="#FFFFFF", outline=BORDER)
    bx = x0 + 16
    bx = btn(d, bx, y + 16, "查看详情") + 10
    bx = btn(d, bx, y + 16, "推送选中仓库（需人工确认）", primary=True) + 10
    bx = btn(d, bx, y + 16, "稍后") + 10
    btn(d, w - 34 - 130, y + 16, "导出报告", 114)
    txt(d, (x0 + 16, y + 60),
        "ⓘ 未推送的仓库仍可安全回滚；一旦推送，该仓库将失去回滚能力（界面会显式标注）。",
        F["sm"], AMBER)
    y += 102
    txt(d, (x0, y), "示例：parent-a 与 parent-b 均按 .gitmodules name 命中子模块 “b”，", F["sm"], INK2)
    txt(d, (x0, y + 18), "一次批量操作同时更新并锁定了两个仓库 —— 即“多仓库 × 多子模块”。", F["sm"], INK2)
    im.save(os.path.join(OUT, "07-step6-result.png"))
    return "07-step6-result.png"


if __name__ == "__main__":
    made = [page_entry(), page_step1(), page_step2(), page_step3(),
            page_step4(), page_step5(), page_step6()]
    print("generated:")
    for m in made:
        p = os.path.join(OUT, m)
        print(f"  {m}  ({os.path.getsize(p)//1024} KB)")
