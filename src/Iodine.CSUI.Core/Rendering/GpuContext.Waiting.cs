using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Silk.NET.WebGPU;

namespace Iodine.CSUI.Rendering;

/// <summary>
/// Waiting for the GPU. wgpu's own wait gives up after 5 seconds, doesn't say so, and takes the work for done: what is read is
/// then not drawn yet, and memory the GPU still uses goes to the next frame. So it is only ever polled, which goes by what
/// the GPU has done, until the callback of what is waited for has answered.
/// </summary>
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
    internal static int* Asking() => (int*)NativeMemory.AllocZeroed(sizeof(int));

    /// <summary>Waits for a callback to answer. A GPU that takes longer than <see cref="Patience"/> loses its device.</summary>
    /// <param name="answer">Where the callback writes, from <see cref="Asking"/>. It is let go of with the answer.</param>
    /// <returns>The status the callback was given, or <see langword="null"/> if the device was lost first.</returns>
    internal int? Await(int* answer)
    {
        int generation = Generation;
        var status = Wait(answer, Patience);
        if (status is null && !_lost && generation == Generation)
        {
            Lose(GpuLossReason.Unknown, $"It has not finished what it was given in {Patience / 1000} seconds.");
        }

        return status;
    }

    int* Submitted()
    {
        int* answer = Asking();
        Api.QueueOnSubmittedWorkDone(Queue, new PfnQueueWorkDoneCallback(&Done), answer);
        return answer;
    }

    int? Wait(int* answer, long mostMs)
    {
        int generation = Generation;
        long from = Environment.TickCount64;
        while (!_lost && generation == Generation)
        {
            Ext.DevicePoll(Device, false, null);
            int answered = Volatile.Read(ref *answer);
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

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Done(QueueWorkDoneStatus status, void* answer) => Volatile.Write(ref *(int*)answer, 1 + (int)status);

    /// <summary>Tells <see cref="Await"/> how mapping a buffer went.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void Mapped(BufferMapAsyncStatus status, void* answer) => Volatile.Write(ref *(int*)answer, 1 + (int)status);
}
