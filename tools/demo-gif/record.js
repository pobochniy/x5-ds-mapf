// Записывает гифку для README (docs/demo.gif): главная -> симулятор -> «Оптимизировать» -> 2D «До/После».
// Нужны поднятый демо-стенд на :8080, Google Chrome и ffmpeg. Запуск из временной папки:
//   npm i playwright-core && node <repo>/tools/demo-gif/record.js
//   ffmpeg -f concat -safe 0 -i frames.txt -vf "scale=1440:810,crop=1190:760:250:50,fps=12,\
//     scale=1000:-1:flags=lanczos,split[a][b];[a]palettegen=max_colors=192:stats_mode=diff[p];\
//     [b][p]paletteuse=dither=bayer:bayer_scale=4:diff_mode=rectangle" demo.gif
// Кадры и frames.txt пишутся в текущую папку; паузы на расчёт смены из записи вырезаются.
const { chromium } = require('playwright-core');

const W = 1440, H = 810;
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

(async () => {
  const browser = await chromium.launch({
    channel: 'chrome',
    headless: true,
    args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'],
  });
  const ctx = await browser.newContext({
    viewport: { width: W, height: H },
    deviceScaleFactor: 1,
    locale: 'ru-RU',
  });
  const page = await ctx.newPage();
  const fs = require('fs');
  fs.rmSync(process.cwd() + '/frames', { recursive: true, force: true });
  fs.mkdirSync(process.cwd() + '/frames');
  const frames = [];
  let paused = false;
  const cdp = await ctx.newCDPSession(page);
  cdp.on('Page.screencastFrame', async (f) => {
    if (paused) { await cdp.send('Page.screencastFrameAck', { sessionId: f.sessionId }).catch(() => {}); return; }
    const name = `f${String(frames.length).padStart(5, '0')}.jpg`;
    fs.writeFileSync(process.cwd() + '/frames/' + name, Buffer.from(f.data, 'base64'));
    frames.push({ name, t: f.metadata.timestamp });
    await cdp.send('Page.screencastFrameAck', { sessionId: f.sessionId }).catch(() => {});
  });
  await cdp.send('Page.startScreencast', { format: 'jpeg', quality: 90, maxWidth: W, maxHeight: H, everyNthFrame: 1 });
  page.on('console', (m) => { if (m.type() === 'error') console.log('console error:', m.text()); });

  await page.goto('http://localhost:8080/', { waitUntil: 'networkidle' });
  await sleep(3500); // hero: the message

  await page.click('#promo-run');
  await sleep(600);
  paused = true; frames.push({ gap: true });            // skip the "calculating shift" spinner
  await page.getByText('69,1').first().waitFor({ timeout: 60000 });
  await sleep(2500);
  paused = false;
  await sleep(4500); // live 3D hall, shift running

  await page.getByRole('button', { name: 'Оптимизировать выкладку' }).click();
  await sleep(500);
  paused = true; frames.push({ gap: true });
  await page.getByText('53,1').first().waitFor({ timeout: 60000 });
  await sleep(1500);
  paused = false;
  await sleep(5000); // numbers drop + explanation

  await page.getByRole('button', { name: '2D', exact: true }).click();
  await sleep(1500);
  for (let i = 0; i < 2; i++) {
    await page.getByRole('button', { name: 'До', exact: true }).click();
    await sleep(2000);
    await page.getByRole('button', { name: 'После', exact: true }).click();
    await sleep(2200);
  }
  await sleep(1000);

  await cdp.send('Page.stopScreencast');
  const end = Date.now() / 1000;
  // concat list for ffmpeg: each frame lasts until the next one
  let list = '';
  const real = frames.filter((f) => !f.gap);
  frames.forEach((fr, i) => {
    if (fr.gap) return;
    const nx = frames[i + 1];
    const dur = !nx ? end - fr.t : nx.gap ? 0.15 : nx.t - fr.t;
    list += `file 'frames/${fr.name}'\nduration ${Math.max(0.01, dur).toFixed(3)}\n`;
  });
  list += `file 'frames/${real[real.length - 1].name}'\n`;
  fs.writeFileSync(process.cwd() + '/frames.txt', list);
  console.log('frames:', frames.length);
  await ctx.close();
  await browser.close();
})().catch((e) => { console.error(e); process.exit(1); });
