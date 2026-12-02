#!/bin/zsh
# Cài podbatch trên Mac (Apple Silicon): venv riêng, thư viện, trọng số Real-ESRGAN (kiểm SHA-256), lệnh ~/.local/bin/podbatch.
# FLUX.2 klein dùng bản đã cài ở ~/AI-Tools/flux2 (skill flux2-image) — script này không cài lại.
set -euo pipefail

HERE=${0:A:h}
VENV="$HERE/.venv"
WEIGHTS_DIR="$HOME/.cache/podbatch"
WEIGHTS="$WEIGHTS_DIR/RealESRGAN_x4plus.pth"
SHA=4fa0d38905f75ac06eb49a7951b426670021be3018265fd191d2125df9d682f1
PY=$(command -v python3.11 || command -v python3.12 || true)
[[ -n "$PY" ]] || { echo "Cần Python 3.11 hoặc 3.12 (brew install python@3.11)"; exit 1; }

[[ -d "$VENV" ]] || "$PY" -m venv "$VENV"
"$VENV/bin/pip" install -q --upgrade pip
"$VENV/bin/pip" install -q -r "$HERE/requirements.txt"

mkdir -p "$WEIGHTS_DIR"
if [[ ! -f "$WEIGHTS" ]] || [[ $(shasum -a 256 "$WEIGHTS" | cut -d' ' -f1) != "$SHA" ]]; then
  echo "Tải trọng số Real-ESRGAN x4plus (64 MB)…"
  curl -fsSL -o "$WEIGHTS.tmp" https://github.com/xinntao/Real-ESRGAN/releases/download/v0.1.0/RealESRGAN_x4plus.pth
  [[ $(shasum -a 256 "$WEIGHTS.tmp" | cut -d' ' -f1) == "$SHA" ]] || { rm -f "$WEIGHTS.tmp"; echo "Sai SHA-256, dừng"; exit 1; }
  mv "$WEIGHTS.tmp" "$WEIGHTS"
fi

mkdir -p "$HOME/.local/bin"
cat > "$HOME/.local/bin/podbatch" <<EOF
#!/bin/zsh
cd "$HERE" && exec "$VENV/bin/python" -m podbatch.cli "\$@"
EOF
chmod +x "$HOME/.local/bin/podbatch"

[[ -x "$HOME/AI-Tools/flux2/.venv/bin/python" ]] || echo "Chú ý: chưa có FLUX ở ~/AI-Tools/flux2 — chỉ chạy được --steps print"
echo "Xong. Thử: podbatch run danh-sach.txt --steps print"
