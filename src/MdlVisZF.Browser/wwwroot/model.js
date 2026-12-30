// One offscreen context for both panes. ZF owns the visible canvas and its GL state.
const vertex = `#version 300 es
layout(location=0) in vec3 position;
layout(location=1) in vec2 uv;
uniform mat3 rotation;
uniform vec4 screen;
uniform vec2 lens;
out vec3 camera;
out vec2 coords;
void main(){
    camera=rotation*position;
    coords=uv;
    float w=1.0+lens.x*camera.y;
    // Framebuffer row zero will become the top row of the ZF image.
    gl_Position=vec4(screen.xy*w+screen.zw*camera.xz,camera.y*lens.y,w);
}`;

const fragment = `#version 300 es
precision highp float;
in vec3 camera;
in vec2 coords;
uniform int flags;
uniform ivec2 wrapMode;
uniform sampler2D diffuseMap,normalMap,ormMap,emissionMap;
out vec4 result;
void main(){
    vec3 dx=dFdx(camera), dy=dFdy(camera);
    vec2 ux=dFdx(coords), uy=dFdy(coords);
    vec3 n=normalize(cross(dx,dy));
    if(n.y>0.0) n=-n;
    vec3 key=vec3(-.42,-.62,.65);
    float coverage=(flags&1)!=0 ? 254.0/255.0 : 1.0;
    if((flags&2)==0){
        float rim=pow(1.0-clamp(-n.y,0.0,1.0),3.0);
        float shade=floor(clamp(72.0+145.0*max(dot(key,n),0.0)+18.0*n.z+38.0*rim,59.0,232.0));
        result=vec4((vec3(shade)+vec3(0,10,22))/255.0,coverage);
        return;
    }
    vec2 uv=mix(clamp(coords,0.0,1.0),fract(coords),vec2(wrapMode));
    vec4 albedo=texture(diffuseMap,uv);
    if((flags&4)==0 && albedo.a<0.5) discard;
    if((flags&64)!=0){ result=vec4(albedo.rgb,coverage); return; }
    float det=ux.x*uy.y-ux.y*uy.x;
    if((flags&8)!=0 && abs(det)>1e-12){
        vec2 xy=texture(normalMap,uv).rg*2.0-1.0;
        vec3 t=normalize((dx*uy.y-dy*ux.y)*sign(det));
        vec3 b=cross(n,t);
        if(dot(b,(dy*ux.x-dx*uy.x)*sign(det))<0.0) b=-b;
        n=normalize(t*xy.x+b*xy.y+n*sqrt(max(.001,1.0-dot(xy,xy))));
    }
    vec3 lit=albedo.rgb*(.68+.47*max(0.0,dot(n,key))+.07*n.z);
    if((flags&16)!=0){
        vec3 orm=texture(ormMap,uv).rgb;
        float gloss=1.0-orm.g;
        float spec=pow(max(0.0,dot(n,normalize(key-vec3(0,1,0)))),4.0+92.0*gloss*gloss);
        lit*= (.35+.65*orm.r)*(1.0-.32*orm.b);
        lit+=mix(vec3(36.0/255.0),albedo.rgb,orm.b)*spec*(.22+.78*gloss);
    }
    if((flags&32)!=0) lit+=texture(emissionMap,uv).rgb;
    result=vec4(lit,coverage);
}`;

let gl, program, locations, buffers, blank, output, reported=false;
const cache=new Map(), geometry=new Map();
let staticBytes=0;
const staticBudget=32*1024*1024;
let staging=new Uint8Array(0);
let used=0;
const view=new Float32Array(15);
function bytes(span) {
    // The .NET memory view expires as soon as the import returns.
    if(staging.length<span.length) staging=new Uint8Array(span.length);
    const target=staging.subarray(0,span.length);
    span.copyTo(target);
    return target;
}
function create(){
    const canvas=document.createElement("canvas");
    gl=canvas.getContext("webgl2",{alpha:true,antialias:false,premultipliedAlpha:false,depth:true});
    if(!gl) return false;
    program=gl.createProgram();
    for(const [kind,source] of [[gl.VERTEX_SHADER,vertex],[gl.FRAGMENT_SHADER,fragment]]){
        const shader=gl.createShader(kind);
        gl.shaderSource(shader,source);
        gl.compileShader(shader);
        if(!gl.getShaderParameter(shader,gl.COMPILE_STATUS)) throw Error(gl.getShaderInfoLog(shader));
        gl.attachShader(program,shader);
        gl.deleteShader(shader);
    }
    gl.linkProgram(program);
    if(!gl.getProgramParameter(program,gl.LINK_STATUS)) throw Error(gl.getProgramInfoLog(program));
    gl.useProgram(program);
    const uniform=name=>gl.getUniformLocation(program,name);
    locations=Object.fromEntries(["rotation","screen","lens","flags","wrapMode"].map(k=>[k,uniform(k)]));
    blank=gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D,blank);
    gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,1,1,0,gl.RGBA,gl.UNSIGNED_BYTE,new Uint8Array(4));
    for(const [i,name] of ["diffuseMap","normalMap","ormMap","emissionMap"].entries()){
        gl.activeTexture(gl.TEXTURE0+i);
        gl.bindTexture(gl.TEXTURE_2D,blank);
        gl.uniform1i(uniform(name),i);
    }
    buffers=[gl.createBuffer()];
    gl.enable(gl.DEPTH_TEST);
    gl.disable(gl.DITHER);
    return true;
}

