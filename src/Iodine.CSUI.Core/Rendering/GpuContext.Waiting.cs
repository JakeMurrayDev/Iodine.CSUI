using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Silk.NET.WebGPU;

namespace Iodine.CSUI.Rendering;

public sealed unsafe partial class GpuContext
{
    /// <summary>How long a wait only yields before it sleeps between polls, in milliseconds: a frame is mostly done in this.</summary>
    const long YieldingMs = 4;

    /// <summary>Gets or sets how long the GPU may take over what it has before it counts as hung, in milliseconds. For tests.</summary>
    internal long Patience { get; set; } = 60_000;

    /// <summary>Blocks until all submitted GPU work has completed.</summary>
    /// <remarks>
    /// On a lost device it returns at once. A GPU that takes more than a minute counts as hung: the device is lost, as
    /// <see cref="DeviceLost"/> tells, and the next frame asks for another.
    /// </remarks>
    public void WaitIdle()
    {
        if (!_lost && Device != null)
        {
            Await(Submitted());
        }
    }

    /// <summary>Waits until the GPU has done what it was given, or for some time.</summary>
    /// <param name="mostMs">The longest to wait, in milliseconds.</param>
    /// <returns><see langword="true"/> if it is done; <see langword="false"/> if it goes on, or the device is lost.</returns>
    internal bool Finish(long mostMs) => !_lost && Device != null && Wait(Submitted(), mostMs) is not null;

    /// <summary>Makes room for the answer to a callback that <see cref="Await"/> is to wait for.</summary>
    /// <returns>Where the callback writes. It isn't on the stack, as a wait given up leaves the callback to come.</returns>
    internal static Reply* Asking() => (Reply*)NativeMemory.AllocZeroed((nuint)sizeof(Reply));

    /// <summary>Waits for a callback to answer. A GPU that takes longer than <see cref="Patience"/> loses its device.</summary>
    /// <param name="answer">Where the callback writes, from <see cref="Asking"/>. It is let go of with the answer.</param>
    /// <returns>The status the callback was given, or <see langword="null"/> if the device was lost first.</returns>
    internal int? Await(Reply* answer)
    {
        int generation = Generation;
        var status = Wait(answer, Patience);
        if (status is null && !_lost && generation == Generation)
        {
            Lose(GpuLossReason.Unknown, $"It has not finished what it was given in {Patience / 1000} seconds.");
        }

        return status;
    }

    Reply* Submitted()
    {
        var answer = Asking();
        Api.QueueOnSubmittedWorkDone(Queue, new PfnQueueWorkDoneCallback(&Done), answer);
        return answer;
    }

    /// <summary>
    /// Polls until the callback of what is waited for has answered. wgpu can wait by itself, but gives up after 5 seconds,
    /// doesn't say so, and takes the work for done: what is read is then not drawn yet, and memory the GPU still uses goes to
    /// the next frame. Polling goes by what the GPU has done.
    /// </summary>
    int? Wait(Reply* answer, long mostMs)
    {
        int generation = Generation;
        long from = Environment.TickCount64;
        while (!_lost && generation == Generation)
        {
            Ext.DevicePoll(Device, false, null);
            int answered = answer->Status;
            if (answered != 0)
            {
                NativeMemory.Free(answer);
                return answered - 1;
            }

            long waited = Environment.TickCount64 - from;
            if (waited >= mostMs)
            {
                return null;
            }

            Thread.Sleep(waited < YieldingMs ? 0 : 1);
        }

        return null;
    }

    /// <summary>How long a disposed context waits for its device's work before it leaves the device to finish alone, in milliseconds.</summary>
    const long PartingMs = 5_000;

    /// <summary>The devices let go of while the GPU was still at work for them. They keep their handles until it is done.</summary>
    static readonly List<(nint Queue, nint Device, nint Adapter)> s_atWork = [];
    static volatile int s_working;

    /// <summary>Held while a device is made or released. wgpu tells a device's queue by its number, and gives released
    /// numbers out again: two threads at it in one instance could cross them, and the next submission would end the process.</summary>
    static readonly Lock s_handles = new();

    /// <summary>Releases a device's handles, or keeps them for <see cref="ReleaseFinished"/> if the GPU is still at work.</summary>
    /// <param name="handles">The device's queue, device and adapter.</param>
    /// <param name="mostMs">The longest to wait for the work, in milliseconds.</param>
    /// <returns><see langword="true"/> if they are released; <see langword="false"/> if they are kept for now.</returns>
    static bool Release((nint Queue, nint Device, nint Adapter) handles, long mostMs)
    {
        if (TryRelease(handles, mostMs))
        {
            return true;
        }

        lock (s_lock)
        {
            s_atWork.Add(handles);
            s_working++;
        }

        return false;
    }

    /// <summary>Releases the devices let go of earlier whose work is done by now. With none, it costs one read.</summary>
    /// <returns>How many are still at work.</returns>
    internal static int ReleaseFinished()
    {
        if (s_working == 0)
        {
            return 0;
        }

        (nint Queue, nint Device, nint Adapter)[] waiting;
        lock (s_lock)
        {
            waiting = [.. s_atWork];
            s_atWork.Clear();
        }

        foreach (var handles in waiting)
        {
            bool released = TryRelease(handles, 0);
            lock (s_lock)
            {
                if (released)
                {
                    s_working--;
                }
                else
                {
                    s_atWork.Add(handles);
                }
            }
        }

        return s_working;
    }

    /// <summary>
    /// Releases a device's handles if the GPU is done with it. wgpu waits by itself as it frees a device, but here too it
    /// gives up after 5 seconds, and then frees memory that is still drawn from.
    /// </summary>
    static bool TryRelease((nint Queue, nint Device, nint Adapter) handles, long mostMs)
    {
        var (api, ext) = Native();
        long from = Environment.TickCount64;
        while (handles.Device != 0 && !ext.DevicePoll((Device*)handles.Device, false, null))
        {
            long waited = Environment.TickCount64 - from;
            if (waited >= mostMs)
            {
                return false;
            }

            Thread.Sleep(waited < YieldingMs ? 0 : 1);
        }

        lock (s_handles)
        {
            if (handles.Queue != 0)
            {
                api.QueueRelease((Queue*)handles.Queue);
            }

            if (handles.Device != 0)
            {
                api.DeviceRelease((Device*)handles.Device);
            }
        }

        if (handles.Adapter != 0)
        {
            api.AdapterRelease((Adapter*)handles.Adapter);
        }

        return true;
    }

    /// <summary>What a callback was given, plus 1: 0 is none yet. Any thread that polls may be the one that writes it.</summary>
    internal struct Reply
    {
        public volatile int Status;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Done(QueueWorkDoneStatus status, void* answer) => ((Reply*)answer)->Status = 1 + (int)status;

    /// <summary>Tells <see cref="Await"/> how mapping a buffer went.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void Mapped(BufferMapAsyncStatus status, void* answer) => ((Reply*)answer)->Status = 1 + (int)status;
}
