using System.Runtime.InteropServices;

using Silk.NET.WebGPU;

using WgpuBuffer = Silk.NET.WebGPU.Buffer;

namespace Iodine.CSUI.Rendering;

/// <summary>
/// The bytes of the buffers and textures the renderer holds, counted as it makes and releases them, for soaks and
/// benchmarks that check GPU memory stays flat. Surfaces' own textures and the driver's overhead aren't counted:
/// <see cref="DeviceAllocated"/> is the driver's figure where the platform gives one.
/// </summary>
internal static unsafe partial class GpuBytes
{
    const string Metal = "/System/Library/Frameworks/Metal.framework/Metal";

    static long s_live;

    internal static long Live => Interlocked.Read(ref s_live);

    internal static WgpuBuffer* Create(WebGPU api, Device* device, BufferDescriptor* d)
    {
        var buffer = api.DeviceCreateBuffer(device, d);
        if (buffer != null)
        {
            Interlocked.Add(ref s_live, (long)d->Size);
        }

        return buffer;
    }

    internal static Texture* Create(WebGPU api, Device* device, TextureDescriptor* d)
    {
        var texture = api.DeviceCreateTexture(device, d);
        if (texture != null)
        {
            Interlocked.Add(ref s_live, Bytes(d->Size.Width, d->Size.Height, d->Size.DepthOrArrayLayers, d->Format, d->MipLevelCount));
        }

        return texture;
    }

    internal static void Releasing(WebGPU api, WgpuBuffer* buffer)
    {
        if (buffer != null)
        {
            Interlocked.Add(ref s_live, -(long)api.BufferGetSize(buffer));
        }
    }

    internal static void Releasing(WebGPU api, Texture* texture)
    {
        if (texture != null)
        {
            Interlocked.Add(ref s_live, -Bytes(api.TextureGetWidth(texture), api.TextureGetHeight(texture),
                api.TextureGetDepthOrArrayLayers(texture), api.TextureGetFormat(texture), api.TextureGetMipLevelCount(texture)));
        }
    }

    internal static long Bytes(uint width, uint height, uint layers, TextureFormat format, uint mips)
    {
        long per = format switch
        {
            TextureFormat.R8Unorm => 1,
            TextureFormat.RG8Unorm => 2,
            TextureFormat.Rgba16float => 8,
            TextureFormat.Rgba32float => 16,
            _ => 4,
        };
        long bytes = 0;
        for (int level = 0; level < Math.Max(1, (int)mips); level++)
        {
            bytes += Math.Max(1L, width >> level) * Math.Max(1L, height >> level) * Math.Max(1L, layers) * per;
        }

        return bytes;
    }

    internal static long DeviceAllocated()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return -1;
        }

        var device = CreateSystemDefaultDevice();
        if (device == 0)
        {
            return -1;
        }

        long bytes = ObjC.GetInt(device, ObjC.Selector("currentAllocatedSize"));
        ObjC.Release(device);
        return bytes;
    }

    [LibraryImport(Metal, EntryPoint = "MTLCreateSystemDefaultDevice")]
    private static partial IntPtr CreateSystemDefaultDevice();
}
