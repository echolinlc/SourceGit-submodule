"""Sanity-check the captured screenshots: size, dimensions, and that they are not blank."""
import os, glob
from PIL import Image

d = r"E:\ai_test\SourceGit-submodule\docs\screenshots"
for p in sorted(glob.glob(os.path.join(d, "*.png"))):
    im = Image.open(p).convert("RGB")
    w, h = im.size
    colors = im.getcolors(maxcolors=1 << 24)
    ncolors = len(colors) if colors else -1
    # fraction of pixels that are not the dominant colour -> "ink coverage"
    dominant = max(colors, key=lambda c: c[0])[1] if colors else (255, 255, 255)
    total = w * h
    nonbg = sum(cnt for cnt, col in colors if col != dominant) if colors else 0
    print(f"{os.path.basename(p):34} {w:>4}x{h:<4} {os.path.getsize(p)//1024:>4} KB  "
          f"colors={ncolors:<6} ink={nonbg/total*100:.2f}%  dominant={dominant}")