export function begin(width,height,matrix){
    if(!new URLSearchParams(location.search).has("webgl2")) return false;
    if(!gl && !create()) return false;
    if(gl.isContextLost()) return false;
    if(gl.canvas.width!==width || gl.canvas.height!==height){
        gl.canvas.width=width;
        gl.canvas.height=height;
    }
    gl.viewport(0,0,width,height);
    gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);
    matrix.copyTo(new Uint8Array(view.buffer));
    gl.uniformMatrix3fv(locations.rotation,false,view.subarray(0,9));
    gl.uniform4fv(locations.screen,view.subarray(9,13));
    gl.uniform2fv(locations.lens,view.subarray(13));
    return true;
}

export function texture(slot,id,width,height,revision,x,y,w,h,data,patch){
    gl.activeTexture(gl.TEXTURE0+slot);
    let entry=cache.get(id);
    if(entry) {
        cache.delete(id);
        gl.bindTexture(gl.TEXTURE_2D,entry.object);
        if(revision!==entry.revision){
            // A hidden viewport may have missed several edits. LastChange
            // covers only a single revision, so refresh everything on a gap.
            if(revision===entry.revision+1 && w>0){
                gl.pixelStorei(gl.UNPACK_ROW_LENGTH,width);
                try {
                    gl.texSubImage2D(gl.TEXTURE_2D,0,x,y,w,h,gl.RGBA,gl.UNSIGNED_BYTE,bytes(patch));
                } finally {
                    gl.pixelStorei(gl.UNPACK_ROW_LENGTH,0);
                }
            } else {
                gl.texSubImage2D(gl.TEXTURE_2D,0,0,0,width,height,gl.RGBA,gl.UNSIGNED_BYTE,bytes(data));
            }
        }
    }
    else {
        entry={object:gl.createTexture(),size:width*height*4};
        gl.bindTexture(gl.TEXTURE_2D,entry.object);
        gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.NEAREST);
        gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.NEAREST);
        gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);
        gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
        gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,width,height,0,gl.RGBA,gl.UNSIGNED_BYTE,bytes(data));
        used+=entry.size;
    }
    entry.revision=revision;
    cache.set(id,entry);
}

// A Geoset is replaced on UV or topology edits. Only the deformed
// positions change during playback. Each pane shares this bounded cache.
export function draw(meshId,positions,indices,uv,flags,wrap){
    gl.uniform1i(locations.flags,flags);
    gl.uniform2i(locations.wrapMode,wrap&1,(wrap>>1)&1);
    gl.bindBuffer(gl.ARRAY_BUFFER,buffers[0]);
    gl.bufferData(gl.ARRAY_BUFFER,bytes(positions),gl.STREAM_DRAW);
    gl.vertexAttribPointer(0,3,gl.FLOAT,false,0,0);
    gl.enableVertexAttribArray(0);

    let entry=geometry.get(meshId);
    if(entry) geometry.delete(meshId);
    else {
        entry={indices:gl.createBuffer(),uv:null,size:indices.length};
        gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,entry.indices);
        gl.bufferData(gl.ELEMENT_ARRAY_BUFFER,bytes(indices),gl.STATIC_DRAW);
        staticBytes+=indices.length;
    }
    if(flags&2){
        if(!entry.uv){
            entry.uv=gl.createBuffer();
            gl.bindBuffer(gl.ARRAY_BUFFER,entry.uv);
            gl.bufferData(gl.ARRAY_BUFFER,bytes(uv),gl.STATIC_DRAW);
            entry.size+=uv.length;
            staticBytes+=uv.length;
        } else gl.bindBuffer(gl.ARRAY_BUFFER,entry.uv);
        gl.vertexAttribPointer(1,2,gl.FLOAT,false,0,0);
        gl.enableVertexAttribArray(1);
    } else gl.disableVertexAttribArray(1);
    geometry.set(meshId,entry);
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,entry.indices);
    gl.drawElements(gl.TRIANGLES,indices.length/2,gl.UNSIGNED_SHORT,0);
    while(staticBytes>staticBudget || geometry.size>1024){
        const [key,old]=geometry.entries().next().value;
        gl.deleteBuffer(old.indices);
        if(old.uv) gl.deleteBuffer(old.uv);
        staticBytes-=old.size;
        geometry.delete(key);
    }
    while(used>64*1024*1024 || cache.size>1024){
        const [id,entry]=cache.entries().next().value;
        gl.deleteTexture(entry.object);
        used-=entry.size;
        cache.delete(id);
    }
}

export function read(destination){
    const {width,height}=gl.canvas;
    if(output?.length!==width*height*4) output=new Uint8Array(width*height*4);
    gl.readPixels(0,0,width,height,gl.RGBA,gl.UNSIGNED_BYTE,output);
    if(gl.isContextLost() || gl.getError()!==gl.NO_ERROR) throw Error("WebGL2 model frame failed");
    destination.set(output);
    if(!reported && output.some(v=>v!==0)){
        console.log("MDX WebGL2 triangle pass active");
        reported=true;
    }
}
