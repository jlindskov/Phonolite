using System.Diagnostics;

namespace Phonolite.Core;

/// <summary>
/// Frame timing, readable from anywhere (like Unity's Time). Only the Application advances it.
/// Rule for later: fixed-step code (physics, stage 7) gets its step as a parameter, so DeltaTime
/// never changes meaning depending on where it is read (which is what Unity does inside FixedUpdate).
/// </summary>
public static class Time
{
    /// <summary>Longest frame we let the game see, so a breakpoint or a window drag doesn't make everything jump.</summary>
    public const float MaxDeltaTime = 0.25f;

    /// <summary>Seconds since last frame, scaled by TimeScale and capped at MaxDeltaTime. Use for gameplay.</summary>
    public static float DeltaTime { get; private set; }

    /// <summary>Seconds since last frame, ignoring TimeScale (still capped). Use for UI and the editor camera.</summary>
    public static float UnscaledDeltaTime { get; private set; }

    /// <summary>Scaled game time in seconds: stops while TimeScale is 0.</summary>
    public static double TotalTime { get; private set; }

    /// <summary>Real seconds since the application started running.</summary>
    public static double UnscaledTotalTime { get; private set; }

    public static ulong FrameCount { get; private set; }

    /// <summary>1 = normal speed, 0 = paused, 0.5 = slow motion. Gameplay may set this.</summary>
    public static float TimeScale
    {
        get => s_timeScale;
        set => s_timeScale = Math.Max(0f, value);
    }

    private static float s_timeScale = 1f;
    private static long s_startTimestamp;
    private static long s_lastTimestamp;

    /// <summary>Called once by Application.Run before the first frame.</summary>
    internal static void Start()
    {
        s_startTimestamp = s_lastTimestamp = Stopwatch.GetTimestamp();
        DeltaTime = UnscaledDeltaTime = 0f;
        TotalTime = UnscaledTotalTime = 0.0;
        FrameCount = 0;
        s_timeScale = 1f;
    }

    /// <summary>Called by Application at the start of every frame.</summary>
    internal static void Tick()
    {
        long now = Stopwatch.GetTimestamp();
        double delta = Stopwatch.GetElapsedTime(s_lastTimestamp, now).TotalSeconds;
        s_lastTimestamp = now;

        UnscaledDeltaTime = (float)Math.Min(delta, MaxDeltaTime);
        DeltaTime = UnscaledDeltaTime * s_timeScale;

        // Real time is recomputed from the start every frame, so it never drifts.
        UnscaledTotalTime = Stopwatch.GetElapsedTime(s_startTimestamp, now).TotalSeconds;
        // Scaled time can't be recomputed (the scale changes), so it is summed, in a double to keep precision.
        TotalTime += DeltaTime;

        FrameCount++;
    }
}
