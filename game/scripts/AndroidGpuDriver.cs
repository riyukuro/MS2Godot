using System;
using System.Runtime.InteropServices;
using System.Text;
using Godot;

namespace Ms2Godot;

/// <summary>
/// The graphics driver's own description on Android, asked of Vulkan for the device the engine draws with
/// (VkPhysicalDeviceDriverProperties, the same text the engine's workarounds go by): the driver's name and its build, date and
/// compiler version. A driver that does not tell them gives its version number only.
/// </summary>
static unsafe class AndroidGpuDriver
{
    [DllImport("libvulkan.so")]
    static extern void vkGetPhysicalDeviceProperties2(nint device, byte* properties);

    // vulkan_core.h, 64 bit: VkPhysicalDeviceProperties2 { type, next, VkPhysicalDeviceProperties { apiVersion, driverVersion, ... } },
    // 840 bytes in all; VkPhysicalDeviceDriverProperties { type, next, driverID, driverName[256], driverInfo[256], conformance[4] }
    const int Properties2 = 1000059001, DriverProperties = 1000196000, NextAt = 8, VersionAt = 20, NameAt = 20, InfoAt = 276, TextLength = 256;

    /// <summary>One line, "" without a Vulkan device.</summary>
    internal static string Describe()
    {
        if (RenderingServer.GetRenderingDevice() is not { } device || RenderingServer.GetCurrentRenderingDriverName() != "vulkan" || nint.Size != 8) return "";
        nint physical = (nint)device.GetDriverResource(RenderingDevice.DriverResource.PhysicalDevice, new Rid(), 0);
        if (physical == 0) return "";
        // longs keep the alignment, and there is room to spare for what a later Vulkan adds
        var room = stackalloc long[256];
        var driverRoom = stackalloc long[128];
        new Span<long>(room, 256).Clear();
        new Span<long>(driverRoom, 128).Clear();
        byte* all = (byte*)room, driver = (byte*)driverRoom;
        *(int*)driver = DriverProperties;
        *(int*)all = Properties2;
        *(byte**)(all + NextAt) = driver;
        vkGetPhysicalDeviceProperties2(physical, all);
        string text = (TextAt(driver + NameAt) + " " + TextAt(driver + InfoAt)).Trim();
        uint version = *(uint*)(all + VersionAt);
        return text.Length > 0 ? text : version != 0 ? "0x" + version.ToString("x8") : "";
    }

    /// <summary>The text up to its zero, in one line and without the sign that parts the warm-up's keys.</summary>
    static string TextAt(byte* at)
    {
        var bytes = new ReadOnlySpan<byte>(at, TextLength);
        int end = bytes.IndexOf((byte)0);
        var text = new StringBuilder();
        foreach (var part in Encoding.UTF8.GetString(end < 0 ? bytes : bytes[..end]).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            text.Append(text.Length > 0 ? ", " : "").Append(part);
        return text.Replace('|', '/').ToString();
    }
}
