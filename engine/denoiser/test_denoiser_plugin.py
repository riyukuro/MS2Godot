#!/usr/bin/env python3
"""Self-test of the path tracing denoiser plugin interface (engine/denoiser), run in CI.

1. engine/build.sh builds no engine whose servers/rendering/pt_denoiser_api.h differs from engine/denoiser/pt_denoiser_api.h.
2. The mock plugin builds with the C compiler (warnings are errors) and exports only the entry point.
3. Playing the engine's part through ctypes, with fake Vulkan functions that record what they get: the interface
   table, the device extensions, init, one evaluation (the commands it records, the image views and layouts it binds),
   a rejected frame, release_view, shutdown (every object it made destroyed, its log written), evaluations that fail
   after a set count (PT_DENOISER_MOCK_FAIL_AFTER, for the engine's fallback), an init that reports no capability, and a
   refused interface version.

Without a C compiler steps 2 and 3 are skipped (and said so). Exit code 0 = pass.
"""

import ctypes
import os
import re
import shutil
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
API_HEADER = os.path.join(HERE, "pt_denoiser_api.h")
ENGINE_HEADER = "servers/rendering/pt_denoiser_api.h"

failures = []


def check(cond, what):
    if not cond:
        failures.append(what)
        print("FAIL:", what)


def check_header_sync():
    """The comparison itself needs the engine's source, which only the build has: here it is run on a stand-in for it."""
    with open(os.path.join(REPO, "engine", "build.sh"), encoding="utf-8") as f:
        lines = f.read().split("\n")
    at = [i for i, line in enumerate(lines) if '"$here/denoiser/pt_denoiser_api.h" %s ||' % ENGINE_HEADER in line and not line.lstrip().startswith("#")]
    check(len(at) == 1, "engine/build.sh does not compare pt_denoiser_api.h with the engine's")
    if len(at) == 1:
        first = last = at[0]
        while lines[first - 1].endswith("\\"):
            first -= 1
        while lines[last].endswith(("||", "\\")):
            last += 1
        step = "\n".join(lines[first:last + 1])
        with tempfile.TemporaryDirectory() as src:
            theirs = os.path.join(src, *ENGINE_HEADER.split("/"))
            os.makedirs(os.path.dirname(theirs))
            for same in (True, False):
                shutil.copyfile(API_HEADER, theirs)
                if not same:
                    with open(theirs, "a", encoding="utf-8") as f:
                        f.write("\n")
                done = subprocess.run(["bash", "-c", 'here="$1"\n' + step, "build.sh", os.path.join(REPO, "engine").replace(os.sep, "/")],
                                      cwd=src, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
                check((done.returncode == 0) == same, "engine/build.sh %s" % ("stops though the headers are the same" if same else "goes on with another header than the engine's"))
    check(os.path.isfile(API_HEADER), "no engine/denoiser/pt_denoiser_api.h")


def check_spirv_source():
    """copy_spv.h holds the SPIR-V of copy.comp (only when glslangValidator is here to say so)."""
    glslang = shutil.which("glslangValidator")
    if not glslang:
        print("skip: no glslangValidator, copy_spv.h not rebuilt")
        return
    with tempfile.TemporaryDirectory() as tmp:
        out = os.path.join(tmp, "copy_spv.h")
        subprocess.run([glslang, "-V", "--target-env", "vulkan1.1", "--vn", "copy_spv", "-o", out,
                        os.path.join(HERE, "mock", "copy.comp")], check=True, stdout=subprocess.DEVNULL,
                       stderr=subprocess.DEVNULL)
        words = lambda path: re.findall(r"0x[0-9a-f]{8}", open(path, encoding="utf-8").read())
        check(words(out) == words(os.path.join(HERE, "mock", "copy_spv.h")), "mock/copy_spv.h is not the SPIR-V of mock/copy.comp")


# --- the interface, mirrored from pt_denoiser_api.h --------------------------------------------------------------

PROC = ctypes.CFUNCTYPE(None)
GET_INSTANCE_PROC = ctypes.CFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p, ctypes.c_char_p)
GET_DEVICE_PROC = ctypes.CFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p, ctypes.c_char_p)


