using System.Diagnostics;

namespace Phonolite.Core;

/// <summary>
/// Measures how long parts of a frame take, readable from anywhere (like Time). Only for the main thread.
/// <code>
/// using (Profiler.Scope("Update"))
/// {
///     ...
/// }
/// </code>
/// Scopes inside each other form a tree. The same scope several times in a frame is added up.
/// </summary>
public static class Profiler
{
    /// <summary>How many frames FrameTimes remembers.</summary>
    private const int HistoryLength = 240;

    private static readonly float[] s_frameTimes = new float[HistoryLength];
    private static long s_frameStart;
    private static ProfilerNode s_current;

    /// <summary>The whole frame on the CPU, with the scopes below it.</summary>
    public static ProfilerNode Cpu { get; } = new("CPU frame", null);

    /// <summary>The frame on the GPU, with its passes below it. One or two frames older than Cpu.</summary>
    public static ProfilerNode Gpu { get; } = new("GPU frame", null);

    /// <summary>The length of the last frames in milliseconds. The oldest is at OldestFrameTime, and it wraps around.</summary>
    public static ReadOnlySpan<float> FrameTimes => s_frameTimes;
    public static int OldestFrameTime { get; private set; }

    static Profiler() => s_current = Cpu;

    /// <summary>
    /// Measures until the end of the "using" block. Use a fixed text as name, not $"...", which would allocate in every
    /// frame and make a new line for each different text.
    /// </summary>
    public static ProfilerScope Scope(string name)
    {
        s_current = s_current.GetChild(name);
        return new ProfilerScope(s_current, Stopwatch.GetTimestamp());
    }

    /// <summary>Called by the renderer when it knows how long a pass took on the GPU.</summary>
    internal static void AddGpuPass(string name, double milliseconds) => Gpu.GetChild(name).Add(milliseconds);

    /// <summary>The same for the whole frame. Not the sum of the passes, because there can be gaps between them.</summary>
    internal static void AddGpuFrame(double milliseconds) => Gpu.Add(milliseconds);

    internal static void EndScope(ProfilerNode node, long start)
    {
        Debug.Assert(s_current == node, "Profiler scopes must end in the reverse order they started");
        node.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        s_current = node.Parent!;   // never null: only Cpu and Gpu have no parent, and they aren't made by Scope
    }

    /// <summary>Called by Application at the start of every frame. Finishes the measurements of the last one.</summary>
    internal static void BeginFrame()
    {
        Debug.Assert(s_current == Cpu, "A profiler scope is still open at the end of the frame");

        long now = Stopwatch.GetTimestamp();
        if (s_frameStart != 0)   // 0: this is the first frame, so there's nothing to finish
        {
            double frameTime = Stopwatch.GetElapsedTime(s_frameStart, now).TotalMilliseconds;
            Cpu.Add(frameTime);
            s_frameTimes[OldestFrameTime] = (float)frameTime;
            OldestFrameTime = (OldestFrameTime + 1) % HistoryLength;

            // A low-pass filter over about half a second, or the numbers would jump too much to read.
            double part = 1.0 - Math.Exp(-frameTime / 500.0);
            Cpu.FinishFrame(part);
            Gpu.FinishFrame(part);
        }
        s_frameStart = now;
    }
}

/// <summary>
/// Made by Profiler.Scope. "using" calls Dispose at the end of its block, as C++ calls a destructor. A "ref struct" can
/// only be a local variable, so it can't be kept and ended too late by accident.
/// </summary>
public readonly ref struct ProfilerScope
{
    private readonly ProfilerNode _node;
    private readonly long _start;

    internal ProfilerScope(ProfilerNode node, long start)
    {
        _node = node;
        _start = start;
    }

    public void Dispose() => Profiler.EndScope(_node, _start);
}
