# 05 证据（2026-12-07）

来源：Verified = 本卡命令真执行摘录。

## AC1 / AC3（dev-stack -SkipBuild -NoOpen）

```
[dev-stack] 后端就绪 (200)
[dev-stack] 前端就绪 (200)
  令牌  sk-…（dev-stack.json token 字段）
  打开  http://localhost:7399/#token=sk-…
```

`.temp/dev-stack.json` 含 `openUrl` 字段（与控制台「打开」行一致）。

## AC2

同轮以 `-NoOpen` 启动：无「正在打开浏览器」日志，进程仅后台常驻（Verified）。