"""Tách hình in khỏi ảnh mockup áo bằng màu vải (không cần AI).

Cách làm: tìm màu vải (cụm màu bám mép vùng giữa ảnh nhiều nhất), lấy các điểm khác màu vải, chọn mảng được vải bao quanh
(hình in nằm trên áo; áo khoác / tóc / tường chỉ chạm áo một phía), rồi tính alpha mềm và trộn ngược màu vải ở mép.
Hạn chế: phần hình in trùng màu vải sẽ thành trong suốt (đúng với file in nhưng không đoán được ý người thiết kế).
"""

from __future__ import annotations

from dataclasses import dataclass, field

import cv2
import numpy as np
from PIL import Image


@dataclass
class ExtractResult:
    image: Image.Image  # RGBA, đã cắt sát hình in
    fabric_rgb: tuple[int, int, int]
    bbox: tuple[int, int, int, int]  # x, y, w, h trong ảnh gốc
    coverage: float  # tỉ lệ điểm đục trong khung bao
    warnings: list[str] = field(default_factory=list)


def _lab(rgb: np.ndarray) -> np.ndarray:
    return cv2.cvtColor(rgb, cv2.COLOR_RGB2LAB).astype(np.float32) * np.array([100 / 255, 1, 1], np.float32) - np.array([0, 128, 128], np.float32)


