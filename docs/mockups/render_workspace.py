"""Render the workspace multi-repository page mockups (for review)."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from render import (new, rrect, txt, tw, sha, chip, get, radio, btn,
                    header_row, window, F, INK, INK2, INK3, BORDER, BORDER2,
                    PANEL, ACCENT, ACCENT_L, GREEN, GREEN_L, AMBER, AMBER_L,
                    RED, RED_L, CARD, TITLEBG, BG)

OUT = os.path.dirname(os.path.abspath(__file__))
checks = []


def cloud(d, x, y, col=INK2, s=1.0):
    """Small cloud glyph for remote repositories."""
    d.ellipse((x + 2, y + 6, x + 9, y + 13), outline=col, width=1)
    d.ellipse((x + 7, y + 3, x + 15, y + 13), outline=col, width=1)
    d.ellipse((x + 12, y + 7, x + 18, y + 13), outline=col, width=1)
    d.rectangle((x + 4, y + 11, x + 16, y + 13), fill=None, outline=None)


def repo_icon(d, x, y, col):
    d.rectangle((x, y + 2, x + 13, y + 15), outline=col, width=1)
    for i, w in enumerate((7, 7, 4)):
        d.line((x + 3, y + 6 + i * 3, x + 3 + w, y + 6 + i * 3), fill=col, width=1)


def folder_icon(d, x, y):
    d.rectangle((x, y + 3, x + 6, y + 8), fill="#E8B84B")
    d.rectangle((x, y + 5, x + 14, y + 14), fill="#F0C75E")


def tool_btn(d, x, y, label, w=None, h=28, primary=False, enabled=True):
    font = F["ui"]
    w = w or (tw(d, label, font) + 22)
    fill = (ACCENT if primary else "#FFFFFF") if enabled else "#F0F2F5"
    outline = (ACCENT if primary else BORDER) if enabled else BORDER2
    fg = ("#FFFFFF" if primary else INK) if enabled else INK3
    rrect(d, (x, y, x + w, y + h), r=6, fill=fill, outline=outline)
    txt(d, (x + w / 2, y + h / 2), label, font, fg, anchor="mm")
    return x + w


def badge(d, x, y, text, fg, bg):
    return chip(d, x, y, text, fg, bg)


def W(s, font):
    from PIL import ImageDraw, Image
    global _d
    try:
        return _d.textlength(s, font=font)
    except Exception:
        im = Image.new("RGB", (10, 10)); _d = ImageDraw.Draw(im)
        return _d.textlength(s, font=font)


def note(d, x, y, w, lines, color=ACCENT, title=None, bg="#FFFFFF"):
    h = 16 + len(lines) * 17 + (20 if title else 0)
    rrect(d, (x, y, x + w, y + h), r=8, fill=bg, outline=color)
    cy = y + 12
    if title:
        txt(d, (x + 12, cy), title, F["smb"], color)
        cy += 20
    for line in lines:
        txt(d, (x + 12, cy), line, F["sm"], INK2)
        cy += 17
    return y + h


# ------------------------------------------------------------------ W1
def w1_workspace():
    w, h = 1180, 660
    im, d = new(w, h)
    rrect(d, (0, 0, w - 1, h - 1), r=10, fill=BG, outline=BORDER)
    d.rounded_rectangle((0, 0, w - 1, 38), radius=10, fill=TITLEBG)
    d.rectangle((0, 26, w - 1, 38), fill=TITLEBG)
    txt(d, (16, 11), "SourceGit  —  工作区（多仓库管理）", F["uib"], "#FFFFFF")

    ty = 38
    rrect(d, (10, ty + 8, w - 11, ty + 44), r=8, fill="#E3E7EC")
    for i, (name, active) in enumerate([("新标签页", True), ("parent-a", False)]):
        wd = tw(d, name, F["ui"]) + 34
        x = 20 + i * (wd + 8)
        rrect(d, (x, ty + 12, x + wd, ty + 40), r=6, fill="#FFFFFF" if active else "#DFE3E9",
              outline=BORDER if active else None)
        txt(d, (x + wd / 2, ty + 26), name, F["uib"] if active else F["ui"],
            ACCENT if active else INK2, anchor="mm")
    txt(d, (w - 34, ty + 26), "工作区：默认 ▾", F["ui"], INK2, anchor="rm")

    by = ty + 56
    rrect(d, (10, by, w - 11, h - 12), r=8, fill=CARD, outline=BORDER)

    # toolbar
    tx, tyy = 24, by + 14
    tx = tool_btn(d, tx, tyy, "＋ 添加来源 ▾") + 8
    tx = tool_btn(d, tx, tyy, "⇅ 全部刷新") + 8
    rrect(d, (w - 460, tyy, w - 190, tyy + 28), r=14, fill=PANEL, outline=BORDER)
    txt(d, (w - 444, tyy + 14), "🔍 搜索仓库…", F["ui"], INK3, anchor="lm")
    tool_btn(d, w - 176, tyy, "批量操作 (2)", 150, primary=True)

    # tree
    x0, y0 = 30, tyy + 46
    row = 32

    def source_row(y, icon, label, summary, ops, expanded=True, sel=False):
        if sel:
            rrect(d, (x0 - 6, y, x0 + 1080, y + row - 2), r=5, fill=ACCENT_L, outline=ACCENT)
        cx = x0
        d.polygon([(cx, y + 13), (cx + 8, y + 13), (cx + 4, y + 18 if expanded else y + 8)],
                  fill=INK2)
        cx += 16
        if icon == "folder":
            folder_icon(d, cx, y + 8)
        else:
            cloud(d, cx - 2, y + 7)
        cx += 24
        txt(d, (cx, y + 15), label, F["uib"], INK, anchor="lm")
        cx += tw(d, label, F["uib"]) + 12
        txt(d, (cx, y + 15), summary, F["sm"], INK3, anchor="lm")
        ox = x0 + 800
        for op in ops:
            ox = tool_btn(d, ox, y + 2, op, h=24) + 6

    def repo_row(y, remote, name, branch, state, action=None, selected=False):
        if selected:
            rrect(d, (x0 - 6, y, x0 + 700, y + row - 2), r=5, fill=ACCENT_L, outline=ACCENT)
        cx = x0 + 46
        if remote:
            cloud(d, cx - 2, y + 8)
        else:
            repo_icon(d, cx, y + 8, INK2)
        cx += 26
        txt(d, (cx, y + 15), name, F["uib"], INK, anchor="lm")
        txt(d, (cx + 150, y + 15), branch, F["mono"], INK2, anchor="lm")
        if state == "local":
            badge(d, cx + 226, y + 7, "✓ 本地", GREEN, GREEN_L)
        else:
            badge(d, cx + 226, y + 7, "○ 未克隆", AMBER, AMBER_L)
        if action:
            tool_btn(d, cx + 320, y + 4, action, 66, h=22)
        if selected:
            badge(d, cx + 400, y + 7, "已选", ACCENT, "#FFFFFF")

    y = y0
    source_row(y, "folder", "E:\\work\\repos", "2 个仓库", ["扫描", "批量", "✕"])
    y += row + 2
    repo_row(y, False, "parent-a", "main", "local", selected=True); y += row
    repo_row(y, False, "parent-b", "main", "local", selected=True); y += row
    y += 6
    source_row(y, "cloud", "zzsv:6610/submodule-demo-project", "5 个仓库", ["检索", "批量", "✕"])
    y += row + 2
    for name in ("parent-a", "child-b", "child-c", "child-lib"):
        repo_row(y, True, name, "main", "remote", action="克隆"); y += row
    y += 6
    source_row(y, "folder", "SoftPlat-prebuilt", "单个仓库", ["批量", "✕"], expanded=False)
    y += row + 2
    repo_row(y, False, "(单个仓库本身)", "main", "local")

    # annotations
    ax = 706
    ny = by + 78
    ny = note(d, ax, ny, 430,
              ["工作区页本身管理多仓库：",
               "  · 本地文件夹来源（递归扫描）",
               "  · 远程项目来源（检索子仓库）",
               "  · 单个仓库"],
              ACCENT, "① 来源节点") + 10
    ny = note(d, ax, ny, 430,
              ["✓ 本地 = 可直接参与批量操作",
               "○ 未克隆 = 只在远程存在，行尾可单个克隆",
               "  勾选后批量操作会先自动克隆（见待确认③）"],
              GREEN, "② 仓库状态徽标") + 10
    ny = note(d, ax, ny, 430,
              ["工具栏右侧「批量操作 (N)」= 对选中项批量",
               "右键单个仓库 →「打开」= 进原仓库页做单仓库操作"],
              ACCENT, "③ 批量 / 单个两条入口", bg=ACCENT_L)

    # status bar
    rrect(d, (24, h - 42, w - 24, h - 18), r=6, fill=PANEL, outline=BORDER2)
    txt(d, (36, h - 30), "已选 2 个仓库   ·   可批量操作", F["sm"], INK2, anchor="lm")

    im.save(os.path.join(OUT, "w1-workspace-overview.png"))
    return "w1-workspace-overview.png"


# ------------------------------------------------------------------ W2
def w2_open_folder():
    w, h = 1180, 620
    im, d = new(w, h)
    rrect(d, (0, 0, w - 1, h - 1), r=10, fill=BG, outline=BORDER)
    d.rounded_rectangle((0, 0, w - 1, 38), radius=10, fill=TITLEBG)
    d.rectangle((0, 26, w - 1, 38), fill=TITLEBG)
    txt(d, (16, 11), "「打开」支持多仓库文件夹", F["uib"], "#FFFFFF")

    # decision tree
    note(d, 34, 60, 500,
         ["点「打开本地仓库」→ 选一个文件夹", "", "情况 A：文件夹本身就是仓库",
          "   → 直接打开它（保持现状）", "",
          "情况 B：不是仓库，但递归含 N 个仓库",
          "   → 弹确认窗口（见右侧），默认全选", "",
          "情况 C：里面没有仓库",
          "   → 提示「该文件夹下未找到仓库」"],
         ACCENT, "判定逻辑")

    # dialog
    dx, dy, dw = 570, 60, 576
    d.rectangle((dx + 4, dy + 4, dx + dw + 4, dy + 380), fill="#C8CDD6")
    rrect(d, (dx, dy, dx + dw, dy + 380), r=10, fill="#FFFFFF", outline=BORDER)
    txt(d, (dx + 20, dy + 18), "该文件夹包含 3 个仓库", F["h2"], INK)
    txt(d, (dx + 20, dy + 44), "来源：E:\\work\\repos", F["sm"], INK3)
    d.line((dx + 16, dy + 66, dx + dw - 16, dy + 66), fill=BORDER2)

    ry = dy + 78
    for sel, name, branch in [(True, "parent-a", "main"),
                              (True, "parent-b", "main"),
                              (True, "sub/child-b", "main")]:
        rrect(d, (dx + 16, ry, dx + dw - 16, ry + 34), r=6, fill="#FAFBFC", outline=BORDER2)
        get(d, dx + 28, ry + 9, sel, "")
        repo_icon(d, dx + 56, ry + 9, INK2)
        txt(d, (dx + 80, ry + 17), name, F["uib"], INK, anchor="lm")
        txt(d, (dx + 260, ry + 17), branch, F["mono"], INK2, anchor="lm")
        ry += 40

    rrect(d, (dx + 16, ry + 4, dx + dw - 16, ry + 58), r=6, fill=ACCENT_L, outline=ACCENT)
    txt(d, (dx + 28, ry + 18), "这些仓库会作为一个「本地文件夹来源」加入工作区。", F["sm"], INK)
    txt(d, (dx + 28, ry + 38), "以后可在这个来源上重新扫描 / 批量操作 / 移除。", F["sm"], INK2)

    btn(d, dx + dw - 320, dy + 330, "取消", 90)
    btn(d, dx + dw - 220, dy + 330, "添加选中的 3 个", 200, primary=True)

    note(d, 34, 300, 500,
         ["为什么默认全选还要确认：",
          "误选整个磁盘根目录会一次导入大量仓库，",
          "确认一次比事后清理便宜。"],
         AMBER, "设计取舍", bg=AMBER_L)

    note(d, 34, 420, 500,
         ["来源中的本地仓库同时写入现有 RepositoryNodes，",
          "复用现有的打开 / 状态刷新机制，不重复实现。"],
         GREEN, "与现有机制衔接", bg=GREEN_L)

    im.save(os.path.join(OUT, "w2-open-folder.png"))
    return "w2-open-folder.png"


# ------------------------------------------------------------------ W3
def w3_menus():
    w, h = 1180, 700
    im, d = new(w, h)
    rrect(d, (0, 0, w - 1, h - 1), r=10, fill=BG, outline=BORDER)
    d.rounded_rectangle((0, 0, w - 1, 38), radius=10, fill=TITLEBG)
    d.rectangle((0, 26, w - 1, 38), fill=TITLEBG)
    txt(d, (16, 11), "右键菜单三套（新项 = 高亮，现有项 = 灰）", F["uib"], "#FFFFFF")

    cols = [
        ("① 来源节点", ACCENT,
         [("重新扫描 / 重新检索", "new"), None,
          ("批量操作（该来源下 N 个）", "new"),
          ("克隆全部未克隆项（N）", "new"), None,
          ("在文件管理器中打开", "grey"),
          ("编辑来源 / 移除来源", "new")]),
        ("② 本地仓库节点", GREEN,
         [("打开", "new"),
          ("批量操作此仓库", "new"), None,
          ("打开所在文件夹", "grey"),
          ("打开终端", "grey"),
          ("刷新状态", "grey"), None,
          ("编辑 / 移动 / 删除", "grey")]),
        ("③ 远程未克隆仓库", AMBER,
         [("克隆到工作区…", "new"),
          ("克隆并批量操作", "new"), None,
          ("复制仓库地址", "grey"), None,
          ("移除", "new")]),
    ]

    cw = 356
    for i, (title, color, items) in enumerate(cols):
        x = 34 + i * (cw + 22)
        y = 62
        rrect(d, (x, y, x + cw, y + 34), r=8, fill=color)
        txt(d, (x + 16, y + 17), title, F["h2"], "#FFFFFF", anchor="lm")
        y += 46

        mh = 16 + sum(10 if it is None else 32 for it in items)
        rrect(d, (x, y, x + cw, y + mh), r=8, fill="#FFFFFF", outline=BORDER)
        iy = y + 8
        for item in items:
            if item is None:
                d.line((x + 10, iy + 4, x + cw - 10, iy + 4), fill=BORDER2)
                iy += 10
                continue
            label, kind = item
            isnew = kind == "new"
            if isnew:
                rrect(d, (x + 5, iy, x + cw - 5, iy + 28), r=5, fill=ACCENT_L)
            txt(d, (x + 16, iy + 14), label, F["uib"] if isnew else F["ui"],
                ACCENT if isnew else INK2, anchor="lm")
            if isnew:
                chip(d, x + cw - 52, iy + 5, "新", "#FFFFFF", ACCENT)
            iy += 32

    ny = 62 + 46 + 16 + 9 * 32 + 24
    note(d, 34, ny, 1112,
         ["批量路径：工具栏「批量操作 (N)」 或 来源右键「批量操作（该来源下 N 个）」 → 进已实现的向导（分析预览 → 执行 → 汇总 → 人工推送）",
          "单个路径：仓库右键「打开」→ 进入 SourceGit 原有仓库页，单仓库功能完全不变；或「批量操作此仓库」只带这一个仓库进向导"],
         ACCENT, "两条路径的分工", bg=ACCENT_L)

    im.save(os.path.join(OUT, "w3-context-menus.png"))
    return "w3-context-menus.png"


# ------------------------------------------------------------------ W4
def circled(d, x, y, n, color):
    d.ellipse((x, y, x + 20, y + 20), fill=color)
    txt(d, (x + 10, y + 10), n, F["smb"], "#FFFFFF", anchor="mm")


def w4_entry_points():
    w, h = 1180, 600
    im, d = new(w, h)
    rrect(d, (0, 0, w - 1, h - 1), r=10, fill=BG, outline=BORDER)
    d.rounded_rectangle((0, 0, w - 1, 38), radius=10, fill=TITLEBG)
    d.rectangle((0, 26, w - 1, 38), fill=TITLEBG)
    txt(d, (16, 11), "入口位置：工作区页顶部工具栏最左侧", F["uib"], "#FFFFFF")

    # tab bar
    ty = 44
    rrect(d, (10, ty, w - 11, ty + 42), r=8, fill="#E3E7EC")
    wd = tw(d, "新标签页", F["uib"]) + 34
    rrect(d, (20, ty + 7, 20 + wd, ty + 35), r=6, fill="#FFFFFF", outline=BORDER)
    txt(d, (20 + wd / 2, ty + 21), "新标签页", F["uib"], ACCENT, anchor="mm")
    txt(d, (w - 34, ty + 21), "← 先按 Ctrl+T 到这个页面", F["sm"], INK3, anchor="rm")

    # page
    py = ty + 52
    rrect(d, (10, py, w - 11, py + 190), r=8, fill=CARD, outline=BORDER)

    tx, tyy = 26, py + 20
    b1x = tx
    w1 = tw(d, "＋ 添加来源 ▾", F["uib"]) + 26
    rrect(d, (b1x - 3, tyy - 3, b1x + w1 + 3, tyy + 31), r=8, fill=None, outline=RED, width=2)
    tool_btn(d, b1x, tyy, "＋ 添加来源 ▾", primary=True)
    circled(d, b1x - 14, tyy - 16, "1", RED)

    b2x = b1x + w1 + 14
    w2 = tw(d, "打开本地仓库", F["uib"]) + 26
    rrect(d, (b2x - 3, tyy - 3, b2x + w2 + 3, tyy + 31), r=8, fill=None, outline=GREEN, width=2)
    tool_btn(d, b2x, tyy, "打开本地仓库")
    circled(d, b2x - 14, tyy - 16, "2", GREEN)

    b3x = b2x + w2 + 14
    tool_btn(d, b3x, tyy, "打开终端")

    rrect(d, (w - 460, tyy, w - 190, tyy + 28), r=14, fill=PANEL, outline=BORDER)
    txt(d, (w - 444, tyy + 14), "🔍 搜索仓库…", F["ui"], INK3, anchor="lm")
    tool_btn(d, w - 176, tyy, "批量操作 (2)", 150, primary=True)

    # opened dropdown under entry 1
    dx, dy = b1x, tyy + 36
    items = [("📁  本地文件夹…", True), ("🌐  远程地址…", False), ("📦  单个仓库…", False)]
    dh = 10 + len(items) * 30
    rrect(d, (dx + 3, dy + 3, dx + 250 + 3, dy + dh + 3), r=8, fill="#C8CDD6")
    rrect(d, (dx, dy, dx + 250, dy + dh), r=8, fill="#FFFFFF", outline=BORDER)
    iy = dy + 5
    for label, target in items:
        if target:
            rrect(d, (dx + 4, iy, dx + 246, iy + 28), r=5, fill=ACCENT_L)
        txt(d, (dx + 14, iy + 14), label, F["uib"] if target else F["ui"],
            ACCENT if target else INK2, anchor="lm")
        if target:
            txt(d, (dx + 256, iy + 14), "← 走这条", F["smb"], ACCENT, anchor="lm")
        iy += 30

    # annotation panel
    ax, ay = 620, py + 24
    ay = note(d, ax, ay, 520,
              ["位置：工具栏最左第一个按钮（新增）",
               "下拉三项：本地文件夹 / 远程地址 / 单个仓库",
               "选「本地文件夹…」→ 系统目录选择框 → 自动递归扫描",
               "→ 弹确认窗（默认全选）→ 加入工作区为「📁 来源」节点"],
              RED, "① ＋ 添加来源 ▾   （主入口）", bg="#FFF5F5") + 12
    ay = note(d, ax, ay, 520,
              ["SourceGit 原有按钮（Ctrl+L），行为扩展、位置不变",
               "选中单个仓库  → 直接打开（现状不变）",
               "选中含多仓库的文件夹 → 弹同一个确认窗，导入为来源"],
              GREEN, "② 打开本地仓库   （沿用你的习惯）", bg=GREEN_L) + 12
    note(d, ax, ay, 520,
         ["批量操作入口：工具栏最右侧「批量操作 (N)」",
          "单个操作入口：仓库节点右键 →「打开」"],
         ACCENT, "③ 批量 / 单个", bg=ACCENT_L)

    # bottom note
    rrect(d, (26, py + 200, w - 26, h - 20), r=8, fill=PANEL, outline=BORDER2)
    txt(d, (40, py + 216),
        "所有入口都在这个工具栏上，不藏在右键菜单里；右键（仓库树空白处 →「添加来源 ▾」）只是同等能力的补充。",
        F["ui"], INK2)
    txt(d, (40, py + 240),
        "「打开多仓库文件夹」这条路径同时挂在 ① 和 ② 上：① 是明确意图，② 是沿用习惯，最终进同一个确认窗。",
        F["ui"], INK2)

    im.save(os.path.join(OUT, "w4-entry-points.png"))
    return "w4-entry-points.png"


if __name__ == "__main__":
    from PIL import Image, ImageDraw
    _d = ImageDraw.Draw(Image.new("RGB", (10, 10)))

    made = [w1_workspace(), w2_open_folder(), w3_menus(), w4_entry_points()]
    print("generated:")
    for m in made:
        p = os.path.join(OUT, m)
        img = Image.open(p)
        print(f"  {m:32} {img.width}x{img.height}  {os.path.getsize(p)//1024} KB")
