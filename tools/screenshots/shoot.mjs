// 予約管理ツールのスクリーンショットを撮る（業種プリセットごと）。
// 使い方: アプリを起動したまま `node shoot.mjs http://localhost:5224 yoga [full]`
//   full を付けると、予約 → 確認 → 日時の変更 → 電話予約 → メール まで全部撮る（付けないと主な画面だけ）
// 出力先: demos/booking-manager/docs/screenshots/<preset>/
// まとめて撮るときは ./shoot-all.sh（DB を消してから、プリセットを切り替えて起動し直す）
import { chromium } from 'playwright';
import { mkdir } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const baseUrl = (process.argv[2] ?? 'http://localhost:5224').replace(/\/$/, '');
const preset = process.argv[3] ?? 'yoga';
const mode = process.argv[4] ?? '';
const full = mode === 'full';
const channels = mode === 'channels'; // 外部サイト連携（美容室・整体院）
const outDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../docs/screenshots', preset);
const admin = { email: 'admin@example.com', password: 'Demo-2026!' };

await mkdir(outDir, { recursive: true });
const browser = await chromium.launch({ args: ['--lang=ja-JP'] });

const shot = async (page, name, fullPage = true) => {
  // 下に固定した「予約する」ボタンは、ページ全体を撮ると途中に写り込むので隠す
  await page.addStyleTag({ content: '.mobile-cta{display:none!important}' }).catch(() => {});
  // 写真の多い画面は JPEG にして軽くする
  const jpeg = name.endsWith('.jpg');
  await page.screenshot({ path: path.join(outDir, name), fullPage, type: jpeg ? 'jpeg' : 'png', quality: jpeg ? 78 : undefined });
  console.log(`saved ${preset}/${name}`);
};

// ---- お客さん向け（スマホ） ----
const mobile = await browser.newContext({
  viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, isMobile: true, hasTouch: true, locale: 'ja-JP',
});
const m = await mobile.newPage();
await m.goto(`${baseUrl}/`);
await m.screenshot({ path: path.join(outDir, '01-top.jpg'), type: 'jpeg', quality: 78 }); // 最初に見える画面
console.log(`saved ${preset}/01-top.jpg`);
if (full) await shot(m, '02-top-full.jpg');

// 担当を指名して予約（トップのスタッフ紹介の「〇〇を指名して予約」から）
await m.goto(`${baseUrl}/`);
await m.locator('.staff-profile a.text-link').first().click();
await m.waitForURL(/\/Book/);
await shot(m, '03-nominate.png');

// 定員のあるクラス（あれば）
await m.goto(`${baseUrl}/Book`);
const classCard = m.locator('.menu-card', { has: m.locator('.tag-accent') }).first();
if (await classCard.count() > 0) {
  if (full) await shot(m, '04-menus.jpg');
  await classCard.click();
  await m.waitForURL(/menuId=/);
  await shot(m, '05-class-seats.png');
}

let code = null;
if (full) {
  // 予約する（指名した担当で）
  await m.goto(`${baseUrl}/`);
  await m.locator('.staff-profile a.text-link').first().click();
  await m.locator('.day-chip:not(.disabled)').nth(3).click(); // 数日先（自分で変更できる期限より前）
  await m.locator('a.slot').first().click();
  await m.fill('#Input_Name', '山田 花子');
  await m.fill('#Input_Phone', '０９０－１２３４－５６７８'); // 全角で入れても半角にそろう
  await m.fill('#Input_Email', 'hanako@example.com');
  await m.fill('#Input_Note', 'はじめてです。よろしくお願いします。');
  await shot(m, '06-form.png');
  await m.getByRole('button', { name: '確認画面へ進む' }).click();
  await shot(m, '07-review.png');
  await m.getByRole('button', { name: '予約を確定する' }).click();
  await m.waitForURL(/\/Book\/Done/);
  await shot(m, '08-done.png');
  code = (await m.locator('dd.code').textContent()).trim();

  // お客さんが自分で確認・変更する
  await m.goto(`${baseUrl}/Book/Manage?code=${code}`);
  await m.fill('#Phone', '09012345678');
  await m.getByRole('button', { name: '予約を確認する' }).click();
  await m.waitForURL(/t=/);
  await shot(m, '09-manage.png');
  await m.getByRole('link', { name: '日時を変更する' }).click();
  await m.locator('.day-chip:not(.disabled):not(.selected)').nth(1).click();
  await shot(m, '10-change-slots.png');
  await m.locator('a.slot').first().click();
  await shot(m, '11-change-confirm.png');
  await m.getByRole('button', { name: '日時を変更する' }).click();
  await m.waitForURL(/\/Book\/Manage/);
  await shot(m, '12-changed.png');
}

