import { chromium } from 'playwright';
const browser = await chromium.launch();
try {
    const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });
    page.on("console", m => console.log(m.text()));
    page.on("pageerror", e => console.error(e));
    await page.goto("http://localhost:8164/");
    await page.waitForSelector("#status", { state: "detached", timeout: 60000 });
    await page.waitForTimeout(1200);
    const picker = page.waitForEvent("filechooser", { timeout: 15000 });
    await page.mouse.click(620, 26);
    const loaded = page.waitForEvent("console", { predicate: m => m.text().includes("Loaded 3 geosets"), timeout: 15000 });
    await (await picker).setFiles("GeometryDemo.mdx");
    await loaded;
} finally {
    await browser.close();
}
