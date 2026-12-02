#!/usr/bin/env bash
# Gia cố VPS sau khi cài Docker: fail2ban + tự vá bảo mật + tắt SSH mật khẩu.
# Chạy: sudo ./scripts/vps-harden.sh
set -euo pipefail

if [[ "$(id -u)" -ne 0 ]]; then
  echo "Chạy với sudo: sudo ./scripts/vps-harden.sh"
  exit 1
fi

export DEBIAN_FRONTEND=noninteractive
apt-get update
apt-get install -y fail2ban unattended-upgrades

# fail2ban: chặn IP dò mật khẩu SSH
systemctl enable --now fail2ban

# unattended-upgrades: tự cài bản vá bảo mật Ubuntu
cat > /etc/apt/apt.conf.d/20auto-upgrades <<'CONF'
APT::Periodic::Update-Package-Lists "1";
APT::Periodic::Unattended-Upgrade "1";
CONF

# Tắt đăng nhập SSH bằng mật khẩu — CHỈ khi user hiện tại đã có SSH key,
# nếu không sẽ tự khoá cửa VPS.
REAL_USER="${SUDO_USER:-root}"
REAL_HOME="$(getent passwd "$REAL_USER" | cut -d: -f6)"
if [[ -s "$REAL_HOME/.ssh/authorized_keys" || -s /root/.ssh/authorized_keys ]]; then
  mkdir -p /etc/ssh/sshd_config.d
  cat > /etc/ssh/sshd_config.d/99-hardening.conf <<'CONF'
PasswordAuthentication no
KbdInteractiveAuthentication no
PermitRootLogin prohibit-password
CONF
  if systemctl list-unit-files | grep -q '^ssh\.service'; then
    systemctl restart ssh
  else
    systemctl restart sshd
  fi
  echo "SSH: đã tắt đăng nhập bằng mật khẩu (chỉ còn SSH key)."
else
  echo "CẢNH BÁO: chưa thấy authorized_keys — GIỮ NGUYÊN đăng nhập mật khẩu để không tự khoá cửa."
  echo "Thêm SSH key vào ~/.ssh/authorized_keys rồi chạy lại script này."
fi

echo
echo "Trạng thái:"
fail2ban-client status sshd 2>/dev/null || true
ufw status | head -10
echo "Hardening xong."