// ---- 管理画面（パソコン） ----
const desktop = await browser.newContext({ viewport: { width: 1280, height: 860 }, deviceScaleFactor: 1, locale: 'ja-JP' });
const d = await desktop.newPage();
await d.goto(`${baseUrl}/`);
await d.screenshot({ path: path.join(outDir, '00-top-pc.jpg'), type: 'jpeg', quality: 78 });
console.log(`saved ${preset}/00-top-pc.jpg`);

await d.goto(`${baseUrl}/Admin`);
await d.fill('#Input_Email', admin.email);
await d.fill('#Input_Password', admin.password);
await d.getByRole('button', { name: 'ログイン' }).click();
await d.waitForURL(/\/Admin$/);
await shot(d, '20-admin-home.png');

if (full) {
  await d.goto(`${baseUrl}/Admin/Calendar`);
  await shot(d, '21-admin-calendar.png');
  await d.goto(`${baseUrl}/Admin/Reservations`);
  await shot(d, '22-admin-reservations.png', false);

  // 電話予約を入れる
  const inTwoDays = new Date(Date.now() + 2 * 86400000).toLocaleDateString('sv-SE', { timeZone: 'Asia/Tokyo' }); // yyyy-MM-dd
  await d.goto(`${baseUrl}/Admin/NewReservation?date=${inTwoDays}`);
  await d.locator('label.slot:not(.full)').first().click();
  await d.fill('#Input_Name', '佐々木 陽子');
  await d.fill('#Input_Phone', '080-0000-1234');
  await d.fill('#Input_Email', 'yoko@example.com');
  await d.fill('#Input_Note', 'お電話で受付。駐車場の場所をご案内済み。');
  await shot(d, '23-admin-phone-booking.png');
  await d.getByRole('button', { name: '予約を入れる' }).click();
  await d.waitForURL(/\/Admin\/Reservations/);
  await shot(d, '24-admin-phone-booked.png', false);

  // 送ったメール: お客さんが変えた「日時の変更」と、前日のリマインド
  await d.goto(`${baseUrl}/Admin/Mails?kind=Changed`);
  await shot(d, '25-admin-mail-changed.png');
  await d.goto(`${baseUrl}/Admin/Mails`);
  await d.getByRole('button', { name: /リマインドを今すぐ送る/ }).click();
  await d.waitForURL(/kind=Reminder/);
  await shot(d, '26-admin-mail-reminder.png');

  await d.goto(`${baseUrl}/Admin/Staff`);
  await shot(d, '27-admin-staff.png');
  await d.goto(`${baseUrl}/Admin/Menus`);
  await shot(d, '28-admin-menus.png');
  await d.goto(`${baseUrl}/Admin/Settings`);
  await shot(d, '29-admin-settings.png');
}

if (channels) {
  // 外部サイト連携: お試しの取り込み → 閉じる枠・要確認 → 取り込みテスト → 経路ごとの集計
  await d.goto(`${baseUrl}/Admin/Channels`);
  await d.getByRole('button', { name: /ホットペッパービューティーから予約が来たことにする/ }).click();
  await d.waitForLoadState();
  await shot(d, '30-admin-channels.png');
  const sample = (await d.locator('.log-list pre').first().textContent()) ?? '';
  await d.fill('#MailText', sample);
  await d.getByRole('button', { name: /取り込みテスト/ }).click();
  await d.locator('.preview').scrollIntoViewIfNeeded();
  await shot(d, '31-admin-import-preview.png', false);
  await d.goto(`${baseUrl}/Admin/Channels/Settings`);
  await shot(d, '32-admin-channel-settings.png');
  await d.goto(`${baseUrl}/Admin/Report`);
  await shot(d, '33-admin-report.png');
  await d.goto(`${baseUrl}/Admin/Reservations`);
  await shot(d, '34-admin-reservations-sources.png', false);
}

await browser.close();
