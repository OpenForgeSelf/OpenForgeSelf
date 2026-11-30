/**
 * Credential Vault 管理面 API 封装（对应后端 /api/secrets 10 端点，PILOT-086）。
 * 请求统一经 request() 携带 Authorization 头（与 API Server 主密钥同源，ApiKeyPolicy 类级鉴权）。
 *
 * 响应外壳沿用 ApiKeysController：成功 { success:true, data }；
 * 业务失败 { success:false, error }（HTTP 200）——此处统一转 throw，调用方 catch 提示即可。
 * 目标不存在 404（外壳同形），request() 抛「请求失败(404)」，此处译为用户可读文案。
 *
 * 明文红线：只有 create / setValue 的【请求体】携带明文；所有响应（列表/详情/审计）
 * 仅元数据，不存在 value / 信封材料字段。
 */
import type {
  CreateGrantRequest,
  CreateSecretRequest,
  SecretAuditEvent,
  SecretGrant,
  SecretMeta,
  SetSecretValueRequest,
  UpdateSecretRequest,
} from '@/types/secret';
import { request } from './request';

const API_BASE = '/api/secrets';

/** 从后端响应外壳取 data；success:false（HTTP 200 业务失败）转 throw */
function unwrap<T>(json: unknown): T {
  if (json && typeof json === 'object' && 'success' in json) {
    const shell = json as { success?: boolean; error?: string; data?: T };
    if (shell.success === false) {
      throw new Error(shell.error || '操作失败');
    }
    return shell.data as T;
  }
  return json as T;
}

/** request 错误翻译：404 外壳（{success:false,error} 无 message/title 字段）转用户可读文案 */
async function call<T>(path: string, init?: RequestInit): Promise<T> {
  let json: unknown;
  try {
    json = await request(path, init);
  } catch (e) {
    const msg = e instanceof Error ? e.message : String(e);
    if (msg.includes('(404)')) {
      // ES2020 lib 下 Error 无 cause 构造选项，用属性赋值保留因果链
      const translated = new Error('凭据不存在或已被删除');
      (translated as Error & { cause?: unknown }).cause = e;
      throw translated;
    }
    throw e;
  }
  return unwrap<T>(json);
}

function jsonInit(method: string, payload: unknown): RequestInit {
  return { method, body: JSON.stringify(payload) };
}

export const secretsApi = {
  /** 列出全部凭据（仅元数据） */
  async list(): Promise<SecretMeta[]> {
    return call<SecretMeta[]>(API_BASE);
  },

  /** 创建凭据（明文只在请求当次出现，响应不含 value） */
  async create(payload: CreateSecretRequest): Promise<SecretMeta> {
    return call<SecretMeta>(API_BASE, jsonInit('POST', payload));
  },

  /** 查询审计事件（脱敏字段；limit 默认 100，上限 500；secretId 可选过滤） */
  async audit(secretId?: number, limit = 100): Promise<SecretAuditEvent[]> {
    const params = new URLSearchParams({ limit: String(limit) });
    if (secretId != null) params.set('secretId', String(secretId));
    return call<SecretAuditEvent[]>(`${API_BASE}/audit?${params.toString()}`);
  },

  /** 凭据详情（仅元数据）。id 接受数字 Id 或 sec_ 引用 */
  async get(id: string | number): Promise<SecretMeta> {
    return call<SecretMeta>(`${API_BASE}/${encodeURIComponent(String(id))}`);
  },

  /** 更新凭据元数据（名称/提供方/元数据/过期时间）。注意：后端实为 PATCH */
  async updateMeta(id: number, payload: UpdateSecretRequest): Promise<SecretMeta> {
    return call<SecretMeta>(`${API_BASE}/${id}`, jsonInit('PATCH', payload));
  },

  /** 轮换凭据值（新 DEK + 轮值版本 +1）。响应不回显任何值 */
  async setValue(id: number, payload: SetSecretValueRequest): Promise<SecretMeta> {
    return call<SecretMeta>(`${API_BASE}/${id}/value`, jsonInit('PUT', payload));
  },

  /** 删除凭据（先吊销全部授权，审计保留） */
  async remove(id: number): Promise<{ deleted: boolean; id: number }> {
    return call<{ deleted: boolean; id: number }>(`${API_BASE}/${id}`, { method: 'DELETE' });
  },

  /** 列出某凭据的授权 */
  async listGrants(id: number): Promise<SecretGrant[]> {
    return call<SecretGrant[]>(`${API_BASE}/${id}/grants`);
  },

  /** 创建授权（默认拒绝模型的显式例外面） */
  async createGrant(id: number, payload: CreateGrantRequest): Promise<SecretGrant> {
    return call<SecretGrant>(`${API_BASE}/${id}/grants`, jsonInit('POST', payload));
  },

  /** 撤销授权（立即生效） */
  async revokeGrant(id: number, grantId: number): Promise<{ revoked: boolean; grantId: number }> {
    return call<{ revoked: boolean; grantId: number }>(
      `${API_BASE}/${id}/grants/${grantId}`,
      { method: 'DELETE' },
    );
  },
};
