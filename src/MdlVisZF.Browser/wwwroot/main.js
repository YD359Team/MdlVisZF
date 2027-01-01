import { dotnet } from "./_framework/dotnet.js";
import * as zf from "./zf.js?v=0.23.0";
import * as model from "./model.js?v=0.3.0";

const status = document.getElementById("status");
try {
    const runtime = await dotnet.create();
    runtime.setModuleImports("zf", { ...zf });
    runtime.setModuleImports("model", { ...model });
    const api = await runtime.getAssemblyExports("ZeppelinForms.Browser");
    globalThis.zfExports = api.ZeppelinForms.Browser.Interop;
    await runtime.runMain();
    status.remove();
} catch (error) {
    status.textContent = "Startup failed. " + error.message;
    throw error;
}
