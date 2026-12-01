<script setup lang="ts">
/**
 * 机密管理面板（Credential Vault UI）— 设置页「机密保险库」分类。
 * 全部走 /api/secrets 10 端点（secretsApi），零后端改动。
 *
 * 明文红线（设计稿 P2「UI/API 不返回明文或密文」的 UI 半边）：
 *   1. 列表/审计/授权只渲染元数据，不渲染明文与信封字段（value/ciphertext 等）；
 *   2. 明文只出现在录入/轮换弹窗的 password 输入框，提交成功立即清空，
 *      不写 localStorage/sessionStorage，永不回显；
 *   3. 删除确认明示「授权将连带吊销、审计保留」。
 */
import { computed, onMounted, ref } from 'vue';
import { ElMessage, ElMessageBox } from 'element-plus';
import { Delete, Edit, Key, Plus, Refresh, Lock, Tickets } from '@element-plus/icons-vue';
import { secretsApi } from '@/services/secretsApi';
import type { CreateGrantRequest, SecretAuditEvent, SecretGrant, SecretMeta } from '@/types/secret';

/** SecretType 可选值（对齐 VaultModels.CreateSecretRequest 注释） */
const SECRET_TYPES = ['ApiKey', 'Token', 'Password', 'PrivateKey', 'Custom'] as const;
/** Grant 主体类型（对齐 VaultModels.CreateGrantRequest 注释） */
const SUBJECT_TYPES = ['host', 'agent', 'plugin', 'automation'] as const;
/** Grant 操作（use | test-connection | *） */
const OPERATIONS = ['use', 'test-connection', '*'] as const;
/** 审计条数上限 500（后端约束），默认 100 */
const AUDIT_LIMITS = [100, 200, 500] as const;

/** 凭据列表（仅元数据） */
const items = ref<SecretMeta[]>([]);
const loading = ref(false);
const loaded = ref(false);
const error = ref('');
const submitting = ref(false);

/** 录入弹窗（明文只存在于本表单 state，提交成功立即清空） */
const createVisible = ref(false);
const createForm = ref({ name: '', secretType: 'ApiKey', provider: '', value: '', expiresAt: '' });

/** 轮换弹窗（同红线） */
const rotateVisible = ref(false);
const rotateTarget = ref<SecretMeta | null>(null);
const rotateValue = ref('');

/** 编辑元数据弹窗（不含值；name/provider 空串 = 不改） */
const editVisible = ref(false);
const editTarget = ref<SecretMeta | null>(null);
const editForm = ref({ name: '', provider: '', metadataJson: '', expiresAt: '' });

/** 授权管理弹窗 */
const grantsVisible = ref(false);
const grantsTarget = ref<SecretMeta | null>(null);
const grants = ref<SecretGrant[]>([]);
const grantsLoading = ref(false);
const grantForm = ref({ subjectType: 'host', subjectId: '', operation: 'use', targetConstraint: '' });

/** 审计弹窗（auditSecretId = null 表示全部） */
const auditVisible = ref(false);
const auditEvents = ref<SecretAuditEvent[]>([]);
const auditLoading = ref(false);
const auditError = ref('');
const auditSecretId = ref<number | null>(null);
const auditLimit = ref<number>(100);
const auditTitle = computed(() =>
  auditSecretId.value == null
    ? '审计日志（全部凭据）'
    : `审计日志 · ${items.value.find((i) => i.id === auditSecretId.value)?.name ?? `#${auditSecretId.value}`}`,
);

/** 详情弹窗（仅元数据；SecretRef 是 P4 消费面接入用的落盘引用，可复制） */
const detailVisible = ref(false);
const detailMeta = ref<SecretMeta | null>(null);
const detailLoading = ref(false);

/** 复制文本到剪贴板 */
async function copyText(text: string): Promise<void> {
  if (!text) return;
  try {
    await navigator.clipboard.writeText(text);
    ElMessage.success({ message: '已复制到剪贴板', offset: 60 });
  } catch {
    ElMessage.error({ message: '复制失败，请手动选择复制', offset: 60 });
  }
}

