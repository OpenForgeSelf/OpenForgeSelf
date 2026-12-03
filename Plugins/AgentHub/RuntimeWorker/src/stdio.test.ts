import assert from 'node:assert/strict';
import test from 'node:test';
import { errorData } from './stdio.js';

test('RPC 错误保留 data、cause、堆栈和聚合错误', () => {
  const cause = Object.assign(new Error('access denied'), { code: 'EACCES', path: 'private' });
  const error = Object.assign(new RequestErrorLike(-32603, 'Permission denied.', { detail: 'upstream' }), {
    cause,
    errors: [new Error('first'), new Error('second')],
  });
  const result = errorData(error) as Record<string, unknown>;
  assert.equal(result.code, -32603);
  assert.deepEqual(result.data, { detail: 'upstream' });
  assert.match(String(result.stack), /RequestError: Permission denied/);
  assert.equal((result.cause as Record<string, unknown>).code, 'EACCES');
  assert.equal((result.errors as Array<Record<string, unknown>>)[1].message, 'second');
});

test('循环引用和 BigInt 可安全序列化', () => {
  const error = new Error('cycle') as Error & { self?: unknown; count?: bigint };
  error.self = error;
  error.count = 12n;
  const result = errorData(error) as Record<string, unknown>;
  assert.equal(result.self, '[Circular]');
  assert.equal(result.count, '12');
  assert.doesNotThrow(() => JSON.stringify(result));
});

test('诊断载荷遮盖认证字段与请求头', () => {
  const error = Object.assign(new Error('upstream'), {
    config: { headers: { Authorization: 'Bearer private' } },
    token: 'private',
    data: { apiKey: 'private', detail: 'access denied' },
  });
  const result = JSON.stringify(errorData(error));
  assert.doesNotMatch(result, /private|Bearer/i);
  assert.match(result, /access denied/);
  assert.match(result, /\[Redacted\]/);
});

class RequestErrorLike extends Error {
  constructor(
    readonly code: number,
    message: string,
    readonly data: unknown,
  ) {
    super(message);
    this.name = 'RequestError';
  }
}
