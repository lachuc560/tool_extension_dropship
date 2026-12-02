"""Tiến trình FLUX.2 klein 4B giữ mô hình trong bộ nhớ, nhận việc qua stdin (mỗi dòng một JSON), trả kết quả qua stdout.

Chạy bằng Python của bản cài FLUX (~/AI-Tools/flux2/.venv), không import gì từ podbatch.
Vào:  {"ref": "/path/in.png", "prompt": "...", "seeds": [7, 8], "out_dir": "/path", "width": 1024, "height": 1024}
Ra:   {"ok": true, "files": ["/path/redraw_s7.png", ...], "seconds": 151.2}  hoặc  {"ok": false, "error": "..."}
"""

import json
import os
import sys
import time

MODEL = "black-forest-labs/FLUX.2-klein-4B"


def main():
    import torch
    from diffusers import Flux2KleinPipeline
    from PIL import Image

    pipe = Flux2KleinPipeline.from_pretrained(MODEL, torch_dtype=torch.bfloat16).to("mps")
    print(json.dumps({"ready": True}), flush=True)
    for line in sys.stdin:
        if not line.strip():
            continue
        try:
            job = json.loads(line)
            t = time.time()
            ref = Image.open(job["ref"]).convert("RGB")
            files = []
            for seed in job["seeds"]:
                img = pipe(prompt=job["prompt"], image=[ref], height=job.get("height", 1024), width=job.get("width", 1024),
                           num_inference_steps=4, guidance_scale=1.0, generator=torch.Generator("cpu").manual_seed(int(seed))).images[0]
                path = os.path.join(job["out_dir"], f"redraw_s{seed}.png")
                img.save(path)
                files.append(path)
            print(json.dumps({"ok": True, "files": files, "seconds": round(time.time() - t, 1)}), flush=True)
        except Exception as exc:  # báo lỗi về tiến trình cha, giữ mô hình chạy tiếp
            print(json.dumps({"ok": False, "error": f"{exc.__class__.__name__}: {exc}"}), flush=True)


if __name__ == "__main__":
    main()
