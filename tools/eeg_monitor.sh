#!/bin/bash
# 《纸灵》脑电实时监控 —— 固定地址一键启停
#
#   ./tools/eeg_monitor.sh start     启动（固定 http://127.0.0.1:8850）
#   ./tools/eeg_monitor.sh stop      停止
#   ./tools/eeg_monitor.sh status    查看状态
#   ./tools/eeg_monitor.sh restart   重启
#   ./tools/eeg_monitor.sh log       跟踪日志
#
# 头环地址可写在 .deepworks/headset.conf（address=...）；
# 不写则每次自动扫描附近的 Muse。

set -u

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT" || exit 1

PY="$ROOT/.venv-bci/bin/python"
PORT="${EEG_PORT:-8850}"
CONF="$ROOT/.deepworks/headset.conf"
LOG="$ROOT/.deepworks/tmp/eeg_monitor.log"
PIDFILE="$ROOT/.deepworks/tmp/eeg_monitor.pid"
URL="http://127.0.0.1:${PORT}"

mkdir -p "$ROOT/.deepworks/tmp"

ADDR=""
if [ -f "$CONF" ]; then
  ADDR="$(sed -n 's/^[[:space:]]*address[[:space:]]*=[[:space:]]*//p' "$CONF" | head -1 | tr -d ' \r')"
fi

is_running() {
  pgrep -f "eeg_live_server.py" >/dev/null 2>&1
}

port_open() {
  curl -s -o /dev/null --max-time 1 "$URL/" 2>/dev/null
}

case "${1:-start}" in
  start)
    if is_running; then
      echo "已在运行：$URL"
      exit 0
    fi
    # 监控台自带游戏推送，会和独立桥争用 9000；启动前接管
    if pgrep -f "[b]ci_bridge.py" >/dev/null 2>&1; then
      echo "检测到独立脑机桥（bci_bridge.py），先停止以释放 9000"
      pkill -f "[b]ci_bridge.py" 2>/dev/null || true
      sleep 1
    fi
    if [ ! -x "$PY" ]; then
      echo "缺少 Python 环境：$PY"
      echo "请先执行： python3 -m venv .venv-bci && .venv-bci/bin/pip install muselsl numpy matplotlib"
      exit 1
    fi
    ARGS=(tools/eeg_live_server.py --port "$PORT")
    if [ -n "$ADDR" ]; then
      ARGS+=(-a "$ADDR")
      echo "头环地址：$ADDR"
    else
      echo "未配置头环地址，将自动扫描附近的 Muse"
    fi
    nohup "$PY" -u "${ARGS[@]}" >> "$LOG" 2>&1 &
    echo $! > "$PIDFILE"
    for _ in $(seq 1 20); do
      sleep 1
      if port_open; then
        echo "已启动：$URL"
        echo "日志：$LOG"
        exit 0
      fi
    done
    echo "启动超时，查看日志：$LOG"
    tail -20 "$LOG"
    exit 1
    ;;
  stop)
    if is_running; then
      pkill -f "eeg_live_server.py"
      sleep 1
      echo "已停止"
    else
      echo "未在运行"
    fi
    rm -f "$PIDFILE"
    ;;
  restart)
    "$0" stop
    sleep 1
    "$0" start
    ;;
  status)
    if is_running; then
      echo "运行中：$URL"
      port_open && echo "网页可访问" || echo "进程在但端口未响应（可能正在扫描头环）"
      echo "--- 最近日志 ---"
      tail -12 "$LOG" 2>/dev/null
    else
      echo "未运行"
    fi
    ;;
  log)
    tail -f "$LOG"
    ;;
  *)
    echo "用法：$0 {start|stop|restart|status|log}"
    exit 1
    ;;
esac
