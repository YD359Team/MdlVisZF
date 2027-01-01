import { readFile } from 'node:fs/promises';
import { chromium } from 'playwright';

const browser = await chromium.launch();
try {
    const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });
    const url = process.argv[2] ?? "http://localhost:8164/MdlVisZF/";
    const errors = [];
    const writes = [];
    // AOT can run the export loop fast enough to hit Chromium's burst limit.
    // Pace the test driver while still checking each individual download.
    let lastDownload = -Infinity;
    page.on("download", () => { lastDownload = performance.now(); });
    page.on("pageerror", e => { errors.push(e.message); console.error(e); });
    page.on("console", m => console.log(m.text()));
    page.on("request", req => {
        if (!["GET", "HEAD"].includes(req.method())) writes.push(req.url());
    });

    async function click(name, pane = 0) {
        if (name instanceof RegExp && ["Export MDX copy", "PNG", "BLP", "TGA"].some(label => name.test(label))) {
            const wait = 180 - (performance.now() - lastDownload);
            if (wait > 0) await page.waitForTimeout(wait);
        }
        const button = page.getByRole("button", { name }).nth(pane);
        await button.waitFor({ state: "attached", timeout: 20000 });
        // The accessibility mirror can update before the canvas completes layout.
        await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done))));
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
    const rotateTool = page.getByRole("button",{name:/^Rotate R$/});
    const toolBox = await rotateTool.boundingBox({timeout:5000});
    if (!toolBox || toolBox.width > 40 || toolBox.width < 28) throw new Error("Missing compact Rotate button");
    const moveBox = await page.getByRole("button",{name:/^Move G$/}).boundingBox();
    const fitBox = await page.getByRole("button",{name:/^Fit view$/}).boundingBox();
    if (!moveBox || !fitBox || Math.abs(toolBox.y-fitBox.y)>3) throw new Error("Viewport tools should fit one row");
    async function readPixels(scan) {
        await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done))));
        return page.evaluate(scan, {base64:(await page.screenshot()).toString("base64"),toolBox,moveBox});
    }
    const toolbarPixels = async ({base64,toolBox:t,moveBox:m}) => {
        const bmp = await createImageBitmap(await (await fetch("data:image/png;base64,"+base64)).blob());
        const ctx = new OffscreenCanvas(bmp.width,bmp.height).getContext("2d");
        ctx.drawImage(bmp,0,0);
        function count(x,y,w,h,test) {
            const data = ctx.getImageData(x,y,w,h).data;
            let total = 0;
            for (let i=0;i<data.length;i+=4) if (test(data[i],data[i+1],data[i+2])) total++;
            return total;
        }
        const light = (r,g,b) => r>150 && g>150 && b>150;
        return {
            stroke:count(t.x+4,t.y+4,t.width-8,t.height-8,light),
            active:count(m.x,m.y,m.width,m.height,(r,g,b)=>g>180 && b>150 && r<115),
            hint:count(t.x-40,t.y+t.height+1,280,42,light)
        };
    };
    const plainTools = await readPixels(toolbarPixels);
    await page.mouse.move(toolBox.x+toolBox.width/2,toolBox.y+toolBox.height/2);
    await page.waitForTimeout(1000);
    const hoverTools = await readPixels(toolbarPixels);
    console.log("Toolbar pixels",plainTools,hoverTools);
    if (plainTools.stroke<15 || plainTools.active<300 || hoverTools.hint-plainTools.hint<40)
        throw new Error("Missing vector stroke, active tool or hover label");
    await page.mouse.move(380,350);
    const oneMesh = () => page.waitForEvent("console", {
        predicate: m => m.text().includes("Loaded 1 geosets"), timeout: 15000
    });
    async function choose(index) {
        await page.keyboard.press(index < 0 ? "End" : "Home");
        for (let i=0; i<index; i++) await page.keyboard.press("ArrowDown");
        await page.keyboard.press("Enter");
    }
    async function capture(index,ext) {
        await click(/^Model screenshot$/);
        const [file]=await Promise.all([page.waitForEvent("download",{timeout:12000}),choose(index)]);
        if (!file.suggestedFilename().endsWith("-view."+ext)) throw new Error("Unexpected screenshot filename");
        const bytes=await readFile(await file.path());
        if (ext==="webp" && bytes.toString("ascii",8,16)!=="WEBPVP8L") throw new Error("Expected lossless WebP");
        return page.evaluate(async ({ext,base64})=>{
            const image=await createImageBitmap(await (await fetch("data:image/"+ext+";base64,"+base64)).blob());
            const {width,height}=image;
            const ctx=new OffscreenCanvas(width,height).getContext("2d");
            ctx.drawImage(image,0,0);
            const data=ctx.getImageData(0,0,width,height).data;
            let visible=0;
            for(let i=3;i<data.length;i+=4) if(data[i]>0) visible++;
            return {width,height,visible,corner:data[3]};
        },{ext,base64:bytes.toString("base64")});
    }
    const cutout=await capture(0,"png");
    const whole=await capture(-1,"webp");
    if (cutout.corner || whole.corner || cutout.visible<500 || cutout.visible!==whole.visible ||
        cutout.width*cutout.height>=whole.width*whole.height)
        throw new Error("Screenshot bounds or transparency "+JSON.stringify({cutout,whole}));
    console.log("Verified transparent PNG and WebP screenshots",cutout,whole);

    async function more(index) {
        await click(/^More ›$/);
        await choose(index);
    }
    async function fbxMenu(direction,mode) {
        await more(direction==="import" ? 5 : 6);
        await choose(mode);
    }
    await click(/^New model$/);
    await page.getByRole("button",{name:/^Export MDX copy$/,disabled:false}).waitFor({state:"attached"});
    await click(/^\+ Bone$/);
    const boneName = page.getByRole("textbox").first();
    const nameBox = await boneName.boundingBox({timeout:5000});
    await page.mouse.click(nameBox.x + 14, nameBox.y + nameBox.height/2);
    await page.keyboard.press("Control+a");
    await page.keyboard.type("Helmet");
    await click(/^Parent · None/);
    await choose(-1);
    await click(/^Apply bone$/);
    const authored = await transform();
    await click(/^Chain$/);
    await page.mouse.click(390,350);
    await page.mouse.click(455,300);
    await page.keyboard.press("Escape");
    const chained = await transform();
    const tipBone = chained.indexOf("Bone.002");
    if (tipBone < 0 || chained.readInt32LE(tipBone+84)!==2 ||
        chained.readUInt32LE(chained.indexOf("PIVT")+4)!==48)
        throw new Error("Chain did not extend from previous joint");
    await click(/^Set pivot$/);
    await page.mouse.click(530,365);
    const relocated = await transform();
    if (chained.subarray(-12).equals(relocated.subarray(-12))) throw new Error("Pivot did not move");
    await click(/^Undo$/);
    if (!(await transform()).equals(chained)) throw new Error("Pivot undo failed");
    await click(/^Undo$/);
    await click(/^Undo$/);
    if (!(await transform()).equals(authored)) throw new Error("Chain undo failed");
    console.log("Verified chain placement, pivot move and undo");
    const jointOffset = authored.indexOf("Helmet");
    if (jointOffset < 0 || authored.readInt32LE(jointOffset+84)!==0 ||
        authored.readUInt32LE(authored.indexOf("PIVT")+4)!==24)
        throw new Error("Bone authoring failed");
    await click(/^Undo$/);
    if ((await transform()).includes("Helmet")) throw new Error("Bone rename undo failed");
    await click(/^Undo$/);
    if ((await transform()).includes("Bone.001")) throw new Error("Bone add undo failed");
    await click(/^Redo$/);
    await click(/^Redo$/);
    if (!(await transform()).equals(authored)) throw new Error("Bone redo differs");
    await click(/^Undo$/);
    await click(/^Undo$/);
    console.log("Verified bone creation, rename, parenting and undo/redo");
    await page.mouse.click(390,350);
    await page.keyboard.press("Shift+a");
    await choose(0);
    await page.getByRole("button",{name:/^Undo$/,disabled:false}).waitFor({state:"attached",timeout:5000});
    await checkMesh(24,12);
    await click(/^Rotate R$/);
    await click(/^Scale S$/);
    await click(/^Move G$/);
    await page.keyboard.press("Delete");
    if ((await transform()).includes("VRTX")) throw new Error("Object Delete left geometry");
    await click(/^Undo$/);
    await checkMesh(24,12);
    await click(/^Delete$/);
    if ((await transform()).includes("VRTX")) throw new Error("Toolbar Delete left geometry");
    await click(/^Undo$/);
    await checkMesh(24,12);
    console.log("Verified object Delete, toolbar tools and undo");
    // Locate the blue Z endpoint in the rendered canvas, independently of dock sizes.
    const tip = await page.evaluate(async base64 => {
        const bmp = await createImageBitmap(await (await fetch("data:image/png;base64," + base64)).blob());
        const ctx = new OffscreenCanvas(bmp.width,bmp.height).getContext("2d");
        ctx.drawImage(bmp,0,0);
        const rgba = ctx.getImageData(0,0,bmp.width,bmp.height).data;
        let x=0,y=0,n=0;
        for (let j=90;j<300;j++) for(let i=540;i<1010;i++) {
            const k = (j*bmp.width+i)*4;
            if (rgba[k]===91 && rgba[k+1]===161 && rgba[k+2]===255) { x+=i; y+=j; n++; }
        }
        if(n<100) throw new Error("Missing Z compass endpoint");
        return {x:x/n,y:y/n};
    },(await page.screenshot()).toString("base64"));
    await page.mouse.click(tip.x,tip.y);
    await page.getByRole("button",{name:/^Top ›$/}).waitFor({state:"attached",timeout:5000});
    await click(/^Fit view$/);
    await click(/^Split$/);
    await click(/^Copy mesh$/);
    await click(/^More ›$/,1);
    await choose(8);
    const component=await rightScene();
    if(component.readUInt32LE(component.indexOf("TEXS")+4)!==536) throw new Error("Missing component texture");
    await click(/^Undo$/,1);
    if((await rightScene()).readUInt32LE(component.indexOf("MTLS")+4)!==48) throw new Error("Component undo");
    console.log("Verified component transfer and undo");
    await click(/^Paste mesh$/,1);
    async function rightScene() {
        const [file] = await Promise.all([page.waitForEvent("download",{timeout:8000}),click(/^Export MDX copy$/,1)]);
        return readFile(await file.path());
    }
    const transferred = await rightScene();
    if (!transferred.includes("VRTX") || transferred.readUInt32LE(transferred.indexOf("VRTX")+4)!==24)
        throw new Error("Scene B did not receive cube");
    await click(/^Single$/);
    await click(/^Split$/);
    if (!(await rightScene()).equals(transferred)) throw new Error("Hidden scene changed");
    await click(/^Undo$/,1);
    if ((await rightScene()).includes("VRTX")) throw new Error("Scene B undo failed");
    await checkMesh(24,12);
    await page.mouse.click(815,365);
    await page.keyboard.press("Control+v");
    if (!(await rightScene()).equals(transferred)) throw new Error("Keyboard transfer failed");
    await click(/^Copy mesh$/,1);
    await page.keyboard.press("Control+c");
    await click(/^Paste mesh$/,0);
    const returned = await transform();
    if (returned.indexOf("VRTX",returned.indexOf("VRTX")+4)<0) throw new Error("Reverse transfer failed");
    await click(/^Undo$/,0);
    await checkMesh(24,12);
    const dividerX = async () => page.evaluate(async base64 => {
        const bmp = await createImageBitmap(await (await fetch("data:image/png;base64," + base64)).blob());
        const ctx = new OffscreenCanvas(bmp.width,bmp.height).getContext("2d");
        ctx.drawImage(bmp,0,0);
        const row = ctx.getImageData(0,350,bmp.width,1).data;
        const xs = [];
        for(let x=580;x<700;x++)
            if(row[x*4]===54 && row[x*4+1]===68 && row[x*4+2]===80) xs.push(x);
        if(xs.length<4) throw new Error("Missing scene divider " + JSON.stringify(xs));
        return xs[Math.floor(xs.length/2)];
    },(await page.screenshot()).toString("base64"));
    const divider = await dividerX();
    await page.mouse.move(divider,350);
    await page.mouse.down();
    await page.mouse.move(divider-48,350,{steps:6});
    await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done))));
    await page.mouse.up();
    await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done))));
    await page.mouse.move(400,350);
    const afterDrag = await dividerX();
    console.log("Rendered divider",divider,afterDrag);
    if(Math.abs(afterDrag-(divider-48)) > 2) throw new Error("Divider missed target");
    await click(/^Single$/);
    console.log("Verified compass, split, clipboard, separate undo, hide and restore");
    await click(/^\+ Add$/);
    await choose(1);
    const pair = await transform();
    const firstMesh = pair.indexOf("VRTX");
    const secondMesh = pair.indexOf("VRTX",firstMesh+4);
    if (secondMesh < 0 || pair.readUInt32LE(secondMesh+4) <= 24) throw new Error("Sphere missing after add");
    await click(/^Undo$/);
    await checkMesh(24,12);
    await click(/^Undo$/);
    await page.mouse.click(390,350,{button:"right"});
    await choose(-1);
    await checkMesh(4,2);
    await click(/^Undo$/);
    const empty = await transform();
    if (empty.includes("VRTX") || empty.includes("SEQS") || empty.readUInt32LE(empty.indexOf("GEOS")+4))
        throw new Error("New model must be empty");
    console.log("Verified new model, Shift+A, Add menu, right-click, cube, sphere, plane, undo and empty export");
    await Promise.all([oneMesh(), more(0)]);
    const [actionFile]=await Promise.all([page.waitForEvent("download",{timeout:10000}),fbxMenu("export",2)]);
    const actions=await readFile(await actionFile.path());
    if(!actions.includes("AnimationStack") || !actions.includes("Stand Spin")) throw new Error("Missing FBX actions");
    const [actionOpen]=await Promise.all([page.waitForEvent("filechooser",{timeout:10000}),fbxMenu("import",2)]);
    await Promise.all([oneMesh(),actionOpen.setFiles({name:"Actions.fbx",mimeType:"application/octet-stream",buffer:actions})]);
    const actionMdx=await transform();
    if (!["SEQS","Stand Spin","KGRT","KGTR"].every(key=>actionMdx.includes(key))) throw new Error("Missing MDX tracks");
    console.log("Verified animated FBX exchange");
    const [clipOpen]=await Promise.all([page.waitForEvent("filechooser",{timeout:10000}),fbxMenu("import",3)]);
    await clipOpen.setFiles({name:"Clips.fbx",mimeType:"application/octet-stream",buffer:actions});
    await click(/^FBX · /);
    await choose(-1);
    await click(/^Import clip$/);
    const withClip=await transform();
    if (!withClip.includes("Stand Spin 2")) throw new Error("FBX clip missing from target");
    await click(/^Undo$/);
    if (!(await transform()).equals(actionMdx)) throw new Error("FBX clip changed original model");
    console.log("Verified importing a single FBX action and undo");
    await Promise.all([oneMesh(),more(0)]);
    const [rigFile]=await Promise.all([page.waitForEvent("download",{timeout:10000}),fbxMenu("export",1)]);
    const rigData=await readFile(await rigFile.path());
    if (!["BindPose","Cluster","TransformLink","Weights"].every(key=>rigData.includes(key)))
        throw new Error("Incomplete FBX rig");
    const [rigOpen]=await Promise.all([page.waitForEvent("filechooser",{timeout:10000}),fbxMenu("import",1)]);
    await Promise.all([oneMesh(),rigOpen.setFiles({name:"Rig.fbx",mimeType:"application/octet-stream",buffer:rigData})]);
    const rigMdx=await transform();
    if (!rigMdx.includes("SKIN") || !rigMdx.includes("Cube") || rigMdx.readUInt32LE(12)!==1100)
        throw new Error("Missing FBX rig in saved MDX");
    console.log("Verified rigged FBX import, export and SKIN");
    // Reopen the two-bone cube with alternating rigid rows and deliberately low totals.
    const lowWeights = Buffer.from(rigMdx);
    const skinStart = lowWeights.indexOf("SKIN")+8;
    const skinEnd = skinStart+lowWeights.readUInt32LE(skinStart-4);
    for (let i=skinStart; i<skinEnd; i+=8) {
        lowWeights[i] = ((i-skinStart)/8)%2;
        lowWeights[i+4] = 60;
    }
    const [skinPicker] = await Promise.all([page.waitForEvent("filechooser",{timeout:15000}),click(/Open MDX/)]);
    await Promise.all([oneMesh(),skinPicker.setFiles({name:"Weights.mdx",mimeType:"application/octet-stream",buffer:lowWeights})]);
    async function downloadChecks() {
        const [file]=await Promise.all([page.waitForEvent("download",{timeout:12000}),click(/^Save report…$/)]);
        if (!file.suggestedFilename().endsWith("-checks.txt")) throw new Error("Missing check report name");
        return readFile(await file.path(),"utf8");
    }
    await more(10);
    const checksText=await downloadChecks();
    if (!checksText.includes("G0 · ") || !checksText.includes("Sum 60 of 255") ||
        !checksText.includes("Sampled bounds")) throw new Error("Missing binding evidence or bounds");
    await page.getByRole("button",{name:/^Export MDX copy$/,disabled:true}).waitFor({state:"attached",timeout:5000});
    await click(/^G0 · Weight total · /);
    await click(/^Normalize$/);
    await click(/^Object$/);
    console.log("Verified text report, selection of flagged weights and targeted normalization");
    const normalized = await transform();
    for (let i=skinStart; i<skinEnd; i+=8)
        if (normalized[i]!==lowWeights[i] || normalized[i+4]!==255) throw new Error("Normalize changed a bone or missed a row");
    await click(/^Weight Paint ›$/);
    await choose(0);
    await page.getByRole("button",{name:/^Stop painting$/}).waitFor({state:"attached",timeout:5000});
    await page.mouse.move(230,185);
    await page.keyboard.down("Shift");
    await page.mouse.down();
    await page.keyboard.up("Shift");
    for (let row=0; row<10; row++) {
        const x = row%2 ? 230 : 770;
        await page.mouse.move(x,185+row*48);
        await page.mouse.move(x,233+row*48);
    }
    await page.mouse.up();
    await page.keyboard.press("Escape");
    const smoothed = await transform();
    let blendedRows = 0;
    for (let i=skinStart; i<skinEnd; i+=8) {
        if (smoothed[i+4]+smoothed[i+5]!==255) throw new Error("Invalid weight sum after smoothing");
        if (smoothed[i+5]>0) blendedRows++;
    }
    if (!blendedRows) throw new Error("Shift-drag did not blend neighboring weights");
    await click(/^Undo$/);
    if (!(await transform()).equals(normalized)) throw new Error("HD smoothing undo changed normalized skin");
    await click(/^Undo$/);
    // A reopened local MDX disables export as soon as its last edit is undone.
    const cleanFile = () => page.getByRole("button",{name:/Export MDX copy/,disabled:true})
        .waitFor({state:"attached",timeout:5000});
    await cleanFile();
    await click(/^Redo$/);
    if (!(await transform()).equals(normalized)) throw new Error("Normalization redo changed the exported SKIN");
    await click(/^Undo$/);
    await cleanFile();
    console.log("Verified HD normalization, Shift-drag smoothing, export, undo to clean and byte-exact redo");
    await Promise.all([oneMesh(), more(0)]);
    const [fbxFile]=await Promise.all([page.waitForEvent("download",{timeout:10000}),fbxMenu("export",0)]);
    const fbx=await readFile(await fbxFile.path());
    if (!fbx.includes("Kaydara FBX Binary")) throw new Error("Missing FBX header");
    const [fbxOpen]=await Promise.all([page.waitForEvent("filechooser",{timeout:10000}),fbxMenu("import",0)]);
    await Promise.all([oneMesh(),fbxOpen.setFiles({name:"Cube.fbx",mimeType:"application/octet-stream",buffer:fbx})]);
    await checkSolid();
    console.log("Verified browser FBX exchange");
    await Promise.all([oneMesh(), more(0)]);
    await checkSolid();
    await click(/^Grid: Z = 0$/);
    async function studioFrame() {
        await page.mouse.move(14,32);
        await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done))));
        return (await page.screenshot({clip:{x:220,y:200,width:560,height:470}})).toString("base64");
    }
    const contact = await studioFrame();
    await more(2);
    const plain = await studioFrame();
    const shadowPixels = await page.evaluate(async ([a,b]) => {
        const pixels = async png => {
            const bmp = await createImageBitmap(await (await fetch("data:image/png;base64,"+png)).blob());
            const ctx = new OffscreenCanvas(bmp.width,bmp.height).getContext("2d");
            ctx.drawImage(bmp,0,0);
            return ctx.getImageData(0,0,bmp.width,bmp.height).data;
        };
        const before=await pixels(a), after=await pixels(b);
        let count=0;
        for(let i=0;i<before.length;i+=4)
            if (after[i+2]-before[i+2]>3 && after[i+1]>before[i+1]) count++;
        return count;
    },[contact,plain]);
    if (shadowPixels < 100) throw new Error("Missing soft contact shadow " + shadowPixels);
    console.log("Verified studio contact shadow pixels",shadowPixels);
    await more(2);
    await click(/^Grid: Base$/);
    await click(/^Grid: Off$/);
    await page.getByRole("button", {name:/^Grid: Z = 0$/}).waitFor({state:"attached",timeout:5000});
    const options = page.getByRole("option");
    const first = await options.nth(0).boundingBox({timeout:5000});
    const second = await options.nth(1).boundingBox({timeout:5000});
    if (!first || !second || Math.abs(second.y - first.y - first.height) > 0.5)
        throw new Error("Gap between clip rows " + JSON.stringify({first,second}));
    await page.mouse.dblclick(second.x + 12, second.y + 1);
    await page.getByRole("button", {name:/^Pause$/}).waitFor({state:"attached",timeout:5000});
    await page.getByRole("button", {name:/^Stand Spin/}).waitFor({state:"attached",timeout:5000});
    await click(/^Pause$/);
    await page.mouse.click(first.x + 12, first.y + first.height - 1);
    await page.getByRole("button", {name:/^Stand ›/}).waitFor({state:"attached",timeout:5000});
    console.log("Verified contiguous animation rows and double-click playback");
    await click(/^Bones$/);
    await page.getByRole("button", {name: /^Hide bones$/}).waitFor({state:"attached",timeout:5000});
    await click(/^Play$/);
    await click(/^Stand.*$/);
    await page.getByRole("button",{name:/Stand Spin/}).waitFor({ state:"attached",timeout:5000 });
    await page.waitForFunction(() => Number(document.querySelector('[role="slider"]')?.getAttribute("aria-valuenow")) > 100,
        null, {timeout: 5000});
    await click(/^Pause$/);
    await page.getByRole("button", {name: /^Play$/}).waitFor({state:"attached",timeout:5000});
    await click(/^Stand Spin/);
    await page.getByRole("button", {name:/^Stand ›/}).waitFor({state:"attached",timeout:5000});
    if (await page.getByRole("button",{name:/^Pause$/}).count()) throw new Error("Paused switch restarted playback");
    console.log("Verified grid modes, playing and paused clip changes");
    const slider = page.getByRole("slider").first();
    await slider.waitFor({state:"attached",timeout:10000});
    const rail = await slider.boundingBox();
    if (!rail || rail.width < 200) throw new Error("Timeline unavailable");
    await page.mouse.move(rail.x + 8, rail.y + rail.height/2);
    await page.mouse.down();
    await page.mouse.move(rail.x + rail.width/2, rail.y + rail.height/2, {steps: 4});
    await page.mouse.up();
    await page.waitForFunction(() => Math.abs(Number(document.querySelector('[role="slider"]')?.getAttribute("aria-valuenow")) - 800) < 20,
        null, {timeout: 5000});
    await click(/^Clips$/);
    await click(/^Clips$/);
    await page.mouse.click(rail.x + rail.width/2, rail.y + rail.height/2);
    async function seekKey(key, expected) {
        await page.keyboard.press(key);
        await page.waitForFunction(value => Number(document.querySelector('[role="slider"]')?.getAttribute("aria-valuenow")) === value,
            expected, {timeout: 5000});
    }
    await seekKey("Home",0);
    await seekKey("ArrowRight",40);
    await seekKey("Control+ArrowRight",800);
    await seekKey("End",1600);
    await seekKey("Control+ArrowLeft",800);
    console.log("Verified ZF timeline scrub, keyboard, markers and clips panel controls");
    await click(/^Rest$/);
    const [cubeFile] = await Promise.all([
        page.waitForEvent("download", {timeout:15000}), click(/Export MDX copy/)
    ]);
    const cube = await readFile(await cubeFile.path());
    if (!["MDLX","SEQS","BONE","PIVT","KGTR","KGRT"].every(tag => cube.includes(tag)))
        throw new Error("Missing cube animation data");
    await click(/^Hide bones$/);
    await click(/^Clips$/);
    await click(/^Vertices$/);
    await click(/^Object$/);
    await click(/^Bind bone ›$/);
    await choose(0);
    const bound = await transform();
    if (bound.readUInt32LE(bound.indexOf("MATS")+8) !== 0) throw new Error("Bind to root failed");
    await click(/^Undo$/);
    if (!(await transform()).equals(cube)) throw new Error("Undo did not restore original weights");
    console.log("Verified rigid bone binding and byte-exact undo");
    await click(/^Bind nearest$/);
    const autoBound = await transform();
    const autoStart = autoBound.indexOf("GNDX")+8;
    if (autoBound.subarray(autoStart,autoStart+24).filter(v=>v!==0).length!==12)
        throw new Error("Nearest pivot binding failed");
    await click(/^Undo$/);
    if (!(await transform()).equals(cube)) throw new Error("Auto bind history failed");
    console.log("Verified nearest binding and undo");
    await click(/^Vertices$/);
    await click(/^All$/);
    await click(/^100% ›$/);
    await choose(-1);
    await click(/^Bind vertices ›$/);
    await choose(0);
    const blend = await transform();
    const groups = blend.indexOf("MTGC");
    const matrices = blend.indexOf("MATS");
    if (groups < 0 || matrices < 0 || blend.readUInt32LE(groups+4)!==2 || blend.readUInt32LE(groups+12)!==2 ||
        blend.readUInt32LE(matrices+4)!==3 || blend.readUInt32LE(matrices+16)!==0)
        throw new Error("Classic equal blend missing");
    await click(/^Undo$/);
    if (!(await transform()).equals(cube)) throw new Error("Weight undo changed the mesh");
    console.log("Verified vertex weight assignment, export and undo");
    await click(/^Use orthographic$/);
    await page.getByRole("button",{name:/^Ortho ›$/}).waitFor({state:"attached",timeout:5000});
    await click(/^Use perspective$/);
    await click(/^Persp ›$/);
    await page.getByRole("button",{name:/^Use perspective$/}).waitFor({state:"attached",timeout:5000});
    console.log("Verified perspective switch and orthographic axis snapping");
    await click(/^Front ›$/);
    await click(/^Right ›$/);
    await click(/2 Edge/);
    const edgeButton = await page.getByRole("button",{name:/2 Edge/}).boundingBox();
    const cx = rail.x + rail.width/2;
    const cy = (rail.y + edgeButton.y + edgeButton.height + 2)/2;
    await click(/^Weight Paint ›$/);
    await choose(0);
    await page.getByRole("button",{name:/^Stop painting$/}).waitFor({state:"attached",timeout:5000});
    const brushX = cx - (rail.y-cy)*0.537;
    await page.mouse.move(brushX,cy-(rail.y-cy)*0.85);
    await page.mouse.down();
    await page.mouse.move(brushX,cy+(rail.y-cy)*0.85,{steps:5});
    await page.mouse.up();
    await page.keyboard.press("Escape");
    const painted = await transform();
    const groupStart = painted.indexOf("GNDX")+8;
    const paintedCount = painted.subarray(groupStart,groupStart+24).filter(v=>v!==0).length;
    if (paintedCount!==12) throw new Error("Expected 12 painted cube rows, got "+paintedCount);
    await click(/^Undo$/);
    if (!(await transform()).equals(cube)) throw new Error("Brush stroke was not atomic");
    console.log("Verified weight paint through seams and single undo");
    await click(/^X-ray$/);
    await click(/^Weight Paint ›$/);
    await choose(0);
    await page.getByRole("button",{name:/^Stop painting$/}).waitFor({state:"attached",timeout:5000});
    await page.mouse.move(brushX,cy-(rail.y-cy)*0.85);
    await page.mouse.down();
    await page.mouse.move(brushX,cy+(rail.y-cy)*0.85,{steps:5});
    await page.mouse.up();
    await page.keyboard.press("Escape");
    const visiblePaint = await transform();
    if (visiblePaint.subarray(groupStart,groupStart+24).filter(v=>v!==0).length!==6)
        throw new Error("Depth brush did not isolate the visible half");
    await click(/^Undo$/);
    await click(/^Visible$/);
    console.log("Verified depth brush on projected coincident vertices");
    async function checkMesh(vertices, triangles) {
        const bytes = await transform();
        const n = bytes.readUInt32LE(bytes.indexOf("VRTX")+4);
        const t = bytes.readUInt32LE(bytes.indexOf("PVTX")+4)/3;
        if (n!==vertices || t!==triangles) throw new Error("Expected " + vertices + "/" + triangles +
            " but exported " + n + "/" + t);
    }
    const edgeReady = disabled => page.getByRole("button",{name:/^Edge loop$/,disabled})
        .waitFor({state:"attached",timeout:5000});
    await page.mouse.click(cx,cy);
    await click(/^Shrink selection$/);
    await page.getByRole("button",{name:/^Cut seam$/,disabled:true}).waitFor({state:"attached",timeout:5000});
    await page.mouse.click(cx,cy);
    await click(/^Cut seam$/);
    await checkMesh(26,12);
    await click(/^Undo$/);
    if (!(await transform()).equals(cube)) throw new Error("Seam changed the original cube after Undo");
    // Pick a side near its midpoint, not a coincident corner or the interior diagonal.
    await page.mouse.click(brushX,cy);
    await edgeReady(false);
    await click(/^Edge slide$/);
    if (!(await transform("2","5","Escape")).equals(cube)) throw new Error("Cancelling slide changed the cube");
    await page.mouse.click(brushX,cy);
    const slid = await transform("g","g","2","5","Enter");
    const cornerTable = slid.indexOf("VRTX")+8;
    let slideCount = 0;
    for (let i=0;i<24*3;i++) {
        const offset = cornerTable+i*4;
        const distance = Math.abs(slid.readFloatLE(offset)-cube.readFloatLE(offset));
        if (distance!==0 && distance!==8) throw new Error("Slide did not follow the side of the quad");
        if (distance) slideCount++;
    }
    if (slideCount!==2) throw new Error("Expected two moved edge endpoints, got "+slideCount);
    await click(/^Undo$/);
    if (!(await transform()).equals(cube)) throw new Error("Slide undo changed mesh data");
    console.log("Verified edge slide shortcut, numeric percentage, cancel and undo");
    await page.mouse.click(brushX,cy);
    await edgeReady(false);
    await page.keyboard.press("Shift+r");
    await edgeReady(true);
    await page.keyboard.press("Delete");
    await checkMesh(24,10);
    await click(/^Undo$/);
    await page.mouse.click(brushX,cy);
    await edgeReady(false);
    await click(/^Edge loop$/);
    await edgeReady(true);
    await page.keyboard.press("Delete");
    await checkMesh(24,10);
    await click(/^Undo$/);
    console.log("Verified edge loop, ring, shrink and seam undo");
    await page.mouse.click(cx,cy);
    await page.keyboard.press("Delete");
    await checkMesh(24,10);
    await click(/^Undo$/);
    await click(/3 Face/);
    await page.mouse.click(cx+52,cy+48);
    await page.keyboard.press("]");
    await page.keyboard.press("Delete");
    await checkMesh(24,10);
    await click(/^Undo$/);
    console.log("Verified one-step face growth across the indexed diagonal");
    await page.mouse.click(cx+52,cy+48);
    await page.keyboard.press("l");
    await page.keyboard.press("Delete");
    await checkMesh(24,10);
    await click(/^Undo$/);
    await page.mouse.click(cx+52,cy+48);
    await click(/^Split faces Y$/);
    await checkMesh(26,12);
    await click(/^Undo$/);
    await page.mouse.click(cx+52,cy+48);
    await page.keyboard.press("u");
    await checkMesh(26,12);
    await click(/^Undo$/);
    await click(/^Done$/);
    if (!(await transform()).equals(cube)) throw new Error("UV seam did not undo in one step");
    console.log("Verified linked face selection, boundary split and planar UV projection");
    await page.mouse.click(cx+52,cy+48);
    await click(/^Select linked L$/);
    await click(/^Selection mask$/);
    await click(/^Weight Paint ›$/);
    await choose(0);
    await page.getByRole("button",{name:/^Stop painting$/}).waitFor({state:"attached",timeout:5000});
    await page.mouse.move(brushX,cy-(rail.y-cy)*0.85);
    await page.mouse.down();
    await page.mouse.move(brushX,cy+(rail.y-cy)*0.85,{steps:5});
    await page.mouse.up();
    await page.keyboard.press("Escape");
    const masked = await transform();
    const maskStart = masked.indexOf("GNDX")+8;
    const paintedRows = masked.subarray(maskStart,maskStart+24).filter(v=>v!==0);
    if (paintedRows.length !== 2) throw new Error("Expected two selected corners, got "+paintedRows.length);
    await click(/^Undo$/);
    await click(/^Selection mask$/);
    if (!(await transform()).equals(cube)) throw new Error("Weight paint mask history");
    console.log("Verified X-ray weight brush constrained to the linked top face");
    await click(/3 Face/);
    await page.mouse.click(cx+52,cy+48);
    await page.keyboard.down("Shift");
    await page.mouse.click(cx-52,cy-48);
    await page.keyboard.up("Shift");
    await click(/^Inset I$/);
    await choose(1);
    await checkMesh(28,20);
    await click(/^Extrude E$/);
    await checkMesh(32,28);
    await click(/^Undo$/);
    await click(/^Undo$/);
    if (!(await transform()).equals(cube)) throw new Error("Inset and extrusion did not undo cleanly");
    console.log("Verified inset, retained face selection and extrusion");
    await click(/3 Face/);
    await page.mouse.click(cx+52,cy+48);
    await page.keyboard.down("Shift");
    await page.mouse.click(cx-52,cy-48);
    await page.keyboard.up("Shift");
    await click(/^Individual$/);
    await checkMesh(30,24);
    await click(/^Undo$/);
    await click(/3 Face/);
    await page.mouse.click(cx+52,cy+48);
    await page.keyboard.down("Shift");
    await page.mouse.click(cx-52,cy-48);
    await page.keyboard.up("Shift");
    await page.keyboard.press("e");
    await checkMesh(28,20);
    await click(/^Undo$/);
    await click(/3 Face/);
    await page.mouse.click(cx+52,cy+48);
    await page.keyboard.press("Shift+d");
    await checkMesh(27,13);
    await click(/^All$/);
    await click(/^Weld$/);
    await checkMesh(24,12);
    await click(/^Undo$/);
    await click(/^Undo$/);
    await click(/3 Face/);
    await page.mouse.click(cx+52,cy+48);
    await page.keyboard.press("Shift+d");
    await click(/^Merge M$/);
    await checkMesh(25,12);
    await click(/^Undo$/);
    await click(/^Undo$/);
    if (!(await transform()).equals(cube)) throw new Error("Mesh edits did not undo to original cube");
    await click(/^Object$/);
    await click(/^UV$/);
    await click(/^UV corners$/);
    await click(/^UV stretch$/);
    const uvDock = await page.getByRole("button",{name:/^Done$/}).boundingBox();
    await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done))));
    const corner = await page.evaluate(async ({base64,dock})=>{
        const bmp=await createImageBitmap(await (await fetch("data:image/png;base64,"+base64)).blob());
        const ctx=new OffscreenCanvas(bmp.width,bmp.height).getContext("2d");
        ctx.drawImage(bmp,0,0);
        const data=ctx.getImageData(0,0,bmp.width,bmp.height).data;
        let green=0, found;
        for (let y=Math.ceil(dock.y+dock.height+16);y<bmp.height-20;y++) {
            for (let x=Math.floor(dock.x);x<bmp.width;x++) {
                const i=4*(y*bmp.width+x);
                if (data[i]<60 && data[i+1]>130 && data[i+2]<155) green++;
                if (!found && data[i]===90 && data[i+1]===220 && data[i+2]===246) found={x,y};
            }
        }
        return {...found,green};
    },{base64:(await page.screenshot()).toString("base64"),dock:uvDock});
    if (!corner.x || corner.green<1000) throw new Error("Missing UV corner or stretch display "+JSON.stringify(corner));
    await page.mouse.move(corner.x+2,corner.y+2);
    await page.mouse.down();
    await page.mouse.move(corner.x+14,corner.y+2,{steps:4});
    await page.mouse.up();
    const cornerEdit = await transform();
    const uvOffset = cube.indexOf("UVBS")+8;
    let changedRows = 0;
    for (let i=0;i<24;i++) {
        const pos=uvOffset+8*i;
        if (cornerEdit.readFloatLE(pos)!==cube.readFloatLE(pos)) changedRows++;
    }
    if (changedRows!==1) throw new Error("UV drag crossed a seam or missed a corner: "+changedRows);
    await click(/^Undo$/);
    await click(/^UV stretch$/);
    await click(/^UV corners$/);
    await click(/^Object$/);
    if (!(await transform()).equals(cube)) throw new Error("Corner undo changed source data");
    console.log("Verified UV stretch overlay and isolated corner drag on stacked islands");
    await click(/^UV layout$/);
    await choose(0);
    const atlas = await transform();
    const tex0 = atlas.indexOf("UVBS")+8;
    if (atlas.readFloatLE(tex0) < .009 || atlas.readFloatLE(tex0+8) > .34)
        throw new Error("Cube islands were not packed");
    await click(/^Undo$/);
    await click(/^UV layout$/);
    await choose(-1);
    await page.getByRole("button",{name:/^• 3 Face$/}).waitFor({state:"attached",timeout:5000});
    const overlapMove = await transform("g","x","1","Enter");
    const startXYZ = overlapMove.indexOf("VRTX")+8;
    for (let i=0; i<24; i++) {
        const pos = startXYZ+12*i;
        if (overlapMove.readFloatLE(pos) !== cube.readFloatLE(pos)+1)
            throw new Error("Overlap inspection missed a stacked cube face");
    }
    await click(/^Undo$/);
    console.log("Verified selection of overlapping UV faces on all six sides");
    const layout = await page.getByRole("button",{name:/^UV layout$/}).boundingBox();
    await page.mouse.click(layout.x + 30,layout.y + 120);
    await page.getByRole("button",{name:/^• 3 Face$/}).waitFor({state:"attached",timeout:5000});
    await page.keyboard.press("Delete");
    await checkMesh(24,10);
    await click(/^Undo$/);
    await click(/^Done$/);
    await click(/^Object$/);
    if (!(await transform()).equals(cube)) throw new Error("Island selection changed source UVs");
    console.log("Verified UV packing and island selection synchronized with the viewport");
    await click(/^Top ›$/);
    await click(/^Clips$/);
    console.log("Verified orthographic views, edge deletion, face picking, extrusion, duplication and merge");
    const [reopen] = await Promise.all([
        page.waitForEvent("filechooser", {timeout:15000}), click(/Open MDX/)
    ]);
    await Promise.all([oneMesh(), reopen.setFiles({
        name: "Cube.mdx", mimeType: "application/octet-stream", buffer: cube
    })]);
    await checkSolid();
    console.log("Verified cube creation, playback controls, export and reopen");
    const outOfOrder = Buffer.from(cube);
    const moveStart = cube.indexOf("KGTR")+16;
    cube.copy(outOfOrder,moveStart,moveStart+16,moveStart+32);
    cube.copy(outOfOrder,moveStart+16,moveStart,moveStart+16);
    const [orderPicker]=await Promise.all([page.waitForEvent("filechooser",{timeout:15000}),click(/Open MDX/)]);
    await Promise.all([oneMesh(),orderPicker.setFiles({name:"Unordered.mdx",mimeType:"application/octet-stream",buffer:outOfOrder})]);
    await more(10);
    if (!(await downloadChecks()).includes("Node #0 · KGTR · local · out of order"))
        throw new Error("Missing unordered key in report");
    await click(/^Sort keys$/);
    if (!(await transform()).equals(cube)) throw new Error("Sorting did not restore the animated cube");
    await click(/^Undo$/);
    await page.getByRole("button",{name:/^Sort keys$/}).waitFor({state:"attached",timeout:5000});
    await page.getByRole("button",{name:/^Export MDX copy$/,disabled:true}).waitFor({state:"attached",timeout:5000});
    console.log("Verified unordered animation diagnostics, stable sort and undo");
    const [picker] = await Promise.all([
        page.waitForEvent("filechooser", { timeout: 15000 }),
        click(/Open MDX/)
    ]);
    const model = await readFile("GeometryDemo.mdx");
    const end = model.indexOf("ZFTX");
    const modern = Buffer.from(model.subarray(0, end));
    modern.writeUInt32LE(1200, 12);
    if (end < 0) throw new Error("Missing synthetic texture fixtures");
    await Promise.all([loaded(), picker.setFiles({
        name: "Modern1200.mdx", mimeType: "application/octet-stream", buffer: modern
    })]);
    async function checkSolid() {
        await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done))));
        const shot = await page.screenshot();
        const count = await page.evaluate(async base64 => {
            const bitmap = await createImageBitmap(await (await fetch("data:image/png;base64," + base64)).blob());
            const ctx = new OffscreenCanvas(bitmap.width, bitmap.height).getContext("2d");
            ctx.drawImage(bitmap, 0, 0);
            const px = ctx.getImageData(20,170,780,530).data;
            let n = 0;
            for (let i=0; i<px.length; i+=4)
                if (px[i]>=70 && px[i+1]-px[i]===10 && px[i+2]-px[i]===22) n++;
            return n;
        }, shot.toString("base64"));
        if (count < 5000) throw new Error("Missing solid geometry " + count);
        console.log("Solid pixels",count);
    }
    await checkSolid();
    console.log("MDX 1200 rendered without embedded images");
    await more(10);
    const offlineReport=await downloadChecks();
    if (!offlineReport.includes("T0 · Unresolved · Textures\\Crystal.blp") ||
        !offlineReport.includes("T1 · Replaceable · #1 Team color"))
        throw new Error("Missing texture or replaceable status");
    await click(/^Textures · 1$/);
    await click(/^T0 · Unresolved$/);
    await page.getByRole("button",{name:/^Load texture…$/}).waitFor({state:"attached",timeout:5000});
    // Synthetic 8x8 raw BGRA JPEG BLP1 stored at textures/CRYSTAL.blp.
    const pack = Buffer.from("UEsDBBQAAAAIAIgCnF2LVBNxNgEAAAICAAAUAAAAdGV4dHVyZXMvQ1JZU1RBTC5ibHBz8gkwZIACDiiGARZGBorAP8q0M6QA8f8b/98x8Dmm5CelgvlAkdsMzgyMFIL/BxhEOICe5WBxFmTwFWSIFGTwFmT4f4RBnoGBkRWiBuYMRiZmFlY2dg5OLm6ggq0CDEyMzMxMLMysrCwsQNlaoDwDiyCrkKKhI5twYCK7UqGIUePEhRzKThsPigZd/KBinFTUxMklJi4hKaWqpq6hqWViamZuYWnl7OLq5u7h6RUcEhoWHhEZlZySmpaekZlVXFJaVl5RWdXc0trW3tHZNWnylKnTps+YOWvR4iVLly1fsXLVps1btm7bvmPnrkOHjxw9dvzEyVOXLl+5eu36jZu3Hj56/OTps+cvXr76+Onzl6/fvv/4+ev/LQY+FmcGX4ZIBm8GBnuGf9avf95f/5Jp//6u/zcBUEsBAhQDFAAAAAgAiAKcXYtUE3E2AQAAAgIAABQAAAAAAAAAAAAAAIABAAAAAHRleHR1cmVzL0NSWVNUQUwuYmxwUEsFBgAAAAABAAEAQgAAAGgBAAAAAA==","base64");
    const [packs] = await Promise.all([page.waitForEvent("filechooser",{timeout:15000}),more(1)]);
    await packs.setFiles({name:"Art.zip",mimeType:"application/zip",buffer:pack});
    await page.getByRole("button",{name:/ZIP 1\/1/}).waitFor({state:"attached",timeout:10000});
    await more(10);
    if (!(await downloadChecks()).includes("T0 · Texture ZIP · Textures\\Crystal.blp"))
        throw new Error("Texture ZIP source missing");
    await click(/^Close$/);
    console.log("Verified texture sources, replaceable slots, outliner navigation and JPEG BLP from ZIP");
    await click(/^Detach$/);
    await checkSolid();
    await Promise.all([loaded(), more(-1)]);
    // The tree mirror has semantic nodes without layout boxes. Pick the actual
    // rendered teal crystal, whose projected octahedron is convex.
    await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done))));
    const shot = await page.screenshot();
    const target = await page.evaluate(async base64 => {
        const bitmap = await createImageBitmap(await (await fetch("data:image/png;base64," + base64)).blob());
        const canvas = new OffscreenCanvas(bitmap.width, bitmap.height);
        const ctx = canvas.getContext("2d");
        ctx.drawImage(bitmap, 0, 0);
        const pixels = ctx.getImageData(0, 0, bitmap.width, bitmap.height).data;
        let x = 0, y = 0, n = 0;
        for (let row = 210; row < bitmap.height; row++) {
            for (let col = 15; col < bitmap.width * 0.67; col++) {
                const i = (row * bitmap.width + col) * 4;
                if (pixels[i+1] > 130 && pixels[i+1] - pixels[i] > 60 &&
                    Math.abs(pixels[i+1] - pixels[i+2]) < 25) {
                    x += col; y += row; n++;
                }
            }
        }
        if (n < 4000) throw new Error("Too few textured pixels in the viewport");
        return { x: x/n, y: y/n, n };
    }, shot.toString("base64"));
    console.log("Projected G0", target);
    await page.mouse.click(target.x, target.y);
    await page.getByRole("button", { name: /^Move$/, disabled: false }).waitFor({state:"attached",timeout:5000});
    const outlinePixels = await readPixels(async ({base64}) => {
        const bmp = await createImageBitmap(await (await fetch("data:image/png;base64,"+base64)).blob());
        const ctx = new OffscreenCanvas(bmp.width,bmp.height).getContext("2d");
        ctx.drawImage(bmp,0,0);
        const data = ctx.getImageData(20,180,750,500).data;
        let amber=0;
        for (let i=0;i<data.length;i+=4)
            if (data[i]===255 && data[i+1]===183 && data[i+2]===55) amber++;
        return amber;
    });
    if (outlinePixels<300) throw new Error("Missing selection outline "+outlinePixels);
    console.log("Verified visible selection outline",outlinePixels);
    await click(/View: Textured/);
    await checkSolid();
    await click(/View: Solid/);
    const [texture] = await Promise.all([page.waitForEvent("filechooser", {timeout:15000}), click(/Load texture/)]);
    const dds = Buffer.alloc(136);
    dds.write("DDS ");
    dds[4] = 124;
    dds[12] = dds[16] = 4;
    dds[76] = 32;
    dds[80] = 4;
    dds.write("DXT1", 84);
    dds.writeUInt16LE(0xf81f, 128);
    await texture.setFiles({name:"Preview.dds", mimeType:"application/octet-stream", buffer:dds});
    await page.getByRole("button",{name:/View: Textured/}).waitFor({state:"attached",timeout:10000});
    await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done))));
    const replaced = await page.screenshot();
    const magenta = await page.evaluate(async base64 => {
        const bitmap = await createImageBitmap(await (await fetch("data:image/png;base64," + base64)).blob());
        const ctx = new OffscreenCanvas(bitmap.width, bitmap.height).getContext("2d");
        ctx.drawImage(bitmap, 0, 0);
        const pixels = ctx.getImageData(0,0,bitmap.width,bitmap.height).data;
        let count = 0;
        for(let i=0;i<pixels.length;i+=4)
            if(pixels[i]>230 && pixels[i+1]<20 && pixels[i+2]>230) count++;
        return count;
    }, replaced.toString("base64"));
    if(magenta < 3000) throw new Error("DDS replacement failed: " + magenta);
    console.log("Verified BLP and local DDS preview",magenta);
    await page.mouse.click(target.x,target.y,{button:"right"});
    await choose(3);
    await click(/^Object$/);
    console.log("Verified mesh context menu");
    await click(/^M0 ›$/);
    await choose(0);
    await click(/^Add layer$/);
    await click(/^Bitmap$/);
    await click(/^Apply to mesh$/);
    const layeredMdx=await transform();
    if (layeredMdx.readUInt32LE(layeredMdx.lastIndexOf("LAYS")+4)!==2) throw new Error("Missing material layers");
    await click(/^Undo$/);
    console.log("Verified material layer copy and undo");
    await click(/^M0 ›$/);
    await choose(-1);
    const assigned = await transform();
    const mats = assigned.indexOf("MATS");
    if (mats < 0 || assigned.readUInt32LE(mats+8+4*assigned.readUInt32LE(mats+4)) !== 1)
        throw new Error("Material assignment missing");
    await click(/^Undo$/);
    // The accessible tree observes the last Undo on the next rendered frame.
    await cleanFile();
    await click(/^UV$/);
    await click(/^UV coverage$/);
    const uvFit = await page.getByRole("button",{name:/^Fit UV$/}).boundingBox();
    await page.mouse.move(uvFit.x-120,uvFit.y+96);
    await page.mouse.wheel(0,-120);
    await page.mouse.down({button:"middle"});
    await page.mouse.move(uvFit.x-92,uvFit.y+113,{steps:4});
    await page.mouse.up({button:"middle"});
    await click(/^Fit UV$/);
    await click(/^UV coverage$/);
    await cleanFile();
    await page.getByRole("button",{name:/^Undo$/,disabled:true}).waitFor({state:"attached",timeout:5000});
    console.log("Verified UV coverage, zoom, pan and fit without mesh edits");
    await click(/^Paint$/);
    await page.getByRole("button",{name:/^Done painting$/}).waitFor({state:"attached"});
    const brushPoint = () => page.mouse.click(528,400);
    async function paintPixel() {
        const [file] = await Promise.all([page.waitForEvent("download",{timeout:10000}), click(/^PNG$/)]);
        const png = await readFile(await file.path());
        return page.evaluate(async data => {
            const bitmap = await createImageBitmap(await (await fetch("data:image/png;base64,"+data)).blob());
            const ctx = new OffscreenCanvas(bitmap.width,bitmap.height).getContext("2d");
            ctx.drawImage(bitmap,0,0);
            return Array.from(ctx.getImageData(2,2,1,1).data).join();
        },png.toString("base64"));
    }
    // A second mouse button arrives as pointermove in Chromium. It must
    // cancel the stroke before the final left release reaches the canvas.
    await page.mouse.move(528,400);
    await page.mouse.down();
    await page.mouse.down({button:"right"});
    await page.mouse.up({button:"right"});
    await page.mouse.up();
    if (await paintPixel()!=="255,0,255,255") throw new Error("Mouse chord committed a cancelled stroke");
    await page.mouse.move(528,400);
    await page.mouse.down();
    await page.mouse.move(565,410);
    await page.evaluate(()=>window.dispatchEvent(new Event("blur")));
    await page.mouse.up();
    if (await paintPixel()!=="255,0,255,255") throw new Error("Blur committed a cancelled stroke");
    await page.mouse.move(528,400);
    await page.mouse.down({button:"middle"});
    await page.mouse.move(1,1);
    await page.mouse.up({button:"middle"});
    await click(/^Fit$/);
    console.log("Verified brush cancellation and release outside the paint canvas");
    await brushPoint();
    if (await paintPixel()!=="240,96,48,255") throw new Error("Initial brush pixel");
    for (const format of ["TGA","BLP"]) {
        const [file]=await Promise.all([page.waitForEvent("download",{timeout:10000}),click(new RegExp("^"+format+"$"))]);
        const bytes=await readFile(await file.path());
        if (format==="TGA" ? bytes[16]!==32 : bytes.toString("ascii",0,4)!=="BLP1") throw new Error(format+" export");
    }
    await click(/^Undo paint$/);
    if (await paintPixel()!=="255,0,255,255") throw new Error("Undo did not restore original RGB");
    await click(/^Redo paint$/);
    if (await paintPixel()!=="240,96,48,255") throw new Error("Redo did not restore stroke");
    await click(/^Undo paint$/);
    await click(/^Swatch #429EFF$/);
    await brushPoint();
    if (await paintPixel()!=="66,158,255,255") throw new Error("Palette colour");
    await click(/^Swatch #FFFFFF$/);
    await click(/^Eyedropper$/);
    await page.mouse.move(528,400);
    await page.mouse.wheel(0,-120);
    await brushPoint();
    await click(/^Undo paint$/);
    if (await paintPixel()!=="255,0,255,255") throw new Error("Eyedropper changed the texture or history");
    await brushPoint();
    if (await paintPixel()!=="66,158,255,255") throw new Error("Texture sampling after zoom");
    await click(/^Done painting$/);
    await click(/^Paint$/);
    await click(/^Undo paint$/);
    if (await paintPixel()!=="255,0,255,255") throw new Error("Paint history after reopen");
    await click(/^Done painting$/);
    await click(/^Paint$/);
    await click(/^Redo paint$/);
    if (await paintPixel()!=="66,158,255,255") throw new Error("Redo after reopening paint window failed");
    await click(/^Undo paint$/);
    await click(/^Done painting$/);
    console.log("Verified paint dialog, swatches, texture eyedropper, PNG and persistent undo/redo");
    await click(/^Flip U$/);
    const flipped = await transform();
    if (flipped.readFloatLE(flipped.indexOf("UVBS")+8) !== 1) throw new Error("Flip U failed");
    await click(/^Undo$/);
    const flip = await page.getByRole("button",{name:/^Flip U$/}).boundingBox();
    const ux = flip.x + flip.width, uy = flip.y + flip.height + 85;
    await page.mouse.move(ux,uy);
    await page.mouse.down();
    await page.mouse.move(ux + 16,uy,{steps:4});
    await page.mouse.up();
    const uvShift = await transform();
    const u = uvShift.readFloatLE(uvShift.indexOf("UVBS")+8);
    if (!(u > 0 && u < 1)) throw new Error("UV drag failed");
    await click(/^Undo$/);
    await click(/^Done$/);
    console.log("Verified material assignment, UV flip and drag, MDX download and undo");
    const field = await page.getByRole("textbox").first().boundingBox({ timeout: 10000 });
    if (!field) throw new Error("No X input");
    await page.mouse.click(field.x + 14, field.y + field.height / 2);
    await page.keyboard.press("Control+a");
    await page.keyboard.type("0.25");
    await click(/^Move$/);
    const absolute = await transform();
    if (Math.abs(absolute.readFloatLE(absolute.indexOf("VRTX")+8) - 1.25) > 0.00001)
        throw new Error("Position must set the crystal center to X=0.25");
    await click(/^Undo$/);
    await click(/^Position$/);
    await page.getByRole("button",{name:/^Delta$/}).waitFor({state:"attached",timeout:5000});
    await page.mouse.click(field.x + 14, field.y + field.height / 2);
    await page.keyboard.press("Control+a");
    await page.keyboard.type("0.25");
    await click(/^Move$/);
    console.log("Verified absolute mesh center and relative displacement controls");
    await page.getByRole("button", { name: "Undo", disabled: false }).waitFor({state:"attached",timeout:5000});
    await click(/^Undo$/);
    await page.getByRole("button", { name: "Redo", disabled: false }).waitFor({state:"attached",timeout:5000});
    await click(/^Redo$/);
    await page.getByRole('button', {name: 'Export MDX copy', disabled: false}).waitFor({state:'attached',timeout:5000});
    const [download] = await Promise.all([
        page.waitForEvent("download", { timeout: 15000 }),
        click(/Export MDX copy/)
    ]);
    const saved = await readFile(await download.path());
    const expected = await readFile("GeometryDemo.mdx");
    const header = expected.indexOf("VRTX");
    const count = expected.readUInt32LE(header + 4);
    for (let i = 0; i < count; i++) {
        const pos = header + 8 + 12 * i;
        expected.writeFloatLE(expected.readFloatLE(pos) + 0.25, pos);
    }
    if (!expected.equals(saved)) throw new Error("Export did not match vertex edits");
    console.log("Verified browser move, undo, redo and MDX download");
    await click(/^Vertices$/);
    await click(/^All$/);
    await page.getByRole("button",{name:/^Copy$/,disabled:false}).waitFor({state:"attached",timeout:5000});
    await page.keyboard.press("Control+c");
    await page.getByRole("button",{name:/^Paste$/,disabled:false}).waitFor({state:"attached",timeout:5000});
    await click(/^Paste$/);
    async function checkVertices(n) {
        const [file] = await Promise.all([page.waitForEvent("download",{timeout:10000}), click(/Export MDX copy/)]);
        const bytes = await readFile(await file.path());
        const actual = bytes.readUInt32LE(bytes.indexOf("VRTX")+4);
        if (actual !== n) throw new Error("Expected " + n + " vertices, got " + actual);
    }
    await checkVertices(count * 2);
    await click(/^Cut$/);
    await checkVertices(count);
    await click(/^Paste$/);
    await page.keyboard.press("Delete");
    await checkVertices(count);
    await click(/^Undo$/);
    await checkVertices(count * 2);
    await click(/^Redo$/);
    await checkVertices(count);
    console.log("Verified vertex keyboard commands, clipboard, history and exported counts");
    async function transform(...keys) {
        for (const key of keys) await page.keyboard.press(key);
        const [file] = await Promise.all([page.waitForEvent("download",{timeout:10000}), click(/Export MDX copy/)]);
        return readFile(await file.path());
    }
    await click(/^All$/);
    const baseline = await transform("g","x","3","Escape");
    if (!baseline.equals(saved)) throw new Error("Esc changed geometry");
    await click(/^All$/);
    const shifted = await transform("g","x","3","Enter");
    const pos = header + 8;
    if (shifted.readFloatLE(pos) !== saved.readFloatLE(pos)+3) throw new Error("G X 3 failed");
    await click(/^Undo$/);
    await click(/^All$/);
    const rotated = await transform("r","z","9","0","Enter");
    if (Math.abs(rotated.readFloatLE(pos+4)-1)>0.001) throw new Error("R Z 90 failed");
    await click(/^Undo$/);
    await click(/^All$/);
    const scaled = await transform("s","z","2","Enter");
    if (scaled.readFloatLE(pos+12*4+8) !== saved.readFloatLE(pos+12*4+8)*2)
        throw new Error("S Z 2 failed");
    await click(/^Undo$/);
    if (!(await transform()).equals(baseline)) throw new Error("Transform undo mismatch");
    console.log("Verified keyboard transforms, axis constraints, Escape and undo");
    // Locate the blue Z shaft by its rendered pixels, independent of dock widths.
    await click(/^Object$/);
    await click(/^Transform pivot$/);
    await choose(2);
    const atOrigin = await transform("s","x","2","Enter");
    if (Math.abs(atOrigin.readFloatLE(pos)-2*baseline.readFloatLE(pos))>.0001)
        throw new Error("Origin scale used selection center");
    await click(/^Undo$/);
    await click(/^Transform pivot$/);
    await choose(-1);
    const pinField = await page.getByRole("textbox",{name:/^Pivot X$/}).boundingBox({timeout:5000});
    await page.mouse.click(pinField.x+12,pinField.y+pinField.height/2);
    await page.keyboard.press("Control+a");
    await page.keyboard.type("2");
    await click(/^Pin pivot$/);
    // The modal form closes before the owner is reactivated and the viewport regains focus.
    await page.waitForFunction(()=>/Pivot · Pinned\s+2\s+0\s+0/.test(document.body.textContent),null,{timeout:5000});
    const atPin = await transform("s","x","2","Enter");
    if (Math.abs(atPin.readFloatLE(pos)-(2*baseline.readFloatLE(pos)-2))>.0001)
        throw new Error("Pinned pivot lost model-space coordinates: "+JSON.stringify({x:atPin.readFloatLE(pos),start:baseline.readFloatLE(pos)}));
    await click(/^Undo$/);
    await click(/^Transform pivot$/);
    await choose(0);
    if (!(await transform()).equals(baseline)) throw new Error("Pivot changes polluted undo");
    console.log("Verified model origin, custom pivot, scale and undo");
    await click(/^Move G$/);
    async function dragZ() {
        await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done))));
        const gizmoShot = await page.screenshot();
        const handle = await page.evaluate(async base64 => {
            const bitmap = await createImageBitmap(await (await fetch("data:image/png;base64," + base64)).blob());
            const ctx = new OffscreenCanvas(bitmap.width, bitmap.height).getContext("2d");
            ctx.drawImage(bitmap, 0, 0);
            const pixels = ctx.getImageData(0,0,bitmap.width,bitmap.height).data;
            let longest = 0, result;
            for (let x = 20; x < bitmap.width * .57; x++) {
                let streak = 0;
                for (let y = 260; y < bitmap.height - 60; y++) {
                    const i = (y*bitmap.width+x)*4;
                    streak = pixels[i+2]>170 && pixels[i+2]-pixels[i]>95 &&
                        pixels[i+2]-pixels[i+1]>45 ? streak + 1 : 0;
                    if (streak > longest) { longest = streak; result = {x, y:y-Math.floor(streak/2), longest}; }
                }
            }
            return result;
        },gizmoShot.toString("base64"));
        console.log("Z shaft", handle);
        if (!handle || handle.longest < 20) throw new Error("Missing Z handle " + JSON.stringify(handle));
        await page.mouse.move(handle.x,handle.y);
        await page.mouse.down();
        await page.mouse.move(handle.x,handle.y-36,{steps:6});
        await page.mouse.up();
    }
    await dragZ();
    const dragged = await transform();
    if (!(dragged.readFloatLE(pos+8) > 0) || dragged.readFloatLE(pos)!==baseline.readFloatLE(pos))
        throw new Error("Gizmo axis drag failed " + [dragged.readFloatLE(pos), dragged.readFloatLE(pos+8)]);
    await click(/^Undo$/);
    if (!(await transform()).equals(baseline)) throw new Error("Drag must be one undo step");
    console.log("Verified object Z gizmo drag, export and undo");
    await page.setViewportSize({width:1440,height:1080});
    await Promise.all([loaded(), page.reload({timeout:90000})]);
    await page.waitForSelector("#status", {state:"detached",timeout:60000});
    await Promise.all([oneMesh(), more(0)]);
    await click(/^\+ Bone$/);
    const unkeyed = await transform();
    await click(/^Pose$/);
    await click(/^\+40 ms$/);
    await click(/^Move G$/);
    const draft = await transform("g","x","7","Enter");
    if (!draft.equals(unkeyed)) throw new Error("Uncommitted pose leaked into MDX");
    await click(/^Set key$/);
    const keyed = await transform();
    const added = keyed.indexOf("Bone.001");
    if (added < 0 || keyed.toString("ascii", added+92, added+96) !== "KGTR" ||
        keyed.readInt32LE(added+108) !== 40 || keyed.readFloatLE(added+112) !== 7)
        throw new Error("Missing local translation key at 40 ms");
    async function openGraph() {
        await click(/^Graph$/);
        await page.getByRole("button",{name:/^Apply keys$/,disabled:false})
            .waitFor({state:"attached",timeout:10000});
        await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done))));
    }
    await openGraph();
    await page.mouse.click(720,490);
    await click(/^Apply keys$/);
    const inserted = await transform();
    if (inserted.readInt32LE(added+96)!==2) throw new Error("Graph did not insert a key");
    await openGraph();
    await click(/^All keys$/);
    // Grab the key at the same plot X. Both values should move by the same delta.
    await page.mouse.move(720,490);
    await page.mouse.down();
    await page.mouse.move(720,540,{steps:4});
    await page.mouse.up();
    await click(/^Apply keys$/);
    const offsetCurve = await transform();
    const delta0 = offsetCurve.readFloatLE(added+112)-inserted.readFloatLE(added+112);
    const delta1 = offsetCurve.readFloatLE(added+128)-inserted.readFloatLE(added+128);
    if (delta0>=0 || Math.abs(delta0-delta1)>.00001 || offsetCurve.readInt32LE(added+96)!==2 ||
        offsetCurve.readInt32LE(added+108)!==40 || offsetCurve.readInt32LE(added+124)!==inserted.readInt32LE(added+124))
        throw new Error("Graph group drag changed the wrong keys or times");
    await click(/^Undo$/);
    if (!(await transform()).equals(inserted)) throw new Error("Multi-key graph undo was not atomic");
    await click(/^Undo$/);
    if (!(await transform()).equals(keyed)) throw new Error("Graph undo failed");
    console.log("Verified graph insertion, multi-key value drag and byte-exact undo");
    const poseRail = await page.getByRole("slider").first().boundingBox();
    const keyX = poseRail.x + 4 + (poseRail.width-8)*40/1600;
    const keyY = poseRail.y + poseRail.height + 11;
    await page.mouse.move(keyX,keyY);
    await page.mouse.down();
    await page.mouse.move(keyX + (poseRail.width-8)/4,keyY,{steps:5});
    await page.mouse.up();
    const retimed = await transform();
    const newTime = retimed.readInt32LE(added+108);
    if (Math.abs(newTime-440)>4 || retimed.readFloatLE(added+112)!==7)
        throw new Error("Pose key drag failed " + JSON.stringify({poseRail,newTime,keyX,keyY}));
    console.log("Verified dope sheet retiming",newTime);
    await click(/^Undo$/);
    await click(/^‹$/);
    await click(/^Delete key$/);
    if (!(await transform()).equals(unkeyed)) throw new Error("Key removal changed unrelated bytes");
    await click(/^Undo$/);
    if (!(await transform()).equals(keyed)) throw new Error("Key undo failed");
    await click(/^Undo$/);
    await click(/^Auto Key · Off$/);
    const spinKey = await transform("r","z","9","0","Enter");
    if (spinKey.toString("ascii",added+92,added+96) !== "KGRT" ||
        Math.abs(spinKey.readFloatLE(added+120)-Math.SQRT1_2) > 0.0001)
        throw new Error("Auto Key rotation failed");
    await click(/^Graph$/);
    await click(/^Z$/);
    await click(/^All keys$/);
    const curveField = await page.getByRole("textbox",{name:/^Curve value$/}).boundingBox({timeout:5000});
    await page.mouse.click(curveField.x+12,curveField.y+curveField.height/2);
    await page.keyboard.type("30,0");
    await click(/^Offset$/);
    await click(/^Apply keys$/);
    const turn = await transform();
    if (Math.abs(turn.readFloatLE(added+120)-Math.sqrt(3)/2)>.0001 ||
        Math.abs(turn.readFloatLE(added+124)-.5)>.0001 || turn.readInt32LE(added+108)!==spinKey.readInt32LE(added+108))
        throw new Error("Graph numeric offset did not rotate from 90 to 120 degrees");
    await click(/^Undo$/);
    if (!(await transform()).equals(spinKey)) throw new Error("Rotation undo changed the original key");
    console.log("Verified rotation graph, decimal comma offset and exact undo");
    await click(/^Undo$/);
    await click(/^Scale S$/);
    if (!(await transform("s","x","2","Escape")).equals(unkeyed)) throw new Error("Scale cancel failed");
    await click(/^Scale S$/);
    const scaleKey = await transform("s","x","2","Enter");
    if (scaleKey.toString("ascii",added+92,added+96) !== "KGSC" || scaleKey.readFloatLE(added+112) !== 2)
        throw new Error("Auto Key scale failed");
    await click(/^Undo$/);
    if (!(await transform()).equals(unkeyed)) throw new Error("Auto Key undo failed");
    await click(/^Move G$/);
    await dragZ();
    const boneDrag = await transform();
    if (boneDrag.toString("ascii",added+92,added+96) !== "KGTR" ||
        !(boneDrag.readFloatLE(added+120)>0) || boneDrag.readFloatLE(added+112)!==0)
        throw new Error("Bone axis drag failed");
    await click(/^Undo$/);
    if (!(await transform()).equals(unkeyed)) throw new Error("Bone axis drag undo failed");
    await click(/^Copy pose$/);
    await click(/^\+40 ms$/);
    await click(/^Paste pose$/);
    const posePaste = await transform();
    // A whole-rig paste also grows the preceding records. Resolve the edited bone again.
    const poseBone = posePaste.indexOf("Bone.001");
    if (poseBone < 0 || posePaste.readInt32LE(poseBone+108)!==80 || !posePaste.includes("KGSC",poseBone))
        throw new Error("Missing pasted pose");
    const poseX = poseRail.x + 4 + (poseRail.width-8)*80/1600;
    await page.mouse.click(poseX,keyY);
    await page.keyboard.down("Shift");
    await page.mouse.move(poseX,keyY+22);
    await page.mouse.down();
    await page.mouse.move(poseX+(poseRail.width-8)/4,keyY+22,{steps:5});
    await page.mouse.up();
    await page.keyboard.up("Shift");
    const movedGroup = await transform();
    const movedBone = movedGroup.indexOf("Bone.001");
    if (movedBone !== poseBone || !movedGroup.subarray(0,movedBone).equals(posePaste.subarray(0,poseBone)))
        throw new Error("Group drag changed a different bone");
    const movedAt = tag => movedGroup.readInt32LE(movedGroup.indexOf(tag,movedBone)+16);
    if (Math.abs(movedAt("KGTR")-480)>4 || movedAt("KGTR")!==movedAt("KGRT") || movedAt("KGSC")!==80)
        throw new Error("Multi-key drag affected wrong rows " + ["KGTR","KGRT","KGSC"].map(movedAt));
    await click(/^Undo$/);
    if (!(await transform()).equals(posePaste)) throw new Error("Group drag not atomic");
    console.log("Verified grouped key drag and undo");
    await page.mouse.move(poseX+20,keyY-7);
    await page.mouse.down();
    await page.mouse.move(poseX-15,keyY+28,{steps:5});
    await page.mouse.up();
    await page.keyboard.down("Control");
    await page.mouse.move(poseX,keyY);
    await page.mouse.down();
    await page.mouse.move(poseX+(poseRail.width-8)/4,keyY,{steps:5});
    await page.mouse.up();
    await page.keyboard.up("Control");
    const copiedKeys=await transform();
    const copiesAt=tag=>copiedKeys.readUInt32LE(copiedKeys.indexOf(tag,poseBone)+4);
    if (copiesAt("KGTR")!==2 || copiesAt("KGRT")!==2 || copiesAt("KGSC")!==1)
        throw new Error("Box selection or Ctrl-drag copy changed wrong tracks");
    await click(/^Undo$/);
    if (!(await transform()).equals(posePaste)) throw new Error("Group copy not atomic");
    console.log("Verified key box selection, Ctrl-drag copy and undo");
    await click(/^Undo$/);
    if (!(await transform()).equals(unkeyed)) throw new Error("Pose paste not atomic");
    await click(/^Undo$/);
    console.log("Verified bone gizmo drag and pose clipboard");
    const clipBase = await transform();
    await click(/^Clip…$/);
    await click(/^Copy clip$/);
    await click(/^Duplicate$/);
    const copiedClip = await transform();
    const seq = copiedClip.indexOf("SEQS");
    if (copiedClip.readInt32LE(seq+4)!==396 || copiedClip.readInt32LE(copiedClip.indexOf("KGTR")+4)!==6)
        throw new Error("Duplicate did not copy Stand");
    await click(/^Delete clip$/);
    if (!(await transform()).equals(clipBase)) throw new Error("Delete did not restore original clip bytes");
    await click(/^Paste clip$/);
    const imported = await transform();
    if (imported.readInt32LE(seq+4)!==396 || imported.readInt32LE(imported.indexOf("KGTR")+4)!==6)
        throw new Error("Clip paste missing");
    await click(/^Undo$/);
    await click(/^New clip$/);
    const blankClip = await transform();
    if (blankClip.readInt32LE(seq+4)!==396 || blankClip.readInt32LE(blankClip.indexOf("KGTR")+4)!==3)
        throw new Error("New clip should have no keys");
    await click(/^Undo$/);
    if (!(await transform()).equals(clipBase)) throw new Error("Undo failed after clip edits");
    console.log("Verified clip duplication, removal, import and blank creation");
    await click(/^Split$/);
    const previousB = await rightScene();
    await click(/^Retarget…$/,1);
    await click(/^Preview$/);
    await click(/^Stop$/);
    await click(/^Cancel$/);
    if (!(await rightScene()).equals(previousB)) throw new Error("Preview changed scene B");
    await click(/^Retarget…$/,1);
    await click(/^Import clip$/);
    const linked = await rightScene();
    if (!linked.includes("SEQS") || !linked.includes("KGTR")) throw new Error("No mapped translation");
    await click(/^Undo$/,1);
    if (!(await rightScene()).equals(previousB)) throw new Error("Retarget undo failed");
    await click(/^Single$/);
    if (!(await transform()).equals(clipBase)) throw new Error("Source changed during retargeting");
    await more(4);
    await click(/^Create collision box$/);
    const withBox = await transform();
    const clid = withBox.indexOf("CLID");
    if (clid<0 || withBox.readInt32LE(clid+4)!==124 || withBox.readFloatLE(clid+108)!==-16)
        throw new Error("Missing fitted collision box");
    await click(/^Undo$/);
    if (!(await transform()).equals(clipBase)) throw new Error("Collision undo changed source");
    await click(/^Close diagnostics$/);
    console.log("Verified model diagnostics, fitted CLID and undo");
    await more(3);
    await click(/^Play FX$/);
    await click(/^Stop FX$/);
    const particle = await transform();
    await click(/^Style…$/);
    await click(/^Smoke$/);
    await click(/^Apply style$/);
    const smoke=await transform();
    const effect=smoke.indexOf("PRE2")+108;
    if (smoke.readInt32LE(effect+32)!==0 || smoke.readFloatLE(effect+103)!==14) throw new Error("Smoke ramp missing");
    await click(/^Undo$/);
    if (!(await transform()).equals(particle)) throw new Error("Style undo failed");
    console.log("Verified particle lifetime preset and undo");
    await click(/^Rest$/);
    await click(/^Head ›$/);
    await click(/^Tail ›$/);
    await click(/^Stream ›$/);
    await click(/^Apply FX$/);
    const burstBase=await transform();
    const fxFields=burstBase.indexOf("PRE2")+108;
    if (burstBase.readUInt32LE(fxFields+44)!==2 || burstBase.readFloatLE(fxFields+48)<=0 ||
        burstBase.readUInt32LE(fxFields+159)!==1) throw new Error("Missing tail or squirt fields");
    await click(/^FX keys$/);
    await click(/^\+40 ms$/);
    await click(/^Set FX key$/);
    const keyedBurst=await transform();
    const rateKey=keyedBurst.indexOf("KP2E");
    if (rateKey<0 || keyedBurst.length!==burstBase.length+24 || keyedBurst.readInt32LE(rateKey+4)!==1 ||
        keyedBurst.readInt32LE(rateKey+8)!==0 || keyedBurst.readFloatLE(rateKey+20)!==20)
        throw new Error("Missing burst key");
    await click(/^Delete key$/);
    if (!(await transform()).equals(burstBase)) throw new Error("Burst key deletion changed base fields");
    await click(/^Base fields$/);
    await click(/^Undo$/);
    if (!(await transform()).equals(keyedBurst)) throw new Error("Burst key undo failed");
    await click(/^Undo$/);
    await click(/^Undo$/);
    if (!(await transform()).equals(particle)) throw new Error("Burst mode undo failed");
    console.log("Verified PRE2 tail, burst key authoring, deletion and undo");
    if (particle.indexOf("PRE2") < 0 || particle.readUInt32LE(particle.indexOf("PRE2")+4)!==271) throw new Error("Missing PRE2");
    await click(/^Undo$/);
    if (!(await transform()).equals(clipBase)) throw new Error("Particle undo failed");
    console.log("Verified particle creation, playback and undo");
    await click(/^\+ Bone$/);
    const trailBase=await transform();
    await more(7);
    await click(/^Apply ribbon$/);
    const trail=await transform();
    const ribb=trail.indexOf("RIBB");
    if (ribb<0 || trail.readUInt32LE(ribb+4)!==152 || trail.readUInt32LE(ribb+104)!==0x4000)
        throw new Error("Ribbon emitter missing");
    await click(/^Undo$/);
    if (!(await transform()).equals(trailBase)) throw new Error("Ribbon undo failed");
    console.log("Verified ribbon creation and undo");
    console.log("Verified retarget preview, cancel, import and undo across scenes");
    console.log("Verified pose preview, Auto Key rotation and scale");
    console.log("Verified pose key insertion, deletion and undo");
    if (errors.length || writes.length) throw new Error(JSON.stringify({errors, writes}));
    // Give the emitter an exclusive green DDS slot and a single visible frame.
    await Promise.all([loaded(), page.reload({timeout:90000})]);
    await page.waitForSelector("#status",{state:"detached",timeout:60000});
    const fxTrack = Buffer.alloc(40);
    fxTrack.write("KP2V");
    fxTrack.writeUInt32LE(3,4);
    fxTrack.writeInt32LE(-1,12);
    fxTrack.writeUInt32LE(40,24);
    fxTrack.writeFloatLE(1,28);
    fxTrack.writeUInt32LE(80,32);
    const green = Buffer.from(dds);
    green.writeUInt16LE(0x07e0,128);
    const slot = Buffer.alloc(276);
    slot.write("TEXS"); slot.writeUInt32LE(268,4);
    const fxHeader = Buffer.alloc(8);
    fxHeader.write("ZFTX"); fxHeader.writeUInt32LE(green.length,4);
    const fixture = Buffer.concat([particle,fxTrack,slot,fxHeader,dds,fxHeader,green]);
    const record = particle.indexOf("PRE2")+8;
    fixture.writeUInt32LE(311,record-4);
    fixture.writeUInt32LE(311,record);
    const pivot = fixture.indexOf("PIVT")+8+12*fixture.readInt32LE(record+88);
    fixture.writeFloatLE(0,pivot); fixture.writeFloatLE(0,pivot+4); fixture.writeFloatLE(23,pivot+8);
    fixture.writeInt32LE(-1,record+92);
    const fields = record+100;
    fixture.writeFloatLE(0,fields);
    fixture.writeFloatLE(0,fields+12);
    fixture.writeUInt32LE(0,fields+32);
    fixture.writeUInt32LE(1,fields+155);
    const [openFx] = await Promise.all([page.waitForEvent("filechooser",{timeout:15000}),click(/Open MDX/)]);
    await Promise.all([oneMesh(),openFx.setFiles({name:"Emitter.mdx",mimeType:"application/octet-stream",buffer:fixture})]);
    async function greenPixels() {
        await page.evaluate(()=>new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(done))));
        return page.evaluate(async data=>{
            const bitmap = await createImageBitmap(await (await fetch("data:image/png;base64,"+data)).blob());
            const ctx = new OffscreenCanvas(bitmap.width,bitmap.height).getContext("2d");
            ctx.drawImage(bitmap,0,0);
            const px=ctx.getImageData(0,0,bitmap.width,bitmap.height).data;
            let n=0;
            for(let i=0;i<px.length;i+=4) if(px[i]<40 && px[i+1]>170 && px[i+2]<40) n++;
            return n;
        },(await page.screenshot()).toString("base64"));
    }
    await click(/^\+40 ms$/);
    const hidden = await greenPixels();
    await click(/^\+40 ms$/);
    const visible = await greenPixels();
    await click(/^\+40 ms$/);
    const gone = await greenPixels();
    console.log("Particle visibility pixels",hidden,visible,gone);
    if (visible<Math.max(hidden,gone)+100) throw new Error("Missing textured particle animation");
    await click(/^Rest$/);
    await click(/^\+40 ms$/);
    await click(/^\+40 ms$/);
    if (await greenPixels()!==visible) throw new Error("Unstable emitter scrub");
    console.log("Verified textured PRE2 visibility and deterministic scrubbing");
    let trianglePass = false;
    page.on("console", event => {
        if (event.text().includes("MDX WebGL2 triangle pass active")) trianglePass = true;
        if (event.text().includes("MDX WebGL2 fallback")) errors.push(event.text());
    });
    const gpu = new URL(url);
    gpu.searchParams.set("webgl2","1");
    await Promise.all([loaded(), page.goto(gpu.href,{timeout:90000})]);
    await page.waitForSelector("#status",{state:"detached",timeout:60000});
    await click(/^Use orthographic$/);
    await page.getByRole("button",{name:/^Ortho ›$/}).waitFor({state:"attached",timeout:5000});
    const webgl = await page.evaluate(() => !!document.getElementById("zf-canvas").getContext("webgl2"));
    if (errors.length || writes.length) throw new Error(JSON.stringify({errors,writes}));
    if (webgl && !trianglePass) throw new Error("Missing MDX WebGL2 triangle pass");
    if (webgl) {
        const teal = await readPixels(async ({base64}) => {
            const bmp = await createImageBitmap(await (await fetch("data:image/png;base64,"+base64)).blob());
            const ctx = new OffscreenCanvas(bmp.width,bmp.height).getContext("2d");
            ctx.drawImage(bmp,0,0);
            const data = ctx.getImageData(20,200,750,500).data;
            let count = 0;
            for (let i=0; i<data.length; i+=4)
                if (data[i+1]>125 && data[i+1]-data[i]>60 && Math.abs(data[i+1]-data[i+2])<25) count++;
            return count;
        });
        if (teal < 2500) throw new Error("Missing GPU diffuse texture " + teal);
        console.log("Verified WebGL2 MDX texture pixels",teal);
        // Exercise the real WebGL bridge in a separate context with known
        // UVs and throw if a cache hit requests another static upload.
        await page.evaluate(async () => {
            const model=await import(new URL("./model.js?test-cache",document.baseURI).href);
            const span=array=>({
                length:array.byteLength,
                copyTo(target){ target.set(new Uint8Array(array.buffer,array.byteOffset,array.byteLength)); }
            });
            const forbidden=length=>({length,copyTo(){throw Error("Redundant GPU upload");}});
            const matrix=span(new Float32Array([1,0,0,0,1,0,0,0,1,0,0,1,1,0,1]));
            const pos=span(new Float32Array([-1,0,-1,1,0,-1,1,0,1,-1,0,1]));
            const indices=span(new Uint16Array([0,1,2,0,2,3]));
            const uv=span(new Float32Array([0,0,1,0,1,1,0,1]));
            const pixels=new Uint8Array(64).fill(255);
            function frame(revision,full,patch,meshId,first) {
                if (!model.begin(4,4,matrix)) throw Error("No GL context");
                model.texture(0,1,4,4,revision,1,1,2,2,full,patch);
                model.draw(meshId,pos,first?indices:forbidden(12),first?uv:forbidden(32),70,0);
                const result=new Uint8Array(64);
                model.read(result);
                if (result.some((v,i)=>v!==pixels[i])) throw Error("Stale WebGL texture at revision "+revision);
            }
            frame(1,span(pixels),forbidden(24),1,true);
            for(const i of [5,6,9,10]) pixels[4*i]=i;
            frame(2,forbidden(64),span(pixels.subarray(20,44)),1,false);
            pixels[0]=42;
            frame(4,span(pixels),forbidden(24),1,false);
            frame(4,forbidden(64),forbidden(24),2,true);
            frame(4,forbidden(64),forbidden(24),1,false);
        });
        console.log("Verified WebGL2 geometry reuse, partial texture upload and skipped revisions");
    }
    console.log(webgl ? "Verified WebGL2 projection toggle" : "Verified canvas fallback");
} catch (error) {
    for (const context of browser.contexts())
        for (const tab of context.pages())
            console.log((await tab.locator("body").ariaSnapshot()).slice(0, 8500));
    throw error;
} finally {
    await browser.close();
}
