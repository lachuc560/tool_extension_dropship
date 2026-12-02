import json

import numpy as np
from PIL import Image

from podbatch.cli import folder_name, read_list
from podbatch.extract import extract_print
from podbatch.upscale import build_print_file, save_print_png

GREY = (176, 176, 178)


def mockup(fabric=GREY, size=(800, 800)):
    """Áo một màu, hình in 3 khối màu + chữ đen ở giữa, áo khoác tối hai bên chạm mép ảnh."""
    w, h = size
    img = np.full((h, w, 3), fabric, np.uint8)
    img[:, :70] = (35, 35, 40)
    img[:, -70:] = (35, 35, 40)
    img[250:310, 260:540] = (30, 70, 140)   # chữ trên (xanh)
    img[330:400, 260:540] = (240, 200, 40)  # dải vàng
    img[400:470, 260:540] = (230, 110, 70)  # dải cam
    img[480:520, 280:520] = (200, 30, 30)   # chữ dưới (đỏ), tách rời bởi khoảng vải
    return img


def test_extract_keeps_all_print_parts_and_drops_jacket():
    res = extract_print(mockup())
    x, y, w, h = res.bbox
    assert abs(x - 260) <= 3 and abs(y - 250) <= 3 and abs(x + w - 540) <= 3 and abs(y + h - 520) <= 3
    a = np.array(res.image)
    # Mọi khối màu đều đục; khoảng vải giữa các khối thì trong suốt.
    for row in (280 - y, 365 - y, 435 - y, 500 - y):
        assert a[row, 140, 3] == 255
    assert a[475 - y, 140, 3] == 0
    assert np.abs(np.array(res.fabric_rgb) - GREY).max() <= 3


def test_extract_works_on_dark_fabric():
    res = extract_print(mockup(fabric=(25, 25, 30)))
    x, y, w, h = res.bbox
    assert abs(x - 260) <= 3 and abs(x + w - 540) <= 3


def test_print_file_is_300ppi_and_grades_real_resolution(tmp_path):
    art = Image.new("RGBA", (370, 408), (200, 30, 30, 255))
    canvas, meta = build_print_file(art.resize((1480, 1632)), source_width_px=370)
    assert canvas.size == (4500, 5400)
    assert meta["effective_ppi"] < 40 and meta["grade"] == "Chỉ dùng thử mockup"
    path = tmp_path / "p.png"
    save_print_png(canvas, path)
    with Image.open(path) as im:
        assert round(im.info["dpi"][0]) == 300 and im.mode == "RGBA" and "icc_profile" in im.info
    _, good = build_print_file(Image.new("RGBA", (4000, 4400)), source_width_px=4000)
    assert good["grade"] == "Đủ in"


def test_read_list_names_comments_and_duplicates(tmp_path):
    f = tmp_path / "l.txt"
    f.write_text("# ghi chú\nhttps://a.com/x.jpg\nhttps://a.com/x.jpg\nhttps://b.com/i.png?w=1,2\nhttps://c.com/y.webp\tÁo mèo\n"
                 "https://d.com/z.jpg, ao-cho\n\n", encoding="utf-8")
    assert read_list(f) == [("https://a.com/x.jpg", None), ("https://b.com/i.png?w=1,2", None),
                            ("https://c.com/y.webp", "Áo mèo"), ("https://d.com/z.jpg", "ao-cho")]


def test_folder_name_is_stable_and_safe():
    a = folder_name(3, "https://x.com/a/../Cool Shirt!.jpg", None)
    assert a == folder_name(3, "https://x.com/a/../Cool Shirt!.jpg", None)
    assert a.startswith("0003-cool-shirt-") and "/" not in a and ".." not in a
    json.dumps(a)