class DeviceInfo(ctypes.Structure):
    _fields_ = [("struct_size", ctypes.c_uint32), ("vulkan_api_version", ctypes.c_uint32),
                ("instance", ctypes.c_void_p), ("physical_device", ctypes.c_void_p), ("device", ctypes.c_void_p),
                ("get_instance_proc_addr", GET_INSTANCE_PROC), ("get_device_proc_addr", GET_DEVICE_PROC),
                ("features", ctypes.c_uint32), ("reserved", ctypes.c_uint32),
                ("data_dir", ctypes.c_char_p), ("plugin_dir", ctypes.c_char_p)]


class Image(ctypes.Structure):
    _fields_ = [("image", ctypes.c_uint64), ("view", ctypes.c_uint64), ("format", ctypes.c_uint32),
                ("width", ctypes.c_uint32), ("height", ctypes.c_uint32)]


class Frame(ctypes.Structure):
    _fields_ = [("struct_size", ctypes.c_uint32), ("flags", ctypes.c_uint32), ("view_key", ctypes.c_uint64),
                ("command_buffer", ctypes.c_void_p)] + \
               [(n, Image) for n in ("color", "output", "depth", "motion", "diffuse_albedo", "specular_albedo",
                                     "normal_roughness", "specular_motion")] + \
               [(n, ctypes.c_uint32) for n in ("render_width", "render_height", "output_width", "output_height")] + \
               [(n, ctypes.c_float) for n in ("jitter_x", "jitter_y", "motion_scale_x", "motion_scale_y")] + \
               [("world_to_view", ctypes.c_float * 16), ("view_to_clip", ctypes.c_float * 16),
                ("frame_time_ms", ctypes.c_float), ("reserved", ctypes.c_uint32)]


NAMES = ctypes.POINTER(ctypes.POINTER(ctypes.c_char_p))
INSTANCE_EXTENSIONS = ctypes.CFUNCTYPE(ctypes.c_uint32, NAMES)
DEVICE_EXTENSIONS = ctypes.CFUNCTYPE(ctypes.c_uint32, ctypes.c_void_p, ctypes.c_void_p, GET_INSTANCE_PROC, NAMES)
INIT = ctypes.CFUNCTYPE(ctypes.c_uint32, ctypes.POINTER(DeviceInfo), ctypes.POINTER(ctypes.c_char_p))
EVALUATE = ctypes.CFUNCTYPE(ctypes.c_int32, ctypes.POINTER(Frame))
RELEASE_VIEW = ctypes.CFUNCTYPE(None, ctypes.c_uint64)
SHUTDOWN = ctypes.CFUNCTYPE(None)


class Api(ctypes.Structure):
    _fields_ = [("struct_size", ctypes.c_uint32), ("api_version", ctypes.c_uint32), ("name", ctypes.c_char_p),
                ("instance_extensions", INSTANCE_EXTENSIONS), ("device_extensions", DEVICE_EXTENSIONS),
                ("required_features", ctypes.c_uint32), ("init", INIT), ("evaluate", EVALUATE),
                ("release_view", RELEASE_VIEW), ("shutdown", SHUTDOWN)]


# --- fake Vulkan device --------------------------------------------------------------------------------------------

class DescriptorImageInfo(ctypes.Structure):
    _fields_ = [("sampler", ctypes.c_uint64), ("imageView", ctypes.c_uint64), ("imageLayout", ctypes.c_int32)]


class WriteDescriptorSet(ctypes.Structure):
    _fields_ = [("sType", ctypes.c_int32), ("pNext", ctypes.c_void_p), ("dstSet", ctypes.c_uint64),
                ("dstBinding", ctypes.c_uint32), ("dstArrayElement", ctypes.c_uint32),
                ("descriptorCount", ctypes.c_uint32), ("descriptorType", ctypes.c_int32),
                ("pImageInfo", ctypes.POINTER(DescriptorImageInfo)), ("pBufferInfo", ctypes.c_void_p),
                ("pTexelBufferView", ctypes.c_void_p)]


