import { chromium } from 'playwright';
const browser = await chromium.launch();
try {
    const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });
    page.on("console", m => console.log(m.text()));
    page.on("pageerror", e => console.error(e));
    await page.goto("http://localhost:8164/");
    await page.waitForSelector("#status", { state: "detached", timeout: 60000 });
    const button = page.getByRole("button", { name: /Open MDX/ }).first();
    await button.waitFor({ state: "attached", timeout: 20000 });
    const bounds = await button.boundingBox();
    console.log("Open MDX", bounds);
    if (!bounds) throw new Error("Open MDX button has no bounds");
    const [picker] = await Promise.all([
        page.waitForEvent("filechooser", { timeout: 15000 }),
        page.mouse.click(bounds.x + bounds.width / 2, bounds.y + bounds.height / 2)
    ]);
    console.log("Picker opened");
    await Promise.all([
        page.waitForEvent("console", { predicate: m => m.text().includes("Loaded 3 geosets"), timeout: 15000 }),
        picker.setFiles("GeometryDemo.mdx")
    ]);
    console.log("Demo opened successfully");
} catch (error) {
    for (const context of browser.contexts())
        for (const tab of context.pages())
            console.log((await tab.locator("body").ariaSnapshot()).slice(0, 1500));
    throw error;
} finally {
    await browser.close();
}
