<script setup lang="ts">
/**
 * 折叠行行首（全插件唯一的原生 <button> 宿主）
 *
 * 为什么必须原生按钮、不能用 el-button：
 *   版式契约是「行首图标槽是这一行的第一个元素」。el-button 内部必包一层 span，
 *   图标槽被推进内层，整行左缘相对一列消息的其它行右移一格，对不齐。
 *   所以这里保留原生 <button>，把交互语义收进一个组件，模板里不再散落手写按钮。
 *
 * 为什么图标槽是两个叠加的图标：
 *   默认显块类型图标，悬浮/聚焦/展开时**同一格**换成折叠箭头。
 *   箭头若作为独立元素参与排版，同样会把图标整体挤开。
 *
 * 样式契约：组件不自带布局。调用方把 aiw-think__head / aiw-tool__head / aiw-grp__head
 *   作为 class 传进来（attrs 自动落到根 button），hover / focus-visible / 间距仍由
 *   blocks.css 里那三条规则负责，视觉与迁移前完全一致。
 */
withDefaults(
  defineProps<{
    /** 当前是否展开：决定 aria-expanded 与图标槽内箭头/图标的切换 */
    open: boolean
    /** 受控主体的 id（aria-controls） */
    controls?: string
    /** 图标槽内图标那一层的附加 class（如 aiw-think__spark / aiw-tool__icon / aiw-grp__badge） */
    glyphClass?: string | string[] | Record<string, boolean>
  }>(),
  { controls: undefined, glyphClass: undefined },
)

const emit = defineEmits<{ (e: 'toggle'): void }>()
</script>

<template>
  <button type="button" :aria-expanded="open ? 'true' : 'false'" :aria-controls="controls" @click="emit('toggle')">
    <span class="aiw-ico" :class="{ 'is-open': open }">
      <span class="aiw-ico__glyph" :class="glyphClass"><slot name="glyph" /></span>
      <svg class="aiw-ico__chev" viewBox="0 0 24 24" aria-hidden="true"><path d="M7.4 8.6 12 13.2l4.6-4.6L18 10l-6 6-6-6z" fill="currentColor"/></svg>
    </span>
    <slot />
  </button>
</template>
