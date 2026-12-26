using System.Diagnostics;
using System.Runtime.InteropServices;
using Brutal;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Phonolite.Core;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// Measures how long each pass takes on the GPU, and sends it to the Profiler. The GPU writes the time before and after
/// a pass, and we read it when the same frame in flight comes around again. By then it's finished, so nobody waits.
///
/// Only around whole passes: Apple's GPUs can't measure inside one.
/// </summary>
internal sealed class VulkanGpuTimer : IDisposable
{
    private const int MaxPasses = 16;

    /// <summary>The measurements of one frame in flight.</summary>
    private struct Frame()
    {
        public VkQueryPool Pool;                                    // two times per pass: before and after
        public readonly string[] Names = new string[MaxPasses];
        public int PassCount;
    }

    private readonly VulkanContext _context;
    private readonly Frame[] _frames;
    private readonly bool _isSupported;
    private readonly double _millisecondsPerTick;
    private int _current;   // index in _frames

    public VulkanGpuTimer(VulkanContext context, int framesInFlight)
    {
        _context = context;
        _frames = new Frame[framesInFlight];

        var limits = context.PhysicalDevice.GetProperties().Limits;
        _isSupported = limits.TimestampComputeAndGraphics;
        _millisecondsPerTick = limits.TimestampPeriod / 1_000_000.0;   // the period is in nanoseconds
        if (!_isSupported)
        {
            Log.Core.Warning("This GPU can't measure time, so the profiler won't show any GPU times");
            return;
        }

        for (int i = 0; i < framesInFlight; i++)
        {
            _frames[i] = new Frame
            {
                Pool = context.Device.CreateQueryPool(new VkQueryPoolCreateInfo
                {
                    QueryType = VkQueryType.Timestamp,
                    QueryCount = MaxPasses * 2,
                }, null),
            };
            context.Device.SetDebugName(_frames[i].Pool, $"Frame {i} GPU times");
        }
    }

    /// <summary>Call when this frame's fence has been waited for and its command buffer has begun, outside any pass.</summary>
    public void BeginFrame(CommandBuffer commandBuffer, int frameIndex)
    {
        if (!_isSupported)
            return;

        _current = frameIndex;
        ref var frame = ref _frames[frameIndex];
        ReportLastTime(frame);
        frame.PassCount = 0;
        commandBuffer.ResetQueryPool(frame.Pool, 0, MaxPasses * 2);
    }

    /// <summary>Call before BeginRendering. Passes can't be inside each other.</summary>
    public void BeginPass(CommandBuffer commandBuffer, string name)
    {
        if (!_isSupported)
            return;

        ref var frame = ref _frames[_current];
        Debug.Assert(frame.PassCount < MaxPasses, "Too many GPU passes to measure, raise MaxPasses");
        frame.Names[frame.PassCount] = name;
        commandBuffer.WriteTimestamp2(VkPipelineStageFlags2.TopOfPipeBit, frame.Pool, frame.PassCount * 2);
    }

    /// <summary>Call after EndRendering.</summary>
    public void EndPass(CommandBuffer commandBuffer)
    {
        if (!_isSupported)
            return;

        ref var frame = ref _frames[_current];
        commandBuffer.WriteTimestamp2(VkPipelineStageFlags2.BottomOfPipeBit, frame.Pool, frame.PassCount * 2 + 1);
        frame.PassCount++;
    }

    private void ReportLastTime(in Frame frame)
    {
        if (frame.PassCount == 0)
            return;   // the first time around, nothing has been measured yet

        Span<ulong> times = stackalloc ulong[MaxPasses * 2];
        times = times[..(frame.PassCount * 2)];
        _context.Device.GetQueryPoolResults(frame.Pool, 0, times.Length, MemoryMarshal.AsBytes(times),
            new ByteSize64(sizeof(ulong)), VkQueryResultFlags._64Bit);

        for (int i = 0; i < frame.PassCount; i++)
            Profiler.AddGpuPass(frame.Names[i], ToMilliseconds(times[i * 2], times[i * 2 + 1]));
        Profiler.AddGpuFrame(ToMilliseconds(times[0], times[^1]));
    }

    // The clock can start over at 0, and then the end is before the start. That frame counts as 0.
    private double ToMilliseconds(ulong start, ulong end) => end > start ? (end - start) * _millisecondsPerTick : 0.0;

    /// <summary>The GPU must be idle.</summary>
    public void Dispose()
    {
        if (!_isSupported)
            return;
        foreach (var frame in _frames)
            _context.Device.DestroyQueryPool(frame.Pool, null);
    }
}
