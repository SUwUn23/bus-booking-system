const { chromium } = require('playwright-core');

(async () => {
  const browser = await chromium.launch({
    executablePath: 'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',
    headless: true,
    args: ['--no-sandbox', '--disable-dev-shm-usage']
  });

  const ctx = await browser.newContext({
    viewport: { width: 1440, height: 1000 },
    deviceScaleFactor: 2,
    locale: 'vi-VN'
  });
  const page = await ctx.newPage();
  page.on('console', m => { if (m.type() === 'error') console.log('CONSOLE-ERR:', m.text()); });
  page.on('pageerror', e => console.log('PAGE-ERR:', e.message));

  // đăng nhập
  await page.goto('http://127.0.0.1:5080/soat-ve/dang-nhap', { waitUntil: 'networkidle' });
  await page.fill('input[name="TenDangNhap"]', 'testsoatve');
  await page.fill('input[name="MatKhau"]', 'TestSoatVe@123');
  await Promise.all([
    page.waitForNavigation({ waitUntil: 'networkidle' }),
    page.click('button[type="submit"]')
  ]);
  console.log('URL sau đăng nhập:', page.url());

  await page.screenshot({ path: 'C:\\Users\\khuat\\WorkBuddy AI\\2026-10-23-17-29-34\\BusBooking\\screenshots\\soat-ve-desktop.png', fullPage: true });

  // mobile
  const mob = await browser.newContext({
    viewport: { width: 390, height: 844 },
    deviceScaleFactor: 2,
    isMobile: true,
    hasTouch: true,
    locale: 'vi-VN'
  });
  const mp = await mob.newPage();
  await mp.goto('http://127.0.0.1:5080/soat-ve/dang-nhap', { waitUntil: 'networkidle' });
  await mp.fill('input[name="TenDangNhap"]', 'testsoatve');
  await mp.fill('input[name="MatKhau"]', 'TestSoatVe@123');
  await Promise.all([
    mp.waitForNavigation({ waitUntil: 'networkidle' }),
    mp.click('button[type="submit"]')
  ]);
  await mp.screenshot({ path: 'C:\\Users\\khuat\\WorkBuddy AI\\2026-10-23-17-29-34\\BusBooking\\screenshots\\soat-ve-mobile.png', fullPage: true });

  // trang xác thực vé
  await page.goto('http://127.0.0.1:5080/ve/xac-thuc/5bc26ef59ab14919a067f0a800a2e8cd.BK2610286F4DE4D83B25?sig=2DF75C3AB38D2614',
    { waitUntil: 'networkidle' });
  await page.screenshot({ path: 'C:\\Users\\khuat\\WorkBuddy AI\\2026-10-23-17-29-34\\BusBooking\\screenshots\\xac-thuc-nhan-vien.png', fullPage: true });

  await browser.close();
  console.log('XONG');
})().catch(e => { console.error('LOI:', e); process.exit(1); });
