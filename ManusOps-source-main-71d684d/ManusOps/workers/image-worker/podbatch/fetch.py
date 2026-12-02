"""Tải ảnh mockup từ link (hoặc đọc tệp trên máy), kiểm là ảnh thật, giới hạn dung lượng / số pixel."""

from __future__ import annotations

import ipaddress
import socket
from pathlib import Path
from urllib.parse import urlparse

import httpx
from PIL import Image

MAX_BYTES = 25 * 1024 * 1024
MAX_PIXELS = 40_000_000
Image.MAX_IMAGE_PIXELS = MAX_PIXELS

USER_AGENT = "podbatch/0.1 (+https://manusops.com; internal POD image tool)"


class FetchError(Exception):
    def __init__(self, message: str, retryable: bool = False):
        super().__init__(message)
        self.retryable = retryable


def _public_host(host: str) -> None:
    """Chặn link trỏ vào máy nội bộ (localhost, 192.168…, 10.…) — danh sách link có thể chép từ nơi khác."""
    try:
        infos = socket.getaddrinfo(host, None)
    except socket.gaierror as exc:
        raise FetchError(f"Không phân giải được tên miền {host}") from exc
    for info in infos:
        ip = ipaddress.ip_address(info[4][0])
        if ip.is_private or ip.is_loopback or ip.is_link_local or ip.is_reserved or ip.is_multicast:
            raise FetchError(f"Link trỏ vào địa chỉ nội bộ ({ip}) — bỏ qua")


def fetch(source: str, dest: Path, timeout: float = 30.0, user_agent: str = USER_AGENT) -> Path:
    """Lưu ảnh nguồn vào dest (đuôi theo định dạng thật), trả đường dẫn. source là URL http(s) hoặc đường dẫn tệp."""
    if source.startswith(("http://", "https://")):
        url = urlparse(source)
        if not url.hostname:
            raise FetchError("Link không có tên miền")
        _public_host(url.hostname)
        try:
            raw = _download(source, url.hostname, timeout, user_agent)
        except httpx.HTTPError as exc:
            raise FetchError(f"Tải ảnh lỗi mạng ({exc.__class__.__name__})", retryable=True) from exc
    else:
        path = Path(source).expanduser()
        if not path.is_file():
            raise FetchError(f"Không thấy tệp {path}")
        if path.stat().st_size > MAX_BYTES:
            raise FetchError("Ảnh lớn hơn 25 MB")
        raw = path.read_bytes()
    return _save(raw, dest)


def _download(source: str, host: str, timeout: float, user_agent: str) -> bytes:
    def check(request: httpx.Request) -> None:  # mỗi bước chuyển hướng cũng phải là máy công khai
        if request.url.host != host:
            _public_host(request.url.host)

    data = bytearray()
    with httpx.Client(follow_redirects=True, max_redirects=5, timeout=timeout, headers={"User-Agent": user_agent},
                      event_hooks={"request": [check]}) as client:
        with client.stream("GET", source) as response:
            if response.status_code != 200:
                code = response.status_code
                raise FetchError(f"Tải ảnh lỗi HTTP {code}", retryable=code == 429 or code >= 500)
            for chunk in response.iter_bytes():
                data += chunk
                if len(data) > MAX_BYTES:
                    raise FetchError("Ảnh lớn hơn 25 MB")
    return bytes(data)


def _save(raw: bytes, dest: Path) -> Path:
    tmp = dest.with_suffix(".download")
    tmp.write_bytes(raw)
    try:
        with Image.open(tmp) as im:
            im.verify()
        with Image.open(tmp) as im:
            fmt = (im.format or "").lower()
            if fmt not in {"jpeg", "png", "webp", "gif", "avif", "mpo"}:
                raise FetchError(f"Định dạng ảnh không hỗ trợ: {fmt or 'không rõ'}")
            # Lưu lại dạng PNG / JPEG chuẩn: bỏ metadata, xoay đúng chiều, ảnh động lấy khung đầu.
            from PIL import ImageOps

            im.seek(0)
            clean = ImageOps.exif_transpose(im).convert("RGB")
    except FetchError:
        tmp.unlink(missing_ok=True)
        raise
    except Exception as exc:  # Pillow ném nhiều loại lỗi cho tệp hỏng / ảnh bom
        tmp.unlink(missing_ok=True)
        raise FetchError(f"Tệp không phải ảnh đọc được ({exc.__class__.__name__})") from exc
    tmp.unlink(missing_ok=True)
    out = dest.with_suffix(".png")
    clean.save(out)
    return out
