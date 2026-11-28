#!/usr/bin/env bash
# check-agents-md.sh — AGENTS.md 契约机械门禁（bash 轨道，exit code 判据；ADR-0001）
#
# 校验序（失败累计计数，任一 > 0 则整体 exit 1）：
#   ① AGENTS.md 五段齐备且非占位符（缺段 / 显式占位标记 / 段正文 <3 非空行 = 败）
#   ② 测试存在且断言非空：含 [Fact]/[Theory] 的 .cs 必须含断言 token；
#      slnx 内每个 *Tests 工程须产出测试（自有源码或 <Compile Include> 链接编译）
#   ③ 命令契约实测块（<!-- check-agents-md:commands:start/end --> 之间）逐条执行：
#      bash 类以 exit code 为判据；dotnet test 段按基线对表（scripts/test-baseline.txt：
#      新增红 = 败，基线红 = 归属放行）；pwsh 类入口不进实测块（双轨裁决：pwsh 读日志正文）
#
# 用法：bash scripts/check-agents-md.sh    # 自动 cd 仓库根
#       AGENTS_MD 环境变量可覆盖被检文件（默认 AGENTS.md，行为不变；供变异验证免改仓库根，见 05-evidence §5）
# 代价：绿跑含后端中档全量测试（分钟级 ~30 分钟）；变异红路径秒级失败（①② 先于 ③）
set -u
cd "$(dirname "$0")/.." || exit 2

AGENTS_MD="${AGENTS_MD:-AGENTS.md}"
BASELINE=scripts/test-baseline.txt
LOGDIR="${TMPDIR:-/tmp}/check-agents-md"
FAILS=0
mkdir -p "$LOGDIR"

fail() { echo "[FAIL] $*"; FAILS=$((FAILS + 1)); }
note() { echo "[info] $*"; }

[ -f "$AGENTS_MD" ] || { echo "[FAIL] 未找到 $AGENTS_MD（须在仓库根执行/存放）"; exit 2; }
command -v dotnet >/dev/null 2>&1 || { echo "[FAIL] dotnet 不在 PATH"; exit 2; }

# ---------- ① 五段齐备非占位符 ----------
SECTIONS=("## 1. 命令契约" "## 2. 分层规则" "## 3. 公共契约" "## 4. ADR" "## 5. 安全红线")
for s in "${SECTIONS[@]}"; do
  grep -Fq "$s" "$AGENTS_MD" || fail "① AGENTS.md 缺段：$s"
done

if grep -nE 'TBD|FIXME|PLACEHOLDER|待补充|待填写|此处占位' "$AGENTS_MD" >"$LOGDIR/placeholders.log" 2>&1; then
  sed 's/^/    /' "$LOGDIR/placeholders.log" | head -5
  fail "① AGENTS.md 含占位标记（列出如上）"
fi

for s in "${SECTIONS[@]}"; do
  n=$(awk -v sec="$s" 'index($0, sec) == 1 { f = 1; next } /^## / { f = 0 } f && NF { c++ } END { print c + 0 }' "$AGENTS_MD")
  [ "$n" -ge 3 ] || fail "① 段正文过薄（<3 非空行）：$s"
done

# ---------- ② 测试存在且断言非空 ----------
mapfile -t TEST_CS < <(find . -name '*.cs' -not -path '*/bin/*' -not -path '*/obj/*' \
  -not -path '*/node_modules/*' -exec grep -lE '\[(Fact|Theory)\]' {} + 2>/dev/null)
if [ "${#TEST_CS[@]}" -eq 0 ]; then
  fail "② 仓库内不存在任何含 [Fact]/[Theory] 的测试文件"
else
  EMPTY_ASSERT=()
  for f in "${TEST_CS[@]}"; do
    grep -qE 'Assert\.|\.Should\(|Shouldly|FluentAssertions|Check\.That' "$f" || EMPTY_ASSERT+=("$f")
  done
  if [ "${#EMPTY_ASSERT[@]}" -gt 0 ]; then
    printf '    %s\n' "${EMPTY_ASSERT[@]}"
    fail "② 空断言测试文件 ${#EMPTY_ASSERT[@]} 个（列出如上，即永远通过的空测试）"
  else
    note "② 测试文件 ${#TEST_CS[@]} 个，断言全部非空"
  fi
fi

