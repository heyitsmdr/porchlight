"""Renders the brand SVGs in this folder to PNGs (and favicon.ico) in export/.

    python art/brand/render.py

Uses headless Edge or Chrome to draw each SVG straight at its target size, so
small icons stay crisp. Set BROWSER to point at another Chromium browser.
"""
import base64
import os
import re
import shutil
import struct
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
OUT = HERE / "export"

# (source SVG, width, height, output file)
JOBS = [(("icon-small.svg" if s <= 48 else "icon.svg"), s, s, f"icon-{s}.png")
        for s in (16, 24, 32, 48, 64, 128, 184, 256, 512, 1024)]
JOBS += [
    ("logo.svg", 1280, 360, "logo.png"),
    ("logo.svg", 2560, 720, "logo@2x.png"),
    ("banner.svg", 920, 430, "banner.png"),
    ("banner.svg", 1840, 860, "banner@2x.png"),
]
ICO_SIZES = (16, 24, 32, 48, 256)

BROWSERS = [
    os.environ.get("BROWSER", ""),
    r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Google\Chrome\Application\chrome.exe",
]


def find_browser():
    for b in BROWSERS:
        if b and Path(b).exists():
            return b
    for name in ("msedge", "chrome", "chromium", "google-chrome"):
        if shutil.which(name):
            return shutil.which(name)
    sys.exit("No Edge or Chrome found. Set BROWSER to a Chromium browser.")


def page():
    sources = {name: base64.b64encode((HERE / name).read_bytes()).decode()
               for name in {j[0] for j in JOBS}}
    jobs = ",".join(f'["{s}",{w},{h},"{o}"]' for s, w, h, o in JOBS)
    src = ",".join(f'"{k}":"data:image/svg+xml;base64,{v}"' for k, v in sources.items())
    return f"""<!DOCTYPE html><html><body><script>
const src = {{{src}}};
const jobs = [{jobs}];
(async () => {{
  for (const [name, w, h, out] of jobs) {{
    const img = new Image(w, h);
    img.src = src[name];
    await img.decode();
    const c = document.createElement("canvas");
    c.width = w; c.height = h;
    c.getContext("2d").drawImage(img, 0, 0, w, h);
    const pre = document.createElement("pre");
    pre.textContent = "PNG " + out + " " + c.toDataURL("image/png");
    document.body.appendChild(pre);
  }}
  const done = document.createElement("pre");
  done.textContent = "DONE";
  document.body.appendChild(done);
}})();
</script></body></html>"""


def write_ico(path, pngs):
    """An .ico whose entries are PNGs, which Windows Vista and later read."""
    header = struct.pack("<HHH", 0, 1, len(pngs))
    offset = 6 + 16 * len(pngs)
    entries, data = b"", b""
    for size, png in pngs:
        dim = 0 if size >= 256 else size
        entries += struct.pack("<BBBBHHII", dim, dim, 0, 0, 1, 32, len(png), offset + len(data))
        data += png
    path.write_bytes(header + entries + data)


def main():
    OUT.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp:
        html = Path(tmp) / "render.html"
        html.write_text(page(), encoding="utf-8")
        result = subprocess.run(
            [find_browser(), "--headless", "--disable-gpu", "--no-first-run",
             f"--user-data-dir={Path(tmp) / 'profile'}", "--virtual-time-budget=20000",
             "--dump-dom", html.as_uri()],
            capture_output=True, text=True, timeout=120)
    dom = result.stdout
    if "DONE" not in dom:
        sys.exit("Rendering did not finish:\n" + result.stderr[-2000:])
    pngs = {}
    for out, data in re.findall(r"PNG (\S+) data:image/png;base64,([A-Za-z0-9+/=]+)", dom):
        pngs[out] = base64.b64decode(data)
        (OUT / out).write_bytes(pngs[out])
        print("wrote", out)
    write_ico(OUT / "favicon.ico", [(s, pngs[f"icon-{s}.png"]) for s in ICO_SIZES])
    print("wrote favicon.ico")


if __name__ == "__main__":
    main()