/** 数字补零 */
function pad(value: number): string {
  return String(value).padStart(2, '0');
}

/** 时间格式化：空值或非法值统一显示占位符 */
function formatDateTime(value?: string | null): string {
  if (!value) return '—';
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return '—';
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())} ${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

/** DateTime.MinValue（0001-01-01）= 不过期（与 apiEnvelope.dateOrUndefined 同判据） */
function isNeverExpires(value?: string | null): boolean {
  if (!value) return true;
  const date = new Date(value);
  return Number.isNaN(date.getTime()) || date.getUTCFullYear() < 1970;
}

/** 过期时间展示 */
function expiresText(row: SecretMeta): string {
  return isNeverExpires(row.expiresAt) ? '不过期' : formatDateTime(row.expiresAt);
}

/** 状态文案：revoked 优先；active 且已过期为「已过期」 */
function statusText(row: SecretMeta): string {
  if (row.status === 'revoked') return '已吊销';
  if (!isNeverExpires(row.expiresAt) && new Date(row.expiresAt).getTime() < Date.now()) return '已过期';
  return '启用中';
}

/** 状态标签类型 */
function statusType(row: SecretMeta): 'success' | 'danger' | 'info' {
  if (row.status === 'revoked') return 'danger';
  if (statusText(row) === '已过期') return 'danger';
  return 'success';
}

/** 统一错误提示（secretsApi 已把 404 / success:false 外壳译为可读文案） */
function handleError(e: unknown, prefix: string): void {
  const msg = e instanceof Error ? e.message : '未知错误';
  ElMessage.error({ message: `${prefix}：${msg}`, offset: 60 });
}

/** 加载凭据列表 */
async function refresh(): Promise<void> {
  loading.value = true;
  error.value = '';
  try {
    items.value = await secretsApi.list();
  } catch (e) {
    error.value = e instanceof Error ? e.message : '加载凭据列表失败';
  } finally {
    loading.value = false;
    loaded.value = true;
  }
}

/** 打开录入弹窗（清空上次残留，含明文） */
function openCreate(): void {
  createForm.value = { name: '', secretType: 'ApiKey', provider: '', value: '', expiresAt: '' };
  createVisible.value = true;
}

/** 关闭录入弹窗：立即清掉明文 state；@closed 兜底覆盖 X/ESC/遮罩关闭路径（弹窗销毁前也不残留） */
function closeCreate(): void {
  createVisible.value = false;
  createForm.value.value = '';
}

/** 提交录入；成功立即清明文 state（AC2），不写任何存储 */
async function submitCreate(): Promise<void> {
  if (!createForm.value.name.trim()) {
    ElMessage.warning({ message: '请输入名称', offset: 60 });
    return;
  }
  if (!createForm.value.value) {
    ElMessage.warning({ message: '请输入凭据值', offset: 60 });
    return;
  }
  submitting.value = true;
  try {
    await secretsApi.create({
      name: createForm.value.name.trim(),
      secretType: createForm.value.secretType,
      provider: createForm.value.provider.trim(),
      value: createForm.value.value,
      ...(createForm.value.expiresAt ? { expiresAt: new Date(createForm.value.expiresAt).toISOString() } : {}),
    });
    createForm.value.value = '';
    createVisible.value = false;
    ElMessage.success({ message: '凭据已录入', offset: 60 });
    await refresh();
  } catch (e) {
    // 业务失败保留输入，用户修正后可重试
    handleError(e, '录入失败');
  } finally {
    submitting.value = false;
  }
}

/** 打开轮换弹窗 */
function openRotate(row: SecretMeta): void {
  rotateTarget.value = row;
  rotateValue.value = '';
  rotateVisible.value = true;
}

/** 关闭轮换弹窗：立即清掉明文 state；@closed 兜底覆盖 X/ESC/遮罩关闭路径 */
function closeRotate(): void {
  rotateVisible.value = false;
  rotateValue.value = '';
}

/** 提交轮换；成功立即清明文 state（AC2） */
async function submitRotate(): Promise<void> {
  if (!rotateTarget.value) return;
  if (!rotateValue.value) {
    ElMessage.warning({ message: '请输入新凭据值', offset: 60 });
    return;
  }
  submitting.value = true;
  try {
    await secretsApi.setValue(rotateTarget.value.id, { value: rotateValue.value });
    rotateValue.value = '';
    rotateVisible.value = false;
    ElMessage.success({ message: '凭据值已轮换', offset: 60 });
    await refresh();
  } catch (e) {
    // 业务失败保留输入，用户修正后可重试
    handleError(e, '轮换失败');
  } finally {
    submitting.value = false;
  }
}

/** 打开编辑元数据弹窗（仅元数据，无值） */
function openEdit(row: SecretMeta): void {
  editTarget.value = row;
  editForm.value = {
    name: row.name,
    provider: row.provider,
    metadataJson: row.metadataJson || '',
    expiresAt: isNeverExpires(row.expiresAt) ? '' : row.expiresAt,
  };
  editVisible.value = true;
}

/** 提交元数据更新（PATCH；空字段不提交 = 保持不变） */
async function submitEdit(): Promise<void> {
  if (!editTarget.value) return;
  submitting.value = true;
  try {
    await secretsApi.updateMeta(editTarget.value.id, {
      name: editForm.value.name.trim(),
      provider: editForm.value.provider.trim(),
      metadataJson: editForm.value.metadataJson.trim(),
      expiresAt: editForm.value.expiresAt
        ? new Date(editForm.value.expiresAt).toISOString()
        : null,
    });
    editVisible.value = false;
    ElMessage.success({ message: '凭据元数据已更新', offset: 60 });
    await refresh();
  } catch (e) {
    handleError(e, '更新失败');
  } finally {
    submitting.value = false;
  }
}

/** 删除凭据：确认文案明示连带后果（qa 传感器第 4 条逐字核实） */
async function removeSecret(row: SecretMeta): Promise<void> {
  try {
    await ElMessageBox.confirm(
      `确定删除凭据「${row.name}」吗？其全部授权将连带吊销，审计记录保留。此操作不可恢复。`,
      '删除确认',
      { confirmButtonText: '删除', cancelButtonText: '取消', type: 'warning' },
    );
  } catch {
    return;
  }
  try {
    await secretsApi.remove(row.id);
    ElMessage.success({ message: '凭据已删除', offset: 60 });
    await refresh();
  } catch (e) {
    handleError(e, '删除失败');
  }
}

/** 打开授权管理弹窗 */
async function openGrants(row: SecretMeta): Promise<void> {
  grantsTarget.value = row;
  grantForm.value = { subjectType: 'host', subjectId: '', operation: 'use', targetConstraint: '' };
  grantsVisible.value = true;
  await loadGrants();
}

/** 加载授权列表 */
async function loadGrants(): Promise<void> {
  if (!grantsTarget.value) return;
  grantsLoading.value = true;
  try {
    grants.value = await secretsApi.listGrants(grantsTarget.value.id);
  } catch (e) {
    handleError(e, '加载授权失败');
  } finally {
    grantsLoading.value = false;
  }
}

/** 提交新增授权（AC5：TargetConstraint 默认限定具体 host；空或 * = 不限目标，须过显式二次确认） */
async function submitGrant(): Promise<void> {
  if (!grantsTarget.value) return;
  if (!grantForm.value.subjectId.trim()) {
    ElMessage.warning({ message: '请输入主体标识（SubjectId）', offset: 60 });
    return;
  }
  const target = grantForm.value.targetConstraint.trim();
  if (!target || target === '*') {
    try {
      await ElMessageBox.confirm(
        '已选择「不限目标」：任何宿主上下文都可使用该凭据取值，将扩大泄露面。确认继续？',
        '不限目标 · 风险确认',
        { confirmButtonText: '仍要不限目标', cancelButtonText: '改为限定目标', type: 'warning' },
      );
    } catch {
      return; // 用户取消：留在表单，不落单
    }
  }
  submitting.value = true;
  try {
    const payload: CreateGrantRequest = {
      subjectType: grantForm.value.subjectType,
      subjectId: grantForm.value.subjectId.trim(),
      operation: grantForm.value.operation,
      targetConstraint: target,
    };
    await secretsApi.createGrant(grantsTarget.value.id, payload);
    grantForm.value.subjectId = '';
    grantForm.value.targetConstraint = '';
    ElMessage.success({ message: '授权已创建', offset: 60 });
    await loadGrants();
    await refresh();
  } catch (e) {
    handleError(e, '创建授权失败');
  } finally {
    submitting.value = false;
  }
}

/** AC6：空或 * = 不限目标（VaultModels.cs L113-114 语义）＝全域授权，须醒目警示 */
function isUnrestrictedTarget(target: string | null | undefined): boolean {
  const t = (target ?? '').trim();
  return t === '' || t === '*';
}

/** 吊销授权（立即生效，二次确认） */
async function revokeGrant(grant: SecretGrant): Promise<void> {
  if (!grantsTarget.value) return;
  try {
    await ElMessageBox.confirm(
      `确定吊销主体「${grant.subjectType}:${grant.subjectId}」的授权吗？吊销立即生效。`,
      '吊销授权',
      { confirmButtonText: '吊销', cancelButtonText: '取消', type: 'warning' },
    );
  } catch {
    return;
  }
  try {
    await secretsApi.revokeGrant(grantsTarget.value.id, grant.id);
    ElMessage.success({ message: '授权已吊销', offset: 60 });
    await loadGrants();
    await refresh();
  } catch (e) {
    handleError(e, '吊销授权失败');
  }
}

/** 打开详情弹窗（GET {id}，仅元数据） */
async function openDetail(row: SecretMeta): Promise<void> {
  detailVisible.value = true;
  detailLoading.value = true;
  detailMeta.value = null;
  try {
    detailMeta.value = await secretsApi.get(row.id);
  } catch (e) {
    handleError(e, '加载详情失败');
    detailVisible.value = false;
  } finally {
    detailLoading.value = false;
  }
}

/** 打开审计弹窗；secretId 传 null 查全部（AC4：支持按 secretId 过滤） */
async function openAudit(secretId: number | null): Promise<void> {
  auditSecretId.value = secretId;
  auditVisible.value = true;
  await loadAudit();
}

/** 拉取审计（后端按 secretId + limit 过滤） */
async function loadAudit(): Promise<void> {
  auditLoading.value = true;
  auditError.value = '';
  try {
    auditEvents.value = await secretsApi.audit(auditSecretId.value ?? undefined, auditLimit.value);
  } catch (e) {
    auditError.value = e instanceof Error ? e.message : '加载审计失败';
  } finally {
    auditLoading.value = false;
  }
}

onMounted(() => {
  void refresh();
});
</script>

<template>
  <div class="max-w-[980px] space-y-6">
    <!-- 操作栏 -->
    <div class="flex items-center justify-between pb-2">
      <div class="flex items-center gap-2 text-sm" style="color: var(--el-text-color-secondary)">
        <el-icon :size="14"><Lock /></el-icon>
        <span>凭据经信封加密存储；明文只在录入/轮换时提交，界面不显示任何明文或密文。</span>
      </div>
      <div class="flex gap-2">
        <el-button :icon="Refresh" @click="refresh">刷新</el-button>
        <el-button :icon="Tickets" @click="openAudit(null)">全部审计</el-button>
        <el-button type="primary" :icon="Plus" @click="openCreate">录入凭据</el-button>
      </div>
    </div>

    <!-- 首次加载：骨架屏 -->
    <el-skeleton v-if="loading && !loaded" :rows="4" animated />

    <!-- 错误提示 -->
    <el-alert
      v-if="error && !loading"
      :title="error"
      type="error"
      show-icon
      :closable="false"
    />

    <!-- 凭据列表（仅元数据） -->
    <el-table v-if="loaded" v-loading="loading" :data="items" empty-text="暂无机密凭据，点击右上角「录入凭据」开始">
      <el-table-column prop="name" label="名称" min-width="140" show-overflow-tooltip />
      <el-table-column prop="secretType" label="类型" width="100" />
      <el-table-column prop="provider" label="Provider" width="110" show-overflow-tooltip />
      <el-table-column label="状态" width="90">
        <template #default="{ row }">
          <el-tag :type="statusType(row)" size="small" disable-transitions>{{ statusText(row) }}</el-tag>
        </template>
      </el-table-column>
      <el-table-column label="过期时间" width="140">
        <template #default="{ row }">{{ expiresText(row) }}</template>
      </el-table-column>
      <el-table-column prop="rotationVersion" label="轮值" width="70" align="center" />
      <el-table-column prop="grantCount" label="授权数" width="75" align="center" />
      <el-table-column label="更新时间" width="140">
        <template #default="{ row }">{{ formatDateTime(row.updatedAt) }}</template>
      </el-table-column>
      <el-table-column label="操作" width="290" fixed="right">
        <template #default="{ row }">
          <el-button size="small" text type="primary" @click="openDetail(row)">详情</el-button>
          <el-button size="small" text type="primary" @click="openRotate(row)">轮换</el-button>
          <el-button
            size="small"
            text
            type="primary"
            :icon="Edit"
            @click="openEdit(row)"
          >
            编辑
          </el-button>
          <el-button size="small" text type="primary" @click="openGrants(row)">授权</el-button>
          <el-button size="small" text type="primary" @click="openAudit(row.id)">审计</el-button>
          <el-button
            size="small"
            text
            type="danger"
            :icon="Delete"
            @click="removeSecret(row)"
          >
            删除
          </el-button>
        </template>
      </el-table-column>
    </el-table>

    <!-- ===== 录入弹窗（明文 password；提交成功立即清 state，不落任何存储，永不回显） ===== -->
    <el-dialog
      v-model="createVisible"
      title="录入凭据"
      width="520px"
      destroy-on-close
      @closed="closeCreate"
    >
      <el-form label-width="90px">
        <el-form-item label="名称" required>
          <el-input v-model="createForm.name" placeholder="如：我的 OpenAI Key" maxlength="100" />
        </el-form-item>
        <el-form-item label="类型" required>
          <el-select v-model="createForm.secretType">
            <el-option v-for="t in SECRET_TYPES" :key="t" :label="t" :value="t" />
          </el-select>
        </el-form-item>
        <el-form-item label="Provider">
          <el-input v-model="createForm.provider" placeholder="如 openai（可空）" maxlength="100" />
        </el-form-item>
        <el-form-item label="凭据值" required>
          <el-input
            v-model="createForm.value"
            type="password"
            autocomplete="new-password"
            show-password
            placeholder="明文仅本次提交使用，不会再次显示"
            maxlength="10000"
            show-word-limit
          />
        </el-form-item>
        <el-form-item label="过期时间">
          <el-date-picker
            v-model="createForm.expiresAt"
            type="datetime"
            placeholder="留空 = 不过期"
            value-format="YYYY-MM-DDTHH:mm:ss"
          />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="closeCreate">取消</el-button>
        <el-button type="primary" :loading="submitting" @click="submitCreate">录入</el-button>
      </template>
    </el-dialog>

    <!-- ===== 轮换弹窗（同录入红线） ===== -->
    <el-dialog
      v-model="rotateVisible"
      :title="`轮换凭据值 · ${rotateTarget?.name ?? ''}`"
      width="520px"
      destroy-on-close
      @closed="closeRotate"
    >
      <el-alert
        title="旧值立即失效，使用该凭据的调用方需同步更新。"
        type="warning"
        show-icon
        :closable="false"
        class="mb-4"
      />
      <el-form label-width="90px">
        <el-form-item label="新凭据值" required>
          <el-input
            v-model="rotateValue"
            type="password"
            autocomplete="new-password"
            show-password
            placeholder="新明文仅本次提交使用，不会再次显示"
            maxlength="10000"
            show-word-limit
          />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="closeRotate">取消</el-button>
        <el-button type="primary" :loading="submitting" @click="submitRotate">轮换</el-button>
      </template>
    </el-dialog>

    <!-- ===== 编辑元数据弹窗（不含凭据值） ===== -->
    <el-dialog v-model="editVisible" :title="`编辑凭据 · ${editTarget?.name ?? ''}`" width="560px" destroy-on-close>
      <el-form label-width="90px">
        <el-form-item label="名称">
          <el-input v-model="editForm.name" maxlength="100" />
        </el-form-item>
        <el-form-item label="Provider">
          <el-input v-model="editForm.provider" maxlength="100" />
        </el-form-item>
        <el-form-item label="元数据">
          <el-input
            v-model="editForm.metadataJson"
            type="textarea"
            :rows="3"
            placeholder="JSON，如 {&quot;env&quot;:&quot;prod&quot;}（严禁放机密值）"
          />
        </el-form-item>
        <el-form-item label="过期时间">
          <el-date-picker
            v-model="editForm.expiresAt"
            type="datetime"
            placeholder="清空 = 不过期"
            value-format="YYYY-MM-DDTHH:mm:ss"
          />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="editVisible = false">取消</el-button>
        <el-button type="primary" :loading="submitting" @click="submitEdit">保存</el-button>
      </template>
    </el-dialog>

    <!-- ===== 授权管理弹窗（默认拒绝模型的显式例外） ===== -->
    <el-dialog v-model="grantsVisible" :title="`授权管理 · ${grantsTarget?.name ?? ''}`" width="720px" destroy-on-close>
      <el-alert
        title="默认拒绝：任何主体未经显式授权不可取用该凭据；每条授权即一个显式开口，吊销立即生效。"
        type="info"
        show-icon
        :closable="false"
        style="margin-bottom: 12px"
      />
      <el-table v-loading="grantsLoading" :data="grants" size="small" empty-text="尚无授权（默认拒绝，需显式开口）">
        <el-table-column prop="subjectType" label="主体类型" width="90" />
        <el-table-column prop="subjectId" label="主体标识" min-width="120" show-overflow-tooltip />
        <el-table-column prop="operation" label="操作" width="120" />
        <el-table-column label="目标约束" width="110">
          <template #default="{ row }">
            <el-tag
              v-if="isUnrestrictedTarget(row.targetConstraint)"
              type="danger"
              size="small"
              disable-transitions
            >
              全域
            </el-tag>
            <span v-else>{{ row.targetConstraint }}</span>
          </template>
        </el-table-column>
        <el-table-column label="状态" width="80">
          <template #default="{ row }">
            <el-tag :type="row.revokedAt && !isNeverExpires(row.revokedAt) ? 'danger' : 'success'" size="small" disable-transitions>
              {{ row.revokedAt && !isNeverExpires(row.revokedAt) ? '已吊销' : '生效' }}
            </el-tag>
          </template>
        </el-table-column>
        <el-table-column label="操作" width="80">
          <template #default="{ row }">
            <el-button
              v-if="!(row.revokedAt && !isNeverExpires(row.revokedAt))"
              size="small"
              text
              type="danger"
              @click="revokeGrant(row)"
            >
              吊销
            </el-button>
          </template>
        </el-table-column>
      </el-table>

      <el-divider content-position="left">新增授权</el-divider>
      <el-form inline>
        <el-form-item label="主体">
          <el-select v-model="grantForm.subjectType" style="width: 110px">
            <el-option v-for="t in SUBJECT_TYPES" :key="t" :label="t" :value="t" />
          </el-select>
        </el-form-item>
        <el-form-item>
          <el-input v-model="grantForm.subjectId" placeholder="主体标识（如 host）" style="width: 150px" />
        </el-form-item>
        <el-form-item>
          <el-select v-model="grantForm.operation" style="width: 150px">
            <el-option v-for="op in OPERATIONS" :key="op" :label="op" :value="op" />
          </el-select>
        </el-form-item>
        <el-form-item>
          <el-input
            v-model="grantForm.targetConstraint"
            placeholder="目标约束（如 api.openai.com；不限需确认）"
            style="width: 220px"
          />
        </el-form-item>
        <el-form-item>
          <el-button type="primary" :loading="submitting" :icon="Key" @click="submitGrant">创建授权</el-button>
        </el-form-item>
      </el-form>
    </el-dialog>

    <!-- ===== 详情弹窗（仅元数据；SecretRef 供 P4 消费面配置引用，可复制） ===== -->
    <el-dialog v-model="detailVisible" :title="`凭据详情 · ${detailMeta?.name ?? ''}`" width="560px" destroy-on-close>
      <el-skeleton v-if="detailLoading" :rows="3" animated />
      <template v-else-if="detailMeta">
        <el-descriptions :column="1" border size="small">
          <el-descriptions-item label="名称">{{ detailMeta.name }}</el-descriptions-item>
          <el-descriptions-item label="类型">{{ detailMeta.secretType }}</el-descriptions-item>
          <el-descriptions-item label="Provider">{{ detailMeta.provider || '—' }}</el-descriptions-item>
          <el-descriptions-item label="状态">{{ statusText(detailMeta) }}</el-descriptions-item>
          <el-descriptions-item label="过期时间">{{ expiresText(detailMeta) }}</el-descriptions-item>
          <el-descriptions-item label="轮值版本">{{ detailMeta.rotationVersion }}</el-descriptions-item>
          <el-descriptions-item label="授权数">{{ detailMeta.grantCount }}</el-descriptions-item>
          <el-descriptions-item label="创建时间">{{ formatDateTime(detailMeta.createdAt) }}</el-descriptions-item>
        </el-descriptions>
        <el-divider content-position="left">SecretRef（配置落盘引用）</el-divider>
        <div class="flex items-start gap-2">
          <code
            class="flex-1 break-all rounded px-2 py-1.5 text-xs"
            style="background-color: var(--el-fill-color-light); color: var(--el-text-color-primary)"
          >{{ detailMeta.ref || detailMeta.refId }}</code>
          <el-button size="small" @click="copyText(detailMeta.ref || detailMeta.refId)">复制</el-button>
        </div>
        <p class="mt-2 text-xs" style="color: var(--el-text-color-secondary)">
          将此引用填入需要消费该凭据的配置（P4 适配层后可用）；明文永不显示。
        </p>
      </template>
    </el-dialog>

    <!-- ===== 审计弹窗（脱敏字段直接渲染） ===== -->
    <el-dialog v-model="auditVisible" :title="auditTitle" width="860px" destroy-on-close>
      <div class="mb-3 flex items-center gap-2">
        <el-select v-model="auditLimit" style="width: 110px" @change="loadAudit">
          <el-option v-for="n in AUDIT_LIMITS" :key="n" :label="`最近 ${n} 条`" :value="n" />
        </el-select>
        <el-button v-if="auditSecretId != null" text type="primary" @click="openAudit(null)">查看全部凭据</el-button>
      </div>
      <el-alert
        v-if="auditError"
        :title="auditError"
        type="error"
        show-icon
        :closable="false"
        class="mb-3"
      />
      <el-table
        v-loading="auditLoading"
        :data="auditEvents"
        size="small"
        empty-text="暂无审计记录"
        max-height="420"
      >
        <el-table-column prop="createdAt" label="时间" width="150">
          <template #default="{ row }">{{ formatDateTime(row.createdAt) }}</template>
        </el-table-column>
        <el-table-column prop="action" label="动作" width="130" show-overflow-tooltip />
        <el-table-column prop="actor" label="发起方" width="110" show-overflow-tooltip />
        <el-table-column prop="subjectType" label="主体类型" width="90" />
        <el-table-column prop="subjectId" label="主体标识" width="100" show-overflow-tooltip />
        <el-table-column prop="target" label="目标" min-width="110" show-overflow-tooltip />
        <el-table-column label="结果" width="80">
          <template #default="{ row }">
            <el-tag :type="row.result === 'success' ? 'success' : 'danger'" size="small" disable-transitions>
              {{ row.result }}
            </el-tag>
          </template>
        </el-table-column>
        <el-table-column prop="reasonCode" label="原因码" width="130" show-overflow-tooltip />
      </el-table>
    </el-dialog>
  </div>
</template>
