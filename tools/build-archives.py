"""Build pinned archive readers for the current desktop host and test a real MPQ."""
import ctypes as c
import shutil
import subprocess
import sys
from pathlib import Path

windows = sys.platform == "win32"
mac = sys.platform == "darwin"
dest = Path("readers")
dest.mkdir(exist_ok=True)
for name, title in [("storm", "StormLib"), ("casc", "CascLib")]:
    src = Path(name + "-src")
    build = Path(name + "-build")
    options = ["-DSTORM_USE_BUNDLED_LIBRARIES=ON", "-DSTORM_UNICODE=ON"] if name == "storm" else [
        "-DCASC_BUILD_SHARED_LIB=ON", "-DCASC_UNICODE=ON", "-DCMAKE_POLICY_VERSION_MINIMUM=3.5"]
    if mac:
        if name == "storm":
            # The pinned target_link_options sends "-framework Carbon" as one
            # literal argument. Ask CMake to split the option for AppleClang.
            cmake = src / "CMakeLists.txt"
            cmake.write_text(cmake.read_text().replace('PRIVATE "-framework Carbon"',
                                                      'PRIVATE "SHELL:-framework Carbon"'))
        options += ["-DCMAKE_OSX_ARCHITECTURES=x86_64;arm64", "-DCMAKE_OSX_DEPLOYMENT_TARGET=15.0"]
    subprocess.run(["cmake", "-S", src, "-B", build, "-DBUILD_SHARED_LIBS=ON",
                    "-DCMAKE_BUILD_TYPE=Release", *options], check=True)
    subprocess.run(["cmake", "--build", build, "--config", "Release", "--parallel", "4"], check=True)
    if mac:
        binary = build / (name + ".framework") / name
        target = dest / ("lib" + name + ".dylib")
        subprocess.run(["lipo", binary, "-verify_arch", "x86_64", "arm64"], check=True)
    elif windows:
        binary = next(build.rglob(title + ".dll"))
        target = dest / binary.name
    else:
        binary = build / ("lib" + name + ".so")
        target = dest / binary.name
    shutil.copyfile(binary, target)
    shutil.copyfile(src / "LICENSE", dest / (title + "-LICENSE.txt"))
    lib = c.CDLL(str(target.resolve()))
    if name == "storm":
        storm = lib
    else:
        assert lib.CascOpenStorage and lib.CascOpenFile and lib.CascReadFile

model = Path("GeometryDemo.mdx").read_bytes()
start = model.index(b"ZFTX")
size = int.from_bytes(model[start+4:start+8], "little")
Path("Crystal.blp").write_bytes(model[start+8:start+8+size])
Path("HumanUnitStrings.txt").write_text("[t001]\nName=Glass Knight\n")
Path("unitUI.slk").write_text(
    'ID;PWXL;N;E\nC;X1;Y1;K"unitUIID"\nC;X3;K"file"\n'
    'C;X1;Y2;K"t001"\nC;X3;K"Units\\Test\\Crystal"\nE\n')
Path("classic-fixture").mkdir()
handle = c.c_void_p()
path_type = c.c_wchar_p if windows else c.c_char_p
storm.SFileCreateArchive.argtypes = [path_type, c.c_uint, c.c_uint, c.POINTER(c.c_void_p)]
storm.SFileCreateArchive.restype = c.c_bool
storm.SFileAddFile.argtypes = [c.c_void_p, path_type, c.c_char_p, c.c_uint]
storm.SFileAddFile.restype = c.c_bool
storm.SFileCloseArchive.argtypes = [c.c_void_p]
storm.SFileCloseArchive.restype = c.c_bool
archive = "classic-fixture/War3.mpq"
assert storm.SFileCreateArchive(archive if windows else archive.encode(), 0, 16, c.byref(handle))
try:
    assert storm.SFileAddFile(handle, "Crystal.blp" if windows else b"Crystal.blp", b"Textures\\Crystal.blp", 0)
    for source, name in [("GeometryDemo.mdx", b"Units\\Test\\Crystal.mdx"),
                         ("GeometryDemo.mdx", b"Effects\\Glow.MDX"),
                         ("HumanUnitStrings.txt", b"Units\\HumanUnitStrings.txt"),
                         ("unitUI.slk", b"Units\\UnitUI.slk")]:
        assert storm.SFileAddFile(handle, source if windows else source.encode(), name, 0)
finally:
    assert storm.SFileCloseArchive(handle)
