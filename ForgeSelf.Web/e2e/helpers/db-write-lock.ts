/**
 * e2e 跨进程「数据库写锁」（S5 · sems e2e 修复）。
 * ------------------------------------------------------------------
 * 为什么需要：e2e 宿主是**一个**进程 + **一个** SQLite 库，多个用例并行写同一批表会撞
 * 「database is locked」（实测 HTTP 500：System.Data.SQLite.SQLiteException）。
 *
 * 为什么不用 Playwright 的 `mode:'serial'`：它只能串行化**同一 worker 内**的用例，
 * 而且把「顺序」和「失败即跳过本组剩余用例」绑死（S5 断点 2 的病根：
 * 一条红 → 1 failed + 4 did not run → 其余用例的证据全丢）。
 * 本模块提供**跨进程**互斥：写操作前拿锁、结束后释放（try/finally 保证失败也释放），
 * 于是「用例级独立（互不影响）」与「写操作串行（不撞写锁）」两件事可以同时成立。
 *
 * 锁文件：`<repo>/.temp/e2e/locks/db-write.lock`（worktree 内，天然按 worktree 隔离）。
 * 抢锁用 `open(..., 'wx')`（原子创建）；持锁进程已死或锁龄过久 → 判为陈旧锁并接管。
 */
import { closeSync, mkdirSync, openSync, readFileSync, unlinkSync, writeFileSync } from 'node:fs'
import path from 'node:path'
import { E2E_TEMP_ROOT } from './e2e-env'

const LOCK_DIR = path.join(E2E_TEMP_ROOT, 'locks')
const LOCK_FILE = path.join(LOCK_DIR, 'db-write.lock')

/** 抢锁等待上限（毫秒）：超过即抛错，避免用例静默挂死。 */
const DEFAULT_TIMEOUT_MS = 600_000
/** 陈旧锁判定：持锁进程已死，或锁龄超过该值（毫秒）→ 接管。 */
const STALE_AFTER_MS = 10 * 60_000

function isPidAlive(pid: number): boolean {
  try {
    process.kill(pid, 0)
    return true
  } catch {
    return false
  }
}

/** 读锁持有者信息（pid:时间戳）；锁文件损坏/不存在 → null。 */
function readLock(): { pid: number; at: number } | null {
  try {
    const raw = readFileSync(LOCK_FILE, 'utf8')
    const [pid, at] = raw.split(':')
    const n = Number(pid)
    const t = Number(at)
    if (!Number.isInteger(n) || !Number.isFinite(t)) return null
    return { pid: n, at: t }
  } catch {
    return null
  }
}

/** 尝试抢锁：原子创建成功即拿到。 */
function tryAcquire(): boolean {
  try {
    const fd = openSync(LOCK_FILE, 'wx')
    try {
      writeFileSync(fd, `${process.pid}:${Date.now()}`)
    } finally {
      closeSync(fd)
    }
    return true
  } catch (e) {
    if ((e as NodeJS.ErrnoException).code === 'EEXIST') return false
    throw e
  }
}

/**
 * 在「数据库写」临界区里跑一段逻辑（跨 worker / 跨进程互斥）。
 *
 * @param fn        临界区逻辑（内部可 await）
 * @param timeoutMs 抢锁等待上限
 */
export async function withDbWriteLock<T>(fn: () => Promise<T>, timeoutMs = DEFAULT_TIMEOUT_MS): Promise<T> {
  mkdirSync(LOCK_DIR, { recursive: true })
  const deadline = Date.now() + timeoutMs
  for (;;) {
    if (tryAcquire()) {
      try {
        return await fn()
      } finally {
        try {
          unlinkSync(LOCK_FILE)
        } catch {
          /* 已被别人接管/清理 */
        }
      }
    }
    const lock = readLock()
    if (lock && (!isPidAlive(lock.pid) || Date.now() - lock.at > STALE_AFTER_MS)) {
      try {
        unlinkSync(LOCK_FILE)
      } catch {
        /* 别人已接管 */
      }
      continue
    }
    if (Date.now() > deadline) {
      throw new Error(`等待 e2e 数据库写锁超时（${timeoutMs}ms）：${LOCK_FILE}`)
    }
    await new Promise((r) => setTimeout(r, 100))
  }
}
