"""Linux smoke check for the standalone pack builder. Uses only generated art."""
import ctypes as c
from pathlib import Path
import subprocess
import zipfile

storm = Path("storm-build/libstorm.so").resolve()
casc = Path("casc-build/libcasc.so").resolve()
model = Path("GeometryDemo.mdx").read_bytes()
pos = model.index(b"ZFTX")
size = int.from_bytes(model[pos+4:pos+8], "little")
texture = model[pos+8:pos+8+size]
assert texture.startswith(b"BLP1")
Path("Crystal.blp").write_bytes(texture)
lib = c.CDLL(str(storm))
handle = c.c_void_p()
lib.SFileCreateArchive.argtypes = [c.c_char_p, c.c_uint, c.c_uint, c.POINTER(c.c_void_p)]
lib.SFileCreateArchive.restype = c.c_bool
lib.SFileAddFile.argtypes = [c.c_void_p, c.c_char_p, c.c_char_p, c.c_uint]
lib.SFileAddFile.restype = c.c_bool
lib.SFileCloseArchive.argtypes = [c.c_void_p]
lib.SFileCloseArchive.restype = c.c_bool
assert lib.SFileCreateArchive(b"fixture.mpq", 0, 16, c.byref(handle))
try:
    assert lib.SFileAddFile(handle, b"Crystal.blp", b"Textures\\Crystal.blp", 0)
finally:
    assert lib.SFileCloseArchive(handle)

def run(*args):
    return subprocess.run(["dotnet", "pack-tool/MdlVisZF.Pack.dll", *args, "GeometryDemo.mdx"],
                          capture_output=True, text=True)

args = ("mpq", storm, "fixture.mpq", "result.zip")
result = run(*args)
assert result.returncode == 0, result.stderr
assert run(*args).returncode == 1
with zipfile.ZipFile("result.zip") as pack:
    assert pack.namelist() == ["Textures/Crystal.blp"]
    assert pack.read("Textures/Crystal.blp") == texture
print("Verified MPQ import, path preservation and overwrite protection.")

Path("empty-storage").mkdir()
result = run("casc-hd", casc, "empty-storage", "invalid.zip")
assert result.returncode == 1 and "Cannot open" in result.stderr, result.stderr
assert not Path("invalid.zip").exists()
print("Verified CascLib binding and missing storage handling.")

# Exercise name lookup and priority independently of the real storage test above.
fixture = Path("fixture.so").resolve()
subprocess.run(["cc", "-shared", "-fPIC", "tools/TexturePack/casc-fixture.c", "-o", fixture], check=True)
for mode, ext, expected in [("casc", "blp", b"SD"), ("casc-hd", "dds", b"HD")]:
    output = mode + ".zip"
    result = run(mode, fixture, "empty-storage", output)
    assert result.returncode == 0, result.stderr
    with zipfile.ZipFile(output) as pack:
        assert pack.read("Textures/Crystal." + ext) == expected
print("Verified TVFS names and HD preference with simulated CASC responses.")