class FakeDevice:
    DEVICE = 0x1000
    CMD = 0x2000

    def __init__(self):
        self.next_handle = 0x100
        self.created = {}
        self.destroyed = []
        self.commands = []
        H = ctypes.POINTER(ctypes.c_uint64)
        V, P, U32 = ctypes.c_void_p, ctypes.c_void_p, ctypes.c_uint32

        def creator(kind):
            def create(device, info, alloc, out):
                handle = self.next_handle
                self.next_handle += 1
                self.created[handle] = kind
                out[0] = handle
                return 0
            return create

        def pipelines(device, cache, count, infos, alloc, out):
            for i in range(count):
                handle = self.next_handle
                self.next_handle += 1
                self.created[handle] = "pipeline"
                out[i] = handle
            return 0

        def destroyer(kind):
            def destroy(device, handle, alloc):
                self.destroyed.append((kind, handle))
            return destroy

        def bind(cmd, point, pipeline):
            self.commands.append(("bind", cmd, point, pipeline))

        def push_descriptors(cmd, point, layout, set_index, count, writes):
            self.commands.append(("descriptors", cmd, point, layout, set_index,
                                  [(writes[i].dstBinding, writes[i].descriptorType, writes[i].pImageInfo[0].imageView,
                                    writes[i].pImageInfo[0].imageLayout, writes[i].pImageInfo[0].sampler)
                                   for i in range(count)]))

        def push_constants(cmd, layout, stages, offset, size, values):
            data = ctypes.string_at(values, size)
            self.commands.append(("constants", cmd, layout, stages, offset, list(memoryview(data).cast("I"))))

        def dispatch(cmd, x, y, z):
            self.commands.append(("dispatch", cmd, x, y, z))

        create_t = ctypes.CFUNCTYPE(ctypes.c_int32, V, P, P, H)
        destroy_t = ctypes.CFUNCTYPE(None, V, ctypes.c_uint64, P)
        self.functions = {
            b"vkCreateSampler": create_t(creator("sampler")),
            b"vkCreateDescriptorSetLayout": create_t(creator("set_layout")),
            b"vkCreatePipelineLayout": create_t(creator("pipeline_layout")),
            b"vkCreateShaderModule": create_t(creator("shader_module")),
            b"vkCreateComputePipelines": ctypes.CFUNCTYPE(ctypes.c_int32, V, ctypes.c_uint64, U32, P, P, H)(pipelines),
            b"vkDestroySampler": destroy_t(destroyer("sampler")),
            b"vkDestroyDescriptorSetLayout": destroy_t(destroyer("set_layout")),
            b"vkDestroyPipelineLayout": destroy_t(destroyer("pipeline_layout")),
            b"vkDestroyShaderModule": destroy_t(destroyer("shader_module")),
            b"vkDestroyPipeline": destroy_t(destroyer("pipeline")),
            b"vkCmdBindPipeline": ctypes.CFUNCTYPE(None, V, ctypes.c_int32, ctypes.c_uint64)(bind),
            b"vkCmdPushDescriptorSetKHR": ctypes.CFUNCTYPE(None, V, ctypes.c_int32, ctypes.c_uint64, U32, U32,
                                                            ctypes.POINTER(WriteDescriptorSet))(push_descriptors),
            b"vkCmdPushConstants": ctypes.CFUNCTYPE(None, V, ctypes.c_uint64, U32, U32, U32, V)(push_constants),
            b"vkCmdDispatch": ctypes.CFUNCTYPE(None, V, U32, U32, U32)(dispatch),
        }
        self.missing = set()

        def get_device_proc(device, name):
            if device != self.DEVICE or name in self.missing or name not in self.functions:
                return None
            return ctypes.cast(self.functions[name], ctypes.c_void_p).value

        def get_instance_proc(instance, name):
            return None

        self.get_device_proc = GET_DEVICE_PROC(get_device_proc)
        self.get_instance_proc = GET_INSTANCE_PROC(get_instance_proc)


def make_info(fake, data_dir):
    info = DeviceInfo()
    info.struct_size = ctypes.sizeof(DeviceInfo)
    info.vulkan_api_version = (1 << 22) | (3 << 12)
    info.instance = 0x10
    info.physical_device = 0x20
    info.device = fake.DEVICE
    info.get_instance_proc_addr = fake.get_instance_proc
    info.get_device_proc_addr = fake.get_device_proc
    info.data_dir = data_dir.encode()
    info.plugin_dir = data_dir.encode()
    return info


