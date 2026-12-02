"""Phóng to hình in bằng Real-ESRGAN (spandrel, chạy GPU Apple qua MPS) và dựng file in kèm độ phân giải thật."""

from __future__ import annotations

import hashlib
from pathlib import Path

import numpy as np
from PIL import Image, ImageCms

WEIGHTS = {
    "RealESRGAN_x4plus.pth": (
        "https://github.com/xinntao/Real-ESRGAN/releases/download/v0.1.0/RealESRGAN_x4plus.pth",
        "4fa0d38905f75ac06eb49a7951b426670021be3018265fd191d2125df9d682f1",
    ),
}

PRINT_SIZES = {"4500x5400": (4500, 5400), "3600x4800": (3600, 4800), "2400x2400": (2400, 2400)}
PRINT_DPI = 300
FILL = 0.93  # hình in chiếm tối đa 93% bề ngang / 94% bề dọc canvas


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


class Upscaler:
    def __init__(self, weights: Path):
        import torch
        from spandrel import ModelLoader

        name = weights.name
        if name in WEIGHTS and sha256(weights) != WEIGHTS[name][1]:
            raise RuntimeError(f"Trọng số {name} sai SHA-256 — chạy lại setup.sh")
        self.torch = torch
        self.device = "mps" if torch.backends.mps.is_available() else "cpu"
        self.model = ModelLoader(device=self.device).load_from_file(str(weights)).eval()
        self.scale = self.model.scale

    def _run(self, rgb: np.ndarray, tile: int = 384, overlap: int = 16) -> np.ndarray:
        torch, s = self.torch, self.scale
        h, w = rgb.shape[:2]
        out = np.zeros((h * s, w * s, 3), np.float32)
        weight = np.zeros((h * s, w * s, 1), np.float32)
        step = tile - overlap * 2
        for y in range(0, h, step):
            for x in range(0, w, step):
                y0, x0 = max(0, y - overlap), max(0, x - overlap)
                y1, x1 = min(h, y + step + overlap), min(w, x + step + overlap)
                t = torch.from_numpy(rgb[y0:y1, x0:x1].astype(np.float32) / 255).permute(2, 0, 1)[None].to(self.device)
                with torch.no_grad():
                    r = self.model(t).clamp(0, 1)[0].permute(1, 2, 0).cpu().numpy()
                out[y0 * s: y1 * s, x0 * s: x1 * s] += r
                weight[y0 * s: y1 * s, x0 * s: x1 * s] += 1
        return (out / np.maximum(weight, 1) * 255).round().astype(np.uint8)

    def upscale(self, image: Image.Image) -> Image.Image:
        """RGBA → RGBA phóng x4: RGB qua mô hình, alpha phóng Lanczos. Điểm trong suốt được tô bằng màu hình in lân cận trước khi phóng
        để mép không loang màu rác / màu vải."""
        import cv2

        rgba = np.array(image.convert("RGBA"))
        rgb = np.ascontiguousarray(rgba[..., :3])
        hole = (rgba[..., 3] < 8).astype(np.uint8)
        if hole.any() and not hole.all():
            rgb = cv2.inpaint(rgb, hole, 3, cv2.INPAINT_TELEA)
        up = self._run(rgb)
        alpha = Image.fromarray(rgba[..., 3]).resize((up.shape[1], up.shape[0]), Image.LANCZOS)
        return Image.fromarray(np.dstack([up, np.array(alpha)]), "RGBA")


def build_print_file(art: Image.Image, source_width_px: int, size: str = "4500x5400") -> tuple[Image.Image, dict]:
    """Đặt hình in vào canvas in (PNG trong, 300 ppi). Trả ảnh + thông tin ppi thật = bề ngang hình in gốc ÷ bề ngang in (inch)."""
    cw, ch = PRINT_SIZES[size]
    scale = min(cw * FILL / art.width, ch * (FILL + 0.01) / art.height)
    tw, th = max(1, round(art.width * scale)), max(1, round(art.height * scale))
    placed = art.resize((tw, th), Image.LANCZOS)
    canvas = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
    canvas.alpha_composite(placed, ((cw - tw) // 2, (ch - th) // 2))
    inches = tw / PRINT_DPI
    ppi = source_width_px / inches
    grade = "Đủ in" if ppi >= 200 else "In tạm được" if ppi >= 120 else "Chỉ dùng thử mockup"
    return canvas, {"size": size, "print_width_in": round(inches, 2), "print_height_in": round(th / PRINT_DPI, 2),
                    "effective_ppi": round(ppi), "grade": grade}


def save_print_png(image: Image.Image, path: Path) -> None:
    icc = ImageCms.ImageCmsProfile(ImageCms.createProfile("sRGB")).tobytes()
    image.save(path, dpi=(PRINT_DPI, PRINT_DPI), icc_profile=icc, optimize=False, compress_level=6)
