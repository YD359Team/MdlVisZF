// Run from the repository root with Node and ImageMagick 7.
import { execFileSync } from "node:child_process";
import { writeFileSync } from "node:fs";

const images = new Map();
for (const size of [16,20,24,32,40,48,64,96,128,256,512,1024]) {
    const png = execFileSync("magick", ["assets/MdlVisZF.webp", "-filter", "Lanczos",
        "-resize", size+"x"+size, "-strip", "PNG32:-"], {maxBuffer: 8*1024*1024});
    images.set(size,png);
}

const frames = [...images].filter(([size])=>size<=256);
const header = Buffer.alloc(6+frames.length*16);
header.writeUInt16LE(1,2);
header.writeUInt16LE(frames.length,4);
let offset=header.length;
frames.forEach(([size,png],i)=>{
    const at=6+i*16;
    header[at]=header[at+1]=size%256;
    header.writeUInt16LE(1,at+4);
    header.writeUInt16LE(32,at+6);
    header.writeUInt32LE(png.length,at+8);
    header.writeUInt32LE(offset,at+12);
    offset+=png.length;
});
writeFileSync("assets/MdlVisZF.ico",Buffer.concat([header,...frames.map(([,png])=>png)]));

function chunk(tag,bytes) {
    const block=Buffer.alloc(8);
    block.write(tag,0,"ascii");
    block.writeUInt32BE(bytes.length+8,4);
    return Buffer.concat([block,bytes]);
}
const types={icp4:16,icp5:32,icp6:64,ic07:128,ic08:256,ic09:512,ic10:1024};
writeFileSync("assets/MdlVisZF.icns",chunk("icns",Buffer.concat(
    Object.entries(types).map(([tag,size])=>chunk(tag,images.get(size))))));
writeFileSync("assets/MdlVisZF.png",images.get(512));
writeFileSync("src/MdlVisZF.Browser/wwwroot/icon.png",images.get(128));
