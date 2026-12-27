import { chromium } from 'playwright';

const browser = await chromium.launch();
try {
    const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });
    const url = process.argv[2] ?? "http://localhost:8164/MdlVisZF/";
    const errors = [];
    const writes = [];
    page.on("pageerror", e => errors.push(e.message));
    page.on("console", m => console.log(m.text()));
    page.on("request", req => {
        if (!["GET", "HEAD"].includes(req.method())) writes.push(req.url());
    });

    async function click(name) {
        const button = page.getByRole("button", { name }).first();
        await button.waitFor({ state: "attached", timeout: 20000 });
        const bounds = await button.boundingBox();
        if (!bounds) throw new Error("No bounds for " + name);
        await page.mouse.click(bounds.x + bounds.width / 2, bounds.y + bounds.height / 2);
    }

    const loaded = () => page.waitForEvent("console", {
        predicate: m => m.text().includes("Loaded 3 geosets"), timeout: 90000
    });
    await Promise.all([loaded(), page.goto(url, { timeout: 90000 })]);
    await page.waitForSelector("#status", { state: "detached", timeout: 60000 });
    console.log("Demo loaded on startup");
    const [picker] = await Promise.all([
        page.waitForEvent("filechooser", { timeout: 15000 }),
        click(/Open MDX/)
    ]);
    await Promise.all([loaded(), picker.setFiles("GeometryDemo.mdx")]);
    console.log("Local MDX opened");
    await Promise.all([loaded(), click(/Reload demo/)]);
    if (errors.length || writes.length) throw new Error(JSON.stringify({errors, writes}));
    console.log("Demo restored at " + url);
} catch (error) {
    for (const context of browser.contexts())
        for (const tab of context.pages())
            console.log((await tab.locator("body").ariaSnapshot()).slice(0, 1500));
    throw error;
} finally {
    await browser.close();
}
