#!/usr/bin/env bash
# 2026-11-05 历史重写后的本地同步脚本
# 用法：bash scripts/sync-after-rewrite.sh <赵知轩|郑瑞航|吴宇桐|刘一鸣>
set -euo pipefail

MEMBER="${1:-}"
case "$MEMBER" in
  赵知轩|郑瑞航|吴宇桐|刘一鸣) ;;
  *)
    echo "用法: bash scripts/sync-after-rewrite.sh <赵知轩|郑瑞航|吴宇桐|刘一鸣>"
    exit 1
    ;;
esac

cd "$(git rev-parse --show-toplevel)"

if [ -n "$(git status --porcelain)" ]; then
  echo "工作区不干净，先备份再运行："
  echo "  git stash push -u -m before-rewrite"
  exit 1
fi

if [ -n "$(git log --oneline --branches --not --remotes 2>/dev/null | head -1)" ]; then
  echo "提示：本地有未推送提交，切换后会丢失。确认已备份后继续。"
fi

echo "==> 拉取重写后的历史"
git fetch origin --prune --tags --force

echo "==> 切换到 $MEMBER"
git switch -C "$MEMBER" "origin/$MEMBER"

for b in main chore/repo-standards; do
  git branch -f "$b" "origin/$b" 2>/dev/null || echo "跳过 $b（可能被其他 worktree 占用）"
done

if git worktree list | grep -q 'v3-unity6'; then
  if [ -n "$(git -C v3-unity6 status --porcelain)" ]; then
    echo "==> v3-unity6 有未提交改动，已跳过。"
    echo "    先备份：git -C v3-unity6 stash push -u -m before-rewrite"
    echo "    再执行：git -C v3-unity6 reset --hard origin/郑瑞航"
  else
    echo "==> 同步 v3-unity6"
    git -C v3-unity6 fetch origin --prune
    git -C v3-unity6 reset --hard origin/郑瑞航
  fi
fi

echo "==> 完成"
git log -1 --format='%h %an <%ae> %s'
echo
echo "旧历史不要再 push；身份不要再用占位邮箱。"
