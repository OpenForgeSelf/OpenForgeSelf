<script setup lang="ts">
/**
 * Agent 登记 / 编辑表单（在 ElDialog 内展示，由 AgentHubView 控制显隐）。
 *
 * 关键设计：新增时按厂商标识写入 OAR 交互口（RuntimeId = vendor）。
 * 编辑不改已有交互口。没有内置 CLI profile 的运行时也必须有这一口，否则委派会被拒。
 */

import { computed, reactive, watch } from 'vue'
import {
  ElButton,
  ElCheckbox,
  ElInput,
  ElInputNumber,
  ElOption,
  ElSelect,
} from 'element-plus'
import type { AgentDto, AgentSaveRequest } from './http'

const props = defineProps<{
  agents: AgentDto[]
  editingId: number | null
  /** 从某条运行时点「登记」时预填名称和厂商。 */
  preset?: { name: string; vendor: string } | null
}>()

const emit = defineEmits<{
  submit: [body: AgentSaveRequest, id: number | null]
  cancel: []
}>()

/** 内置厂商可选（与 Data/Profiles/*.json 对齐）；也允许手工填其它厂商名。 */
const VENDOR_PRESETS = [
  { value: 'opencode', label: 'opencode' },
  { value: 'codex', label: 'Codex CLI' },
  { value: 'qodercli', label: 'Qoder CLI' },
  { value: 'claude', label: 'Claude Code' },
] as const

const form = reactive({
  name: '',
  vendor: '',
  kind: 'Coding',
  tagsText: '',
  defaultCwd: '',
  enabled: true,
  priority: 0,
  notes: '',
  permissionMode: 'read-only',
  timeoutSeconds: 600,
  approvalTimeoutSeconds: 120,
  maxConcurrency: 1,
  allowedCwdsText: '',
  writableCwdsText: '',
})

const isEdit = computed(() => props.editingId != null)

/** 进入编辑时回填表单。 */
watch(
  () => [props.editingId, props.preset?.name, props.preset?.vendor] as const,
  () => {
    const id = props.editingId
    if (id == null) {
      resetForm()
      if (props.preset) {
        form.name = props.preset.name
        form.vendor = props.preset.vendor
      }
      return
    }
    const a = props.agents.find((x) => x.id === id)
    if (!a) return
    form.name = a.name ?? ''
    form.vendor = a.vendor ?? ''
    form.kind = a.kind ?? 'Coding'
    form.tagsText = (a.tags ?? []).join(', ')
    form.defaultCwd = a.defaultCwd ?? ''
    form.enabled = a.enabled ?? true
    form.priority = a.priority ?? 0
    form.notes = a.notes ?? ''
    form.permissionMode = a.policy?.permissionMode ?? 'read-only'
    form.timeoutSeconds = a.policy?.timeoutSeconds ?? 600
    form.approvalTimeoutSeconds = a.policy?.approvalTimeoutSeconds ?? 120
    form.maxConcurrency = a.policy?.maxConcurrency ?? 1
    form.allowedCwdsText = (a.policy?.allowedCwds ?? []).join('\n')
    form.writableCwdsText = (a.policy?.writableCwds ?? []).join('\n')
  },
  { immediate: true },
)

function resetForm() {
  form.name = ''
  form.vendor = ''
  form.kind = 'Coding'
  form.tagsText = ''
  form.defaultCwd = ''
  form.enabled = true
  form.priority = 0
  form.notes = ''
  form.permissionMode = 'read-only'
  form.timeoutSeconds = 600
  form.approvalTimeoutSeconds = 120
  form.maxConcurrency = 1
  form.allowedCwdsText = ''
  form.writableCwdsText = ''
}

/** 文本域按行拆目录（去空行、去首尾空白）。 */
function splitLines(text: string): string[] {
  return text
    .split(/\r?\n/)
    .map((s) => s.trim())
    .filter(Boolean)
}

/** 「危险模式不许当默认」——前端也拦一道，不给用户提交后被拒的挫败感。 */
const FORBIDDEN_MODES = ['yolo', 'danger-full-access', 'dangerously-skip-permissions']

