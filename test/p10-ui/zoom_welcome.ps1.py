"""Zoom into the top row of the rendered repository-management page, so the new
batch-operation button next to the search box is easy to see."""
import os
from PIL import Image

d = r"E:\ai_test\SourceGit-submodule\docs\screenshots"
src = os.path.join(d, "03-welcome-tree.png")
out = os.path.join(d, "05-welcome-search-row-zoom.png")

im = Image.open(src).convert("RGB")
w, h = im.size

# The page is a 1* / 2* / 1* column layout with an 8px margin, so the search row
# lives in the middle column. Crop generously around it and scale up.
left, right = int(w * 0.22), int(w * 0.80)
top, bottom = 0, int(h * 0.20)
crop = im.crop((left, top, right, bottom))

scale = 2.5
zoom = crop.resize((int(crop.width * scale), int(crop.height * scale)), Image.LANCZOS)
zoom.save(out)

print(f"source : {os.path.basename(src)}  {w}x{h}")
print(f"crop   : ({left},{top})-({right},{bottom})  {crop.width}x{crop.height}")
print(f"out    : {os.path.basename(out)}  {zoom.width}x{zoom.height}  {os.path.getsize(out)//1024} KB")
