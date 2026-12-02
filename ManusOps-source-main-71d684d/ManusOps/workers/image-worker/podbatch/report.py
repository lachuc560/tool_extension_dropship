"""Bảng tổng hợp sau mỗi lượt: report.csv + report.html (ảnh thu nhỏ, mở bằng trình duyệt, không cần mạng)."""

from __future__ import annotations

import csv
import html
import json
from pathlib import Path

from PIL import Image

THUMB = 360


def thumb(src: Path, dest: Path) -> str:
    if not dest.exists() or dest.stat().st_mtime < src.stat().st_mtime:
        with Image.open(src) as im:
            im = im.convert("RGBA")
            im.thumbnail((THUMB, THUMB))
            bg = Image.new("RGBA", im.size, (236, 236, 236, 255))
            bg.alpha_composite(im)
            bg.convert("RGB").save(dest, quality=82)
    return dest.name


def write(out: Path, items: list[dict]) -> None:
    thumbs = out / "_thumbs"
    thumbs.mkdir(exist_ok=True)
    rows = []
    for info in items:
        folder = out / info["folder"]
        row = {
            "stt": info["index"], "thu_muc": info["folder"], "nguon": info["source"], "trang_thai": info["status"],
            "ppi_that": info.get("print", {}).get("effective_ppi", ""), "danh_gia_in": info.get("print", {}).get("grade", ""),
            "file_in": info.get("print", {}).get("file", ""), "ao_ve_lai": " ".join(info.get("redraw", {}).get("files", [])),
            "canh_bao": " | ".join(info.get("warnings", [])), "loi": info.get("error", ""),
        }
        rows.append(row)
        info["_thumbs"] = []
        for name in ["source.png", "print.png", *info.get("redraw", {}).get("files", [])]:
            path = folder / name
            if path.exists():
                info["_thumbs"].append((name, thumb(path, thumbs / f"{info['folder']}__{Path(name).stem}.jpg")))

    with (out / "report.csv").open("w", newline="", encoding="utf-8-sig") as f:
        writer = csv.DictWriter(f, fieldnames=list(rows[0].keys()) if rows else ["stt"])
        writer.writeheader()
        writer.writerows(rows)

    cards = []
    for info in items:
        p = info.get("print", {})
        badge = {"Đủ in": "ok", "In tạm được": "mid"}.get(p.get("grade", ""), "low")
        imgs = "".join(
            f'<figure><a href="{html.escape(info["folder"])}/{html.escape(name)}"><img loading="lazy" src="_thumbs/{html.escape(t)}"></a>'
            f"<figcaption>{html.escape(name)}</figcaption></figure>" for name, t in info["_thumbs"])
        notes = "".join(f"<li>{html.escape(w)}</li>" for w in info.get("warnings", []))
        err = f'<p class="err">{html.escape(info.get("error", ""))}</p>' if info.get("error") else ""
        grade = f'<span class="b {badge}">{html.escape(p["grade"])} · {p["effective_ppi"]} ppi thật</span>' if p.get("grade") else ""
        cards.append(
            f'<section><h2>#{info["index"]} <a href="{html.escape(info["folder"])}/">{html.escape(info["folder"])}</a> '
            f'<span class="s {html.escape(info["status"])}">{html.escape(info["status"])}</span> {grade}</h2>'
            f'<p class="src">{html.escape(info["source"])}</p>{err}<div class="row">{imgs}</div><ul>{notes}</ul></section>')

    done = sum(1 for i in items if i["status"] == "done")
    failed = sum(1 for i in items if i["status"] == "failed")
    page = f"""<!doctype html><html lang="vi"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>POD Batch</title><style>
:root{{--bg:#fafafa;--fg:#1d1d1f;--mut:#6e6e73;--card:#fff;--line:#e5e5ea}}
@media (prefers-color-scheme:dark){{:root{{--bg:#111;--fg:#f2f2f7;--mut:#a1a1a6;--card:#1c1c1e;--line:#333}}}}
body{{margin:0;padding:16px;background:var(--bg);color:var(--fg);font:14px -apple-system,system-ui,sans-serif}}
h1{{font-size:20px}} section{{background:var(--card);border:1px solid var(--line);border-radius:10px;padding:12px;margin:12px 0}}
h2{{font-size:15px;margin:0 0 4px}} a{{color:inherit}} .src{{color:var(--mut);word-break:break-all;margin:0 0 8px}}
.row{{display:flex;gap:10px;overflow-x:auto}} figure{{margin:0}} img{{width:180px;height:180px;object-fit:contain;border-radius:6px;background:#ececec}}
figcaption{{font-size:12px;color:var(--mut)}} .b,.s{{font-size:12px;padding:2px 8px;border-radius:99px;margin-left:6px}}
.ok{{background:#d1f2d9;color:#0a5c1f}} .mid{{background:#fff1c2;color:#7a5600}} .low{{background:#ffd9d6;color:#8a1c12}}
.done{{background:#d1f2d9;color:#0a5c1f}} .failed{{background:#ffd9d6;color:#8a1c12}} .running,.queued{{background:#e3e8ff;color:#1f3a9e}}
.err{{color:#c0392b}}</style></head><body>
<h1>POD Batch — {len(items)} link · {done} xong · {failed} lỗi</h1>
<p>Ảnh "redraw"/"shirt" là ảnh AI vẽ lại — kiểm chữ và hình in trước khi dùng. "ppi thật" là chi tiết thật có trong ảnh gốc, không phải con số ghi trong file.</p>
{''.join(cards)}</body></html>"""
    (out / "report.html").write_text(page, encoding="utf-8")


def load_infos(out: Path) -> list[dict]:
    items = []
    for path in sorted(out.glob("*/info.json")):
        try:
            items.append(json.loads(path.read_text(encoding="utf-8")))
        except (OSError, json.JSONDecodeError):
            continue
    return sorted(items, key=lambda i: i.get("index", 0))