function onSubmit() {
  const name = form.name.trim()
  const vendor = form.vendor.trim()
  if (!name || !vendor) return
  if (FORBIDDEN_MODES.includes(form.permissionMode)) return

  const body: AgentSaveRequest = {
    name,
    vendor,
    kind: form.kind,
    tags: form.tagsText
      .split(',')
      .map((s) => s.trim())
      .filter(Boolean),
    enabled: form.enabled,
    priority: form.priority,
    notes: form.notes.trim() || undefined,
    defaultCwd: form.defaultCwd.trim() || undefined,
    policy: {
      permissionMode: form.permissionMode,
      timeoutSeconds: form.timeoutSeconds,
      approvalTimeoutSeconds: form.approvalTimeoutSeconds,
      maxConcurrency: form.maxConcurrency,
      allowedCwds: splitLines(form.allowedCwdsText),
      writableCwds: splitLines(form.writableCwdsText),
    },
    accessPoints: isEdit.value
      ? undefined
      : [{
          transport: 'Oar',
          runtimeId: vendor,
          mode: 'Session',
          isDefault: true,
          cancelSupported: true,
        }],
  }
  emit('submit', body, props.editingId)
}
</script>

<template>
  <div class="ok-formbox">
    <div class="ok-formbox__title">{{ isEdit ? '编辑 Agent' : '登记新 Agent' }}</div>
    <div class="ok-formbox__body">

    <div class="ok-grid2">
      <div>
        <label class="ok-flabel" for="ok-agent-name">显示名 *</label>
        <ElInput id="ok-agent-name" v-model="form.name" placeholder="例如：本机 Codex" />
      </div>
      <div>
        <label class="ok-flabel" for="ok-agent-vendor">厂商标识 *（决定用哪个 profile 预填交互口）</label>
        <ElSelect
          id="ok-agent-vendor"
          v-model="form.vendor"
          filterable
          allow-create
          default-first-option
          class="ok-field-full"
          placeholder="opencode / codex / qodercli / claude"
        >
          <ElOption v-for="v in VENDOR_PRESETS" :key="v.value" :label="v.label" :value="v.value" />
        </ElSelect>
      </div>
      <div>
        <label class="ok-flabel" for="ok-agent-kind">类型</label>
        <ElSelect id="ok-agent-kind" v-model="form.kind" class="ok-field-full">
          <ElOption value="Coding" label="Coding（写代码）" />
          <ElOption value="Generic" label="Generic（通用）" />
        </ElSelect>
      </div>
      <div>
        <label class="ok-flabel" for="ok-agent-tags">擅长标签（逗号分隔）</label>
        <ElInput id="ok-agent-tags" v-model="form.tagsText" placeholder="refactor, test, docs" />
      </div>
      <div>
        <label class="ok-flabel" for="ok-agent-cwd">默认工作目录</label>
        <ElInput id="ok-agent-cwd" v-model="form.defaultCwd" placeholder="选择 Agent 运行时的默认工作目录" />
      </div>
      <div>
        <label class="ok-flabel" for="ok-agent-priority">选路优先级（大者优先）</label>
        <ElInputNumber id="ok-agent-priority" v-model="form.priority" :min="0" class="ok-field-full" controls-position="right" />
      </div>
    </div>

    <div class="ok-formbox__sect">策略</div>
    <div class="ok-grid3">
      <div>
        <label class="ok-flabel" for="ok-agent-permission">默认权限模式</label>
        <ElSelect id="ok-agent-permission" v-model="form.permissionMode" class="ok-field-full">
          <ElOption value="read-only" label="read-only" />
          <ElOption value="workspace-write" label="workspace-write" />
          <ElOption value="accept-edits" label="accept-edits" />
        </ElSelect>
      </div>
      <div>
        <label class="ok-flabel" for="ok-agent-timeout">执行超时（秒）</label>
        <ElInputNumber id="ok-agent-timeout" v-model="form.timeoutSeconds" :min="1" class="ok-field-full" controls-position="right" />
      </div>
      <div>
        <label class="ok-flabel" for="ok-agent-approval-timeout">审批超时（秒，超时按拒绝）</label>
        <ElInputNumber id="ok-agent-approval-timeout" v-model="form.approvalTimeoutSeconds" :min="1" class="ok-field-full" controls-position="right" />
      </div>
      <div>
        <label class="ok-flabel" for="ok-agent-concurrency">并发上限</label>
        <ElInputNumber id="ok-agent-concurrency" v-model="form.maxConcurrency" :min="1" class="ok-field-full" controls-position="right" />
      </div>
      <div>
        <label class="ok-flabel" for="ok-agent-allowed-cwds">允许的工作目录（每行一个，空=仅默认目录）</label>
        <ElInput id="ok-agent-allowed-cwds" v-model="form.allowedCwdsText" type="textarea" :rows="3" />
      </div>
      <div>
        <label class="ok-flabel" for="ok-agent-writable-cwds">允许写操作的目录（每行一个，空=全禁写）</label>
        <ElInput id="ok-agent-writable-cwds" v-model="form.writableCwdsText" type="textarea" :rows="3" />
      </div>
    </div>

    <div class="ok-grid2">
      <div>
        <label class="ok-flabel" for="ok-agent-notes">备注</label>
        <ElInput id="ok-agent-notes" v-model="form.notes" placeholder="可选" />
      </div>
      <div class="ok-checkline">
        <ElCheckbox id="ok-agent-enabled" v-model="form.enabled">
          启用（启用后才可被委派选中）
        </ElCheckbox>
      </div>
    </div>

    <div class="ok-formbox__note">
      {{ isEdit
        ? '交互口沿用登记时按 profile 预填的配置，此处不展示。需要改参数模板请直接改数据根下的 Profiles 覆盖版本。'
        : '登记会按厂商标识建立 OAR 交互口，委派走这一口。本机是否已安装，到「本机 Agent」看；要自动放行再显式「授信」。' }}
    </div>
    </div>

    <div class="ok-formbox__actions">
      <ElButton type="primary" :disabled="!form.name.trim() || !form.vendor.trim()" @click="onSubmit">
        {{ isEdit ? '保存' : '登记' }}
      </ElButton>
      <ElButton @click="emit('cancel')">取消</ElButton>
    </div>
  </div>
