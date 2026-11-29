import { test, expect } from '../../fixtures/e2e'

test('首页按功能地图打开', async ({ page }) => {
  await page.goto('/')
  await expect.poll(() => new URL(page.url()).pathname).toBe('/home')
  await expect(page.getByRole('button', { name: '首页' })).toBeVisible()
  await expect(page.getByRole('heading', { name: '常用功能' })).toBeVisible()
  await expect(page.getByRole('heading', { name: '核心看板' })).toBeVisible()
  await page.screenshot({ path: 'screenshots/e2e/home/map-reach.png', fullPage: true })
})
