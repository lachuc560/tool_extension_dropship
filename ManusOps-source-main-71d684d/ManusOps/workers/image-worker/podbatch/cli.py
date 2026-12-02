"""podbatch — chạy lô link ảnh mockup áo POD trên Mac.

  podbatch run links.txt                       # làm hết danh sách rồi dừng
  podbatch run links.txt --watch               # chạy cả ngày: đọc lại danh sách mỗi 30 giây, làm link mới
  podbatch run links.txt --steps print         # chỉ tách hình in (nhanh, không cần FLUX)
  podbatch report                              # dựng lại report.html

Danh sách: mỗi dòng một link ảnh (http/https) hoặc đường dẫn tệp; thêm tên sau dấu Tab hoặc dấu phẩy nếu muốn; dòng "#" là ghi chú.
Link đã xong thì bỏ qua (chạy lại an toàn); link lỗi thử lại tối đa 2 lần.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import logging
import os
import re
import signal
import subprocess
import sys
import time
import traceback
from pathlib import Path
from urllib.parse import urlparse

import numpy as np
from PIL import Image

from . import __version__, report
from .extract import extract_print
from .fetch import USER_AGENT, FetchError, fetch
from .upscale import PRINT_SIZES, Upscaler, build_print_file, save_print_png

HOME = Path.home()
DEFAULT_OUT = HOME / "Desktop" / "POD-Batch"
DEFAULT_WEIGHTS = HOME / ".cache" / "podbatch" / "RealESRGAN_x4plus.pth"
DEFAULT_FLUX_PY = HOME / "AI-Tools" / "flux2" / ".venv" / "bin" / "python"
MAX_ATTEMPTS = 2

log = logging.getLogger("podbatch")
stopping = False


def read_list(path: Path) -> list[tuple[str, str | None]]:
    items, seen = [], set()
    for raw in path.read_text(encoding="utf-8-sig").splitlines():
        line = raw.strip()
        if not line or line.startswith("#"):
            continue
        # Tên đi sau dấu Tab, hoặc sau dấu phẩy cuối nếu phần sau không giống một phần của link (link có thể chứa dấu phẩy).
        source, name = line, None
        if "\t" in line:
            source, name = (p.strip() for p in line.split("\t", 1))
        elif "," in line:
            head, tail = line.rsplit(",", 1)
            if re.search(r"[^\W\d_]", tail) and not re.search(r"[/=?&.]", tail):
                source, name = head.strip(), tail.strip()
        name = name or None
        if source in seen:
            continue
        seen.add(source)
        items.append((source, name))
    return items


def folder_name(index: int, source: str, name: str | None) -> str:
    digest = hashlib.sha1(source.encode()).hexdigest()[:8]
    base = name or (Path(urlparse(source).path).stem if "://" in source else Path(source).stem) or "anh"
    slug = re.sub(r"[^A-Za-z0-9]+", "-", base).strip("-").lower()[:40] or "anh"
    return f"{index:04d}-{slug}-{digest}"


def find_folder(out: Path, source: str) -> Path | None:
    digest = hashlib.sha1(source.encode()).hexdigest()[:8]
    hits = sorted(out.glob(f"*-{digest}"))
    return hits[0] if hits else None


def save_info(folder: Path, info: dict) -> None:
    tmp = folder / "info.json.tmp"
    tmp.write_text(json.dumps(info, ensure_ascii=False, indent=2), encoding="utf-8")
    tmp.replace(folder / "info.json")


class Pipeline:
    def __init__(self, args: argparse.Namespace):
        self.args = args
        self.steps = set(args.steps.split(","))
        self._upscaler: Upscaler | None = None
        self._cutter = None
        self._flux = None

    @property
    def upscaler(self) -> Upscaler:
        if self._upscaler is None:
            if not self.args.weights.exists():
                raise RuntimeError(f"Thiếu trọng số Real-ESRGAN ở {self.args.weights} — chạy setup.sh")
            self._upscaler = Upscaler(self.args.weights)
        return self._upscaler

    @property
    def flux(self):
        if self._flux is None:
            from .redraw import FluxWorker

            if not self.args.flux_python.exists():
                raise RuntimeError(f"Không thấy Python của FLUX ở {self.args.flux_python}")
            self._flux = FluxWorker(self.args.flux_python, Path(__file__).with_name("flux_daemon.py"), self.args.flux_idle, log.info)
        return self._flux

    @property
    def cutter(self):
        if self._cutter is None:
            from .redraw import Cutter

            self._cutter = Cutter()
        return self._cutter

    def process(self, folder: Path, info: dict) -> None:
        a = self.args
        info["status"] = "running"
        info["attempts"] = info.get("attempts", 0) + 1
        info.pop("error", None)
        # Giữ cảnh báo của bước tách hình in nếu bước đó không làm lại; cảnh báo vẽ lại ("shirt_…") tính lại từ đầu.
        info["warnings"] = [w for w in info.get("warnings", []) if not w.startswith("shirt_")] if info.get("print") else []
        save_info(folder, info)
        t0 = time.time()

        src = folder / "source.png"
        if not src.exists():
            fetch(info["source"], folder / "source", user_agent=a.user_agent)
        rgb = np.array(Image.open(src).convert("RGB"))

        if "print" in self.steps and not (info.get("print") and (folder / "print.png").exists()):
            t = time.time()
            res = extract_print(rgb, threshold=a.threshold)
            info["warnings"] += res.warnings
            art = res.image
            raw_width = res.bbox[2]
            if raw_width < a.skip_upscale_above:
                art = self.upscaler.upscale(art)
            art.save(folder / "print.png")
            pinfo = {"bbox": res.bbox, "fabric_rgb": res.fabric_rgb, "source_width_px": raw_width, "upscaled": art.size, "coverage": round(res.coverage, 3)}
            if not a.no_print_file:
                canvas, meta = build_print_file(art, raw_width, a.print_size)
                name = f"print_{a.print_size}.png"
                save_print_png(canvas, folder / name)
                pinfo.update(meta, file=name)
                if meta["grade"] != "Đủ in":
                    info["warnings"].append(f"{meta['grade']}: {meta['effective_ppi']} ppi thật (cần ≥ 200)")
            pinfo["seconds"] = round(time.time() - t, 1)
            info["print"] = pinfo
            save_info(folder, info)
            log.info("  hình in %s px → %s, %s", raw_width, art.size, pinfo.get("grade", ""))

        if "redraw" in self.steps and not info.get("redraw"):
            from .redraw import PROMPT_VERSION, build_prompt, check_cutout

            t = time.time()
            seeds = [a.seed + k for k in range(a.variants)]
            raws, flux_seconds = self.flux.run(src, folder, seeds, build_prompt(a.garment, a.color))
            files, problems = [], []
            for raw in raws:
                cut = self.cutter.cut(Image.open(raw))
                name = raw.name.replace("redraw_", "shirt_")
                cut.save(folder / name)
                problem = check_cutout(cut)
                if problem:
                    problems.append(f"{name}: {problem}")
                files.append(name)
            info["warnings"] += problems
            info["redraw"] = {"files": files, "raw": [r.name for r in raws], "seeds": seeds, "prompt_version": PROMPT_VERSION,
                              "garment": a.garment, "color": a.color, "flux_seconds": flux_seconds, "seconds": round(time.time() - t, 1)}
            log.info("  vẽ lại %d phương án, %.0f s", len(files), flux_seconds)

        info["status"] = "done"
        info["seconds"] = round(time.time() - t0, 1)
        info["finished_at"] = time.strftime("%Y-%m-%d %H:%M:%S")
        save_info(folder, info)

    def close(self) -> None:
        if self._flux:
            self._flux.stop()


def run_round(pipe: Pipeline, out: Path, items: list[tuple[str, str | None]]) -> int:
    worked = 0
    for index, (source, name) in enumerate(items, 1):
        if stopping:
            break
        folder = find_folder(out, source)
        if folder is None:
            folder = out / folder_name(index, source, name)
            folder.mkdir(parents=True)
            info = {"index": index, "folder": folder.name, "source": source, "name": name, "status": "queued", "attempts": 0,
                    "steps": sorted(pipe.steps), "version": __version__}
            save_info(folder, info)
        info = json.loads((folder / "info.json").read_text(encoding="utf-8"))
        need = set(pipe.steps) - {k for k in ("print", "redraw") if k in info}
        if info["status"] == "done" and not need:
            continue
        if info["status"] == "failed" and info.get("attempts", 0) >= MAX_ATTEMPTS and not pipe.args.retry_failed:
            continue
        if pipe.args.retry_failed and info["status"] == "failed":
            info["attempts"] = 0
        log.info("#%d %s", index, source[:120])
        try:
            pipe.process(folder, info)
            worked += 1
        except FetchError as exc:
            info.update(status="failed", error=str(exc))
            if not exc.retryable:
                info["attempts"] = MAX_ATTEMPTS  # link hỏng / bị chặn: không thử lại
            save_info(folder, info)
            log.warning("  bỏ qua: %s", exc)
        except Exception as exc:
            info.update(status="failed", error=f"{exc.__class__.__name__}: {exc}")
            save_info(folder, info)
            log.error("  lỗi: %s", exc)
            log.debug(traceback.format_exc())
        report.write(out, report.load_infos(out))
    return worked


def cmd_run(args: argparse.Namespace) -> int:
    global stopping
    out: Path = args.out
    out.mkdir(parents=True, exist_ok=True)
    lock = out / ".lock"
    if lock.exists():
        try:
            os.kill(int(lock.read_text()), 0)
            log.error("Đang có podbatch khác chạy với thư mục %s (pid %s)", out, lock.read_text())
            return 1
        except (ProcessLookupError, ValueError):
            pass
    lock.write_text(str(os.getpid()))

    def on_signal(*_):
        global stopping
        stopping = True
        log.info("Đang dừng sau ảnh hiện tại…")

    signal.signal(signal.SIGINT, on_signal)
    signal.signal(signal.SIGTERM, on_signal)
    # Giữ Mac không ngủ khi đang chạy (màn hình vẫn tắt được).
    caffeinate = subprocess.Popen(["caffeinate", "-i", "-w", str(os.getpid())]) if sys.platform == "darwin" else None

    pipe = Pipeline(args)
    try:
        while True:
            items = read_list(args.list)
            worked = run_round(pipe, out, items)
            if worked:
                infos = report.load_infos(out)
                log.info("Lượt xong: %d xong · %d lỗi · %d tổng — %s", sum(i["status"] == "done" for i in infos),
                         sum(i["status"] == "failed" for i in infos), len(infos), out / "report.html")
            if not args.watch or stopping:
                break
            if pipe._flux:
                pipe._flux.maybe_stop()
            for _ in range(args.interval):
                if stopping:
                    break
                time.sleep(1)
    finally:
        pipe.close()
        if caffeinate:
            caffeinate.terminate()
        lock.unlink(missing_ok=True)
    return 0


def cmd_report(args: argparse.Namespace) -> int:
    report.write(args.out, report.load_infos(args.out))
    print(args.out / "report.html")
    return 0


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(prog="podbatch", description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run", help="chạy danh sách link")
    r.add_argument("list", type=Path, help="tệp danh sách link (.txt / .csv)")
    r.add_argument("--out", type=Path, default=DEFAULT_OUT, help=f"thư mục kết quả (mặc định {DEFAULT_OUT})")
    r.add_argument("--steps", default="print,redraw", help="print, redraw hoặc print,redraw")
    r.add_argument("--watch", action="store_true", help="chạy liên tục, đọc lại danh sách mỗi --interval giây")
    r.add_argument("--interval", type=int, default=30)
    r.add_argument("--threshold", type=float, default=22.0, help="độ khác màu so với vải để coi là hình in (10–45)")
    r.add_argument("--print-size", default="4500x5400", choices=sorted(PRINT_SIZES))
    r.add_argument("--no-print-file", action="store_true", help="không dựng file in 300 ppi")
    r.add_argument("--skip-upscale-above", type=int, default=2400, help="hình in gốc rộng hơn số px này thì không phóng to")
    r.add_argument("--variants", type=int, default=2, help="số phương án áo vẽ lại (1–4)")
    r.add_argument("--seed", type=int, default=7)
    r.add_argument("--garment", default="tshirt", choices=["tshirt", "hoodie", "sweatshirt", "tank"])
    r.add_argument("--color", default=None, help='màu áo khi vẽ lại, ví dụ "heather grey"; bỏ trống = theo ảnh')
    r.add_argument("--retry-failed", action="store_true", help="thử lại cả link đã lỗi đủ số lần")
    r.add_argument("--user-agent", default=USER_AGENT, help="đổi khi trang ảnh chặn công cụ (mặc định khai tên podbatch)")
    r.add_argument("--weights", type=Path, default=DEFAULT_WEIGHTS)
    r.add_argument("--flux-python", type=Path, default=DEFAULT_FLUX_PY)
    r.add_argument("--flux-idle", type=int, default=600, help="tắt FLUX sau số giây rảnh này (trả bộ nhớ)")
    r.add_argument("-v", "--verbose", action="store_true")
    r.set_defaults(func=cmd_run)
    p = sub.add_parser("report", help="dựng lại report.html")
    p.add_argument("--out", type=Path, default=DEFAULT_OUT)
    p.add_argument("-v", "--verbose", action="store_true")
    p.set_defaults(func=cmd_report)
    args = ap.parse_args(argv)

    if getattr(args, "variants", 1) not in range(1, 5):
        ap.error("--variants phải từ 1 đến 4")
    if hasattr(args, "steps") and not set(args.steps.split(",")) <= {"print", "redraw"}:
        ap.error("--steps chỉ nhận print, redraw")
    args.out.mkdir(parents=True, exist_ok=True)
    logging.basicConfig(level=logging.DEBUG if args.verbose else logging.INFO, format="%(asctime)s %(message)s", datefmt="%H:%M:%S",
                        handlers=[logging.StreamHandler(), logging.FileHandler(args.out / "podbatch.log", encoding="utf-8")])
    logging.getLogger("httpx").setLevel(logging.WARNING)
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main())
