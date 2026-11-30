/**
 * Credential Vault 类型定义（对应后端 /api/secrets，PILOT-086）。
 * 逐字段对齐 `ForgeSelf.Api/Services/Vault/VaultModels.cs` 的响应 DTO（camelCase 序列化）。
 *
 * 明文红线：SecretMeta / GrantItem / AuditEvent 仅含元数据——
 * value、WrappedDek/Nonce/Ciphertext/Tag 等信封材料字段不存在于任何响应类型。
 */

/** 凭据元数据（列表/详情响应体；后端承诺绝不携带明文与密文材料） */
export interface SecretMeta {
  id: number;
  /** sec_ 前缀引用（配置落盘用） */
  refId: string;
  /** SecretRef JSON 串：{"source":"vault","id":"sec_…","version":"current"} */
  ref: string;
  name: string;
  /** ApiKey | Token | Password | PrivateKey | Custom */
  secretType: string;
  provider: string;
  ownerType: string;
  ownerId: string;
  /** 元数据 JSON（严禁放机密值），可能为空串 */
  metadataJson: string;
  /** active | revoked */
  status: string;
  /** 过期时间 ISO 串；DateTime.MinValue（0001-01-01）= 不过期 */
  expiresAt: string;
  rotationVersion: number;
  grantCount: number;
  createdAt: string;
  updatedAt: string;
}

/** 授权（Grant）视图 */
export interface SecretGrant {
  id: number;
  secretId: number;
  /** host | agent | plugin | automation */
  subjectType: string;
  subjectId: string;
  /** use | test-connection | * */
  operation: string;
  /** 空 = 不限目标；否则全等匹配 */
  targetConstraint: string;
  validFrom: string;
  expiresAt: string;
  /** 非空（0001-01-01 之外）= 已吊销 */
  revokedAt: string;
  createdBy: string;
  createdAt: string;
}

/** 审计事件视图（后端承诺全部为脱敏字段） */
export interface SecretAuditEvent {
  id: number;
  secretId: number;
  grantId: number;
  actor: string;
  subjectType: string;
  subjectId: string;
  action: string;
  target: string;
  /** success | denied | … */
  result: string;
  reasonCode: string;
  correlationId: string;
  createdAt: string;
}

/** 创建凭据请求（value 明文仅出现在当次请求体；≤10000 字符） */
export interface CreateSecretRequest {
  name: string;
  secretType: string;
  provider: string;
  /** 默认 host */
  ownerType?: string;
  /** 默认 host */
  ownerId?: string;
  /** 元数据 JSON（严禁放机密值），可空 */
  metadataJson?: string;
  value: string;
  /** 过期时间 ISO 串；缺省 = 不过期 */
  expiresAt?: string;
}

/** 更新凭据元数据请求（空串 = 不改该字段；expiresAt undefined = 不改，null = 清为不过期） */
export interface UpdateSecretRequest {
  name?: string;
  provider?: string;
  metadataJson?: string;
  expiresAt?: string | null;
}

/** 轮换凭据值请求（响应不回显任何值） */
export interface SetSecretValueRequest {
  value: string;
}

/** 创建授权请求 */
export interface CreateGrantRequest {
  /** host | agent | plugin | automation */
  subjectType: string;
  subjectId: string;
  /** use | test-connection | *（默认 use） */
  operation?: string;
  /** 空 = 不限目标 */
  targetConstraint?: string;
  /** ISO 串；缺省 = 立即生效 */
  validFrom?: string;
  /** ISO 串；缺省 = 不过期 */
  expiresAt?: string;
}
