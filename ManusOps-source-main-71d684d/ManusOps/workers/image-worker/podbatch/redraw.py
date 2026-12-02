"""Vẽ lại áo trải phẳng nền trắng bằng FLUX.2 klein (ảnh mockup làm tham chiếu), rồi tách nền bằng BiRefNet."""

from __future__ import annotations

import json
import subprocess
import time
from pathlib import Path

import numpy as np
from PIL import Image

PROMPT_VERSION = "v1"
PROMPT = (
    "Clean e-commerce product photo of exactly one {color}{garment}, laid flat and perfectly symmetrical, front view, "
    "on a pure white background, soft even studio lighting. No person, no model, no jacket, no hanger, no props. "
    "The {garment} front has exactly the same printed graphic as the garment in the reference image, centered on the chest, "
    "same text, same colors, same layout."
)
GARMENTS = {"tshirt": "short-sleeve crew-neck t-shirt", "hoodie": "pullover hoodie", "sweatshirt": "crew-neck sweatshirt", "tank": "tank top"}


def build_prompt(garment: str = "tshirt", color: str | None = None) -> str:
    return PROMPT.format(color=f"{color} " if color else "", garment=GARMENTS.get(garment, garment))


class FluxWorker:
    """Giữ một tiến trình FLUX sống giữa các ảnh; tự tắt khi rảnh quá idle_seconds để trả bộ nhớ."""

    def __init__(self, python: Path, daemon: Path, idle_seconds: int = 600, log=print):
        self.python, self.daemon, self.idle_seconds, self.log = python, daemon, idle_seconds, log
        self.proc: subprocess.Popen | None = None
        self.last_used = 0.0

    def _read(self) -> dict:
        assert self.proc and self.proc.stdout
        while True:
            line = self.proc.stdout.readline()
            if not line:
                raise RuntimeError("Tiến trình FLUX đã dừng — xem log")
            line = line.strip()
            if line.startswith("{"):
                try:
                    return json.loads(line)
                except json.JSONDecodeError:
                    continue

    def _start(self) -> None:
        self.log("Đang nạp FLUX.2 klein (~30 giây)…")
        self.proc = subprocess.Popen([str(self.python), "-I", str(self.daemon)], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                     stderr=subprocess.DEVNULL, text=True, bufsize=1)
        if not self._read().get("ready"):
            raise RuntimeError("FLUX không khởi động được")

    def run(self, ref: Path, out_dir: Path, seeds: list[int], prompt: str) -> tuple[list[Path], float]:
        if self.proc is None or self.proc.poll() is not None:
            self._start()
        assert self.proc and self.proc.stdin
        self.proc.stdin.write(json.dumps({"ref": str(ref), "prompt": prompt, "seeds": seeds, "out_dir": str(out_dir)}) + "\n")
        self.proc.stdin.flush()
        result = self._read()
        self.last_used = time.time()
        if not result.get("ok"):
            raise RuntimeError(result.get("error", "FLUX lỗi"))
        return [Path(p) for p in result["files"]], float(result["seconds"])

    def maybe_stop(self) -> None:
        if self.proc and self.proc.poll() is None and time.time() - self.last_used > self.idle_seconds:
            self.stop()
            self.log("Đã tắt FLUX vì rảnh lâu (trả bộ nhớ)")

    def stop(self) -> None:
        if self.proc and self.proc.poll() is None:
            self.proc.stdin.close()  # type: ignore[union-attr]
            try:
                self.proc.wait(timeout=20)
            except subprocess.TimeoutExpired:
                self.proc.kill()
        self.proc = None


class Cutter:
    def __init__(self, model: str = "birefnet-general"):
        from rembg import new_session

        self.session = new_session(model)

    def cut(self, image: Image.Image) -> Image.Image:
        from rembg import remove

        return remove(image, session=self.session)


def check_cutout(image: Image.Image) -> str | None:
    """Kiểm sơ bộ ảnh áo đã tách nền: áo phải chiếm 25–92% khung. Trả lý do lỗi hoặc None."""
    alpha = np.array(image.getchannel("A")) > 127
    share = alpha.mean()
    if share < 0.25:
        return f"Áo quá nhỏ hoặc mất ({share:.0%} khung)"
    if share > 0.92:
        return f"Không tách được nền ({share:.0%} khung)"
    return None