</template>

<style>
.ok-formbox {
  display: flex;
  flex-direction: column;
  width: 100%;
  min-height: 0;
  max-height: 100%;
  box-sizing: border-box;
  background: var(--el-bg-color);
  border: 1px solid var(--el-color-primary-light-7);
  border-radius: var(--el-border-radius-base, 6px);
  padding: 16px 18px;
  margin-bottom: 14px;
}
.ok-formbox__title {
  flex-shrink: 0;
  font-size: 15px;
  font-weight: 600;
  margin-bottom: 12px;
}
.ok-formbox__body {
  flex: 1;
  min-height: 0;
  overflow-y: auto;
  padding-right: 4px;
}
.ok-formbox__sect {
  font-size: 13px;
  font-weight: 600;
  color: var(--el-text-color-regular);
  margin: 16px 0 10px;
  padding-top: 12px;
  border-top: 1px solid var(--el-border-color-lighter);
}
.ok-formbox__note {
  margin-top: 14px;
  padding: 10px 12px;
  font-size: 12px;
  line-height: 1.7;
  color: var(--el-text-color-secondary);
  background: var(--el-fill-color-light);
  border-radius: var(--el-border-radius-base, 6px);
}
.ok-formbox__actions {
  flex-shrink: 0;
  display: flex;
  justify-content: flex-end;
  gap: 10px;
  margin-top: 14px;
  padding-top: 12px;
  border-top: 1px solid var(--el-border-color-lighter);
  background: var(--el-bg-color);
}
.ok-flabel {
  display: block;
  font-size: 12px;
  color: var(--el-text-color-regular);
  margin-bottom: 5px;
}
.ok-field-full {
  width: 100%;
}
.ok-grid2 {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 12px;
}
.ok-grid3 {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 12px;
}
@media (max-width: 820px) {
  .ok-grid2,
  .ok-grid3 {
    grid-template-columns: 1fr;
  }
}
.ok-checkline {
  display: flex;
  align-items: flex-end;
  padding-bottom: 8px;
}
</style>