check_proj_has_tests() {
  local proj="$1" pdir inc tdir
  pdir=$(dirname "$proj")
  if grep -rqE '\[(Fact|Theory)\]' --include='*.cs' "$pdir" 2>/dev/null; then return 0; fi
  while IFS= read -r inc; do
    [ -z "$inc" ] && continue
    inc=${inc//\\//}
    tdir=$(cd "$pdir" && cd "$(dirname "$inc")" 2>/dev/null && pwd -P) || continue
    grep -rqE '\[(Fact|Theory)\]' --include='*.cs' "$tdir" 2>/dev/null && return 0
  done < <(grep -oE '<Compile Include="[^"]+"' "$proj" 2>/dev/null | sed 's/<Compile Include="//; s/"$//')
  return 1
}

NO_TESTS=()
while IFS= read -r proj; do
  [ -z "$proj" ] && continue
  if [ ! -f "$proj" ]; then
    NO_TESTS+=("$proj（slnx 已登记但文件缺失）")
    continue
  fi
  check_proj_has_tests "$proj" || NO_TESTS+=("$proj（slnx 内测试工程未产出测试）")
done < <(grep -oE '<Project Path="[^"]+Tests[^"]*\.csproj"' ForgeSelf.slnx 2>/dev/null \
  | sed 's/<Project Path="//; s/"$//')
if [ "${#NO_TESTS[@]}" -gt 0 ]; then
  printf '    %s\n' "${NO_TESTS[@]}"
  fail "② slnx 测试工程覆盖缺口（列出如上）"
else
  note "② slnx 内测试工程全部产出测试"
fi

# ---------- ③ 命令契约实测块 ----------
# ①② 已红时跳过 ③（结构红先修，全量实测不陪跑 → 变异红路径秒级失败，与 ADR-0001/脚本头注释一致）
if [ "$FAILS" -gt 0 ]; then
  note "③ 跳过命令实测块（①② 结构校验已失败 $FAILS 项，先修复结构再跑全量实测）"
else
BLOCK=$(sed -n '/<!-- check-agents-md:commands:start -->/,/<!-- check-agents-md:commands:end -->/p' "$AGENTS_MD" \
  | grep -v 'check-agents-md:commands' | grep -vE '^[[:space:]]*(```|#|$)')
if [ -z "$BLOCK" ]; then
  fail "③ 实测块为空或标记缺失（<!-- check-agents-md:commands:start/end -->）"
else
  IDX=0
  while IFS= read -r cmd; do
    [ -z "$cmd" ] && continue
    IDX=$((IDX + 1))
    LOG="$LOGDIR/cmd-$IDX.log"
    echo "[run ] $cmd"
    bash -c "$cmd" >"$LOG" 2>&1
    rc=$?
    if [ "$rc" -eq 0 ]; then
      echo "[ ok ] exit=0（日志 $LOG）"
      continue
    fi
    case "$cmd" in
      *"dotnet test"*)
        # 基线对表（ADR-0001 / 仓库铁律 L249）：新增红才是我的，基线红归属放行
        [ -f "$BASELINE" ] || { fail "③ 基线文件缺失：$BASELINE"; continue; }
        new=0; base=0
        while IFS= read -r fq; do
          [ -z "$fq" ] && continue
          if grep -Fq "$fq" "$BASELINE" 2>/dev/null; then
            base=$((base + 1))
          else
            echo "[FAIL] 新增红（不在基线）: $fq"
            new=$((new + 1))
          fi
        done < <(sed -nE 's/^[[:space:]]*(失败|Failed)[[:space:]]+([^ ]+).*/\2/p' "$LOG" | sort -u)
        if [ "$new" -eq 0 ]; then
          echo "[ ok ] exit=$rc：失败 $base 项全部命中基线（对表归属放行；日志 $LOG）"
        else
          fail "③ $cmd 新增红 $new 项（基线命中 $base 项；日志 $LOG）"
        fi
        ;;
      *)
        tail -5 "$LOG" 2>/dev/null | sed 's/^/    /'
        fail "③ $cmd exit=$rc（日志 $LOG）"
        ;;
    esac
  done <<<"$BLOCK"
fi
fi

# ---------- 汇总 ----------
echo "----"
if [ "$FAILS" -eq 0 ]; then
  echo "check-agents-md: PASS（① ② ③ 全过，exit 0）"
  exit 0
else
  echo "check-agents-md: FAIL（$FAILS 项失败，exit 1）"
  exit 1
fi
