"""Step 3 / Step 4 mockups for the 'checkout to a specified version' case."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from render import (new, rrect, txt, tw, sha, chip, get, radio, btn,
                    header_row, tree_icon, window, F, INK, INK2, INK3, BORDER,
                    BORDER2, PANEL, ACCENT, ACCENT_L, GREEN, GREEN_L, AMBER,
                    AMBER_L, RED, RED_L, CARD)

OUT = os.path.dirname(os.path.abspath(__file__))
checks = []


def combo(d, x, y, w, text, mono=False, h=28):
    rrect(d, (x, y, x + w, y + h), r=5, fill="#FFFFFF", outline=BORDER)
    txt(d, (x + 9, y + h / 2), text, F["mono"] if mono else F["ui"], INK, anchor="lm")
    cx = x + w - 14
    d.polygon([(cx - 4, y + h / 2 - 2), (cx + 4, y + h / 2 - 2), (cx, y + h / 2 + 3)], fill=INK3)
    return x + w


def chk(what, text, font, avail, indent=0):
    need = tw(Image := __import__("PIL.ImageDraw", fromlist=["ImageDraw"])
              .ImageDraw.Draw(__import__("PIL.Image", fromlist=["Image"])
                              .new("RGB", (10, 10))), text, F[font]) + indent
    checks.append((what, text, round(need), avail, need <= avail))


# ------------------------------------------------------------------ page 08
def page_step3_spec():
    w, h = 1180, 900
    im, d, y = window("批量操作 · 3/6 选择操作（目标 = 到指定版本）", w, h, step=3)
    x0 = 34
    y += 12
    txt(d, (x0, y), "目标", F["h2"], INK)
    y += 28
    radio(d, x0, y, False, "更新到最新")
    radio(d, x0 + 160, y, True, "到指定版本")
    y += 34

    # ---- version assignment panel
    rrect(d, (x0, y, w - 34, y + 330), r=8, fill="#FFFFFF", outline=ACCENT)
    txt(d, (x0 + 16, y + 14), "版本指定", F["h2"], ACCENT)
    radio(d, x0 + 16, y + 40, True, "逐项指定（推荐）")
    radio(d, x0 + 210, y + 40, False, "统一指定（一个 rev 套用到全部）")
    txt(d, (w - 34 - 16, y + 49), "下拉候选 = 该仓库真实可用的 tag / branch", F["sm"], INK3, anchor="rm")

    tx, ty = x0 + 16, y + 74
    cw = [250, 140, 200, 90]
    header_row(d, tx, ty, cw, ["对象", "所属仓库", "指定版本", "来源"])
    rows = [
        ("parent-a （父自身）", "parent-a", "v1.1.0", "tag"),
        ("parent-a / b", "parent-a", "b-v1.2.0", "tag"),
        ("parent-b （父自身）", "parent-b", "v2.0.1", "tag"),
        ("parent-b / b", "parent-b", "b-v1.2.0", "tag"),
        ("parent-b / c", "parent-b", "c-v1.0.1", "tag"),
    ]
    ty += 30
    for i, (obj, repo, ver, src) in enumerate(rows):
        ry = ty + i * 38
        if i % 2 == 0:
            rrect(d, (tx, ry, tx + sum(cw), ry + 38), r=0, fill="#FAFBFC")
        txt(d, (tx + 10, ry + 19), obj, F["ui"], INK, anchor="lm")
        txt(d, (tx + cw[0] + 10, ry + 19), repo, F["mono"], INK2, anchor="lm")
        combo(d, tx + cw[0] + cw[1] + 6, ry + 5, cw[2] - 12, ver, mono=True)
        txt(d, (tx + cw[0] + cw[1] + cw[2] + 14, ry + 19), src, F["sm"], INK3, anchor="lm")
    yy = ty + len(rows) * 38 + 8
    txt(d, (tx, yy + 8), "也可直接在框里粘贴 SHA；父自身同样需要指定版本（与“更新含父本身”一致）。",
        F["sm"], INK2)

    # ---- unified-mode warning
    rrect(d, (x0 + 16, y + 276, w - 34 - 16, y + 320), r=6, fill=RED_L, outline=RED)
    txt(d, (x0 + 28, y + 288), "⚠ 若改用「统一指定」：", F["smb"], RED)
    txt(d, (x0 + 28, y + 306),
        "同一个 rev 套到所有对象；你的 demo 里 child-b 用 b-v* 而 child-c 用 c-v*，"
        "填 b-v1.2.0 会让 parent-b / c 解析失败并阻止执行。",
        F["sm"], RED)
    y += 348

    # ---- options (condensed)
    rrect(d, (x0, y, w - 34, y + 120), r=8, fill="#FFFFFF", outline=BORDER)
    txt(d, (x0 + 16, y + 14), "选项", F["h2"], INK)
    get(d, x0 + 16, y + 42, True, "及锁定 —— 把解析出的 SHA 写回父仓库 gitlink，并自动提交（不 push）")
    get(d, x0 + 16, y + 70, True, "递归 —— 子模块及其所有下层")
    txt(d, (x0 + 16, y + 96), "检出模式：", F["ui"], INK, anchor="lm")
    radio(d, x0 + 100, y + 87, True, "检出")
    radio(d, x0 + 220, y + 87, False, "不检出（只写 gitlink）")
    txt(d, (x0 + 470, y + 96), "不检出时同样可“到指定版本”——只需 ls-remote 解析，无需 clone",
        F["sm"], INK3, anchor="lm")
    y += 136

    # ---- tag
    rrect(d, (x0, y, w - 34, y + 74), r=8, fill="#FFFFFF", outline=BORDER)
    txt(d, (x0 + 16, y + 14), "打 tag", F["h2"], INK)
    get(d, x0 + 16, y + 42, False, "锁定后对最外层父仓库打 tag（默认关闭）", dis=True)
    txt(d, (x0 + 420, y + 51), "开启后需在下一步从「小+1 / 中+1 / 大+1」中选中一种", F["sm"], INK3, anchor="lm")
    y += 90
    btn(d, w - 34 - 320, y, "◀ 上一步", 100)
    btn(d, w - 34 - 200, y, "分析 ▶", 118, primary=True)
    im.save(os.path.join(OUT, "08-step3-specified-version.png"))
    return "08-step3-specified-version.png"


# ------------------------------------------------------------------ page 09
def page_step4_spec():
    w, h = 1180, 760
    im, d, y = window("批量操作 · 4/6 分析预览（到指定版本）", w, h, step=4)
    x0 = 34
    y += 10
    rrect(d, (x0, y, w - 34, y + 42), r=8, fill=ACCENT_L, outline=ACCENT)
    txt(d, (x0 + 14, y + 21),
        "汇总： 2 个仓库  ·  5 个对象  ·  4 项将变更  ·  1 项无变化  ·  0 项解析失败",
        F["uib"], ACCENT, anchor="lm")
    y += 56
    cw = [122, 142, 54, 112, 132, 112, 64, 96, 278]
    header_row(d, x0, y, cw,
               ["仓库", "项目", "层级", "当前 SHA", "指定版本", "目标 SHA", "动作", "解析", "说明"])
    y += 30
    rows = [
        ("parent-a", "(父自身)", "—", "618212e", "v1.1.0",   "f4ee2cb", "检出", "ok",   ""),
        ("parent-a", "b",        "1", "ac2ac29", "b-v1.2.0", "c826146", "检出", "ok",   ""),
        ("parent-b", "(父自身)", "—", "c2d9f50", "v2.0.1",   "06a0c7d", "检出", "ok",   ""),
        ("parent-b", "b",        "1", "c2d9f50", "b-v1.2.0", "c826146", "检出", "ok",   ""),
        ("parent-b", "c",        "1", "d6f14e3", "c-v1.0.1", "d6f14e3", "检出", "same", "目标与当前相同"),
    ]
    for i, (repo, item, lvl, cur, rev, tgt, act, st, note) in enumerate(rows):
        ry = y + i * 38
        if i % 2 == 0:
            rrect(d, (x0, ry, x0 + sum(cw), ry + 38), r=0, fill="#FAFBFC")
        cxx = x0
        txt(d, (cxx + 10, ry + 19), repo, F["uib"], INK, anchor="lm"); cxx += cw[0]
        txt(d, (cxx + 10, ry + 19), item, F["ui"], INK2, anchor="lm"); cxx += cw[1]
        txt(d, (cxx + 10, ry + 19), lvl, F["sm"], INK2, anchor="lm"); cxx += cw[2]
        sha(d, (cxx + 10, ry + 19), cur, INK2, anchor="lm"); cxx += cw[3]
        txt(d, (cxx + 10, ry + 19), rev, F["mono"], AMBER, anchor="lm"); cxx += cw[4]
        sha(d, (cxx + 10, ry + 19), tgt, ACCENT, anchor="lm"); cxx += cw[5]
        txt(d, (cxx + 10, ry + 19), act, F["ui"], INK, anchor="lm"); cxx += cw[6]
        if st == "ok":
            chip(d, cxx + 8, ry + 9, "✓ 已解析", GREEN, GREEN_L)
        else:
            chip(d, cxx + 8, ry + 9, "○ 无变化", INK2, "#EDF0F4")
        cxx += cw[7]
        txt(d, (cxx + 10, ry + 19), note, F["sm"], INK3, anchor="lm")
    y += len(rows) * 38 + 14

    # failure example
    rrect(d, (x0, y, w - 34, y + 96), r=8, fill=RED_L, outline=RED)
    txt(d, (x0 + 16, y + 14), "若改成「统一指定 b-v1.2.0」，预览会变成这样 —— 并阻止执行：", F["smb"], RED)
    fy = y + 36
    for i, (obj, rev, tgt, st, note) in enumerate([
            ("parent-a / b", "b-v1.2.0", "c826146", "ok",   ""),
            ("parent-b / c", "b-v1.2.0", "—",       "fail", "child-c 中不存在该 tag")]):
        txt(d, (x0 + 20, fy + 10), obj, F["ui"], INK, anchor="lm")
        txt(d, (x0 + 140, fy + 10), rev, F["mono"], AMBER, anchor="lm")
        sha(d, (x0 + 260, fy + 10), tgt, ACCENT, anchor="lm")
        if st == "ok":
            chip(d, x0 + 380, fy, "✓ 已解析", GREEN, GREEN_L)
        else:
            chip(d, x0 + 380, fy, "✗ 无法解析", RED, "#FFFFFF")
        txt(d, (x0 + 490, fy + 10), note, F["sm"], RED, anchor="lm")
        fy += 26
    y += 112

    rrect(d, (x0, y, w - 34, y + 66), r=8, fill=PANEL, outline=BORDER2)
    txt(d, (x0 + 14, y + 12), "解析规则：", F["smb"], INK2)
    txt(d, (x0 + 14, y + 32),
        "tag / branch → 用 git ls-remote 在【该对象自己的远端】上解析（零副作用、不 clone）；"
        "直接填 SHA → 原样采用并标注“未校验”。",
        F["sm"], INK2)
    txt(d, (x0 + 14, y + 50),
        "只要有 1 项「无法解析」，「执行」按钮即被禁用 —— 避免半途失败。",
        F["sm"], RED)
    y += 82
    txt(d, (x0, y + 14), "✓ 以上均为预演结果，尚未对任何仓库做出修改", F["smb"], GREEN)
    btn(d, w - 34 - 330, y, "◀ 上一步", 96)
    btn(d, w - 34 - 224, y, "重新分析", 104)
    btn(d, w - 34 - 110, y, "执行 ▶", 110, primary=True)
    im.save(os.path.join(OUT, "09-step4-preview-specified.png"))
    return "09-step4-preview-specified.png"


if __name__ == "__main__":
    made = [page_step3_spec(), page_step4_spec()]

    from PIL import Image, ImageDraw
    _im = Image.new("RGB", (10, 10)); _d = ImageDraw.Draw(_im)
    def W(s, font): return _d.textlength(s, font=font)

    print("generated:")
    for m in made:
        print(f"  {m}  ({os.path.getsize(os.path.join(OUT, m))//1024} KB)")

    print("\n--- layout checks ---")
    tests = [
        ("08", "对象列", "parent-a （父自身）", "ui", 250),
        ("08", "版本框", "b-v1.2.0", "mono", 188),
        ("08", "统一指定警告", "同一个 rev 套到所有对象；你的 demo 里 child-b 用 b-v* 而 child-c 用 c-v*，", "sm", 1180 - 34 - 34 - 46),
        ("08", "统一指定警告2", "填 b-v1.2.0 会让 parent-b / c 解析失败并阻止执行。", "sm", 1180 - 34 - 34 - 46),
        ("08", "逐项说明", "也可直接在框里粘贴 SHA；父自身同样需要指定版本（与“更新含父本身”一致）。", "sm", 1180 - 34 - 34 - 46),
        ("08", "不检出说明", "不检出时同样可“到指定版本”——只需 ls-remote 解析，无需 clone", "sm", 1180 - 34 - (34 + 470) - 20),
        ("08", "标题", "批量操作 · 3/6 选择操作（目标 = 到指定版本）", "uib", 1180 - 32),
        ("09", "汇总条", "汇总： 2 个仓库  ·  5 个对象  ·  4 项将变更  ·  1 项无变化  ·  0 项解析失败", "uib", 1180 - 34 - 34 - 28),
        ("09", "表头仓库", "仓库", "smb", 122),
        ("09", "指定版本列", "b-v1.2.0", "mono", 132),
        ("09", "说明列", "目标与当前相同", "sm", 278),
        ("09", "失败说明", "child-c 中不存在该 tag", "sm", 1180 - 34 - (34 + 490) - 20),
        ("09", "解析规则行1", "tag / branch → 用 git ls-remote 在【该对象自己的远端】上解析（零副作用、不 clone）；直接填 SHA → 原样采用并标注“未校验”。", "sm", 1180 - 34 - 34 - 28),
    ]
    bad = 0
    for p, what, text, font, avail in tests:
        need = W(text, F[font])
        ok = need <= avail
        bad += 0 if ok else 1
        print(f"{p:<4}{what:<14}{round(need):>7}{avail:>7}  {'OK' if ok else '**OVERFLOW**'}")
    print("\nRESULT:", "ALL FIT" if not bad else f"{bad} OVERFLOW(S)")