def find_fabric(rgb: np.ndarray, point: tuple[int, int] | None = None) -> np.ndarray:
    """Màu vải (Lab). point = (x, y) người chỉ trên vải thì lấy trung vị quanh điểm đó."""
    lab = _lab(rgb)
    h, w = lab.shape[:2]
    if point:
        x, y = point
        r = max(4, min(w, h) // 60)
        patch = lab[max(0, y - r): y + r, max(0, x - r): x + r].reshape(-1, 3)
        return np.median(patch, axis=0)

    x0, x1, y0, y1 = int(w * 0.12), int(w * 0.88), int(h * 0.08), int(h * 0.92)
    region = lab[y0:y1, x0:x1]
    small = cv2.resize(region, (160, int(160 * region.shape[0] / region.shape[1])), interpolation=cv2.INTER_AREA)
    samples = small.reshape(-1, 3).astype(np.float32)
    k = 6
    criteria = (cv2.TERM_CRITERIA_EPS + cv2.TERM_CRITERIA_MAX_ITER, 30, 0.5)
    _, labels, centers = cv2.kmeans(samples, k, None, criteria, 3, cv2.KMEANS_PP_CENTERS, )
    labels = labels.reshape(small.shape[:2])
    sh, sw = labels.shape
    band = np.zeros_like(labels, bool)
    b = max(2, sw // 12)
    band[:b, :] = band[-b:, :] = band[:, :b] = band[:, -b:] = True
    # Vải: bám mép vùng giữa nhiều nhất và chiếm phần lớn diện tích; hình in nằm giữa, ít chạm mép.
    scores = [(np.sum(band & (labels == i)) / band.sum()) * 0.6 + (np.mean(labels == i)) * 0.4 for i in range(k)]
    best = int(np.argmax(scores))
    return np.median(samples[labels.reshape(-1) == best], axis=0)


def _surround_ratio(component: np.ndarray, fabric: np.ndarray, ring: int) -> float:
    kernel = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (ring * 2 + 1, ring * 2 + 1))
    outer = cv2.dilate(component, kernel) & ~component.astype(bool)
    total = outer.sum()
    return float((outer & fabric).sum() / total) if total else 0.0


def extract_print(rgb: np.ndarray, threshold: float = 22.0, point: tuple[int, int] | None = None,
                  box: tuple[int, int, int, int] | None = None) -> ExtractResult:
    """rgb: ảnh HxWx3 uint8. threshold: độ khác màu (Delta E) so với vải để coi là hình in. box: giới hạn vùng tìm (x, y, w, h)."""
    h, w = rgb.shape[:2]
    lab = _lab(rgb)
    fabric_lab = find_fabric(rgb, point)
    dist = np.linalg.norm(lab - fabric_lab, axis=2)
    # Nếp nhăn / bóng: vải sáng tối khác nhau theo vùng. Ước lượng độ sáng vải tại mỗi điểm từ vải xung quanh (bỏ qua hình in)
    # rồi trừ đi, để vệt nhăn không bị coi là hình in.
    chroma_ok = np.linalg.norm(lab[..., 1:] - fabric_lab[1:], axis=2) < threshold * 0.8
    fabric0 = (chroma_ok & (np.abs(lab[..., 0] - fabric_lab[0]) < 30)).astype(np.float32)
    sigma = max(4.0, min(w, h) * 0.02)
    num = cv2.GaussianBlur(lab[..., 0] * fabric0, (0, 0), sigma)
    den = cv2.GaussianBlur(fabric0, (0, 0), sigma)
    local_l = np.where(den > 0.05, num / np.maximum(den, 1e-6), fabric_lab[0])
    shading = np.clip(local_l - fabric_lab[0], -30, 30)
    flat = lab.copy()
    flat[..., 0] -= shading
    dist = np.linalg.norm(flat - fabric_lab, axis=2)
    fabric = dist < threshold * 0.6

    limit = np.zeros((h, w), bool)
    if box:
        bx, by, bw, bh = box
        limit[max(0, by): by + bh, max(0, bx): bx + bw] = True
    else:
        limit[int(h * 0.05): int(h * 0.97), int(w * 0.08): int(w * 0.92)] = True

    cand = ((dist > threshold) & limit).astype(np.uint8)
    close = max(3, int(round(min(w, h) * 0.012)) | 1)
    cand = cv2.morphologyEx(cand, cv2.MORPH_CLOSE, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (close, close)))
    n, cc, stats, cent = cv2.connectedComponentsWithStats(cand, 8)
    if n <= 1:
        raise ValueError("Không thấy hình in khác màu vải — thử giảm ngưỡng hoặc chỉ điểm vải")

    ring = max(4, min(w, h) // 80)
    main_area = h * w * 0.004   # mảng chính phải đủ lớn
    part_area = h * w * 0.0002  # mảng phụ (chữ rời, nét mảnh) nhỏ hơn vẫn gom
    ys_, xs_ = np.nonzero(limit)
    lx0, ly0, lx1, ly1 = xs_.min(), ys_.min(), xs_.max(), ys_.max()
    picks = []
    for i in range(1, n):
        area = stats[i, cv2.CC_STAT_AREA]
        if area < part_area:
            continue
        sx, sy, sw, sh = stats[i, :4]
        comp = (cc[sy: sy + sh, sx: sx + sw] == i).astype(np.uint8)
        pad = ring + 1
        comp = cv2.copyMakeBorder(comp, pad, pad, pad, pad, cv2.BORDER_CONSTANT, value=0)
        fab = np.pad(fabric, pad, constant_values=False)[sy: sy + sh + 2 * pad, sx: sx + sw + 2 * pad]
        ratio = _surround_ratio(comp, fab, ring)
        if ratio < 0.55:
            continue
        cx, cy = cent[i]
        centered = 1 - min(1.0, abs(cx - w / 2) / (w / 2) + abs(cy - h * 0.45) / (h / 2))
        # Tay, tóc, áo khoác thường chạm mép vùng tìm; hình in nằm gọn trên áo → chỉ trừ điểm xếp hạng.
        touches = sx <= lx0 + 1 or sy <= ly0 + 1 or sx + sw >= lx1 or sy + sh >= ly1
        score = area * ratio * (0.3 + centered) ** 2 * (0.4 if touches else 1.0)
        # Phần đậm nhất của mảng (p90): nét chữ mảnh vẫn đậm ở lõi, nếp gấp thì nhạt toàn phần.
        contrast = float(np.percentile(dist[sy: sy + sh, sx: sx + sw][cc[sy: sy + sh, sx: sx + sw] == i], 90))
        picks.append((score, area, i, ratio, touches, contrast))
    mains = [p for p in picks if p[1] >= main_area]
    if not mains:
        raise ValueError("Không tách được: hình in không nằm gọn trên vải (ảnh bị che / cắt?)")
    main = max(mains)[2]
    # Gom dần các mảng chạm khung đang có (nới 20% cạnh dài): chữ tách rời tranh bởi một khoảng vải vẫn thuộc hình in.
    # Mảng phụ phải nằm gọn trên vải (≥ 70% viền là vải; chạm mép vùng tìm thì ≥ 85%) và tương phản rõ với vải
    # để không kéo theo tóc / áo khoác / nếp gấp.
    x0, y0 = stats[main, 0], stats[main, 1]
    x1, y1 = x0 + stats[main, 2], y0 + stats[main, 3]
    keep = cc == main
    rest = [p[2] for p in sorted(picks, reverse=True)
            if p[2] != main and p[3] >= (0.85 if p[4] else 0.7) and p[5] >= threshold * 1.8]
    grew = True
    while grew and rest:
        grew = False
        px = py = int(max(x1 - x0, y1 - y0) * 0.2)
        for i in list(rest):
            sx, sy, sw, sh = stats[i, :4]
            if sx < x1 + px and sx + sw > x0 - px and sy < y1 + py and sy + sh > y0 - py:
                keep |= cc == i
                x0, y0, x1, y1 = min(x0, sx), min(y0, sy), max(x1, sx + sw), max(y1, sy + sh)
                rest.remove(i)
                grew = True
    ys, xs = np.nonzero(keep)
    x0, x1, y0, y1 = xs.min(), xs.max() + 1, ys.min(), ys.max() + 1

    # Alpha chỉ trong các mảng đã chọn (nới một chút cho mép mềm), không phải cả khung chữ nhật.
    grow = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (close + 2, close + 2))
    region = cv2.dilate(keep.astype(np.uint8), grow).astype(bool)
    t0, t1 = threshold * 0.55, threshold * 1.25
    alpha = np.clip((dist - t0) / (t1 - t0), 0, 1) * region
    fabric_rgb = cv2.cvtColor(np.uint8([[((fabric_lab + [0, 128, 128]) * [255 / 100, 1, 1]).clip(0, 255)]]), cv2.COLOR_LAB2RGB)[0, 0].astype(np.float32)

    a = alpha[y0:y1, x0:x1, None]
    src = rgb[y0:y1, x0:x1].astype(np.float32)
    color = np.clip((src - (1 - a) * fabric_rgb) / np.maximum(a, 1e-3), 0, 255)
    rgba = np.dstack([color.astype(np.uint8), (a[..., 0] * 255).round().astype(np.uint8)])

    warnings = []
    if x0 <= 2 or y0 <= 2 or x1 >= w - 2 or y1 >= h - 2:
        warnings.append("Hình in chạm mép ảnh — có thể bị cắt mất phần")
    if x1 - x0 < 300:
        warnings.append(f"Hình in trong ảnh gốc chỉ rộng {x1 - x0} px — chất lượng in thấp")
    coverage = float((alpha[y0:y1, x0:x1] > 0.5).mean())
    return ExtractResult(Image.fromarray(rgba, "RGBA"), tuple(int(c) for c in fabric_rgb), (int(x0), int(y0), int(x1 - x0), int(y1 - y0)),
                         coverage, warnings)