def make_frame(render, output, flags=0):
    frame = Frame()
    frame.struct_size = ctypes.sizeof(Frame)
    frame.flags = flags
    frame.view_key = 7
    frame.command_buffer = FakeDevice.CMD
    for i, name in enumerate(("color", "output", "depth", "motion", "diffuse_albedo", "specular_albedo", "normal_roughness")):
        image = getattr(frame, name)
        image.image = 0x5000 + i
        image.view = 0x6000 + i
        image.format = 97
        image.width, image.height = output if name == "output" else render
    frame.render_width, frame.render_height = render
    frame.output_width, frame.output_height = output
    frame.motion_scale_x, frame.motion_scale_y = float(render[0]), float(render[1])
    return frame


def check_mock(cc):
    with tempfile.TemporaryDirectory() as tmp:
        lib_path = os.path.join(tmp, "pt_denoiser.so")
        subprocess.run([cc, "-std=c99", "-O2", "-Wall", "-Wextra", "-Werror", "-shared", "-fPIC", "-fvisibility=hidden",
                        "-o", lib_path, os.path.join(HERE, "mock", "pt_denoiser_mock.c")], check=True)
        nm = shutil.which("nm")
        if nm:
            exported = subprocess.run([nm, "-D", "--defined-only", lib_path], check=True, capture_output=True,
                                      text=True).stdout
            symbols = sorted(line.split()[-1] for line in exported.splitlines() if " T " in line)
            check(symbols == ["pt_denoiser_get_api"], "mock exports %s, expected only pt_denoiser_get_api" % symbols)

        os.environ.pop("PT_DENOISER_MOCK_CAPS", None)
        os.environ.pop("PT_DENOISER_MOCK_TINT", None)
        os.environ.pop("PT_DENOISER_MOCK_FAIL_AFTER", None)
        lib = ctypes.CDLL(lib_path)
        get_api = lib.pt_denoiser_get_api
        get_api.restype = ctypes.POINTER(Api)
        get_api.argtypes = [ctypes.c_uint32]
        check(not get_api(2), "the mock accepted interface version 2")
        api = get_api(1).contents
        check(api.struct_size == ctypes.sizeof(Api), "PtDenoiserApi size %d, expected %d" % (api.struct_size, ctypes.sizeof(Api)))
        check(api.api_version == 1 and api.name == b"mock", "api_version %d name %r" % (api.api_version, api.name))

        names = ctypes.POINTER(ctypes.c_char_p)()
        check(api.instance_extensions(ctypes.byref(names)) == 0, "mock asks for instance extensions")
        count = api.device_extensions(None, None, GET_INSTANCE_PROC(lambda i, n: None), ctypes.byref(names))
        check([names[i] for i in range(count)] == [b"VK_KHR_push_descriptor"], "mock device extensions")

        fake = FakeDevice()
        message = ctypes.c_char_p()
        caps = api.init(ctypes.byref(make_info(fake, tmp)), ctypes.byref(message))
        check(caps == 3, "init caps %d, expected 3 (message %r)" % (caps, message.value))
        kinds = sorted(fake.created.values())
        check(kinds == ["pipeline", "pipeline_layout", "sampler", "set_layout", "shader_module"], "init created %s" % kinds)
        handle = {kind: h for h, kind in fake.created.items()}

        # Native: one 8x8 group per tile, colour sampled read-only, output written in GENERAL.
        check(api.evaluate(ctypes.byref(make_frame((1280, 720), (1280, 720), flags=1))) == 0, "native evaluate failed")
        check([c[0] for c in fake.commands] == ["bind", "descriptors", "constants", "dispatch"], "native commands %s" % fake.commands)
        if len(fake.commands) == 4:
            bind, descriptors, constants, dispatch = fake.commands
            check(bind[1] == FakeDevice.CMD and bind[2] == 1 and bind[3] == handle["pipeline"], "bind %s" % (bind,))
            check(descriptors[3] == handle["pipeline_layout"] and descriptors[5] == [
                (0, 1, 0x6000, 5, handle["sampler"]), (1, 3, 0x6001, 1, 0)], "descriptors %s" % (descriptors,))
            check(constants[5] == [1280, 720, 0, 0], "push constants %s" % (constants,))
            check(dispatch[1:] == (FakeDevice.CMD, 160, 90, 1), "dispatch %s" % (dispatch,))

        # Upscale 640x360 -> 1280x720: groups follow the output.
        fake.commands.clear()
        check(api.evaluate(ctypes.byref(make_frame((640, 360), (1281, 721)))) == 0, "upscale evaluate failed")
        check(fake.commands and fake.commands[-1][1:] == (FakeDevice.CMD, 161, 91, 1), "upscale dispatch %s" % fake.commands[-1:])

        # A frame whose output image does not match the output size records nothing.
        fake.commands.clear()
        bad = make_frame((640, 360), (1280, 720))
        bad.output.width = 640
        check(api.evaluate(ctypes.byref(bad)) != 0 and not fake.commands, "mismatched frame was recorded")

        api.release_view(7)
        api.shutdown()
        check(sorted(k for k, _ in fake.destroyed) == kinds and sorted(h for _, h in fake.destroyed) == sorted(fake.created),
              "shutdown destroyed %s" % fake.destroyed)
        log_path = os.path.join(tmp, "pt_denoiser_mock.log")
        log = open(log_path, encoding="utf-8").read().strip() if os.path.exists(log_path) else ""
        check(log == "frames=2 upscaled=1 resets=1 releases=1 rejected=1 failed=0", "mock log %r" % log)

        # PT_DENOISER_MOCK_FAIL_AFTER=1: the first evaluation runs, every later one fails and records nothing.
        os.environ["PT_DENOISER_MOCK_FAIL_AFTER"] = "1"
        fake = FakeDevice()
        caps = api.init(ctypes.byref(make_info(fake, tmp)), ctypes.byref(message))
        check(caps == 3, "fail-after init caps %d" % caps)
        check(api.evaluate(ctypes.byref(make_frame((1280, 720), (1280, 720)))) == 0 and len(fake.commands) == 4,
              "fail-after: the first evaluation did not run")
        fake.commands.clear()
        results = [api.evaluate(ctypes.byref(make_frame((1280, 720), (1280, 720)))) for _ in range(3)]
        check(results == [1, 1, 1] and not fake.commands, "fail-after: later evaluations %s, commands %s" % (results, fake.commands))
        api.shutdown()
        os.environ.pop("PT_DENOISER_MOCK_FAIL_AFTER")
        log = open(log_path, encoding="utf-8").read().strip() if os.path.exists(log_path) else ""
        check(log == "frames=1 upscaled=0 resets=0 releases=0 rejected=0 failed=3", "fail-after mock log %r" % log)

        # Capabilities 0: init fails, says why, makes nothing.
        os.environ["PT_DENOISER_MOCK_CAPS"] = "0"
        fake = FakeDevice()
        caps = api.init(ctypes.byref(make_info(fake, tmp)), ctypes.byref(message))
        check(caps == 0 and message.value == b"mock: capabilities set to 0" and not fake.created, "caps 0 init")
        api.shutdown()
        os.environ.pop("PT_DENOISER_MOCK_CAPS")

        # A device without push descriptors: init fails instead of crashing at the first frame.
        fake = FakeDevice()
        fake.missing.add(b"vkCmdPushDescriptorSetKHR")
        caps = api.init(ctypes.byref(make_info(fake, tmp)), ctypes.byref(message))
        check(caps == 0 and not fake.created, "init without vkCmdPushDescriptorSetKHR")
        api.shutdown()


def main():
    check_header_sync()
    check_spirv_source()
    cc = os.environ.get("CC") or shutil.which("cc") or shutil.which("gcc") or shutil.which("clang")
    if not cc or not sys.platform.startswith("linux"):
        print("skip: no C compiler on Linux, the mock plugin was not built")
    else:
        check_mock(cc)
    if failures:
        print("%d failure(s)" % len(failures))
        return 1
    print("denoiser plugin interface: ok")
    return 0


if __name__ == "__main__":
    sys.exit(main())
